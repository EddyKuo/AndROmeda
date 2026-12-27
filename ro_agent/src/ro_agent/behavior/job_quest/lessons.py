"""Quests that teach a skill which no skill point buys (presets/skill_quests.json): so far Arrow Crafting. Whether to
go for one, and when to leave it. What they ask for is kept from the first job on, so that little is left to hunt.

They come after the quest for the next job and before those for experience, and ``items.craft_arrows`` turns them on.
"""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.job_quest.state import Lesson
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import arrows, goods, jobs
from ro_agent.config.job_quests import JobQuest, split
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
    if quest is None or not arrows.shot(s):
        return {}
    return {item.item: item.count for step in quest.steps for item in step.items if item.places}


def current(s: Situation) -> JobQuest | None:
    """The one to be done now."""
    lesson = s.memory.lesson
    if lesson.seen_ms != s.now:
        gone = s.now - lesson.seen_ms
        # First, for the money we have is reckoned by what the quest of the moment wants to keep.
        lesson.seen_ms = s.now
        lesson.found = _find(s, lesson, gone if 0 <= gone <= PAUSE_MS else 0)
        lesson = s.memory.lesson
    return s.profile.skill_quests.get(lesson.found)


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    lesson = s.memory.lesson
    if not lesson.found or lesson.seen_ms != s.now:
        return ""
    quest = s.profile.skill_quests[lesson.found]
    s.memory.lesson = Lesson(closed_ms=s.now + AGAIN_MS)
    return quest.goal


def _is_for(s: Situation, quest: JobQuest) -> bool:
    return any(quest.before & job.every for job in job_tree.line_of(s.me.job_id))


def _find(s: Situation, lesson: Lesson, gone: int) -> str:
    quest = missing(s)
    if quest is None or s.now < lesson.closed_ms or not arrows.shot(s) or not _may_be_taught(s, quest):
        lesson.name = ""
        return ""
    if not offers.is_free(s) or offers.is_new_to_the_job(s):
        return ""
    if s.profile.training is not None and s.profile.training.named and not _has_all(s):
        # The player has named the maps: we do not leave them for the materials, only for the lesson itself.
        return ""
    if lesson.name != quest.name:
        # Begun in town, or on the way there. After a restart the settings tell that we were at it.
        at_it = split(s.profile.name)[1].startswith(quest.name)
        if not at_it and ((s.memory.town.trip is None and not s.safe) or goods.is_poor(s)):
            return ""
        lesson.name, lesson.ms, lesson.deaths = quest.name, 0, s.context.counters.get("deaths", 0)
    else:
        lesson.ms += gone
    died = s.context.counters.get("deaths", 0) - lesson.deaths
    if lesson.ms >= MOST_MS or died >= MOST_DEATHS:
        why = f"已經死了 {died} 次" if died >= MOST_DEATHS else f"花了 {lesson.ms // MINUTE} 分鐘還沒收齊"
        s.skip(quest.goal, f"{why}，先回去練功，晚一點再試")
        s.memory.lesson = Lesson(closed_ms=s.now + AGAIN_MS)
        return ""
    return quest.name


def _has_all(s: Situation) -> bool:
    """In the bag, or in the storage as it was when it was last open."""
    return all(goods.have(s, i) + s.memory.town.stored.get(i, 0) >= n for i, n in reserve(s).items())


def _may_be_taught(s: Situation, quest: JobQuest) -> bool:
    level, job = s.me.base_level or 0, job_tree.of(s.me.job_id)
    if job is None or level < quest.base_level:
        return False
    if job.tier == job_tree.FIRST and (s.me.job_level or 0) < quest.job_level:
        return False
    return level < REBORN_SOON or not any(entry.to == REBIRTH for entry in jobs.to_come(s))
