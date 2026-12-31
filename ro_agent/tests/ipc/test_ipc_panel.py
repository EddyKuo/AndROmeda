"""The panel in the game: little is sent, and an old button does nothing."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator, Callable
from dataclasses import replace

import pytest
from fake_host import FakeHost

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Mode, RunState, SelfState, SourceKind, Unit, UnitKind
from ro_agent.engine.view import DashboardView
from ro_agent.ipc.panel import ClientPanel
from ro_agent.sources.live import LiveLink, connect_live


@pytest.fixture
async def host() -> AsyncIterator[FakeHost]:
    async with FakeHost() as running:
        yield running


@pytest.fixture
async def link(host: FakeHost) -> AsyncIterator[LiveLink]:
    connected = await connect_live(host.info(), reconnect=host.reconnect)
    yield connected
    await connected.close()


class Desk:
    def __init__(self, link: LiveLink, locked: str | None = None) -> None:
        self.view = DashboardView(SourceKind.LIVE, Mode.OBSERVE, RunState.READY, "等待開始", "弓手練功")
        self.view = replace(self.view, self=SelfState(hp=10, max_hp=100))
        self.posted: list[tuple[CommandKind, str | None]] = []
        self.names: tuple[str, ...] = ("弓手練功", "打寶")
        self.told: list[str] = []
        self.panel = ClientPanel(
            link.session,
            self.post,
            lambda: self.view,
            profiles=lambda: self.names,
            locked=locked,
            tell=self.told.append,
            period_sec=0.02,
        )

    def post(self, command: Command) -> None:
        assert command.origin == "client_panel"
        self.posted.append((command.kind, command.arg))


@pytest.fixture
async def desk(link: LiveLink) -> AsyncIterator[Desk]:
    made = Desk(link)
    await made.panel.start()
    yield made
    await made.panel.close()


async def soon(seen: Callable[[], object]) -> None:
    async with asyncio.timeout(3):
        while not seen():  # noqa: ASYNC110
            await asyncio.sleep(0.01)


async def test_it_shows_and_sends_only_what_changed(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.asked("ui.update_panel"))
    assert [kind for kind, _ in host.registered] == ["panel", "command", "hotkey"]
    rows = host.panels["main"]["rows"]
    # Not below the rows that come and go.
    assert rows[1] == {"type": "controls", "ids": ["start", "pause", "stop", "reload", "active", "profile"]}
    await asyncio.sleep(0.15)
    assert len(host.asked("ui.update_panel")) == 1

    # Hit points are in the game's own window, and no reason to send anything.
    desk.view = replace(desk.view, self=SelfState(hp=20, max_hp=100))
    await asyncio.sleep(0.05)
    assert len(host.asked("ui.update_panel")) == 1
    desk.view = replace(desk.view, state_reason="回城")
    await soon(lambda: len(host.asked("ui.update_panel")) == 2)

    # The switch has to show what is on, or the first press on it would do nothing.
    desk.view = replace(desk.view, mode=Mode.ACTIVE, profile_name="打寶")
    await soon(lambda: host.panels["main"]["values"] == {"active": True, "profile": "打寶"})
    desk.view = replace(desk.view, mode=Mode.OBSERVE)
    await soon(lambda: host.panels["main"]["values"]["active"] is False)


async def test_buttons(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    host.press("start")
    host.press("active", True)
    host.press("active", False)
    host.press("profile", "打寶")
    host.press("profile", "別人的方案")
    host.press("delete_character")
    host.press("start", revision=99)
    await soon(lambda: len(desk.posted) >= 4)
    await asyncio.sleep(0.05)
    assert desk.posted == [
        (CommandKind.START, None),
        (CommandKind.SET_MODE, "active"),
        (CommandKind.SET_MODE, "observe"),
        (CommandKind.SELECT_PROFILE, "打寶"),
    ]


async def test_a_press_that_comes_to_nothing_is_corrected(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    before = host.panels["main"]["revision"]
    host.press("active", True)
    # Nothing changed for us, but the game already shows the switch as on.
    await soon(lambda: host.panels["main"]["revision"] > before)
    assert host.panels["main"]["values"]["active"] is False


async def test_the_button_for_the_settings(host: FakeHost, link: LiveLink) -> None:
    opened: list[str] = []
    desk = Desk(link)

    def show() -> None:
        opened.append("shown")
        if len(opened) == 2:
            raise OSError(2, "沒有這個檔案")

    panel = ClientPanel(link.session, desk.post, lambda: desk.view, open_settings=show, period_sec=0.01)
    await panel.start()
    try:
        await soon(lambda: host.panels.get("main", {}).get("rows"))
        assert host.panels["main"]["rows"][1]["ids"] == ["start", "pause", "stop", "reload", "settings", "active"]
        # Whatever the picture showed: it changes nothing in the run.
        host.event("UiControlTriggered", panelId="main", controlId="settings", revision=0)
        await soon(lambda: opened == ["shown"])
        host.event("UiControlTriggered", panelId="main", controlId="settings", revision=0)
        await soon(lambda: any("打不開設定檔" in str(row) for row in host.panels["main"]["rows"]))
        assert desk.posted == []
    finally:
        await panel.close()


async def test_a_run_that_only_looks_has_no_switch(host: FakeHost, link: LiveLink) -> None:
    desk = Desk(link, locked="只看不操作")
    await desk.panel.start()
    try:
        await soon(lambda: host.panels.get("main", {}).get("revision"))
        assert host.panels["main"]["rows"][1]["ids"] == ["start", "pause", "stop", "reload", "profile"]
        host.event("LocalCommand", name="agent", args=["active"])
        await soon(lambda: "只看不操作" in str(host.panels["main"]["rows"]))
        assert not desk.posted
    finally:
        await desk.panel.close()


async def test_a_word_it_does_not_know_is_answered(host: FakeHost, desk: Desk, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr("ro_agent.ipc.panel.NOTICE_SEC", 0.2)
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    host.event("LocalCommand", name="agent", args=["dance"])
    await soon(lambda: "start（開始）" in str(host.panels["main"]["rows"]))
    await soon(lambda: "start（開始）" not in str(host.panels["main"]["rows"]))
    assert not desk.posted


async def test_go_on_in_the_window_of_the_game(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    host.event("Resumed")
    await asyncio.sleep(0.1)
    # The player had not started it, or had stopped it here.
    assert not desk.posted
    desk.view = replace(desk.view, run_state=RunState.PAUSED)
    host.event("Resumed")
    await soon(lambda: desk.posted)
    assert desk.posted == [(CommandKind.START, None)]


async def test_an_old_picture_starts_nothing_but_stops(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    old = host.panels["main"]["revision"]
    desk.view = replace(desk.view, run_state=RunState.RUNNING)
    await soon(lambda: host.panels["main"]["revision"] > old)
    host.press("start", revision=old)
    await soon(lambda: "請再按一次" in str(host.panels["main"]["rows"]))
    host.press("stop", revision=old)
    await soon(lambda: desk.posted)
    assert desk.posted == [(CommandKind.STOP, None)]


async def test_reload_lists_the_profiles_anew(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    desk.names = ("弓手練功", "打寶", "新方案")
    host.event("LocalCommand", name="agent", args=["reload"])
    await soon(lambda: "新方案" in str(host.panels["main"]["controls"]))
    assert desk.posted == [(CommandKind.RELOAD, None)]


def options(host: FakeHost) -> list[str]:
    controls = host.panels.get("main", {}).get("controls", ())
    return next((control["options"] for control in controls if control["id"] == "profile"), [])


async def test_a_name_that_the_game_does_not_take_costs_not_the_whole_panel(host: FakeHost, link: LiveLink) -> None:
    desk = Desk(link)
    long, unseen = "長" * 33, "看不\u200b見"
    desk.names = ("弓手練功", long, unseen)
    await desk.panel.start()
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    assert options(host)[0] == "弓手練功" and long not in options(host) and unseen not in options(host)
    assert len(desk.told) == 1 and long in desk.told[0]
    # Once is enough, also when the panel is made anew.
    host.event("LocalCommand", name="agent", args=["reload"])
    await soon(lambda: len(host.asked("ui.register_panel")) == 2)
    assert len(desk.told) == 1
    await desk.panel.close()


async def test_with_more_plans_than_fit_the_one_in_use_is_there(host: FakeHost, link: LiveLink) -> None:
    desk = Desk(link)
    desk.names = tuple(f"方案{number}" for number in range(70))
    desk.view = replace(desk.view, profile_name="方案69")
    await desk.panel.start()
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    shown = options(host)
    assert len(shown) == 64 and shown[:62] == list(desk.names[:62]) and shown[62] == "方案69"
    assert "7 個" in shown[63]
    assert host.panels["main"]["values"]["profile"] == "方案69"

    # The last row is no plan.
    host.press("profile", shown[63], revision=host.panels["main"]["revision"])
    await soon(lambda: "F5" in str(host.panels["main"]["rows"]))
    assert desk.posted == []
    host.press("profile", "方案3", revision=host.panels["main"]["revision"])
    await soon(lambda: desk.posted)
    assert desk.posted == [(CommandKind.SELECT_PROFILE, "方案3")]

    # Chosen in the console: it takes the place of the other.
    desk.view = replace(desk.view, profile_name="方案66")
    await soon(lambda: "方案66" in options(host))
    await soon(lambda: host.panels["main"].get("values", {}).get("profile") == "方案66")
    asked = len(host.asked("ui.register_panel"))
    await asyncio.sleep(0.1)
    assert len(host.asked("ui.register_panel")) == asked == 2
    await desk.panel.close()


async def test_on_a_step_of_the_route_the_plan_is_shown_as_chosen(host: FakeHost, link: LiveLink) -> None:
    """The list has the plans as the player calls them; a step is loaded under a name of its own."""
    desk = Desk(link)
    desk.names = tuple(f"方案{number}" for number in range(70))
    desk.view = replace(desk.view, profile_name="方案69＠弓箭單人練功1")
    await desk.panel.start()
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    assert "方案69" in options(host) and "方案69＠弓箭單人練功1" not in options(host)
    assert host.panels["main"]["values"].get("profile") == "方案69"

    # The next step is no other plan: the list stays, and what the player presses meanwhile still counts.
    before = host.panels["main"]["revision"]
    desk.view = replace(desk.view, profile_name="方案69＠弓箭單人練功2＋轉職獵人4002：瑪哪樹枝1", state_reason="換地圖")
    await soon(lambda: host.panels["main"]["revision"] > before)
    assert len(host.asked("ui.register_panel")) == 1
    host.press("start", revision=before)
    await soon(lambda: desk.posted)
    assert desk.posted == [(CommandKind.START, None)]
    await desk.panel.close()


async def test_a_panel_that_the_game_refuses_is_told(host: FakeHost, link: LiveLink) -> None:
    host.fail("ui.register_panel", "InvalidParams", "title must be text")
    desk = Desk(link)
    await desk.panel.start()
    await soon(lambda: desk.told)
    assert desk.told[0] == "遊戲裡的面板或快捷指令不能用：參數不正確"
    await desk.panel.close()


async def test_commands_and_the_key(host: FakeHost, desk: Desk) -> None:
    await soon(lambda: len(host.registered) == 3)
    host.event("LocalCommand", name="agent", args=["profile", "打寶"])
    host.event("LocalCommand", name="agent", args=["dance"])
    host.event("LocalCommand", name="other", args=["start"])
    host.event("HotkeyTriggered", actionId="toggle")
    await soon(lambda: len(desk.posted) >= 2)
    assert desk.posted == [(CommandKind.SELECT_PROFILE, "打寶"), (CommandKind.START, None)]
    desk.view = replace(desk.view, run_state=RunState.RUNNING)
    host.event("HotkeyTriggered", actionId="toggle")
    await soon(lambda: len(desk.posted) == 3)
    assert desk.posted[-1] == (CommandKind.PAUSE, None)


async def test_marks_on_the_map(host: FakeHost, desk: Desk) -> None:
    target = Unit("1:1", UnitKind.MONSTER, (8, 9), name="波利")
    desk.view = replace(desk.view, run_state=RunState.RUNNING, target=target)
    await soon(lambda: host.overlay)
    assert host.overlay is not None
    assert host.overlay["marks"] == [{"shape": "cell", "x": 8, "y": 9, "label": "波利", "tone": "warn"}]
    desk.view = replace(desk.view, run_state=RunState.PAUSED)
    await soon(lambda: host.overlay is not None and host.overlay["marks"] == [])


async def test_a_new_connection_gets_its_panel(host: FakeHost, link: LiveLink, desk: Desk) -> None:
    await soon(lambda: host.panels.get("main", {}).get("revision"))
    host.panels.clear()
    host.generation += 1
    await host.disconnect()
    for _ in range(5):
        await link.source.next_frame()
    await soon(lambda: host.panels.get("main", {}).get("revision"))


async def test_a_game_that_allows_no_panel(host: FakeHost, link: LiveLink) -> None:
    host.granted -= {"ui.panel", "ui.map_overlay", "command.local", "input.binding"}
    host.access_epoch += 1
    host.event("AccessChanged", accessEpoch=host.access_epoch, grantedPermissions=sorted(host.granted))
    for _ in range(4):
        await link.source.next_frame()
    desk = Desk(link)
    await desk.panel.start()
    await asyncio.sleep(0.1)
    await desk.panel.close()
    assert not host.registered and not host.asked("ui.update_panel")


async def test_rows_that_cannot_be_made_do_not_freeze_the_panel(host: FakeHost, link: LiveLink, desk: Desk) -> None:
    broken = [True]

    def rows(view: DashboardView) -> list[dict[str, object]]:
        if broken[0]:
            raise ValueError("secret detail")
        return [{"type": "text", "text": view.state_reason}]

    await desk.panel.close()
    desk.panel = ClientPanel(link.session, desk.post, lambda: desk.view, rows=rows, period_sec=0.02)
    await desk.panel.start()
    await soon(lambda: "ValueError" in str(host.panels.get("main")))
    assert "secret detail" not in str(host.panels["main"])
    broken[0] = False
    await soon(lambda: "等待開始" in str(host.panels["main"]))
