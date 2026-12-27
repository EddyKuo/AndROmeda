"""Who can raise the dead does not run after the leader while one of the party lies there.

Seen live: the first Resurrection got no answer, the priest followed the leader, and the bard, with nobody near now,
went back to the save point after five seconds of the twenty-five.
"""

from __future__ import annotations

from ro_agent.behavior.movement import crosses_avoid_zone, walk
from ro_agent.behavior.sights import cell_of, friends, is_dead, is_elsewhere
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.engine.types import Priority
from ro_agent.rules.geometry import square_distance, towards
from ro_agent.rules.roles import RAISERS

# The dead do not wait for somebody farther off than that (company.who_raises), and from here the cast reaches them
# round most corners.
NEAR_CELLS, BESIDE_CELLS = 18, 2
RESURRECTION = 54


def waits_ms(s: Situation) -> int:
    """So long the dead wait for a healer of their own party who is near. The way and a few casts take less than the 25
    seconds of ``party.wait_for_healer_sec``."""
    return s.config.party.wait_for_healer_sec * 1000 if s.config.party is not None else 0


def stay_with_the_dead(s: Situation) -> Outcome:
    """After party.support: the skill itself could not be cast in this moment."""
    fallen = s.memory.company.fallen
    here = s.me.cell
    if s.memory.company.part is None or here is None or s.me.job_id not in RAISERS or s.attackers:
        return None
    lying = {}
    for m in friends(s.frame):
        cell = cell_of(m, s.frame)
        if cell is not None and is_dead(m, s.frame) is True and not is_elsewhere(m, s.frame):
            if square_distance(here, cell) <= NEAR_CELLS:
                lying[m.name] = cell
    for name in [name for name in fallen if name not in lying]:
        del fallen[name]
    if not any(k.skill_id == RESURRECTION and (k.level or 0) > 0 for k in s.frame.skills):
        return None
    for name, cell in sorted(lying.items(), key=lambda e: square_distance(here, e[1])):
        if s.now - fallen.setdefault(name, s.now) >= waits_ms(s):
            continue
        why, apart = f"{name}倒下了", square_distance(here, cell)
        if apart > BESIDE_CELLS:
            goal = towards(here, cell, apart - BESIDE_CELLS)
            if not crosses_avoid_zone(s, goal):
                out = walk(s, goal, Priority.SUPPORT, f"走到{name}旁邊", why, s.where("party"))
                if out is not None and not isinstance(out, Halt):
                    return out
        return Hold(f"{why}，留在旁邊等復活術可以再放")
    return None
