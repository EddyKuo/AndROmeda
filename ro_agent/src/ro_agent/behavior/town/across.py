"""From one end of Prontera to the other. Its shops and guilds are at the north, the save point, the Kafra beside it,
and the gate to the free warper at the south: 184 cells and half a minute each way (map_cache of rathena).

The warper sets one down at (156,191), 32 cells from the tool shop, and a wing out of a shop leads to the save point.
"""

from __future__ import annotations

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import warper
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import FREE_WING, count, wings_home

CITY = "prontera"
# Reached through doors in the north of the city.
INDOORS = frozenset({"prt_in", "prt_church"})
IZLUDE = frozenset({"izlude", "izlude_in"})
# The save point, the Kafra beside it and the way out to the warper.
SOUTH_Y = 60
# He stands in the last corner of his field, behind the gate.
BY_THE_GATE_Y = 330
# So many stay for the ways home from the field and from the guilds.
KEPT = 2


def worth_a_wing(s: Situation, goal: Place) -> bool:
    """Out of a shop to the south gate."""
    if (s.me.map or "").casefold() not in INDOORS or not _is_south(goal):
        return False
    # Only what was given: a bought one costs 1,000 Zeny, and a quest in far towns wants them for the way back.
    return count(s.frame.bag, FREE_WING) > 0 and wings_home(s.frame.bag) > KEPT and saved_here(s)


def worth_the_warper(s: Situation, goal: str) -> bool:
    """Whether he is the shorter way to a place in the north of the city."""
    here, cell = (s.me.map or "").casefold(), s.me.cell
    if goal.casefold() not in INDOORS or cell is None or s.memory.town.not_into_the_city:
        return False
    return (here == CITY and cell[1] <= SOUTH_Y) or at_the_gate(s)


def out_of_izlude(s: Situation) -> bool:
    """Home by one of the wings that were given. Seen live: 68 seconds on foot from the swordmen's guild to the tool
    shop of Prontera, with eight such wings in the bag."""
    if (s.me.map or "").casefold() not in IZLUDE or "wing" in s.memory.town.tried:
        return False
    return count(s.frame.bag, FREE_WING) > 0 and wings_home(s.frame.bag) > KEPT and saved_here(s)


def at_the_gate(s: Situation) -> bool:
    """In the field, a few steps from the gate of the city and from the warper: a wing would lead back over them."""
    return (s.me.map or "").casefold() == warper.PLACE.map and s.me.cell is not None and s.me.cell[1] >= BY_THE_GATE_Y


def saved_here(s: Situation) -> bool:
    """A wing is known to lead to the south gate."""
    town, home = s.memory.town, s.config.town_service.save_map
    if home is None or s.label("map", home).casefold() != CITY or town.saved_elsewhere:
        return False
    return town.save_asked if town.save_seen is None else town.save_seen.casefold() == CITY


def _is_south(goal: Place) -> bool:
    name = goal.map.casefold()
    return goal.cell[1] <= SOUTH_Y if name == CITY else name == warper.PLACE.map
