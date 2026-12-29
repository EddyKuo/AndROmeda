"""The engine where the game has a say: control that must be granted, settings it must accept, slow answers."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import (
    WHITE,
    FakeSink,
    FixedPlanner,
    ListRecorder,
    ScriptSource,
    command,
    frame,
    me,
    potion_intent,
    profile,
    ticket,
)

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import CommandKind, Grant, LeaseAnswer, LeasedSink
from ro_agent.engine.reasons import code_of, explain
from ro_agent.engine.resume import ASK_AGAIN_LIMIT
from ro_agent.engine.state_store import StateStore
from ro_agent.engine.ticket_book import ANSWER_MS, TicketBook
from ro_agent.engine.types import (
    ActionKind,
    Epochs,
    Frame,
    GameEvent,
    Intent,
    Mode,
    PartyMember,
    Priority,
    RunState,
    Ticket,
    TicketState,
)
from ro_agent.rules.resources import amount_of, item_key

START, PAUSE, STOP, RELOAD = CommandKind.START, CommandKind.PAUSE, CommandKind.STOP, CommandKind.RELOAD
HELD = LeaseAnswer(Grant.HELD)
WAITING = LeaseAnswer(Grant.WAITING, "等玩家在遊戲裡同意")


class GrantingSink(FakeSink):
    """Says what the test tells it to, and notes what it was asked."""

    def __init__(self, asked: LeaseAnswer = WAITING, adopted: LeaseAnswer = HELD) -> None:
        super().__init__()
        self.lease = "無"
        self.answer, self.adoption = asked, adopted
        self.fit: Callable[[LoadedProfile], LoadedProfile] = lambda profile: profile

    def ask(self, profile: LoadedProfile) -> LeaseAnswer:
        self.calls.append(f"ask {profile.name}")
        return self.answer

    def fitted(self, profile: LoadedProfile) -> LoadedProfile:
        return self.fit(profile)

    def adopt(self, profile: LoadedProfile) -> LeaseAnswer:
        self.calls.append(f"adopt {profile.name}")
        return self.adoption

    async def observe(self) -> None:
        self.calls.append("observe")


class OneLoader:
    def __init__(self, result: LoadedProfile | Exception) -> None:
        self.result = result

    def load(self, name: str | None) -> LoadedProfile:
        if isinstance(self.result, Exception):
            raise self.result
        return self.result

    def names(self) -> tuple[str, ...]:
        return ("測試",)


class Table:
    def __init__(self, sink: FakeSink, frames: list[Frame] | None = None, **more: Any) -> None:
        self.sink, self.told = sink, ListRecorder()
        self.planner = FixedPlanner(potion_intent())
        values: dict[str, Any] = {"mode": Mode.ACTIVE, "profile": profile(), **more}
        self.controller = Controller(
            source=ScriptSource(frames or [frame(i) for i in range(40)]),
            sink=sink,
            planner=self.planner,
            run_id="t",
            recorder=self.told,
            **values,
        )

    async def steps(self, count: int = 1) -> None:
        for _ in range(count):
            await self.controller.step()

    @property
    def state(self) -> RunState:
        return self.controller.view().run_state

    @property
    def commands(self) -> list[tuple[Any, ...]]:
        return [entry[1:] for entry in self.told.seen if entry[0] == "command"]

    @property
    def log(self) -> str:
        return "\n".join(line.text for line in self.controller.view().log)


async def table(sink: FakeSink, frames: list[Frame] | None = None, **more: Any) -> Table:
    made = Table(sink, frames, **more)
    await made.controller.start()
    await made.steps()
    return made


def test_only_a_sink_with_a_lease_counts_as_one() -> None:
    assert isinstance(GrantingSink(), LeasedSink) and not isinstance(FakeSink(), LeasedSink)


# --- control ------------------------------------------------------------------------------------


async def test_nothing_starts_before_it_is_granted() -> None:
    sink = GrantingSink()
    run = await table(sink)
    run.controller.post(command(START))
    await run.steps(3)
    assert (run.state, run.controller.view().state_reason) == (RunState.READY, "等玩家在遊戲裡同意")
    assert not sink.given and not run.commands
    sink.answer = HELD
    await run.steps()
    assert run.state is RunState.RUNNING and len(sink.given) == 1
    # Told when it took effect, or a replay would start too early.
    assert run.commands == [(START, None, 4)]


async def test_a_run_starts_with_what_is_permitted() -> None:
    sink = GrantingSink(HELD)
    less = replace(profile(), name="少一項")
    sink.fit = lambda _: less
    run = await table(sink)
    run.controller.post(command(START))
    await run.steps(2)
    assert run.state is RunState.RUNNING and "ask 少一項" in sink.calls and "ask 測試" not in sink.calls
    # A replay gets the settings at the same place, and the mode that they would take down.
    assert [entry[0] for entry in run.commands] == [CommandKind.SELECT_PROFILE, CommandKind.SET_MODE, START]
    assert run.log.count("已套用「少一項」") == 1


async def test_new_settings_come_in_with_what_is_permitted() -> None:
    sink = GrantingSink(HELD)
    new, less = replace(profile(), name="新的"), replace(profile(), name="少一項")
    run = await table(sink, loader=OneLoader(new), wait_for_load=True)
    sink.fit = lambda asked: less if asked is new else asked
    run.controller.post(command(RELOAD))
    await run.steps(2)

    assert "adopt 少一項" in sink.calls and "adopt 新的" not in sink.calls
    assert run.controller.view().profile_name == "少一項"


async def test_a_refusal_is_told_and_asked_once() -> None:
    sink = GrantingSink(LeaseAnswer(Grant.REFUSED, "玩家沒有同意"))
    run = await table(sink)
    run.controller.post(command(START))
    await run.steps(4)
    assert (run.state, run.controller.view().state_reason) == (RunState.READY, "不能開始：玩家沒有同意")
    assert sink.calls.count("ask 測試") == 1 and not sink.given and not run.commands


@pytest.mark.parametrize("kind", [PAUSE, STOP])
async def test_the_wish_is_taken_back(kind: CommandKind) -> None:
    sink = GrantingSink()
    run = await table(sink)
    run.controller.post(command(START))
    await run.steps()
    run.controller.post(command(kind))
    await run.steps()
    assert "release" in sink.calls
    sink.answer = HELD
    await run.steps(3)
    assert run.state is not RunState.RUNNING and not sink.given


async def test_what_cannot_start_is_not_asked_for() -> None:
    sink = GrantingSink(HELD)
    run = await table(sink, [frame(i, own=me(alive=False, hp=0)) for i in range(5)])
    run.controller.post(command(START))
    await run.steps(2)
    assert "不能開始：角色已倒下" in run.log and run.state is RunState.READY and not sink.calls


@pytest.mark.parametrize("more", [{"mode": Mode.OBSERVE}, {"force_observe": True}])
async def test_looking_on_needs_no_control(more: dict[str, Any]) -> None:
    sink = GrantingSink()
    run = await table(sink, **more)
    run.controller.post(command(START))
    await run.steps(3)
    assert run.state is RunState.RUNNING and not sink.given and "ask 測試" not in sink.calls


async def test_the_mode_changes_under_way() -> None:
    sink = GrantingSink()
    run = await table(sink, mode=Mode.OBSERVE)
    run.controller.post(command(START))
    await run.steps()
    run.controller.post(command(CommandKind.SET_MODE, "active"))
    await run.steps(2)
    assert run.controller.view().mode is Mode.OBSERVE and not sink.given
    sink.answer = HELD
    await run.steps()
    assert run.controller.view().mode is Mode.ACTIVE and sink.given
    run.controller.post(command(CommandKind.SET_MODE, "observe"))
    await run.steps()
    assert run.controller.view().mode is Mode.OBSERVE and sink.calls[-2:] == ["release", "observe"]


# --- settings -----------------------------------------------------------------------------------


async def reloaded(adoption: LeaseAnswer, result: LoadedProfile | Exception) -> Table:
    run = await table(GrantingSink(HELD, adoption), loader=OneLoader(result), wait_for_load=True)
    run.controller.post(command(RELOAD))
    await run.steps()
    return run


async def test_new_settings_wait_for_the_game() -> None:
    run = await reloaded(WAITING, profile(name="新的"))
    await run.steps(2)
    view = run.controller.view()
    assert view.profile_name == "測試" and not run.commands
    sink = run.sink
    assert isinstance(sink, GrantingSink)
    sink.adoption = HELD
    await run.steps()
    assert run.controller.view().profile_name == "新的"
    # The command comes right before the settings it brought, and on the same frame.
    entries = [entry for entry in run.told.seen if entry[0] in ("command", "profile")]
    assert entries[-2:] == [("command", RELOAD, None, 4), ("profile", "新的", 1)]


async def test_an_end_nobody_knows_is_for_the_player_to_settle() -> None:
    """Waiting for it here would keep the old settings for good: only the game can ask the player about it."""
    lost = ticket(ActionKind.ALLOCATE_STAT, TicketState.UNKNOWN, stat="pow", amount=1)
    sink = GrantingSink(HELD, WAITING)
    frames = [frame(0), frame(1, tickets=(lost,)), *(frame(i) for i in range(2, 40))]
    run = await table(sink, frames, loader=OneLoader(profile(name="新的")), wait_for_load=True)
    await run.steps()
    run.controller.post(command(RELOAD))
    await run.steps(3)
    view = run.controller.view()
    assert "adopt 新的" in sink.calls and view.profile_name == "測試"
    assert view.config_held is not None and "在遊戲的面板按「繼續」" in view.config_held
    assert run.log.count("在遊戲的面板按「繼續」") == 1
    sink.adoption = HELD
    await run.steps()
    assert run.controller.view().profile_name == "新的"


async def test_the_game_turns_new_settings_down() -> None:
    run = await reloaded(LeaseAnswer(Grant.REFUSED, "超過支出上限"), profile(name="新的"))
    view = run.controller.view()
    assert view.profile_name == "測試" and view.config_errors == ("遊戲沒有接受新設定：超過支出上限",)
    assert run.commands == [(RELOAD, None, 1)]
    await run.steps(3)
    assert run.sink.calls.count("adopt 新的") == 1


WRONG = ConfigError([Problem("寫錯了", None)])


class TellingLoader(OneLoader):
    """Notes what it is told of the settings it has read."""

    def __init__(self, result: LoadedProfile | Exception) -> None:
        super().__init__(result)
        self.told: list[str] = []

    def used(self) -> None:
        self.told.append("used")

    def put_back(self) -> None:
        self.told.append("put back")


async def test_settings_shown_to_the_game_are_taken_back_when_a_later_request_fails() -> None:
    """The game may have taken them already, and would refuse every order that is given under the old ones."""
    sink, loader = GrantingSink(HELD, WAITING), TellingLoader(profile(name="乙"))
    run = await table(sink, loader=loader, wait_for_load=True)
    run.controller.post(command(RELOAD))
    await run.steps(2)
    assert sink.calls == ["adopt 乙"] * 2
    loader.result = WRONG
    run.controller.post(command(RELOAD))
    sink.calls.clear()
    await run.steps(2)
    sink.adoption = HELD
    await run.steps(3)
    assert run.controller.view().profile_name == "測試" and loader.told == ["put back"]
    # Until the game agrees, and then no more. The first is from before the command was read.
    assert sink.calls == ["adopt 乙", *["adopt 測試"] * 3]
    assert run.commands == [(RELOAD, None, 3)] and "已套用" not in run.log


async def test_later_settings_take_the_place_of_those_shown_to_the_game() -> None:
    sink, loader = GrantingSink(HELD, WAITING), TellingLoader(profile(name="乙"))
    run = await table(sink, loader=loader, wait_for_load=True)
    run.controller.post(command(RELOAD))
    await run.steps(2)
    loader.result = profile(name="丙")
    run.controller.post(command(RELOAD))
    await run.steps()
    sink.adoption = HELD
    sink.calls.clear()
    await run.steps(3)
    assert run.controller.view().profile_name == "丙"
    assert sink.calls == ["adopt 丙"] and loader.told == ["used"]


async def test_the_game_hears_again_what_holds_after_it_turned_settings_down() -> None:
    sink, loader = GrantingSink(HELD, LeaseAnswer(Grant.REFUSED, "超過支出上限")), TellingLoader(profile(name="乙"))
    run = await table(sink, loader=loader, wait_for_load=True)
    run.controller.post(command(RELOAD))
    await run.steps(4)
    assert loader.told == ["put back"]
    assert sink.calls == ["adopt 乙", "adopt 測試"]
    assert "遊戲沒有接受原本的設定：超過支出上限" in run.log


async def test_settings_with_a_mistake_never_reach_the_game() -> None:
    run = await reloaded(HELD, ConfigError([Problem("寫錯了", None)]))
    assert run.controller.view().config_errors and run.commands == [(RELOAD, None, 1)]
    assert not any(call.startswith("adopt") for call in run.sink.calls)


# --- what ends a run ------------------------------------------------------------------------------


def event(kind: str, **data: Any) -> GameEvent:
    return GameEvent(1, kind, 100, None, data)


def interruption(events: tuple[GameEvent, ...], **epochs: int) -> str | None:
    store = StateStore()
    store.new_run()
    store.accept(frame(0))
    assert store.interruption(frame(0)) is None
    changed = frame(1, epochs=replace(Epochs(session=1, map=1, control=1), **epochs), events=events)
    store.accept(changed)
    found = store.interruption(changed)
    return None if found is None else f"{found.code} {found.reason}"


def test_a_run_started_while_the_map_loads_belongs_to_the_map_that_comes() -> None:
    def seen(*frames: tuple[bool | None, int, int]) -> list[str | None]:
        store, found = StateStore(), []
        store.new_run()
        for index, (ready, on_map, session) in enumerate(frames):
            now = frame(index, epochs=Epochs(session=session, map=on_map, control=1), ready=ready)
            store.accept(now)
            why = store.interruption(now)
            found.append(None if why is None else why.code)
        return found

    assert seen((False, 2, 1), (False, 3, 1), (True, 3, 1)) == [None, None, None]
    # Once it is there, another one is a surprise, also when that one is told as loading first.
    assert seen((False, 2, 1), (True, 2, 1), (False, 2, 1), (False, 3, 1))[-1] == "map_changed"
    assert seen((True, 2, 1), (False, 3, 1))[-1] == "map_changed"
    # It excuses the map and nothing else.
    assert seen((False, 2, 1), (False, 3, 2))[-1] == "session_changed"


def test_our_own_journey_goes_on() -> None:
    planned, sudden = event("MapChanged", expected=True), event("MapChanged", expected=False)
    assert interruption((planned,), map=2) is None
    for events in ((), (sudden,), (planned, sudden), (event("MapChanged"),)):
        assert (interruption(events, map=2) or "").startswith("map_changed")
    # It excuses the map and nothing else.
    assert (interruption((planned,), map=2, session=2) or "").startswith("session")
    assert (interruption((planned, event("ManualTakeover", what="move")), map=2) or "").startswith("manual_takeover")


@pytest.mark.parametrize(
    ("reason", "text"),
    [
        ("expired", "逾時"),
        # The host's own window says why: over the spending limit, paused there, or a permission taken away.
        ("revoked", "RO Agent 面板"),
        ("emergency", "緊急停止"),
        ("takeover", "玩家手動"),
        ("other", "控制權"),
    ],
)
def test_who_took_the_control(reason: str, text: str) -> None:
    assert text in (interruption((event("ControlChanged", reason=reason),), control=2) or "")


def ran_out(first: int, last: int, reason: str = "expired") -> list[Frame]:
    """The control moves on in each of the frames ``first`` to ``last``."""
    told = (event("ControlChanged", reason=reason),)
    return [
        frame(
            i,
            epochs=Epochs(session=1, map=1, control=1 + min(max(i - first + 1, 0), last - first + 1)),
            events=told if first <= i <= last else (),
        )
        for i in range(80)
    ]


@pytest.mark.parametrize(("reason", "text"), [("expired", "控制權逾時"), ("released", "決策停頓太久")])
async def test_control_that_ran_out_is_asked_for_again(reason: str, text: str) -> None:
    sink = GrantingSink(HELD)
    run = await table(sink, ran_out(5, 5, reason))
    run.controller.post(command(START))
    await run.steps(4)
    sink.answer = WAITING
    await run.steps(3)
    assert run.state is RunState.PAUSED and text in run.log
    sink.answer = HELD
    await run.steps()
    assert run.state is RunState.RUNNING and [entry[0] for entry in run.commands] == [START, START]


def told_later(after: int, reason: str) -> list[Frame]:
    """The number moves in frame 5, the reason comes ``after`` frames later."""
    frames = ran_out(5, 5, reason)
    frames[5 + after] = replace(frames[5 + after], events=frames[5].events)
    frames[5] = replace(frames[5], events=())
    return frames


async def test_the_reason_may_come_after_the_loss() -> None:
    run = await table(GrantingSink(HELD), told_later(2, "expired"))
    run.controller.post(command(START))
    await run.steps(12)
    assert "控制權已失效" in run.log and "控制權逾時" in run.log
    assert run.state is RunState.RUNNING and [entry[0] for entry in run.commands] == [START, START]


async def test_a_takeover_told_late_is_no_reason_to_go_on() -> None:
    run = await table(GrantingSink(HELD), told_later(2, "emergency"))
    run.controller.post(command(START))
    await run.steps(12)
    assert run.state is RunState.PAUSED and "緊急停止" in run.log


async def test_the_reason_no_longer_matters_when_the_player_paused() -> None:
    run = await table(GrantingSink(HELD), told_later(4, "expired"))
    run.controller.post(command(START))
    await run.steps(6)
    run.controller.post(command(PAUSE))
    await run.steps(8)
    assert run.state is RunState.PAUSED and len(run.commands) == 2


@pytest.mark.parametrize("kind", [PAUSE, STOP])
async def test_the_player_can_end_it_while_control_is_asked_for_again(kind: CommandKind) -> None:
    sink = GrantingSink(HELD)
    run = await table(sink, ran_out(5, 5))
    run.controller.post(command(START))
    await run.steps(4)
    sink.answer = WAITING
    await run.steps(2)
    run.controller.post(command(kind))
    await run.steps()
    sink.answer = HELD
    await run.steps(3)
    assert run.state is not RunState.RUNNING


@pytest.mark.parametrize("reason", ["takeover", "emergency", "revoked", "session"])
async def test_control_that_was_taken_is_not_asked_for_again(reason: str) -> None:
    sink = GrantingSink(HELD)
    run = await table(sink, ran_out(5, 5, reason))
    run.controller.post(command(START))
    await run.steps(12)
    assert run.state is RunState.PAUSED and sink.calls.count("ask 測試") == 1


async def test_control_that_runs_out_all_the_time_is_asked_for_less_often() -> None:
    sink = GrantingSink(HELD)
    # From frame 5 to 30 every 0.1 s, then no more. The frames last until 7.9 s.
    run = await table(sink, ran_out(5, 30))
    run.controller.post(command(START))
    await run.steps(40)
    assert run.state is RunState.PAUSED and "控制權一直逾時，5 秒後再繼續" in run.log
    assert sink.calls.count("ask 測試") == 1 + ASK_AGAIN_LIMIT
    await run.steps(36)
    assert run.state is RunState.RUNNING and sink.calls.count("ask 測試") == 2 + ASK_AGAIN_LIMIT


async def test_the_player_ends_the_wait_for_control() -> None:
    sink = GrantingSink(HELD)
    run = await table(sink, ran_out(5, 30))
    run.controller.post(command(START))
    await run.steps(40)
    run.controller.post(command(PAUSE))
    await run.steps(36)
    assert run.state is RunState.PAUSED and sink.calls.count("ask 測試") == 1 + ASK_AGAIN_LIMIT


async def test_lost_events_are_told() -> None:
    run = await table(GrantingSink(), [frame(0, events=(event("EventsLost"),))])
    assert "漏收了一段事件" in run.log


# --- the books --------------------------------------------------------------------------------------


def intent(kind: ActionKind, **args: Any) -> Intent:
    return Intent(kind, args, Priority.MOVE, "", "", Epochs())


@pytest.mark.parametrize(
    ("first", "second", "held"),
    [
        (ActionKind.SHOP_BUY, ActionKind.SHOP_SELL, True),
        (ActionKind.SHOP_BUY, ActionKind.REPAIR, True),
        (ActionKind.STORAGE_PUT, ActionKind.CART_TAKE, True),
        (ActionKind.CAST_UNIT, ActionKind.TELEPORT, True),
        (ActionKind.USE_ITEM, ActionKind.PET_FEED, False),
        (ActionKind.ALLOCATE_STAT, ActionKind.ALLOCATE_SKILL, False),
    ],
)
def test_what_locks_what(first: ActionKind, second: ActionKind, held: bool) -> None:
    book = TicketBook()
    book.apply((ticket(first, a=1),))
    assert (book.blocked(intent(second, b=2)) is not None) is held
    assert book.consumption_open == 1


def test_a_way_that_costs_is_a_purchase_and_a_free_one_a_walk() -> None:
    paid, free = (
        ticket(ActionKind.NAVIGATE, operation_id=f"t-{most}", map="prontera", max_zeny=most) for most in (500, 0)
    )
    book = TicketBook()
    book.apply((free,))
    assert book.consumption_open == 0 and book.blocked(intent(ActionKind.SHOP_BUY)) is None
    book.apply((paid,))
    assert book.consumption_open == 1 and book.blocked(intent(ActionKind.SHOP_BUY)) is not None


def states(book: TicketBook) -> list[TicketState]:
    return [each.state for each in book.open]


def test_long_ways_have_long_to_answer() -> None:
    book = TicketBook()
    book.apply((ticket(ActionKind.NAVIGATE, map="prontera", max_zeny=0),))
    book.expire(20 * 60_000)
    assert states(book) == [TicketState.SENT]
    book.expire(31 * 60_000)
    assert states(book) == [TicketState.TIMED_OUT]


def test_still_under_way_is_an_answer_too() -> None:
    book = TicketBook()
    book.apply((ticket(),))
    book.apply((ticket(updated_ms=ANSWER_MS - 1),))
    book.expire(ANSWER_MS + 1)
    assert states(book) == [TicketState.SENT]
    # An older report turns nothing back.
    book.apply((ticket(updated_ms=5),))
    book.expire(2 * ANSWER_MS)
    assert states(book) == [TicketState.TIMED_OUT]


# --- words -----------------------------------------------------------------------------------------


def test_a_bag_nobody_showed_us_is_not_an_empty_one() -> None:
    assert amount_of(frame(bag=()), item_key(WHITE)) == 0
    assert amount_of(frame(bag=(), unread=frozenset({"bag"})), item_key(WHITE)) is None


def test_codes_in_words() -> None:
    assert explain("NoPath") == "走不到"
    assert explain("NoPath: a wall") == "走不到"
    limit = explain("BudgetExceeded: over the player's limit for one payment")
    assert limit == "超過「設定.yaml」的花費上限（spending）：每次最多花費"
    assert explain("LeaseLost: the player has paused this plugin") == (
        "遊戲暫停了 RO Agent，原因寫在 RO Agent 面板，處理好按「繼續」"
    )
    assert (explain("自己的說明"), explain(None), explain("")) == ("自己的說明", None, "")
    assert (code_of("NoPath: a wall"), code_of("a wall"), code_of(None)) == ("NoPath", None, None)


async def test_a_refused_ticket_is_told_in_words() -> None:
    def answer(operation_id: str, wanted: Intent) -> Ticket:
        return Ticket(operation_id, "m", wanted.kind, TicketState.REJECTED, dict(wanted.args), reason="NoEffect")

    run = await table(FakeSink(answer))
    run.controller.post(command(START))
    await run.steps()
    assert "對帳後確認沒有發生" in run.log and "NoEffect" not in run.log


def test_why_the_server_did_not_cast_a_skill() -> None:
    assert explain("ServerRefused: cause 6") == "伺服器拒絕：手上的武器不能用這個技能"
    assert explain("ServerRefused: cause 71 item 715") == "伺服器拒絕：缺少需要的道具（物品 #715）"
    assert explain("ServerRefused: cause 240") == "伺服器拒絕：伺服器的代碼 240"


# --- a leader who comes back ----------------------------------------------------------------------


FOLLOWER = profile({"party_follow": {"enabled": True, "leader_name": "隊長", "lost_leader_wait_sec": 1}})


def leader(**more: Any) -> tuple[PartyMember, ...]:
    values: dict[str, Any] = {"map": "prt_fild08", "cell": (103, 100), "online": True, "alive": True, **more}
    return (PartyMember("c2", "隊長", **values),)


GONE = leader(online=False, cell=None)


async def left_alone(sink: FakeSink, then: dict[int, dict[str, Any]], count: int = 60, **more: Any) -> Table:
    """The leader is gone from frame 3 on; ``then``: what changes in and from these frames."""
    frames, now = [], {"party": leader()}
    for i in range(count):
        now = {**now, "events": (), **({"party": GONE} if i == 3 else {}), **then.get(i, {})}
        frames.append(frame(i, **now))
    run = await table(sink, frames, profile=FOLLOWER, **more)
    run.planner = RulePlanner()  # type: ignore[assignment]
    run.controller._planner = run.planner
    run.controller.post(command(START))
    await run.steps(20)
    assert run.state is RunState.PAUSED and "隊長回來就自動繼續" in run.controller.view().state_reason
    return run


@pytest.mark.parametrize("where", [{}, {"map": "geffen", "cell": None}])
async def test_a_leader_who_comes_back_is_followed_again(where: dict[str, Any]) -> None:
    sink = GrantingSink(HELD)
    run = await left_alone(sink, {30: {"party": leader(**where)}})
    await run.steps(5)
    assert run.state is RunState.PAUSED and sink.calls.count("ask 測試") == 1
    await run.steps(10)
    assert run.state is RunState.RUNNING and "隊長回來了" in run.log
    # A replay gets it as a command like any other.
    assert [entry[0] for entry in run.commands] == [START, START]


async def test_looking_on_goes_on_as_well() -> None:
    run = await left_alone(GrantingSink(), {30: {"party": leader()}}, mode=Mode.OBSERVE)
    await run.steps(15)
    assert run.state is RunState.RUNNING


@pytest.mark.parametrize("kind", [PAUSE, STOP])
async def test_the_player_ends_the_wait_for_the_leader(kind: CommandKind) -> None:
    sink = GrantingSink(HELD)
    run = await left_alone(sink, {30: {"party": leader()}})
    run.controller.post(command(kind))
    await run.steps(20)
    assert run.state is not RunState.RUNNING and "不再等隊長" in run.log and sink.calls.count("ask 測試") == 1


@pytest.mark.parametrize("touch", [event("ManualTakeover", what="move"), event("ControlChanged", reason="emergency")])
async def test_the_player_who_steers_is_not_overruled(touch: GameEvent) -> None:
    run = await left_alone(GrantingSink(HELD), {25: {"events": (touch,)}, 30: {"party": leader()}})
    await run.steps(20)
    assert run.state is RunState.PAUSED and "請按開始" in run.log


async def test_a_run_that_goes_on_by_itself_also_does_after_the_players_hand() -> None:
    run = await left_alone(
        GrantingSink(HELD), {25: {"events": (event("ManualTakeover", what="move"),)}, 30: {"party": leader()}}, 200
    )
    settings = run.controller._profile.settings
    safety = settings.config.safety.model_copy(update={"keep_going": True, "resume_after_sec": 5})
    config = settings.config.model_copy(update={"safety": safety})
    run.controller._profile = replace(run.controller._profile, settings=settings.model_copy(update={"config": config}))
    await run.steps(100)
    assert run.state is RunState.RUNNING


async def test_our_own_giving_back_of_the_control_is_nobody_else() -> None:
    given_back = event("ControlChanged", reason="released")
    run = await left_alone(GrantingSink(HELD), {25: {"events": (given_back,)}, 30: {"party": leader()}})
    await run.steps(20)
    assert run.state is RunState.RUNNING


async def test_a_dead_follower_waits_until_somebody_raises_it() -> None:
    then = {25: {"own": me(alive=False, hp=0)}, 30: {"party": leader()}, 40: {"own": me()}}
    run = await left_alone(GrantingSink(HELD), then)
    await run.steps(12)
    assert run.state is RunState.PAUSED
    await run.steps(12)
    assert run.state is RunState.RUNNING
