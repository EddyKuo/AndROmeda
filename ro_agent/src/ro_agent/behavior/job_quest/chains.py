"""The quests of the Eden Group that are more than a hunt (presets/eden_quests.json): the courses that give equipment,
the tutorials, the story that opens other quests, and errands that can be run every day. Which one is done now, and when
one is left. ``eden_quests`` turns them on, or a piece of the gear list that a course gives (town/gear_goals.py); the
hunts of the boards are for offers.py. Those that bring what a piece is paid with (``token``) are done for the list
only, whoever gives them.

And after them the stories of the episodes (presets/story_quests.json), chapter by chapter and in pieces, each with the
limits of ``story_quests``, which turns them on.

They come after the quests for a job and for a skill, and before those for experience.
"""

from __future__ import annotations

from ro_agent.behavior import ground_risk
from ro_agent.behavior.job_quest import offers, progress, rewards, wear
from ro_agent.behavior.job_quest.state import Chains
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import gear_goals, goods
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import CHAPTER, FINISHED, STORY, JobQuest
from ro_agent.config.models import EdenQuests, StoryQuests
from ro_agent.config.plan_name import PlanName
from ro_agent.rules import map_names

MINUTE = 60_000
# One that is still open so many levels later runs away from nobody: it waits until the way there is safe enough.
OPEN_LEVELS = 20
# One that has no time to wait of its own, once a day all the same.
REST_MS = 20 * 60 * MINUTE
# Frames farther apart than this are a pause.
PAUSE_MS = 5_000


def find(s: Situation, *, arming: bool = False) -> JobQuest | None:
    """The one to be done now. Asked once in each look (choice.py). ``arming``: only for gear, before the quest for the
    job goes on. Seen live: a high wizard 99/70 hunted for the stones of the warlocks with the staff of Base 12, and
    died four times; the Eden Group had a better one, a coat, a cloak and shoes for him, for nothing."""
    c = s.memory.chains
    c.arming = arming
    gone, c.seen_ms = s.now - c.seen_ms, s.now
    return _named(s, _find(s, c, gone if 0 <= gone <= PAUSE_MS else 0))


def is_done(s: Situation, name: str) -> bool:
    """A piece of a story, by us or by the player before."""
    return name in s.memory.chains.finished or name in s.profile.stories_done


def _named(s: Situation, name: str) -> JobQuest | None:
    return s.profile.eden_quests.get(name) or s.profile.story_quests.get(name)


def _rule(s: Situation, quest: JobQuest | None) -> EdenQuests | StoryQuests:
    ours = quest is not None and quest.family == STORY
    return s.config.story_quests if ours else s.config.eden_quests


def _begun(s: Situation, quest: JobQuest) -> bool:
    """What the piece before has left in the log is no beginning yet: the others may still go before this one. A daily
    round that the piece before went through as well is another matter once that is over. Seen live: all of its quests
    were also those of the story, so it never counted as begun nor as done, and its giver was asked three times more."""
    chain = quest.chain
    assert chain is not None
    ours = quest.quests - chain.left
    if chain.repeats and not ours and all(is_done(s, first) for first in chain.after):
        ours = quest.quests - {chain.again}
    return _is_inside(s, quest) or any(entry.quest_id in ours for entry in s.frame.quests or ())


def _is_inside(s: Situation, quest: JobQuest) -> bool:
    """Of a private instance that is open to everybody no quest tells that we are at it: only that we are in there."""
    return "@" in s.here and any(step.when.map == s.here and not step.when.quests for step in quest.steps)


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    if s.quest is None or s.quest.chain is None:
        return ""
    # Where we thought to be may have been wrong. Next time its people are asked anew.
    s.memory.paid.pop(s.quest.job, None)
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
    c.rests.put_off(name, until_ms=s.now + round(_rule(s, _named(s, name)).try_again_hours * 60 * MINUTE))
    c.name = ""


def _find(s: Situation, c: Chains, gone: int) -> str:
    if not (s.profile.eden_quests or s.profile.story_quests) or _is_unread(s):
        return ""
    quest = _named(s, c.name)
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
    c.taken = c.taken or _begun(s, quest)
    rule, died = _rule(s, quest), s.context.counters.get("deaths", 0) - c.deaths
    risk = _risk(s, quest) if died else ""
    if died >= rule.max_deaths or risk:
        s.skip(quest.goal, f"已經倒下 {died} 次，{risk and f'{risk}，'}升 {rule.again_after_levels} 級再試")
        c.rests.put_off(quest.name, level=(s.me.base_level or 0) + rule.again_after_levels)
        c.name = ""
        return ""
    if c.ms >= rule.max_min * MINUTE:
        s.skip(quest.goal, f"花了 {c.ms // MINUTE} 分鐘還沒做完，先回去練功，晚一點再試")
        _leave(s, c, quest.name)
        return ""
    return quest.name


def _next(s: Situation, c: Chains) -> JobQuest | None:
    """One that was begun goes first, then as they are written."""
    if s.memory.town.trip is None and not s.safe:
        return None
    money, known = goods.worth(s), (*s.profile.eden_quests.values(), *s.profile.story_quests.values())
    ready = [quest for quest in known if money >= _rule(s, quest).from_zeny and _may_be_done(s, c, quest)]
    # After a restart the settings tell that we were at it.
    at_it = PlanName.parse(s.profile.name).sought
    return next((q for q in ready if (at_it and at_it.startswith(q.name)) or _begun(s, q)), None) or next(
        (q for q in ready if not _is_too_late(s, q)), None
    )


def _is_wanted(s: Situation, quest: JobQuest) -> bool:
    """What was begun is brought to its end. Seen live: a hunter became 99/50 with the last monster of a course, and
    went home instead of to the instructor for the better bow."""
    assert quest.chain is not None
    if s.memory.chains.arming:
        return quest.chain.kind == "gear"
    if _begun(s, quest):
        return True
    # On the last level experience is worth nothing any more; gear is, and the maps that a story opens.
    lasting = quest.chain.kind in ("gear", "craft", "token", CHAPTER)
    return not offers.is_saving(s) and (lasting or not offers.is_full_grown(s))


def _has_a_way_in(s: Situation, quest: JobQuest) -> bool:
    """Of some pieces nobody has to be asked for the first quest: the game puts it into the log when enough else is
    done, and until then none of their steps fits. Others are open as long as another errand rests."""
    return progress.begun(s, quest) or any(
        step.when.no_quest or not step.when.quests or progress.holds(s, step.when) for step in quest.steps
    )


def _is_too_late(s: Situation, quest: JobQuest) -> bool:
    """For what it gives itself. A later piece that waits for it, and is not too late, wants it all the same."""
    assert quest.chain is not None
    if (s.me.base_level or 0) <= quest.chain.levels[1]:
        return False
    return not any(
        later.chain is not None
        and quest.name in later.chain.after
        and not is_done(s, later.name)
        and not _is_too_late(s, later)
        for later in s.profile.story_quests.values()
    )


def _may_be_done(s: Situation, c: Chains, quest: JobQuest) -> bool:
    chain, level = quest.chain, s.me.base_level or 0
    assert chain is not None
    if level < chain.levels[0] or is_done(s, quest.name):
        return False
    # A quest of its own in the log: whoever has it has been through what comes before, whatever we remember.
    if not _begun(s, quest) and not all(is_done(s, first) for first in chain.after):
        return False
    if quest.family == STORY and not _has_a_way_in(s, quest):
        return False
    if c.rests.why_not(quest.name, s.now, level) or c.rested.why_not(quest.name, s.now):
        return False
    if (quest.before and s.me.job_id not in quest.before) or not _is_wanted(s, quest):
        return False
    if _is_proven(s, quest):
        # Somebody has done it before we came.
        _finish(s, c, quest)
        return False
    if (s.me.zeny or 0) < quest.zeny:
        return False
    # Seen live: three of six certificates were handed in, and after the next trip to the shops the story was over.
    under_way = quest.family == STORY and _begun(s, quest)
    if not under_way and any(count(s.frame.bag, item) < amount for item, amount in chain.needs):
        return False
    if level_wanted := _weapon_lacked(s, quest):
        s.skip(quest.goal, f"中途要拿武器等級 {level_wanted} 的武器，身上沒有現在能用的")
        return False
    listed = chain.kind in ("gear", "token")
    wanted = not listed or _begun(s, quest) or gear_goals.wants_course(s, quest.name)
    if not wanted:
        if not s.config.eden_quests.enabled or chain.kind == "token":
            return False
        if not rewards.are_better(s, chain.gifts):
            s.skip(quest.goal, "身上的裝備已經比較好")
            return False
    if risk := _risk(s, quest):
        more = _rule(s, quest).again_after_levels
        s.skip(quest.goal, f"{risk}，升 {more} 級再看")
        c.rests.put_off(quest.name, level=level + more)
        return False
    if not chain.repeats:
        return True
    # In Mora the time to wait begins with the task itself: whoever still has that is at it. Of an instance at its door.
    own = quest.quests - chain.left - {chain.again}
    log = s.frame.quests or ()
    rests = any(entry.quest_id == chain.again and _rests(s, entry.ends_at_ms) for entry in log)
    if rests and not _is_inside(s, quest) and not any(entry.quest_id in own for entry in log):
        return False
    if chain.kind == "token":
        return True
    if chain.kind == "craft":
        return any(item.item_id in chain.carded and not item.has_cards for item in s.frame.bag)
    rule = _rule(s, quest)
    every = s.config.story_quests.errands if quest.family == STORY else s.config.eden_quests.boards
    return every == "all" or chain.base * 100 >= rule.worth_pct * (s.me.base_exp_next or 0)


def _weapon_lacked(s: Situation, quest: JobQuest) -> int:
    """The level of a weapon that is asked for on the way, and we have none of it. Such weapons are in no shop, so there
    is nothing to begin with. 0: nothing is missing."""
    return next((level for level in progress.weapon_levels(s, quest) if not wear.of_level(s, level)), 0)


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


def _next_time(s: Situation, quest: JobQuest) -> int:
    """Some can be had again after an hour or two; else the next day."""
    assert quest.chain is not None
    ends = (entry.ends_at_ms for entry in s.frame.quests or () if entry.quest_id == quest.chain.again)
    return min([s.now + REST_MS, *(end for end in ends if end is not None and end > s.now)])


def _is_proven(s: Situation, quest: JobQuest) -> bool:
    chain = quest.chain
    assert chain is not None
    return any(count(s.frame.bag, item) for item in chain.proof) or any(
        entry.quest_id in chain.logged for entry in s.frame.quests or ()
    )


def _finish(s: Situation, c: Chains, quest: JobQuest) -> None:
    """And with it the other courses of the same step: they give the same, and nobody gets it twice. Of a story all that
    comes before it."""
    assert quest.chain is not None
    group = quest.chain.group
    s.memory.paid.pop(quest.job, None)
    c.finished.add(quest.name)
    todo = [*quest.chain.after] if quest.family == STORY else []
    while todo:
        if (name := todo.pop()) not in c.finished:
            c.finished.add(name)
            before = s.profile.story_quests.get(name)
            todo += before.chain.after if before is not None and before.chain is not None else ()
    c.finished |= {
        other.name for other in s.profile.eden_quests.values() if group and other.chain and other.chain.group == group
    }


def _has_to_tell(s: Situation, quest: JobQuest) -> bool:
    """Nothing is left of it in the log, and whoever gave it waits to hear so: its file has a step for no quest at the
    ``order`` that we have come to. Seen live: five bags of cookies were brought round, and nobody went back to Jana."""
    order = s.memory.quest.order or s.memory.paid.get(quest.job, 0)
    return order > 0 and any(step.when.no_quest and order in step.when.orders for step in quest.steps)


def _is_over(s: Situation, c: Chains, quest: JobQuest, *, talking: bool) -> bool:
    """And written down, so that nobody has to be asked again."""
    q, chain = s.memory.quest, quest.chain
    assert chain is not None
    if q.job != quest.job or talking:
        return False
    if chain.repeats:
        # What only takes things and gives something for them is over when they are gone. Of what stands in the log the
        # first talk may take them.
        if chain.needs and not quest.quests - chain.left:
            if all(count(s.frame.bag, item) >= amount for item, amount in chain.needs):
                return False
        elif not c.taken or _begun(s, quest) or _has_to_tell(s, quest):
            return False
        else:
            s.memory.paid.pop(quest.job, None)
            c.rested.put_off(quest.name, until_ms=_next_time(s, quest))
    elif q.order >= FINISHED or any(words in q.heard for words in chain.finished) or _is_proven(s, quest):
        _finish(s, c, quest)
    else:
        return False
    c.name = ""
    return True
