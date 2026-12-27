"""Skills for friends: revive, heal, support (263 §8, 265 §3.3)."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat
from ro_agent.behavior.combat import Ally
from ro_agent.behavior.movement import crosses_avoid_zone, stand_up, walk
from ro_agent.behavior.sights import friends, is_dead, is_elsewhere, unit_of
from ro_agent.behavior.situation import Halt, Outcome, Situation
from ro_agent.config.models import SkillRule
from ro_agent.engine.types import Intent, Priority, SkillTarget
from ro_agent.rules.conditions import Check
from ro_agent.rules.geometry import square_distance, towards
from ro_agent.rules.names import has_status, id_of
from ro_agent.rules.roles import role_of

# A status that a friend still seems to lack this long after the skill is one that cannot be seen on others.
SHOWS_MS = 3_000
UNSEEN_MS = 60_000
MOST_UNSEEN_MS = 240_000


def support(s: Situation) -> Outcome:
    """The list from top to bottom; for each skill the friend with the least HP, then the nearest."""
    rules = s.config.party_skills
    if not rules:
        return None
    if s.frame.party is None:
        s.skip("隊伍技能", "讀不到隊伍資料", s.where("party_skills"))
        return None
    allies = _allies(s)
    for index, rule in enumerate(rules):
        for ally in allies:
            out = _help(s, index, rule, ally)
            if out is not None:
                return out
    return None


def _allies(s: Situation) -> list[Ally]:
    found = []
    for member in friends(s.frame):
        if is_elsewhere(member, s.frame):
            continue
        unit = unit_of(member, s.frame)
        if unit is None:
            s.skip(member.name, "不在視線內，無法對這名隊友施放")
            continue
        known = member.hp is not None and member.max_hp is not None
        seen = replace(
            unit,
            name=member.name,
            hp=member.hp if known else unit.hp,
            max_hp=member.max_hp if known else unit.max_hp,
            alive=not is_dead(member, s.frame),
        )
        found.append(Ally(seen, member.name, role_of(member.job_id)))

    def need(ally: Ally) -> tuple[float, int, str]:
        unit = ally.unit
        share = unit.hp / unit.max_hp if unit.hp is not None and unit.max_hp else 2.0
        apart = 0 if s.me.cell is None else square_distance(s.me.cell, unit.cell)
        return share, apart, unit.key

    return sorted(found, key=need)


def _help(s: Situation, index: int, rule: SkillRule, ally: Ally) -> Outcome:
    path = ("config", "party_skills", index)
    extra = []
    if rule.target_dead is None:
        extra.append(Check("skill", ally.unit.alive, f"{ally.name}已倒下"))
    if (waiting := _just_helped(s, rule, ally)) is not None:
        extra.append(waiting)
    if rule.target_status_missing and _hurt(s):
        # Who falls helps nobody: our own healing, a later step, goes before what can wait.
        extra.append(Check("skill", False, "自己要先補血"))
    out = combat.attempt(s, path, rule, Priority.SUPPORT, ally=ally, extra=extra)
    if isinstance(out, Intent):
        return stand_up(s, f"要對{ally.name}施放，先起身", Priority.SUPPORT) if s.me.sitting else out
    source, label = out.verdict.source, f"{out.label}（{ally.name}）"
    if out.reach is None or s.me.cell is None:
        s.skip(label, out.verdict.reason, source)
        return None
    # A diagonal counts for more in a skill's reach than in steps, so the last cells are taken one by one.
    goal = towards(s.me.cell, ally.unit.cell, max(1, square_distance(s.me.cell, ally.unit.cell) - out.reach))
    if crosses_avoid_zone(s, goal):
        s.skip(label, "走過去會經過禁入區或地面危險區", source)
        return None
    walked = walk(s, goal, Priority.SUPPORT, f"靠近{ally.name}", f"{out.label}：{out.verdict.reason}", source)
    return None if isinstance(walked, Halt) else walked


def _hurt(s: Situation) -> bool:
    return any(r.hp_below is not None and r.hp_below.below(s.me.hp, s.me.max_hp) for r in s.config.buffs)


def _just_helped(s: Situation, rule: SkillRule, ally: Ally) -> Check | None:
    """Only for a rule that asks for a missing status: a heal shows in the HP."""
    if not rule.target_status_missing:
        return None
    skill_id = id_of(s.profile.names, "skill", rule.skill)
    what = f"skill:{skill_id}@{ally.unit.key}"
    if has_status(s.profile.names, rule.target_status_missing, ally.unit.statuses):
        # So it can be seen, and needs no guess when it ends.
        s.memory.helped.pop(what, None)
        return None
    skill = next((k for k in s.frame.skills if k.skill_id == skill_id), None)
    at, times = s.memory.helped.get(what, (None, 1))
    if skill is not None and skill.target is SkillTarget.SELF:
        at = s.memory.last_used.get(f"skill:{skill_id}")
    if at is None:
        return None
    passed, wait = s.now - at, min(MOST_UNSEEN_MS, UNSEEN_MS * 2 ** min(times - 1, 4))
    if passed >= wait:
        return None
    text = "剛放過，等狀態更新" if passed < SHOWS_MS else f"放過了但看不到狀態，{(wait - passed) // 1000} 秒後再試"
    return Check("skill", False, text)
