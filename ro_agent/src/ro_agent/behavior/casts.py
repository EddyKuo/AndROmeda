"""Casts that must not be stood in the way of: walk out, defend or retreat, whichever there is time for (263 §9)."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat, encounter
from ro_agent.behavior.escape import get_away
from ro_agent.behavior.monsters import Assessed, outside_area
from ro_agent.behavior.movement import is_barred, on_the_way, text, walk
from ro_agent.behavior.situation import Halt, Outcome, Situation
from ro_agent.config.models import DangerCast, SkillRule
from ro_agent.engine import events
from ro_agent.engine.types import Cell, Intent, Priority
from ro_agent.rules.blasts import reach_of
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import id_of, is_any

# Our own walking speed is not in the frame: that of a character on foot without any help (inference).
STEP_MS, DIAGONAL_MS = 150, 210
# For the way to the server and back.
MARGIN_MS = 200


def react(s: Situation) -> Outcome:
    if not s.config.danger_casts:
        return None
    if s.config.encounter is not None and not encounter.is_on(s):
        s.memory.sights.landings.clear()
        return None
    found: list[tuple[int, Assessed, int]] = []
    for monster in s.monsters:
        if not monster.unit.casting or monster.unit.cast_skill is None:
            continue
        for index, rule in enumerate(s.config.danger_casts):
            if is_any(s.profile.names, "skill", rule.skills, monster.unit.cast_skill):
                ends = monster.unit.cast_ends_at_ms
                found.append((s.now if ends is None else ends, monster, index))
                break
    out: Outcome = None
    # The first to land goes first.
    for _, monster, index in sorted(found, key=lambda f: (f[0], f[1].unit.key)):
        if out is None and s.retreat is None:
            out = _react(s, monster, index, s.config.danger_casts[index])
        landing, me = _landing(s, monster), s.me.cell
        if landing is not None and me is not None and square_distance(me, landing[0]) > landing[1]:
            # Who takes it standing there may as well go on fighting there.
            s.zones.append(landing)
        if landing is not None and monster.unit.cast_ends_at_ms is not None:
            s.memory.sights.landings[monster.unit.key] = (s.me.map, landing, monster.unit.cast_ends_at_ms)
    _out_of_sight(s)
    return out


def _out_of_sight(s: Situation) -> None:
    """Some reach as far as we see: once outside, the caster is not to be seen any more, but it casts on."""
    landings, me = s.memory.sights.landings, s.me.cell
    over = {e.key for e in s.frame.events if e.type == events.DEATH or e.data.get("reason") == "died"}
    casting = {m.unit.key for m in s.monsters if m.unit.casting}
    over |= {u.key for u in s.frame.units if u.key not in casting}
    for key, (where, landing, ends) in list(landings.items()):
        if key in over or where != s.me.map or s.now >= ends:
            del landings[key]
        elif key not in casting and me is not None and square_distance(me, landing[0]) > landing[1]:
            s.zones.append(landing)


def _landing(s: Situation, monster: Assessed) -> tuple[Cell, int] | None:
    """Where it comes down and how far it reaches. None: on us, wherever we go."""
    unit = monster.unit
    reach = reach_of(unit.cast_skill or 0)
    if unit.cast_target == events.SELF:
        return None
    if unit.cast_cell is not None:
        return unit.cast_cell, reach
    aimed_at = next((u for u in s.frame.units if u.key == unit.cast_target), unit)
    return aimed_at.cell, reach


def _react(s: Situation, monster: Assessed, index: int, rule: DangerCast) -> Outcome:
    unit, me = monster.unit, s.me.cell
    label = f"閃避{s.label('skill', unit.cast_skill or 0)}"
    source = s.where("danger_casts", index)
    landing = _landing(s, monster)
    if me is None or (landing is not None and square_distance(me, landing[0]) > landing[1]):
        return None
    if s.me.casting is not False:
        s.skip(label, "自己正在詠唱，走不開", source)
        return None
    left = None if unit.cast_ends_at_ms is None else max(0, unit.cast_ends_at_ms - s.now)
    why = f"{monster.label}正在詠唱{s.label('skill', unit.cast_skill or 0)}，" + (
        "剩餘時間未知" if left is None else f"剩 {left / 1000:.1f} 秒"
    )
    if rule.response == "retreat":
        return on_the_way(s, get_away(s, "danger", why, source, fly=s.config.teleport_auto.enabled))
    way = None if landing is None or rule.response == "defend" else _way_out(s, me, *landing)
    in_time = way is not None and left is not None and way[1] + MARGIN_MS <= left
    if not in_time and rule.response != "evade":
        since = s.memory.sights.casts.get(unit.key, (None, s.now))[1]
        out, done = _defend(s, index, rule, since)
        if isinstance(out, Intent):
            return replace(out, reason=f"{why}，用技能防禦；{out.reason}")
        if out is not None or done:
            return out
    if way is None:
        s.skip(label, "鎖定自己，走不開" if landing is None else "沒有來得及走到的地方", source)
        return None
    note = "" if in_time else "，可能來不及"
    out = walk(s, way[0], Priority.DANGER, f"{label}，走到 {text(way[0])}", f"{why}{note}", source)
    return None if isinstance(out, Halt) else on_the_way(s, out)


def _way_out(s: Situation, me: Cell, centre: Cell, reach: int) -> tuple[Cell, int] | None:
    """The nearest cell outside, in one of eight directions, and how long it takes to get there."""
    ways = []
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            if (dx, dy) == (0, 0):
                continue
            for steps in range(1, 2 * reach + 2):
                cell = (me[0] + dx * steps, me[1] + dy * steps)
                if min(cell) < 0 or is_barred(s, cell) or outside_area(cell, s.profile, s.me.map) is not None:
                    break
                if square_distance(cell, centre) > reach:
                    ways.append((steps * (DIAGONAL_MS if dx and dy else STEP_MS), cell))
                    break
    if not ways:
        return None
    ways.sort()
    # The ground is not known here: after a way that led nowhere, the next one gets its turn.
    took, cell = ways[min(s.memory.patrol.shrink, len(ways) - 1)]
    return cell, took


def _defend(s: Situation, index: int, rule: DangerCast, since: int) -> tuple[Outcome, bool]:
    """The first skill that can be used now. True: one was used against this cast already, and that is enough."""
    for ref in rule.defend_skills:
        skill_id = id_of(s.profile.names, "skill", ref)
        if skill_id is not None and s.memory.last_used.get(f"skill:{skill_id}", -1) >= since:
            return None, True
    for place, ref in enumerate(rule.defend_skills):
        path = ("config", "danger_casts", index, "defend_skills", place)
        out = combat.try_rule(s, path, SkillRule(skill=ref, use_learned_max=True), Priority.DANGER)
        if out is not None:
            return out, True
    return None, False
