"""What a shop pays for everything that monsters drop, and which of it is rare (tables/worth.json)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

_TABLE = read("worth")

# Item id to what a shop pays for it (without the merchants' skill).
PAYS: Mapping[int, int] = {int(item_id): zeny for item_id, zeny in _TABLE["pays"].items()}
# No monster drops these more often than one in 200 times. Without gear and cards.
RARE: frozenset[int] = frozenset(_TABLE["rare"])
