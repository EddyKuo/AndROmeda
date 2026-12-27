"""Who comes back to the hunting map alone is met by the leader.

Seen live: a bard of Base 90 fell, came back by the free warper and set out for the leader, 118 cells away through
monsters that five of them had come to hunt. Dead again after twenty seconds.
"""

from __future__ import annotations

from ro_agent.behavior import company
from ro_agent.behavior.monsters import map_key
from ro_agent.behavior.sights import cell_of, friends, is_dead, is_elsewhere, leader_of
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import areas, travel
from ro_agent.behavior.town.places import Place
from ro_agent.config.routes import LEAD
from ro_agent.engine.types import PartyMember
from ro_agent.rules.geometry import square_distance

# Nearer than that they come by themselves.
FAR_CELLS = 30
# The leader stops here from them: they walk the rest.
MEET_CELLS = 8
# A leader who has not come by then does not know of us, or cannot.
MEET_MS = 60_000


def meet_who_comes_back(s: Situation) -> Outcome:
    us = s.memory.company
    if (
        us.part != LEAD
        or not us.away
        or not areas.on_ground(s)
        or s.memory.town.trip is not None
        or s.attackers
        or s.me.cell is None
    ):
        return None
    far = {}
    for m in friends(s.frame):
        cell = cell_of(m, s.frame)
        if cell is None or m.name in us.beside or is_elsewhere(m, s.frame) or is_dead(m, s.frame) is True:
            continue
        if square_distance(cell, s.me.cell) > FAR_CELLS or m.name in us.fetched:
            far[m.name] = cell
    us.fetched = {name: since for name, since in us.fetched.items() if name in far}
    for name, cell in far.items():
        if s.now - us.fetched.setdefault(name, s.now) >= MEET_MS or s.me.map is None:
            continue
        place, why = Place(s.me.map, cell), f"{name}剛回到這張地圖"
        out = travel.go(s, place, MEET_CELLS, f"去接{name}", why, s.where("party"))
        if not isinstance(out, Halt):
            return out or Hold(f"等{name}走過來")
    return None


def wait_to_be_met(s: Situation) -> Outcome:
    leader = leader_of(s.frame, s.profile)
    if leader is None or not to_be_met(s, leader) or s.attackers:
        return None
    return Hold(f"剛到這張地圖，等{leader.name}來接")


def to_be_met(s: Situation, leader: PartyMember) -> bool:
    """We have just come, and the leader is a long way off."""
    us, cell = s.memory.company, cell_of(leader, s.frame)
    same = not is_elsewhere(leader, s.frame) and map_key(leader.map) == map_key(s.me.map)
    if us.part in (None, LEAD) or not same or not company.hunts_there(s, leader):
        # On the road the leader does not turn round. Seen live: three of us stood outside Prontera and waited.
        us.landed_ms, us.joined = None, False
        return False
    if us.joined or cell is None or s.me.cell is None:
        return False
    if square_distance(cell, s.me.cell) <= FAR_CELLS:
        us.joined = True
        return False
    us.landed_ms = s.now if us.landed_ms is None else us.landed_ms
    return s.now - us.landed_ms < MEET_MS
