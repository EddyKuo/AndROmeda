"""Does the hunt pay for itself? What is picked up against what is used up, at the prices of the shops, the way there
and back included (265 §5.12)."""

from __future__ import annotations

from dataclasses import dataclass, field

from ro_agent.engine.types import Frame
from ro_agent.rules.boost_table import SPEED, SYRUP
from ro_agent.rules.food import MEALS
from ro_agent.rules.potions import FOUND
from ro_agent.rules.worth_table import PAYS

# So long is what we have seen worth half as much.
HALF_MIN = 20.0
# Less than this says nothing yet: a few monsters may drop nothing, and the first way there costs potions.
LEAST_MIN = 10.0
# So long does a speed potion or a syrup last.
BOOST_MIN = 30.0
# A shop asks twice what it pays.
ASKED = 2


@dataclass(slots=True)
class Balance:
    minutes: float = 0.0
    brought: float = 0.0
    spent: float = 0.0
    last: tuple[int, dict[int, int]] | None = None
    # What was drunk for half an hour: minutes left, and what each of them costs.
    lasting: list[tuple[float, float]] = field(default_factory=list)

    def see(self, frame: Frame) -> None:
        """What changes hands with a shop, a storage or an NPC is neither found nor used."""
        windows = (frame.shop, frame.storage, frame.dialog)
        if "bag" in frame.unread or any(window is not None and window.open for window in windows):
            self.last = None
            return
        have: dict[int, int] = {}
        # What lies in the cart is still ours.
        for item in (*frame.bag, *(frame.cart or ())):
            have[item.item_id] = have.get(item.item_id, 0) + item.amount
        before, self.last = self.last, (frame.now_ms, have)
        if before is None or frame.now_ms <= before[0]:
            return
        passed = (frame.now_ms - before[0]) / 60_000
        fade = 0.5 ** (passed / HALF_MIN)
        self.minutes = self.minutes * fade + passed
        self.brought, self.spent = self.brought * fade, self.spent * fade
        self.spent += sum(min(passed, left) * cost for left, cost in self.lasting)
        self.lasting = [(left - passed, cost) for left, cost in self.lasting if left > passed]
        if before[1] == have:
            return
        for item_id in before[1].keys() | have.keys():
            more = have.get(item_id, 0) - before[1].get(item_id, 0)
            if more > 0:
                self.brought += more * PAYS.get(item_id, 0)
            elif more < 0 and (item_id in SPEED or item_id == SYRUP):
                # Seen live: one of these, and a ranger that nothing could hurt was too poor for the ground.
                self.lasting.append((BOOST_MIN, -more * PAYS.get(item_id, 0) * ASKED / BOOST_MIN))
            elif item_id not in FOUND and item_id not in MEALS:
                self.spent -= more * PAYS.get(item_id, 0) * ASKED

    @property
    def a_minute(self) -> float | None:
        """Zeny, less than nothing when it costs more than it brings. None: not known yet."""
        return (self.brought - self.spent) / self.minutes if self.minutes >= LEAST_MIN else None

    def begin(self) -> None:
        """On another ground."""
        self.minutes = self.brought = self.spent = 0.0
