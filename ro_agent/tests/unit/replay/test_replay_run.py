from __future__ import annotations

import socket
from collections.abc import Callable
from dataclasses import replace

import pytest
from replay_fakes import (
    LEADER,
    OWN,
    FakeController,
    FakePlanner,
    MemoryFile,
    engine,
    full_frame,
    full_intent,
    make_profile,
    record_run,
)

from ro_agent.config.profile import ConfigError
from ro_agent.config.values import Amount
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    Frame,
    Mode,
    RunState,
    SourceKind,
    TicketState,
)
from ro_agent.sources.replay import RecordedProfiles, ReplaySink, ReplaySource
from ro_agent.telemetry.format import DecisionRecord, FrameRecord, Recording, SubmittedRecord
from ro_agent.telemetry.replay_runner import (
    CapturingRecorder,
    ReplayError,
    ReplayParts,
    ReplayRun,
    Verdict,
    run_replay,
)

START = Command(CommandKind.START)
PAUSE = Command(CommandKind.PAUSE)
RELOAD = Command(CommandKind.RELOAD)


async def recorded(**options: object) -> Recording:
    file = MemoryFile()
    recorder = await record_run(file, **options)  # type: ignore[arg-type]
    assert recorder.status.complete, recorder.status.problem
    return file.recording()


# --- source ------------------------------------------------------------------------------------


async def test_the_source_gives_the_frames_on_the_recorded_clock() -> None:
    source = ReplaySource(await recorded(frames=3))
    assert source.kind is SourceKind.REPLAY
    assert source.clock.now_ms() == 1000
    assert source.next_delay_ms == 100
    source.set_running(False)
    assert source.clock.now_ms() == 1000
    for index in range(3):
        frame = await source.next_frame()
        assert frame is not None
        assert (frame.index, source.clock.now_ms()) == (index, frame.now_ms)
    assert source.next_delay_ms is None
    assert await source.next_frame() is None
    assert source.clock.now_ms() == 1300


async def test_the_source_gives_commands_before_their_frame_once() -> None:
    commands = [(0, START), (2, PAUSE), (3, START), (4, Command(CommandKind.QUIT))]
    source = ReplaySource(await recorded(frames=4, commands=commands))
    seen = []
    while True:
        seen.append([c.kind.value for c in source.take_commands()])
        assert source.take_commands() == ()
        if await source.next_frame() is None:
            break
    # The one after the last frame is not lost.
    assert seen == [["start"], [], ["pause"], ["start"], ["quit"]]


async def test_a_closed_source_gives_nothing_more() -> None:
    source = ReplaySource(await recorded(frames=3))
    await source.close()
    assert await source.next_frame() is None


# --- sink --------------------------------------------------------------------------------------


async def test_the_sink_gives_the_recorded_ticket_only_for_the_same_operation_and_intent() -> None:
    recording = await recorded()
    record = next(r for r in recording.records if isinstance(r, SubmittedRecord))
    sink = ReplaySink(recording, ReplaySource(recording))
    assert not sink.can_dispatch

    ticket = await sink.submit(record.operation_id, record.intent)
    assert ticket == record.ticket
    assert await sink.submit(record.operation_id, record.intent) is ticket
    assert sink.mismatches == ()

    other = replace(record.intent, args={**record.intent.args, "index": 3})
    again = await sink.submit(record.operation_id, other)
    assert again.state is TicketState.REJECTED
    assert [(d.field, d.recorded, d.replayed) for d in sink.mismatches[0].fields] == [("args.index", 2, 3)]


async def test_the_sink_rejects_what_was_not_recorded_or_differs() -> None:
    recording = await recorded()
    record = next(r for r in recording.records if isinstance(r, SubmittedRecord))
    sink = ReplaySink(recording, ReplaySource(recording))
    changed = await sink.submit(record.operation_id, replace(record.intent, ttl_ms=1))
    unknown = await sink.submit("run-1-99", full_intent())
    assert changed.state is unknown.state is TicketState.REJECTED
    assert await sink.submit("run-1-99", full_intent()) is unknown
    assert [m.operation_id for m in sink.mismatches] == [record.operation_id, "run-1-99"]


# --- settings ----------------------------------------------------------------------------------


async def test_reloads_come_out_as_they_did() -> None:
    commands = [(0, START), (1, RELOAD), (2, RELOAD), (4, RELOAD), (4, RELOAD)]
    low, high = make_profile("30%"), make_profile("50%")
    recording = await recorded(frames=6, commands=commands, reloads=(None, low, None, high))
    loader = RecordedProfiles(recording)
    assert loader.names() == ("bow_ranged",)
    results = []
    for _ in range(5):
        try:
            results.append(str(loader.load(None).settings.config.recovery_items[0].hp_below))
        except ConfigError:
            results.append("refused")
    assert results == ["refused", "30%", "refused", "50%", "50%"]


# --- the whole run -----------------------------------------------------------------------------


@pytest.mark.parametrize("takes_frames", [True, False])
@pytest.mark.parametrize(
    ("commands", "reloads"),
    [
        ([(0, START)], ()),
        ([(0, START), (4, PAUSE), (9, START)], ()),
        ([(0, START), (3, RELOAD), (5, RELOAD)], (None, make_profile("52%"))),
        ([(0, START), (6, Command(CommandKind.QUIT))], ()),
        ([(3, START), (8, Command(CommandKind.STOP))], ()),
    ],
)
async def test_the_same_engine_decides_the_same(
    commands: list[tuple[int, Command]], reloads: tuple[object, ...], takes_frames: bool
) -> None:
    recording = await recorded(frames=20, commands=commands, reloads=reloads)
    report = await run_replay(recording, engine(takes_frames_while_paused=takes_frames))
    assert report.verdict is Verdict.SAME, report
    assert report.ok
    assert report.decisions_compared == report.decisions_recorded == report.decisions_replayed > 0
    assert report.frames == report.total_frames
    assert report.differences == report.violations == report.problems == ()


async def test_names_are_gone_and_the_decisions_still_come_out_the_same() -> None:
    recording = await recorded(frames=20)
    decisions = [r.decision for r in recording.records if isinstance(r, DecisionRecord)]
    followed = [d for d in decisions if d.intent and d.intent.kind is ActionKind.MOVE_TO]
    assert followed  # found by the leader's name
    assert not any(LEADER in str(d) or OWN in str(d) for d in decisions)
    # A player called 水 is in sight, and 白色藥水 is drunk: neither spoils the comparison.
    assert any(d.intent and d.intent.label == "白色藥水 × 1" for d in decisions)
    assert (await run_replay(recording, engine())).ok


async def test_a_changed_rule_is_found_with_frame_and_field() -> None:
    recording = await recorded(frames=20)

    def lower_threshold(parts: ReplayParts) -> FakeController:
        config = parts.profile.settings.config
        rule = config.recovery_items[0].model_copy(update={"hp_below": Amount.parse("30%")})
        settings = parts.profile.settings.model_copy(
            update={"config": config.model_copy(update={"recovery_items": [rule]})}
        )
        return engine()(replace(parts, profile=replace(parts.profile, settings=settings)))

    report = await run_replay(recording, lower_threshold, limit=50)
    assert report.verdict is Verdict.DIFFERENT
    assert not report.ok
    assert report.decisions_different > 0
    assert len(report.differences) > 5
    assert (await run_replay(recording, lower_threshold, limit=5)).differences == report.differences[:5]
    first = next(
        r.decision.frame_index
        for r in recording.records
        if isinstance(r, DecisionRecord) and r.decision.intent and r.decision.intent.kind is ActionKind.USE_ITEM
    )
    assert report.differences[0].frame_index == first
    kind = next(d for d in report.differences if d.field == "intent.kind")
    assert (kind.recorded, kind.replayed) == ("use_item", "move_to")
    assert report.submissions_different > 0


async def test_another_seed_is_noticed() -> None:
    recording = await recorded()
    other = replace(recording, header=replace(recording.header, seed=8))
    report = await run_replay(other, engine())
    assert {d.field for d in report.differences} == {"skipped.0.reason"}
    assert report.verdict is Verdict.DIFFERENT


async def test_an_engine_that_submits_nothing_is_different() -> None:
    recording = await recorded()

    def observing(parts: ReplayParts) -> FakeController:
        return engine()(replace(parts, mode=Mode.OBSERVE))

    report = await run_replay(recording, observing)
    assert report.verdict is Verdict.DIFFERENT
    assert report.submissions_replayed == 0
    missing = next(d for d in report.differences if d.kind == "submission")
    assert missing.recorded == "run-1-1"
    assert missing.replayed is None
    assert missing.frame_index is not None


async def test_an_engine_that_stops_early_breaks_a_rule() -> None:
    def quits(parts: ReplayParts) -> FakeController:
        controller = engine()(parts)
        controller.post(Command(CommandKind.QUIT))
        return controller

    report = await run_replay(await recorded(), quits)
    assert report.verdict is Verdict.VIOLATION
    assert "錄製檔結束前就停了" in report.violations[0]


async def test_an_incomplete_recording_is_never_called_the_same() -> None:
    whole = await recorded(frames=20)
    cut = replace(whole, records=whole.records[:-1], problems=("沒有結尾紀錄，錄製中途中斷",))
    report = await run_replay(cut, engine())
    assert report.verdict is Verdict.INCOMPLETE
    assert not report.complete
    assert report.decisions_compared == 0
    assert report.decisions_replayed == 20
    # Nor different, when the engine decides something else.
    assert (await run_replay(cut, engine(planner=FakePlanner(99)))).verdict is Verdict.INCOMPLETE


class BadPlanner(FakePlanner):
    def __init__(self, change: Callable[[Decision], Decision]) -> None:
        super().__init__()
        self._change = change

    def plan(self, context: PlanContext) -> Decision:
        return self._change(super().plan(context))


@pytest.mark.parametrize(
    ("change", "message"),
    [
        (lambda d: replace(d, frame_index=d.frame_index + 1), "不是依目前的影格"),
        (lambda d: replace(d, now_ms=0), "決策時間"),
        (lambda d: replace(d, intent=replace(d.intent, epochs=Epochs(session=1, map=0))), "舊的狀況"),
    ],
)
async def test_rules_that_always_hold_are_checked_on_incomplete_recordings_too(
    change: Callable[[Decision], Decision], message: str
) -> None:
    whole = await recorded(frames=4)
    cut = replace(whole, problems=("不完整",))
    report = await run_replay(cut, engine(planner=BadPlanner(change)))
    assert report.verdict is Verdict.VIOLATION
    assert message in report.violations[0]


def test_acting_on_half_a_frame_and_drinking_twice_break_a_rule() -> None:
    def seen(frame: Frame) -> CapturingRecorder:
        recorder = CapturingRecorder()
        recorder.frame(frame)
        return recorder

    intent = replace(full_intent(), epochs=full_frame().epochs)
    for bad in (replace(full_frame(), complete=False), replace(full_frame(), connected=False)):
        recorder = seen(bad)
        recorder.decision(Decision(0, 100, intent, ""))
        assert "不完整或已斷線" in recorder.violations[0]
        recorder.decision(Decision(0, 100, None, ""))
        assert "決策了兩次" in recorder.violations[1]

    recorder = seen(replace(full_frame(), tickets=()))
    ticket = replace(full_frame().tickets[0], operation_id="r-1", state=TicketState.UNKNOWN)
    recorder.submitted("r-1", intent, ticket)
    recorder.submitted("r-1", intent, ticket)  # asked again under the same id: fine
    assert recorder.violations == []
    recorder.submitted("r-2", intent, replace(ticket, operation_id="r-2"))
    assert "還沒有結果" in recorder.violations[0]
    # Once the first is settled the next may go.
    recorder = seen(full_frame())
    recorder.submitted("r-1", intent, ticket)
    recorder.frame(full_frame(1, 200))  # confirms r-1
    recorder.submitted("r-2", intent, replace(ticket, operation_id="r-2"))
    assert recorder.violations == []


async def test_no_settings_no_replay() -> None:
    recording = Recording((await recorded()).header, (FrameRecord(full_frame()),), ("沒有設定副本",))
    with pytest.raises(ReplayError):
        await run_replay(recording, engine())


async def test_nothing_to_compare_is_not_the_same() -> None:
    report = await run_replay(await recorded(commands=()), engine())
    assert report.verdict is Verdict.INCOMPLETE
    assert "沒有決策可以比較" in report.problems[0]


async def test_a_replay_opens_no_connection_and_shuts_the_engine_down(monkeypatch: pytest.MonkeyPatch) -> None:
    recording = await recorded()

    def refuse(*_: object, **__: object) -> None:
        raise AssertionError("no socket")

    # Not the class itself: the running event loop asks isinstance() of it to read its own wake-up pipe on Windows,
    # and without that it now and then sleeps through the end of a thread.
    monkeypatch.setattr(socket.socket, "__init__", refuse)
    with pytest.raises(AssertionError):
        socket.create_connection(("127.0.0.1", 9))
    made: list[FakeController] = []

    def build(parts: ReplayParts) -> FakeController:
        made.append(engine()(parts))
        return made[0]

    assert (await run_replay(recording, build)).ok
    assert made[0].shutdowns == 1


# --- on a screen -------------------------------------------------------------------------------


async def test_the_viewer_pauses_the_replay_not_the_engine() -> None:
    run = ReplayRun(await recorded(frames=20), engine(), paused=True)
    screen = run.controller
    await screen.start()
    for _ in range(3):
        assert await screen.step()
    assert (run.source.position, run.source.clock.now_ms()) == (0, 1000)
    assert screen.view().run_state is RunState.PAUSED
    assert screen.view().source is SourceKind.REPLAY

    screen.post(START)
    for _ in range(5):
        await screen.step()
    screen.post(PAUSE)
    before = run.source.clock.now_ms()
    await screen.step()
    assert run.source.clock.now_ms() == before
    assert run.report().verdict is Verdict.INCOMPLETE  # not at the end yet

    screen.post(Command(CommandKind.SET_MODE, "active"))
    assert "不能更改" in screen.view().log[-1].text
    screen.post(START)
    while await screen.step():
        pass
    assert screen.view().state_reason == "重播已播完"
    # Same verdict as without a screen.
    assert run.report().verdict is Verdict.SAME
    await screen.shutdown()
    await screen.shutdown()
    assert run.report().verdict is Verdict.SAME


async def test_stopped_by_the_viewer_there_is_no_verdict() -> None:
    run = ReplayRun(await recorded(frames=20), engine())
    await run.controller.start()
    await run.controller.step()
    run.controller.post(Command(CommandKind.STOP))
    assert not await run.controller.step()
    report = run.report()
    assert report.verdict is Verdict.INCOMPLETE
    assert "第 1 格，共 20 格" in report.problems[-1]
