"""A trial that is a list of things to do in one place, one after the other: use a scroll that calls a helper, go
somewhere, kill one certain monster, send the helper away, speak to somebody, or walk into something that speaks up.

What they are stands in the quest's file (ro_agent/job_quests, ``trial_data`` of kind ``errand``; the words are
explained in tools/datagen/build_agent_jobs.py). As in the arena nobody else has a turn, so everything that is not named
is run past. Where we are is remembered; after a restart the bag tells it (``begun``), or the time runs out and we begin
anew.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import replace
from typing import Any

from ro_agent.behavior import combat, recovery
from ro_agent.behavior.job_quest import arena, course, dialog
from ro_agent.behavior.job_quest.state import Course, QuestMemory
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import QuestStep
from ro_agent.config.models import SkillRule
from ro_agent.engine.types import NO_WAY, ActionKind, Intent, Priority, Unit, UnitKind
from ro_agent.rules.geometry import square_distance

# So near to the start we have just been let in.
START_CELLS = 8
# So many potions are left for the fight itself when nobody is on us yet.
SPARE = 10
MAX_REFUSALS = 3
# A helper shows within this time after the scroll that calls it.
COMES_MS = 6_000
# As long as they are further off than this there is time for the buffs that ran out on the way.
BUFF_CELLS = 5
# EFST_HEALTHSTATE_CURSE, and the skills of an acolyte. Below this share of her HP the helper is healed.
CURSE, HEAL, BLESSING, HURT_PCT = 884, 28, 34, 70
# A window opens beside somebody within this many cells.
TALK_CELLS = 3
# Set down by a talk: so near to where it takes us.
CARRIED_CELLS = 3
# What speaks up when it is trodden on does so within this time. Then off it and on again.
SPEAKS_MS, OFF_CELLS = 4_000, 4
# Cloaking and EFST_CLOAKING. Out in the open one can walk from this level on.
CLOAKING, CLOAKED, IN_THE_OPEN = 135, 5, 3
# There is room to step back from what is fought.
ANYWHERE = (0, 0, 511, 511)


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    me, trial, c = s.me.cell, step.trial, q.course
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    acts: Sequence[Mapping[str, Any]] = trial["acts"]
    began = square_distance(me, (trial["start"][0], trial["start"][1])) <= START_CELLS
    if c.room or (c.leg < 0 and began):
        c = q.course = Course(room=0, entered_ms=s.now, leg=0 if began else _begun(s, acts))
    label = f"{name}：試煉"
    if limit := trial.get("limit_ms"):
        label += f"，剩 {max(0, limit - (s.now - c.entered_ms)) // 1000} 秒"
    if c.leg < 0:
        return Hold(f"{label}，不知道做到哪裡，等時間到再重新開始")
    drink = recovery.use_recovery_item(s)
    if drink is None and len(s.on_us) >= course.CROWD:
        drink = recovery.fill_up(s, course.CROWD_PCT, 0)
    if drink is None and not s.on_us:
        # Seen live: begun with 5,500 of 8,500 HP, and the priest's first blows took all of that.
        drink = recovery.fill_up(s, course.CROWD_PCT, SPARE)
    if isinstance(drink, Intent):
        return drink
    if (heal := recovery.heal_in_a_trial(s)) is not None:
        return heal
    if s.me.sitting:
        return arena.stand_up(s, name)
    while c.leg < len(acts) and _done(s, c, acts[c.leg], trial["map"]):
        c.leg, c.there_ms, c.target, c.hiders = c.leg + 1, None, None, set()
        s.memory.town.failures.clear()
    if c.leg >= len(acts):
        return Hold(f"{label}，等結果")
    if (out := _look_after(s)) is not None:
        return out
    act = acts[c.leg]
    label += f"，{act['text']}"
    # Whoever does not see the hidden loses us as soon as we are, and need not be fought.
    unseen = act.get("cloaked", False) and _can_cloak(s)
    if not act.get("last") and (guards := _on_us(s, trial["sees"] if unseen else trial.get("guards", ()))):
        return _fight(s, c, guards, f"{label}：先打倒追上來的")
    if unseen and (out := _cloak(s, label)) is not None:
        return out
    if "kill" in act:
        return _kill(s, c, act, trial["map"], label)
    if s.me.attack_target is not None and not s.waiting(ActionKind.STOP_ATTACK):
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "已經打完", None)
    if "use" in act:
        return _use(s, c, act["use"], label)
    if "dismiss" in act:
        return _dismiss(s, label)
    place = Place(trial["map"], (act["to"][0], act["to"][1]))
    if act.get("treads"):
        return _tread(s, c, act, place, label)
    if "gives" in act or act.get("speaks"):
        npc = travel.to_npc(s, place, label, None)
        return dialog.begin(s, q, npc, step, label) if isinstance(npc, Unit) else npc
    return travel.go(s, place, act["near"], label, "走過去", None) or Hold(f"{label}，等反應")


def _can_cloak(s: Situation) -> bool:
    return any(k.skill_id == CLOAKING and k.level >= IN_THE_OPEN for k in s.frame.skills)


def _cloak(s: Situation, label: str) -> Outcome:
    """None: nobody sees us, or it cannot be cast now, so on as we are. Cast once more it would end."""
    if CLOAKED in (s.me.statuses or ()):
        return None
    if s.me.casting or s.waiting(*CASTS):
        return Hold(f"{label}：等技能放完")
    if s.waiting(ActionKind.NAVIGATE) and not s.waiting(ActionKind.CANCEL_NAVIGATION):
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", label, None)
    out = combat.attempt(s, ("config", "buffs"), SkillRule(skill=CLOAKING, cooldown_sec=2), Priority.SUPPORT)
    return replace(out, reason=f"{label}：守衛看不到隱身的人") if isinstance(out, Intent) else None


def _look_after(s: Situation) -> Outcome:
    """Nobody else has a turn, and without the helper all begins anew. Under a curse we crept along at a quarter of the
    speed, and those behind us beat her to death; Blessing takes it off."""
    if s.me.casting or s.waiting(*CASTS):
        return None
    path = ("config", "buffs")
    if CURSE in (s.me.statuses or ()):
        out = combat.attempt(s, path, SkillRule(skill=BLESSING, cooldown_sec=2), Priority.RECOVERY)
        if isinstance(out, Intent):
            return out
    helper = s.frame.mercenary
    if helper is None or not helper.hp or not helper.max_hp or helper.hp * 100 >= HURT_PCT * helper.max_hp:
        return None
    unit = next((unit for unit in s.frame.units if unit.key == helper.key and unit.cell is not None), None)
    if unit is None:
        return None
    ally = combat.Ally(replace(unit, hp=helper.hp, max_hp=helper.max_hp), helper.name or "")
    out = combat.attempt(s, path, SkillRule(skill=HEAL, cooldown_sec=2), Priority.RECOVERY, ally=ally)
    return out if isinstance(out, Intent) else None


def _begun(s: Situation, acts: Sequence[Mapping[str, Any]]) -> int:
    """The last of those whose sign is in the bag; -1: no sign."""
    signs = (at for at, act in enumerate(acts) if "begun" in act and count(s.frame.bag, act["begun"]))
    return max(signs, default=-1)


def _done(s: Situation, c: Course, act: Mapping[str, Any], place: str) -> bool:
    if "use" in act:
        # One that is there before we have called is left over from the last time.
        return c.there_ms is not None and s.frame.mercenary is not None and not count(s.frame.bag, act["use"])
    if "dismiss" in act:
        return s.frame.mercenary is None
    if "gives" in act:
        return count(s.frame.bag, act["gives"]) > 0
    if "calls" in act:
        return any(m.unit.hp != 0 and m.unit.class_id == act["calls"] for m in s.monsters)
    if "carries" in act:
        x, y = act["carries"]
        return s.me.cell is not None and square_distance(s.me.cell, (x, y)) <= CARRIED_CELLS
    if "kill" in act and "then" not in act:
        course.keep_in_mind(s, c, act["kill"])
        c.there_ms = s.now if c.hiders else c.there_ms
        return c.there_ms is not None and not c.hiders
    if "kill" in act:
        # Somebody comes out once it has fallen.
        x, y = act["then"]
        return any(
            unit.kind is UnitKind.NPC and unit.cell is not None and square_distance(unit.cell, (x, y)) <= 1
            for unit in s.frame.units
        )
    # The last one ends with what happens there.
    return not act.get("last") and s.me.cell is not None and _near(s.me.cell, act)


def _near(me: tuple[int, int], act: Mapping[str, Any]) -> bool:
    return square_distance(me, (act["to"][0], act["to"][1])) <= int(act["near"])


def _tread(s: Situation, c: Course, act: Mapping[str, Any], place: Place, label: str) -> Outcome:
    """Something speaks up as soon as somebody steps on it; the answers are given like all others (run.py)."""
    me = s.me.cell
    if me is None or square_distance(me, place.cell) > act["near"]:
        c.there_ms = None
        if me is not None and square_distance(me, place.cell) <= course.STRIDE:
            # Beside it already: the client's navigation stops a few cells short.
            if s.waiting(ActionKind.MOVE_TO, ActionKind.NAVIGATE) or s.me.moving:
                return Hold(f"{label}，走動中")
            return arena.go(s, place.cell, label, "踩上去")
        return travel.go(s, place, act["near"], label, "走過去", None) or Hold(f"{label}，等反應")
    c.there_ms = s.now if c.there_ms is None else c.there_ms
    if s.now - c.there_ms < SPEAKS_MS:
        return Hold(f"{label}，等反應")
    c.there_ms = None
    return arena.go(s, (place.cell[0], place.cell[1] - OFF_CELLS), label, "沒有反應，退開再走一次")


def _use(s: Situation, c: Course, item_id: int, label: str) -> Outcome:
    if c.there_ms is None and s.frame.mercenary is not None:
        # The next one does not come as long as the last one is under contract.
        return _dismiss(s, label)
    if s.waiting(ActionKind.USE_ITEM):
        return Hold(f"{label}，等結果")
    town = s.memory.town
    if town.failed(ActionKind.USE_ITEM) >= MAX_REFUSALS:
        return Halt("quest_stuck", f"{label}：用不了（{town.failures.pop(ActionKind.USE_ITEM)[1]}）")
    item = next((item for item in s.frame.bag if item.item_id == item_id and item.amount > 0), None)
    if item is None or (c.there_ms is not None and s.now - c.there_ms < COMES_MS):
        return Hold(f"{label}，等更新")
    c.there_ms = s.now
    args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint, "amount": 1}
    return s.intent(ActionKind.USE_ITEM, args, Priority.SUPPORT, label, "會叫來幫手", None, {f"item:{item_id}": 1})


def _dismiss(s: Situation, label: str) -> Outcome:
    if s.waiting(ActionKind.MERCENARY_DISMISS):
        return Hold(f"{label}，等結果")
    town = s.memory.town
    if town.failed(ActionKind.MERCENARY_DISMISS) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.MERCENARY_DISMISS)[1]
        return Halt("quest_by_hand", f"{label}：解除不了（{why}），請按 Ctrl+R，在傭兵視窗解除契約再繼續")
    return s.intent(ActionKind.MERCENARY_DISMISS, {}, Priority.SUPPORT, label, "有傭兵在就不能說話", None)


def _kill(s: Situation, c: Course, act: Mapping[str, Any], place: str, label: str) -> Outcome:
    if any(m.unit.hp != 0 and m.unit.class_id in act["kill"] for m in s.monsters):
        return _fight(s, c, act["kill"], label, act.get("prefer", ()))
    if (
        out := travel.go(s, Place(place, (act["to"][0], act["to"][1])), act["near"], label, "在那裡", None)
    ) is not None:
        return out
    return combat.buffs(s) or Hold(f"{label}，等牠出現")


def _on_us(s: Situation, guards: Sequence[int]) -> list[int]:
    """The classes of those that have run after us. Seen live: some shoot over a wall, and to stand there and wait for
    them was the end of us. They come round it when we go on."""
    near = [m for m in s.attackers if m.unit.hp != 0 and m.distance != NO_WAY]
    found = {m.unit.class_id for m in near if m.unit.class_id is not None}
    return sorted(found.intersection(guards))


def _fight(
    s: Situation, c: Course, classes: Sequence[int], label: str, prefer: Sequence[Mapping[str, Any]] = ()
) -> Outcome:
    if s.waiting(ActionKind.NAVIGATE):
        if s.waiting(ActionKind.CANCEL_NAVIGATION):
            return Hold(f"{label}，等待導航取消")
        return s.intent(ActionKind.CANCEL_NAVIGATION, {}, Priority.MOVE, "取消導航", label, None)
    apart = [m.distance for m in s.monsters if m.unit.hp != 0 and m.unit.class_id in classes]
    if all(distance is None or distance > BUFF_CELLS for distance in apart) and (out := combat.buffs(s)) is not None:
        return out
    return course.fight(s, c, {"box": ANYWHERE, "prefer": prefer}, {"clear": classes}, label)
