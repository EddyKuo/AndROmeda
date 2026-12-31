"""How hard each bow hits, and which archers can hold it (tables/bow.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read


class Bow(NamedTuple):
    attack: int
    # Base level.
    level: int
    # The lowest number in ARCHERS that can hold it.
    rank: int


_TABLE = read("bow")

# Job id to how far it has come: 0 archer, 1 hunter, 2 third job, 3 fourth job.
ARCHERS: Mapping[int, int] = {int(job): rank for job, rank in _TABLE["archers"].items()}
BOWS: Mapping[int, Bow] = {int(item): Bow(*row) for item, row in _TABLE["bows"].items()}
