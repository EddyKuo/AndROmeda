"""What the gear list of its career (ro_agent/gear_goals) puts into the hand of whoever follows a route, and how much
harder that hits than the best weapon of the shops, which is what the routes assume (``dps``).

Used by ground_fighters.py from Base 95 on: before that the lists hold little that a shop has not got too.
"""

from __future__ import annotations

import json
import math
from collections.abc import Callable, Iterable, Mapping, Sequence
from pathlib import Path
from typing import Any, NamedTuple

from ground_nature import Nature
from weapon_power import STYLES, Armoury

from ro_agent.rules import job_tree
from ro_agent.rules.grounds import DEADLY, Fighter, reckon

#: The levels that this is for: what the fourth job wears is not on the lists yet.
FIRST, LAST = 95, 199
#: Longer than this ro-agent does not hunt for a piece: items.gear goal_max_hours and, from the third job on,
#: goal_max_hours_third (models.py).
THIRD, MOST_HOURS, MOST_HOURS_THIRD = 100, 4.0, 80.0
#: How many levels lie between two looks at whether a hunt has become short enough.
STEP = 5
#: EQP_HAND_R, as presets/gear_goals.json has the places.
RIGHT_HAND = 2


class Held(NamedTuple):
    item: int
    refine: int
    #: Attack or magic attack with the refining, as items show it.
    attack: int
    #: To what the best weapon of the shops does without refining.
    harder: float
    #: Until it has fallen once, on average, at the rates of the original game. 0: bought, or given for a quest.
    hours: float
    #: What it does, to be compared with others of this route and level only (weapon_power.py).
    power: float
    #: The cards that are hunted for to fill its holes, and the hours for all of them.
    cards: tuple[int, ...] = ()
    card_hours: float = 0.0


class Rack:
    def __init__(self, rathena: Path, nature: Nature, presets: Path) -> None:
        self.armoury, self.known = Armoury(rathena, nature.world), nature.known
        lists = json.loads((presets / "gear_goals.json").read_text(encoding="utf-8"))
        self.careers: Sequence[Mapping[str, Any]] = lists["careers"]
        self.penalty: Sequence[tuple[int, int]] = lists["penalty"]

    def held(
        self,
        route: Mapping[str, Any],
        job: int,
        style: str,
        stats: Mapping[str, int],
        sold: Iterable[int],
        level: int,
        young: Callable[[int], Fighter],
    ) -> Held | None:
        """``sold``: the weapons of the shops that can be worn at this level. The strongest of them is held against the
        one of the list, or if they have none of our kind, what the list begins the third job with. ``young``: who
        follows the route at a level, without the list."""
        ways = STYLES.get(str(route["key"]))
        if ways is None or not FIRST <= level <= LAST:
            return None
        rows, magic = self.armoury.rows, young(level).magic
        ours = [goal for goal in self._goals(route, job, style, level) if rows[goal["item"]]["SubType"] in ways.kinds]

        def power(item: int, refine: int, cards: Sequence[int] = ()) -> float:
            shot = self.armoury.best_shot(item, level, stats, ways, refine)
            return self.armoury.power(item, refine, level, stats, ways, shot, cards)

        for goal in ours:
            item: int = goal["item"]
            safe = self.armoury.safe(item)
            if goal.get("wear_at", 0) > safe:
                continue
            hours = self._hours(goal["get"], max(FIRST, goal["from"]), level, young)
            if hours == math.inf:
                continue
            refine = min(goal.get("refine", 0), safe)
            shown = "MagicAttack" if magic else "Attack"
            usual = [(int(rows[i].get(shown) or 0), i) for i in sold if i in rows and rows[i]["SubType"] in ways.kinds]
            first = next((other["item"] for other in ours if other["from"] <= THIRD), ours[-1]["item"])
            attack = int(rows[item].get(shown) or 0)
            each = self._hours(goal.get("card_from", ()), max(FIRST, goal["from"]), level, young)
            cards = tuple(card for card, _ in goal["cards"]) if each < math.inf else ()
            does, plain = power(item, refine, cards), power(max(usual)[1] if usual else first, 0)
            attack += self.armoury.adds(item, refine)
            return Held(item, refine, attack, does / plain, hours, does, cards, each * len(cards) if cards else 0.0)
        return None

    def worn(self, key: str, level: int, stats: Mapping[str, int], things: Iterable[Sequence[int]]) -> float | None:
        """``power`` of the weapon among what a character wears: item and refining of each. None: nothing for this way
        to fight."""
        ways = STYLES.get(key)
        rows, dressed = self.armoury.rows, {item: refine for item, refine in things}
        fit = [item for item in dressed if ways is not None and item in rows and rows[item]["SubType"] in ways.kinds]
        if ways is None or not fit:
            return None
        full = {name: int(stats.get(name, 1)) for name in ("str", "agi", "vit", "int", "dex", "luk")}

        def does(item: int) -> float:
            shot = next((i for i in dressed if i in self.armoury.shots), 0)
            return self.armoury.power(item, dressed[item], level, full, ways, shot)

        return max(map(does, fit))

    def _goals(self, route: Mapping[str, Any], job: int, style: str, level: int) -> list[Mapping[str, Any]]:
        """What the list has for the right hand at this level, the last first (behavior/wishes.py)."""
        last = next((found for name in reversed(route["jobs"]) if (found := job_tree.find(name)) is not None), None)
        # Of two that this job leads to, the one that the route goes on to.
        careers = sorted(
            (career for career in self.careers if job in career["ids"]),
            key=lambda career: last is None or not last.ids & {*career["ids"]},
        )
        if not careers:
            return []
        ours = careers[0]
        fit = [
            goal
            for goal in ours["goals"]
            if goal["slot"] == RIGHT_HAND
            and goal["item"] in self.armoury.rows
            and (not (wanted := goal.get("styles") or ours["styles"]) or style in wanted)
            and job in goal["jobs"]
            and goal["from"] <= level <= (goal.get("until") or level)
            and level <= (goal.get("top") or level)
        ]
        return sorted(fit, key=lambda goal: -goal["from"])

    def _hours(
        self, ways: Iterable[Mapping[str, Any]], first: int, level: int, young: Callable[[int], Fighter]
    ) -> float:
        """How long it took at the level at which it was not too long any more: whoever has it by then keeps it. Not
        yet: infinite."""
        for at in range(first, level + 1):
            if at % STEP and at not in (first, level):
                continue
            hours = min((self._way(way, young(at)) for way in ways if way.get("from", 0) <= at), default=math.inf)
            if hours <= (MOST_HOURS_THIRD if at >= THIRD else MOST_HOURS):
                return hours
        return math.inf

    def _way(self, way: Mapping[str, Any], who: Fighter) -> float:
        if way["kind"] in ("buy", "quest"):
            return 0.0
        return self._hunting(way, who) if way["kind"] == "drop" else math.inf

    def _hunting(self, hunt: Mapping[str, Any], who: Fighter) -> float:
        # Number, level, HP, attack, how many there are, chance in 10,000.
        prey = {row[0]: (row[1], row[4], row[5]) for row in hunt["mobs"]}
        hours = self.hours(hunt["map"], prey, who, flat=hunt.get("flat", False))
        return hours if hours * 3_600_000 <= hunt["most_ms"] else math.inf

    def hours(self, place: str, prey: Mapping[int, tuple[int, int, float]], who: Fighter, *, flat: bool) -> float:
        """Until it has fallen once, on average, on a server at x1: as behavior/town/gear_goals.py reckons it. ``prey``:
        level of the monster, how many there are, and in how many of 10,000 kills it gives it. ``flat``: the difference
        of level cuts nothing there."""
        here = self.known.grounds.get(place)
        if here is None or (found := reckon(self.known, here, who)) is None or found.danger > DEADLY:
            return math.inf
        there = {mob: count for mob, count, _ in here.foes}
        only = frozenset(prey.keys() & there.keys())
        if not only or (found := reckon(self.known, here, who, hunt=only)) is None:
            return math.inf
        # Of all that is killed there, with what attacks first.
        kills = found.kills_h * sum(there[mob] for mob in only & {*found.hunt}) / sum(there[mob] for mob in found.hunt)
        total = sum(count for _, count, _ in prey.values())
        chance = sum(
            count / total * share / 10_000 * (1.0 if flat else self._left(level - who.level))
            for level, count, share in prey.values()
        )
        return 1 / (chance * kills) if chance * kills > 0 else math.inf

    def _left(self, difference: int) -> float:
        """Of the chance of a drop, when the monster is so many levels above us (config/gear_goals.py ``share``)."""
        best = 100
        for step, rate in self.penalty:
            if 0 < step <= difference:
                best = rate
            elif difference <= step < 0:
                return rate / 100
        return best / 100


__all__ = ["Held", "Rack"]
