"""A caster with a monster beside it: which casts a blow would break off, and where a Fire Wall goes.

The server breaks a cast off at every blow that does damage (rathena status_damage, unit_skillcastcancel), and no spell
of the mages is safe from it. So a cast has the time between two blows, and no more.
"""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.memory import FIRE_WALL
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Situation
from ro_agent.engine import events
from ro_agent.engine.types import Cell, SkillState, Unit
from ro_agent.rules.conditions import Check
from ro_agent.rules.geometry import line, square_distance, towards

# EFST_BODYSTATE_STONECURSE, _FREEZING and _SLEEP: they strike no more until they are hit.
_STILL = frozenset({875, 876, 878})
# As long as one blow is all that was seen: most monsters strike once in one to one and a half seconds.
USUAL_GAP_MS = 1_200
# From the blow that broke a cast off until the next one is under way (memory.INTERRUPTED_MS and the way there).
LATE_MS = 350
# Whoever is as near as this is or will be beside us before a wall further off stands.
BESIDE = 3
# From the cast until the game shows the flames.
SHOWS_MS = 1_500
# A step back is over after STEP_MS; whoever is close again within CAUGHT_MS of its beginning is as quick as we are.
STEP_MS, CAUGHT_MS = 600, 2_500


def gap_ms(s: Situation) -> int | None:
    """The time between two blows on us now. None: nothing strikes us."""
    if not s.memory.hits or not s.attackers or all(set(m.unit.statuses or ()) & _STILL for m in s.attackers):
        return None
    times = sorted({at for at, _ in s.memory.hits})
    if len(times) < 2:
        return USUAL_GAP_MS
    return (times[-1] - times[0]) // (len(times) - 1)


def awake_one(s: Situation, target: Assessed) -> Assessed:
    """Whom to cast at: while the target is frozen or asleep, the one beside us that still strikes. Seen live: seven
    casts at a frozen otter broken off in a row by the other one."""
    me = s.me.cell
    if me is None or not set(target.unit.statuses or ()) & _STILL:
        return target
    awake = [m for m in s.attackers if not set(m.unit.statuses or ()) & _STILL]
    near = [m for m in awake if square_distance(me, m.unit.cell) <= BESIDE]
    return min(near, key=lambda m: (square_distance(me, m.unit.cell), m.unit.key), default=target)


def breaks_off(s: Situation, skill: SkillState | None, gap: int | None) -> Check | None:
    """The cast would take longer than the blows leave time for. How long it takes is known from the last one."""
    if gap is None or skill is None or skill.cast_ms is None or skill.cast_ms + LATE_MS <= gap or not skill.cast_ms:
        return None
    text = f"怪在打你，每 {gap / 1000:.1f} 秒一下，詠唱 {skill.cast_ms / 1000:.1f} 秒會被打斷"
    return Check("skill", False, text)


def wall_between(s: Situation, cell: Cell) -> bool:
    """A wall of ours burns between us and that cell."""
    me = s.me.cell
    flames = {h.cell for h in s.frame.hazards or () if h.owner == events.SELF and h.skill_id in (None, FIRE_WALL)}
    return me is not None and any(at in flames for at in line(me, cell))


def stays(s: Situation, close: Sequence[Assessed]) -> str | None:
    """Why a caster does not step back from these. A shot is not broken off by a blow, a cast is: whoever steps back
    from what is quicker has it beside him again before the next spell is through."""
    if any(wall_between(s, m.unit.cell) for m in close):
        return "火牆擋在中間，不用退"
    if s.config.combat.basic_attack_fallback:
        return None
    for one in close:
        before = s.memory.stepped_from.get(one.unit.key)
        if before is not None and one.unit.class_id is not None and STEP_MS <= s.now - before <= CAUGHT_MS:
            s.memory.keeps_up.add(one.unit.class_id)
    quick = next((m for m in close if m.unit.class_id in s.memory.keeps_up), None)
    return None if quick is None else f"{quick.label}跟得上，退開也沒有用"


def wall_cell(s: Situation, target: Unit) -> tuple[Cell, Check | None]:
    """Where the wall goes against this monster, and why not, if not."""
    me, monster, heading = s.me.cell, target.cell, target.heading
    if me is None:
        return monster, Check("skill", None, "自己的位置未知")
    apart = square_distance(me, monster)
    cell = towards(me, monster, 1 if apart <= BESIDE else 2)
    coming = heading is not None and square_distance(me, heading) < apart
    if apart == 0:
        return cell, Check("skill", False, "怪和我們站在同一格")
    if not coming and apart > BESIDE:
        return cell, Check("skill", False, "怪沒有走過來，不用擋")
    felled = s.memory.felled_by.get(target.class_id or 0)
    enough = next((k for k in s.frame.skills if k.skill_id == felled), None)
    if enough is not None and (apart > BESIDE or breaks_off(s, enough, gap_ms(s)) is None):
        return cell, Check("skill", False, "一招就倒，不用擋")
    last = s.memory.last_used.get(f"skill:{FIRE_WALL}")
    if last is not None and s.now - last < SHOWS_MS:
        return cell, Check("skill", False, "剛放過火牆，還沒看到火")
    if wall_between(s, monster):
        return cell, Check("skill", False, "火牆還在中間")
    return cell, None
