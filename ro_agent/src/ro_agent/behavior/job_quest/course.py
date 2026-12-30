"""A trial that is a way: from room to room along a line, with monsters to be killed, or to be left alone, on it.

What it is made of stands in the quest's file (ro_agent/job_quests, ``trial_data`` of kind ``course``; the words are
explained in tools/datagen/build_agent_jobs.py). As in the arena nobody else has a turn: the others would chase, pick
things up or fly off. Only how to strike is theirs, for they know the skills of the character.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import replace
from typing import Any, cast

from ro_agent.behavior import combat, recovery
from ro_agent.behavior.job_quest import arena, gems
from ro_agent.behavior.job_quest.floor import Floor
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import Course, QuestMemory
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import QuestStep
from ro_agent.config.models import SkillRule
from ro_agent.engine import events
from ro_agent.engine.types import NO_WAY, ActionKind, Cell, Intent, Priority, SkillState
from ro_agent.rules import needs
from ro_agent.rules.effects import SAFETY_WALL
from ro_agent.rules.geometry import skill_distance, square_distance

# One walk goes so far: the server finds a way of its own for a longer one. The next begins before this one ends.
STRIDE, EARLY = 12, 4
# How long to look round where something may still come out, and how long at a door that does not open.
SETTLE_MS, DOOR_MS = 1_500, 6_000
# Off the line by more than this many cells: carried off, or the agent was started in the middle of it.
ASTRAY = 14
OFF_CELLS = 5
MAX_DOORS = 5
# Between two fights we sit down with less than the first share of the SP, and get up with the second. Not when the time
# is nearly over.
OUT_OF_BREATH, BREATH = 10, 40
NO_TIME_MS = 30_000
# While the SP is kept for the last ones: what is above the share may be spent, and all of it with so many on us.
KEPT_PCT, TOO_MANY = 90, 4
# Sight: it shows who hides within a few cells for ten seconds.
SIGHT, SIGHT_SEC = 10, 10
# So many on us at once can take half of the HP within a second or two: drink long before the settings would.
CROWD, CROWD_PCT = 3, 85
# One of the stones that shield us, and the next: it holds two to four blows, and each that breaks stuns us. Seen live:
# with one every 1.5 seconds hardly a blow of ours got through.
SHIELD_MS = 4_000
# So long no stepping back in a room that has no space for it.
INDOORS_MS = 60_000
# And so long beside what must not see us.
BESIDE_MS = 5_000
NOT_OURS = "這一關不能打"
# EFST_BODYSTATE_FREEZING.
FROZEN = 876
FIRE_WALL, ICE_WALL, FROST_NOVA, FROST_CELLS = 18, 87, 88, 3
# Behind the ice: whom a spell reaches, how soon we look for those who do not come, and how soon the wall is mended.
REACH, LURE_MS, WALL_MS, FIRE_MS, NOVA_MS = 9, 8_000, 700, 15_000, 3_000
# Ice of level L has 200 + 200 L HP and loses 50 a second. No spell of ours takes longer to cast than LONG_CAST_MS.
MELT_MS, MELT_AHEAD_MS, LONG_CAST_MS, AT_THE_ICE = 4_000, 5_000, 4_500, 5
# So long after one Safety Wall no other is begun. One that is through within QUICK_MS gets in between two blows; from
# level QUICK_WALL on it is.
SHELTER_MS, QUICK_MS, QUICK_WALL = 900, 300, 9
# After the last step into the corner, until the server has us there too.
REST_MS = 400
# A cell of the outer ring that stayed bare is one the spell does not get to. Seen live: eleven tries in 22 seconds.
RING_MS = 5_000
# Whoever cannot come to us stands where he is. Seen live: the last three stood eight cells off, beyond our spells, and
# she renewed the ice until the time was up. So against many, and only while one of them is near enough for a spell.
RING_FROM, RING_REACH = 4, 6
# So few are fought in the open, as long as we have that much HP.
FEW, FEW_PCT = 2, 60
# Who needs a corner is a mage, whom two blows kill.
NOOK_PCT = 85


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial = s.me.cell, step.trial
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    drink = recovery.use_recovery_item(s)
    if drink is None and len(s.on_us) >= CROWD:
        drink = recovery.fill_up(s, CROWD_PCT, 0)
    if isinstance(drink, Intent):
        return drink
    if (heal := recovery.heal_in_a_trial(s)) is not None:
        return heal
    for room in trial.get("waits", ()):
        if s.me.map == room.get("map", trial["map"]) and within(tuple(room["box"]), me):
            q.course = Course()
            return arena.wait(s, q, name, room, me)
    if s.me.sitting and not q.course.breathing:
        return arena.stand_up(s, name)
    for number, room in enumerate(trial["rooms"]):
        if s.me.map == trial["map"] and within(tuple(room["box"]), me):
            return _go_through(s, q, f"{name}：試煉第 {number + 1} 關", number, room, me, bool(trial.get("waits")))
    return Halt("quest_stuck", f"{name}：在試煉場裡，但不在任何一關（{me[0]}, {me[1]}）")


def _go_through(
    s: Situation, q: QuestMemory, label: str, number: int, room: Mapping[str, Any], me: Cell, queued: bool
) -> Outcome:
    c, legs = q.course, room["legs"]
    if c.room != number:
        # Seen in the waiting room again without having passed: that is a failure (arena.wait).
        q.arena.inside, q.arena.asked_ms = queued, None
        c = q.course = Course(room=number, entered_ms=s.now, leg=_nearest(legs, me, room))
    elif c.last is not None and square_distance(me, c.last) > ASTRAY:
        # Taken back to the start, or a lap is full.
        c.leg, c.doors = _nearest(legs, me, room), 0
        c.there_ms = None
    c.last = me
    if room.get("saves"):
        arena.saved_here(s)
    leg = legs[min(c.leg, len(legs) - 1)]
    if limit := room.get("limit_ms"):
        label += f"，剩 {max(0, limit - (s.now - c.entered_ms)) // 1000} 秒"
    if saving := _saves_sp(s, c, room):
        label += "，留 SP 給最後一波"
    out = breathe(s, c, room, label)
    if (
        out is None
        and (room.get("save_ms") or room.get("buffs"))
        and not s.on_us
        and isinstance(buff := combat.buffs(s), Intent)
    ):
        out = buff
    if out is None:
        out = _drink_mana(s, room, label) or _shield(s, c, room, label)
    if out is None:
        out = fight(s, c, room, leg, label)
    if out is None:
        out = _uncover(s, c, label)
    if out is not None:
        return out
    if saving and square_distance(me, (room["start"][0], room["start"][1])) <= leg["near"]:
        return Hold(f"{label}，在中間等")
    goal = (leg["to"][0], leg["to"][1])
    if square_distance(me, goal) > leg["near"]:
        c.there_ms = None
        # The first leg of another round begins where the last one ended, and not where we were let in.
        start = _start(legs, c.leg, room) if c.leg or not c.rounds else (legs[-1]["to"][0], legs[-1]["to"][1])
        return _walk(s, start, goal, me, label)
    c.there_ms = s.now if c.there_ms is None else c.there_ms
    stay = leg.get("hold_ms", 0) or (SETTLE_MS if leg["clear"] else 0)
    if s.now - c.there_ms < stay:
        return Hold(f"{label}，等 {(stay - (s.now - c.there_ms)) // 1000 + 1} 秒")
    if c.leg + 1 < len(legs) or room.get("round"):
        c.leg, c.there_ms = (c.leg + 1) % len(legs), None
        c.rounds += not c.leg
        return _go_through(s, q, label.partition("，")[0], number, room, me, queued)
    return _at_the_door(s, c, legs, room, me, label)


def _at_the_door(
    s: Situation, c: Course, legs: Sequence[Mapping[str, Any]], room: Mapping[str, Any], me: Cell, label: str
) -> Outcome:
    """The end of the way, where one is carried on by itself. If not: off it and on again, for it works by a step."""
    assert c.there_ms is not None
    if s.now - c.there_ms < DOOR_MS + legs[-1].get("hold_ms", 0):
        return Hold(f"{label}，等出口反應")
    c.doors += 1
    if c.doors > MAX_DOORS and s.now - c.entered_ms >= room.get("limit_ms", 0):
        # Before that the time will be up, and we are taken back to try again.
        c.doors = 0
        return Halt("quest_failed", f"{label}：走到出口 {MAX_DOORS} 次都沒有反應")
    c.there_ms = None
    back, goal = _start(legs, len(legs) - 1, room), legs[-1]["to"]
    c.leg = max(0, len(legs) - 2)
    return arena.go(s, _along(goal, back, OFF_CELLS), label, "出口沒有反應，退開再走一次")


# --- fighting ------------------------------------------------------------------------------------


def fight(s: Situation, c: Course, room: Mapping[str, Any], leg: Mapping[str, Any], label: str) -> Outcome:
    """None: there is nothing to fight on this leg, so on with the way."""
    gems.watch(s, c)
    clear = leg["clear"]
    wanted = {"all"} if clear == "all" else set(clear or ())
    prey = [m for m in s.monsters if m.unit.hp != 0 and (clear == "all" or m.unit.class_id in wanted)]
    if near := leg.get("guard"):
        # Too many of them: we hold a corner, where few can come at us, and leave alone whoever does not.
        spot = (leg["to"][0], leg["to"][1])
        prey = [m for m in prey if m.unit.cell and square_distance(m.unit.cell, spot) <= near]
    if saving := _saves_sp(s, c, room):
        # They are taken away before the last ones come: only whoever is at us.
        prey = [m for m in prey if m.unit.key in s.on_us]
    keep_in_mind(s, c, room.get("hides", ()))
    if not prey:
        if s.me.attack_target is None or s.waiting(ActionKind.STOP_ATTACK):
            return None
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "這裡不打怪", None)
    if s.waiting(ActionKind.EQUIP_AMMO):
        return Hold(f"{label}，裝上彈藥")
    if isinstance(arrows := combat.ammo(s), Intent):
        return arrows
    # The settings are about hunting grounds. Here all of these are to be fought, and at once.
    ours = [replace(m, forbidden=None, passed_over=None, leave_alone=None, soon=False) for m in prey]
    keys = {m.unit.key for m in ours}
    # The others are not to be hit by a spell on the ground either.
    s.monsters = [
        next(o for o in ours if o.unit.key == m.unit.key)
        if m.unit.key in keys
        else replace(m, leave_alone=m.leave_alone or NOT_OURS)
        for m in s.monsters
    ]
    wall = next((k for k in s.frame.skills if k.skill_id == ICE_WALL and k.level > 0), None)
    nook = room.get("nook")
    if nook and isinstance(drink := recovery.fill_up(s, NOOK_PCT, arena.SPARE_POTIONS), Intent):
        # Seen live: 3,082 at one blow, with 3,017 left.
        return drink
    # The last ones are dead sooner without the walls, and each wave has its time.
    few = len(ours) <= FEW and (s.me.hp or 0) * 100 >= FEW_PCT * (s.me.max_hp or 0)
    if wall and nook and not c.shut_out and not few and any(m.unit.class_id in nook["from"] for m in ours):
        # To fly off would only end elsewhere in the same room, outside of our own ice.
        s.memory.quest.beside_ms = s.now
        if (out := _behind_ice(s, c, room, ours, wall, label)) is not None:
            return out
    if few and nook and s.me.cell and not (s.me.casting or s.waiting(*CASTS)) and _struck(s.me.cell, ours):
        # Seen live: two of them broke every spell, one after the other, until she was dead.
        # Who has a quick spell kills them meanwhile, and would only thaw them.
        if (out := _shelter(s, c, ours, label)) is not None:
            return out
        if not s.sheltered and not _is_quick(s, room) and (out := _freeze(s, c, label)) is not None:
            return out
    hasty = _is_quick(s, room) and not s.sheltered and s.me.cell is not None and _struck(s.me.cell, ours)
    if not hasty and (out := gems.cast(s, c, room, ours, label)) is not None:
        return out
    if (out := _from_afar(s, c, room, ours, label)) is not None:
        return out
    # Behind a wall is none to stay with.
    now = next((m for m in ours if m.unit.key == c.target and m.distance != NO_WAY), None)
    if now is None:
        now = min(ours, key=lambda m: (m.distance == NO_WAY, m.unit.key not in s.on_us, _far(m.distance), m.unit.key))
        c.target = now.unit.key
    s.target = now
    if s.waiting(*CASTS):
        # A blow would take its place while we are still walking up for it.
        return Hold(f"{label}，等技能放完")
    skills = not saving or len(s.on_us) >= TOO_MANY or _sp_pct(s) >= KEPT_PCT
    out = combat.fight(s, _wishes(s, room, now), skills)
    if _leaves(out, room):
        s.memory.suspend("kite", s.now + INDOORS_MS, "後面就是牆，留在原地打")
        out = combat.fight(s, _wishes(s, room, now), skills)
    elif _is_seen(s, out, room):
        s.memory.suspend("kite", s.now + BESIDE_MS, "旁邊有監視的東西，留在原地打")
        out = combat.fight(s, _wishes(s, room, now), skills)
        if _is_seen(s, out, room):
            # He has to come to us.
            c.target = s.memory.approach = None
            return Hold(f"{label}，等怪物靠近")
    ice = _icy(nook) if nook else set()
    if isinstance(out, Intent) and out.kind is ActionKind.MOVE_TO and any(h.cell in ice for h in s.frame.hazards or ()):
        # Seen live: refused behind our own ice, the stone was left alone for good; and again after four seconds of
        # waiting here, for whoever does not move for so long is said to have no way.
        s.memory.approach = None
        return Hold(f"{label}，等冰牆化掉")
    if out is None:
        # Not to be reached right now: another one, next time.
        c.target = s.memory.approach = None
        return Hold(f"{label}，等怪物靠近")
    return replace(out, reason=f"{label}，{out.reason}") if isinstance(out, Hold) else out


def _behind_ice(
    s: Situation, c: Course, room: Mapping[str, Any], prey: list[Assessed], wall: SkillState, label: str
) -> Outcome:
    """Too many for us in the open, and all but a few strike only who stands beside them. So into a corner with one way
    in, that way shut with Ice Wall, and the spells go over it: it stops feet, not magic."""
    nook, me = room["nook"], s.me.cell
    assert me is not None
    if s.me.casting or s.waiting(*CASTS):
        return Hold(f"{label}，等技能放完")
    corner, ice = (nook["to"][0], nook["to"][1]), (nook["ice"][0], nook["ice"][1])
    standing = {h.cell for h in s.frame.hazards or ()}
    gaps = [cell for cell in nook["cells"] if (cell[0], cell[1]) not in standing]
    near = [m for m in prey if square_distance(me, m.unit.cell) <= REACH]
    if near:
        c.apart_ms = None
    elif c.apart_ms is None or _icy(nook) & standing:
        # As long as the ice stands nobody comes in, and we do not get out.
        c.apart_ms = s.now
    if c.apart_ms is not None and s.now - c.apart_ms > LURE_MS:
        # Nobody finds the way to us: out, until they have seen us.
        now = s.target = min(prey, key=lambda m: (_far(m.distance), m.unit.key))
        out = combat.fight(s, _wishes(s, room, now))
        return replace(out, reason=f"{label}，{out.reason}") if isinstance(out, Hold) else out
    if me != corner:
        c.rest_ms = None
        if s.waiting(ActionKind.MOVE_TO) or (s.me.moving and c.to == corner):
            return Hold(f"{label}，退到角落")
        if c.to == corner and _struck(me, near):
            # Seen live: their blows stopped her one cell short of it, three times, until she was dead.
            if (out := _freeze(s, c, label)) is not None:
                return out
        c.to = corner
        way = arena.go(s, corner, label, "怪太多，退到角落用冰牆擋住")
        c.shut_out = isinstance(way, Halt)
        return None if c.shut_out else way
    s.memory.suspend("kite", s.now + INDOORS_MS, "這一關要站在角落打")
    c.rest_ms = s.now if c.rest_ms is None else c.rest_ms
    if s.now - c.rest_ms < REST_MS:
        # Seen live: cast on the last step the wall stood lengthwise, for it turns as the server sees us to it.
        return Hold(f"{label}，在角落站好")
    if FROZEN in (s.me.statuses or ()):
        # Seen live: refused without a word, and the answer was waited for two seconds, one of them after the thaw.
        return Hold(f"{label}，被冰住了")
    ready = (s.me.global_ready_at_ms or 0) <= s.now
    c.met |= {m.unit.key for m in prey}
    away = [square_distance(me, m.unit.cell) for m in near]
    later = len(c.met) > room.get("wave", 0)
    if later and len(near) >= RING_FROM and ready and not gaps and FROST_CELLS < min(away) <= RING_REACH:
        # A second ring, further out than any of them strikes. Seen live: a Naga dispelled the inner one five seconds
        # after it stood, and she was dead twelve seconds later. Only while nobody is within it, and not for the first
        # wave: each wall takes 0.8 seconds, and shut in with us they were safe from the fire and the rubies (dead too).
        for wall_no, ring in enumerate(nook.get("ring") or ()):
            missing = [cell for x, y in ring["cells"] if (cell := (x, y)) not in standing]
            if missing and s.now - c.rings.get(wall_no, -RING_MS) >= RING_MS:
                c.rings[wall_no] = s.now
                x, y = spot if (spot := (ring["at"][0], ring["at"][1])) not in standing else missing[0]
                args = {"skill_id": ICE_WALL, "level": wall.level, "x": x, "y": y}
                cost = {"sp": wall.sp_cost or 0}
                return s.intent(ActionKind.CAST_GROUND, args, Priority.COMBAT, label, "在外圈再放一道冰牆", None, cost)
    if gaps and near and ready and (c.wall_ms is None or s.now - c.wall_ms > WALL_MS):
        c.wall_ms = s.now
        if len(gaps) == len(nook["cells"]) or c.ice_ms is None:
            # Mended in one place the rest is as old as it was.
            c.ice_ms = s.now
        # Nothing comes of it on a cell where ice stands.
        x, y = ice if ice not in standing else gaps[0]
        args = {"skill_id": ICE_WALL, "level": wall.level, "x": x, "y": y}
        why = "擋住唯一的入口"
        return s.intent(ActionKind.CAST_GROUND, args, Priority.COMBAT, label, why, None, {"sp": wall.sp_cost or 0})
    if (out := _shelter(s, c, near, label)) is not None:
        return out
    if not near:
        return Hold(f"{label}，等牠們過來")
    # Those that still reach us break every longer spell. Shut in with us, when they were too fast, or just before the
    # ice melts: frozen. Over the ice: a wall of fire throws them back as often as they come; who comes through it is
    # frozen too.
    awake = [m for m in near if FROZEN not in (m.unit.statuses or ())]
    at_us = [m for m in awake if square_distance(me, m.unit.cell) <= FROST_CELLS]
    stands_ms = MELT_MS * (wall.level + 1) - (s.now - c.ice_ms) if c.ice_ms is not None else MELT_AHEAD_MS
    melting = stands_ms < MELT_AHEAD_MS
    shut_in = any(m.unit.attacking_us and square_distance(me, m.unit.cell) <= 1 for m in at_us)
    if at_us and not s.sheltered and (melting or shut_in) and (out := _freeze(s, c, label)) is not None:
        return out
    fire = next((k for k in s.frame.skills if k.skill_id == FIRE_WALL and k.level > 0), None)
    for cell in standing:
        c.fires.pop(cell, None)
    close = any(square_distance(me, m.unit.cell) <= AT_THE_ICE for m in near)
    for x, y in nook["fire"] if fire and ready and close else ():
        # One that never stood was refused, and each try costs the time of a spell.
        if (x, y) not in standing and s.now - c.fires.get((x, y), -FIRE_MS) >= FIRE_MS:
            c.fires[x, y] = s.now
            args = {"skill_id": FIRE_WALL, "level": fire.level, "x": x, "y": y} if fire else {}
            why = "把隔著冰牆也打得到我們的怪推開"
            cost = {"sp": (fire.sp_cost if fire else 0) or 0}
            return s.intent(ActionKind.CAST_GROUND, args, Priority.COMBAT, label, why, None, cost)
    # With a quick spell the blows matter less than the time: seen live, Frost Nova every three seconds held one Naga
    # of two, and after 100 seconds of it and of walls that were broken off six of the eight still stood.
    patient = not s.sheltered and not _is_quick(s, room)
    if patient and any(m.unit.attacking_us for m in at_us) and (out := _freeze(s, c, label)) is not None:
        return out
    if patient and abs(stands_ms) < LONG_CAST_MS and close:
        # Seen live: the ice melted in the middle of a long spell, and they were in before the next wall stood.
        return Hold(f"{label}，冰牆快化了，等著再放一道")
    if (patient or s.sheltered or not _struck(me, near)) and (out := gems.cast(s, c, room, prey, label)) is not None:
        return out
    now = min(near, key=lambda m: (m.unit.key != c.target, _far(m.distance), m.unit.key))
    if _is_quick(s, room):
        # It hits all around, and is not worth a word at one behind the corner.
        now = max((m for m in near if m.unit.in_sight_line is not False), key=lambda m: _beside(m, near), default=now)
    s.target = now
    c.target = now.unit.key
    out = _alone(s, room, now) or combat.attack_rules(s, _wishes(s, room, now))
    return out if isinstance(out, Intent | Hold) else Hold(f"{label}，{out.reason if out else '等技能可以再放'}")


def _shelter(s: Situation, c: Course, near: Sequence[Assessed], label: str) -> Outcome:
    """Safety Wall under our feet: all of them strike from near, so what we cast gets through until it has taken its
    blows. None: not learned, no stone for it left, or it takes too long. Seen live: at level 7 it takes 0.6 seconds,
    two Nagas strike every 0.86, and 61 walls of 76 were broken off; at 10 it takes 0.15, and all of 13 stood."""
    known, me = s.learned(SAFETY_WALL), s.me.cell
    if known is None or me is None or s.sheltered:
        return None
    if any(count(s.frame.bag, item) < amount for item, amount in needs.items_at(SAFETY_WALL, known.level)):
        return None
    # The time is told only once it has been cast.
    quick = known.level >= QUICK_WALL if known.cast_ms is None else known.cast_ms <= QUICK_MS
    if _struck(me, near) and not quick:
        return None
    if c.shelter_ms is not None and s.now - c.shelter_ms < SHELTER_MS:
        return None
    out = combat.try_rule(s, ("config", "attack_skills"), SkillRule(skill=SAFETY_WALL), Priority.COMBAT)
    if out is None:
        return None
    c.shelter_ms = s.now
    return replace(out, label=f"{label}：{out.label}", reason="站進去，法術才放得完")


def _icy(nook: Mapping[str, Any]) -> set[Cell]:
    """Where our own ice shuts us in."""
    return {(x, y) for wall in (nook, *(nook.get("ring") or ())) for x, y in wall["cells"]}


def _beside(m: Assessed, near: Sequence[Assessed]) -> int:
    return sum(square_distance(m.unit.cell, other.unit.cell) <= 1 for other in near)


def _struck(me: Cell, prey: Sequence[Assessed]) -> bool:
    """By somebody whom Frost Nova would hold."""
    return any(
        m.unit.attacking_us
        and FROZEN not in (m.unit.statuses or ())
        and square_distance(me, m.unit.cell) <= FROST_CELLS
        for m in prey
    )


def _freeze(s: Situation, c: Course, label: str) -> Outcome:
    nova = next((k for k in s.frame.skills if k.skill_id == FROST_NOVA and k.level > 0), None)
    if (
        nova is None
        or (s.me.global_ready_at_ms or 0) > s.now
        or (c.nova_ms is not None and s.now - c.nova_ms < NOVA_MS)
    ):
        return None
    c.nova_ms = s.now
    # As long as they are frozen nobody breaks the walls of fire that were broken before.
    c.fires.clear()
    args = {"skill_id": FROST_NOVA, "level": nova.level, "target": "self"}
    why = "有怪打得到我們，先冰住"
    return s.intent(ActionKind.CAST_UNIT, args, Priority.COMBAT, label, why, None, {"sp": nova.sp_cost or 0})


def _leaves(out: Outcome, room: Mapping[str, Any]) -> bool:
    """A step back from the monsters would end behind the wall."""
    if not isinstance(out, Intent) or out.kind is not ActionKind.MOVE_TO:
        return False
    return not within(tuple(room["box"]), (cast(int, out.args["x"]), cast(int, out.args["y"])))


def _is_seen(s: Situation, out: Outcome, room: Mapping[str, Any]) -> bool:
    """A walk that leads into ``shuns``: watchtowers and the like, that do something to whoever comes near. Seen live: a
    step back from six soldiers called six more, and so did the next one."""
    me = s.me.cell
    if me is None or not isinstance(out, Intent) or out.kind is not ActionKind.MOVE_TO:
        return False
    # Who stands in one of them has been seen already.
    shuns = [tuple(area) for area in room.get("shuns", ()) if not within(tuple(area), me)]
    if not shuns:
        return False
    way, (x, y) = [me], (cast(int, out.args["x"]), cast(int, out.args["y"]))
    while way[-1] != (x, y):
        a, b = way[-1]
        way.append((a + (x > a) - (x < a), b + (y > b) - (y < b)))
    return any(within(cast(Any, area), cell) for area in shuns for cell in way)


def _is_quick(s: Situation, room: Mapping[str, Any]) -> bool:
    return any(wish.get("alone") and s.learned(wish["skill"]) for wish in room.get("prefer", ()))


def _alone(s: Situation, room: Mapping[str, Any], target: Assessed) -> Outcome:
    """One spell again and again, with nothing in between: it is ready before any other would be through. None: none
    like that, or not learned."""
    if not _is_quick(s, room):
        return None
    for wish in _wishes(s, room, target):
        out = combat.try_rule(s, ("config", "attack_skills"), wish, Priority.COMBAT, target=target)
        if out is not None:
            return out
    return Hold("等技能可以再放")


def _wishes(s: Situation, room: Mapping[str, Any], target: Assessed) -> list[SkillRule]:
    """What the file would have us cast on this one, of what has been learned."""
    learned = {k.skill_id: k.level for k in s.frame.skills if k.level > 0}
    ours = room.get("prefer", ())
    if alone := [wish for wish in ours if wish.get("alone") and wish["skill"] in learned]:
        ours = alone
    return [
        SkillRule(
            skill=wish["skill"],
            level=min(wish.get("level", learned[wish["skill"]]), learned[wish["skill"]]),
            min_safe_hits=wish.get("hits"),
        )
        for wish in ours
        if wish["skill"] in learned and target.unit.class_id in wish.get("against", (target.unit.class_id,))
    ]


def _from_afar(s: Situation, c: Course, room: Mapping[str, Any], prey: list[Assessed], label: str) -> Outcome:
    """Some never move, and reach as far as they do. Whoever casts or shoots stands where none of them reaches, and
    strikes the one that can be hit from there. None: nothing of the kind here, or no such place."""
    far, me = room.get("far"), s.me.cell
    rooted = [m for m in prey if far and m.unit.class_id in far["from"]]
    if not far or not rooted or me is None or s.hand_to_hand or s.by_hand:
        return None
    if s.waiting(ActionKind.MOVE_TO, ActionKind.STOP_ATTACK) or s.me.moving or s.me.casting:
        return Hold(f"{label}，站到牠們打不到的地方")
    floor, cells, reach = Floor.of(room["floor"]), far["cells"], s.config.combat.max_distance
    ways = []
    for m in rooted:
        cell = m.unit.cell

        def fits(at: Cell, goal: Cell = cell) -> bool:
            return (
                skill_distance(at, goal) <= reach
                and square_distance(at, goal) <= reach
                and all(square_distance(at, other.unit.cell) >= cells for other in rooted)
                and floor.sees(at, goal)
            )

        if (way := floor.way(me, fits)) is not None:
            ways.append((len(way), m.unit.key != c.target, _far(m.distance), m.unit.key, way, m))
    if not ways:
        return None
    *_, way, now = min(ways, key=lambda found: found[:4])
    if way:
        return arena.go(s, way[0], label, f"離{now.label} {cells} 格再打")
    c.target, s.target = now.unit.key, now
    return combat.attack_rules(s, _wishes(s, room, now)) or Hold(f"{label}，等技能可以再放")


def keep_in_mind(s: Situation, c: Course, classes: Sequence[int]) -> None:
    """Who may hide, and has not been seen to die."""
    c.hiders |= {m.unit.key for m in s.monsters if m.unit.class_id in classes and m.unit.hp != 0}
    if c.hiders:
        c.hiders -= {unit.key for unit in s.frame.units if not unit.alive}
        c.hiders -= {
            event.key or ""
            for event in s.frame.events
            if event.type == events.DEATH or event.data.get("reason") == "died"
        }


def _uncover(s: Situation, c: Course, label: str) -> Outcome:
    """One of them has gone out of sight and nothing else is here: show it, and go round with the light on."""
    if not c.hiders or s.me.casting:
        return None
    rule = SkillRule(skill=SIGHT, cooldown_sec=SIGHT_SEC)
    out = combat.try_rule(s, ("config", "attack_skills"), rule, Priority.COMBAT)
    return None if out is None else replace(out, reason=f"{label}，照出躲起來的怪")


def _saves_sp(s: Situation, c: Course, room: Mapping[str, Any]) -> bool:
    return s.now - c.entered_ms < cast(int, room.get("save_ms", 0))


def _sp_pct(s: Situation) -> int:
    return 100 if s.me.sp is None or not s.me.max_sp else s.me.sp * 100 // s.me.max_sp


def _shield(s: Situation, c: Course, room: Mapping[str, Any], label: str) -> Outcome:
    """What the quest has given against the blows. Not at once: at full HP it is waste."""
    wish = room.get("shields")
    if not wish or not any(m.unit.key in s.on_us and m.unit.class_id in wish["against"] for m in s.monsters):
        return None
    if (s.me.hp or 0) * 100 >= wish["below"] * (s.me.max_hp or 0):
        return None
    if c.shield_ms is not None and s.now - c.shield_ms < SHIELD_MS:
        return None
    if (out := _consume(s, wish["item"], label, "擋住接下來幾下")) is not None:
        c.shield_ms = s.now
    return out


def _drink_mana(s: Situation, room: Mapping[str, Any], label: str) -> Outcome:
    wish = room.get("mana")
    if not wish or s.me.sp is None or s.me.sp >= wish["below"]:
        return None
    return _consume(s, wish["item"], label, f"SP 剩 {s.me.sp:,}")


def _consume(s: Situation, item_id: int, label: str, why: str) -> Outcome:
    item = next((item for item in s.frame.bag if item.item_id == item_id and item.amount > 0), None)
    if item is None or s.me.casting or s.waiting(ActionKind.USE_ITEM):
        return None
    if item.ready_at_ms is not None and item.ready_at_ms > s.now:
        return None
    return s.use(item, label, f"{why}，用掉 1 個，剩 {item.amount - 1:,} 個", None)


def breathe(s: Situation, c: Course, room: Mapping[str, Any], label: str) -> Outcome:
    """Who fights with magic only and has no SP left can but wait. Sitting it comes back twice as fast."""
    sp, most = s.me.sp, s.me.max_sp
    limit = room.get("limit_ms")
    late = limit is not None and s.now - c.entered_ms > limit - NO_TIME_MS
    saving = _saves_sp(s, c, room)
    if not (s.needs_sp or saving) or sp is None or not most or late or s.on_us or recovery.why_not_rest(s) is not None:
        c.breathing = False
    else:
        c.breathing = sp * 100 < (100 if saving else BREATH if c.breathing else OUT_OF_BREATH) * most
    if not c.breathing:
        return arena.stand_up(s, label) if s.me.sitting else None
    if s.waiting(ActionKind.SET_SITTING) or s.me.sitting or s.me.casting:
        return Hold(f"{label}，SP {sp:,} / {most:,}，坐下等 SP")
    if s.waiting(ActionKind.MOVE_TO) or s.me.moving:
        return Hold(f"{label}，走動中")
    text = f"SP {sp:,} / {most:,}，沒有怪在打我們"
    return s.intent(ActionKind.SET_SITTING, {"sitting": True}, Priority.RECOVERY, label, text, None)


def _far(distance: int | None) -> int:
    return 1 << 20 if distance is None else distance


# --- walking -------------------------------------------------------------------------------------


def _walk(s: Situation, start: Cell, goal: Cell, me: Cell, label: str) -> Outcome:
    """Along the line, not straight to its end: beside it may be a trap, or what comes out when it is trodden on."""
    if s.waiting(ActionKind.STOP_ATTACK, ActionKind.ATTACK):
        return Hold(f"{label}，走動中")
    to = _next_cell(start, goal, me)
    c = s.memory.quest.course
    going, far = s.waiting(ActionKind.MOVE_TO) is not None, c.to is None or square_distance(me, c.to) > EARLY
    if (going and (far or to == c.to)) or (s.me.moving and c.to is not None and far):
        return Hold(f"{label}，走動中")
    c.to = to
    return arena.go(s, to, label, f"沿路線走到 ({goal[0]}, {goal[1]})")


def _next_cell(start: Cell, goal: Cell, me: Cell) -> Cell:
    """STRIDE cells further on than the cell of the line that is nearest to us; first back to the line."""
    length = square_distance(start, goal)
    if not length:
        return goal
    line = [_along(start, goal, at) for at in range(length + 1)]
    at = min(range(len(line)), key=lambda i: (square_distance(line[i], me), -i))
    apart = square_distance(line[at], me)
    return line[at] if apart > 2 else line[min(length, at + STRIDE)]


def _along(start: Sequence[int], goal: Sequence[int], cells: int) -> Cell:
    length = max(1, abs(goal[0] - start[0]), abs(goal[1] - start[1]))
    part = min(1.0, cells / length)
    return round(start[0] + (goal[0] - start[0]) * part), round(start[1] + (goal[1] - start[1]) * part)


def _start(legs: Sequence[Mapping[str, Any]], at: int, room: Mapping[str, Any]) -> Cell:
    x, y = legs[at - 1]["to"] if at else room["start"]
    return x, y


def _nearest(legs: Sequence[Mapping[str, Any]], me: Cell, room: Mapping[str, Any]) -> int:
    """The leg whose line we stand on."""
    if square_distance(me, _start(legs, 0, room)) <= 2:
        return 0

    def apart(at: int) -> int:
        a, b = _start(legs, at, room), legs[at]["to"]
        return min(square_distance(_along(a, b, i), me) for i in range(square_distance(a, (b[0], b[1])) + 1))

    return min(range(len(legs)), key=lambda at: (apart(at), at))
