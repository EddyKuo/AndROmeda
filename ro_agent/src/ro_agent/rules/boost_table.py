"""The potions of attack speed that shops sell, what they do, and which jobs can drink them; and the syrup for SP
(tables/boost.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read

_TABLE = read("boost")


class Boost(NamedTuple):
    # What shows while it works, for half an hour.
    status: int
    # Base level.
    level: int
    jobs: frozenset[int]


# The best one first.
SPEED: Mapping[int, Boost] = {
    int(item_id): Boost(status, level, frozenset(jobs)) for item_id, (status, level, jobs) in _TABLE["speed"].items()
}
# While one of these is on, a potion that is no better does nothing.
FASTER: tuple[int, ...] = tuple(_TABLE["faster"])
# 藍色糖漿: SP for who fights with magic. The blue potion itself is in no shop.
SYRUP: int = _TABLE["syrup"]
SYRUP_LEVEL: int = _TABLE["syrup_level"]
