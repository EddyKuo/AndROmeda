"""On a long way over one map a fly wing beats the feet: it sets us down anywhere, and the client's GPS goes on from
there. Seen live: 210 seconds on foot out of the maze of mjolnir_01, with 20 fly wings in the bag."""

from __future__ import annotations

from ro_agent.behavior import escape, recovery
from ro_agent.behavior.memory import WINGS
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town.places import Place
from ro_agent.engine.types import Intent, NavState
from ro_agent.rules.geometry import square_distance

# A cell takes 150 ms, and a flight about 2.5 s until the next step: 15 cells. Landing anywhere on 90,000 cells, that
# much is won on average from about 110 cells to a goal in the middle and 170 to one in a corner (reckoned only).
# Seen live: from the shops of Prontera to its gate at the edge, 196 cells became 302, then 333.
FAR_CELLS = 220
# A wing of the shops costs as much as the loot of some monsters, and some are for getting away.
BOUGHT_FAR_CELLS, KEEP = 280, 6
# On one map; then the goal lies where hardly any flight ends.
MOST_FLIGHTS = 6
# After a landing the client needs a while to measure the way again: at least so long, and until it tells another
# length, but no longer than that.
MEASURED_MS, AT_MOST_MS, SAME_CELLS = 1_200, 3_000, 3
# Whoever is still this near to where the wing was used has not flown: the server takes the wing all the same.
HERE_CELLS = 14
FREE = WINGS[0]


def on_the_way(s: Situation, place: Place, label: str) -> Outcome:
    """None: near enough, no wing to spare, or a client that does not tell how far it is."""
    town, cells = s.memory.town, leg_cells(s.frame.nav)
    if cells is None or s.me.casting or s.me.map is None or recovery.is_critical(s):
        return None
    free = any(b.item_id == FREE and b.amount > 0 for b in s.frame.bag)
    if cells < (FAR_CELLS if free else BOUGHT_FAR_CELLS):
        return None
    if town.flying_on != (s.me.map, place):
        town.flying_on, town.flights = (s.me.map, place), 0
    if town.flights >= MOST_FLIGHTS or _just_flown(s, cells):
        return None
    out = escape.wing_on(s, f"{label}：這張地圖還要走 {cells} 格，用飛的比較快", 0 if free else KEEP)
    if isinstance(out, Intent) and s.me.cell is not None:
        town.flights += 1
        town.flown_from = s.me.map, s.me.cell, cells, s.now
    return out


def _just_flown(s: Situation, cells: int) -> bool:
    town = s.memory.town
    flown, before = s.memory.flew_ms, town.flown_from
    if before is not None and before[0] == s.me.map and (flown is None or flown < before[3]):
        # That flight has not ended, or something else was done instead. The one before says nothing about it. Seen
        # live: the second wing within two seconds was still on its way, the map was taken for one without flights, and
        # a gypsy with 38 wings let a crowd beat her to death.
        return s.now - before[3] < AT_MOST_MS
    if flown is None or s.now - flown >= AT_MOST_MS + MEASURED_MS:
        return False
    if s.now - flown < MEASURED_MS:
        return True
    if before is None or before[0] != s.me.map or s.me.cell is None:
        return False
    if square_distance(before[1], s.me.cell) <= HERE_CELLS:
        # Seen live: six wings in Einbech, whose map does not let anybody teleport, and not one cell was won.
        s.memory.no_flights_on = s.memory.map
        return True
    # Seen live: flown on from a good place, for the length was still that of before.
    return s.now - flown < AT_MOST_MS and abs(cells - before[2]) <= SAME_CELLS


def leg_cells(nav: NavState | None) -> int | None:
    return nav.leg_cells if nav is not None and nav.active else None


def cells(nav: NavState | None) -> int | None:
    return nav.cells if nav is not None and nav.active else None
