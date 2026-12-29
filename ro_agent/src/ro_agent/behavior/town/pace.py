"""What a minute of hunting uses up and brings in, measured: so much is carried that potions and arrows last as long as
the bag has room for loot (265 §5.20)."""

from __future__ import annotations

from collections.abc import Collection, Mapping
from dataclasses import dataclass, field

from ro_agent.engine.types import Frame
from ro_agent.rules.bag import FLY_WING
from ro_agent.rules.food import MEALS
from ro_agent.rules.potions import KINDS
from ro_agent.rules.quiver_table import AMMUNITION

# So long is what we have seen worth half as much: another map, another level.
HALF_MIN = 15.0
# The same for potions once more, over a short time, and the higher of the two counts. Seen live: a hunter had 26 quiet
# minutes, bought potions by those, and was home again after five, twice in a row.
QUICK_HALF_MIN = 4.0
# Less than this says nothing yet.
LEAST_MIN = 2.0
# A bit more than measured, for a bad moment.
MARGIN = 1.25


@dataclass(slots=True)
class Pace:
    minutes: float = 0.0
    # Weight of what was picked up, in the tenths of the bag.
    gained: float = 0.0
    used: dict[int, float] = field(default_factory=dict)
    quick_minutes: float = 0.0
    quick: dict[int, float] = field(default_factory=dict)
    last: tuple[int, dict[int, int], int] | None = None

    def see(self, frame: Frame, *, hunting: bool) -> None:
        """``hunting``: on the ground and on no trip. What is bought, sold and put away in town does not count."""
        if not hunting or "bag" in frame.unread:
            self.last = None
            return
        have: dict[int, int] = {}
        for item in frame.bag:
            have[item.item_id] = have.get(item.item_id, 0) + item.amount
        cart = sum(item.amount for item in frame.cart or ())
        before, self.last = self.last, (frame.now_ms, have, cart)
        if before is None or frame.now_ms <= before[0]:
            return
        passed = (frame.now_ms - before[0]) / 60_000
        fade = 0.5 ** (passed / HALF_MIN)
        self.minutes = self.minutes * fade + passed
        self.gained *= fade
        self.used = {item_id: amount * fade for item_id, amount in self.used.items()}
        fade = 0.5 ** (passed / QUICK_HALF_MIN)
        self.quick_minutes = self.quick_minutes * fade + passed
        self.quick = {item_id: amount * fade for item_id, amount in self.quick.items()}
        if before[1] == have or before[2] != cart:
            # The cart is ours: what goes there and comes from there is neither used nor found.
            return
        weights = {item.item_id: item.unit_weight or 0 for item in frame.bag}
        for item_id in before[1].keys() | have.keys():
            more = have.get(item_id, 0) - before[1].get(item_id, 0)
            if more > 0 and item_id not in AMMUNITION:
                self.gained += more * weights.get(item_id, 0)
            elif more < 0 and item_id in MEALS:
                # Eaten: that is no loot to be carried home.
                self.gained = max(0.0, self.gained + more * MEALS[item_id].weight)
            elif more < 0 and _is_supply(item_id):
                self.used[item_id] = self.used.get(item_id, 0.0) - more
                self.quick[item_id] = self.quick.get(item_id, 0.0) - more

    @property
    def known(self) -> bool:
        return self.minutes >= LEAST_MIN

    def of(self, item_ids: Collection[int]) -> float:
        """How many of these a minute."""
        return sum(self.used.get(item_id, 0.0) for item_id in item_ids) / self.minutes if self.known else 0.0

    def healing(self, gets: Mapping[int, float]) -> float | None:
        """HP that a minute takes out of the bag; None: not known yet."""
        if not self.known:
            return None
        long = sum(self.used.get(item_id, 0.0) * heal for item_id, heal in gets.items()) / self.minutes
        lately = sum(self.quick.get(item_id, 0.0) * heal for item_id, heal in gets.items())
        return max(long, lately / max(LEAST_MIN, self.quick_minutes))

    def loot(self) -> float | None:
        """Weight that a minute brings; None: not known yet."""
        return self.gained / self.minutes if self.known else None


def _is_supply(item_id: int) -> bool:
    return item_id in KINDS or item_id in AMMUNITION or item_id == FLY_WING
