"""Hands on to the recording what the controller tells, and keeps the statistics of each trip (267 §6).

A trip begins with a start and ends with a stop or a goal; a pause is part of it, and so is an error after which the run
goes on by itself. One recording holds all trips of a connection.
"""

from __future__ import annotations

from collections.abc import Callable
from typing import TYPE_CHECKING

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.events import SELF
from ro_agent.engine.ports import Command, CommandKind, Recorder
from ro_agent.engine.stats import brings
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Frame,
    GameEvent,
    Intent,
    Mode,
    RunState,
    SourceKind,
    Ticket,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import RunStats
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.redact import Redactor
from ro_agent.telemetry.stats_store import RunStart, Stats

# 267 §4: once a second would be enough for a screen; this is for a run that is killed.
UPDATE_MS = 10_000
# An item that comes into the bag this soon after we picked something up is what we picked up.
PICKED_MS = 2_000


class TripRecorder:
    """The Recorder of a live run. It never raises for the statistics: they only queue."""

    def __init__(
        self,
        inner: Recorder,
        stats: Stats,
        *,
        run_id: str,
        summary: Callable[[], tuple[Mode, RunStats]],
        wall_ms: Callable[[], int],
        server: Callable[[], str | None] = lambda: None,
    ) -> None:
        self._inner, self._stats = inner, stats
        self._run_id, self._summary, self._wall_ms = run_id, summary, wall_ms
        # Told by the client, not by a frame. Asked at each start: only then is it sure to be about this trip.
        self._server = server
        self.frame_now: Frame | None = None
        self.profile_now: LoadedProfile | None = None
        self._trips: list[str] = []
        self._open: str | None = None
        self._updated_ms = 0
        self._stopped_by_command = self._at_goal = False
        # When an error of ours held the trip up, by the wall clock; None: it runs, or never broke.
        self._broke_at_ms: int | None = None
        self._hit: set[str] = set()
        self._picked_ms: int | None = None
        # What we did of late that may bring things into the bag, and when: they are no loot.
        self._did: list[tuple[int, Ticket]] = []

    # --- Recorder ------------------------------------------------------------------------------

    def profile(self, profile: LoadedProfile, epoch: int) -> None:
        self.profile_now = profile
        self._inner.profile(profile, epoch)

    def command(self, command: Command, before_frame: int) -> None:
        if command.kind in (CommandKind.STOP, CommandKind.QUIT):
            self._stopped_by_command = True
        self._inner.command(command, before_frame)

    def frame(self, frame: Frame) -> None:
        before, self.frame_now = self.frame_now, frame
        self._inner.frame(frame)
        if self._open is None:
            return
        for ticket in frame.tickets:
            if ticket.kind is ActionKind.PICK_UP:
                self._picked_ms = frame.now_ms
        self._did = [(at, ticket) for at, ticket in self._did if frame.now_ms - at <= PICKED_MS]
        self._did += [(frame.now_ms, ticket) for ticket in frame.tickets]
        for event in frame.events:
            self._count(self._open, frame, before, event)
        if frame.now_ms - self._updated_ms >= UPDATE_MS:
            self._updated_ms = frame.now_ms
            self._stats.update(self._open, self._summary()[1])

    def decision(self, decision: Decision) -> None:
        self._at_goal = decision.halt == "goal_reached"
        self._inner.decision(decision)

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self._inner.submitted(operation_id, intent, ticket)
        if self.frame_now is not None:
            self._did.append((self.frame_now.now_ms, ticket))

    def state(self, state: RunState, reason: str, now_ms: int) -> None:
        self._inner.state(state, reason, now_ms)
        if state is RunState.RUNNING:
            self._broke_at_ms = None
            self._begin(now_ms)
        elif state is RunState.FAULTED:
            # Not the end yet: it may go on by itself, and the numbers with it. As one that ended here they would be
            # in the file twice.
            if self._open is not None:
                self._broke_at_ms = self._wall_ms()
                self._stats.update(self._open, self._summary()[1])
        elif state in (RunState.STOPPING, RunState.READY, RunState.DISABLED):
            # "ended": neither the player nor a goal; the connection or the program ended.
            self._finish("goal_reached" if self._at_goal else "stopped" if self._stopped_by_command else "ended")

    async def close(self) -> None:
        # The controller stops first. Should that have failed, the trip ends here.
        self._finish("ended")
        await self._inner.close()

    # --- trips ---------------------------------------------------------------------------------

    def _begin(self, now_ms: int) -> None:
        profile = self.profile_now
        if self._open is not None or profile is None:
            return
        self._open = self._run_id if not self._trips else f"{self._run_id}-{len(self._trips) + 1}"
        self._trips.append(self._open)
        self._stopped_by_command = self._at_goal = False
        self._hit.clear()
        self._picked_ms = None
        self._did.clear()
        self._updated_ms = now_ms
        name, who = None if self.frame_now is None else self.frame_now.self.name, profile.settings.config.character
        self._stats.begin_run(
            RunStart(
                run_id=self._open,
                server=self._server() or "unknown",
                character=name,
                # The player's own words: a name can be in them.
                profile=Redactor((name or "", who.name, *who.fallback_names)).own_only(profile.name),
                profile_digest=profile.digest(),
                catalog_version=profile.names.catalog_version,
                source=SourceKind.LIVE,
                mode=self._summary()[0],
                started_at_ms=self._wall_ms(),
            )
        )

    def _finish(self, outcome: str) -> None:
        if self._open is None:
            return
        ended_at_ms = self._wall_ms()
        if self._broke_at_ms is not None:
            outcome, ended_at_ms = "fault", self._broke_at_ms
        self._stats.finish_run(self._open, ended_at_ms, outcome, self._summary()[1])
        self._open = self._broke_at_ms = None

    def recorded(self, recording: RecordingStatus) -> None:
        """Call it once the recording is closed."""
        for trip in self._trips:
            self._stats.add_recording(trip, recording)

    # --- events --------------------------------------------------------------------------------

    def _count(self, trip: str, frame: Frame, before: Frame | None, event: GameEvent) -> None:
        def count(kind: str, subject: object, amount: int = 1, *, sure: bool = True) -> None:
            text = "" if subject is None else str(subject)
            self._stats.count(trip, kind, text, amount, attributed=sure)

        data = event.data
        if event.type == events.DAMAGE:
            amount, source, target = data.get("amount"), data.get("source"), data.get("target")
            if target == SELF:
                if isinstance(amount, int) and amount > 0:
                    count("damage_taken", _class(source, frame, before), amount, sure=source is not None)
            elif source == SELF:
                if isinstance(target, str):
                    self._hit.add(target)
                if isinstance(amount, int) and amount > 0:
                    count("damage_dealt", _class(target, frame, before), amount)
            elif source is None and target in self._hit and isinstance(amount, int) and amount > 0:
                # Something hurt what we fight, and nobody can tell what.
                count("damage_dealt", _class(target, frame, before), amount, sure=False)
        elif event.type == events.DEATH and event.key not in (None, SELF):
            unit = _unit(event.key, frame, before)
            by = data.get("by")
            ours = by == SELF
            if (ours or (by is None and event.key in self._hit)) and (unit is None or unit.kind is UnitKind.MONSTER):
                count("kill", None if unit is None else unit.class_id, sure=ours)
            self._hit.discard(event.key or "")
        elif event.type == events.UNIT_LOST:
            self._hit.discard(event.key or "")
        elif event.type == "BagChanged" and frame.blocking_window is None:
            # With a window open it was bought, traded or taken out of the storage.
            delta = data.get("delta")
            if any(brings(ticket, data.get("itemId")) for _, ticket in self._did):
                return
            if isinstance(delta, int) and delta > 0:
                picked = self._picked_ms is not None and frame.now_ms - self._picked_ms <= PICKED_MS
                count("loot", data.get("itemId"), delta, sure=picked)


def _unit(key: object, *frames: Frame | None) -> Unit | None:
    # What died or left may be gone from the frame that tells of it.
    return next((unit for frame in frames if frame is not None for unit in frame.units if unit.key == key), None)


def _class(key: object, *frames: Frame | None) -> int | None:
    unit = _unit(key, *frames)
    return None if unit is None else unit.class_id


if TYPE_CHECKING:
    _recorder: type[Recorder] = TripRecorder
