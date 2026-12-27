"""Ground skills: step out of what hurts us, and do not walk into what may (263 §9)."""

from __future__ import annotations

from ro_agent.behavior.monsters import outside_area
from ro_agent.behavior.movement import is_barred, on_the_way, text, walk
from ro_agent.behavior.situation import Halt, Outcome, Situation
from ro_agent.engine import events
from ro_agent.engine.types import Cell, Frame, Priority
from ro_agent.rules.geometry import square_distance

# How far to look for a cell to step to.
LOOK_CELLS = 9
LABEL = "離開地面危險區"


def cells_to_avoid(frame: Frame) -> frozenset[Cell]:
    """Known to be against us, or not known whose they are."""
    return frozenset(h.cell for h in frame.hazards or () if h.hostile is not False and h.owner != events.SELF)


def step_out(s: Situation) -> Outcome:
    me = s.me.cell
    under = next((h for h in s.frame.hazards or () if h.cell == me and h.hostile and h.owner != events.SELF), None)
    if under is None or me is None or s.retreat is not None:
        return None
    name = "地面技能" if under.skill_id is None else s.label("skill", under.skill_id)
    # Only the skills of the plan have names here.
    name = f"地面技能 #{name}" if name.isdigit() else name
    if s.me.casting is not False:
        s.skip(LABEL, "自己正在詠唱，走不開")
        return None
    cells = [
        cell
        for reach in range(1, LOOK_CELLS + 1)
        for dx in range(-reach, reach + 1)
        for dy in range(-reach, reach + 1)
        if max(abs(dx), abs(dy)) == reach
        and min(cell := (me[0] + dx, me[1] + dy)) >= 0
        and not is_barred(s, cell)
        and outside_area(cell, s.profile, s.me.map) is None
    ]
    if not cells:
        s.skip(LABEL, f"{LOOK_CELLS} 格內沒有可以站的地方")
        return None

    def room(cell: Cell) -> int:
        return min((square_distance(cell, m.unit.cell) for m in s.attackers), default=0)

    cells.sort(key=lambda c: (square_distance(me, c), abs(c[0] - me[0]) + abs(c[1] - me[1]), -room(c), c))
    # The ground is not known here: after a cell that could not be reached, the next one gets its turn.
    goal = cells[min(s.memory.patrol.shrink, len(cells) - 1)]
    out = walk(s, goal, Priority.DANGER, f"{LABEL}，走到 {text(goal)}", f"站在敵方的{name}上", None)
    return None if isinstance(out, Halt) else on_the_way(s, out)
