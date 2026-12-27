from __future__ import annotations

from dataclasses import replace

from ui_fakes import TICKET, full_view

from ro_agent.engine.types import Mode, PartyMember, RunState, SourceKind
from ro_agent.engine.view import DashboardView, LiveStatus
from ro_agent.ui import panels
from ro_agent.ui.client_panel import Row, rows

ANNA = PartyMember("7", "安娜", map="prt_fild08", hp=40, max_hp=100, leader=True)
BO = PartyMember("8", "阿波", online=False)


def live_view(**changes: object) -> DashboardView:
    status = LiveStatus(
        login="要自己登入：密碼被拒絕",
        login_stopped=True,
        missing_permissions=("act.pickup",),
        name_differences=("物品「白色藥水」在遊戲裡是 #11503",),
        errand="往 prontera",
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


def test_says_the_same_as_the_console() -> None:
    found = rows(live_view(open_tickets=(TICKET,)))
    assert found[0] == {"type": "text", "text": "進行中｜實際執行", "tone": "good"}
    # The game's own window shows these.
    assert not [row for row in found if row.get("label") in ("HP", "SP")]
    assert of(found, "控制權")["tone"] == "warn"
    assert of(found, "目標")["value"] == "波利"
    assert of(found, "決定")["value"] == "白色藥水 × 1"
    assert of(found, "進度")["value"] == "往 prontera"
    assert of(found, "等待結果")["value"] == "使用道具　已送出，等待結果"
    texts = [row["text"] for row in found if row["type"] == "text"]
    assert "42% < 45%，剩 12 瓶" in texts and "control/config.yaml:23" in texts
    assert "要自己登入：密碼被拒絕" in texts and "缺少權限：撿物品" in texts
    table = found[-1]
    assert table["rows"] == [["安娜（隊長）", "40%", "prt_fild08"], ["阿波", "離線", "未知"]]


def test_the_console_tells_what_a_live_run_waits_for() -> None:
    said = panels.status(live_view()).plain
    for text in ("登入　要自己登入", "請到遊戲視窗確認自動操作", "缺少權限　撿物品", "統計無法保存"):
        assert text in said
    assert "進度  往 prontera" in panels.target(live_view()).plain
    more = panels.details(live_view()).plain
    assert "安娜（隊長）　HP 40%　prt_fild08" in more and "阿波　HP 離線　未知" in more
    assert "#11503" in more
    unknown = panels.details(live_view(live=LiveStatus())).plain
    assert "資料未知" in unknown and "名稱與隨附的表不同" not in unknown
    assert "沒有隊伍" in panels.details(live_view(live=LiveStatus(party=()))).plain


def test_an_offline_run_says_nothing_about_a_client() -> None:
    assert "登入" not in panels.status(full_view()).plain
    assert "隊伍" not in panels.details(full_view()).plain
