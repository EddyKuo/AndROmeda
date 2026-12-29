"""What refining costs on the average and what it is worth (docs/1-guide/12-agent-leveling/12i-refining-and-cards.md).

A step may go wrong: then the thing is gone, or it goes down some levels, or nothing happens. So the way from +4 to +7
is a walk with steps back, and what it takes on the average is the solution of as many linear equations as there are
levels. The numbers are those of rAthena and ro_server (refining_table.py)."""

from __future__ import annotations

import functools
from collections.abc import Collection, Mapping, Sequence
from dataclasses import dataclass
from typing import Final

from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.refining_table import ARMOUR, EXCHANGES, FIXED, SECOND, WEAPONS, Step, Way

SURE: Final = 10_000
BLESSING: Final = 6635
PHRACON, EMVERETARCON, ORIDECON, ELUNIUM = 1010, 1011, 984, 985
# The ore of every day. The others help where a try can fail, and are too good for one that cannot.
PLAIN: Final = frozenset({PHRACON, EMVERETARCON, ORIDECON, ELUNIUM})
# And what the dealers make it from.
ROUGH: Final = frozenset(need for ore in PLAIN & EXCHANGES.keys() for need in EXCHANGES[ore][0].needs)
# What the dealers in ore ask.
ORE_ZENY: Final[Mapping[int, int]] = {PHRACON: 200, EMVERETARCON: 1_000}
# These two no shop has: they are found. So much we think of one when a whole way is reckoned; a guess of our own.
FOUND_ZENY: Final[Mapping[int, int]] = {ORIDECON: 10_000, ELUNIUM: 10_000}
# So much of the time on a hunting ground is fighting, the rest is walking and picking up. A guess of our own as well.
FIGHTING: Final = 0.5


@dataclass(frozen=True, slots=True)
class Choice:
    """How a step is tried: with which ore, and whether the blessing goes with it."""

    way: Way
    blessings: int = 0

    @property
    def is_sure(self) -> bool:
        return self.way.chance >= SURE

    @property
    def can_break(self) -> bool:
        return not self.is_sure and not self.blessings and self.way.breaks > 0

    @property
    def can_harm(self) -> bool:
        return not self.is_sure and not self.blessings and (self.way.breaks > 0 or self.way.down > 0)


@dataclass(frozen=True, slots=True)
class Cost:
    """On the average, from one level to another."""

    # Fees alone, and with the ore and what was broken at their prices.
    fees: float
    zeny: float
    ores: Mapping[int, float]
    # How many are broken on the way, and how often we try.
    broken: float
    tries: float
    # What is best done at each of the levels, the first of them at the start.
    choices: tuple[Choice, ...]


def steps_of(item_id: int) -> tuple[Step, ...]:
    """Empty: nobody refines it, or nobody knows what it is."""
    gear = GEAR.get(item_id)
    if gear is None or item_id in FIXED:
        return ()
    return WEAPONS.get(gear.weapon_level, ()) if gear.kind else ARMOUR[2 if item_id in SECOND else 1]


def safe_limit(item_id: int) -> int:
    """Up to here nothing can go wrong."""
    return _sure_steps(steps_of(item_id))


def _sure_steps(steps: Sequence[Step]) -> int:
    risky = (at for at, step in enumerate(steps) if all(way.chance < SURE for way in step.ways))
    return next(risky, len(steps))


def adds(item_id: int, refine: int) -> float:
    """Attack or defence of +``refine``, with the half of what a blow gets on top by chance."""
    steps = steps_of(item_id)
    if not steps or refine <= 0:
        return 0.0
    step = steps[min(refine, len(steps)) - 1]
    # rAthena rolls from 1 to the whole of it.
    lucky = step.chance_bonus / 100
    return step.bonus / 100 + ((lucky + 1) / 2 if lucky else 0.0)


def choices(step: Step, prices: Mapping[int, float], *, may_break: bool = True) -> list[Choice]:
    """``prices``: the ore that can be had. What is not in it is left out."""
    found = [Choice(way) for way in step.ways if way.material in prices]
    if step.blessings and BLESSING in prices:
        found += [Choice(c.way, step.blessings) for c in found if not c.is_sure]
    return [choice for choice in found if may_break or not choice.can_break]


def price_of(choice: Choice, prices: Mapping[int, float]) -> float:
    return choice.way.fee + prices[choice.way.material] + choice.blessings * prices.get(BLESSING, 0)


def all_prices(known: Mapping[int, float]) -> dict[int, float]:
    """With the ore that is made out of others at the counter of the dealer."""
    prices = dict(known)
    for _ in range(2):
        # Twice: Etel Bradium is made of Bradium, and that of Oridecon.
        for item, ways in EXCHANGES.items():
            for way in ways:
                if all(need in prices for need in way.needs):
                    cost = way.zeny + sum(prices[need] * amount for need, amount in way.needs.items())
                    prices[item] = min(prices.get(item, cost), cost)
    return prices


def expected(
    item_id: int, start: int, goal: int, prices: Mapping[int, float], *, piece: float | None = None
) -> Cost | None:
    """What it takes to get from +``start`` to +``goal`` when each step is tried in the cheapest way. ``piece``: what
    another one costs when it breaks, and it is begun with at +0; None: it must not break. None: there is no way."""
    return reckon(steps_of(item_id), start, goal, tuple(sorted(prices.items())), piece)


@functools.lru_cache(maxsize=4096)
def reckon(
    steps: tuple[Step, ...], start: int, goal: int, prices: tuple[tuple[int, float], ...], piece: float | None
) -> Cost | None:
    if not 0 <= start < goal <= len(steps):
        return None
    known = dict(prices)
    options = _open_ways([choices(step, known, may_break=piece is not None) for step in steps[:goal]])
    if not all(options[start:]):
        return None
    lost = piece or 0.0
    # Howard: reckon out a plan, change each step that would be cheaper in another way, and so on until none is.
    chosen = [min(found, key=lambda c: _price_until_done(c, known), default=None) for found in options]
    while True:
        left = _left(chosen, known, lost)
        pairs = enumerate(zip(options, chosen, strict=True))
        better = [_best(found, old, at, left, known, lost) for at, (found, old) in pairs]
        if better == chosen:
            break
        chosen = better
    visits = _visits(chosen, start)
    used = [(choice, often) for choice, often in zip(chosen, visits, strict=True) if choice is not None]
    ores: dict[int, float] = {}
    for choice, often in used:
        if often:
            ores[choice.way.material] = ores.get(choice.way.material, 0.0) + often
            if choice.blessings:
                ores[BLESSING] = ores.get(BLESSING, 0.0) + often * choice.blessings
    return Cost(
        fees=sum(often * choice.way.fee for choice, often in used),
        zeny=left[start],
        ores=ores,
        broken=sum(often * _breaks(choice) for choice, often in used),
        tries=sum(often for _, often in used),
        choices=tuple(choice for choice in chosen[start:] if choice is not None),
    )


def _open_ways(options: list[list[Choice]]) -> list[list[Choice]]:
    """Without those that may lead back to a level from where we would not get up again."""
    while True:
        shut = {at for at, found in enumerate(options) if not found}
        kept = [[c for c in found if not _leads_back(c, at) & shut] for at, found in enumerate(options)]
        if kept == options:
            return kept
        options = kept


def _leads_back(choice: Choice, at: int) -> set[int]:
    return ({0} if choice.can_break else set()) | {_falls_to(choice, at)}


def _best(
    found: Sequence[Choice],
    old: Choice | None,
    at: int,
    left: Sequence[float],
    prices: Mapping[int, float],
    lost: float,
) -> Choice | None:
    if old is None:
        return None
    new = min(found, key=lambda choice: _with(choice, at, left, prices, lost))
    # Only what is really cheaper: of two that cost the same it would else go to and fro.
    return new if _with(new, at, left, prices, lost) < _with(old, at, left, prices, lost) - 1e-6 else old


def _breaks(choice: Choice) -> float:
    return (1 - choice.way.chance / SURE) * choice.way.breaks / SURE if choice.can_break else 0.0


def _slips(choice: Choice) -> float:
    """So often it stays whole and does not get better."""
    return 1 - choice.way.chance / SURE - _breaks(choice)


def _falls_to(choice: Choice, at: int) -> int:
    return max(0, at - choice.way.down) if choice.can_harm else at


def _price_until_done(choice: Choice, prices: Mapping[int, float]) -> float:
    return price_of(choice, prices) * SURE / max(1, choice.way.chance)


def _with(choice: Choice, at: int, left: Sequence[float], prices: Mapping[int, float], piece: float) -> float:
    broken = _breaks(choice) * (piece + left[0])
    slipped = _slips(choice) * left[_falls_to(choice, at)]
    return price_of(choice, prices) + choice.way.chance / SURE * left[at + 1] + broken + slipped


def _left(chosen: Sequence[Choice | None], prices: Mapping[int, float], piece: float) -> list[float]:
    """What is still to be paid at each level, the goal included."""
    size = len(chosen)
    rows = []
    for at, choice in enumerate(chosen):
        row = [0.0] * (size + 1)
        row[at] = 1.0
        if choice is not None:
            if at + 1 < size:
                row[at + 1] -= choice.way.chance / SURE
            row[0] -= _breaks(choice)
            row[_falls_to(choice, at)] -= _slips(choice)
            row[size] = price_of(choice, prices) + _breaks(choice) * piece
        rows.append(row)
    return [*_solved(rows), 0.0]


def _visits(chosen: Sequence[Choice | None], start: int) -> list[float]:
    """How often we stand at each level and try."""
    size = len(chosen)
    rows = [[float(i == j) for j in range(size)] + [float(i == start)] for i in range(size)]
    for at, choice in enumerate(chosen):
        if choice is not None:
            if at + 1 < size:
                rows[at + 1][at] -= choice.way.chance / SURE
            rows[0][at] -= _breaks(choice)
            rows[_falls_to(choice, at)][at] -= _slips(choice)
    return _solved(rows)


def _solved(rows: list[list[float]]) -> list[float]:
    """Gauss. Each row: the factors, and last what they come to."""
    size = len(rows)
    for at in range(size):
        best = max(range(at, size), key=lambda i: abs(rows[i][at]))
        rows[at], rows[best] = rows[best], rows[at]
        head = rows[at][at]
        rows[at] = [value / head for value in rows[at]]
        for i in range(size):
            if i != at and (factor := rows[i][at]):
                rows[i] = [a - factor * b for a, b in zip(rows[i], rows[at], strict=True)]
    return [row[size] for row in rows]


# --- what it is worth ----------------------------------------------------------------------------


def quicker(attack: float, more: float) -> float:
    """So many more fights in the same time, as a part of those we have now."""
    if attack <= 0 or more <= 0:
        return 0.0
    share = attack / (attack + more)
    return 1 / (1 - FIGHTING + FIGHTING * share) - 1


def spared(defence: float, more: float) -> float:
    """The part of the damage that this much more defence keeps off (renewal: 4000 + def over 4000 + 10 def)."""

    def through(value: float) -> float:
        return (4_000 + value) / (4_000 + 10 * value)

    return 1 - through(max(0.0, defence) + more) / through(max(0.0, defence)) if more > 0 else 0.0


def zeny_an_hour(
    *, attack: float, defence: float, more_attack: float, more_defence: float, brought: float, drunk: float
) -> float:
    """What the gain brings. ``brought`` and ``drunk``: loot and potions of an hour, in Zeny. A fight that is over
    sooner costs fewer potions as well."""
    fights = quicker(attack, more_attack)
    hurt = (1 - spared(defence, more_defence)) * (attack / (attack + more_attack) if attack > 0 else 1.0)
    return brought * fights + drunk * (1 - hurt)


def highest_that_pays(
    item_id: int, start: int, most: int, prices: Mapping[int, float], piece: float | None, worth: Mapping[int, float]
) -> int:
    """The level at which the most is left of what it is worth (``worth``, by level) once the way there is paid;
    ``start`` when none pays."""
    best, found = 0.0, start
    for goal in range(start + 1, most + 1):
        cost = expected(item_id, start, goal, prices, piece=piece)
        if cost is not None and (gain := worth.get(goal, 0.0) - cost.zeny) > best:
            best, found = gain, goal
    return found


def is_dearer(cost: float, gain: float, price: float, other_gain: float) -> bool:
    """A point costs more this way than with the other purchase."""
    return gain <= 0 or (other_gain > 0 and cost * other_gain > price * gain)


def lacking(needs: Mapping[int, int], have: Mapping[int, int], shut: Collection[int] = ()) -> dict[int, int]:
    return {item: n - have.get(item, 0) for item, n in needs.items() if have.get(item, 0) < n and item not in shut}
