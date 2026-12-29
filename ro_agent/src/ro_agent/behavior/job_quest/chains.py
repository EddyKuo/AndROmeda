"""The quests of the Eden Group that are more than a hunt (presets/eden_quests.json): the courses that give equipment,
the tutorials, the story that opens other quests, and errands that can be run every day. Which one is done now, and when
one is left. ``eden_quests`` turns them on, or a piece of the gear list that a course gives (town/gear_goals.py); the
hunts of the boards are for offers.py. Those that bring what a piece is paid with (``token``) are done for the list
only, whoever gives them.

They come after the quests for a job and for a skill, and before those for experience.
"""

from __future__ import annotations

from ro_agent.behavior import ground_risk
from ro_agent.behavior.job_quest import offers, progress, rewards
from ro_agent.behavior.job_quest.state import Chains
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import gear_goals, goods
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import FINISHED, JobQuest
from ro_agent.config.plan_name import PlanName
from ro_agent.rules import map_names

MINUTE = 60_000
# So many levels later one that was too hard is tried again.
STRONGER = 3
# One that is still open so many levels later runs away from nobody: it waits until the way there is safe enough.
OPEN_LEVELS = 20
# One that has no time to wait of its own, once a day all the same.
REST_MS = 20 * 60 * MINUTE
# An errand that is there every day has to give so much of a level, unless all of them are wanted.
WORTH_PCT = 2
# Frames farther apart than this are a pause.
PAUSE_MS = 5_000


def find(s: Situation, *, arming: bool = False) -> JobQuest | None:
    """The one to be done now. Asked once in each look (choice.py). ``arming``: only for gear, before the quest for the
    job goes on. Seen live: a high wizard 99/70 hunted for the stones of the warlocks with the staff of Base 12, and
    died four times; the Eden Group had a better one, a coat, a cloak and shoes for him, for nothing."""
    c = s.memory.chains
    c.arming = arming
    gone, c.seen_ms = s.now - c.seen_ms, s.now
    return s.profile.eden_quests.get(_find(s, c, gone if 0 <= gone <= PAUSE_MS else 0))


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    if s.quest is None or s.quest.chain is None:
        return ""
    _leave(s, s.memory.chains, s.quest.name)
    return s.quest.goal


def is_over(s: Situation) -> bool:
    """None of its steps fits. Seen live: the window of the last word had only just closed, and the quest was given up
    instead of written down as done."""
    quest = s.quest
    return quest is not None and quest.chain is not None and _is_over(s, s.memory.chains, quest, talking=False)


def see_the_end(s: Situation) -> bool:
    """True: the last word of one is still open. When it is closed that one is written down as done, though its reward
    may be just what a piece of gear is paid with, and that comes first. Seen live: a knight walked back through the
    whole palace to ask whether the story was over."""
    quest = s.quest
    if quest is None or quest.chain is None or _is_unread(s):
        return False
    talking = s.memory.quest.talk is not None
    _is_over(s, s.memory.chains, quest, talking=talking)
    return talking


def _is_unread(s: Situation) -> bool:
    return s.frame.quests is None or bool({"quests", "bag"} & set(s.frame.unread)) or s.me.map is None


def _leave(s: Situation, c: Chains, name: str) -> None:
    c.rests.put_off(name, until_ms=s.now + round(s.config.eden_quests.try_again_hours * 60 * MINUTE))
    c.name = ""


def _find(s: Situation, c: Chains, gone: int) -> str:
    known = s.profile.eden_quests
    if not known or _is_unread(s):
        return ""
    quest = known.get(c.name)
    if quest is not None and _is_over(s, c, quest, talking=s.memory.quest.talk is not None):
        quest = None
    if not offers.can_leave(s) or (quest is not None and not _is_wanted(s, quest)):
        return ""
    if quest is None:
        quest = _next(s, c)
        if quest is None:
            c.name = ""
            return ""
        c.name, c.ms, c.deaths, c.taken = quest.name, 0, s.context.counters.get("deaths", 0), False
    else:
        c.ms += gone
    assert quest.chain is not None
    c.taken = c.taken or progress.begun(s, quest)
    rule, died = s.config.eden_quests, s.context.counters.get("deaths", 0) - c.deaths
    risk = _risk(s, quest) if died else ""
    if died >= rule.max_deaths or risk:
        s.skip(quest.goal, f"已經倒下 {died} 次，{risk and f'{risk}，'}升 {STRONGER} 級再試")
        c.rests.put_off(quest.name, level=(s.me.base_level or 0) + STRONGER)
        c.name = ""
        return ""
    if c.ms >= rule.max_min * MINUTE:
        s.skip(quest.goal, f"花了 {c.ms // MINUTE} 分鐘還沒做完，先回去練功，晚一點再試")
        _leave(s, c, quest.name)
        return ""
    return quest.name


def _next(s: Situation, c: Chains) -> JobQuest | None:
    """One that was begun goes first, then as they are written."""
    if (s.memory.town.trip is None and not s.safe) or goods.worth(s) < s.config.eden_quests.from_zeny:
        return None
    ready = [quest for quest in s.profile.eden_quests.values() if _may_be_done(s, c, quest)]
    # After a restart the settings tell that we were at it.
    at_it = PlanName.parse(s.profile.name).sought
    return next((q for q in ready if (at_it and at_it.startswith(q.name)) or progress.begun(s, q)), None) or next(
        (q for q in ready if not _is_too_late(s, q)), None
    )


def _is_wanted(s: Situation, quest: JobQuest) -> bool:
    """What was begun is brought to its end. Seen live: a hunter became 99/50 with the last monster of a course, and
    went home instead of to the instructor for the better bow."""
    assert quest.chain is not None
    if s.memory.chains.arming:
        return quest.chain.kind == "gear"
    if progress.begun(s, quest):
        return True
    return not offers.is_saving(s) and (quest.chain.kind in ("gear", "craft", "token") or not offers.is_full_grown(s))


def _is_too_late(s: Situation, quest: JobQuest) -> bool:
    assert quest.chain is not None
    return (s.me.base_level or 0) > quest.chain.levels[1]


def _may_be_done(s: Situation, c: Chains, quest: JobQuest) -> bool:
    chain, level = quest.chain, s.me.base_level or 0
    assert chain is not None
    if level < chain.levels[0] or quest.name in c.finished or (chain.after and chain.after not in c.finished):
        return False
    if c.rests.why_not(quest.name, s.now, level) or c.rested.why_not(quest.name, s.now):
        return False
    if (quest.before and s.me.job_id not in quest.before) or not _is_wanted(s, quest):
        return False
    if _is_proven(s, quest):
        # Somebody has done it before we came.
        _finish(s, c, quest)
        return False
    if (s.me.zeny or 0) < quest.zeny or any(count(s.frame.bag, item) < amount for item, amount in chain.needs):
        return False
    listed = chain.kind in ("gear", "token")
    wanted = not listed or progress.begun(s, quest) or gear_goals.wants_course(s, quest.name)
    if not wanted:
        if not s.config.eden_quests.enabled or chain.kind == "token":
            return False
        if not rewards.are_better(s, chain.gifts):
            s.skip(quest.goal, "身上的裝備已經比較好")
            return False
    if risk := _risk(s, quest):
        s.skip(quest.goal, f"{risk}，升 {STRONGER} 級再看")
        c.rests.put_off(quest.name, level=level + STRONGER)
        return False
    if not chain.repeats:
        return True
    if any(entry.quest_id == chain.again and _rests(s, entry.ends_at_ms) for entry in s.frame.quests or ()):
        return False
    if chain.kind == "token":
        return True
    if chain.kind == "craft":
        return any(item.item_id in chain.carded and not item.has_cards for item in s.frame.bag)
    return s.config.eden_quests.boards == "all" or chain.base * 100 >= WORTH_PCT * (s.me.base_exp_next or 0)


def _risk(s: Situation, quest: JobQuest) -> str:
    """Why it can wait. Seen live: a course that is open from Base 100 on sent a wanderer of 101 across a field of
    Manuk, where she died five times in nine minutes for clothes that she could have had at any later level."""
    assert quest.chain is not None
    if quest.chain.levels[1] < (s.me.base_level or 0) + OPEN_LEVELS:
        return ""
    maps = {npc[0] for step in quest.steps for npc in step.npcs}
    maps |= {place.map for step in quest.steps for item in step.items for place in item.places}
    at = max(sorted(maps), key=lambda name: ground_risk.deaths_an_hour(s, name), default="")
    if not at or not ground_risk.is_too_dangerous(s, at):
        return ""
    return f"估計在{map_names.told(at)}一小時會倒下 {ground_risk.deaths_an_hour(s, at):.1f} 次"


def _rests(s: Situation, ends_at_ms: int | None) -> bool:
    return ends_at_ms is None or ends_at_ms > s.now


def _is_proven(s: Situation, quest: JobQuest) -> bool:
    chain = quest.chain
    assert chain is not None
    return any(count(s.frame.bag, item) for item in chain.proof) or any(
        entry.quest_id in chain.logged for entry in s.frame.quests or ()
    )


def _finish(s: Situation, c: Chains, quest: JobQuest) -> None:
    """And with it the other courses of the same step: they give the same, and nobody gets it twice."""
    assert quest.chain is not None
    group = quest.chain.group
    c.finished.add(quest.name)
    c.finished |= {
        other.name for other in s.profile.eden_quests.values() if group and other.chain and other.chain.group == group
    }


def _is_over(s: Situation, c: Chains, quest: JobQuest, *, talking: bool) -> bool:
    """And written down, so that nobody has to be asked again."""
    q, chain = s.memory.quest, quest.chain
    assert chain is not None
    if q.job != quest.job or talking:
        return False
    if chain.repeats:
        if chain.needs:
            if all(count(s.frame.bag, item) >= amount for item, amount in chain.needs):
                return False
        elif not c.taken or progress.begun(s, quest):
            return False
        if not chain.needs:
            c.rested.put_off(quest.name, until_ms=s.now + REST_MS)
    elif q.order >= FINISHED or any(words in q.heard for words in chain.finished) or _is_proven(s, quest):
        _finish(s, c, quest)
    else:
        return False
    c.name = ""
    return True
