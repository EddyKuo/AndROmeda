"""What is found and heals: who can use it, and whether to eat it or to sell it (265 §5.25)."""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import dataclass

from ro_agent.rules.food_table import FOODS, Food
from ro_agent.rules.potions import DEAR, KINDS, USED, Drinker

# Potions, herbs and leaves have their own reckoning (rules.potions).
MEALS: Mapping[int, Food] = {item_id: food for item_id, food in FOODS.items() if item_id not in KINDS}
# One that heals less than this of the whole HP is no use: from half to full it would take more than 33 of them.
LEAST = 0.015
# What an HP costs that a red potion heals, where no price is known.
HP_ZENY = 0.2
# What an SP may cost whoever has little money (items.potions.sp_zeny for the others): a strawberry for 100 Zeny saves a
# young fighter some five seconds, in which he earns 36.
POOR_SP_ZENY = 2.0


@dataclass(frozen=True, slots=True)
class Eater:
    who: Drinker
    max_sp: int = 0
    # pc_itemheal: 2 % more for each INT, 10 % for each level of the skill for SP.
    sp_rate: float = 1.0
    # Zeny for an SP; 0: they limit us in nothing.
    sp_zeny: float = 0.0

    def hp(self, item_id: int) -> float:
        return min(MEALS[item_id].hp * self.who.rate, self.who.max_hp * USED)

    def sp(self, item_id: int) -> float:
        return min(MEALS[item_id].sp * self.sp_rate, self.max_sp * USED) if self.sp_zeny else 0.0

    def can_use(self, item_id: int) -> bool:
        """Old enough, and it heals enough to be noticed."""
        enough = self.hp(item_id) >= LEAST * self.who.max_hp or self.sp(item_id) >= LEAST * max(1, self.max_sp)
        return MEALS[item_id].level <= self.who.level and enough

    def is_worth(self, item_id: int, hp_zeny: float, *, hp_only: bool = False) -> bool:
        """A shop pays less for it than what it heals is worth to us. ``hp_zeny``: what an HP costs in the shop. A bit
        more than that is not too much, for the sale has to be carried to town, and the potion back. ``hp_only``: there
        is no room for its SP."""
        sp = 0.0 if hp_only else self.sp(item_id) * self.sp_zeny
        return MEALS[item_id].pays <= self.hp(item_id) * hp_zeny * DEAR + sp


def price_of_hp(who: Drinker, prices: Mapping[int, int]) -> float:
    """Zeny for an HP, of the cheapest potion in the shops that keeps up with what hits this one."""
    sold = [i for i, price in prices.items() if i in KINDS and price > 0 and KINDS[i].level <= who.level]
    strong = [i for i in sold if who.keeps_up(i)] or sold
    return min((prices[i] / who.gets(i) for i in strong), default=HP_ZENY)
