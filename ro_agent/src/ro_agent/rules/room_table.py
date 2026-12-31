"""Maps that walls without a door cut into rooms (tables/room.json): on our server nobody walks between them. The
client does not know that. It has the portals of the official server in its tables, and leads us to one that is not
there."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.engine.types import Cell
from ro_agent.rules.tables import read

# Map to the lower left and the upper right cell of each room, as x, y, x, y.
ROOMS: Mapping[str, tuple[tuple[int, int, int, int], ...]] = {
    place: tuple((left, low, right, high) for left, low, right, high in boxes)
    for place, boxes in read("room")["rooms"].items()
}


def apart(here: str, one: Cell, other: Cell) -> bool:
    """They are in two rooms, and only a wing leads from one to the other."""
    return any(_within(one, box) != _within(other, box) for box in ROOMS.get(here, ()))


def _within(cell: Cell, box: tuple[int, int, int, int]) -> bool:
    return box[0] <= cell[0] <= box[2] and box[1] <= cell[1] <= box[3]
