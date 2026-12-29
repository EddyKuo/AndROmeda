"""What we speak of by ourselves. The settings name what the player wrote; of an arrow that was bought because the
monsters are of fire, or of the thing that a skill uses up, only the number is known, and 「購買 1754」 says nothing."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Final

from ro_agent.config.profile import Catalog, Resolved
from ro_agent.config.resolver import CatalogChanged, look_up
from ro_agent.config.values import Ref
from ro_agent.rules import arrow_table, needs_table, quiver_table, refining

#: The items of our own tables.
ITEMS: Final = tuple(
    sorted(
        {
            *needs_table.AMMO,
            *arrow_table.ARROWS,
            *arrow_table.CRAFTS,
            *quiver_table.QUIVERS,
            *(item for need in needs_table.NEEDS.values() for level in need.items for item, _ in level),
            *(item for need in needs_table.NEEDS.values() for item in need.worn),
            *refining.ORE_ZENY,
            *refining.FOUND_ZENY,
            refining.BLESSING,
        }
    )
)


class Spoken:
    """Asked for once for each edition of the tables: a plan is loaded at each change of the map."""

    def __init__(self, catalog: Catalog) -> None:
        self._catalog = catalog
        self._known: tuple[str, Mapping[tuple[str, Ref], Resolved]] | None = None

    def names(self, version: str) -> Mapping[tuple[str, Ref], Resolved]:
        if self._known is None or self._known[0] != version:
            try:
                table, seen = look_up(self._catalog, [("item", item) for item in ITEMS])
            except CatalogChanged:
                return {}
            self._known = (
                seen,
                {key: found for key, found in table.items() if found.status == "resolved" and found.name},
            )
        return self._known[1] if self._known[0] == version else {}
