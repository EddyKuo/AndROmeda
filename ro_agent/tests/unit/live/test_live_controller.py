from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator
from dataclasses import replace
from pathlib import Path

import pytest
from kept_runs import kept_runs
from live_fakes import HERO, PASSWORD, SLOTS, Live, LiveSink, make_profile

from ro_agent.behavior.login import ALL, LoginDriver
from ro_agent.config.credentials import Credentials
from ro_agent.config.models import Character
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command, CommandKind, Grant, LeaseAnswer, PlanContext
from ro_agent.engine.types import (
    Decision,
    DialogState,
    Epochs,
    Mode,
    NavState,
    PartyMember,
    RunState,
    SelfState,
    ShopState,
    StorageState,
)
from ro_agent.engine.view import DashboardView, LiveStatus


def all_files(folder: Path) -> list[Path]:
    return [path for path in folder.rglob("*") if path.is_file()]


def driver() -> LoginDriver:
    return LoginDriver(Character(name=HERO), Credentials("me", PASSWORD, "0012"), lambda: ALL)


@pytest.fixture
async def launched(tmp_path: Path) -> AsyncIterator[Live]:
    at = Live(tmp_path, login=driver, auto_start=True, record=True)
    await at.live.start()
    yield at
    await at.live.shutdown()


def status(at: Live) -> LiveStatus:
    found = at.live.view().live
    assert found is not None
    return found


async def test_from_the_login_screen_into_play(launched: Live, tmp_path: Path) -> None:
    at = launched
    await at.login_screen("login")
    assert status(at).login == "登入…"
    await at.login_screen("busy")
    await at.login_screen("chars", slots=SLOTS, max_slots=9)
    assert [name for name, _ in at.calls] == ["session.login", "char.select"]
    await at.login_screen("entering")
    assert at.live.view().run_state is RunState.READY
    await at.enter_map()
    assert status(at).login is None
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING
    log = [(entry.category, entry.text) for entry in at.live.view().log]
    assert ("登入", f"選擇角色「{HERO}」") in log and ("登入", "已進入地圖") in log
    times = [entry.at_ms for entry in at.live.view().log]
    assert times == sorted(times)

    await at.live.shutdown()
    kept = b"".join(path.read_bytes() for path in all_files(tmp_path))
    assert b'"frame"' in kept
    for secret in (PASSWORD.encode(), b"0012", HERO.encode()):
        assert secret not in kept


async def test_one_call_at_a_time(launched: Live) -> None:
    launched.answer.clear()
    await launched.login_screen("login")
    await launched.login_screen("servers", servers=((0, "ro"),))
    assert len(launched.calls) == 1
    launched.answer.set()
    await launched.login_screen("servers", servers=((0, "ro"),))
    await launched.login_screen("servers", servers=((0, "ro"),))
    assert [name for name, _ in launched.calls] == ["session.login", "session.select_server"]


async def test_a_call_the_client_refuses_is_not_made_again(launched: Live) -> None:
    launched.refuse = "沒有這項權限"
    await launched.login_screen("login")
    launched.refuse = None
    for _ in range(3):
        await launched.login_screen("login")
    assert len(launched.calls) == 1
    said = status(launched)
    assert said.login_stopped and said.login is not None and "沒有這項權限" in said.login
    # In the map after all, and nobody has touched the game: the run is still wanted.
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING
    assert status(launched).login is None and not status(launched).login_stopped


async def test_no_answer_in_time_is_no_refusal(launched: Live) -> None:
    """Seen live with six games started at once: "the game gave no answer in time", and two seconds later the character
    was in the map and stood there for good."""
    launched.refuse, launched.unknown = "遊戲沒有在時限內回覆", True
    await launched.login_screen("login")
    launched.refuse = None
    assert not status(launched).login_stopped
    await launched.login_screen("busy")
    await launched.login_screen("chars", slots=SLOTS, max_slots=9)
    assert [name for name, _ in launched.calls] == ["session.login", "char.select"]
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING


async def test_hands_on_the_login_screen_end_it_in_the_same_frame(launched: Live) -> None:
    await launched.login_screen("login", "ManualTakeover")
    assert launched.calls == []
    assert "玩家自己操作" in (status(launched).login or "")
    # The player got in by hand: it is for the player to start.
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.READY


async def test_waits_for_a_server_that_is_away(launched: Live) -> None:
    await launched.login_screen("login")
    for _ in range(3):
        await launched.login_screen("login", error="Disconnected: no connection")
    said = status(launched)
    assert "再登入一次（第 1 次）" in (said.login or "") and not said.login_stopped
    assert launched.live.wanted
    told = [line.text for line in launched.live.view().log if "再登入一次" in line.text]
    assert len(told) == 1
    launched.source.clock.advance(15_000)
    await launched.login_screen("login", error="Disconnected: no connection")
    assert [name for name, _ in launched.calls] == ["session.login"] * 2


class AskedSink(LiveSink):
    """The game has not said yet whether it gives the control."""

    lease = "等待授權"
    answer = LeaseAnswer(Grant.WAITING, "等玩家在遊戲裡同意")

    def ask(self, profile: LoadedProfile) -> LeaseAnswer:
        return self.answer

    def fitted(self, profile: LoadedProfile) -> LoadedProfile:
        return profile

    def adopt(self, profile: LoadedProfile) -> LeaseAnswer:
        return self.answer

    async def observe(self) -> None: ...


async def test_wanted_while_the_game_is_still_asked_for_the_control(
    launched: Live, monkeypatch: pytest.MonkeyPatch
) -> None:
    """A game that crashed just then was not started again: the run had not begun."""
    sink = AskedSink()
    monkeypatch.setattr(launched.inner, "_sink", sink)
    launched.inner.post(Command(CommandKind.SET_MODE, "active"))
    await launched.enter_map()
    for _ in range(3):
        await launched.show()
    assert launched.live.view().run_state is not RunState.RUNNING and launched.live.wanted
    sink.answer = LeaseAnswer(Grant.HELD)
    await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING and launched.live.wanted


async def test_wanted_as_long_as_nobody_stops_it(launched: Live) -> None:
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING and launched.live.wanted
    launched.live.post(Command(CommandKind.STOP))
    await launched.show()
    assert not launched.live.wanted


@pytest.mark.parametrize("kind", [CommandKind.STOP, CommandKind.PAUSE])
async def test_stop_and_pause_end_the_login_too(launched: Live, kind: CommandKind) -> None:
    launched.live.post(Command(kind))
    await launched.login_screen("login")
    assert launched.calls == []
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.READY


@pytest.mark.parametrize(
    ("written", "asked", "goes"),
    [
        ({"name": "小艾"}, None, False),
        ({"name": "小艾"}, HERO, True),
        ({"name": HERO}, "小艾", False),
        ({"name": "小艾", "fallback_names": [HERO]}, None, True),
        ({}, None, True),
    ],
)
async def test_does_not_begin_by_itself_with_somebody_else(
    written: dict[str, object], asked: str | None, goes: bool
) -> None:
    at = Live(auto_start=True, profile=make_profile(character=written), character=asked)
    await at.live.start()
    await at.enter_map()
    for _ in range(3):
        await at.show()
    state, log = at.live.view().run_state, " ".join(entry.text for entry in at.live.view().log)
    assert (state is RunState.RUNNING) is goes and ("不自動開始" in log) is not goes
    # The player may do so all the same.
    at.live.post(Command(CommandKind.START))
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING
    await at.live.shutdown()


async def test_starts_only_once_and_not_against_the_player(launched: Live) -> None:
    await launched.enter_map()
    await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING
    launched.live.post(Command(CommandKind.STOP))
    for session in (2, 3):
        await launched.enter_map(session)
        await launched.show()
        assert launched.live.view().run_state is RunState.READY


async def test_a_start_that_comes_too_early_is_tried_again(launched: Live) -> None:
    dead = SelfState(name=HERO, hp=0, max_hp=100, map="prontera", cell=(1, 1), alive=False)
    await launched.show(scene="map", login=None, self=dead)
    for _ in range(49):
        await launched.show()
    assert launched.live.view().run_state is RunState.READY
    await launched.enter_map()
    for _ in range(3):
        await launched.show()
    assert launched.live.view().run_state is RunState.RUNNING


async def test_does_not_start_when_the_player_is_already_playing(launched: Live) -> None:
    await launched.enter_map(2, "ManualTakeover")
    for _ in range(3):
        await launched.show()
    assert launched.live.view().run_state is RunState.READY


async def test_back_at_the_login_screen_nothing_is_sent(launched: Live) -> None:
    await launched.enter_map()
    for _ in range(3):
        await launched.login_screen("login")
    assert launched.calls == []
    assert status(launched).login == "請在遊戲視窗登入並選擇角色"


async def test_a_client_that_was_not_started_by_us_is_left_alone() -> None:
    at = Live()
    await at.live.start()
    await at.login_screen("login")
    assert at.calls == [] and status(at).login == "請在遊戲視窗登入並選擇角色"
    await at.enter_map()
    for _ in range(3):
        await at.show()
    assert at.live.view().run_state is RunState.READY
    at.live.post(Command(CommandKind.START, origin="client_panel"))
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING
    await at.live.shutdown()


async def test_tells_which_permissions_are_missing() -> None:
    at = Live(profile=make_profile(loot={"mode": "none"}))
    await at.live.start()
    await at.enter_map()
    for _ in range(100):
        if status(at).missing_permissions:
            break
        await asyncio.sleep(0.01)
    assert "act.move" in status(at).missing_permissions and "read.self" in status(at).missing_permissions
    at.live.post(Command(CommandKind.SET_MODE, Mode.OBSERVE.value))
    await at.show()
    assert "act.move" not in status(at).missing_permissions
    at.link.granted = frozenset({"read.self"})
    assert "read.self" not in status(at).missing_permissions and "read.world" in status(at).missing_permissions
    # Just changed and not known: nothing is claimed.
    at.link.granted = None
    assert status(at).missing_permissions == ()
    await at.live.shutdown()


async def test_the_pace_comes_from_the_settings_in_use() -> None:
    at = Live(profile=make_profile(files={"timeouts": {"tick_interval_sec": 0.5}}))
    await at.live.start()
    await at.enter_map()
    assert at.paces == [0.5]
    at.inner.swap_profile(make_profile(files={"timeouts": {"tick_interval_sec": 2}}))
    await at.live.step()
    assert at.paces == [0.5, 2]
    await at.live.shutdown()


async def test_tells_what_goes_on_besides_fighting() -> None:
    at = Live()
    await at.live.start()
    await at.enter_map()
    assert status(at).errand is None and status(at).party is None
    anna = PartyMember("7", "安娜")
    await at.show(party=(anna,), nav=NavState(True, map="prontera", cell=(3, 4)))
    assert status(at).party == (anna,) and status(at).errand == "前往普隆德拉（prontera 3, 4）"
    await at.show(storage=StorageState(True))
    assert status(at).errand == "在倉庫整理"
    await at.show(shop=ShopState(True, mode="buy"))
    assert status(at).errand == "在商店購買"
    await at.show(dialog=DialogState(True, npc_name="卡普拉"))
    assert status(at).errand == "和「卡普拉」對話"
    await at.live.shutdown()


async def test_the_end_of_the_connection_is_told_with_its_reason(tmp_path: Path) -> None:
    at = Live(tmp_path)
    await at.live.start()
    await at.enter_map()
    at.live.post(Command(CommandKind.START))
    await at.show()
    at.link.ended_reason = "遊戲要求外掛結束"
    at.source.next = None
    assert not await at.live.step()
    view: DashboardView = at.live.view()
    assert (view.state_reason, view.connected) == ("遊戲要求外掛結束", False)
    await at.live.shutdown()

    (row,) = kept_runs(tmp_path)
    assert (row.server, row.outcome) == ("本機", "ended")


@pytest.mark.parametrize("comes_back", [True, False])
async def test_an_error_of_ours_does_not_count_the_run_twice(tmp_path: Path, comes_back: bool) -> None:
    """The numbers go on after it, and the file had them once more in a second run."""
    at = Live(tmp_path, profile=make_profile(safety={"keep_going": comes_back}))
    await at.live.start()
    await at.enter_map()
    at.live.post(Command(CommandKind.START))
    for _ in range(100):
        await at.show()
    plan, fails = at.planner.plan, [True]

    def broken(context: PlanContext) -> Decision:
        if fails:
            fails.clear()
            raise ValueError("x")
        return plan(context)

    at.planner.plan = broken  # type: ignore[method-assign]
    for _ in range(200):
        await at.show()
    shown = at.live.view()
    assert shown.run_state is (RunState.RUNNING if comes_back else RunState.FAULTED)
    await at.live.shutdown()
    (row,) = kept_runs(tmp_path)
    assert (row.stats.active_ms, row.outcome) == (shown.stats.active_ms, "ended" if comes_back else "fault")


async def test_statistics_that_cannot_be_kept_do_not_stop_the_game(tmp_path: Path) -> None:
    (tmp_path / "stats.sqlite3").write_bytes(b"this is no database" * 100)
    at = Live(tmp_path)
    await at.live.start()
    await at.enter_map()
    at.live.post(Command(CommandKind.START))
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING
    assert "統計沒有完整保存" in (status(at).keeping or "")
    await at.live.shutdown()
    assert (tmp_path / "stats.sqlite3").read_bytes() == b"this is no database" * 100


async def test_while_the_link_is_down_it_says_what_it_waits_for(tmp_path: Path) -> None:
    at = Live(tmp_path)
    waiting: list[str | None] = [None]
    asked: list[bool] = []
    at.parts.waiting = lambda: waiting[0]
    at.parts.ask_in = lambda: asked.append(True)
    await at.live.start()
    await at.enter_map()
    at.live.post(Command(CommandKind.START))
    await at.show()
    assert asked == [] and at.live.view().connected and at.live.view().run_state is RunState.RUNNING
    waiting[0] = "正在等遊戲"
    await at.show(connected=False, complete=False)
    await at.show()
    view = at.live.view()
    assert (view.connected, view.state_reason) == (False, "正在等遊戲")
    # F1 asks the game to let us in; what the program does by itself does not.
    at.live.post(Command(CommandKind.START, origin="system"))
    assert asked == []
    at.live.post(Command(CommandKind.START))
    assert asked == [True]
    waiting[0] = None
    await at.show(connected=True, complete=True)
    assert at.live.view().connected
    assert [line.text for line in at.live.view().log if line.category == "連線"] == ["正在等遊戲", "已經接回遊戲"]
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING

    # Paused by the player while the link was down: it stays so.
    waiting[0] = "正在等遊戲"
    await at.show(connected=False, complete=False)
    at.live.post(Command(CommandKind.PAUSE))
    waiting[0] = None
    for _ in range(3):
        await at.show(connected=True, complete=True)
    assert at.live.view().run_state is RunState.PAUSED
    await at.live.shutdown()


@pytest.mark.parametrize("kind", [CommandKind.PAUSE, CommandKind.STOP])
async def test_told_to_stop_just_before_the_link_broke(tmp_path: Path, kind: CommandKind) -> None:
    """Pressed while a step was under way, and then the link was gone: it played on by itself as soon as it was back."""
    at = Live(tmp_path)
    waiting: list[str | None] = [None]
    at.parts.waiting = lambda: waiting[0]
    await at.live.start()
    await at.enter_map()
    at.live.post(Command(CommandKind.START))
    await at.show()
    assert at.live.view().run_state is RunState.RUNNING
    at.live.post(Command(kind))
    waiting[0] = "正在等遊戲"
    await at.show(connected=False, complete=False)
    assert not at.live.wanted
    waiting[0] = None
    for _ in range(4):
        await at.show(connected=True, complete=True)
    assert at.live.view().run_state is not RunState.RUNNING
    await at.live.shutdown()


async def test_another_character_behind_the_new_link_is_not_played(tmp_path: Path) -> None:
    """The plan of the one before would have spent their points and sold their goods a second later."""
    for name in (HERO, "別人"):
        at = Live(tmp_path / name)
        waiting: list[str | None] = [None]
        at.parts.waiting = lambda waiting=waiting: waiting[0]
        await at.live.start()
        await at.enter_map()
        at.live.post(Command(CommandKind.START))
        await at.show()
        waiting[0] = "正在等遊戲"
        await at.show(connected=False, complete=False)
        waiting[0] = None
        who = SelfState(hp=100, max_hp=100, map="prontera", cell=(1, 1), alive=True)
        await at.show(connected=True, complete=True, self=who, epochs=Epochs(1, 3, 2))
        await at.show()
        assert at.live.view().run_state is not RunState.RUNNING, "nobody knows yet who that is"
        for _ in range(60):
            await at.show(self=replace(who, name=name))
        assert at.live.view().run_state is (RunState.RUNNING if name == HERO else RunState.READY)
        if name != HERO:
            assert "換了角色" in at.live.view().state_reason
            # They may be played, when the player says so.
            at.live.post(Command(CommandKind.START))
            await at.show()
            assert at.live.view().run_state is RunState.RUNNING
        await at.live.shutdown()
