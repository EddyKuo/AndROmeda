"""Blue herbs for the old pharmacist of Alberta (rules/pharmacist.py): whether ours are for him, and what one is worth
then. Whoever picks up, eats, stores or sells them asks here; behavior/town/pharmacist.py takes them there."""

from __future__ import annotations

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import arrows, stock, warper
from ro_agent.behavior.town.drinker import level_of
from ro_agent.behavior.town.state import count
from ro_agent.rules.brewing import OVERCHARGE, overcharged
from ro_agent.rules.pharmacist import FEE_ZENY, FLASK, FLASK_ZENY, HERB, HERBS_EACH, POTION
from ro_agent.rules.worth_table import PAYS

# Empty bottles are picked up until there are so many: that is enough for two hundred herbs.
ENOUGH_FLASKS = 100


def is_on(s: Situation) -> bool:
    if not s.profile.settings.items.craft.old_pharmacist or not s.config.town_service.enabled:
        return False
    # What the player has written about them goes before that, and what is gathered is not given away.
    ours = not arrows.has_a_rule(s, HERB) and not stock.is_wanted(s, HERB)
    return ours and warper.serves(s) and warper.is_near_home(s)


def pays(s: Situation) -> int:
    """What a shop gives for one of his potions."""
    return overcharged(PAYS[POTION], level_of(s, OVERCHARGE))


def worth(s: Situation) -> int:
    """Zeny for a herb, when the bottle has to be bought. At the counter of a shop it is 30."""
    return (pays(s) - FEE_ZENY - FLASK_ZENY) // HERBS_EACH


def kept(s: Situation) -> frozenset[int]:
    if not is_on(s):
        return frozenset()
    return frozenset({HERB} if arrows.has_a_rule(s, FLASK) else {HERB, FLASK})


def on_the_ground(s: Situation, item_id: int) -> int | None:
    """What such a thing brings that lies there. None: nothing special about it."""
    if item_id not in (HERB, FLASK) or item_id not in kept(s):
        return None
    if item_id == HERB:
        return worth(s)
    there = count(s.frame.bag, FLASK) + s.memory.town.stored.get(FLASK, 0)
    return FLASK_ZENY if there < ENOUGH_FLASKS else None


def made(s: Situation) -> int:
    """How many of the potions in the bag he has made on this trip: those are for the shop. Others may have been put
    into the storage of the account for somebody else."""
    trip = s.memory.town.trip
    if trip is None or trip.visit is None:
        return 0
    return max(0, min(trip.visit.made, count(s.frame.bag, POTION) - trip.visit.had))


def flasks_to_buy(s: Situation) -> int:
    """How many there are to be in the bag for the herbs that this trip takes to him."""
    trip = s.memory.town.trip
    if trip is None or trip.visit is not None or arrows.has_a_rule(s, FLASK):
        return 0
    return (trip.for_the_smith or {}).get(HERB, 0) // HERBS_EACH
