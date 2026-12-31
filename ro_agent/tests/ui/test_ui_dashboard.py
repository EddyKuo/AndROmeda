from __future__ import annotations

from collections.abc import AsyncIterator, Sequence
from contextlib import asynccontextmanager
from dataclasses import replace
from pathlib import Path

import pytest
from rich.cells import cell_len
from textual.filter import Monochrome
from textual.pilot import Pilot
from textual.visual import VisualType
from textual.widget import Widget
from textual.widgets import Button, ContentSwitcher, Input, Static
from ui_demo import demo_view, party
from ui_fakes import RULE, FakeController, full_view

from ro_agent.engine.types import Decision, Mode, RunState, SelfState, SourceKind, Unit, UnitKind
from ro_agent.engine.view import ConfigDiff, DashboardView, LiveStatus, LogLine
from ro_agent.ui.dashboard import AgentConsole, Dashboard, run_console
from ro_agent.ui.look import Look
from ro_agent.ui.runner import Runner
from ro_agent.ui.widgets import Journal

SCENARIOS = [("low-hp", "低血量"), ("no-ammo", "缺箭")]


class Forever:
    def delay(self) -> float:
        return 3600.0


class Console:
    def __init__(self, app: AgentConsole, fake: FakeController, pilot: Pilot[None]) -> None:
        self.app, self.fake, self.pilot = app, fake, pilot

    async def settle(self) -> None:
        await self.pilot.pause()
        self.app.redraw()
        await self.pilot.pause()

    async def press(self, *keys: str) -> None:
        for key in keys:
            await self.pilot.press(key)
            # F5 reads the names in a thread.
            await self.app.workers.wait_for_complete()
            await self.settle()

    def rows(self) -> list[str]:
        return ["".join(part.text for part in strip) for strip in self.app.screen._compositor.render_strips()]

    @property
    def text(self) -> str:
        return "\n".join(self.rows())

    @property
    def tab(self) -> str | None:
        return self.app.screen.tab.id if isinstance(self.app.screen, Dashboard) else None

    async def choose(self, chips: str, name: str) -> None:
        found = self.app.screen.query_one(chips).query(Button)
        await self.click(next(button for button in found if str(button.label) == name))

    async def click(self, what: str | Widget) -> None:
        await self.pilot.click(what)
        await self.app.workers.wait_for_complete()
        await self.settle()


def profile_names() -> Sequence[str]:
    return ("弓手練功", "bow_ranged")


@asynccontextmanager
async def console(
    view: DashboardView | None = None,
    size: tuple[int, int] = (100, 30),
    read_only: bool = False,
    fake: FakeController | None = None,
    look: Look | None = None,
) -> AsyncIterator[Console]:
    fake = fake or FakeController(view)
    app = AgentConsole(
        # No redraw by the clock: tests ask for it.
        Runner(fake, Forever()),
        profiles=profile_names,
        scenarios=SCENARIOS,
        read_only=read_only,
        redraw_sec=3600,
        look=look,
    )
    async with app.run_test(size=size) as pilot:
        shown = Console(app, fake, pilot)
        await shown.settle()
        # With a party the cards change places, and then say what fits.
        await shown.settle()
        yield shown
    await app.runner.close()


# --- keys --------------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("key", "asked"),
    [("f1", ("start", None)), ("f2", ("pause", None)), ("f3", ("stop", None)), ("f4", ("reload", None))],
)
async def test_simple_keys(key: str, asked: tuple[str, str | None]) -> None:
    async with console() as c:
        await c.press(key)
        assert c.fake.asked() == [asked]


async def test_f1_plays_and_pauses_a_replay() -> None:
    async with console(full_view(source=SourceKind.REPLAY, run_state=RunState.PAUSED)) as c:
        await c.press("f1", "f1")
        assert [kind for kind, _ in c.fake.asked()] == ["start", "pause"]
        assert "重播" in c.text


async def test_f3_does_not_wait_for_a_step_or_a_repaint_and_works_on_every_page() -> None:
    async with console() as c:
        c.app.action_stop()
        assert not c.fake.gate_open
        for page in ("f4", "f5", "f6", "f8", "1", "2", "3", "4", "5"):
            c.fake.commands.clear()
            await c.press(page)
            await c.press("f3")
            assert c.fake.asked()[-1] == ("stop", None)
            await c.press("escape")
            assert c.tab == "overview"


@pytest.mark.parametrize(
    ("button", "asked"),
    [
        ("start", ("start", None)),
        ("pause", ("pause", None)),
        ("stop", ("stop", None)),
        ("reload", ("reload", None)),
        ("mode", ("set_mode", "active")),
    ],
)
async def test_the_buttons_do_what_the_keys_do(button: str, asked: tuple[str, str | None]) -> None:
    async with console() as c:
        await c.click(f"#do-{button}")
        assert c.fake.asked() == [asked]


async def test_a_button_is_as_wide_as_its_words() -> None:
    async with console(full_view(mode=Mode.OBSERVE)) as c:
        before = c.app.screen.query_one("#do-mode").size.width
        c.fake.now = full_view(mode=Mode.ACTIVE, run_state=RunState.PAUSED)
        await c.settle()
        assert c.app.screen.query_one("#do-mode").size.width < before
        assert "┃┃ 已暫停" in c.text


async def test_the_mouse_changes_plan_and_page() -> None:
    async with console() as c:
        await c.click("#do-plans")
        assert "選擇方案" in c.text
        await c.press("escape")
        await c.click("#tab-goods")
        assert c.tab == "goods"


async def test_nothing_is_pressed_by_a_stray_enter() -> None:
    async with console() as c:
        await c.press("enter", "space")
        assert c.fake.asked() == []


async def test_letters_and_numbers_can_be_searched_for() -> None:
    async with console() as c:
        await c.press("2")
        c.app.screen.query_one("#log-search", Input).focus()
        await c.press("q", "1")
        assert c.app.screen.query_one("#log-search", Input).value == "q1"
        assert c.fake.asked() == [] and c.tab == "log"


async def test_f4_shows_the_difference() -> None:
    change = ConfigDiff("config.recovery_items.0.hp_below", "45%", "60%", RULE)
    async with console(full_view(config_diff=(change,))) as c:
        await c.press("f4")
        for words in ("hp_below", "設定.yaml 第 23 行", "45%", "60%"):
            assert words in c.text


async def test_f4_shows_errors_with_file_and_line_also_on_the_main_page() -> None:
    error = "control/config.yaml 第 23 行第 5 欄：要寫成 0% 到 100% 的百分比"
    async with console(full_view(config_errors=(error,))) as c:
        assert "第 23 行" in c.text
        await c.press("f4")
        assert "沿用舊設定" in c.text and c.text.count("第 23 行") == 2 and c.tab == "plan"


async def test_f5_picks_a_profile_and_leaves_the_mode_alone() -> None:
    async with console() as c:
        await c.press("f5")
        assert "弓手練功（使用中）" in c.text and "bow_ranged" in c.text
        await c.press("down", "enter")
        assert c.fake.asked() == [("select_profile", "bow_ranged")]
        assert c.app.dashboard.mode is Mode.OBSERVE
        assert "換用方案 bow_ranged" in c.text


async def test_f5_shows_the_plan_as_chosen_on_each_step_of_its_route() -> None:
    async with console(full_view(profile_name="bow_ranged＠弓箭單人練功7")) as c:
        await c.press("f5")
        assert "bow_ranged（使用中）" in c.text and "弓手練功（使用中）" not in c.text
        # The mark stands on it, so that Enter does not choose another one.
        await c.press("enter")
        assert c.fake.asked() == [("select_profile", "bow_ranged")]


async def test_f5_survives_a_folder_that_cannot_be_read() -> None:
    def broken() -> Sequence[str]:
        raise OSError("[b]沒有權限")

    async with console() as c:
        c.app._profiles = broken
        await c.press("f5")
        assert isinstance(c.app.screen, Dashboard)
        assert "[b]沒有權限" in next(iter(c.app._notifications)).message


async def test_f6_shows_what_was_passed_over_and_closes_again() -> None:
    async with console() as c:
        await c.press("f6")
        for words in ("這一刻不做的事", "撿物：先保命", "最近的動作", "程式狀況"):
            assert words in c.text
        # The state stays in sight.
        assert "模擬｜觀察中" in c.text and "白色藥水" in c.rows()[2]
        await c.press("escape")
        assert c.tab == "overview"


async def test_f7_switches_anything_but_a_replay() -> None:
    live = full_view(source=SourceKind.LIVE)
    async with console(live) as c:
        # The game asks the player before anything is sent (266 §16).
        assert "改為自動操作" in c.text and "F7" in c.rows()[-1] and "F8" not in c.rows()[-1]
        await c.press("f7", "f8")
        assert c.fake.asked() == [("set_mode", "active")]
    async with console() as c:
        await c.press("f7", "f7")
        assert c.fake.asked() == [("set_mode", "active"), ("set_mode", "observe")]
    async with console(full_view(source=SourceKind.REPLAY)) as c:
        await c.press("f7", "f8")
        assert c.fake.asked() == []
        assert "F7" not in c.rows()[-1] and "F8" not in c.rows()[-1] and "改為" not in c.text


async def test_observe_cannot_be_left_with_f7() -> None:
    async with console(read_only=True) as c:
        await c.press("f7")
        assert c.fake.asked() == []
        assert "F7" not in c.rows()[-1] and "改為" not in c.text


async def test_f8_picks_a_scenario() -> None:
    async with console() as c:
        await c.press("f8")
        assert "低血量" in c.text and "缺箭" in c.text
        await c.press("down", "enter")
        assert c.fake.asked() == [("select_scenario", "no-ammo")]
        assert isinstance(c.app.screen, Dashboard)
        assert "情境 缺箭" in c.text


@pytest.mark.parametrize("key", ["q", "ctrl+q", "ctrl+c"])
async def test_leaving_stops_and_shuts_down(key: str) -> None:
    async with console() as c:
        await c.pilot.press(key)
        await c.app.workers.wait_for_complete()
        assert not c.app.runner.error
    assert c.fake.calls[-1] == "shutdown"
    assert c.fake.calls.index("stop") < c.fake.calls.index("shutdown")
    assert c.fake.shutdowns == 1


# --- layout ------------------------------------------------------------------------------------


@pytest.mark.parametrize("size", [(200, 50), (120, 35), (100, 30), (80, 24), (60, 20)])
@pytest.mark.parametrize("friends", [0, 1, 11])
async def test_every_row_fills_the_screen_exactly(size: tuple[int, int], friends: int) -> None:
    async with console(demo_view(live=LiveStatus(party=party(friends))), size=size) as c:
        for page in "12345":
            await c.press(page)
            assert {cell_len(row) for row in c.rows()} == {size[0]}


@pytest.mark.parametrize("size", [(200, 50), (120, 35), (100, 30), (80, 24)])
async def test_a_whole_party_is_in_sight(size: tuple[int, int]) -> None:
    async with console(demo_view(live=LiveStatus(party=party(11))), size=size) as c:
        assert "隊伍　12 人" in c.text
        for n in range(1, 12):
            assert f"隊友{n}" in c.text, c.text
        c.fake.now = demo_view(live=LiveStatus(party=party(0)))
        await c.settle()
        await c.settle()
        assert "隊伍" not in c.text and "戰果" in c.text


async def test_the_list_of_commands() -> None:
    async with console(size=(100, 40)) as c:
        await c.press("ctrl+p")
        await c.pilot.pause(0.3)
        assert "要做什麼？" in c.text and "立刻停止，不再送出任何動作" in c.text and "看詳情" in c.text
        await c.press(*"看紀")
        await c.pilot.pause(0.3)
        assert "看物品" not in c.text
        await c.press("enter")
        await c.pilot.pause(0.3)
        await c.settle()
        assert c.tab == "log" and c.fake.asked() == []
        await c.press("ctrl+p", *"沒有的")
        await c.pilot.pause(0.3)
        assert "沒有這個指令" in c.text


async def test_rare_things_are_told_beside_the_page() -> None:
    async with console(demo_view()) as c:
        c.app._listen()
        now = c.fake.now
        c.fake.now = replace(now, self=replace(now.self, base_level=79))
        c.app._listen()
        await c.settle()
        assert [(told.title, told.message) for told in c.app._notifications] == [("升級了", "Base 升到 79 級")]


async def test_the_last_level_has_no_time_until_the_next() -> None:
    """Seen live: "1 分升級" at Base 99 for a whole night."""
    view = demo_view()
    async with console(replace(view, self=replace(view.self, base_exp_next=99_999_999))) as c:
        assert "已滿級" in c.text


@pytest.mark.parametrize("size", [(120, 35), (100, 30), (80, 25)])
async def test_wide_shows_all_of_it_at_once(size: tuple[int, int]) -> None:
    async with console(demo_view(), size=size) as c:
        for words in (
            "第 4 趟",
            "打怪撿物  12:03",
            "二連矢 Lv10 → 長老樹精",
            "距離 7 格，射得到",
            "3,120 / 4,860",
            "到 69% 回城",
            "Base 78",
            "1 時 56 分升級",
            "1,256,800",
            "這次 +61,200",
            "180 / 1,000",
            "要補",
            "補師",
            " 76%",
            "（4 次）",
        ):
            assert words in c.text, words
        assert any("獵人　小弓箭手" in row and "收益" in row for row in c.rows())
        assert any("現在" in row and row.count("長老樹精") == 2 and "7 格" in row for row in c.rows())
        assert not c.app.screen.query_one("#sheet").show_vertical_scrollbar


async def test_70_columns_stack_the_panels() -> None:
    async with console(demo_view(), size=(70, 45)) as c:
        titles = [
            next(i for i, row in enumerate(c.rows()) if title in row)
            for title in ("打怪撿物", "▌獵人", "▌收益", "▌隊伍　2 人", "▌補給", "▌最近的事")
        ]
        assert titles == sorted(set(titles))


async def test_60_columns_keep_what_matters() -> None:
    async with console(full_view(run_state=RunState.FAULTED, state_reason="補給用完"), size=(60, 14)) as c:
        for words in ("模擬｜觀察中", "故障", "補給用完", "42%  420 / 1,000", "21%  210 / 1,000", "停止"):
            assert words in c.text, words
        for words in ("收益", "隊伍", "收到傷害"):
            assert words not in c.text


@pytest.mark.parametrize("width", [60, 45, 30])
async def test_no_key_is_cut_in_two(width: int) -> None:
    async with console(size=(width, 20)) as c:
        words = c.rows()[-1].split()
        assert words[:2] == ["F1", "開始"] and len(words) % 2 == 0
        assert set(words[1::2]) <= {"開始", "暫停", "停止", "離開", "重載", "方案", "模式", "情境", "深淺", "指令"}


async def test_resizing_changes_the_layout() -> None:
    async with console(size=(100, 30)) as c:
        await c.pilot.resize_terminal(60, 30)
        await c.settle()
        assert "收益" not in c.text
        await c.pilot.resize_terminal(100, 30)
        await c.settle()
        assert "收益" in c.text and "F8" in c.rows()[-1]


# --- what is shown -----------------------------------------------------------------------------


async def test_unknown_values_are_not_drawn_as_zero() -> None:
    async with console(DashboardView(SourceKind.MOCK, Mode.OBSERVE, RunState.READY, "", "p")) as c:
        assert "未知  未知 / 未知" in c.text and "未知的地圖" in c.text
        assert "資料 未知" in c.text and "未連線" in c.text
        # A bar of nothing would say that there is none.
        assert not any("▆" in row for row in c.rows())
        assert "還沒讀到背包" in c.text


async def test_old_data_is_told() -> None:
    async with console(full_view(data_age_ms=900)) as c:
        assert "資料是" not in c.text
        c.fake.now = full_view(data_age_ms=4_200)
        await c.settle()
        assert "資料是 4 秒前的" in c.text


async def test_hostile_game_text() -> None:
    bad = "[red]x[/red]\x1b[2J"
    view = full_view(
        self=SelfState(name=bad),
        target=Unit("1", UnitKind.MONSTER, (1, 1), name=bad),
        decision=Decision(1, 0, None, bad),
        log=(LogLine(0, "事件", bad),),
    )
    async with console(view) as c:
        assert c.text.count("[red]x[/red]") == 4, c.text
        assert "\x1b" not in c.text
        for page in "2345":
            await c.press(page)
            assert "[red]x[/red]" in c.text and "\x1b" not in c.text


async def test_no_colour(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("NO_COLOR", "1")
    async with console(full_view(run_state=RunState.FAULTED)) as c:
        assert c.app.no_color
        assert "模擬｜觀察中" in c.text and "故障" in c.text
        assert any(isinstance(f, Monochrome) for f in c.app._filters)


async def test_an_unchanged_view_is_not_drawn_again(monkeypatch: pytest.MonkeyPatch) -> None:
    drawn: list[DashboardView] = []
    show = Dashboard.show

    def count(self: Dashboard, app: AgentConsole, view: DashboardView) -> None:
        drawn.append(view)
        show(self, app, view)

    async with console() as c:
        monkeypatch.setattr(Dashboard, "show", count)
        c.app.redraw()
        assert drawn == []
        c.fake.now = full_view(state_reason="換了")
        c.app.redraw()
        c.app.redraw()
        assert len(drawn) == 1


async def test_only_what_changed_is_drawn_again(monkeypatch: pytest.MonkeyPatch) -> None:
    async with console(demo_view()) as c:
        drawn: list[tuple[str | None, bool]] = []
        update = Static.update

        def note(self: Static, content: VisualType = "", *, layout: bool = True) -> None:
            drawn.append((self.id, layout))
            update(self, content, layout=layout)

        monkeypatch.setattr(Static, "update", note)
        c.fake.now = demo_view(data_age_ms=1_500, frame_index=99)
        await c.settle()
        assert drawn == []
        c.fake.now = demo_view(self=replace(c.fake.now.self, hp=3000))
        await c.settle()
        # Its rows stay as many as they were: nothing has to be placed anew.
        assert drawn == [("character", False)]


async def test_dark_and_light_are_kept(tmp_path: Path) -> None:
    file = tmp_path / "紀錄" / "畫面.json"
    async with console(look=Look(file)) as c:
        assert c.app.current_theme.dark
        await c.press("f9")
        assert not c.app.current_theme.dark
    async with console(look=Look(file)) as c:
        assert not c.app.current_theme.dark
    file.write_text("[", encoding="utf-8")
    assert Look(file).theme == Look().theme


# --- the log -----------------------------------------------------------------------------------


def upto(last: int, reason: str = "開始") -> DashboardView:
    words = "天地玄黃宇宙洪荒日月"
    rows = (LogLine(i, "事件", f"{words[i % 10]}第{i}行") for i in range(max(0, last - 60), last + 1))
    return full_view(log=tuple(rows), state_reason=reason)


async def test_the_log_goes_on_scrolling() -> None:
    """Also when what stands above it takes more rows than before, and with another page in between."""
    async with console(size=(100, 30)) as c:
        await c.press("2")
        for last, reason in ((80, "開始"), (80, "整補後仍不能出發" * 20), (119, "開始")):
            c.fake.now = upto(last, reason)
            await c.settle()
            await c.settle()
            assert f"第{last}行" in c.text
        await c.press("f6")
        c.fake.now = upto(160)
        await c.settle()
        await c.press("2")
        await c.settle()
        assert "第160行" in c.text
        assert "跟著最新的一行" in c.text

        journal = c.app.screen.query_one(Journal)
        journal.scroll_to(y=0, animate=False)
        await c.settle()
        c.fake.now = upto(161)
        await c.settle()
        await c.settle()
        assert "第161行" not in c.text, "the player is reading further up"
        # Older lines than the controller still has.
        assert "第20行" in c.text and "按 End" in c.text
        await c.press("end")
        await c.settle()
        c.fake.now = upto(170)
        await c.settle()
        await c.settle()
        assert "第170行" in c.text


async def test_what_came_while_another_page_was_open_is_there_too() -> None:
    """Seen live: those lines were blank rows, drawn for the width of a page that is not in sight, which is 0."""
    async with console(size=(100, 30)) as c:
        await c.press("2")
        c.fake.now = upto(3)
        await c.settle()
        await c.press("1")
        c.fake.now = upto(9)
        await c.settle()
        # The timer draws right after the key, before the page has its place.
        c.app.screen.query_one("#pages", ContentSwitcher).current = "log"
        c.app.redraw()
        await c.settle()
        c.fake.now = upto(12)
        await c.settle()
        assert [number for number in range(13) if f"第{number}行" not in c.text] == []


async def test_a_long_line_goes_on_below_its_own_words() -> None:
    """It broke at blanks only: 「32」 stood on a row alone, and the rest began at the edge."""
    said = "32 個怪物名稱和程式附的表不一樣，照遊戲的做：" + "「羅達蛙」" * 12
    async with console(full_view(log=(LogLine(5_000, "設定", said),)), size=(100, 30)) as c:
        await c.press("2")
        first, *more = [row.rstrip() for row in c.rows() if "羅達蛙" in row]
        assert "設定  32 個怪物名稱" in first and len(more) == 2
        # Under its first word, and no mark alone at an edge.
        assert {len(row) - len(row.lstrip()) for row in more} == {first.index("32") + 2}
        assert not any(row.lstrip()[0] in "」，：" or row[-1] == "「" for row in more)


async def test_the_log_is_sifted_and_searched() -> None:
    async with console(demo_view(), size=(120, 40)) as c:
        await c.press("2")
        assert "玩家手動操作" in c.text and "撿起 原木" not in c.text
        await c.choose("#log-filter", "動作")
        assert "撿起 原木：完成（身邊沒有怪）" in c.text and "玩家手動操作" not in c.text
        # One line for each action, the same again counted, and no numbers of operations.
        assert "二連矢 Lv10 → 長老樹精：完成（距離 7 格，射得到；SP 還有 61%）（3 次）" in c.text
        assert "r-04" not in c.text and "已確認" not in c.text
        await c.choose("#log-filter", "全部")
        assert "已送出" in c.text and "已確認" in c.text
        c.app.screen.query_one("#log-search", Input).value = "原木 已確認"
        await c.settle()
        assert "撿起 原木：已確認" in c.text and "二連矢 Lv10" not in "".join(c.rows()[4:])
        assert "4 行" in c.rows()[-2]


# --- the bag and the settings ------------------------------------------------------------------


async def test_the_bag_tells_what_happens_to_each_thing() -> None:
    async with console(demo_view(), size=(100, 30)) as c:
        await c.press("3")
        rows = {words[0]: words for row in c.rows() if (words := row.split())}
        assert rows["原木"][1:4] == ["214", "賣掉", "設定為可以賣"]
        assert rows["長老樹精卡片"][1:4] == ["1", "存倉", "卡片一律不賣"]
        assert "樹脂 × 122" in c.text
        assert "火箭矢 180 / 1,000 要補" in c.text and "蒼蠅翅膀 64 / 150" in c.text
        await c.choose("#goods-filter", "存倉")
        assert "長老樹精卡片" in c.text and "獵弓" not in c.text


async def test_the_settings_tell_where_they_are_written() -> None:
    async with console(demo_view(), size=(100, 30)) as c:
        await c.press("4")
        assert "回城的負重（return_weight_pct）：69　設定.yaml 第 44 行" in c.text and "attack_mode" not in c.text
        await c.press("down", "down", "down")
        assert "練功地圖（lock_map） › 地圖（map）" in c.text and "只在這張地圖打怪。" in c.text
        await c.choose("#plan-filter", "連預設值")
        assert "接戰方式（attack_mode）：active（主動找怪）　預設" in c.text


# --- failures ----------------------------------------------------------------------------------


async def test_a_failing_controller_is_shown_and_shut_down() -> None:
    fake = FakeController()

    def fail(_: FakeController) -> None:
        raise RuntimeError("引擎[b]壞了")

    fake.on_step = fail
    async with console(fake=fake) as c:
        assert "引擎[b]壞了。已停止操作" in c.text
        assert fake.calls == ["step", "stop", "shutdown"]


async def test_a_failing_screen_closes_the_gate_first() -> None:
    fake = FakeController()
    with pytest.raises(ZeroDivisionError):
        async with console(fake=fake) as c:
            fake.view_error = ZeroDivisionError()
            c.app.call_later(c.app.redraw)
            await c.pilot.pause()
    assert not fake.gate_open
    await c.app.runner.close()
    assert fake.calls[-1] == "shutdown"
    assert isinstance(c.app.runner.error, ZeroDivisionError)


async def test_run_console_shuts_down_however_the_screen_ends(monkeypatch: pytest.MonkeyPatch) -> None:
    fake = FakeController()
    app = AgentConsole(Runner(fake, Forever()), profiles=profile_names)

    async def broken() -> None:
        raise OSError("沒有終端機")

    monkeypatch.setattr(app, "run_async", broken)
    with pytest.raises(OSError):
        await run_console(app)
    assert fake.calls == ["stop", "shutdown"]
