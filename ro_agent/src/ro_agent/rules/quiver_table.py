"""Which item holds which ammunition, and how much of it (tables/quiver.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read


class Quiver(NamedTuple):
    ammo: int
    amount: int
    # In tenths, as in the bag: of the quiver, and of one piece of what is in it.
    weight: int
    each: int


QUIVERS: Mapping[int, Quiver] = {int(item_id): Quiver(*row) for item_id, row in read("quiver")["quivers"].items()}
AMMUNITION: frozenset[int] = frozenset(quiver.ammo for quiver in QUIVERS.values())
