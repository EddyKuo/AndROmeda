"""Which HP potions to carry and how many: what they heal against what they weigh and cost (265 §5.13, §5.20)."""

from __future__ import annotations

from collections.abc import Iterator, Mapping, Sequence
from dataclasses import dataclass
from itertools import combinations_with_replacement
from math import ceil


@dataclass(frozen=True, slots=True)
class Kind:
    name: str
    # On the average, at 0 VIT.
    heal: int
    # As in the bag, in tenths of what the client shows.
    weight: int
    level: int = 1


# rAthena db/re/item_db_usable.yml at 1c33058, as ro_server has them.
KINDS: Mapping[int, Kind] = {
    501: Kind("紅色藥水", 55, 70),
    502: Kind("赤色藥水", 125, 100),
    503: Kind("黃色藥水", 205, 130),
    504: Kind("白色藥水", 365, 150),
    11621: Kind("高級紅色藥水", 325, 70, 60),
    11622: Kind("高級黃色藥水", 900, 100, 60),
    11623: Kind("高級白色藥水", 1800, 140, 60),
    # Weighs next to nothing: for who has little HP, or it takes too many of them.
    11602: Kind("貓薄荷果實", 38, 1),
    567: Kind("蝦子", 154, 40),
    580: Kind("麵包", 70, 20),
    # No shop has these. What is found is drunk where it is found, and saves a potion.
    507: Kind("紅色藥草", 23, 30),
    508: Kind("黃色藥草", 48, 50),
    509: Kind("白色藥草", 95, 70),
    520: Kind("西納雷葉子", 205, 10),
    521: Kind("蘆薈葉子", 365, 20),
    545: Kind("紅色纖細藥水", 55, 20),
    546: Kind("黃色纖細藥水", 205, 30),
    547: Kind("白色纖細藥水", 365, 50),
    569: Kind("初學者專用藥水", 55, 10),
}
# Drunk where they are found.
FOUND = frozenset({507, 508, 509, 520, 521, 545, 546, 547, 569})
# Little HP each: eaten early, one after the other.
SNACKS = frozenset({507, 508, 509, 567, 580, 11602})
# Enough is this many times the whole HP, as long as nobody has measured how fast it goes (behavior.town.pace).
# With 20 an archer of level 45 carried 83 and drank 15 in half an hour.
ENOUGH = 12
# One is drunk at about half HP: what it heals beyond that is lost.
USED = 0.5
# One that heals less than this of the whole HP does not keep up with what hits us.
FEEBLE = 0.03
# All the same it does where we lose little: when one a second heals so many times what the hunt takes.
PLENTY = 6
# What weighs nothing and costs no more keeps up with a calm hunt by itself, one a second. The rest is for bad moments:
# so many times the whole HP of stronger ones.
CALM, NO_WEIGHT, RESERVE = 1.5, 5, 3.0
# Twenty of these one after the other take too long while something is at us.
FEEBLE_SNACK = 0.05
# With less than so many times the whole HP to set out with, weaker ones are considered too.
FEW_HP = 4
# As much HP as we have at all may cost up to this share of what may be spent. The rich buy what is light.
WORTH = 0.05
# Fewer than this many are not worth the way.
FEW = 5
# A bag full of potions counts for so much less: of two that cost the same the light one.
HEAVY = 0.1
# So many times the price of the cheapest HP is not too much, for the next way to town costs more. Seen live: with
# 45,000 Zeny 68 cheap potions, as many as could be carried, and back in town after three minutes.
DEAR = 2.5


@dataclass(frozen=True, slots=True)
class Drinker:
    max_hp: int
    level: int
    vit: int = 0
    # Level of 快速回復.
    recovery: int = 0

    @property
    def rate(self) -> float:
        """pc_itemheal: 2 % more for each VIT, 10 % for each level of the skill."""
        return 1 + self.vit * 0.02 + self.recovery * 0.10

    def gets(self, item_id: int) -> float:
        return min(KINDS[item_id].heal * self.rate, self.max_hp * USED)

    def keeps_up(self, item_id: int) -> bool:
        return self.gets(item_id) >= _least(item_id) * self.max_hp

    def holds(self, have: Mapping[int, int]) -> float:
        """HP in the potions of a bag."""
        return sum(self.gets(id_) * amount for id_, amount in have.items() if id_ in KINDS)


def choose(
    who: Drinker,
    prices: Mapping[int, int],
    have: Mapping[int, int],
    *,
    room: int,
    zeny: int,
    wealth: int,
    enough: float | None = None,
    pace: float | None = None,
) -> dict[int, int]:
    """Item id to how many more to buy, of one or two kinds. ``room``: weight left for them. ``zeny``: the most to
    spend now, out of ``wealth``. ``enough``: HP to set out with. ``pace``: HP that a minute of hunting takes.

    Seen live at normal rates: an assassin on weak ground paid 48,000 Zeny an hour for syrups, and 12,000 for the orange
    potions that healed as much, for one of those was less than 3 % of its HP."""
    need = (ENOUGH * who.max_hp if enough is None else enough) - who.holds(have)
    can = [i for i, price in prices.items() if i in KINDS and KINDS[i].level <= who.level and 0 < price <= zeny]
    # Rather a few strong ones than many that do nothing, unless there is no money for the strong ones.
    strong = [i for i in can if zeny // prices[i] >= FEW and (who.keeps_up(i) or _is_plenty(who, i, pace))]
    if need <= 0 or not can:
        return {}
    if (light := _light(who, prices, can, pace)) is not None:
        in_need = RESERVE * who.max_hp - who.holds({i: n for i, n in have.items() if i not in SNACKS})
        heavy = [i for i in can if i not in SNACKS]
        others = [i for i in heavy if who.keeps_up(i) and zeny // 2 // prices[i] >= FEW] or heavy
        more = {}
        if in_need > 0 and others:
            more = _best(who, prices, others, min(need, in_need), room // 2, zeny // 2, wealth)
        room -= sum(KINDS[i].weight * n for i, n in more.items())
        zeny -= sum(prices[i] * n for i, n in more.items())
        amount = min(
            ceil((need - who.holds(more)) / who.gets(light)), room // KINDS[light].weight, zeny // prices[light]
        )
        return {**more, light: amount} if amount >= FEW else more
    more = _best(who, prices, strong or can, need, room, zeny, wealth)
    if who.holds(more) < min(need, FEW_HP * who.max_hp):
        # The poor: a good many of somewhat weaker ones do more than a handful of strong ones.
        weaker = [i for i in can if who.gets(i) >= _least(i) * who.max_hp * 2 / 3]
        more = max(more, _best(who, prices, weaker, need, room, zeny, wealth) if weaker else {}, key=who.holds)
    return more


def _light(who: Drinker, prices: Mapping[int, int], kinds: Sequence[int], pace: float | None) -> int | None:
    """What weighs next to nothing, if it is enough for this hunt and nothing heavy is much cheaper."""
    if pace is None:
        return None
    each = {i: prices[i] / who.gets(i) for i in kinds}
    fit = [i for i in kinds if KINDS[i].weight <= NO_WEIGHT and who.gets(i) * 60 >= CALM * pace]
    return min((i for i in fit if each[i] <= DEAR * min(each.values())), key=lambda i: each[i], default=None)


def _is_plenty(who: Drinker, item_id: int, pace: float | None) -> bool:
    return pace is not None and who.gets(item_id) * 60 >= PLENTY * pace


def _best(
    who: Drinker, prices: Mapping[int, int], kinds: Sequence[int], need: float, room: int, zeny: int, wealth: int
) -> dict[int, int]:
    dearest = max(WORTH * wealth / who.max_hp, DEAR * min(prices[i] / who.gets(i) for i in kinds))
    best: tuple[float, dict[int, int]] = (0.0, {})
    for first, second in combinations_with_replacement(kinds, 2):
        for amount in _some(min(room // KINDS[first].weight, zeny // prices[first], ceil(need / who.gets(first)))):
            heal, cost = amount * who.gets(first), amount * prices[first]
            heavy = amount * KINDS[first].weight
            bought = {first: amount}
            if second != first:
                more = min(
                    (room - amount * KINDS[first].weight) // KINDS[second].weight,
                    (zeny - cost) // prices[second],
                    ceil(max(0.0, need - heal) / who.gets(second)),
                )
                heal, cost = heal + more * who.gets(second), cost + more * prices[second]
                heavy += more * KINDS[second].weight
                bought[second] = more
            if second != first and 0 < min(bought.values()) < FEW:
                continue
            if (score := min(heal, need) * (1 - HEAVY * heavy / max(1, room)) - cost / dearest) > best[0]:
                best = score, bought
    return {id_: amount for id_, amount in best[1].items() if amount > 0}


def is_feeble(who: Drinker, item_id: int) -> bool:
    return not who.keeps_up(item_id)


def _least(item_id: int) -> float:
    return FEEBLE_SNACK if item_id in SNACKS else FEEBLE


def _some(most: int) -> Iterator[int]:
    """0 to ``most`` in steps small enough."""
    step = max(1, most // 40)
    yield from range(0, most, step)
    yield most
