"""What Arrow Crafting makes of which loot, what each arrow is worth, the best arrow of each hunting map, and which
arrows belong to which bow (tables/arrow.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read

_TABLE = read("arrow")


class Arrow(NamedTuple):
    element: str
    attack: int
    # What a shop asks for one. 0: none has it.
    price: int


ARROWS: Mapping[int, Arrow] = {int(item_id): Arrow(*row) for item_id, row in _TABLE["arrows"].items()}
# Of one piece of the loot: which arrows, and how many of each.
CRAFTS: Mapping[int, tuple[tuple[int, int], ...]] = {
    int(source): tuple((arrow, amount) for arrow, amount in made) for source, made in _TABLE["crafts"].items()
}
# To an arrow of the shops those of the same element that hit harder and that no shop has.
BETTER: Mapping[int, tuple[int, ...]] = {int(arrow): tuple(others) for arrow, others in _TABLE["better"].items()}
# To a hunting map the arrow of the shops that kills fastest what lives there. The table has the maps of each arrow.
BEST: Mapping[str, int] = {place: int(arrow) for arrow, places in _TABLE["best"].items() for place in places}
# Where one without an element is not worth shooting, whatever else speaks for it.
GHOSTS: frozenset[str] = frozenset(_TABLE["ghosts"])
# To a bow the arrow that belongs to it, and by how many per cent the two hit harder from afar.
PAIRS: Mapping[int, tuple[int, int]] = {int(bow): (arrow, more) for bow, (arrow, more) in _TABLE["pairs"].items()}
# Of those arrows: who alone has them, as in the settings (map, cell, entry of his menu), the price of one,
# and its weight in tenths.
FAR: Mapping[int, tuple[str, int, int]] = {
    int(arrow): (place, price, weight) for arrow, (place, price, weight) in _TABLE["far"].items()
}
