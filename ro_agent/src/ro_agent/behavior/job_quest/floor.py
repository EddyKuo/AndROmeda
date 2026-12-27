"""The floor of an arena: which cells are safe, how to walk without a step on a trap, and what can be shot."""

from __future__ import annotations

import heapq
from collections.abc import Callable, Iterator, Mapping, Sequence
from dataclasses import dataclass, field
from typing import Any

from ro_agent.engine.types import Cell

FLOOR, WALL = ".", "#"
# What a step costs, straight and slanting; beside a trap; and to change the direction, which means to stop.
STEP, SLANT, BESIDE, TURN = 10, 14, 8, 30
# The most cells of one walk: the server finds a way of its own for a longer one.
STRIDE = 12
WAYS = ((0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1))


@dataclass(frozen=True, slots=True)
class Floor:
    at: Cell
    rows: tuple[str, ...]
    # Worked out when first asked for: cell to (direction, cell there, what the step costs).
    _steps: dict[Cell, tuple[tuple[int, Cell, int], ...]] = field(default_factory=dict, compare=False, repr=False)

    @classmethod
    def of(cls, data: Mapping[str, Any]) -> Floor:
        return cls((data["at"][0], data["at"][1]), tuple(data["rows"]))

    def kind(self, cell: Cell) -> str:
        x, y = cell[0] - self.at[0], cell[1] - self.at[1]
        return self.rows[y][x] if 0 <= y < len(self.rows) and 0 <= x < len(self.rows[y]) else WALL

    def safe(self, cell: Cell) -> bool:
        return self.kind(cell) == FLOOR

    def sees(self, a: Cell, b: Cell) -> bool:
        """No wall on the line between them, as the server draws it. The ends do not count."""
        return all(self.kind(cell) != WALL for cell in line_of_fire(a, b))

    def way(self, start: Cell, there: Callable[[Cell], bool]) -> list[Cell] | None:
        """The corners of the best way to a cell that is ``there``, each one straight walk from the one before. []: we
        are there. None: there is no safe way."""
        if there(start):
            return []
        # A cell and the direction it was entered in.
        first = (start, -1)
        costs: dict[tuple[Cell, int], int] = {first: 0}
        before: dict[tuple[Cell, int], tuple[Cell, int]] = {}
        todo = [(0, start, -1)]
        looked: dict[Cell, bool] = {}
        while todo:
            cost, cell, way = heapq.heappop(todo)
            if cost > costs[(cell, way)]:
                continue
            if cell not in looked:
                looked[cell] = there(cell)
            if looked[cell]:
                return self._corners(before, (cell, way), start)
            for turn, to, price in self._steps_from(cell):
                more = cost + price + (TURN if way not in (-1, turn) else 0)
                if more < costs.get((to, turn), 1 << 30):
                    costs[(to, turn)], before[(to, turn)] = more, (cell, way)
                    heapq.heappush(todo, (more, to, turn))
        return None

    def _steps_from(self, cell: Cell) -> tuple[tuple[int, Cell, int], ...]:
        if cell not in self._steps:
            found = []
            for turn, (dx, dy) in enumerate(WAYS):
                to = cell[0] + dx, cell[1] + dy
                if self.safe(to) and self.safe((to[0], cell[1])) and self.safe((cell[0], to[1])):
                    found.append((turn, to, (SLANT if dx and dy else STEP) + (BESIDE if self._near_a_trap(to) else 0)))
            self._steps[cell] = tuple(found)
        return self._steps[cell]

    def _near_a_trap(self, cell: Cell) -> bool:
        return any(self.kind((cell[0] + dx, cell[1] + dy)) not in (FLOOR, WALL) for dx, dy in WAYS)

    @staticmethod
    def _corners(before: Mapping[tuple[Cell, int], tuple[Cell, int]], end: tuple[Cell, int], start: Cell) -> list[Cell]:
        steps = [end]
        while steps[-1][0] != start:
            steps.append(before[steps[-1]])
        steps.reverse()
        corners: list[Cell] = []
        run = 0
        for at, (cell, way) in enumerate(steps[1:], start=1):
            run += 1
            if at + 1 == len(steps) or steps[at + 1][1] != way or run == STRIDE:
                corners.append(cell)
                run = 0
        return corners


def between(a: Cell, b: Cell) -> Iterator[Cell]:
    """The cells on the line from ``a`` to ``b``, both included: those the server looks at. It begins at the one further
    west and rounds down, so the line runs along the wall where another way to draw it does not. Seen live: 100 seconds
    of shots that never came about, from a cell that we thought had a clear view."""
    if b[0] < a[0]:
        a, b = b, a
    count = max(abs(b[0] - a[0]), abs(b[1] - a[1]), 1)
    for at in range(count + 1):
        yield a[0] + (b[0] - a[0]) * at // count, a[1] + (b[1] - a[1]) * at // count


def line_of_fire(a: Cell, b: Cell) -> Iterator[Cell]:
    """The cells that must be open for a shot, without the ends. The server counts from the western end and rounds down,
    so the line may touch a corner that lies beside the straight one. Seen live: 82 seconds of shooting that never left
    the bow (behaviour of rAthena's path_search_long)."""
    if a[0] > b[0]:
        a, b = b, a
    dx, dy = b[0] - a[0], b[1] - a[1]
    count = max(dx, abs(dy))
    for at in range(1, count):
        yield a[0] + at * dx // count, a[1] + at * dy // count


def reaches(a: Cell, b: Cell, cells: int) -> bool:
    """A cell that touches ours at a corner is as near as the one beside us: a dagger reaches both."""
    if max(abs(a[0] - b[0]), abs(a[1] - b[1])) <= 1:
        return True
    return (a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 <= cells * cells


def nearest(me: Cell, cells: Sequence[Cell]) -> Cell:
    return min(cells, key=lambda c: ((c[0] - me[0]) ** 2 + (c[1] - me[1]) ** 2, c))
