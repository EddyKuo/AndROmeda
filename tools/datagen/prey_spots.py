"""Where on a map the prey of a quest is put, so that nobody walks round all of it for a thousand of them."""

from __future__ import annotations

from collections.abc import Sequence

# So many of one monster are killed for a quest that the way to them counts.
MANY = 30
# The part of the prey that is to be met on the way.
MOST_OF_IT = 0.6


def where_most_are(points: list[list[int]], spots: Sequence[Sequence[int]], apart: int) -> list[list[int]]:
    """The part of a way round a map on which most of the prey is met, when that is less than half of the map. Seen
    live: a novice walked round all of prt_fild08 for 1000 porings and found one every 22 seconds, while two of three
    are put into three corners. ``spots``: x, y, cells to each side, how many; 0, 0 is anywhere. ``apart``: cells
    from one point to the next."""
    if not points or not spots:
        return points

    def shared(at: int, middle: int, reach: int) -> float:
        """How much of a spot lies within the piece of the map around a point, along one side."""
        low, high = max(at - apart // 2, middle - reach), min(at + apart // 2, middle + reach + 1)
        return max(0, high - low) / (2 * reach + 1)

    def met(x: int, y: int) -> float:
        found = 0.0
        for mx, my, rx, ry, count in spots:
            anywhere = mx == 0 and my == 0
            found += count * (1 / len(points) if anywhere else shared(x, mx, rx) * shared(y, my, ry))
        return found

    prey = {tuple(point): met(*point) for point in points}
    kept, sum_of_it = set(), 0.0
    for point in sorted(prey, key=lambda point: (-prey[point], point)):
        if sum_of_it >= MOST_OF_IT * sum(prey.values()):
            break
        kept.add(point)
        sum_of_it += prey[point]
    return [point for point in points if tuple(point) in kept] if 2 * len(kept) <= len(points) else points
