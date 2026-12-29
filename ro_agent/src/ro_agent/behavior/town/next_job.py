"""Which job comes next, by the player's list and by what we are. It only looks: jobs.py and job_quest go there."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.config.job_quests import SEXES, JobQuest, is_automatic
from ro_agent.config.models import JobChange
from ro_agent.config.plan_name import plan_of
from ro_agent.config.routes import FOR_MONEY
from ro_agent.rules import job_tree, levels
from ro_agent.rules.first_jobs import NOVICES, SECOND_JOB_LEVEL


def quest_for(s: Situation, entry: JobChange) -> JobQuest | None:
    """The official quest, when that is the way to this job (behavior.job_quest)."""
    return None if entry.npc else s.profile.job_quests.get(job_tree.official(entry.to))


def is_job(s: Situation, name: str) -> bool:
    """Reborn and baby characters count as the job they look like."""
    known = job_tree.find(name)
    if known is not None:
        return s.me.job_id in known.every
    return s.me.job_name is not None and s.me.job_name.strip() == name.strip()


def _leads_to(s: Situation, index: int) -> bool:
    """Whether one goes from the job we have to this entry of job_change."""
    entries = s.config.job_change
    entry, quest = entries[index], quest_for(s, entries[index])
    taken = quest is None or not quest.before or s.me.job_id in quest.before
    if entry.from_job:
        return taken and is_job(s, entry.from_job)
    if s.me.job_id is None:
        return False
    if job_tree.find(entry.to) is None:
        # A job that only this server has: from the one before it.
        return is_job(s, entries[index - 1].to) if index else s.me.job_id in NOVICES
    before = job_tree.before(entry.to, [earlier.to for earlier in entries[:index]])
    return taken and s.me.job_id in before


# It reads only the frame and the settings.
@once_a_look()
def following(s: Situation) -> int | None:
    """Which entry of job_change comes next for the job we have. None: none, or the job is not known."""
    if s.profile.training is not None and s.profile.training.aim == FOR_MONEY:
        # A single map for money: the quest would lead all over the world. What it asks for is still stored (to_come).
        return None
    for index, entry in enumerate(s.config.job_change):
        if not _leads_to(s, index):
            continue
        quest = quest_for(s, entry)
        if not is_automatic(entry, s.profile.job_quests):
            _by_hand(s, index, entry)
        elif quest is not None and quest.sex and s.me.sex not in (None, quest.sex):
            # Told from the first job on, long before the level is there. The training goes on.
            why = f"公會只收{SEXES[quest.sex]}角色，這個角色不能轉，繼續練功"
            s.skip(f"轉職成{entry.to}", why, s.where("job_change", index), loud=True)
        else:
            return index
    entries = s.config.job_change
    if entries and s.me.job_id is not None and not to_come(s) and not is_job(s, entries[-1].to):
        why = f"從{s.me.job_name or '現在的職業'}轉不過去"
        if any(job_tree.not_reborn(entry.to, s.me.job_id) for entry in entries):
            why = "這個角色沒有轉生過，不能四轉"
        s.skip(f"轉職成{entries[-1].to}", f"{why}，繼續練功", s.where("job_change"), loud=True)
    elif levels.is_last(s.me.base_exp_next) and levels.is_last(s.me.job_exp_next):
        # Seen live: a sage of 99/50 hunted on in a run of twelve hours, and nothing told that it was for nothing. Then
        # a hunter, whose player waited for the rebirth: it had been told, but only in a list on a page of the console.
        s.skip("已經滿級", _what_now(s), s.where("job_change"), loud=True)
    return None


def _what_now(s: Situation) -> str:
    known = job_tree.next_of(s.me.job_id, s.me.sex)
    if known is None:
        return "Base 和 Job 都滿級了，也沒有下一個職業，接下來只賺錢"
    reborn = "（會先去轉生）" if known.tier == job_tree.TOP_SECOND else ""
    return f"Base 和 Job 都滿級了，不會再升，現在只賺錢。要繼續，在方案寫「job_change: {known.name}」{reborn}"


def to_come(s: Situation) -> Sequence[JobChange]:
    """What the plan makes of us yet, the next one first; also what comes after one that has no quest so far."""
    at = next((index for index in range(len(s.config.job_change)) if _leads_to(s, index)), None)
    return () if at is None else s.config.job_change[at:]


def _by_hand(s: Situation, index: int, entry: JobChange) -> None:
    """The player has been told at the start whom to see (config.rules). Until then the training goes on."""
    if (s.me.job_level or 0) >= level_of(s, entry):
        s.skip(f"轉職成{entry.to}", "這個職業的任務要自己做，先繼續練功", s.where("job_change", index))


def ripe(s: Situation) -> int | None:
    """The one we have the level for."""
    at = following(s)
    if at is None or s.me.job_level is None:
        return None
    entry = s.config.job_change[at]
    level = level_of(s, entry)
    if s.me.job_level < level:
        why = f"Job {s.me.job_level}，要到 {level}"
        s.skip(f"轉職成{entry.to}", why, s.where("job_change", at))
        return None
    if (s.me.base_level or 0) < (base := base_level_of(s, entry)):
        s.skip(f"轉職成{entry.to}", f"Base {s.me.base_level}，要到 {base}", s.where("job_change", at))
        return None
    return at


def level_of(s: Situation, entry: JobChange) -> int:
    """What the player says (config.rules knows the limits), else what is best for the job."""
    if entry.at_job_level:
        return entry.at_job_level
    quest, known = quest_for(s, entry), job_tree.find(entry.to)
    if quest and (last := quest.last_levels.get(s.me.job_id or 0)):
        # Not reborn, there are no more than 50 to be had.
        return last
    return max(quest.job_level if quest else 0, known.job_level if known else SECOND_JOB_LEVEL)


def base_level_of(s: Situation, entry: JobChange) -> int:
    if entry.at_base_level:
        return entry.at_base_level
    if entry.npc:
        return 0
    quest, known = quest_for(s, entry), job_tree.find(entry.to)
    return max(quest.base_level if quest else 0, known.base_level if known else 0)


def other_profile(s: Situation) -> int | None:
    """The entry that has made us what we are, when it names settings that are not in use yet: also after a stop in
    between, or when the player begins with a character that has changed already."""
    entries = list(enumerate(s.config.job_change))
    at = next((index for index, entry in reversed(entries) if is_job(s, entry.to)), None)
    return at if at is not None and s.config.job_change[at].then not in ("", plan_of(s.profile.name)) else None
