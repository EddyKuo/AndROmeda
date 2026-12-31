"""What drops from the herbs, mushrooms and stones of ``one_a_blow`` (tables/plant.json)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

# Monster to items, the most frequent first.
DROPS: Mapping[int, tuple[int, ...]] = {int(mob): tuple(items) for mob, items in read("plant")["drops"].items()}
