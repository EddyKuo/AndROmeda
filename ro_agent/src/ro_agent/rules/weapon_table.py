"""How hard each weapon hits, and which jobs can hold it (tables/weapon.json). Bows are in bow_table.py."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read


class Weapon(NamedTuple):
    # With its magic.
    attack: int
    # Base level.
    level: int
    both_hands: bool
    # The bit that HOLDERS gives a job is set: it can hold this.
    holders: int


_TABLE = read("weapon")

# Job id to its bit. No archers, and nobody who fights with bare feet.
HOLDERS: Mapping[int, int] = {int(job): bit for job, bit in _TABLE["holders"].items()}
WEAPONS: Mapping[int, Weapon] = {int(item): Weapon(*row) for item, row in _TABLE["weapons"].items()}
