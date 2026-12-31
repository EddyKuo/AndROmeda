"""What each step of refining costs, how likely it is to go well, what is lost when it does not and what it adds; who
refines in which town, and where the ore for it is sold and exchanged (tables/refining.json)."""

from __future__ import annotations

from collections.abc import Iterable, Mapping
from typing import Any, NamedTuple

from ro_agent.rules.tables import read

_TABLE = read("refining")


class Way(NamedTuple):
    # One of it is used up each time.
    material: int
    # Of 10,000.
    chance: int
    fee: int
    # When it goes wrong: of 10,000 so often the thing is gone, and else so many levels are.
    breaks: int
    down: int


class Step(NamedTuple):
    # Attack or defence of all the steps up to here together, in hundredths.
    bonus: int
    # Up to so much more with each blow, in hundredths.
    chance_bonus: int
    # So many blessings of the blacksmith, and nothing is lost when it goes wrong; 0: they are of no use.
    blessings: int
    ways: tuple[Way, ...]


class Dealer(NamedTuple):
    place: str
    # Which entry of his menu opens the shop, and what that sells for how much.
    shop: int
    goods: Mapping[int, int]
    # And which entry opens an exchange.
    exchanges: Mapping[str, int]


class Exchange(NamedTuple):
    name: str
    row: int
    zeny: int
    needs: Mapping[int, int]


def _steps(rows: Iterable[Any]) -> dict[int, tuple[Step, ...]]:
    """A row is the level of the thing and then one step, those of a level in their order."""
    found: dict[int, list[Step]] = {}
    for level, bonus, chance_bonus, blessings, ways in rows:
        found.setdefault(level, []).append(Step(bonus, chance_bonus, blessings, tuple(Way(*way) for way in ways)))
    return {level: tuple(steps) for level, steps in found.items()}


def _by_item(numbers: Mapping[str, int]) -> dict[int, int]:
    return {int(item_id): number for item_id, number in numbers.items()}


# By the level of the weapon; the first of the steps leads from +0 to +1.
WEAPONS: Mapping[int, tuple[Step, ...]] = _steps(_TABLE["weapons"])
# By the level of the armour.
ARMOUR: Mapping[int, tuple[Step, ...]] = _steps(_TABLE["armour"])
# Weapons and armour that nobody refines.
FIXED: frozenset[int] = frozenset(_TABLE["fixed"])
# Armour of the second level; all other is of the first.
SECOND: frozenset[int] = frozenset(_TABLE["second"])
# Town to who refines there.
REFINERS: Mapping[str, str] = _TABLE["refiners"]
# Town to who has the ore.
DEALERS: Mapping[str, Dealer] = {
    town: Dealer(place, shop, _by_item(goods), exchanges)
    for town, (place, shop, goods, exchanges) in _TABLE["dealers"].items()
}
# What they give for other ore, the cheapest way first.
EXCHANGES: Mapping[int, tuple[Exchange, ...]] = {
    int(item_id): tuple(Exchange(name, row, zeny, _by_item(needs)) for name, row, zeny, needs in ways)
    for item_id, ways in _TABLE["exchanges"].items()
}
