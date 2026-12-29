"""Things that are broken for what is in them, for a quest: monsters to the server, though they neither move nor strike
(the plates that fly about in the palace of Prontera; one in three leaves a shard). Each has but one HP, so it is a
plain blow and no skill.

``smash`` of the step (tools/datagen/build_agent_jobs.py) says whom; until ``when`` holds no longer it goes on.
"""

from __future__ import annotations

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import arena, way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.engine.types import ActionKind, Intent, Priority, UnitKind
from ro_agent.rules.geometry import square_distance

# The same one is told to be struck again after so long: the client goes on by itself, unless something stopped it.
AGAIN_MS = 4_000
# From so far off the place they are in sight of.
IN_SIGHT = 25
# Struck from so near only, whatever we shoot with.
BESIDE = 1
# One that there is no way to is left alone for so long.
OTHERS_FIRST_MS = 20_000


def step(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    place, x, y = step.npcs[0]
    me = s.me.cell
    if s.here != place or me is None or square_distance(me, (x, y)) > IN_SIGHT:
        return way.to_cell(s, step, name, f"走到{step.text}那裡")
    if (out := way.on_the_road(s)) is not None:
        return out
    if s.me.sitting:
        return arena.stand_up(s, name)
    label, a = f"{name}：打破{step.text}", q.arena
    prey = [u for u in s.frame.units if u.kind is UnitKind.MONSTER and u.class_id == step.smash and u.alive]
    prey = [u for u in prey if f"unit:{u.key}" not in s.memory.suspended]
    if not prey:
        if square_distance(me, (x, y)) > 1 and not s.waiting(ActionKind.MOVE_TO) and not s.me.moving:
            return arena.go(s, (x, y), label, "站到中間")
        return Hold(f"{label}，等新的出現")
    if isinstance(ammo := combat.ammo(s), Intent):
        return ammo
    target = min(prey, key=lambda unit: (square_distance(me, unit.cell), unit.key))
    if square_distance(me, target.cell) > BESIDE:
        # Out of sight a blow is neither struck nor refused. Seen live: a table stood between, and a knight asked for
        # the same one for three minutes.
        if s.memory.town.failed(ActionKind.MOVE_TO):
            s.memory.town.failures.pop(ActionKind.MOVE_TO)
            s.memory.suspend(f"unit:{target.key}", s.now + OTHERS_FIRST_MS, "走不到")
        if s.waiting(ActionKind.MOVE_TO) or s.me.moving:
            return Hold(label)
        return arena.go(s, target.cell, label, f"走到{step.text}旁邊")
    if s.waiting(ActionKind.ATTACK) or (s.me.attack_target == target.key and s.now - a.attack_ms < AGAIN_MS):
        return Hold(label)
    a.attack_ms = s.now
    return s.intent(ActionKind.ATTACK, {"target": target.key}, Priority.COMBAT, label, f"打破{step.text}", None)
