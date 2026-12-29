"""Quests that teach a skill which no skill point buys (presets/skill_quests.json): Arrow Crafting for the archers and
Crazy Uproar for the merchants. Whether to go for one, and when to leave it. What they ask for is kept from the first
job on, so that little is left to hunt.

They come after the quest for the next job and before those for experience. ``items.craft_arrows`` turns the first one
on, ``job_quests.learn_skills`` the others.
"""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.job_quest.state import Lesson
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import arrows, goods, next_job
from ro_agent.config.job_quests import CRAFTING, JobQuest
from ro_agent.config.plan_name import PlanName
from ro_agent.rules import job_tree
from ro_agent.rules.job_tree import REBIRTH

MINUTE = 60_000
# So long among the monsters, or so many deaths, and it is left alone for a while. What was found is kept.
MOST_MS, MOST_DEATHS = 120 * MINUTE, 3
AGAIN_MS = 6 * 60 * MINUTE
# Whoever is born anew learns Arrow Crafting for nothing on becoming a high archer (npc/re/jobs/1-1/archer.txt): from
# this Base on it is no longer worth the way before the rebirth.
REBORN_SOON = 85
# Frames farther apart than this are a pause.
PAUSE_MS = 5_000


def missing(s: Situation) -> JobQuest | None:
    """The one whose skill is for us, whether or not it can be learned now."""
    known = s.profile.skill_quests
    if not known or not s.frame.skills or "skills" in s.frame.unread or s.memory is None:
        return None
    learned = {skill.skill_id for skill in s.frame.skills if skill.level > 0}
    return next((q for q in known.values() if q.skill not in learned and _is_for(s, q)), None)


def reserve(s: Situation) -> Mapping[int, int]:
    """What it asks for, and how much of that stays in the bag from now on. What only a shop has is bought in time."""
    quest = missing(s)
    if quest is None or not _is_of_use(s, quest) or _comes_for_nothing(s, quest):
        return {}
    return {item.item: item.count for step in quest.steps for item in step.items if item.places}


def find(s: Situation) -> JobQuest | None:
    """The one to be done now. Asked once in each look (choice.py)."""
    lesson = s.memory.lesson
    gone, lesson.seen_ms = s.now - lesson.seen_ms, s.now
    return s.profile.skill_quests.get(_find(s, lesson, gone if 0 <= gone <= PAUSE_MS else 0))


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    if s.quest is None or not s.quest.skill:
        return ""
    _leave(s, s.memory.lesson, s.quest.name)
    return s.quest.goal


def _leave(s: Situation, lesson: Lesson, name: str) -> None:
    lesson.rests.put_off(name, until_ms=s.now + AGAIN_MS)
    lesson.name = ""


def _is_for(s: Situation, quest: JobQuest) -> bool:
    return any(quest.before & job.every for job in job_tree.line_of(s.me.job_id))


def _is_of_use(s: Situation, quest: JobQuest) -> bool:
    """Arrow Crafting only for who shoots."""
    return quest.skill != CRAFTING or bool(arrows.shot(s))


def _find(s: Situation, lesson: Lesson, gone: int) -> str:
    quest = missing(s)
    if (
        quest is None
        or lesson.rests.why_not(quest.name, s.now)
        or not _is_of_use(s, quest)
        or not _may_be_taught(s, quest)
    ):
        lesson.name = ""
        return ""
    if not _is_free(s) or offers.is_new_to_the_job(s):
        return ""
    if s.profile.training is not None and (s.profile.training.named or s.profile.training.aim) and not _has_all(s):
        # The player has named the maps, or wants a single one: we do not leave it for the materials, only for the
        # lesson itself.
        return ""
    if lesson.name != quest.name:
        # Begun in town, or on the way there. After a restart the settings tell that we were at it.
        at_it = PlanName.parse(s.profile.name).sought.startswith(quest.name)
        poor = goods.is_poor(s) or goods.budget(s) < _price(s, quest)
        if not at_it and ((s.memory.town.trip is None and not s.safe) or poor):
            return ""
        lesson.name, lesson.ms, lesson.deaths = quest.name, 0, s.context.counters.get("deaths", 0)
    else:
        lesson.ms += gone
    died = s.context.counters.get("deaths", 0) - lesson.deaths
    if lesson.ms >= MOST_MS or died >= MOST_DEATHS:
        why = f"已經死了 {died} 次" if died >= MOST_DEATHS else f"花了 {lesson.ms // MINUTE} 分鐘還沒收齊"
        s.skip(quest.goal, f"{why}，先回去練功，晚一點再試")
        _leave(s, lesson, quest.name)
        return ""
    return quest.name


def _is_free(s: Situation) -> bool:
    """It is not for the experience: at the highest level the skill still helps to earn. Seen live: a blacksmith who
    got to 99/50 on the way was led back to the hunt, and never came to learn it."""
    return offers.is_free(s) or (offers.is_full_grown(s) and offers.can_leave(s) and not offers.is_saving(s))


def _has_all(s: Situation) -> bool:
    """In the bag, or in the storage as it was when it was last open."""
    return all(_has(s, i, n) for i, n in reserve(s).items())


def _has(s: Situation, item_id: int, count: int) -> bool:
    return goods.have(s, item_id) + s.memory.town.stored.get(item_id, 0) >= count


def _price(s: Situation, quest: JobQuest) -> int:
    """To be had before it is begun, so that we do not come back with the rest of it and wait for the money."""
    wanted = (item for step in quest.steps for item in step.items if item.shop is not None)
    return 0 if all(_has(s, item.item, item.count) for item in wanted) else quest.zeny


def _may_be_taught(s: Situation, quest: JobQuest) -> bool:
    level, job = s.me.base_level or 0, job_tree.of(s.me.job_id)
    if job is None or level < quest.base_level:
        return False
    if job.tier == job_tree.FIRST and (s.me.job_level or 0) < quest.job_level:
        return False
    return not _comes_for_nothing(s, quest)


def _comes_for_nothing(s: Situation, quest: JobQuest) -> bool:
    if (s.me.base_level or 0) < (quest.until or REBORN_SOON):
        return False
    return any(entry.to == REBIRTH for entry in next_job.to_come(s))
