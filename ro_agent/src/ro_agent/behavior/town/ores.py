"""The ore for the smith (265 §5.28): who refines and who has ore, what of ours may be struck, and what is still missing
for a piece of the gear list that is no good before it is refined so far. forge.py makes the plan out of it, and
gear_goals.py goes for what is missing."""

from __future__ import annotations

import sys
from collections import Counter
from collections.abc import Mapping
from dataclasses import dataclass

from ro_agent.behavior import claims, wishes
from ro_agent.behavior.claims import Who
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.config.gear_goals import Goal
from ro_agent.config.models import RefineCare
from ro_agent.engine.types import BagItem
from ro_agent.rules import refining
from ro_agent.rules.first_jobs import NOVICES
from ro_agent.rules.names import map_key
from ro_agent.rules.refining import BLESSING, PLAIN, ROUGH, SURE, Choice
from ro_agent.rules.refining_table import DEALERS, EXCHANGES, REFINERS, Dealer, Step


def care(s: Situation) -> RefineCare:
    return s.profile.settings.items.refine


# --- who -----------------------------------------------------------------------------------------


def smith(s: Situation) -> str | None:
    """Who refines in our town."""
    return REFINERS.get(_home(s))


def dealer(s: Situation) -> Dealer | None:
    return None if s.memory.town.anvil.no_dealer else DEALERS.get(_home(s))


def _home(s: Situation) -> str:
    home = s.config.town_service.save_map
    return "" if home is None else map_key(s.label("map", home)) or ""


def is_on(s: Situation) -> bool:
    """An older client has no such window, and a novice will not need any of what it wears for long."""
    return (
        care(s).enabled
        and s.config.town_service.enabled
        and s.frame.refine is not None
        and "bag" not in s.frame.unread
        and s.me.job_id not in NOVICES
        and s.now >= s.memory.town.anvil.off_ms
        and smith(s) is not None
    )


# --- what we have --------------------------------------------------------------------------------


def in_the_bag(s: Situation) -> Counter[int]:
    have = Counter[int]()
    for item in s.frame.bag:
        have[item.item_id] += item.amount
    return have


def everywhere(s: Situation) -> Counter[int]:
    return in_the_bag(s) + Counter(s.memory.town.stored)


def locked(s: Situation) -> frozenset[int]:
    """What the player has marked as a favourite, by kind. None of the kind is used up, and none is got for it: what
    comes in lies on the same heap (rathena pc_additem), and the smith takes from any heap of it
    (clif_parse_refineui_refine)."""
    return frozenset(item.item_id for item in s.frame.bag if item.favorite)


def to_use(s: Situation, found: Counter[int], stored: Mapping[int, int] | None = None) -> Counter[int]:
    """Without what others have a claim on, and without what the player has locked. ``stored``: what ``found`` does not
    count."""
    elsewhere = s.memory.town.stored if stored is None else stored
    # Not what a story only waits for: that may take weeks.
    claimed, gathered = claims.of(s, now=False), progress.materials(s) - _hunted_for_him(s)
    for item_id in list(found):
        asked = claimed.on(item_id)
        if item_id in gathered or any(claim.who is not Who.LIST for claim in asked):
            found[item_id] = 0
        elif asked:
            # Of what the list is made of the rest is his.
            found[item_id] = max(0, found[item_id] - max(0, (asked[0].many or 0) - elsewhere.get(item_id, 0)))
    for item_id in found.keys() & locked(s):
        found[item_id] = 0
    return found


def _hunted_for_him(s: Situation) -> frozenset[int]:
    """The ore that we are after now is the smith's (gear_goals.py), as soon as there is any."""
    return frozenset({s.quest.piece}) & (PLAIN | ROUGH) if s.quest is not None else frozenset()


class Till:
    """The stock and the money as they are after the blows so far."""

    def __init__(self, stock: Mapping[int, int], zeny: int, shop: Dealer | None, shut: frozenset[int]) -> None:
        self.stock, self.zeny, self.shop = Counter(stock), zeny, shop
        # Of these kinds nothing may be used, bought or changed for (``locked``).
        self.shut = shut
        self.buy, self.swap = Counter[int](), Counter[int]()

    def copy(self) -> Till:
        other = Till(self.stock, self.zeny, self.shop, self.shut)
        other.buy, other.swap = Counter(self.buy), Counter(self.swap)
        return other

    def cost(self, item_id: int) -> int | None:
        """In Zeny, to have one more of it. None: it cannot be had."""
        if item_id in self.shut:
            return None
        if self.stock[item_id] > 0:
            return 0
        if self.shop is None:
            return None
        if item_id in self.shop.goods:
            return self.shop.goods[item_id]
        if item_id in PLAIN and (ways := EXCHANGES.get(item_id)):
            way = ways[0]
            if way.name in self.shop.exchanges and all(self.stock[need] >= n for need, n in way.needs.items()):
                return way.zeny
        return None

    def take(self, item_id: int) -> None:
        if self.stock[item_id] > 0:
            self.stock[item_id] -= 1
            return
        assert self.shop is not None
        if item_id in self.shop.goods:
            self.buy[item_id] += 1
            self.zeny -= self.shop.goods[item_id]
            return
        way = EXCHANGES[item_id][0]
        self.stock.subtract(way.needs)
        self.swap[item_id] += 1
        self.zeny -= way.zeny

    def strike(self, choice: Choice) -> None:
        self.take(choice.way.material)
        self.stock[BLESSING] -= choice.blessings
        self.zeny -= choice.way.fee


def sure(step: Step, till: Till) -> Choice | None:
    """The cheapest try of a step that cannot fail, if we can pay for one."""
    ways = [way for way in step.ways if way.chance >= SURE and way.material in PLAIN]
    priced = [(cost + way.fee, way.material, way) for way in ways if (cost := till.cost(way.material)) is not None]
    best = min((row for row in priced if row[0] <= till.zeny), default=None)
    return None if best is None else Choice(best[2])


# --- what is missing -----------------------------------------------------------------------------


@dataclass(frozen=True, slots=True)
class Lack:
    """A piece of the gear list is ours, and so much ore is missing until it is refined as far as it is wanted for."""

    item: BagItem
    ore: int
    count: int
    # Rough ore that is left over, too little for one more.
    rough: Mapping[int, int]


def lacking(s: Situation, goal: Goal) -> Lack | None:
    """None: it is good enough, it can be refined, or only the word of the player is missing (forge.py says so)."""
    if not goal.wear_at or not is_on(s):
        return None
    ours = [item for item in wishes.all_of_it(s) if item.item_id == goal.item]
    best = max(ours, key=lambda item: (item.equipped, item.refine or 0), default=None)
    if best is None or best.damaged or best.identified is False:
        return None
    level, limit = best.refine or 0, refining.safe_limit(goal.item)
    if level >= goal.wear_at or (goal.wear_at > limit and care(s).beyond_safe == "never"):
        return None
    # Money that is missing is no ore that is missing. Beyond the safe limit nobody knows how much it takes.
    till, missing = Till(to_use(s, everywhere(s), {}), sys.maxsize, dealer(s), locked(s)), Counter[int]()
    for step in refining.steps_of(goal.item)[level : min(goal.wear_at, limit)]:
        if (choice := sure(step, till)) is not None:
            till.strike(choice)
        elif ore := next((way.material for way in step.ways if way.chance >= SURE and way.material in PLAIN), 0):
            missing[ore] += 1
    if not missing:
        return None
    ((ore, count),) = missing.most_common(1)
    return Lack(best, ore, count, {item: till.stock[item] for item in ROUGH})


def why_missing(s: Situation, goal: Goal, lack: Lack) -> str:
    kinds = [lack.ore, *(need for way in EXCHANGES.get(lack.ore, ()) for need in way.needs)]
    shut = "".join(f"，{s.label('item', kind)}你鎖定了，不會拿來用" for kind in kinds if kind in locked(s))
    return f"要精煉到 +{goal.wear_at} 才穿，還缺{s.label('item', lack.ore)} × {lack.count}{shut}"


def why_put_by(s: Situation, item: BagItem) -> str | None:
    """For the storage: this very piece waits there for its ore."""
    goal = next((goal for goal in wishes.of(s).aims if goal.item == item.item_id), None)
    if goal is None or (lack := lacking(s, goal)) is None or lack.item != item:
        return None
    return f"{why_missing(s, goal, lack)}，先存著"
