"""Portals wider than what is seen of them (tables/wide_portals.json)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.rules.tables import read

# Map to cells all over its wide portals, so close to each other that what is seen around each covers the whole portal.
WIDE_PORTALS: Mapping[str, tuple[tuple[int, int], ...]] = {
    name: tuple((x, y) for x, y in cells) for name, cells in read("wide_portals")["cells"].items()
}
