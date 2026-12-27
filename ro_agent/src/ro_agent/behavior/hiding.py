"""Out of the shadows again. The slash of the ninja (NJ_KASUMIKIRI, 霧裡砍劈) hides who strikes with it for 30 seconds a
level, and nobody walks, picks up or strikes a plain blow from there; the server says nothing of why.

Seen live on ice_d03_i: 150 seconds on one cell, with every walk, wing and spell refused. The leap (NJ_SHADOWJUMP) ends
it, also onto the cell we stand on."""

from __future__ import annotations

from typing import Final

from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.engine.types import ActionKind, Priority
from ro_agent.rules.geometry import square_distance

HIDDEN: Final = 4
LEAP: Final = 529
# The blow out of hiding (NJ_KIRIKAGE), for which the slash is there at all.
STRIKE: Final = 530
# Its range by level, from the first (rathena db/re/skill_db.yml).
STRIKE_CELLS: Final = (6, 7, 8, 9, 10)


def come_out(s: Situation) -> Outcome:
    """None: not hidden, somebody is near enough for the blow out of hiding, or no leap to end it with."""
    me = s.me.cell
    if me is None or HIDDEN not in (s.me.statuses or ()):
        return None
    level = {k.skill_id: k.level for k in s.frame.skills}
    leap = next((k for k in s.frame.skills if k.skill_id == LEAP and k.level > 0), None)
    if leap is None or leap.sp_cost is None or (s.me.sp or 0) < leap.sp_cost:
        return None
    if (strike := level.get(STRIKE, 0)) and any(
        m.unit.cell is not None and square_distance(me, m.unit.cell) <= STRIKE_CELLS[min(strike, 5) - 1]
        for m in s.monsters
        if m.unit.key == s.memory.target
    ):
        return None
    if s.me.casting or s.waiting(*CASTS) is not None:
        return Hold("從隱身出來：等技能放完")
    if s.locked(*CASTS) is not None or s.memory.why_suspended(f"skill:{LEAP}") is not None:
        return None
    args: dict[str, object] = {"skill_id": LEAP, "level": 1, "x": me[0], "y": me[1]}
    why = "躲著不能走路，也不能撿東西"
    return s.intent(ActionKind.CAST_GROUND, args, Priority.MOVE, "影子跳躍", why, None, {"sp": leap.sp_cost})
