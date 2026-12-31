"""The quest for a skill that we lack yet (presets/skill_quests.json), and what it asks for. When to go for it is for
lessons.py to say; what is kept for it has to be known to all who sell or use things up (claims.py)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior import shafts
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import next_job
from ro_agent.config.job_quests import CRAFTING, JobQuest
from ro_agent.rules import job_tree
from ro_agent.rules.job_tree import REBIRTH


def missing(s: Situation) -> JobQuest | None:
    """The one whose skill is for us, whether or not it can be learned now."""
    known = s.profile.skill_quests
    if not known or not s.frame.skills or "skills" in s.frame.unread or s.memory is None:
        return None
    learned = {skill.skill_id for skill in s.frame.skills if skill.level > 0}
    return next((q for q in known.values() if q.skill not in learned and _is_for(s, q)), None)


# It reads only the frame and the settings.
@once_a_look()
def reserve(s: Situation) -> Mapping[int, int]:
    """What it asks for, and how much of that stays in the bag from now on. What only a shop has is bought in time."""
    quest = missing(s)
    if quest is None or not is_of_use(s, quest) or comes_for_nothing(s, quest):
        return {}
    return {item.item: item.count for step in quest.steps for item in step.items if item.places}


def _is_for(s: Situation, quest: JobQuest) -> bool:
    return any(quest.before & job.every for job in job_tree.line_of(s.me.job_id))


def is_of_use(s: Situation, quest: JobQuest) -> bool:
    """Arrow Crafting only for who shoots."""
    return quest.skill != CRAFTING or bool(shafts.arrows(s))


def comes_for_nothing(s: Situation, quest: JobQuest) -> bool:
    """Whoever is born anew learns Arrow Crafting for nothing on becoming a high archer (npc/re/jobs/1-1/archer.txt):
    from some Base on it is no longer worth the way before the rebirth."""
    if (s.me.base_level or 0) < (quest.until or s.config.job_quests.skill_until_level):
        return False
    return any(entry.to == REBIRTH for entry in next_job.to_come(s))
