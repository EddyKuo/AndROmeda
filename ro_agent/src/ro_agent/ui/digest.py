"""The log as a player reads it: one line for each action with how it ended, the same again counted, not repeated.

The log itself has a line for each step of each operation. That stays, behind 「全部」, for finding out what went wrong.
"""

from __future__ import annotations

import re
from collections import Counter, deque
from collections.abc import Iterable
from dataclasses import dataclass, replace

from ro_agent.engine.types import ActionKind, TicketState
from ro_agent.engine.view import Deed, LogLine

KEPT = 1_000
ACTION = "動作"
#: They matter whatever the player looks for.
IMPORTANT = frozenset({"狀態", "設定", "事件", "錯誤", "登入", "連線", "重播"})
#: What changes the bag or the purse for good.
TRADES = frozenset(
    {
        ActionKind.SHOP_BUY,
        ActionKind.SHOP_SELL,
        ActionKind.BARTER_BUY,
        ActionKind.REPAIR,
        ActionKind.REFINE_DO,
        ActionKind.CARD_INSERT,
        ActionKind.STORAGE_PUT,
        ActionKind.STORAGE_TAKE,
    }
)
RESULTS = {
    TicketState.CONFIRMED: "完成",
    TicketState.DISPATCHED: "做了",
    TicketState.NO_OP: "不必做",
    TicketState.REJECTED: "沒成功",
    TicketState.CANCELLED: "取消",
    TicketState.TIMED_OUT: "等不到結果",
    TicketState.UNKNOWN: "結果不明",
}
FAILED = frozenset({TicketState.REJECTED, TicketState.TIMED_OUT, TicketState.UNKNOWN})
_NUMBERS = re.compile(r"\d[\d,.]*")


@dataclass(frozen=True, slots=True)
class Told:
    at_ms: int
    category: str
    text: str
    important: bool = False
    # How often in a row, but for the numbers in it.
    times: int = 1

    def like(self, other: Told) -> bool:
        return self.category == other.category and _NUMBERS.sub("", self.text) == _NUMBERS.sub("", other.text)


#: Name of a filter to the categories of ``Told`` it lets through. 重要 goes by the lines themselves.
FILTERS: dict[str, frozenset[str]] = {
    "重要": frozenset(),
    "動作": frozenset({ACTION, "決策"}),
    "事件": frozenset({"事件"}),
    "設定": frozenset({"設定"}),
    "錯誤": frozenset({"錯誤"}),
    "全部": frozenset(),
}
#: The only one that shows the log as it is.
RAW = "全部"


def passes(name: str, told: Told) -> bool:
    return told.important if name == "重要" else told.category in FILTERS[name]


def fold(before: Told | None, told: Told) -> Told | None:
    """Both as one line, the newer one; None: they are two."""
    return replace(told, times=before.times + told.times) if before is not None and before.like(told) else None


class LogBook:
    """All that the console has heard since it opened: more than the controller keeps."""

    def __init__(self) -> None:
        self.raw: deque[LogLine] = deque(maxlen=KEPT)
        self.told: deque[Told] = deque(maxlen=KEPT)
        # Folded, for the overview.
        self.important: deque[Told] = deque(maxlen=40)
        # How many of each there have ever been, for whoever reads on from where they were.
        self.raw_count = self.told_count = 0
        self._last: tuple[LogLine, ...] = ()
        # What an operation is about, until it has ended: only its first line says it.
        self._deeds: dict[str, Deed] = {}
        self._meant: Deed | None = None

    def hear(self, log: tuple[LogLine, ...]) -> None:
        if log == self._last:
            return
        new, self._last = added(self._last, log), log
        for entry in new:
            self.raw.append(entry)
            self.raw_count += 1
            if (told := self._digest(entry)) is not None:
                self.told.append(told)
                self.told_count += 1
                if told.important:
                    if self.important and (one := fold(self.important[-1], told)) is not None:
                        self.important[-1] = one
                    else:
                        self.important.append(told)

    def _digest(self, entry: LogLine) -> Told | None:
        deed = entry.deed
        if deed is None:
            return Told(entry.at_ms, entry.category, entry.text, entry.category in IMPORTANT)
        if not deed.operation:
            if deed.advice:
                return Told(entry.at_ms, ACTION, f"建議 {deed.label}：{deed.why}")
            if entry.category == "決策":
                # Its result comes with the operation.
                self._meant = deed
                return None
            return Told(entry.at_ms, ACTION, f"{deed.label}：{deed.why}")
        first = self._deeds.get(deed.operation)
        if first is None:
            meant = self._meant
            why = meant.why if meant is not None and meant.label == deed.label else ""
            first = self._deeds[deed.operation] = Deed(deed.label, deed.kind, why=why)
        if deed.state not in RESULTS:
            return None
        if deed.state not in (TicketState.TIMED_OUT, TicketState.UNKNOWN):
            del self._deeds[deed.operation]
        failed = deed.state in FAILED
        why = deed.why or ("" if failed else first.why)
        text = f"{first.label}：{RESULTS[deed.state]}{f'（{why}）' if why else ''}"
        return Told(entry.at_ms, ACTION, text, failed or deed.kind in TRADES)


def added(old: Iterable[LogLine], new: Iterable[LogLine]) -> list[LogLine]:
    """The lines of a bounded log that were not in it before, wherever they stand: two sources write into it."""
    known = Counter(old)
    found = []
    for entry in new:
        if known[entry] > 0:
            known[entry] -= 1
        else:
            found.append(entry)
    return found
