"""One line for each action, whatever the controller wrote about it."""

from __future__ import annotations

from ro_agent.engine.types import ActionKind, TicketState
from ro_agent.engine.view import Deed, LogLine
from ro_agent.ui.digest import LogBook, Told, passes

SELL = ActionKind.SHOP_SELL
HEAL = ActionKind.USE_ITEM


def meant(label: str, why: str, kind: ActionKind = HEAL, advice: bool = False) -> LogLine:
    return LogLine(1, "決策", f"決定{label}：{why}", Deed(label, kind, why=why, advice=advice))


def step(name: str, state: TicketState, label: str = "喝水", why: str = "", kind: ActionKind = HEAL) -> LogLine:
    return LogLine(2, "票據", f"{name} {label}：{state}", Deed(label, kind, name, state, why))


def told(*log: LogLine) -> list[str]:
    book = LogBook()
    # As it comes: line by line, out of a log that forgets.
    for end in range(1, len(log) + 1):
        book.hear(log[max(0, end - 3) : end])
    assert book.raw_count == len(log)
    return [entry.text for entry in book.told]


def test_an_action_is_one_line_with_its_reason_and_result() -> None:
    assert told(
        meant("喝水", "HP 40%"),
        step("r-1", TicketState.QUEUED),
        step("r-1", TicketState.SENT),
        # The controller has forgotten the label by now: the first one stays.
        step("r-1", TicketState.CONFIRMED, "使用物品"),
    ) == ["喝水：完成（HP 40%）"]


def test_a_failure_tells_why_it_failed() -> None:
    assert told(meant("喝水", "HP 40%"), step("r-1", TicketState.REJECTED, why="手上沒有")) == [
        "喝水：沒成功（手上沒有）"
    ]


def test_a_late_answer_comes_after_the_doubt() -> None:
    lines = told(step("r-1", TicketState.UNKNOWN), step("r-1", TicketState.CONFIRMED, "使用物品"))
    assert lines == ["喝水：結果不明", "喝水：完成"]


def test_the_reason_of_another_action_is_not_taken() -> None:
    assert told(meant("撿起 原木", "沒有怪"), step("r-1", TicketState.CONFIRMED)) == ["喝水：完成"]


def test_advice_and_waiting_are_told_at_once() -> None:
    waits = LogLine(1, "票據", "喝水：等 r-1 結案，先不送", Deed("喝水", HEAL, why="等上一個動作有結果"))
    assert told(meant("喝水", "HP 40%", advice=True), waits) == ["建議 喝水：HP 40%", "喝水：等上一個動作有結果"]


def test_what_is_important() -> None:
    book = LogBook()
    book.hear(
        (
            step("r-1", TicketState.CONFIRMED),
            step("r-2", TicketState.REJECTED),
            step("r-3", TicketState.CONFIRMED, "賣掉 原木 × 3", kind=SELL),
            LogLine(1, "事件", "受到 5 傷害，HP 10"),
            LogLine(2, "事件", "受到 1,205 傷害，HP 9"),
            LogLine(3, "決策", "沒有怪"),
        )
    )
    assert [entry.text for entry in book.told if passes("重要", entry)] == [
        "喝水：沒成功",
        "賣掉 原木 × 3：完成",
        "受到 5 傷害，HP 10",
        "受到 1,205 傷害，HP 9",
    ]
    assert book.important[-1] == Told(2, "事件", "受到 1,205 傷害，HP 9", True, 2)


def test_two_sources_may_write_into_the_log() -> None:
    a, b, c = (LogLine(i, "連線", str(i)) for i in range(3))
    book = LogBook()
    book.hear((a, c))
    book.hear((a, b, c))
    book.hear((a, b, c, c))
    assert [entry.text for entry in book.raw] == ["0", "2", "1", "2"]
