from __future__ import annotations

import asyncio
import random
import threading
from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import (
    ARROW,
    PORING,
    WHITE,
    FakeSink,
    FixedPlanner,
    ListRecorder,
    ScriptSource,
    command,
    damage,
    frame,
    item,
    me,
    monster,
    potion_intent,
    profile,
    ticket,
)

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.profile import STEP_IS_GONE, ConfigError, LoadedProfile, Problem
from ro_agent.engine.controller import STILL_SO_MS, Controller
from ro_agent.engine.ports import CommandKind, PlanContext
from ro_agent.engine.ticket_book import TicketBook
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    Frame,
    GameEvent,
    Intent,
    Mode,
    Priority,
    RunState,
    Skipped,
    SourceKind,
    SourceRef,
    Ticket,
    TicketState,
)
from ro_agent.engine.view import ConfigDiff

START, PAUSE, STOP = CommandKind.START, CommandKind.PAUSE, CommandKind.STOP


class Loader:
    def __init__(self, *results: LoadedProfile | Exception) -> None:
        self.results = list(results)
        self.asked: list[str | None] = []
        self.threads: set[int] = set()
        self.gate: threading.Event | None = None

    def load(self, name: str | None) -> LoadedProfile:
        self.asked.append(name)
        self.threads.add(threading.get_ident())
        if self.gate is not None:
            assert self.gate.wait(5)
        result = self.results.pop(0)
        if isinstance(result, Exception):
            raise result
        return result

    def names(self) -> tuple[str, ...]:
        return ("測試",)


def build(frames: list[Frame] | ScriptSource, **more: Any) -> Controller:
    values: dict[str, Any] = {
        "source": frames if isinstance(frames, ScriptSource) else ScriptSource(frames),
        "sink": FakeSink(),
        "planner": FixedPlanner(potion_intent()),
        "profile": profile(),
        "run_id": "t",
        "mode": Mode.ACTIVE,
        **more,
    }
    return Controller(**values)


async def running(controller: Controller) -> Controller:
    await controller.start()
    controller.post(command(START))
    return controller


def frames(count: int, **more: Any) -> list[Frame]:
    return [frame(i, **more) for i in range(count)]


# --- when something may be sent --------------------------------------------------------------------


@pytest.mark.parametrize("start", [True, False])
@pytest.mark.parametrize("mode", [Mode.ACTIVE, Mode.OBSERVE])
@pytest.mark.parametrize("force", [True, False])
async def test_only_a_running_active_run_submits(start: bool, mode: Mode, force: bool) -> None:
    sink = FakeSink()
    controller = build(frames(3), sink=sink, mode=mode, force_observe=force)
    await controller.start()
    if start:
        controller.post(command(START))
    await controller.step()
    assert bool(sink.given) == (start and mode is Mode.ACTIVE and not force)


async def test_a_sink_that_cannot_dispatch_is_asked_all_the_same() -> None:
    """A replay sink compares what it is given with the recording."""
    sink = FakeSink(can_dispatch=False)
    controller = await running(build(ScriptSource(frames(2), kind=SourceKind.REPLAY), sink=sink))
    await controller.step()
    assert [operation for operation, _ in sink.given] == ["t-0001"]


async def test_operation_ids_count_up_and_are_never_used_again() -> None:
    def done(operation_id: str, intent: Intent) -> Ticket:
        return Ticket(operation_id, "m", intent.kind, TicketState.CONFIRMED, dict(intent.args))

    sink = FakeSink(done)
    controller = await running(build(frames(6), sink=sink))
    for step in range(6):
        if step == 3:
            controller.post(command(STOP))
            controller.post(command(START))
        await controller.step()
    assert [operation for operation, _ in sink.given] == [f"t-{n:04d}" for n in range(1, 7)]


async def test_one_operation_per_frame_and_none_for_a_repeated_frame() -> None:
    walk = Intent(ActionKind.MOVE_TO, {"x": 1, "y": 1}, Priority.MOVE, "走", "測試", Epochs())
    source = ScriptSource(frames(1), ends=False)
    sink = FakeSink(lambda op, i: Ticket(op, "m", i.kind, TicketState.CONFIRMED, dict(i.args)))
    recorder = ListRecorder()
    controller = await running(build(source, sink=sink, planner=FixedPlanner(walk), recorder=recorder))
    for _ in range(5):
        assert await controller.step()
    assert len(sink.given) == 1 and recorder.kinds().count("frame") == 1


@pytest.mark.parametrize(
    "closing", [command(PAUSE), command(STOP), command(CommandKind.SET_MODE, "observe"), command(CommandKind.QUIT)]
)
async def test_the_gate_closes_the_moment_a_command_is_posted(closing: Any) -> None:
    """Posted while a frame is on its way in, so before the step that would send."""
    source, sink = ScriptSource(frames(3)), FakeSink()
    controller = await running(build(source, sink=sink))
    give = source.next_frame

    async def late() -> Frame | None:
        controller.post(closing)
        return await give()

    source.next_frame = late  # type: ignore[method-assign]
    await controller.step()
    assert controller.view().decision is not None and controller.view().decision.intent is not None  # type: ignore[union-attr]
    assert sink.given == []


async def test_pause_and_stop_release_control_and_stop_the_clock_of_the_source() -> None:
    source, sink = ScriptSource(frames(9)), FakeSink()
    controller = await running(build(source, sink=sink))
    await controller.step()
    assert source.running
    controller.post(command(PAUSE))
    await controller.step()
    assert not source.running and sink.calls == ["cancel_unsent", "release"]
    assert controller.view().run_state is RunState.PAUSED
    controller.post(command(START))
    await controller.step()
    assert controller.view().run_state is RunState.RUNNING
    controller.post(command(STOP))
    await controller.step()
    assert controller.view().run_state is RunState.READY and controller.view().decision is None


# --- locks ---------------------------------------------------------------------------------------


@pytest.mark.parametrize("state", [TicketState.SENT, TicketState.TIMED_OUT, TicketState.UNKNOWN])
async def test_the_lock_outlives_pause_stop_and_reload(state: TicketState) -> None:
    sink = FakeSink(lambda op, i: Ticket(op, "m", i.kind, state, dict(i.args)))
    source = ScriptSource(frames(12), kind=SourceKind.MOCK)
    controller = await running(build(source, sink=sink, loader=Loader(profile(name="新的"))))
    await controller.step()
    for doing in (PAUSE, START, STOP, START, CommandKind.RELOAD):
        controller.post(command(doing))
        await controller.step()
    await controller.step()
    assert len(sink.given) == 1
    # The settings wait for the books.
    view = controller.view()
    assert view.profile_name == "測試" and "等 1 筆花費有結果就換上" in view.config_warnings[0]
    assert [t.operation_id for t in view.open_tickets] == ["t-0001"]


async def test_what_waits_for_the_lock_is_told_once() -> None:
    """In every frame it was, and after twenty seconds nothing else was left of the log."""
    sink = FakeSink(lambda op, i: Ticket(op, "m", i.kind, TicketState.UNKNOWN, dict(i.args)))
    controller = await running(build(frames(30), sink=sink))
    for _ in range(20):
        await controller.step()
    assert len(sink.given) == 1
    assert len([line for line in controller.view().log if "先等上一個動作" in line.text]) == 1


async def test_the_lock_opens_with_the_answer() -> None:
    seen = frames(5)
    seen[2] = replace(seen[2], tickets=(ticket(state=TicketState.CONFIRMED, updated_ms=200),))
    sink = FakeSink(lambda op, i: Ticket(op, "m", i.kind, TicketState.SENT, dict(i.args)))
    seen[2] = replace(seen[2], tickets=(replace(seen[2].tickets[0], operation_id="t-0001"),))
    controller = await running(build(seen, sink=sink))
    for _ in range(4):
        await controller.step()
    assert [op for op, _ in sink.given] == ["t-0001", "t-0002"]
    assert controller.view().stats.items_used == {WHITE: 1}


async def test_a_submission_that_fails_may_have_gone_out() -> None:
    def broken(operation_id: str, intent: Intent) -> Ticket:
        raise OSError("斷了")

    sink = FakeSink(broken)
    controller = await running(build(frames(5), sink=sink))
    await controller.step()
    view = controller.view()
    assert view.run_state is RunState.PAUSED and view.open_tickets[0].state is TicketState.UNKNOWN
    controller.post(command(START))
    await controller.step()
    assert len(sink.given) == 1


async def test_a_late_ticket_updates_the_books_but_starts_nothing() -> None:
    late = ticket(state=TicketState.CONFIRMED, operation_id="t-0001", updated_ms=100)
    seen = [frame(0), frame(1, tickets=(late,)), frame(2, tickets=(late,)), frame(3)]
    sink = FakeSink()
    controller = await running(build(seen, sink=sink))
    await controller.step()
    controller.post(command(STOP))
    for _ in range(3):
        await controller.step()
    view = controller.view()
    assert view.run_state is RunState.READY and len(sink.given) == 1
    assert view.open_tickets == () and view.recent_tickets[-1].state is TicketState.CONFIRMED
    # Told twice, counted once.
    assert view.stats.items_used == {WHITE: 1}


def test_the_book_takes_no_step_back() -> None:
    book = TicketBook()
    book.apply([ticket(state=TicketState.SENT)])
    assert book.apply([ticket(state=TicketState.QUEUED)]) == []
    assert book.expire(10_000)[0].ticket.state is TicketState.TIMED_OUT
    assert book.apply([ticket(state=TicketState.SENT, updated_ms=10_000)]) == []
    assert book.expire(1_000_000) == [] and book.consumption_open == 1
    assert book.apply([ticket(state=TicketState.CONFIRMED)])[0].old is TicketState.TIMED_OUT
    assert book.apply([ticket(state=TicketState.UNKNOWN)]) == [] and book.open == ()


def test_a_lost_walk_is_let_go_but_a_lost_cast_is_not() -> None:
    book = TicketBook()
    walk = ticket(ActionKind.MOVE_TO, TicketState.UNKNOWN, "a", x=1, y=1)
    cast = ticket(ActionKind.CAST_UNIT, TicketState.UNKNOWN, "b", skill_id=46)
    book.apply([walk, cast])
    ground = Intent(ActionKind.CAST_GROUND, {"skill_id": 47}, Priority.COMBAT, "", "", Epochs())
    assert book.blocked(ground) == cast
    assert book.blocked(Intent(ActionKind.MOVE_TO, walk.args, Priority.MOVE, "", "", Epochs())) is None
    book.expire(10_000)
    assert [t.operation_id for t in book.open] == ["b"]


# --- what ends a run at once ---------------------------------------------------------------------

BASE = Epochs(session=1, map=1, control=1)


@pytest.mark.parametrize(
    ("change", "halt"),
    [
        ({"events": (GameEvent(1, "ManualTakeover", 100),)}, "manual_takeover"),
        ({"own": me(alive=False, hp=0)}, "death"),
        ({"events": (GameEvent(1, "Death", 100),)}, "death"),
        ({"connected": False}, "disconnected"),
        ({"epochs": replace(BASE, control=2)}, "manual_takeover"),
        ({"epochs": replace(BASE, map=2)}, "map_changed"),
        ({"epochs": replace(BASE, session=2)}, "session_changed"),
        ({"epochs": replace(BASE, generation=2)}, "reconnected"),
        ({"epochs": replace(BASE, access=2)}, "access_changed"),
    ],
)
async def test_interruptions_send_nothing_and_wait_for_start(change: dict[str, Any], halt: str) -> None:
    """263 §15: the player moves in the very frame in which something would have been sent."""
    done = FakeSink(lambda op, i: Ticket(op, "m", i.kind, TicketState.CONFIRMED, dict(i.args)))
    planner = FixedPlanner(potion_intent())
    after = {k: v for k, v in change.items() if k == "epochs"}
    seen = [frame(0), frame(1, **change), frame(2, **after), frame(3, **after)]
    controller = await running(build(seen, sink=done, planner=planner))
    await controller.step()
    await controller.step()
    view = controller.view()
    assert view.run_state is RunState.PAUSED and view.decision is not None and view.decision.halt == halt
    assert len(done.given) == 1 and halt in planner.resets
    await controller.step()
    assert len(done.given) == 1
    controller.post(command(START))
    await controller.step()
    assert len(done.given) == 2


async def test_start_is_refused_while_dead_or_offline() -> None:
    for seen in (frame(0, own=me(alive=False)), frame(0, connected=False)):
        controller = build([seen, frame(1, own=seen.self, connected=seen.connected)])
        await controller.start()
        await controller.step()
        controller.post(command(START))
        await controller.step()
        assert controller.view().run_state is RunState.READY
        assert "不能開始" in " ".join(entry.text for entry in controller.view().log)


async def test_a_reached_goal_stops_and_other_halts_pause() -> None:
    for halt, state in (("goal_reached", RunState.READY), ("no_supply", RunState.PAUSED)):
        controller = await running(build(frames(2), planner=FixedPlanner(halt=halt)))
        await controller.step()
        assert controller.view().run_state is state


async def test_an_error_of_our_own_needs_a_reset() -> None:
    class Broken(FixedPlanner):
        def plan(self, context: Any) -> Decision:
            raise RuntimeError("壞了")

    sink = FakeSink()
    controller = await running(build(frames(5), sink=sink, planner=Broken()))
    assert await controller.step()
    assert controller.view().run_state is RunState.FAULTED and "release" in sink.calls
    controller.post(command(START))
    await controller.step()
    assert controller.view().run_state is RunState.FAULTED
    controller.post(command(STOP))
    await controller.step()
    assert controller.view().run_state is RunState.READY


async def test_the_end_of_the_source_and_going_on_after_it() -> None:
    source = ScriptSource(frames(1))
    controller = await running(build(source))
    assert await controller.step()
    assert not await controller.step()
    assert controller.view().run_state is RunState.READY
    assert not await controller.step()
    source.frames.append(frame(1))
    assert await controller.step()


# --- settings ------------------------------------------------------------------------------------


def differences(old: LoadedProfile, new: LoadedProfile) -> list[ConfigDiff]:
    return [ConfigDiff("name", old.name, new.name)]


async def test_reload_shows_what_changed_and_an_error_keeps_the_old() -> None:
    bad = ConfigError([Problem("要寫成百分比", SourceRef("control/config.yaml", 23, 5))])
    loader = Loader(profile(name="二"), bad, OSError("磁碟"), profile(name="三"))
    planner, recorder = FixedPlanner(), ListRecorder()
    source = ScriptSource(frames(9), kind=SourceKind.MOCK)
    controller = await running(build(source, loader=loader, planner=planner, diff=differences, recorder=recorder))
    await controller.step()
    assert loader.asked == []

    async def reload() -> Any:
        controller.post(command(CommandKind.RELOAD))
        await controller.step()
        return controller.view()

    view = await reload()
    assert view.profile_name == "二" and view.config_diff == (ConfigDiff("name", "測試", "二"),)
    assert planner.contexts[-1].profile.name == "二" and planner.contexts[-1].frame.epochs.profile == 1
    assert view.run_state is RunState.RUNNING
    # Off the event loop, and landing on the very next frame.
    assert threading.get_ident() not in loader.threads
    kinds = recorder.kinds()
    at = kinds.index("command", kinds.index("command") + 1)
    assert kinds[at : at + 3] == ["command", "profile", "frame"] and recorder.seen[at][3] == 1

    view = await reload()
    assert view.profile_name == "二" and view.config_diff == ()
    assert view.config_errors == ("control/config.yaml 第 23 行第 5 欄：要寫成百分比",)
    view = await reload()
    assert "磁碟" in view.config_errors[0]
    view = await reload()
    assert view.config_errors == () and view.config_diff == (ConfigDiff("name", "二", "三"),)
    assert loader.asked == ["測試", "二", "二", "二"]


@pytest.mark.parametrize("at_once", [True, False])
async def test_a_request_that_fails_leaves_none_of_those_before_it(at_once: bool) -> None:
    """It said that the old settings stay, and took those of the request before as soon as the potion was drunk."""
    seen = frames(40)
    planner, sink, recorder = FixedPlanner(potion_intent()), FakeSink(), ListRecorder()
    loader = Loader(profile(name="乙"), ConfigError([Problem("寫錯了", None)]), profile(name="丁"))
    source = ScriptSource(seen)
    parts = {"sink": sink, "planner": planner, "recorder": recorder, "loader": loader, "wait_for_load": at_once}
    controller = await running(build(source, **parts))
    await controller.step()
    planner.intent = None

    async def choose(name: str, until: Callable[[], Any]) -> None:
        controller.post(command(CommandKind.SELECT_PROFILE, name))
        for _ in range(9):
            await controller.step()
            if until():
                return
            await asyncio.sleep(0.01)
        raise AssertionError(controller.view().log[-3:])

    await choose("乙", lambda: controller.view().config_held)
    await choose("丙", lambda: controller.view().config_errors == ("寫錯了",))
    held = controller.view().config_held
    done = ticket(state=TicketState.CONFIRMED, operation_id="t-0001")
    source.frames[source.at] = replace(source.frames[source.at], tickets=(done,))
    for _ in range(4):
        await controller.step()
    view = controller.view()
    assert view.open_tickets == () and view.profile_name == "測試" and held is None
    assert [entry[1] for entry in recorder.seen if entry[0] == "profile"] == ["測試"]
    assert [line.text for line in view.log if line.category == "設定"][-1] == "沿用原本的設定"
    # The next one counts again.
    await choose("丁", lambda: controller.view().profile_name == "丁")


async def test_a_request_that_fails_does_not_give_back_what_the_one_before_took() -> None:
    sink, planner = FakeSink(), FixedPlanner(potion_intent())
    less = profile({"mode": "observe"}, name="乙")
    loader = Loader(less, ConfigError([Problem("寫錯了", None)]))
    active = profile({"mode": "active"})
    controller = await running(
        build(frames(9), sink=sink, planner=planner, loader=loader, profile=active, wait_for_load=True)
    )
    await controller.step()
    controller.post(command(CommandKind.SELECT_PROFILE, "乙"))
    await controller.step()
    assert controller.view().mode is Mode.OBSERVE and sink.calls == ["cancel_unsent", "release"]
    controller.post(command(CommandKind.SELECT_PROFILE, "丙"))
    await controller.step()
    view = controller.view()
    assert (view.mode, view.profile_name, view.config_held) == (Mode.OBSERVE, "測試", None)


async def test_a_reload_after_another_map_was_chosen_forgets_the_step_in_use() -> None:
    told = Problem("沒有「弓箭單人練功＋pay_fild02」這一段練功路線", SourceRef("設定.yaml", 16, 5), STEP_IS_GONE)
    gone = ConfigError([told])
    loader = Loader(gone, profile(name="全自動"))
    first = profile(name="全自動＠弓箭單人練功＋pay_fild02")
    controller = await running(
        build(ScriptSource(frames(9), kind=SourceKind.MOCK), planner=FixedPlanner(), loader=loader, profile=first)
    )
    await controller.step()
    controller.post(command(CommandKind.RELOAD))
    await controller.step()
    view = controller.view()
    assert loader.asked == [first.name, "全自動"]
    assert view.profile_name == "全自動" and view.config_errors == ()


async def test_a_live_reload_holds_up_neither_frames_nor_a_stop() -> None:
    loader = Loader(profile(name="二"))
    loader.gate = threading.Event()
    recorder = ListRecorder()
    controller = await running(build(frames(40), loader=loader, recorder=recorder))
    controller.post(command(CommandKind.RELOAD))
    for _ in range(3):
        await controller.step()
    controller.post(command(STOP))
    await controller.step()
    assert controller.view().run_state is RunState.READY and controller.view().profile_name == "測試"
    # Told only when it takes effect, so that a replay swaps on the same frame.
    assert "reload" not in [entry[1] for entry in recorder.seen if entry[0] == "command"]
    controller._book.apply([ticket(state=TicketState.CONFIRMED, operation_id="t-0001")])
    loader.gate.set()
    for _ in range(30):
        await asyncio.sleep(0.01)
        await controller.step()
        if controller.view().profile_name == "二":
            break
    assert controller.view().profile_name == "二"
    at = next(i for i, entry in enumerate(recorder.seen) if entry[0:2] == ("command", CommandKind.RELOAD))
    assert recorder.seen[at + 1][0] == "profile"


async def test_what_only_the_player_can_change_is_told_once() -> None:
    class Full:
        def plan(self, context: PlanContext) -> Decision:
            # A decision that ends sooner does not come to the rule.
            full = (Skipped("已經滿級", "不會再升", loud=True),) if context.frame.index == 2 else ()
            passed = (*full, Skipped("撿東西", "太遠"))
            return Decision(context.frame.index, context.frame.now_ms, None, "找怪", passed)

        def reset(self, reason: str) -> None: ...

        def see(self, tickets: Any, now_ms: int) -> None: ...

    controller = await running(build(frames(12), planner=Full()))
    for _ in range(6):
        await controller.step()
    told = [line.text for line in controller.view().log]
    assert sum("已經滿級：不會再升" in line for line in told) == 1 and not any("太遠" in line for line in told)
    # It stays in sight; not for ever, for the player may have changed the settings meanwhile.
    assert controller.view().to_do == ("不會再升",)
    controller._loud["不會再升"] -= STILL_SO_MS + 60_000
    assert controller.view().to_do == ()


async def test_other_settings_wished_for_in_every_frame_are_read_once() -> None:
    """Seen live: the planner said the same in each frame, each time it was read anew and what had been read was thrown
    away: a chaser stood in Prontera for 290 seconds, to the end of the run."""

    class Wishes:
        def plan(self, context: PlanContext) -> Decision:
            return Decision(context.frame.index, context.frame.now_ms, None, "換設定", profile="別的")

        def reset(self, reason: str) -> None: ...

        def see(self, tickets: Any, now_ms: int) -> None: ...

    other = replace(profile(), name="別的")
    loader = Loader(*[other] * 20)
    loader.gate = threading.Event()
    controller = await running(build(frames(12), planner=Wishes(), loader=loader, wait_for_load=False))
    for _ in range(4):
        await controller.step()
        await asyncio.sleep(0.05)
    assert loader.asked == ["別的"]
    loader.gate.set()
    for _ in range(4):
        await asyncio.sleep(0.05)
        await controller.step()
    assert controller.view().profile_name == "別的"


async def test_reload_without_files_says_so() -> None:
    controller = await running(build(frames(3)))
    controller.post(command(CommandKind.RELOAD))
    await controller.step()
    assert "沒有可重載" in controller.view().config_errors[0]


ACTIVE_FILE = {"mode": "active"}


async def test_force_observe_beats_every_way_to_active() -> None:
    sink = FakeSink()
    loader = Loader(profile(ACTIVE_FILE, name="甲"), profile(ACTIVE_FILE, name="乙"))
    controller = await running(
        build(frames(9), sink=sink, mode=None, profile=profile(ACTIVE_FILE), force_observe=True, loader=loader)
    )
    for doing in (
        command(CommandKind.SET_MODE, "active"),
        command(CommandKind.RELOAD),
        command(CommandKind.SELECT_PROFILE, "乙"),
    ):
        controller.post(doing)
        await controller.step()
        await asyncio.sleep(0.02)
        await controller.step()
        assert controller.view().mode is Mode.OBSERVE
    assert controller.view().profile_name == "乙"
    assert sink.given == []


async def test_the_mode_of_the_file() -> None:
    assert build([], mode=None).view().mode is Mode.OBSERVE
    assert build([], mode=None, profile=profile(ACTIVE_FILE)).view().mode is Mode.ACTIVE

    async def after(first: LoadedProfile, new: LoadedProfile, kind: CommandKind, mode: Mode) -> Mode:
        source = ScriptSource(frames(4), kind=SourceKind.MOCK)
        # An open ticket holds the swap; the mode must not wait for it.
        sink = FakeSink()
        controller = await running(build(source, sink=sink, mode=mode, profile=first, loader=Loader(new)))
        await controller.step()
        controller.post(command(kind))
        await controller.step()
        return controller.view().mode

    active, observe = profile(ACTIVE_FILE), profile()
    reload, select = CommandKind.RELOAD, CommandKind.SELECT_PROFILE
    # Taken back in the file: at once. Never written there: a reload does not undo the player's own switch.
    assert await after(active, observe, reload, Mode.ACTIVE) is Mode.OBSERVE
    assert await after(observe, observe, reload, Mode.ACTIVE) is Mode.ACTIVE
    assert await after(observe, observe, select, Mode.ACTIVE) is Mode.OBSERVE
    # More power never comes from a file while running.
    assert await after(observe, active, reload, Mode.OBSERVE) is Mode.OBSERVE
    assert await after(observe, active, select, Mode.OBSERVE) is Mode.OBSERVE


async def test_switching_to_observe_takes_effect_with_a_ticket_open() -> None:
    walk = Intent(ActionKind.MOVE_TO, {"x": 1, "y": 1}, Priority.MOVE, "走", "測試", Epochs())
    sink = FakeSink(lambda op, i: Ticket(op, "m", i.kind, TicketState.NO_OP, dict(i.args)))
    controller = await running(build(frames(6), sink=sink, planner=FixedPlanner(walk)))
    await controller.step()
    controller.post(command(CommandKind.SET_MODE, "observe"))
    await controller.step()
    view = controller.view()
    assert len(sink.given) == 1 and view.mode is Mode.OBSERVE and view.run_state is RunState.RUNNING
    assert sink.calls == ["cancel_unsent", "release"] and view.decision is not None and view.decision.intent
    controller.post(command(CommandKind.SET_MODE, "nonsense"))
    await controller.step()
    assert controller.view().mode is Mode.OBSERVE


async def test_what_the_loader_warns_of_is_shown() -> None:
    told = (Problem("已經沒有這個選項", SourceRef("control/config.yaml", 3)),)
    controller = build([], profile=replace(profile(), warnings=told))
    assert any("control/config.yaml" in text and "沒有這個選項" in text for text in controller.view().config_warnings)


# --- time, stats, view -----------------------------------------------------------------------------


async def test_time_and_stats_stand_still_while_paused() -> None:
    seen = [frame(i, own=me(base_exp=1000 + i * 10)) for i in range(20)]
    controller = await running(build(seen, planner=FixedPlanner()))
    for _ in range(5):
        await controller.step()
    controller.post(command(PAUSE))
    for _ in range(8):
        await controller.step()
    paused = controller.view().stats
    assert paused.active_ms == 400 and paused.base_exp_gained == 40
    controller.post(command(START))
    for _ in range(3):
        await controller.step()
    later = controller.view().stats
    # Frame 12 was the last one before the start; what was gained by hand in between is not ours.
    assert later.active_ms == 700 and later.base_exp_gained == 60
    controller.post(command(STOP))
    controller.post(command(START))
    await controller.step()
    assert controller.view().stats.active_ms == 100


async def test_kills_need_evidence() -> None:
    a, b, c = monster("1:1"), monster("2:1"), monster("3:1", engaged_by_others=True)
    dead = tuple(GameEvent(9, "Death", 0, key) for key in ("1:1", "2:1", "3:1"))
    seen = [
        frame(
            0, units=(a, b, c), events=(damage("self", "1:1"), damage("self", "3:1"), damage("self", "2:1", miss=True))
        ),
        # Gone out of sight is not killed.
        frame(1, units=(b, c), events=(GameEvent(5, "UnitLost", 0, "1:1"),)),
        frame(2, units=(a, b, c), events=dead),
        frame(3, units=(replace(a, alive=False),), events=dead),
        # The same key on the next map is a new monster, but we have not hit it.
        frame(4, units=(a,), events=dead),
    ]
    controller = await running(build(seen, planner=FixedPlanner()))
    kills = []
    for _ in seen:
        await controller.step()
        kills.append(controller.view().stats.kills)
    assert kills == [0, 0, 1, 1, 1]


async def rates_of(owns: list[Any], planner: FixedPlanner | None = None) -> list[int | None]:
    """One kill every 20 seconds."""
    seen = []
    for i, own in enumerate(owns):
        key = f"{i}:1"
        hits = (damage("self", key), GameEvent(2, "Death", 0, key))
        seen.append(frame(i, i * 20_000, own=own, units=(monster(key),), events=hits))
    controller = await running(build(seen, planner=planner or FixedPlanner()))
    rates = []
    for _ in seen:
        await controller.step()
        rates.append(controller.view().stats.base_exp_per_hour)
    return rates


async def test_the_rate_is_there_after_a_minute() -> None:
    planner = FixedPlanner()
    rates = await rates_of([me(base_exp=1000 + 100 * i) for i in range(12)], planner)
    assert rates[:3] == [None] * 3 and rates[3:] == [18_000] * 9
    assert planner.contexts[-1].counters[f"kills:{PORING}"] == 12


async def test_the_rate_goes_on_over_a_level() -> None:
    """Who levels fast saw no number at all: every level began the five minutes anew."""

    def grown(i: int) -> Any:
        # 100 with every kill, and 250 to a level.
        return me(base_level=50 + 100 * i // 250, base_exp=100 * i % 250, base_exp_next=250)

    assert (await rates_of([grown(i) for i in range(20)]))[3:] == [18_000] * 17


async def test_a_level_that_is_told_before_its_numbers() -> None:
    before = [me(base_exp=100 * i, base_exp_next=500) for i in range(5)]
    told = me(base_level=51, base_exp=400, base_exp_next=500)
    after = [me(base_level=51, base_exp=100 * i, base_exp_next=900) for i in range(1, 4)]
    controller = await running(build([frame(i, own=own) for i, own in enumerate([*before, told, *after])]))
    for _ in range(9):
        await controller.step()
    assert controller.view().stats.base_exp_gained == 800


async def test_the_ammunition_in_the_view() -> None:
    bag = (item(ARROW, 100, 1), item(ARROW, 20, 2))
    for on, expected in ((ARROW, 120), (0, 0), (None, None)):
        controller = build([frame(0, own=me(ammo_item_id=on), bag=bag)])
        assert controller.view().ammo_count is None and controller.view().data_age_ms is None
        await controller.start()
        await controller.step()
        assert controller.view().ammo_count == expected


async def test_the_log_is_bounded_and_does_not_repeat_itself() -> None:
    controller = await running(build(frames(400), planner=FixedPlanner(halt=None)))
    for _ in range(400):
        await controller.step()
    assert [entry.category for entry in controller.view().log].count("決策") == 1
    for _ in range(400):
        controller.post(command(CommandKind.SET_MODE, "nonsense"))
    await controller.step()
    assert len(controller.view().log) == 200


class WaitingPlanner(FixedPlanner):
    """One wait after another: a short one, then a long one that counts down."""

    def plan(self, context: PlanContext) -> Decision:
        now = context.frame.now_ms
        seconds = 90 - now // 1000
        text = "等待票據" if now < 1_000 else "接近" if now < 2_000 else f"買不到箭；{seconds} 秒後再試"
        return replace(super().plan(context), intent=None, reason=text)


async def test_a_long_wait_is_in_the_log() -> None:
    """The log ended with the last ticket while the run waited in town, and looked like a run that hangs."""
    script = [frame(i, now_ms=i * 250) for i in range(120)]
    controller = await running(build(script, planner=WaitingPlanner()))
    for _ in range(120):
        await controller.step()
    said = [entry.text for entry in controller.view().log if entry.category == "決策"]
    assert said == ["等待票據", "買不到箭；85 秒後再試"]


@pytest.mark.parametrize(("file", "told"), [("設定.yaml", "（設定.yaml 第 12 行）"), ("presets/player.yaml", "")])
async def test_the_log_names_the_line_that_the_player_wrote(file: str, told: str) -> None:
    wanted = replace(potion_intent(), source=SourceRef(file, 12))
    controller = await running(build([frame()], planner=FixedPlanner(wanted)))
    await controller.step()
    said = [entry.text for entry in controller.view().log if entry.category == "決策"]
    assert said == [f"決定{wanted.label}：測試{told}"]


# --- recording and the end -------------------------------------------------------------------------


async def test_the_recorder_is_told_in_order() -> None:
    recorder = ListRecorder()
    controller = await running(build(frames(2), recorder=recorder))
    await controller.step()
    kinds = recorder.kinds()
    assert kinds == ["profile", "state", "command", "state", "frame", "decision", "submitted"]
    assert recorder.seen[2] == ("command", START, None, 0)
    await controller.step()
    # What the sink gave back is in the next frame, so a recording has everything the planner saw.
    seen: Frame = recorder.seen[-2][1]
    assert [t.operation_id for t in seen.tickets] == ["t-0001"]


async def test_shutdown_twice_and_with_a_stop_waiting() -> None:
    source, sink, recorder = ScriptSource(frames(5)), FakeSink(), ListRecorder()
    controller = await running(build(source, sink=sink, recorder=recorder))
    await controller.step()
    controller.post(command(STOP))
    await controller.shutdown()
    await controller.shutdown()
    assert recorder.closed == 1 and source.closed == 1 and "release" in sink.calls
    assert ("command", STOP, None, 1) in recorder.seen
    assert not await controller.step() and len(sink.given) == 1
    assert controller.view().run_state is RunState.DISABLED


async def test_shutdown_goes_on_when_a_part_fails() -> None:
    class Bad(FakeSink):
        async def release(self) -> None:
            raise OSError("沒回應")

    recorder = ListRecorder()
    controller = await running(build(frames(2), sink=Bad(), recorder=recorder))
    await controller.step()
    await controller.shutdown()
    assert recorder.closed == 1
    assert any("釋放控制失敗" in entry.text for entry in controller.view().log)


async def test_shutdown_before_start_and_quit() -> None:
    recorder = ListRecorder()
    await build([], recorder=recorder).shutdown()
    assert recorder.closed == 1
    controller = await running(build(frames(3)))
    controller.post(command(CommandKind.QUIT))
    assert not await controller.step()
    assert controller.view().run_state is RunState.READY


# --- whatever the order ----------------------------------------------------------------------------


@pytest.mark.parametrize("seed", range(40))
async def test_never_two_of_a_kind_open_whatever_happens(seed: int) -> None:
    """A planner that asks for a potion on every frame, and commands and answers in random order."""
    dice = random.Random(seed)
    open_: dict[str, Ticket] = {}
    ids: list[str] = []
    wrong: list[str] = []
    closed = False
    news: list[Ticket] = []

    def answer(operation_id: str, intent: Intent) -> Ticket:
        # Collected, not asserted: the controller takes an exception from here for a lost connection.
        if closed:
            wrong.append(f"{operation_id} sent although a pause or stop had been asked for")
        if open_:
            wrong.append(f"{operation_id} sent while {[*open_]} is open")
        if operation_id in ids:
            wrong.append(f"{operation_id} used twice")
        ids.append(operation_id)
        if dice.random() < 0.1:
            open_[operation_id] = ticket(state=TicketState.UNKNOWN, operation_id=operation_id)
            raise ConnectionError
        given = ticket(state=dice.choice([TicketState.QUEUED, TicketState.SENT]), operation_id=operation_id)
        open_[operation_id] = given
        return given

    source = ScriptSource([], ends=False, kind=dice.choice([SourceKind.MOCK, SourceKind.LIVE]))
    loader = Loader(*[profile(name=str(i)) for i in range(400)])
    controller = await running(build(source, sink=FakeSink(answer), loader=loader))
    for index in range(300):
        for known in list(open_.values()):
            state = dice.choice([None, None, None, *TicketState])
            if state is None:
                continue
            told = replace(known, state=state, updated_ms=index * 100)
            news.append(told)
            if dice.random() < 0.3:
                news.append(told)
            if not told.open:
                del open_[known.operation_id]
        source.frames.append(frame(index, tickets=tuple(news)))
        news.clear()
        closed = False
        for _ in range(dice.choice([0, 0, 0, 1, 2])):
            kind = dice.choice([START, START, START, PAUSE, STOP, CommandKind.RELOAD])
            controller.post(command(kind))
            closed = kind in (PAUSE, STOP) or (closed and kind is not START)
        await controller.step()
    assert wrong == []
    assert len(ids) > 5
    await controller.shutdown()


async def test_the_rule_planner_and_the_controller_drink_once() -> None:
    settings = profile({"recovery_items": [{"item": "白色藥水", "hp_below": "45%"}]})
    sink = FakeSink()
    controller = await running(build(frames(30, own=me(hp=420)), sink=sink, planner=RulePlanner(), profile=settings))
    for _ in range(30):
        await controller.step()
    assert [intent.kind for _, intent in sink.given] == [ActionKind.USE_ITEM]


# --- another character ------------------------------------------------------------------------------


def of(name: str | None, index: int, session: int, **more: Any) -> Frame:
    epochs = Epochs(session=session, map=session, control=1)
    return frame(index, own=me(name=name, zeny=more.pop("zeny", None)), epochs=epochs, **more)


async def test_another_character_starts_with_nothing_of_the_one_before() -> None:
    sink = FakeSink(lambda op, intent: Ticket(op, "m", intent.kind, TicketState.UNKNOWN, dict(intent.args)))
    planner = FixedPlanner(potion_intent())
    recorder = ListRecorder()
    late = ticket(state=TicketState.UNKNOWN, operation_id="t-0001", updated_ms=350)
    script = [
        of("甲", 0, 1, zeny=1_000_000),
        of("甲", 1, 1, zeny=1_000_000),
        of(None, 2, 2),
        of("乙", 3, 2, zeny=10),
        of("乙", 4, 2, zeny=10, tickets=(late,)),
    ]
    controller = await running(build(script, sink=sink, planner=planner, recorder=recorder))
    await controller.step()
    assert controller.view().open_tickets
    for _ in script[1:4]:
        await controller.step()
    view = controller.view()
    assert view.run_state is RunState.READY and "換" in view.state_reason
    assert not view.open_tickets and view.stats.zeny_spent == 0 and view.stats.active_ms == 0
    assert planner.resets[-1] == "scenario"
    # In a recording both names read the same, so a replay is told.
    assert ("command", CommandKind.SELECT_SCENARIO, None, 3) in recorder.seen
    controller.post(command(START))
    await controller.step()
    # The potion of the one before keeps nobody from drinking now.
    assert [op for op, _ in sink.given] == ["t-0001", "t-0002"]
    assert recorder.seen[-3][1].tickets == ()


async def test_what_a_character_left_open_is_open_again_when_they_are_back() -> None:
    sink = FakeSink(lambda op, intent: Ticket(op, "m", intent.kind, TicketState.UNKNOWN, dict(intent.args)))
    recorder = ListRecorder()
    script = [of("甲", 0, 1), of("乙", 1, 2), of("甲", 2, 3), of("甲", 3, 3)]
    controller = await running(build(script, sink=sink, recorder=recorder))
    for _ in script[:3]:
        await controller.step()
    controller.post(command(START))
    await controller.step()
    assert [op for op, _ in sink.given] == ["t-0001"]
    # The frame tells it, so that a replay knows it too.
    told = next(entry[1] for entry in recorder.seen if entry[0] == "frame" and entry[1].index == 2)
    assert [t.operation_id for t in told.tickets] == ["t-0001"]


async def test_an_answer_for_a_character_that_is_away_is_kept_for_them() -> None:
    sink = FakeSink(lambda op, intent: Ticket(op, "m", intent.kind, TicketState.UNKNOWN, dict(intent.args)))
    done = ticket(state=TicketState.CONFIRMED, operation_id="t-0001", updated_ms=150)
    script = [of("甲", 0, 1), of("乙", 1, 2), of("乙", 2, 2, tickets=(done,)), of("甲", 3, 3), of("甲", 4, 3)]
    controller = await running(build(script, sink=sink))
    for _ in script[:4]:
        await controller.step()
    controller.post(command(START))
    await controller.step()
    assert [op for op, _ in sink.given] == ["t-0001", "t-0002"]


@pytest.mark.parametrize("state", [TicketState.CONFIRMED, TicketState.REJECTED, TicketState.UNKNOWN])
async def test_how_an_order_ended_is_heard_by_the_one_who_gave_it(state: TicketState) -> None:
    """965 R2-05: when it ended while somebody else was played, nobody ever heard of it."""
    sink = FakeSink(lambda op, intent: Ticket(op, "m", intent.kind, TicketState.UNKNOWN, dict(intent.args)))
    done = ticket(state=state, operation_id="t-0001", updated_ms=150)
    # Told twice, and once more by somebody who has not heard yet.
    news = [(), (), (done,), (done,), (replace(done, state=TicketState.UNKNOWN, updated_ms=120),), (), ()]
    script = [of("乙" if 0 < i < 5 else "甲", i, 1 + (i > 0) + (i > 4), tickets=told) for i, told in enumerate(news)]
    recorder = ListRecorder()
    controller = await running(build(script, sink=sink, recorder=recorder))
    for _ in script:
        await controller.step()
    seen = [entry[1] for entry in recorder.seen if entry[0] == "frame"]
    assert [[(t.operation_id, t.state) for t in frame.tickets] for frame in seen if frame.index] == [
        [], [], [], [], [("t-0001", state)], []
    ]  # fmt: skip
    assert len(controller.view().open_tickets) == (state is TicketState.UNKNOWN)


async def test_the_same_character_again_keeps_the_run() -> None:
    script = [of("甲", 0, 1, zeny=1000), of(None, 1, 2), of("甲", 2, 2, zeny=400)]
    controller = await running(build(script, planner=FixedPlanner(replace(potion_intent(), kind=ActionKind.SHOP_BUY))))
    for _ in script:
        await controller.step()
    view = controller.view()
    # Paid just before the link went: it still counts.
    assert view.run_state is RunState.PAUSED and view.stats.zeny_spent == 600 and view.open_tickets


async def test_what_is_known_of_the_plan_before_is_not_told_again() -> None:
    note, other = Problem("轉了不能復原"), Problem("只在新的方案裡")
    controller = build([], profile=replace(profile(), warnings=(note,)))
    await controller.start()
    controller.swap_profile(replace(profile(), warnings=(note, other)))
    told = [line.text for line in controller.view().log if line.category == "設定"]
    assert sum("轉了不能復原" in text for text in told) == 1 and sum("只在新的方案裡" in text for text in told) == 1
    assert len(controller.view().config_warnings) == 2
