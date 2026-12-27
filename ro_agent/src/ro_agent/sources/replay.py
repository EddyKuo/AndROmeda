"""Plays a recording back. Nothing here can reach a game: the source reads, the sink only compares."""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass
from typing import TYPE_CHECKING

from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.clock import Clock, ManualClock
from ro_agent.engine.ports import Command, CommandKind, ProfileLoader, Sink, Source
from ro_agent.engine.types import Frame, Intent, SourceKind, Ticket, TicketState
from ro_agent.telemetry.compare import FieldDifference, intent_differences
from ro_agent.telemetry.format import CommandRecord, FrameRecord, ProfileRecord, Record, Recording, SubmittedRecord

_RELOADS = (CommandKind.RELOAD, CommandKind.SELECT_PROFILE)


class ReplaySource:
    """Hands out the recorded frames as fast as they are asked for.

    The clock stands at the time of the frame handed out last, so it stops when nobody asks. Commands that were given
    during the run have to reach the controller between two steps: post what take_commands() returns before each step
    (telemetry.replay_runner.ReplayController does).
    """

    def __init__(self, recording: Recording) -> None:
        self._frames = recording.frames
        self._commands = deque(r for r in recording.records if isinstance(r, CommandRecord))
        start = recording.header.time_base.origin_ms
        self._clock = ManualClock(min(start, self._frames[0].now_ms) if self._frames else start)
        self._next = 0
        self._closed = False

    @property
    def kind(self) -> SourceKind:
        return SourceKind.REPLAY

    @property
    def clock(self) -> Clock:
        return self._clock

    @property
    def position(self) -> int:
        """How many frames have gone by."""
        return self._next

    @property
    def total(self) -> int:
        return len(self._frames)

    @property
    def last_index(self) -> int | None:
        return self._frames[self._next - 1].index if self._next else None

    @property
    def next_delay_ms(self) -> int | None:
        """Recorded time until the next frame, for a screen that plays at the original speed. None: no more frames."""
        if self._closed or self._next >= len(self._frames):
            return None
        return self._frames[self._next].now_ms - self._clock.now_ms()

    async def start(self) -> None: ...

    async def next_frame(self) -> Frame | None:
        return self.skip()

    def skip(self) -> Frame | None:
        """Let one frame go by without the controller."""
        if self._closed or self._next >= len(self._frames):
            return None
        frame = self._frames[self._next]
        self._next += 1
        self._clock.set(frame.now_ms)
        return frame

    def take_commands(self) -> tuple[Command, ...]:
        """The recorded commands that come before the next frame, each once."""
        due: list[Command] = []
        more = self._next < len(self._frames)
        while self._commands and (not more or self._commands[0].before_frame <= self._frames[self._next].index):
            recorded = self._commands.popleft().command
            due.append(Command(recorded.kind, recorded.arg, origin="replay"))
        return tuple(due)

    def set_running(self, running: bool) -> None:
        """Nothing to do: the clock only moves with the frames.

        The controller also calls this for a pause that is part of the recording. A live run kept getting frames then,
        and they must come here too, or the recorded START after them would never be reached.
        """

    async def close(self) -> None:
        self._closed = True


@dataclass(frozen=True, slots=True)
class SubmissionMismatch:
    operation_id: str
    # The frame it was submitted on.
    frame_index: int | None
    reason: str
    fields: tuple[FieldDifference, ...] = ()


class ReplaySink:
    """Never sends anything: gives back the answer that was recorded for the same operation and the same intent."""

    def __init__(self, recording: Recording, source: ReplaySource) -> None:
        self._source = source
        self._recorded: dict[str, SubmittedRecord] = {}
        self._recorded_on: dict[str, int | None] = {}
        index: int | None = None
        for record in recording.records:
            if isinstance(record, FrameRecord):
                index = record.frame.index
            elif isinstance(record, SubmittedRecord) and record.operation_id not in self._recorded:
                self._recorded[record.operation_id] = record
                self._recorded_on[record.operation_id] = index
        self._given: dict[str, tuple[Intent, Ticket]] = {}
        self._mismatches: list[SubmissionMismatch] = []

    @property
    def can_dispatch(self) -> bool:
        return False

    @property
    def mismatches(self) -> tuple[SubmissionMismatch, ...]:
        return tuple(self._mismatches)

    @property
    def recorded(self) -> int:
        return len(self._recorded)

    @property
    def submitted(self) -> int:
        return len(self._given)

    @property
    def missing(self) -> tuple[tuple[str, int | None], ...]:
        """Recorded operations that have not come again, with the frame each was submitted on."""
        return tuple((op, frame) for op, frame in self._recorded_on.items() if op not in self._given)

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        if operation_id in self._given:
            first, ticket = self._given[operation_id]
            if fields := intent_differences(first, intent):
                return self._reject(operation_id, intent, "同一個操作編號送了不同的內容", fields)
            return ticket
        recorded = self._recorded.get(operation_id)
        if recorded is None:
            ticket = self._reject(operation_id, intent, "錄製檔沒有這個操作")
        elif fields := intent_differences(recorded.intent, intent):
            ticket = self._reject(operation_id, intent, "操作內容和錄製的不同", fields)
        else:
            ticket = recorded.ticket
        self._given[operation_id] = (intent, ticket)
        return ticket

    def _reject(
        self, operation_id: str, intent: Intent, reason: str, fields: tuple[FieldDifference, ...] = ()
    ) -> Ticket:
        self._mismatches.append(SubmissionMismatch(operation_id, self._source.last_index, reason, fields))
        now = self._source.clock.now_ms()
        return Ticket(
            operation_id=operation_id,
            ticket_id=f"replay-{operation_id}",
            kind=intent.kind,
            state=TicketState.REJECTED,
            args=dict(intent.args),
            created_ms=now,
            updated_ms=now,
            reason=f"重播不一致：{reason}",
        )

    async def cancel_unsent(self) -> None: ...

    async def release(self) -> None: ...


class RecordedProfiles:
    """The ProfileLoader of a replay: a reload gives what it gave when it was recorded, never today's files."""

    def __init__(self, recording: Recording) -> None:
        self._current, self._outcomes = _reload_outcomes(recording.records)

    def load(self, name: str | None) -> LoadedProfile:
        """In the order the reloads were recorded. After the last one: the settings then in use."""
        if self._outcomes:
            outcome = self._outcomes.popleft()
            if outcome is None:
                raise ConfigError([Problem("錄製當時這次載入沒有成功，沿用原本的設定")])
            self._current = outcome
        if self._current is None:
            raise ConfigError([Problem("錄製檔沒有設定副本")])
        return self._current

    def names(self) -> tuple[str, ...]:
        return () if self._current is None else (self._current.name,)


def initial_profile(recording: Recording) -> LoadedProfile | None:
    return next((r.load() for r in recording.records if isinstance(r, ProfileRecord)), None)


def _reload_outcomes(records: tuple[Record, ...]) -> tuple[LoadedProfile | None, deque[LoadedProfile | None]]:
    """The first profile, and for every reload command the profile that came of it; None: it was refused.

    A profile belongs to the reload right before it. When reloads were queued together, the last ones succeeded.
    """
    first: LoadedProfile | None = None
    outcomes: deque[LoadedProfile | None] = deque()
    asked = 0
    got: list[LoadedProfile] = []

    def settle() -> None:
        nonlocal asked
        outcomes.extend([None] * (asked - len(got)))
        outcomes.extend(got[-asked:] if asked else [])
        asked = 0
        got.clear()

    for record in records:
        if isinstance(record, CommandRecord) and record.command.kind in _RELOADS:
            if got:
                settle()
            asked += 1
        elif isinstance(record, ProfileRecord):
            if first is None:
                first = record.load()
            elif asked:
                got.append(record.load())
    settle()
    return first, outcomes


if TYPE_CHECKING:
    _source: type[Source] = ReplaySource
    _sink: type[Sink] = ReplaySink
    _loader: type[ProfileLoader] = RecordedProfiles
