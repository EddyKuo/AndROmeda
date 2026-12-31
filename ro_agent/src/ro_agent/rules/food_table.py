"""What monsters drop that gives back HP or SP when it is used, and does nothing else (tables/food.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read


class Food(NamedTuple):
    name: str
    # On the average, without VIT, INT and skills.
    hp: float
    sp: float
    # In tenths of what the client shows.
    weight: int
    # What a shop pays for it.
    pays: int
    level: int


FOODS: Mapping[int, Food] = {int(item_id): Food(*row) for item_id, row in read("food")["foods"].items()}
