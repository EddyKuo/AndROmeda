"""The monsters, the maps to hunt on and the normal character of each route (tables/grounds.json), for
``rules.grounds``. Yes and no are 1 and 0. How it is all reckoned: docs/1-guide/15-agent-routes/152."""

from __future__ import annotations

from collections.abc import Mapping
from itertools import groupby
from typing import Any

from ro_agent.rules.tables import read

_TABLE = read("grounds")

# As the fields of rules.grounds.Foe.
FOES: tuple[tuple[Any, ...], ...] = tuple(tuple(foe) for foe in _TABLE["foes"])
# As the fields of rules.grounds.Ground.
GROUNDS: tuple[tuple[Any, ...], ...] = tuple(
    (name, cells, level, flat, tuple(tuple(foe) for foe in foes), tuple(bosses))
    for name, cells, level, flat, foes, bosses in _TABLE["grounds"]
)
# Element of the attack, that of the monster, its level: percent. Only what is not 100. The JSON has a number for each
# of the levels 1 to 4.
ELEMENTS: Mapping[tuple[str, str, int], int] = {
    (attack, element, level): rate
    for attack, against in _TABLE["elements"].items()
    for element, rates in against.items()
    for level, rate in enumerate(rates, 1)
    if rate != 100
}
# What is left of "exp" and "drop" when the monster is so many levels above us or below: (difference, percent).
PENALTY: Mapping[str, tuple[tuple[int, int], ...]] = {
    kind: tuple((difference, rate) for difference, rate in steps) for kind, steps in _TABLE["penalty"].items()
}


def _fighter(fields: list[Any]) -> tuple[Any, ...]:
    """One field is a list itself: the elements."""
    level, hp, dps, attack, reach, targets, elements, *rest = fields
    return level, hp, dps, attack, reach, targets, tuple(elements), *rest


# Each route: from which level on, and the fields of rules.grounds.Fighter. The JSON has a row for each level: the key
# of the route, the level, then the fields.
NORMAL: Mapping[str, tuple[tuple[int, tuple[Any, ...]], ...]] = {
    route: tuple((low, _fighter(fields)) for _, low, *fields in rows)
    for route, rows in groupby(_TABLE["normal"], key=lambda row: row[0])
}
