"""Runs a recording through the engine again and says whether it decides the same (267 §7, v0.3)."""

from __future__ import annotations

import asyncio
from collections import deque
from collections.abc import Callable
from dataclasses import dataclass, replace
from enum import StrEnum
from typing import TYPE_CHECKING, Any

from ro_agent import __version__
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command, CommandKind, ControllerPort, ProfileLoader, Recorder
from ro_agent.engine.types import ActionKind, Decision, Frame, Intent, Mode, RunState, Ticket
from ro_agent.engine.view import DashboardView, LogLine
from ro_agent.sources.replay import RecordedProfiles, ReplaySink, ReplaySource, initial_profile
from ro_agent.telemetry.compare import decision_differences
from ro_agent.telemetry.format import DecisionRecord, Recording


class ReplayError(Exception):
    """The recording cannot be played at all."""


class Verdict(StrEnum):
    SAME = "same"
    DIFFERENT = "different"
    # Records are missing or the replay was stopped: only the rules that always hold were checked.
    INCOMPLETE = "incomplete"
    # A rule that always holds was broken, whatever the recording says.
    VIOLATION = "violation"


VERDICTS = {
    Verdict.SAME: "決策一致",
    Verdict.DIFFERENT: "決策不同",
    Verdict.INCOMPLETE: "不完整，只檢查了不變條件",
    Verdict.VIOLATION: "違反不變條件",
}


@dataclass(frozen=True, slots=True)
class Difference:
    frame_index: int | None
    # "decision" or "submission"
    kind: str
    field: str
    recorded: Any
    replayed: Any


@dataclass(frozen=True, slots=True)
class ReplayReport:
    recording: str
    run_id: str
    verdict: Verdict
    complete: bool
    # Why it is not complete, for people.
    problems: tuple[str, ...]
    frames: int
    total_frames: int
    decisions_recorded: int
    decisions_replayed: int
    # 0 for an incomplete recording: nothing was compared. Left early: those that were played.
    decisions_compared: int
    decisions_different: int
    submissions_recorded: int
    submissions_replayed: int
    submissions_different: int
    # The first ones, in frame order.
    differences: tuple[Difference, ...]
    violations: tuple[str, ...]
    notes: tuple[str, ...] = ()

    @property
    def ok(self) -> bool:
        return self.verdict is Verdict.SAME


class CapturingRecorder:
    """Keeps what the engine decides this time, and checks each decision against rules that always hold."""

    def __init__(self) -> None:
        self.decisions: dict[int, Decision] = {}
        self.submissions = 0
        self.violations: list[str] = []
        self._frame: Frame | None = None
        # Item uses with no known result yet: operation id to item.
        self._open_uses: dict[str, str] = {}

    def profile(self, profile: LoadedProfile, epoch: int) -> None: ...

    def command(self, command: Command, before_frame: int) -> None:
        if command.kind is CommandKind.SELECT_SCENARIO:
            # Another world: what was on its way in the old one is never answered.
            self._open_uses.clear()

    def frame(self, frame: Frame) -> None:
        self._frame = frame
        for ticket in frame.tickets:
            if not ticket.open:
                self._open_uses.pop(ticket.operation_id, None)

    def decision(self, decision: Decision) -> None:
        frame, index = self._frame, decision.frame_index
        if index in self.decisions:
            self.violations.append(f"第 {index} 格決策了兩次")
        self.decisions[index] = decision
        if frame is None or frame.index != index:
            self.violations.append(f"第 {index} 格的決策不是依目前的影格做的")
            return
        if decision.now_ms != frame.now_ms:
            self.violations.append(f"第 {index} 格的決策時間 {decision.now_ms} 和影格時間 {frame.now_ms} 不同")
        if (intent := decision.intent) is None:
            return
        if not frame.complete or not frame.connected:
            self.violations.append(f"第 {index} 格的資料不完整或已斷線，仍然想要動作：{intent.label}")
        if (intent.epochs.session, intent.epochs.map) != (frame.epochs.session, frame.epochs.map):
            self.violations.append(f"第 {index} 格的動作用的是舊的狀況：{intent.label}")

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self.submissions += 1
        if intent.kind is not ActionKind.USE_ITEM or not ticket.open:
            return
        item = next((key for key in sorted(intent.cost) if key.startswith("item:")), None)
        if item is None:
            return
        if any(other == item for op, other in self._open_uses.items() if op != operation_id):
            where = "?" if self._frame is None else self._frame.index
            self.violations.append(f"第 {where} 格在上一次使用還沒有結果時又用了一次：{intent.label}")
        self._open_uses[operation_id] = item

    def state(self, state: RunState, reason: str, now_ms: int) -> None: ...

    async def close(self) -> None: ...


@dataclass(frozen=True, slots=True)
class ReplayParts:
    """What the factory builds the controller from. Use these and nothing else."""

    source: ReplaySource
    sink: ReplaySink
    recorder: CapturingRecorder
    # The settings the run began with, and a loader that gives later reloads as they were recorded.
    profile: LoadedProfile
    loader: ProfileLoader
    mode: Mode
    # Operation ids and random numbers must come out as in the recorded run.
    run_id: str
    seed: int


ControllerFactory = Callable[[ReplayParts], ControllerPort]

_PLAYBACK = (CommandKind.START, CommandKind.PAUSE)
_STOPPERS = (CommandKind.STOP, CommandKind.QUIT)


class ReplayController:
    """The engine under replay, as a ControllerPort for the console and the headless loop.

    What the viewer posts only plays, pauses or ends the replay (267 §3): it never reaches the engine, which gets the
    recorded commands instead.
    """

    def __init__(
        self,
        inner: ControllerPort,
        source: ReplaySource,
        *,
        paused: bool = False,
        verdict: Callable[[], str] | None = None,
    ) -> None:
        self._inner = inner
        self._verdict = verdict
        self._source = source
        self._paused = paused
        self._stopped = False
        self._over = False
        self._idle = 0
        self._notices: deque[LogLine] = deque(maxlen=20)

    @property
    def stopped_early(self) -> bool:
        """The viewer ended it before the last frame."""
        return self._stopped and self._source.position < self._source.total

    @property
    def ended(self) -> bool:
        """The engine said there is nothing more to do."""
        return self._over

    async def start(self) -> None:
        await self._inner.start()

    async def step(self) -> bool:
        if self._over or self._stopped:
            return False
        if self._paused:
            await asyncio.sleep(0)
            return True
        for command in self._source.take_commands():
            self._inner.post(command)
        before = self._source.position
        if not await self._inner.step():
            self._end()
            return False
        if self._source.position != before:
            self._idle = 0
            return True
        # An engine that takes no frames while paused still has to get past the frames recorded meanwhile.
        self._idle += 1
        if self._idle >= 2:
            self._idle = 0
            if self._source.skip() is None:
                self._end()
                return False
        return True

    def _end(self) -> None:
        self._over = True
        if self._verdict is not None:
            self._notices.append(LogLine(self._source.clock.now_ms(), "重播", self._verdict()))

    def post(self, command: Command) -> None:
        if command.kind in _PLAYBACK:
            self._paused = command.kind is CommandKind.PAUSE
        elif command.kind in _STOPPERS:
            self._stopped = True
        else:
            now = self._source.clock.now_ms()
            self._notices.append(LogLine(now, "設定", "重播使用錄製當時的設定和模式，不能更改"))

    def view(self) -> DashboardView:
        view = self._inner.view()
        if self._notices:
            view = replace(view, log=(*view.log, *self._notices))
        if self._over:
            return replace(view, state_reason="重播已播完")
        if self._stopped:
            return replace(view, run_state=RunState.READY, state_reason="重播已停止")
        if self._paused:
            return replace(view, run_state=RunState.PAUSED, state_reason="重播已暫停")
        return view

    async def shutdown(self) -> None:
        self._stopped = True
        await self._inner.shutdown()


class ReplayRun:
    """One replay. Drive ``controller`` to its end, on a screen or not, then ask for the report."""

    def __init__(self, recording: Recording, factory: ControllerFactory, *, paused: bool = False) -> None:
        profile = initial_profile(recording)
        if profile is None:
            raise ReplayError("錄製檔沒有設定副本，無法重播")
        self._recording = recording
        self.source = ReplaySource(recording)
        self._sink = ReplaySink(recording, self.source)
        self._recorder = CapturingRecorder()
        header = recording.header
        inner = factory(
            ReplayParts(
                source=self.source,
                sink=self._sink,
                recorder=self._recorder,
                profile=profile,
                loader=RecordedProfiles(recording),
                mode=header.mode,
                run_id=header.run_id,
                seed=header.seed,
            )
        )
        self.controller = ReplayController(inner, self.source, paused=paused, verdict=self._verdict)

    async def finish(self, *, limit: int = 20) -> ReplayReport:
        """All of it, as fast as it goes. Opens no file and no connection."""
        try:
            await self.controller.start()
            while await self.controller.step():
                pass
            return self.report(limit=limit)
        finally:
            await self.controller.shutdown()

    def _verdict(self) -> str:
        report = self.report(limit=1)
        differences = f"，{report.decisions_different} 個決策不同" if report.decisions_different else ""
        return f"{VERDICTS[report.verdict]}：比較了 {report.decisions_compared} 個決策{differences}"

    def report(self, *, limit: int = 20) -> ReplayReport:
        """Of a replay that has ended. Asked for earlier, it counts as incomplete."""
        source, sink, seen = self.source, self._sink, self._recorder
        header = self._recording.header
        problems = list(self._recording.problems)
        violations = list(seen.violations)
        if source.position < source.total:
            what = f"第 {source.position} 格，共 {source.total} 格"
            if self.controller.stopped_early or not self.controller.ended:
                problems.append(f"重播沒有播到最後（{what}）")
            else:
                violations.append(f"引擎在錄製檔結束前就停了（{what}）")
        recorded = {
            r.decision.frame_index: r.decision for r in self._recording.records if isinstance(r, DecisionRecord)
        }
        if not recorded and not problems:
            problems.append("錄製檔沒有決策可以比較")

        # Of a good recording that was left early, what was played can still be compared.
        partly = self.controller.stopped_early and not self._recording.problems
        until = source.last_index if partly else None
        if until is not None:
            recorded = {index: decision for index, decision in recorded.items() if index <= until}
        differences: list[Difference] = []
        compared = different = submissions = 0
        if not problems or partly:
            for index in sorted(recorded.keys() | seen.decisions.keys()):
                found = _decision_pair(index, recorded.get(index), seen.decisions.get(index))
                compared += 1
                different += bool(found)
                differences += found
            mismatched = _submissions(sink, until)
            submissions = len({operation_id for operation_id, _ in mismatched})
            differences += [difference for _, difference in mismatched]
            differences.sort(key=lambda d: -1 if d.frame_index is None else d.frame_index)

        if violations:
            verdict = Verdict.VIOLATION
        elif differences:
            verdict = Verdict.DIFFERENT
        else:
            verdict = Verdict.INCOMPLETE if problems else Verdict.SAME
        notes: tuple[str, ...] = ()
        if header.agent_version != __version__:
            notes = (f"錄製時是 {header.agent_version} 版，現在是 {__version__} 版",)
        return ReplayReport(
            recording=self._recording.name,
            run_id=header.run_id,
            verdict=verdict,
            complete=not problems,
            problems=tuple(problems),
            frames=source.position,
            total_frames=source.total,
            decisions_recorded=len(recorded),
            decisions_replayed=len(seen.decisions),
            decisions_compared=compared,
            decisions_different=different,
            submissions_recorded=sink.recorded,
            submissions_replayed=sink.submitted,
            submissions_different=submissions,
            differences=tuple(differences[:limit]),
            violations=tuple(violations),
            notes=notes,
        )


def _decision_pair(index: int, recorded: Decision | None, replayed: Decision | None) -> list[Difference]:
    if recorded is None or replayed is None:
        return [Difference(index, "decision", "", recorded and _brief(recorded), replayed and _brief(replayed))]
    return [
        Difference(index, "decision", d.field, d.recorded, d.replayed) for d in decision_differences(recorded, replayed)
    ]


def _brief(decision: Decision) -> str:
    return decision.reason if decision.intent is None else decision.intent.label


def _submissions(sink: ReplaySink, until: int | None) -> list[tuple[str, Difference]]:
    found: list[tuple[str, Difference]] = []
    for miss in sink.mismatches:
        if miss.fields:
            found += [
                (miss.operation_id, Difference(miss.frame_index, "submission", d.field, d.recorded, d.replayed))
                for d in miss.fields
            ]
        else:
            found.append((miss.operation_id, Difference(miss.frame_index, "submission", "", None, miss.operation_id)))
    for operation_id, frame_index in sink.missing:
        if until is not None and frame_index is not None and frame_index > until:
            continue
        found.append((operation_id, Difference(frame_index, "submission", "", operation_id, None)))
    return found


async def run_replay(recording: Recording, factory: ControllerFactory, *, limit: int = 20) -> ReplayReport:
    return await ReplayRun(recording, factory).finish(limit=limit)


if TYPE_CHECKING:
    _recorder: type[Recorder] = CapturingRecorder
    _controller: type[ControllerPort] = ReplayController
