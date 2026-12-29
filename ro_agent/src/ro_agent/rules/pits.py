"""Holes in the floor that kill whoever steps in. Nothing of them can be read: no unit, no packet, only the picture.

The old shrine of Ayothaya has three wells of 4 x 4 cells, each in the middle of a gate six cells wide, and the cells
can be walked on (rathena npc/quests/quests_ayothaya.txt, AyoTrap2: ``percentheal -100,0`` when touched; the walls from
db/map_cache.dat). The free warper sets us down five cells from one. Seen live three times on 2026-12-29: a full bar of
HP, no blow, and dead with the next step. Of all touch scripts of rathena outside instances and quests this is the only
one that kills on a map where we hunt.
"""

from __future__ import annotations

from collections.abc import Mapping
from typing import Final, NamedTuple

from ro_agent.engine.types import Cell


class Pit(NamedTuple):
    """The hole, and the gate it lies in with its walls: whoever is sent through there goes round a corner and in. Both
    from the lower left to the upper right cell."""

    hole: tuple[Cell, Cell]
    gate: tuple[Cell, Cell]


PITS: Final[Mapping[str, tuple[Pit, ...]]] = {
    "ayo_dun01": (
        Pit(((25, 25), (28, 28)), ((18, 24), (35, 29))),
        Pit(((25, 271), (28, 274)), ((18, 270), (35, 275))),
        Pit(((271, 271), (274, 274)), ((264, 270), (281, 275))),
    ),
}


# So much longer a way may be for a corner that it goes round. With the real walls, of the 386,000 steps of up to 14
# cells near the three gates that are allowed, 20 may lead over a hole, all of them from within a gate.
CORNER: Final = 6


def in_a_gate(here: str, cell: Cell) -> bool:
    return any(_within(cell, pit.gate) for pit in PITS.get(here, ()))


def leads_into_one(here: str, me: Cell, goal: Cell) -> bool:
    """For whoever stands in a gate already: whether the server's way may go over the hole. Either the wall is between,
    and the way through it is the hole's, or one of the shortest ways on open ground does."""
    whole = _cost(me, goal)
    return any(
        _side(pit, me) * _side(pit, goal) < 0
        or any(_cost(me, cell) + _cost(cell, goal) <= whole + CORNER for cell in _cells(pit.hole) if cell != me)
        for pit in PITS.get(here, ())
        if _within(me, pit.gate)
    )


def is_near(here: str, me: Cell, cells: int) -> bool:
    """A gate begins within so many cells."""
    return any(_apart(me, pit.gate) <= cells for pit in PITS.get(here, ()))


def is_between(here: str, me: Cell, goal: Cell) -> bool:
    """A gate lies in the box with these corners: whoever looks for his own way there may take it."""
    (left, right), (low, high) = sorted((me[0], goal[0])), sorted((me[1], goal[1]))
    return any(
        left <= pit.gate[1][0] and pit.gate[0][0] <= right and low <= pit.gate[1][1] and pit.gate[0][1] <= high
        for pit in PITS.get(here, ())
    )


def _side(pit: Pit, cell: Cell) -> int:
    """Below the wall, in it, or above: it fills the two rows in the middle of each gate."""
    (_, low), (_, high) = pit.gate
    return (cell[1] > high - 2) - (cell[1] < low + 2)


def _within(cell: Cell, box: tuple[Cell, Cell]) -> bool:
    (left, low), (right, high) = box
    return left <= cell[0] <= right and low <= cell[1] <= high


def _apart(cell: Cell, box: tuple[Cell, Cell]) -> int:
    (left, low), (right, high) = box
    return max(left - cell[0], cell[0] - right, low - cell[1], cell[1] - high, 0)


def _cells(box: tuple[Cell, Cell]) -> list[Cell]:
    (left, low), (right, high) = box
    return [(x, y) for x in range(left, right + 1) for y in range(low, high + 1)]


def _cost(a: Cell, b: Cell) -> int:
    """As the server reckons a way: ten for a step, fourteen for one across."""
    dx, dy = abs(a[0] - b[0]), abs(a[1] - b[1])
    return 10 * max(dx, dy) + 4 * min(dx, dy)
