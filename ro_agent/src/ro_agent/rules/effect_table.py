"""Which statuses an item gives, and what it heals (tables/effect.json)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

_TABLE = read("effect")

# Item to the statuses it puts on whoever takes it, or that go before what it would put on.
GIVES: Mapping[int, tuple[int, ...]] = {int(item): tuple(statuses) for item, statuses in _TABLE["gives"].items()}
# Item to the HP and the SP it heals on the average, without VIT, INT and skills.
HEALS: Mapping[int, tuple[float, float]] = {int(item): (hp, sp) for item, (hp, sp) in _TABLE["heals"].items()}
