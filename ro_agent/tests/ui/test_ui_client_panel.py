from __future__ import annotations

from dataclasses import replace

from ui_fakes import TICKET, full_view

from ro_agent.engine.types import Decision, Mode, PartyMember, RunState, Skipped, SourceKind
from ro_agent.engine.view import DashboardView, LiveStatus
from ro_agent.ui import hero, panels, parts
from ro_agent.ui.client_panel import Row, rows

ANNA = PartyMember("7", "安娜", map="prt_fild08", hp=40, max_hp=100, leader=True)
BO = PartyMember("8", "阿波", online=False)


def live_view(**changes: object) -> DashboardView:
    status = LiveStatus(
        login="要自己登入：密碼被拒絕",
        login_stopped=True,
        missing_permissions=("act.pickup",),
        name_differences=("物品「白色藥水」在遊戲裡是 #11503",),
        errand="前往普隆德拉（prontera）",
        party=(ANNA, BO),
        keeping="統計無法保存",
    )
    view = full_view(source=SourceKind.LIVE, mode=Mode.ACTIVE, live=status, lease="等待授權")
    return replace(view, **changes)  # type: ignore[arg-type]


def of(found: list[Row], label: str) -> Row:
    return next(row for row in found if row.get("label") == label)


def test_every_row_has_a_shape_the_client_knows() -> None:
    keys = {
        "text": {"type", "text", "tone"},
        "pair": {"type", "label", "value", "tone"},
        "table": {"type", "columns", "rows"},
    }
    empty = DashboardView(SourceKind.LIVE, Mode.OBSERVE, RunState.READY, "", "p")
    for view in (live_view(), full_view(), empty):
        for row in rows(view):
            assert set(row) == keys[row["type"]]
            if "tone" in row:
                assert row["tone"] in ("normal", "good", "warn", "bad", "dim")
            if row["type"] == "table":
                assert all(len(cells) == len(row["columns"]) for cells in row["rows"])


def test_what_only_the_player_can_change_stands_in_the_window() -> None:
    view = live_view(decision=Decision(0, 0, None, "找怪", (Skipped("撿東西", "太遠"),)), to_do=("不會再升",))
    found = rows(view)
    assert {"type": "text", "text": "不會再升", "tone": "warn"} in found
    assert "太遠" not in str(found)
    # The console says it above every page.
    assert "要你處理　不會再升" in parts.status(view, 100, None, False, brief=True).plain
    assert parts.alarms(replace(full_view(), to_do=("不會再升",)), None, False)


def test_says_the_same_as_the_console() -> None:
    found = rows(live_view(open_tickets=(TICKET,)))
    assert found[0] == {"type": "text", "text": "進行中｜實際執行", "tone": "good"}
    # The game's own window shows these.
    assert not [row for row in found if row.get("label") in ("HP", "SP")]
    assert of(found, "操作的是")["tone"] == "warn"
    assert of(found, "目標")["value"] == "波利"
    assert of(found, "現在")["value"] == "白色藥水 × 1"
    assert of(found, "進度")["value"] == "前往普隆德拉"
    assert of(found, "等待結果")["value"] == "使用道具　已送出，等待結果"
    # On the way to a monster nothing new is decided, and it does not stand still either. Seen live: 「決定 不動作」.
    walks = rows(live_view(open_tickets=(TICKET,), decision=Decision(1, 0, None, "接近波利：正在走向 (10, 12)")))
    assert of(walks, "現在")["value"] == "使用道具" and "等待結果" not in str(walks)
    texts = [row["text"] for row in found if row["type"] == "text"]
    assert "42% < 45%，剩 12 瓶" in texts and "規則：設定.yaml 第 23 行" in texts
    assert "要自己登入：密碼被拒絕" in texts and "缺少權限：撿物品" in texts
    table = found[-1]
    assert table["rows"] == [["安娜（隊長）", "40%", "普隆德拉原野"], ["阿波", "離線", "未知"]]


def test_the_time_of_a_run_of_days_is_whole() -> None:
    view = live_view()
    row = of(rows(replace(view, stats=replace(view.stats, active_ms=(100 * 60 + 45) * 60_000))), "這次")
    assert row["value"] == "100:45　擊殺 18　死亡 0"


def test_the_console_tells_what_a_live_run_waits_for() -> None:
    said = parts.status(live_view(), 100, None, False, brief=True).plain
    for text in ("登入　要自己登入", "請到遊戲視窗確認自動操作", "缺少權限　撿物品", "統計無法保存"):
        assert text in said
    assert "進度  前往普隆德拉" in hero.hero(live_view(), 100, 10).plain
    more = panels.details(live_view()).plain
    assert "安娜（隊長）　HP 40%　普隆德拉原野（prt_fild08）" in more and "阿波　HP 離線　未知的地圖" in more
    assert "#11503" in more
    unknown = panels.details(live_view(live=LiveStatus())).plain
    assert "資料未知" in unknown and "編號和隨附的表不同" not in unknown
    assert "沒有隊伍" in panels.details(live_view(live=LiveStatus(party=()))).plain


def test_an_offline_run_says_nothing_about_a_client() -> None:
    assert "登入" not in parts.status(full_view(), 100, None, False, brief=False).plain
    assert "隊伍" not in panels.details(full_view()).plain


def test_a_long_line_is_not_cut() -> None:
    """The client cuts what does not fit into its right column, and folds a row that is only text. Seen live."""
    short = replace(live_view(), decision=Decision(1, 0, None, "", halt=None), play=None)
    long = "全自動｜克雷斯特漢姆古城 修道院｜製作箭矢：枯木汁"
    assert of(rows(replace(short, profile_text="弓手練功")), "方案")["value"] == "弓手練功"
    assert {"type": "text", "text": f"方案　{long}", "tone": "normal"} in rows(replace(short, profile_text=long))
