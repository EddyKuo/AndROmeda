"""Which quest is done now. It is chosen once in each look, at its place in ``planner.STEPS``, and everybody after that
reads ``s.quest``: all of them speak of the same one. Whoever is asked before that reads the one of the last look."""

from __future__ import annotations

from ro_agent.behavior.job_quest import chains, lessons, offers, pieces, progress
from ro_agent.behavior.situation import Situation


def choose(s: Situation) -> None:
    """For the next job, else for a skill, else for a piece of gear, else of the Eden Group, else for its experience. A
    step of the planner that never has anything to do.

    Whether one is worth it is reckoned with the money we have, and that by what the quest of the moment wants to keep.
    On the way ``s.quest`` is still the one of the last look, so nobody is asked in a circle."""
    s.quest = s.memory.chosen
    at_a_course = chains.see_the_end(s)
    progress.note_the_visit(s)
    if _has_just_changed(s) or progress.way_out_of_the_hall(s) is not None:
        s.quest = s.memory.chosen = None
        return
    job = progress.for_a_job(s)
    if job is not None and progress.leads_into_the_wild(s, job):
        s.quest = s.memory.chosen = chains.find(s, arming=True) or job
        return
    first = job or lessons.find(s) or (None if at_a_course else pieces.find(s))
    s.quest = s.memory.chosen = first or chains.find(s) or offers.find(s)


def _has_just_changed(s: Situation) -> bool:
    """The quest of the job is through, and what comes after it is not: the gift in the hand, the way out, the settings
    of the new job and a visit to the shops. Without them a new lord knight took the first course for his gear from the
    hall of Valhalla, by the settings of a swordman."""
    q = s.memory.quest
    done = s.profile.job_quests.get(q.job_name) if q.job else None
    return done is not None and done.job == q.job and s.me.job_id in done.ids


def drop(s: Situation) -> None:
    """It is given up, or done. The next look chooses another one."""
    s.quest = s.memory.chosen = None
