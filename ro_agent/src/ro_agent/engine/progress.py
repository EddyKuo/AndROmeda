"""Keeps count of the round for the console (engine.play): stages, minutes, goods. At most once a second."""

from __future__ import annotations

from collections import deque
from collections.abc import Mapping

from ro_agent.engine.play import ROUND, Minute, Moved, Play, Stage, Survey
from ro_agent.engine.types import ActionKind, Frame, Ticket, TicketState, UnitKind
from ro_agent.engine.view import RunStats

EVERY_MS = 1_000
MINUTE_MS = 60_000
# Two hours: more than any console has columns.
MINUTES = 120
_WAYS = {
    ActionKind.SHOP_SELL: "sold",
    ActionKind.STORAGE_PUT: "stored",
    ActionKind.SHOP_BUY: "bought",
    ActionKind.STORAGE_TAKE: "taken",
}
_IN_TOWN = frozenset(ROUND) - {Stage.HUNT, Stage.TRAVEL} | {Stage.REPAIR}


class ProgressKeeper:
    def __init__(self) -> None:
        self.start()

    def start(self) -> None:
        """A new run. What the character carries is seen again at once."""
        self._play: Play | None = None
        self._seen_ms: int | None = None
        self._stage: Stage | None = None
        self._since_ms = 0
        self._rounds = 0
        # Hunted, and been to town since: the next hunt ends a round.
        self._hunted = self._visited = False
        self._minutes: deque[Minute] = deque([Minute()], maxlen=MINUTES)
        self._minute = 0
        # What the statistics said when the minute now going on began.
        self._base = self._last = (0, 0, 0)
        self._zeny: int | None = None
        self._moved: dict[tuple[int, str], int] = {}
        # Monster class to its name, of all that were in sight.
        self._names: dict[int, str] = {}

    @property
    def play(self) -> Play | None:
        return self._play

    def ticket(self, ticket: Ticket) -> None:
        """Each change of one. Only what the game has confirmed counts."""
        how = _WAYS.get(ticket.kind)
        if how is None or ticket.state is not TicketState.CONFIRMED:
            return
        rows = ticket.args.get("items")
        for row in rows if isinstance(rows, list | tuple) else (ticket.args,):
            if not isinstance(row, Mapping):
                continue
            item_id, amount = row.get("item_id"), row.get("amount", 1)
            if isinstance(item_id, int) and isinstance(amount, int):
                self._moved[item_id, how] = self._moved.get((item_id, how), 0) + amount

    def due(self, now_ms: int) -> bool:
        return self._seen_ms is None or not 0 <= now_ms - self._seen_ms < EVERY_MS

    def see(self, frame: Frame, running: bool, stats: RunStats, counters: Mapping[str, int], survey: Survey) -> None:
        now = frame.now_ms
        self._seen_ms = now
        self._see_stage(survey.stage, now)
        self._see_minute(stats, frame.self.zeny)
        if running and self._zeny is None:
            self._zeny = frame.self.zeny
        change = None if self._zeny is None or frame.self.zeny is None else frame.self.zeny - self._zeny
        picked = {
            (int(name.removeprefix("collected:")), "picked"): amount
            for name, amount in counters.items()
            if name.startswith("collected:")
        }
        self._names |= {
            unit.class_id: unit.name
            for unit in frame.units
            if unit.kind is UnitKind.MONSTER and unit.class_id is not None and unit.name
        }
        self._play = Play(
            survey=survey,
            stage_ms=now - self._since_ms if self._stage is not None else 0,
            rounds=self._rounds,
            minutes=tuple(self._minutes) if stats.active_ms else (),
            moved=tuple(Moved(i, how, n) for (i, how), n in sorted((picked | self._moved).items(), key=_most_first)),
            zeny_change=change,
            killed=self._killed(counters),
        )

    def _killed(self, counters: Mapping[str, int]) -> tuple[tuple[str, int], ...]:
        found: dict[str, int] = {}
        for counter, amount in counters.items():
            if counter.startswith("kills:"):
                name = self._names.get(int(counter.removeprefix("kills:")), "怪物")
                found[name] = found.get(name, 0) + amount
        return tuple(sorted(found.items(), key=lambda entry: (-entry[1], entry[0])))

    def _see_stage(self, stage: Stage | None, now: int) -> None:
        if stage is self._stage:
            return
        self._stage, self._since_ms = stage, now
        if stage is Stage.HUNT:
            if self._hunted and self._visited:
                self._rounds += 1
            self._hunted, self._visited = True, False
        elif stage in _IN_TOWN:
            self._visited = True

    def _see_minute(self, stats: RunStats, zeny: int | None) -> None:
        minute = stats.active_ms // MINUTE_MS
        total = (stats.base_exp_gained or 0, stats.job_exp_gained or 0, stats.kills)
        for _ in range(min(minute - self._minute, MINUTES)):
            self._minutes.append(Minute(zeny=self._minutes[-1].zeny))
            self._base = self._last
        self._minute = max(self._minute, minute)
        self._last = total
        base, job, kills = (max(0, now - then) for now, then in zip(total, self._base, strict=True))
        self._minutes[-1] = Minute(base, job, kills, zeny)


def _most_first(entry: tuple[tuple[int, str], int]) -> tuple[int, int]:
    (item_id, _), amount = entry
    return -amount, item_id
