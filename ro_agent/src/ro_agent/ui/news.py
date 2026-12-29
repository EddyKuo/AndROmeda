"""What has happened that a player likes to see: kills, loot, levels, trips. Told from two views, one after the other.

The log tells what the program does. This is what comes of it. Nothing here is asked of the engine, and the first view
of a run is only looked at: what was before is no news.
"""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass, replace
from enum import Enum
from typing import Literal

from ro_agent.engine.play import Play, Stage
from ro_agent.engine.view import DashboardView
from ro_agent.rules import map_names
from ro_agent.ui.draw import number

KEPT = 80
#: The same again within this time is counted, not told anew.
TOGETHER_MS = 60_000
CARD = "卡片"
_IN_TOWN = frozenset({Stage.SUPPLY, Stage.STORE, Stage.SELL, Stage.REPAIR})


class Kind(Enum):
    KILL = "打倒"
    LOOT = "撿到"
    PRIZE = "寶物"
    LEVEL = "升級"
    JOB = "轉職"
    DEATH = "倒地"
    TOWN = "回城"
    OUT = "出門"


@dataclass(frozen=True, slots=True)
class Happening:
    at_ms: int
    kind: Kind
    text: str
    amount: int = 0


@dataclass(frozen=True, slots=True)
class Toast:
    """What is worth looking up for."""

    title: str
    text: str
    severity: Literal["information", "warning", "error"] = "information"
    seconds: float = 8


class News:
    def __init__(self) -> None:
        self.happened: deque[Happening] = deque(maxlen=KEPT)
        self._before: DashboardView | None = None
        # Hunting since it was last in town.
        self._hunted = False
        # What the statistics of the whole run said when the trip now going on began. None: the purse was not known.
        self._kills = 0
        self._zeny: int | None = 0

    def hear(self, view: DashboardView) -> list[Toast]:
        before, self._before = self._before, view
        if before is None or view.stats.active_ms < before.stats.active_ms or view.stats.kills < before.stats.kills:
            # Another run: its numbers begin at nothing.
            self._see_stage(view)
            self._kills = view.stats.kills
            self._zeny = (view.play.zeny_change if view.play else None) or 0
            return []
        now = _now(view)
        found = [*self._see_self(before, view, now), *self._see_death(before, view, now)]
        if view.play is not None and view.play is not before.play:
            self._see_goods(before.play or Play(), view, now, found)
            found += self._see_trip(view, now)
        return found

    def _add(self, now: int, kind: Kind, text: str, amount: int = 0) -> None:
        if amount:
            for at in range(len(self.happened) - 1, -1, -1):
                old = self.happened[at]
                if now - old.at_ms > TOGETHER_MS:
                    break
                if old.kind is kind and old.text == text:
                    self.happened[at] = replace(old, amount=old.amount + amount)
                    return
        self.happened.append(Happening(now, kind, text, amount))

    def _see_self(self, before: DashboardView, view: DashboardView, now: int) -> list[Toast]:
        old, me = before.self, view.self
        found: list[Toast] = []
        if old.name != me.name or None in (old.job_name, me.job_name, old.base_level, me.base_level):
            return found
        if old.job_name != me.job_name:
            self._add(now, Kind.JOB, f"{old.job_name} → {me.job_name}")
            return [Toast("轉職了", f"從{old.job_name}變成{me.job_name}", seconds=20)]
        for word, was, level in (
            ("Base", old.base_level, me.base_level),
            ("Job", old.job_level, me.job_level),
        ):
            if was is not None and level is not None and level > was:
                self._add(now, Kind.LEVEL, f"{word} {level}")
                found.append(Toast("升級了", f"{word} 升到 {level} 級"))
        return found

    def _see_death(self, before: DashboardView, view: DashboardView, now: int) -> list[Toast]:
        if view.stats.deaths <= before.stats.deaths:
            return []
        where = map_names.told(view.self.map or before.self.map)
        self._add(now, Kind.DEATH, where)
        return [Toast("角色倒地", f"在{where}，這次第 {view.stats.deaths} 次", "error", 30)]

    def _see_goods(self, old: Play, view: DashboardView, now: int, toasts: list[Toast]) -> None:
        play = view.play
        assert play is not None
        dead = {kind.class_id: kind.amount for kind in old.killed}
        for kind in play.killed:
            if (more := kind.amount - dead.get(kind.class_id, 0)) > 0:
                self._add(now, Kind.KILL, kind.name, more)
        had = {moved.item_id: moved.amount for moved in old.moved if moved.how == "picked"}
        for moved in play.moved:
            if moved.how == "picked" and (more := moved.amount - had.get(moved.item_id, 0)) > 0:
                name = view.item_names.get(moved.item_id) or f"道具 {moved.item_id} 號"
                prize = name.endswith(CARD)
                self._add(now, Kind.PRIZE if prize else Kind.LOOT, name, more)
                if prize:
                    toasts.append(Toast("撿到卡片", name, seconds=30))

    def _see_stage(self, view: DashboardView) -> bool:
        """Whether it has just come to town from the hunt."""
        stage = None if view.play is None else view.play.survey.stage
        if stage is Stage.HUNT:
            self._hunted = True
        came = self._hunted and stage in _IN_TOWN
        if came:
            self._hunted = False
        return came

    def _see_trip(self, view: DashboardView, now: int) -> list[Toast]:
        play, hunted = view.play, self._hunted
        assert play is not None
        came = self._see_stage(view)
        if came:
            kills, self._kills = view.stats.kills - self._kills, view.stats.kills
            self._add(now, Kind.TOWN, f"第 {play.rounds + 1} 趟，打倒 {number(kills)} 隻")
            return [Toast("回到城裡", f"第 {play.rounds + 1} 趟打完了，打倒 {number(kills)} 隻")]
        if not hunted and self._hunted and play.rounds:
            # Only now: what the trip has brought was sold, and what it used up bought anew.
            before, self._zeny = self._zeny, play.zeny_change
            change = "" if before is None or self._zeny is None else f"，上一趟 Zeny {self._zeny - before:+,}"
            self._add(now, Kind.OUT, f"第 {play.rounds + 1} 趟開始{change}")
        return []


def _now(view: DashboardView) -> int:
    """By the clock of the log."""
    if view.decision is not None:
        return view.decision.now_ms
    return view.log[-1].at_ms if view.log else view.stats.active_ms
