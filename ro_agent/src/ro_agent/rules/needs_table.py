"""What the server asks for before it casts a skill, besides SP and the kind of weapon (gear_table.py has that); and
which skills hurt at once, and whose cast no blow breaks off (tables/needs.json). What the code of a single skill asks
for besides stands in needs.py."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any, NamedTuple

from ro_agent.rules.tables import read


class Need(NamedTuple):
    # Shield, Cart, Falcon, Wug, Riding, Ridingdragon or Mado; empty: none of them.
    state: str = ""
    # EFST ids: of each group we have to have one.
    statuses: tuple[tuple[int, ...], ...] = ()
    # By level; a single number: for all of them. -1: all there are, at least one.
    spheres: tuple[int, ...] = (0,)
    # Kinds of ammunition of which one is worn, and how many a cast takes at most.
    ammo: tuple[str, ...] = ()
    shots: int = 0
    # Item id and number, by level as above.
    items: tuple[tuple[tuple[int, int], ...], ...] = ((),)
    # Gear; what it is asked for is in rules/needs.py.
    worn: tuple[int, ...] = ()


def _tuples(value: Any) -> Any:
    """The lists of a row as tuples, also those inside of them."""
    return tuple(map(_tuples, value)) if isinstance(value, list) else value


_TABLE = read("needs")

# A row ends where the rest is as in an empty Need.
NEEDS: Mapping[int, Need] = {int(skill): Need(*_tuples(row)) for skill, row in _TABLE["needs"].items()}
# The kind of each ammunition.
AMMO: Mapping[int, str] = {int(item): kind for item, kind in _TABLE["ammo"].items()}
# On a madogear, or on the back of a warg, no other skill works.
ON_MADO: frozenset[int] = frozenset(_TABLE["on_mado"])
ON_WARG: frozenset[int] = frozenset(_TABLE["on_warg"])
# Cast on the ground or around oneself, and whoever stands there is hurt at once.
AT_ONCE: frozenset[int] = frozenset(_TABLE["at_once"])
# The cast goes on whatever strikes us.
STEADY: frozenset[int] = frozenset(_TABLE["steady"])
