from __future__ import annotations

from dataclasses import replace

import pytest
from rich.cells import cell_len
from rich.text import Text
from textual.content import Content
from ui_demo import demo_view, party
from ui_fakes import POTION, RULE, TICKET, full_view

from ro_agent.engine.play import Aim, Fate, Moved, Planned, Stock
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Mode,
    PartyMember,
    RunState,
    SelfState,
    SourceKind,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import ConfigDiff, DashboardView, Deed, LiveStatus, LogLine
from ro_agent.ui import hero, labels, members, panels, parts

# Wide enough that nothing is cut off.
WIDTH = 120


def words(text: Text | Content) -> list[str]:
    """Each row in words, with the columns one space apart."""
    return [" ".join(row.split()) for row in text.plain.splitlines()]


def told(view: DashboardView, error: BaseException | None = None, ended: bool = False, brief: bool = False) -> str:
    return parts.status(view, WIDTH, error, ended, brief=brief).plain


def empty_view() -> DashboardView:
    return DashboardView(SourceKind.MOCK, Mode.OBSERVE, RunState.READY, "", "p")


def test_unknown_is_never_zero() -> None:
    view = replace(empty_view(), run_state=RunState.RUNNING)
    assert words(parts.character(view, WIDTH)) == [
        "▌未知 名字未知 未知的地圖",
        "HP 未知 未知 / 未知",
        "SP 未知 未知 / 未知",
        "負重 未知",
        "Base 未知",
        "Job 未知",
    ]
    assert "資料 未知" in parts.header(view, WIDTH).plain
    earned = words(parts.income(view, WIDTH, 4))
    assert earned[1:] == ["Base 經驗／時 計算中", "Job 經驗／時 計算中", "Zeny 未知 花掉 0"]
    assert words(parts.stocks(view, WIDTH, 4)) == ["▌補給", "還沒讀到背包"]
    assert hero.doing(view)[0].plain == "還沒決定要做什麼"
    assert words(hero.target(view, WIDTH)) == ["沒有目標"]


def test_known_zero_and_half_known_values() -> None:
    view = replace(empty_view(), self=SelfState(hp=0, max_hp=100, sp=5))
    _, hp, sp, *_ = words(parts.character(view, WIDTH))
    assert hp.endswith("0% 0 / 100") and sp == "SP 未知 5 / 未知"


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
    assert words in parts.header(full_view(source=source, mode=mode), 100).plain


def test_the_player_is_told_who_holds_the_character() -> None:
    assert "操作的是 你自己，等你允許" in parts.header(demo_view(lease="等待授權"), WIDTH).plain
    # Whoever only watches holds nothing.
    assert "操作的是" not in parts.header(demo_view(mode=Mode.OBSERVE), WIDTH).plain


def test_the_centre_says_what_and_why() -> None:
    what, why = hero.doing(full_view())
    assert (what.plain.split(), why) == (["建議", "白色藥水", "×", "1"], "42% < 45%，剩 12 瓶")
    # Only what is really done is no advice.
    assert not hero.doing(full_view(mode=Mode.ACTIVE))[0].plain.startswith("建議")
    assert hero.doing(full_view(mode=Mode.ACTIVE, source=SourceKind.REPLAY))[0].plain.startswith("建議")
    waits, why = hero.doing(full_view(decision=Decision(1, 0, None, "附近沒有怪物")))
    assert (waits.plain, why) == ("不動作", "附近沒有怪物")
    walks, _ = hero.doing(full_view(decision=Decision(1, 0, None, "正在走向 (10, 12)"), open_tickets=(TICKET,)))
    assert walks.plain == "使用道具"
    stopped, why = hero.doing(full_view(decision=Decision(1, 0, None, "你動了滑鼠", halt="manual_takeover")))
    assert stopped.plain == f"停下：{labels.halt('manual_takeover')}" and why == "你動了滑鼠"
    paused, why = hero.doing(full_view(run_state=RunState.PAUSED, state_reason="玩家接管"))
    assert "按 F1" in paused.plain and why == "玩家接管"


def test_target_with_unknown_cell_and_hp() -> None:
    unit = Unit("1:1", UnitKind.MONSTER, (1, 1))
    assert words(hero.target(full_view(target=unit, self=SelfState()), WIDTH)) == ["未知 未知 未知"]
    near = hero.target(full_view(), WIDTH)
    assert words(near) == ["波利 5 格 未知"]


def test_the_centre_says_what_it_waits_for() -> None:
    lost = replace(TICKET, operation_id="op-0", state=TicketState.UNKNOWN, reason="沒有回覆")
    # The oldest is the one that is waited for.
    what, _ = hero.doing(full_view(open_tickets=(lost, TICKET)))
    assert "（結果不明，待確認：沒有回覆）" in what.plain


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
    for words in ("2 項不同", "設定.yaml 第 23 行", "舊　45%", "新　60%", "（沒有設定）", "缺少權限"):
        assert words in text
    # A refused reload shows the errors, not what an earlier one changed.
    refused = panels.reload_result(full_view(config_diff=diff, config_errors=("a.yaml 第 3 行",)), done=True).plain
    assert "a.yaml 第 3 行" in refused and "沿用舊設定" in refused and "60%" not in refused


def test_status_keeps_the_failure_reason() -> None:
    assert told(full_view(run_state=RunState.PAUSED, state_reason="玩家接管")) == "狀態　玩家接管"
    wrong = full_view(config_errors=("a.yaml 第 3 行：錯", "b"))
    assert "a.yaml 第 3 行：錯" in told(wrong) and "共 2 項" in told(wrong)
    # The page may tell what goes on, but never that something is wrong.
    assert told(full_view(), brief=True) == "" and "共 2 項" in told(wrong, brief=True)
    assert "已停止操作" in told(full_view(), RuntimeError("壞了"), brief=True)
    # A replay says itself how it ended.
    stopped = full_view(source=SourceKind.REPLAY, state_reason="重播已停止", run_state=RunState.READY)
    assert told(stopped, ended=True) == "狀態　重播已停止"
    # The game is gone: what to do comes first, not our own word for it.
    gone = told(full_view(source=SourceKind.LIVE, state_reason="和遊戲的連線中斷"), ended=True, brief=True)
    assert gone == "結束　遊戲關掉了，或外掛在遊戲裡被停止。按 Q 離開，再開始一次。和遊戲的連線中斷"


def test_a_friend_who_lies_there_or_is_away_has_no_health() -> None:
    lies, away, fine = (
        PartyMember("1", "阿波", hp=0, max_hp=100, alive=False),
        PartyMember("2", "安娜", hp=100, max_hp=100, online=False),
        PartyMember("3", "小白", hp=None, max_hp=100, map="payon", leader=True),
    )
    view = demo_view(live=LiveStatus(party=(lies, away, fine)))
    assert words(members.member_row(view, lies, 40)) == ["阿波 倒地"]
    assert words(members.member_row(view, away, 40)) == ["安娜 離線"]
    assert words(members.member_row(view, fine, 40)) == ["◆ 小白 未知 斐揚"]


def test_the_end_of_a_run_without_a_screen() -> None:
    assert panels.summary(full_view()).plain.splitlines() == [
        "模擬｜觀察中　方案 弓手練功",
        "狀態　進行中　自動打怪中",
        "時間　00:08:12",
        "HP  420 / 1000  42%",
        "SP  210 / 1000  21%",
        "擊殺 18  死亡 0",
        "經驗／時  Base 計算中  Job 計算中",
        "消耗道具  道具 504 號 × 1",
        "建議　白色藥水 × 1",
        "原因　42% < 45%，剩 12 瓶",
        "略過　二連矢：施放後只剩 198 SP（另 1 項，見 F6）",
        "規則　設定.yaml 第 23 行",
    ]
    assert "動作　白色藥水 × 1" in panels.summary(full_view(mode=Mode.ACTIVE)).plain
    halted = panels.summary(full_view(decision=Decision(1, 0, None, "你動了滑鼠", halt="manual_takeover"))).plain
    assert "不動作" in halted and labels.halt("manual_takeover") in halted
    nothing = panels.summary(empty_view()).plain
    assert "HP  未知 / 未知  未知" in nothing and "還沒決定要做什麼" in nothing


def test_details() -> None:
    text = panels.details(full_view(recent_tickets=(TICKET,), open_tickets=(TICKET,))).plain
    for words in ("類別　緊急", "道具 504 號 × 1", "撿物：先保命", "規則　設定.yaml 第 23 行", "第 5 版"):
        assert words in text
    # What the program calls an action within is nothing for people, and an action stands there once.
    assert "op-1" not in text and text.count("已送出，等待結果") == 1
    assert "還沒決定要做什麼" in panels.details(empty_view()).plain


def test_every_value_has_a_word() -> None:
    from ro_agent.engine import types

    assert set(labels.SOURCES) == set(types.SourceKind)
    assert set(labels.STATES) == set(types.RunState)
    assert set(labels.TICKETS) == set(types.TicketState)
    assert set(labels.ACTIONS) == set(types.ActionKind)
    assert set(labels.PRIORITIES) == set(types.Priority)


def test_hostile_text_is_harmless_everywhere() -> None:
    """Names come from the game, and other players choose theirs."""
    bad = "[red]x[/red]\x1b[2J\n\u202ey\x1b]52;c;QUFB\x07[@click=app.quit()]z[/]"
    shown = "[red]x[/red] y[@click=app.quit()]z[/]"
    demo = demo_view()
    assert demo.play is not None and demo.decision is not None
    things = replace(
        demo.play.survey,
        doing=bad,
        stocks=(Stock(1, bad, 1, 2, 3),),
        bag=(Planned(907, bad, 1, Fate.KEEP, 0, bad),),
    )
    deeds = (
        LogLine(1, "事件", bad),
        LogLine(2, "決策", bad, Deed(bad, ActionKind.ATTACK, why=bad)),
        LogLine(3, "票據", bad, Deed(bad, ActionKind.ATTACK, "op-1", TicketState.REJECTED, bad)),
    )
    view = replace(
        demo,
        self=replace(demo.self, name=bad, job_name=bad, map=bad),
        target=Unit("1", UnitKind.MONSTER, (1, 1), name=bad),
        decision=replace(demo.decision, intent=replace(POTION, label=bad, reason=bad)),
        state_reason=bad,
        profile_name=bad,
        scenario=bad,
        log=deeds,
        item_names={504: bad, 503: bad, 907: bad},
        config_errors=(bad,),
        config_warnings=(bad,),
        open_tickets=(replace(TICKET, reason=bad),),
        live=LiveStatus(
            party=tuple(replace(member, name=bad, map=bad) for member in party(3)),
            errand=bad,
            login=bad,
            name_differences=(bad,),
        ),
        play=replace(demo.play, survey=things),
    )
    friend = members.others(view)[0]
    drawn: dict[str, Text | Content] = {
        "header": parts.header(view, 600),
        "status": parts.status(view, 600, None, False, brief=False),
        "character": parts.character(view, 600),
        "income": parts.income(view, 600, 10),
        "stocks": parts.stocks(view, 600, 10),
        "every stock": parts.every_stock(view, 600),
        "head of the settings": parts.plan_head(view),
        "news of the settings": parts.plan_news(view),
        "hero": hero.hero(view, 600, 20),
        "target": hero.target(view, 600),
        "party": members.party(view, 600, 10),
        "log": panels.log(view.log),
        "details": panels.details(view),
        "reload": panels.reload_result(view, True),
        "summary": panels.summary(view),
    }
    drawn |= {f"bag {at}": cell for at, cell in enumerate(parts.bag_row(things.bag[0])) if at in (0, 3)}
    for name, text in drawn.items():
        assert not any(c in text.plain for c in "\x1b\u202e\r\x07"), name
        # As it is written, and not as an order to the screen. A name has a column of its own, and is cut to it.
        assert name in ("income", "stocks", "party") or shown in text.plain, (name, text.plain)
    assert "[red]" in members.member_row(view, friend, 80).plain


def test_the_step_of_the_planner_goes_before_what_the_game_shows() -> None:
    live = LiveStatus(errand="在倉庫整理")
    view = full_view(live=live)
    assert labels.errand(view) == "在倉庫整理" and "進度 在倉庫整理" in words(hero.hero(view, WIDTH, 10))
    view = replace(view, errand="負重 60%｜存取倉庫")
    assert labels.errand(view) == "負重 60%｜存取倉庫"
    centre = hero.hero(view, WIDTH, 10)
    assert "進度 負重 60%｜存取倉庫" in words(centre) and "在倉庫整理" not in centre.plain
    assert labels.errand(full_view()) is None


def test_a_warning_is_folded_in_its_own_column() -> None:
    """Textual breaks at a space: 「Base 和 Job」 stood alone and the rest of the sentence below it."""
    said = "Base 和 Job 都滿級了，不會再升，現在只賺錢。要繼續，在方案寫「job_change: 神射手」（會先去轉生）"
    view = replace(demo_view(), run_state=RunState.RUNNING, to_do=(said,))
    first, *more = parts.status(view, 60, None, False, brief=True).plain.splitlines()
    assert first.startswith("要你處理　Base 和 Job 都滿級了，") and cell_len(first) > 50
    assert more and all(line.startswith(" " * 10) and cell_len(line) <= 60 for line in more)


# --- seen when the recordings of live runs were played on this screen ---------------------------------


def test_a_full_level_is_a_full_gauge() -> None:
    view = demo_view()
    view = replace(view, self=replace(view.self, job_level=70, job_exp=0, job_exp_next=999_999_999))
    row = next(row for row in parts.character(view, 60).plain.splitlines() if "Job 70" in row)
    assert "已滿級" in row and "%" not in row


def test_a_map_loses_its_code_before_it_is_cut() -> None:
    view = demo_view()
    view = replace(view, self=replace(view.self, map="cmd_fild04", name="Tzhahun"))
    heads = {width: parts.character(view, width).plain.splitlines()[0] for width in (70, 46)}
    assert "（cmd_fild04 " in heads[70]
    assert heads[46].rstrip().endswith("克魔島克克魔海邊") and "…" not in heads[46]


def test_what_comes_next_goes_on_in_a_second_row_and_is_not_cut() -> None:
    view = demo_view()
    assert view.play is not None
    aims = tuple(Aim(name, "很長的一段說明" * 3, 1, 2, "Base") for name in ("轉職", "裝備", "精煉"))
    view = replace(view, play=replace(view.play, survey=replace(view.play.survey, aims=aims)))
    rows = hero.hero(view, 150, 8).plain.splitlines()
    first = next(at for at, row in enumerate(rows) if row.startswith(" 接著"))
    assert len(rows) == 8 and first == 6
    assert rows[6].count("Base 1 / 2") == 2 and rows[7].startswith(" " * 7 + "精煉")
    # Where there is no room for it, all of them share one.
    assert sum("Base 1 / 2" in row for row in hero.hero(view, 150, 7).plain.splitlines()) == 1


def test_a_list_goes_on_below_and_no_thing_is_torn_from_its_number() -> None:
    names = {item: f"第{item}種東西" for item in range(1, 9)}
    found = tuple(Moved(item, "bought", 1_000) for item in names)
    rows = parts.moved(found, (("bought", "買進"),), names, 50).plain.splitlines()
    assert len(rows) > 2 and all(cell_len(row) <= 50 for row in rows)
    assert rows[0].startswith(" 買進") and all(row.startswith(" " * 7) for row in rows[1:])
    assert all(row.count("種東西 × 1,000") == row.count("種東西") for row in rows)


def test_the_same_action_again_and_again_stands_there_once() -> None:
    talk = replace(TICKET, kind=ActionKind.DIALOG_NEXT, state=TicketState.CONFIRMED, reason=None)
    many = tuple(replace(talk, operation_id=f"op-{at}", created_ms=1_000 + at) for at in range(17))
    text = panels.details(full_view(recent_tickets=many)).plain
    assert text.count("對話下一頁　已確認") == 1 and "已確認（17 次）" in text
