"""Distances on the cell grid, in whole numbers so a replay gives the same answer everywhere."""

from __future__ import annotations

from collections.abc import Iterator, Sequence
from math import isqrt

from ro_agent.engine.types import Cell


def skill_distance(a: Cell, b: Cell) -> int:
    """max(0, int(sqrt(dx² + dy²) - 0.1)): what the server measures reach with (263 §10).

    With reach 0 that takes in the own cell and the four beside it, not the diagonals.
    """
    squared = (a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2
    if squared == 0:
        return 0
    root = isqrt(squared)
    # Taking 0.1 off only matters when the root is within 0.1 above a whole number.
    return root - 1 if squared * 100 < (root * 10 + 1) ** 2 else root


def square_distance(a: Cell, b: Cell) -> int:
    """Steps when diagonals count as one; also the shape of an area skill."""
    return max(abs(a[0] - b[0]), abs(a[1] - b[1]))


def beyond(a: Cell, b: Cell) -> Cell:
    """The cell on the far side of ``b``, seen from ``a``."""
    return b[0] + (b[0] > a[0]) - (b[0] < a[0]), b[1] + (b[1] > a[1]) - (b[1] < a[1])


def line(a: Cell, b: Cell) -> Iterator[Cell]:
    """The cells on a straight line, ``a`` left out and ``b`` included."""
    steps = square_distance(a, b)
    for i in range(1, steps + 1):
        yield (
            a[0] + _round_div((b[0] - a[0]) * i, steps),
            a[1] + _round_div((b[1] - a[1]) * i, steps),
        )


def towards(a: Cell, b: Cell, steps: int) -> Cell:
    """The cell at most ``steps`` along the straight line from a to b."""
    last = a
    for count, cell in enumerate(line(a, b), 1):
        if count > steps:
            break
        last = cell
    return last


def in_polygon(cell: Cell, polygon: Sequence[Sequence[int]]) -> bool:
    """Inside or on the edge."""
    x, y = cell
    inside = False
    for i, (x1, y1) in enumerate(polygon):
        x2, y2 = polygon[i - 1]
        cross = (x - x1) * (y2 - y1) - (y - y1) * (x2 - x1)
        if cross == 0 and min(x1, x2) <= x <= max(x1, x2) and min(y1, y2) <= y <= max(y1, y2):
            return True
        if (y1 > y) != (y2 > y):
            # x < crossing point, multiplied out to stay in whole numbers.
            left = (x - x1) * (y2 - y1)
            right = (x2 - x1) * (y - y1)
            if (left < right) == (y2 > y1):
                inside = not inside
    return inside


def _round_div(value: int, by: int) -> int:
    """Nearest whole number, halves away from zero."""
    sign = -1 if value < 0 else 1
    return sign * ((abs(value) * 2 + by) // (by * 2))
