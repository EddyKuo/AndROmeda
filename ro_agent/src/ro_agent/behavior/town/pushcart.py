"""Renting a pushcart from the Kafra. Whoever has learned to push one and fights with it needs one after a job change,
or after having taken it off; nothing else gives one back."""

from __future__ import annotations

from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town import goods, rental
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import Unit
from ro_agent.rules.names import id_of

ERRAND = "pushcart"
PUSHCART = 39
# rathena db/re/skill_db.yml, "State: Cart" (commit 1c33058), and Cart Termination, whose damage is the cart's weight.
NEED_IT = frozenset({153, 387, 485, 2476, 2477, 2478})
# The Kafras take 800, those of the guilds more.
FEE = 800
CART = rental.Rental(
    ERRAND, "手推車", FEE, ("租用手推車", "租用手推車。", "Rent a Pushcart", "Rent a Pushcart.", "Rent Pushcart")
)


def lacks(s: Situation) -> bool:
    """A skill of the plan is of no use without it, or the loot is to go there."""
    if s.frame.has_cart is not False or rental.put_off(s, CART):
        return False
    learned = {k.skill_id for k in s.frame.skills if k.level > 0}
    if PUSHCART not in learned:
        return False
    rules = (*s.config.attack_skills, *s.config.buffs)
    named = {id_of(s.profile.names, "skill", rule.skill) for rule in rules if rule.skill is not None}
    return s.profile.settings.items.cart.enabled or bool(NEED_IT & learned & named)


def due(s: Situation, trip: Trip) -> bool:
    going_on = s.memory.town.talk is not None and s.memory.town.talk.about == ERRAND
    return going_on or (lacks(s) and goods.budget(s) >= FEE)


def rent(s: Situation, trip: Trip, npc: Unit) -> Outcome:
    return rental.hire(s, trip, npc, CART, lambda: s.frame.has_cart is True)
