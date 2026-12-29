"""Spell Fist (SO_SPELLFIST, 魔力拳): a bolt that is not let go of but put into the hands. For three minutes every plain
blow does the damage of that bolt, for 20 SP each (rathena battle_weapon_attack).

The server takes it only while one of the three bolts is being cast, ends that cast and remembers the kind and the level
of the bolt (rathena skill_check_condition_castbegin, src/map/skills/mage/spellfist.cpp). So it goes in two steps:
combat.attack_rules begins the bolt the settings want for this target, ``into_the_bolt`` puts the skill into the cast
that is running. A rule for 魔力拳 among the attack skills switches it on; what stands before that rule goes first."""

from __future__ import annotations

from typing import Final

from ro_agent.behavior.memory import CASTS, Memory
from ro_agent.behavior.situation import FIST, Hold, Outcome, Situation
from ro_agent.engine.types import ActionKind, JsonValue, Priority
from ro_agent.rules.names import id_of

FIRE, COLD, LIGHTNING = 19, 14, 20
# Each bolt, and whom it does next to nothing to.
BOLTS: Final = {FIRE: "火", COLD: "水", LIGHTNING: "風"}
# With less than this left of it, the bolt goes off before the server has our skill.
TOO_LATE_MS = 150


def into_the_bolt(s: Situation) -> Outcome:
    """While our own bolt is being cast."""
    rule = next((r for r in s.config.attack_skills if id_of(s.profile.names, "skill", r.skill) == FIST), None)
    skill = s.learned(FIST)
    bolt, ends = s.me.cast_skill, s.me.cast_ends_at_ms
    if not s.me.casting or bolt not in BOLTS or rule is None or skill is None or not is_due(s):
        return None
    label, source = s.label("skill", rule.skill), s.where("attack_skills", s.config.attack_skills.index(rule))
    if (ends is not None and ends - s.now < TOO_LATE_MS) or skill.sp_cost is None or (s.me.sp or 0) < skill.sp_cost:
        return None
    if (refused := s.memory.why_suspended(f"skill:{FIST}")) is not None:
        s.skip(label, refused, source)
        return None
    if any(t.kind in CASTS and t.args.get("skill_id") == FIST for t in s.context.open_tickets):
        return Hold(f"等{label}接進詠唱")
    args: dict[str, JsonValue] = {"skill_id": FIST, "level": skill.level, "target": "self"}
    why = f"接進正在詠唱的{s.label('skill', bolt)}，之後普攻就帶這招的傷害"
    cost = {"sp": skill.sp_cost}
    now = s.now

    def holds_it(memory: Memory) -> None:
        memory.fist = bolt, now

    out = s.intent(ActionKind.CAST_UNIT, args, Priority.COMBAT, f"{label} Lv{skill.level}", why, source, cost)
    return s.once_sent(out, holds_it)


def is_due(s: Situation) -> bool:
    """Nothing is in our hands, or a bolt of the target's own element. Which bolt it was, only our memory knows; after a
    new start it does not, and whoever may shrug it off gets a new one. Seen live: a sorcerer struck a fire fox 84 times
    with a Fire Bolt in the hands, for nothing, until the SP were gone."""
    if not s.fist_is_on:
        return True
    held, element = s.memory.fist, s.target.unit.element if s.target is not None else None
    return element in BOLTS.values() if held is None else BOLTS[held[0]] == element
