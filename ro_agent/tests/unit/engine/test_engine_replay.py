"""Recordings of the engine alone: what a recorded run did has to come out the same again."""

from __future__ import annotations

from pathlib import Path

from engine_fakes import FakeSink, ScriptSource, frame, me, profile

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Epochs, Frame, Mode, RunState, SourceKind, Ticket, TicketState
from ro_agent.telemetry.format import load_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts, ReplayRun, Verdict


async def test_a_run_with_two_characters_replays_the_same(tmp_path: Path) -> None:
    """Both names read the same in the file, and what one left open comes back with them."""
    settings = profile({"recovery_items": [{"item": "白色藥水", "hp_below": "50%"}]})

    def of(index: int, name: str, session: int) -> Frame:
        epochs = Epochs(session=session, map=session, control=1)
        return frame(index, own=me(name=name, hp=300), epochs=epochs)

    who = [("甲", 1)] * 3 + [("乙", 2)] * 4 + [("甲", 3)] * 4
    source = ScriptSource([of(index, name, session) for index, (name, session) in enumerate(who)])
    sink = FakeSink(lambda op, intent: Ticket(op, "m", intent.kind, TicketState.UNKNOWN, dict(intent.args)))
    recorder = JsonlRecorder(tmp_path / "two.jsonl", RunInfo("two", settings, SourceKind.LIVE, Mode.ACTIVE))
    controller = Controller(
        source=source,
        sink=sink,
        planner=RulePlanner(),
        profile=settings,
        run_id="two",
        mode=Mode.ACTIVE,
        recorder=recorder,
    )
    await controller.start()
    for _ in who:
        controller.post(Command(CommandKind.START))
        await controller.step()
    await controller.shutdown()
    # One potion for each, and no second one for the first when they are back.
    assert len(sink.given) == 2
    assert recorder.status.path is not None and recorder.status.complete
    recording = load_recording(recorder.status.path)
    report = await ReplayRun(recording, _again).finish()
    assert report.verdict is Verdict.SAME, report


async def test_who_falls_too_often_pauses_and_goes_on_the_same_again(tmp_path: Path) -> None:
    settings = profile({"safety": {"on_death": "wait"}, "goal": {"max_deaths": 0}})
    frames = [frame(i, i * 1_000, own=me() if i % 2 else me(hp=0, alive=False)) for i in range(26)]
    recorder = JsonlRecorder(tmp_path / "fell.jsonl", RunInfo("fell", settings, SourceKind.LIVE, Mode.ACTIVE))
    controller = Controller(
        source=ScriptSource(frames),
        sink=FakeSink(),
        planner=RulePlanner(),
        profile=settings,
        run_id="fell",
        mode=Mode.ACTIVE,
        recorder=recorder,
    )
    await controller.start()
    controller.post(Command(CommandKind.START))
    paused_at: list[int] = []
    for index, seen in enumerate(frames):
        before = controller.view().run_state
        if before is RunState.PAUSED and seen.self.alive is False:
            # Raised in the frame before: nobody can go on while lying there.
            controller.post(Command(CommandKind.START))
        await controller.step()
        if before is RunState.RUNNING and controller.view().run_state is RunState.PAUSED:
            assert "5 分鐘內倒下 5 次" in controller.view().state_reason
            paused_at.append(index)
    await controller.shutdown()
    # The fifth fall, and five more after going on.
    assert len(paused_at) == 2 and paused_at[1] - paused_at[0] >= 10, paused_at
    assert recorder.status.path is not None and recorder.status.complete
    report = await ReplayRun(load_recording(recorder.status.path), _again).finish()
    assert report.verdict is Verdict.SAME, report


def _again(parts: ReplayParts) -> Controller:
    return Controller(
        source=parts.source,
        sink=parts.sink,
        planner=RulePlanner(),
        profile=parts.profile,
        run_id=parts.run_id,
        loader=parts.loader,
        recorder=parts.recorder,
        mode=parts.mode,
    )
