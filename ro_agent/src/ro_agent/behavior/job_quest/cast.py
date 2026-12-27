"""A skill of our own, used at one certain place: an acolyte makes holy water where there is water to stand in."""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.job_quests import QuestStep
from ro_agent.config.models import SkillRule
from ro_agent.engine.types import Priority

# What it makes shows in the bag within this time.
SHOWS_SEC = 3


def step(s: Situation, q: QuestMemory, step: QuestStep, name: str) -> Outcome:
    known = next((k.name for k in s.frame.skills if k.skill_id == step.skill), None)
    label = known or s.label("skill", step.skill)
    if not any(skill.skill_id == step.skill and skill.level for skill in s.frame.skills):
        return Halt("quest_by_hand", f"{name}：要用「{label}」，但還沒有學；請學會，或自己準備好要用的東西再繼續")
    if s.waiting(*CASTS) or s.me.casting:
        return Hold(f"{name}：等待{label}")
    if (out := way.to_cell(s, step, name, f"在那裡用「{label}」")) is not None:
        return out
    if q.tries >= step.tries:
        q.tries = 0
        return Halt("quest_stuck", f"{name}：「{label}」用了 {step.tries} 次都沒有結果")
    tried = combat.attempt(
        s, ("config", "buffs"), SkillRule(skill=step.skill, cooldown_sec=SHOWS_SEC), Priority.SUPPORT
    )
    if isinstance(tried, combat.Tried):
        return Hold(f"{name}：等「{label}」可以用（{tried.verdict.reason}）")
    q.tries += 1
    return replace(tried, reason=name)
