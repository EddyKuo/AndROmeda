"""safety.keep_going: what paused by itself goes on by itself, what the player ended stays ended."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import command, frame, me, profile
from test_engine_lease import HELD, PAUSE, START, STOP, GrantingSink, OneLoader, Table, event, ran_out, table

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine import controller
from ro_agent.engine.comeback import Comeback
from ro_agent.engine.ports import Command, CommandKind, Grant, LeaseAnswer
from ro_agent.engine.types import ActionKind, DialogState, Epochs, Frame, ItemPick, MakeList, RunState

ON = {"safety": {"keep_going": True, "resume_after_sec": 5, "on_death": "respawn"}}


def slowly(changes: dict[int, dict[str, Any]], count: int = 60) -> list[Frame]:
    """One frame a second; what changes in one stays so, but for the events."""
    frames, now = [], {}
    for i in range(count):
        now = {**now, "events": (), **changes.get(i, {})}
        frames.append(replace(frame(i, **now), now_ms=i * 1000, observed_ms=i * 1000))
    return frames


async def running(frames: list[Frame], sink: GrantingSink | None = None, **more: Any) -> Table:
    run = await table(sink or GrantingSink(HELD), frames, **{"profile": profile(ON), **more})
    run.controller.post(command(START))
    await run.steps()
    assert run.state is RunState.RUNNING
    return run


async def at(run: Table, second: int) -> RunState:
    while (index := run.controller.view().frame_index) is not None and index < second:
        await run.steps()
    return run.state


TOUCH = {"events": (event("ManualTakeover", what="move"),)}


async def test_the_players_hand_ends_it_only_for_a_while() -> None:
    # Touched again at 8, so the five seconds count from there.
    run = await running(slowly({5: TOUCH, 8: TOUCH}))
    assert await at(run, 12) is RunState.PAUSED
    assert "自動繼續" in run.controller.view().state_reason
    assert await at(run, 15) is RunState.RUNNING
    assert [entry[0] for entry in run.commands] == [START, START]


async def test_a_player_who_goes_on_playing_is_not_disturbed() -> None:
    """Control is gone by then, so the game says only that somebody is there."""
    busy = {second: {"events": (event("PlayerActed", what="move"),)} for second in range(6, 30, 2)}
    run = await running(slowly({5: TOUCH, **busy}))
    assert await at(run, 32) is RunState.PAUSED
    assert await at(run, 36) is RunState.RUNNING


async def test_without_the_setting_it_stays_paused() -> None:
    run = await running(slowly({5: TOUCH}), profile=profile())
    assert await at(run, 55) is RunState.PAUSED and "自動繼續" not in run.controller.view().state_reason


@pytest.mark.parametrize("kind", [PAUSE, STOP])
async def test_the_player_can_end_the_wait(kind: CommandKind) -> None:
    run = await running(slowly({5: TOUCH}))
    await at(run, 7)
    run.controller.post(command(kind))
    assert await at(run, 55) is not RunState.RUNNING


async def test_an_emergency_stop_is_for_good() -> None:
    both = {"events": (event("ManualTakeover", what="other"), event("ControlChanged", reason="emergency"))}
    for changes in ({5: both}, {5: TOUCH, 7: {"events": (event("ControlChanged", reason="emergency"),)}}):
        run = await running(slowly(changes))
        assert await at(run, 55) is RunState.PAUSED


async def test_a_line_that_was_cut_goes_on_when_it_is_back() -> None:
    back = {"connected": True, "epochs": Epochs(session=2, map=2, control=1)}
    run = await running(slowly({5: {"connected": False}, 20: back}))
    assert await at(run, 19) is RunState.PAUSED
    assert await at(run, 25) is RunState.RUNNING


async def test_our_own_giving_back_of_the_control_does_not_end_the_wait() -> None:
    """The game tells of it a frame after the line was cut. Seen live: the run never went on."""
    given_back = {"events": (event("ControlChanged", reason="released"),)}
    back = {"connected": True, "epochs": Epochs(session=2, map=2, control=1)}
    run = await running(slowly({5: {"connected": False}, 6: given_back, 20: back}))
    assert await at(run, 19) is RunState.PAUSED
    assert await at(run, 25) is RunState.RUNNING


async def test_control_that_ran_out_is_told_when_the_line_is_cut() -> None:
    """It could not be asked for again at that moment, and then nothing was waited for any more."""
    gone = Epochs(session=1, map=1, control=2)
    told = {"connected": False, "events": (event("ControlChanged", reason="expired"),)}
    run = await running(slowly({5: {"epochs": gone}, 6: told, 20: {"connected": True}}))
    assert await at(run, 19) is RunState.PAUSED
    assert await at(run, 27) is RunState.RUNNING


async def test_another_map_and_other_rights() -> None:
    for epochs in (Epochs(session=1, map=9), Epochs(session=1, map=1, access=7)):
        run = await running(slowly({5: {"epochs": epochs}}))
        assert await at(run, 6) is RunState.PAUSED
        assert await at(run, 11) is RunState.RUNNING


async def test_a_window_left_open_counts_as_the_players_for_longer() -> None:
    dialog = DialogState(open=True, step=1, kind="next")
    run = await running(slowly({5: {**TOUCH, "dialog": dialog}}))
    assert await at(run, 20) is RunState.PAUSED
    assert await at(run, 28) is RunState.RUNNING
    run = await running(slowly({5: {**TOUCH, "dialog": dialog}, 10: {"dialog": None}}))
    assert await at(run, 17) is RunState.RUNNING


async def test_a_list_for_the_magnifier_left_open_is_ours() -> None:
    for kind, state in (("identify", RunState.RUNNING), ("card", RunState.PAUSED)):
        left = {"blocking_window": "item_pick", "item_pick": ItemPick(kind, (4,))}
        run = await running(slowly({5: {**TOUCH, **left}}))
        assert await at(run, 20) is state


async def test_a_list_for_arrows_left_open_is_ours() -> None:
    for kind, state in (("arrow", RunState.RUNNING), ("cooking", RunState.PAUSED)):
        left = {"blocking_window": "make_list", "make_list": MakeList(kind, (990,))}
        run = await running(slowly({5: {**TOUCH, **left}}))
        assert await at(run, 20) is state


async def test_the_dead_are_started_only_to_rise_again() -> None:
    dead = {**TOUCH, "own": me(alive=False, hp=0)}
    run = await running(slowly({5: dead}))
    run.controller._planner = RulePlanner()
    assert await at(run, 12) is RunState.RUNNING
    assert any(intent.kind is ActionKind.RESPAWN for _, intent in run.sink.given)
    left = profile({"safety": {**ON["safety"], "on_death": "pause"}})
    assert await at(await running(slowly({5: dead}), profile=left), 55) is RunState.PAUSED


async def test_after_as_many_deaths_as_the_player_allows_it_is_over() -> None:
    """Review 967: it was started again every five seconds, for ever, and lay there all the while."""
    dead = {"own": me(alive=False, hp=0), "events": (event("Death", key="1:1"),)}
    run = await running(slowly({5: dead}), profile=profile({**ON, "goal": {"max_deaths": 1}}))
    run.controller._planner = RulePlanner()
    assert await at(run, 40) is RunState.READY
    assert "已達上限 1 次" in run.controller.view().state_reason
    assert [entry[0] for entry in run.commands] == [START]


async def test_refused_it_asks_less_and_less_and_after_a_no_never() -> None:
    for reason, most in (("還沒連上遊戲", 5), ("玩家沒有同意", 1)):
        sink = GrantingSink(HELD)
        run = await running(slowly({5: TOUCH}), sink)
        await at(run, 6)
        sink.answer, before = LeaseAnswer(Grant.REFUSED, reason), sink.calls.count("ask 測試")
        await at(run, 55)
        assert 1 <= sink.calls.count("ask 測試") - before <= most and run.state is RunState.PAUSED


EXPIRED = {"events": (event("ControlChanged", reason="expired"),), "epochs": Epochs(session=1, map=1, control=2)}
BUSY = LeaseAnswer(Grant.REFUSED, "拿不到控制權：Timeout")


@pytest.mark.parametrize("answer", [BUSY, LeaseAnswer(Grant.REFUSED, "玩家沒有同意")])
async def test_refused_right_after_the_control_ran_out_it_asks_again(answer: LeaseAnswer) -> None:
    sink = GrantingSink(HELD)
    run = await running(slowly({5: EXPIRED}, 200), sink)
    sink.answer = answer
    assert await at(run, 100) is RunState.PAUSED
    sink.answer, asked = HELD, sink.calls.count("ask 測試")
    if answer is BUSY:
        # After 5, 10, 20, 40 seconds, so not a storm of questions.
        assert 4 <= asked <= 7 and await at(run, 190) is RunState.RUNNING
    else:
        assert asked == 2 and await at(run, 190) is RunState.PAUSED


async def test_the_player_ends_it_while_it_asks_again() -> None:
    stop = {"events": (event("ControlChanged", reason="emergency"),)}
    for second in (7, 30):  # while the question is open, and in the wait after a refusal
        sink = GrantingSink(HELD)
        run = await running(slowly({5: EXPIRED, second: stop}, 200), sink)
        sink.answer = LeaseAnswer(Grant.WAITING, "等遊戲") if second == 7 else BUSY
        await at(run, second + 2)
        sink.answer = HELD
        assert await at(run, 190) is RunState.PAUSED
    # What a person asked for is answered once.
    sink = GrantingSink(BUSY)
    run = await table(sink, slowly({}, 100), profile=profile(ON))
    run.controller.post(command(START))
    await at(run, 5)
    sink.answer = HELD
    assert await at(run, 90) is RunState.READY


async def test_an_operation_that_broke_on_the_way_out_is_not_sent_twice() -> None:
    sink = GrantingSink(HELD)
    submit, breaks = sink.submit, [True]

    async def broken(operation_id: str, intent: Any) -> Any:
        if breaks:
            breaks.pop()
            sink.given.append((operation_id, intent))
            raise OSError("x")
        return await submit(operation_id, intent)

    sink.submit = broken  # type: ignore[method-assign]
    run = await table(sink, slowly({}, 100), profile=profile(ON))
    run.controller.post(command(START))
    assert await at(run, 10) is RunState.PAUSED
    assert await at(run, 90) is RunState.RUNNING
    assert len(sink.given) == 1, "nobody knows whether the potion was drunk"


async def test_after_many_errors_of_ours_it_waits_longer() -> None:
    run = await running(slowly({}, 3000))
    plan, bad = run.planner.plan, {300, 600, 900, 1200, 1800}

    def broken(context: Any) -> Any:
        if context.frame.index in bad:
            raise ValueError("x")
        return plan(context)

    run.planner.plan = broken  # type: ignore[method-assign]
    assert await at(run, 1190) is RunState.RUNNING
    assert await at(run, 1400) is RunState.FAULTED
    assert await at(run, 1510) is RunState.RUNNING
    assert await at(run, 2110) is RunState.RUNNING


async def test_an_error_of_ours_is_survived_three_times() -> None:
    run = await running(slowly({}, 200))
    plan, fails = run.planner.plan, [True]

    def broken(context: Any) -> Any:
        if fails[0]:
            raise ValueError("x")
        return plan(context)

    run.planner.plan = broken  # type: ignore[method-assign]
    await at(run, 10)
    fails[0] = False
    assert await at(run, 30) is RunState.RUNNING
    fails[0] = True
    assert await at(run, 190) is RunState.FAULTED


async def test_control_taken_by_the_host_is_asked_for_again() -> None:
    frames = [replace(f, now_ms=f.index * 1000, observed_ms=f.index * 1000) for f in ran_out(5, 5, "revoked")]
    run = await running(frames)
    assert await at(run, 6) is RunState.PAUSED
    assert await at(run, 15) is RunState.RUNNING


@pytest.mark.parametrize(
    ("words", "said"),
    [
        ("disconnected: map: someone has already logged in with this ID", "帳號在別的地方登入"),
        ("disconnected: map: disconnected by a GM", "被 GM 中斷連線"),
    ],
)
async def test_a_line_that_a_person_has_cut_is_the_end(words: str, said: str) -> None:
    ended = {"events": (event("Disconnected", reason=words),)}
    back = {"connected": True, "epochs": Epochs(session=2, map=2, control=1)}
    # The game may tell why a frame after the line is gone.
    for changes in ({5: {"connected": False, **ended}}, {5: {"connected": False}, 6: ended}):
        run = await running(slowly({**changes, 20: back}))
        assert await at(run, 55) is RunState.PAUSED
        assert not run.controller.view().coming_back
        assert said in run.controller.view().state_reason


async def test_the_programs_own_first_start_is_asked_for_again() -> None:
    """A game that is still busy with its start may refuse the control. Nobody asked for it a second time."""
    sink = GrantingSink(BUSY)
    run = await table(sink, slowly({}, 200), profile=profile(ON))
    run.controller.post(Command(START, origin="system"))
    assert await at(run, 30) is RunState.READY
    assert run.controller.view().coming_back and "自動繼續" in run.controller.view().state_reason
    sink.answer = HELD
    assert await at(run, 60) is RunState.RUNNING
    # A person who says stop meanwhile ends it.
    sink = GrantingSink(BUSY)
    run = await table(sink, slowly({}, 200), profile=profile(ON))
    run.controller.post(Command(START, origin="system"))
    await at(run, 10)
    run.controller.post(command(STOP))
    sink.answer = HELD
    assert await at(run, 190) is RunState.READY


async def test_other_settings_do_not_end_the_wait_for_control() -> None:
    sink = GrantingSink(HELD)
    changes = {5 + 2 * i: {**EXPIRED, "epochs": Epochs(session=1, map=1, control=2 + i)} for i in range(6)}
    run = await running(slowly(changes, 200), sink, loader=OneLoader(profile(ON)))
    await at(run, 16)
    assert run.state is RunState.PAUSED
    run.controller.post(command(CommandKind.RELOAD))
    assert await at(run, 60) is RunState.RUNNING


@pytest.mark.parametrize("keeps_going", [True, False])
async def test_a_player_who_walks_is_not_disturbed_after_the_control_ran_out_often(keeps_going: bool) -> None:
    """The five seconds before control is asked for again were counted whatever the player did meanwhile."""
    often = {5 + 2 * i: {**EXPIRED, "epochs": Epochs(session=1, map=1, control=2 + i)} for i in range(6)}
    walks = {second: {"events": (event("PlayerActed", what="move"),)} for second in range(16, 30)}
    settings = profile(ON) if keeps_going else profile()
    run = await running(slowly({**often, **walks}, 100), profile=settings)
    assert await at(run, 33) is RunState.PAUSED
    assert ("自動繼續" in run.controller.view().state_reason) is keeps_going is run.controller.view().coming_back
    assert await at(run, 36) is (RunState.RUNNING if keeps_going else RunState.PAUSED)
    assert await at(run, 90) is run.state
    assert ("請按開始" in run.log) is not keeps_going


async def test_an_emergency_stop_ends_the_five_seconds_before_it_asks_again() -> None:
    often = {5 + 2 * i: {**EXPIRED, "epochs": Epochs(session=1, map=1, control=2 + i)} for i in range(6)}
    stop = {17: {"events": (event("ControlChanged", reason="emergency"),)}}
    run = await running(slowly({**often, **stop}, 100))
    assert await at(run, 90) is RunState.PAUSED and "5 秒後再繼續" in run.log
    assert not run.controller.view().coming_back


def goes_on_after(changes: Callable[[int], dict[str, Any]], wait_sec: int = 300) -> int | None:
    """In which second a wait is over that began with the first; one frame each second."""
    back = Comeback("no_target", None, wait_sec * 1000, 30_000, None)
    return next((s for s in range(2000) if back.see(frame(s, s * 1000, **changes(s)), True)), None)


def test_a_busy_computer_does_not_begin_the_wait_anew() -> None:
    """A frame without a whole state every now and then, and the wait of five minutes never ended."""
    assert goes_on_after(lambda s: {}) == 300
    assert goes_on_after(lambda s: {"complete": s % 60 != 50}) == 300
    assert goes_on_after(lambda s: {"own": me(alive=None if s % 60 == 50 else True)}) == 300
    # Not in such a frame: nobody knows how it looks now.
    assert goes_on_after(lambda s: {"complete": not 295 <= s < 310}) == 310


def test_a_map_that_comes_up_settles_before_it_goes_on() -> None:
    assert goes_on_after(lambda s: {"ready": s % 60 != 50}) == 300
    assert goes_on_after(lambda s: {"ready": not 295 <= s < 310}) == 312
    assert goes_on_after(lambda s: {"ready": s >= 10}, 3) == 13


@pytest.mark.parametrize("gone", [{"connected": False}, {"scene": "login"}, {"own": me(alive=False, hp=0)}])
def test_what_is_really_over_begins_the_wait_anew(gone: dict[str, Any]) -> None:
    back = Comeback("no_target", None, 300_000, 30_000, None)
    went = (s for s in range(2000) if back.see(frame(s, s * 1000, **(gone if s == 100 else {})), False))
    assert next(went) == 401


BACK = {"connected": True, "epochs": Epochs(session=2, map=2, control=1)}


def once_broken(run: Table) -> None:
    plan, fails = run.planner.plan, [True]

    def broken(context: Any) -> Any:
        if fails:
            fails.clear()
            raise ValueError("x")
        return plan(context)

    run.planner.plan = broken  # type: ignore[method-assign]


async def test_start_does_not_take_the_coming_back_away() -> None:
    """Who pressed start while we were about to go on was left standing for good; who did nothing was better off."""
    # An error of ours: start is what would have come by itself a few seconds later.
    run = await running(slowly({}, 100))
    once_broken(run)
    await at(run, 6)
    assert run.state is RunState.FAULTED
    run.controller.post(command(START))
    assert await at(run, 8) is RunState.RUNNING
    # The line is cut: start cannot be done now, and is done when it is back.
    run = await running(slowly({5: {"connected": False}, 20: BACK}))
    await at(run, 10)
    run.controller.post(command(START))
    assert await at(run, 12) is RunState.PAUSED and "尚未連線" in run.controller.view().state_reason
    assert await at(run, 30) is RunState.RUNNING


@pytest.mark.parametrize("mode", ["active", "observe"])
async def test_another_mode_is_no_word_about_going_on(mode: str) -> None:
    run = await running(slowly({5: TOUCH}))
    await at(run, 7)
    run.controller.post(command(CommandKind.SET_MODE, mode))
    assert await at(run, 20) is RunState.RUNNING


@pytest.mark.parametrize("fault", [True, False])
@pytest.mark.parametrize("pressed", [PAUSE, STOP, START, None])
async def test_nothing_is_promised_that_will_not_come(fault: bool, pressed: CommandKind | None) -> None:
    run = await running(slowly({} if fault else {5: TOUCH}))
    if fault:
        once_broken(run)
    await at(run, 7)
    if pressed is not None:
        run.controller.post(command(pressed))
    for second in range(8, 40):
        await at(run, second)
        view = run.controller.view()
        assert view.coming_back or "自動繼續" not in view.state_reason
    assert (run.state is RunState.RUNNING) is (pressed in (START, None))


async def test_a_no_in_the_game_takes_the_promise_away() -> None:
    sink = GrantingSink(HELD)
    run = await running(slowly({5: TOUCH}), sink)
    await at(run, 7)
    sink.answer = LeaseAnswer(Grant.REFUSED, "玩家沒有同意")
    assert await at(run, 40) is RunState.PAUSED
    assert "自動繼續" not in run.controller.view().state_reason


async def test_a_frame_that_could_not_be_had_is_survived(monkeypatch: pytest.MonkeyPatch) -> None:
    """The step then said that the source had ended: nobody asked it again until a key was pressed."""
    monkeypatch.setattr(controller, "SOURCE_AGAIN_SEC", 0, raising=False)
    for keeps_going in (True, False):
        run = await running(slowly({}, 100), profile=profile(ON) if keeps_going else profile())
        await at(run, 5)
        source, fails = run.controller._source, [True] * 3
        next_frame = source.next_frame

        async def broken(next_frame: Any = next_frame, fails: list[bool] = fails) -> Any:
            if fails:
                fails.pop()
                raise ValueError("x")
            return await next_frame()

        source.next_frame = broken  # type: ignore[method-assign]
        assert await run.controller.step() is keeps_going
        assert run.state is RunState.FAULTED
        assert await at(run, 30) is (RunState.RUNNING if keeps_going else RunState.FAULTED)
        assert run.log.count("內部的錯誤（ValueError") == 1


async def test_the_same_error_in_every_frame_is_told_once() -> None:
    run = await running(slowly({5: TOUCH}, 100))

    def broken(*_: Any) -> None:
        raise ValueError("x")

    run.planner.see = broken  # type: ignore[method-assign]
    await run.steps(20)
    assert run.state is RunState.FAULTED
    assert run.log.count("內部的錯誤（ValueError") == 1


async def test_an_error_before_the_frame_does_not_spin() -> None:
    """The step came back at once without a frame, thousands of times a second."""
    sink = GrantingSink(HELD)
    run = await running(slowly({5: TOUCH}, 100), sink)

    def broken(*_: Any) -> LeaseAnswer:
        raise ValueError("x")

    sink.ask = broken  # type: ignore[method-assign]
    before = run.controller.view().frame_index or 0
    await run.steps(30)
    assert run.state is RunState.FAULTED and run.controller.view().frame_index == before + 30
