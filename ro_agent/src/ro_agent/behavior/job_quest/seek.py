"""A trial of finding: one monster among many like it, and only its name sets it apart.

What it is made of stands in the quest's file (``trial_data`` of kind ``seek``, explained in
tools/datagen/build_agent_jobs.py). The others are left alone: some guilds throw out whoever kills too many of them.
Nothing in the quest log tells that it is dead, so the step's ``then`` is what we remember.
"""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat, recovery
from ro_agent.behavior.job_quest import arena
from ro_agent.behavior.job_quest.course import NOT_OURS
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, GameEvent, Intent, Priority
from ro_agent.rules.geometry import square_distance

# So near to a place we look round, for so long.
NEAR, LOOK_MS = 3, 1_000


def step(s: Situation, q: QuestMemory, name: str, step: QuestStep) -> Outcome:
    d, me, k = step.trial["seek"], s.me.cell, q.seek
    if me is None:
        return Hold(f"{name}：自己的位置未知")
    if not within(tuple(d["box"]), me):
        return Halt("quest_stuck", f"{name}：在試煉場裡，但不在找怪的地方（{me[0]}, {me[1]}）")
    drink = recovery.use_recovery_item(s)
    if isinstance(drink, Intent):
        return drink
    label = f"{name}：找「{d['names'][0]}」"
    k.named |= {m.unit.key for m in s.monsters if (m.unit.name or "").strip() in d["names"]}
    if any(event.key in k.named and _dead(event) for event in s.frame.events) or any(
        unit.key in k.named and not unit.alive for unit in s.frame.units
    ):
        q.order = step.then
        return Hold(f"{label}，打倒了")
    if s.me.sitting:
        return arena.stand_up(s, name)
    if (out := _fight(s, k.named, label)) is not None:
        return out
    x, y = d["places"][k.at % len(d["places"])]
    if square_distance(me, (x, y)) <= NEAR:
        k.there_ms = s.now if k.there_ms is None else k.there_ms
        if s.now - k.there_ms >= LOOK_MS:
            k.at, k.there_ms = k.at + 1, None
        return Hold(f"{label}，看看四周")
    k.there_ms = None
    if s.waiting(ActionKind.NAVIGATE, ActionKind.MOVE_TO, ActionKind.STOP_ATTACK) or s.me.moving:
        return Hold(f"{label}，走去 ({x}, {y})")
    if s.memory.town.failed(ActionKind.NAVIGATE):
        # Something is in the way: the next one.
        s.memory.town.failures.pop(ActionKind.NAVIGATE)
        k.at += 1
        return Hold(f"{label}，走不到 ({x}, {y})，換下一個地方")
    args = {"map": step.trial["map"], "x": x, "y": y, "max_zeny": 0}
    return s.intent(ActionKind.NAVIGATE, args, Priority.MOVE, label, f"走去 ({x}, {y})", None)


def _dead(event: GameEvent) -> bool:
    return event.type == events.DEATH or event.data.get("reason") == "died"


def _fight(s: Situation, named: set[str], label: str) -> Outcome:
    prey = [
        replace(m, forbidden=None, passed_over=None, leave_alone=None, soon=False)
        for m in s.monsters
        if m.unit.key in named and m.unit.hp != 0
    ]
    s.monsters = [replace(m, leave_alone=m.leave_alone or NOT_OURS) for m in s.monsters if m.unit.key not in named]
    if not prey:
        if s.me.attack_target is None or s.waiting(ActionKind.STOP_ATTACK):
            return None
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.DANGER, label, "這隻不是要找的", None)
    s.monsters = [*prey, *s.monsters]
    s.target = min(prey, key=lambda m: (m.distance if m.distance is not None else 99, m.unit.key))
    if isinstance(ammo := combat.ammo(s), Intent):
        return ammo
    out = combat.fight(s, [])
    if out is None:
        return Hold(f"{label}，看到了，等牠靠近")
    return replace(out, reason=f"{label}，{out.reason}") if isinstance(out, Hold) else out
