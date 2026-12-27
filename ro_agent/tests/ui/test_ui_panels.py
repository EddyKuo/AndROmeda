from __future__ import annotations

import re
from dataclasses import replace
from pathlib import Path

import pytest
from ui_fakes import POTION, RULE, TICKET, full_view

from ro_agent.engine.types import Decision, Mode, RunState, SelfState, SourceKind, TicketState, Unit, UnitKind
from ro_agent.engine.view import ConfigDiff, DashboardView, LiveStatus, LogLine, RunStats
from ro_agent.ui import labels, panels


def empty_view() -> DashboardView:
    return DashboardView(SourceKind.MOCK, Mode.OBSERVE, RunState.READY, "", "p")


def test_unknown_is_never_zero() -> None:
    view = empty_view()
    assert "HP  未知 / 未知  未知" in panels.character(view).plain
    assert "Base 未知  Job 未知" in panels.character(view).plain
    assert "負重 未知  箭矢 未知" in panels.character(view).plain
    assert "資料 未知" in panels.header(view, 200).plain
    assert "計算中" in panels.trip(view).plain
    assert "尚無決策" in panels.decision(view).plain
    for text in (panels.character(view), panels.target(view)):
        assert "0" not in text.plain


def test_known_zero_and_half_known_values() -> None:
    view = replace(empty_view(), self=SelfState(hp=0, max_hp=100, sp=5, ammo_item_id=0))
    text = panels.character(view).plain
    assert "HP  0 / 100  0%" in text
    assert "SP  5 / 未知  未知" in text
    assert "箭矢 未裝備" in text


def test_percent_does_not_round_up_over_a_threshold() -> None:
    assert panels.percent(4499, 10000) == "44%"


@pytest.mark.parametrize(
    ("source", "mode", "words"),
    [
        (SourceKind.MOCK, Mode.OBSERVE, "模擬｜觀察中"),
        (SourceKind.MOCK, Mode.ACTIVE, "模擬｜模擬執行"),
        (SourceKind.REPLAY, Mode.ACTIVE, "重播｜只比較決策"),
        (SourceKind.LIVE, Mode.ACTIVE, "連線遊戲｜實際執行"),
    ],
)
def test_source_and_mode_in_words(source: SourceKind, mode: Mode, words: str) -> None:
    assert words in panels.header(full_view(source=source, mode=mode), 100).plain


def test_decision_says_what_why_and_where() -> None:
    text = panels.decision(full_view()).plain.splitlines()
    assert text == [
        "建議　白色藥水 × 1",
        "原因　42% < 45%，剩 12 瓶",
        "略過　二連矢：施放後只剩 198 SP（另 1 項，見 F6）",
        "來源　control/config.yaml:23",
    ]
    assert panels.decision(full_view(mode=Mode.ACTIVE)).plain.startswith("動作　")
    idle = panels.decision(full_view(decision=Decision(1, 0, None, "附近沒有怪物", halt="manual_takeover"))).plain
    assert "不動作" in idle and "附近沒有怪物" in idle and "交回控制權" in idle


def test_target_with_unknown_cell_and_hp() -> None:
    unit = Unit("1:1", UnitKind.MONSTER, (1, 1))
    text = panels.target(full_view(target=unit, self=SelfState())).plain
    assert text.startswith("未知  距離 未知  HP 未知")


def test_tickets() -> None:
    assert "觀察模式不派送" in panels.target(full_view()).plain
    assert "重播不派送" in panels.target(full_view(source=SourceKind.REPLAY)).plain
    lost = replace(TICKET, operation_id="op-0", state=TicketState.UNKNOWN, reason="沒有回覆")
    text = panels.target(full_view(open_tickets=(lost, TICKET))).plain
    assert "使用道具　結果不明，待核對（另 1 張）" in text and "沒有回覆" in text


def test_log_is_bounded() -> None:
    many = tuple(LogLine(i, "事件", f"第{i}行") for i in range(5000))
    rows = panels.log(many).plain.splitlines()
    assert len(rows) == panels.LOG_LINES
    assert rows[-1].endswith("第4999行")


def test_reload_result() -> None:
    assert "讀取設定中" in panels.reload_result(full_view(), done=False).plain
    assert "相同" in panels.reload_result(full_view(), done=True).plain
    diff = (ConfigDiff("config.recovery_items.0.hp_below", "45%", "60%", RULE), ConfigDiff("config.x", None, "1"))
    text = panels.reload_result(full_view(config_diff=diff, config_warnings=("缺少權限",)), done=True).plain
    for words in ("2 項不同", "control/config.yaml:23", "舊　45%", "新　60%", "（沒有設定）", "缺少權限"):
        assert words in text
    # A refused reload shows the errors, not what an earlier one changed.
    refused = panels.reload_result(full_view(config_diff=diff, config_errors=("a.yaml 第 3 行",)), done=True).plain
    assert "a.yaml 第 3 行" in refused and "沿用舊設定" in refused and "60%" not in refused


def test_status_keeps_the_failure_reason() -> None:
    assert "玩家接管" in panels.status(full_view(run_state=RunState.PAUSED, state_reason="玩家接管")).plain
    both = panels.status(full_view(state_reason="自動打怪中", config_errors=("a.yaml 第 3 行：錯", "b"))).plain
    assert "自動打怪中" in both and "a.yaml 第 3 行：錯" in both and "共 2 項" in both
    assert "已停止派送" in panels.status(full_view(), RuntimeError("壞了")).plain
    # A replay says itself how it ended.
    stopped = full_view(source=SourceKind.REPLAY, state_reason="重播已停止")
    assert panels.status(stopped, ended=True).plain == "狀態　重播已停止"
    # The game is gone: what to do comes first, not our own word for it.
    gone = panels.status(full_view(source=SourceKind.LIVE, state_reason="和遊戲的連線中斷"), ended=True).plain
    assert gone == "狀態　遊戲關掉了，或外掛在遊戲裡被停止。按 Q 離開，再開始一次。和遊戲的連線中斷"


def test_details() -> None:
    text = panels.details(full_view(recent_tickets=(TICKET,), open_tickets=(TICKET,))).plain
    for words in ("優先序　緊急", "道具 504 號 × 1", "撿物：先保命", "快照修訂 30", "控制 4　方案 5", "op-1"):
        assert words in text
    assert text.count("op-1") == 1
    assert "快照修訂 未知" in panels.details(empty_view()).plain


def test_every_value_has_a_word() -> None:
    from ro_agent.engine import types

    assert set(labels.SOURCES) == set(types.SourceKind)
    assert set(labels.STATES) == set(types.RunState)
    assert set(labels.TICKETS) == set(types.TicketState)
    assert set(labels.ACTIONS) == set(types.ActionKind)
    assert set(labels.PRIORITIES) == set(types.Priority)


def test_hostile_text_is_harmless_everywhere() -> None:
    bad = "[red]x[/red]\x1b[2J\n\u202ey"
    view = full_view(
        self=SelfState(name=bad, job_name=bad, map=bad, cell=(1, 1)),
        target=Unit("1", UnitKind.MONSTER, (1, 1), name=bad),
        decision=Decision(1, 0, replace(POTION, label=bad, reason=bad), ""),
        stats=RunStats(),
        state_reason=bad,
        profile_name=bad,
        log=(LogLine(0, "事件", bad),),
        config_errors=(bad,),
        open_tickets=(replace(TICKET, reason=bad),),
    )
    for text in (
        panels.header(view, 100),
        panels.status(view),
        panels.character(view),
        panels.decision(view),
        panels.target(view),
        panels.log(view.log),
        panels.details(view),
        panels.reload_result(view, True),
        panels.summary(view),
    ):
        assert "[red]x[/red]" in text.plain
        assert not any(c in text.plain for c in "\x1b\u202e\r")


def test_every_way_a_run_can_halt_has_a_name() -> None:
    package = Path(labels.__file__).parents[1]
    code = r'(?:Halt|Interruption|leave|get_away|request)\((?:s, )?\s*"([a-z_]+)"'
    found = {name for file in package.rglob("*.py") for name in re.findall(code, file.read_text(encoding="utf-8"))}
    assert {"death", "danger", "no_supply", "storage_refused"} <= found
    # A trip can begin for these; if it cannot, the run halts under another name.
    assert found - {"bag_full", "job"} <= set(labels.HALTS)


def test_the_step_of_the_planner_goes_before_what_the_game_shows() -> None:
    live = LiveStatus(errand="在倉庫整理")
    view = full_view(live=live)
    assert labels.errand(view) == "在倉庫整理" and "在倉庫整理" in panels.target(view).plain
    view = replace(view, errand="負重 60%｜存取倉庫")
    assert labels.errand(view) == "負重 60%｜存取倉庫"
    assert "存取倉庫" in panels.target(view).plain and "在倉庫整理" not in panels.target(view).plain
    assert labels.errand(full_view()) is None
