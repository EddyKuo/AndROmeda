"""The cards that ro-agent puts into its own gear when it has them, and where every card there is can go
(tables/card.json, from ro_agent/loot/cards.yaml and the item database)."""

from __future__ import annotations

from typing import NamedTuple

from ro_agent.rules.tables import read

_TABLE = read("card")


class Card(NamedTuple):
    item_id: int
    name: str
    # Bits of the places where it can go.
    slots: int
    # Of use to who fights like this.
    ways: frozenset[str]
    # From so much max HP on.
    hp: int
    why: str


# All the ways to fight that a card can be of use for.
ANY: frozenset[str] = frozenset({"melee", "shoot", "magic"})
# Those of one place together, the best first.
CARDS: tuple[Card, ...] = tuple(
    Card(item_id, name, slots, frozenset(ways), hp, why) for item_id, name, slots, ways, hp, why in _TABLE["cards"]
)
# Bits of the places, and every card that goes there.
FITS: dict[int, tuple[int, ...]] = {int(slots): tuple(cards) for slots, cards in _TABLE["fits"].items()}
PLACES: dict[int, int] = {card: slots for slots, cards in FITS.items() for card in cards}
