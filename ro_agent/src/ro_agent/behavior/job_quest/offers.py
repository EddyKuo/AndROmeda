"""Hunting quests that can be done again and again (presets/exp_quests.json): which one is worth it now.

What a quest's monsters give is had anywhere, so the reward has to pay for the way there and back, and for hunting
something that may fall more slowly. Experience is reckoned by the table of the monsters and not by what the bar shows:
so it does not matter how much more of it a server gives, as long as it gives as much more for quests. Whether it does
is seen when a reward comes.
"""

from __future__ import annotations

import math

from ro_agent.behavior import company
from ro_agent.behavior.job_quest.state import Offers, Pace
from ro_agent.behavior.situation import SKILLED, Situation
from ro_agent.behavior.town import areas, goods, jobs, next_job, potions
from ro_agent.config.job_quests import EDEN, JobQuest, Reward, is_gathering
from ro_agent.config.routes import APART, EASY, MONEY
from ro_agent.engine.types import Quest
from ro_agent.rules.names import id_of

MINUTE = 60_000
# Without a time to wait of its own a quest is done once in so long, when the player wants all of them.
REST_MS = 20 * 60 * MINUTE
# After so long on a ground we know what it gives.
MEASURE_MS = 5 * MINUTE
# No hunt kills faster than this, however weak they are: one walks from one to the next.
KILL_MIN = 0.05
# Whoever gives the quest stands on the ground where we are: so long for both talks.
HERE_MIN = 1
# As long as our own pace is not known: so many of the monsters of our own ground fall in a minute.
USUAL_KILLS = 6
# After so long at it we look whether it was right to come. With nothing to compare it with, what takes longer than
# ``exp_quests.max_min`` is too hard.
LOOK_MS = 10 * MINUTE
# After so long among them it shows when ``RUIN_MIN`` minutes like these would cost more than the quest may.
GLANCE_MS, RUIN_MIN = MINUTE, 8
# Not one of them has fallen after so long among them: no need to look any longer.
NONE_MS = 4 * MINUTE
# Our skills work on so many of the monsters, or it is no ground for them.
MOST = 0.5
# The attack of the monsters of a map, as a share of our HP (``exp_quests.max_hit_pct``). Measured over 555 stays of the
# test characters, 60 hours in all: 4.8 deaths an hour from 0.06 to 0.10, 13.8 from 0.10 on. It rises all the way, there
# is no edge. No harder than our own ground by more than ``AS_HARD`` is all right as well.
AS_HARD = 1.1
# With so many that are too hard for us now, the others are as well. Seen live: a monk of level 80, badly geared,
# went from one to the next, seven in nine minutes: five deaths, 24,000 Zeny.
WARNED = 2
# What the server names as the next level's experience when there is no next level (job_exp.yml).
FULL = (0, 99_999_999, 999_999_999, 99_999_999_999, 999_999_999_999)
# Frames farther apart than this are a pause.
PAUSE_MS = 5_000
# Within this time after the talk the reward shows.
REWARD_MS = 2_000


def find(s: Situation) -> JobQuest | None:
    """The one to be done now. Asked once in each look (choice.py)."""
    known, o = s.profile.exp_quests.known, s.memory.offers
    if not known or s.frame.quests is None or {"quests", "bag"} & set(s.frame.unread) or s.me.map is None:
        return None
    _watch(s, o)
    o.seen_ms = s.now
    return known.get(_find(s, o))


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    if s.quest is None or s.quest.reward is None:
        return ""
    o, name = s.memory.offers, s.quest.name
    o.rests.put_off(name, until_ms=_later(s))
    o.name = ""
    return name


def _later(s: Situation) -> int:
    """What did not work out is left alone until then."""
    return s.now + round(s.config.exp_quests.try_again_hours * 60 * MINUTE)


def _find(s: Situation, o: Offers) -> str:
    if is_new_to_the_job(s):
        # What the job before was at is weighed again.
        o.name = ""
        return ""
    if not is_free(s):
        return ""
    known = s.profile.exp_quests.known
    if (quest := known.get(o.name)) is not None and _goes_on(s, o, quest):
        return o.name
    if quest is not None and _entry(s, quest.quests) is None and o.task.ms >= s.config.exp_quests.max_min * MINUTE:
        o.rests.put_off(o.name, until_ms=_later(s))
    o.name, o.taken, o.task = "", False, Pace()
    if s.memory.town.trip is None and not s.safe:
        return ""
    money = goods.worth(s)
    if len(o.rests.levels(above=s.me.base_level or 0)) >= WARNED:
        s.skip("討伐任務", f"已經有 {WARNED} 個太難，先升級或換好一點的裝備")
        return ""
    # These pay no money.
    offers = [
        (worth, quest)
        for quest in known.values()
        if money >= _from_zeny(s, quest) and (worth := _worth(s, o, quest)) > 0
    ]
    if offers:
        o.name = max(offers, key=lambda offer: offer[0])[1].name
    return o.name


def _anyway(s: Situation, quest: JobQuest) -> bool:
    """The player wants all of the Eden Group's done, also those that give less than our own ground."""
    rule = s.config.eden_quests
    return quest.family == EDEN and rule.enabled and rule.boards == "all"


def _from_zeny(s: Situation, quest: JobQuest) -> int:
    return s.config.eden_quests.from_zeny if _anyway(s, quest) else s.config.exp_quests.from_zeny


def is_free(s: Situation) -> bool:
    """For something that gives experience and no money."""
    plan = s.profile.training
    saves = plan is not None and plan.for_money
    return can_leave(s) and not saves and not is_full_grown(s) and not is_saving(s)


def is_full_grown(s: Situation) -> bool:
    """The highest level: experience is worth nothing any more."""
    return s.me.base_exp_next in FULL and s.me.job_exp_next in FULL


def is_saving(s: Situation) -> bool:
    """The levels for the next job are there, only its price is missing, and these quests pay none. Seen live: a
    merchant 70/50 with 1,800 Zeny took one on ein_fild06, where a blow is a third of his HP: two deaths."""
    return next_job.ripe(s) is not None


def can_leave(s: Situation) -> bool:
    """Alone, and with nothing else to see to."""
    plan, town = s.profile.training, s.memory.town
    if s.me.base_level is None or s.me.job_id is None or s.memory.company.part is not None or areas.follows(s):
        return False
    if company.may_form(s):
        return False
    # From the ground where only the money for the next job is earned a course is still brought to its end.
    if plan is not None and (plan.current is None or plan.current.endswith((EASY, *(APART.keys() - set(MONEY))))):
        return False
    return not town.stranded and town.job is None and jobs.due(s) is None and not goods.no_wing_home(s)


def is_new_to_the_job(s: Situation) -> bool:
    """The settings are still those of the job before, or no skill is learned yet to fight with. Seen live: a novice of
    Base 80 became a ninja, took a hunt on the way home and went at coyotes with a dagger: 14 minutes for three Job
    levels, 750 potions, one death. The same without the means for it, which are earned on an easy ground first."""
    plan = s.profile.training
    if s.no_spell_yet or s.broke or s.strength < (s.me.base_level or 0):
        return True
    if plan is None or s.me.job_id is None:
        return False
    stages = plan.of_job(s.me.job_id)
    return bool(stages) and plan.current not in {stage.name for stage in stages}


def _entry(s: Situation, quests: frozenset[int]) -> Quest | None:
    return next((entry for entry in s.frame.quests or () if entry.quest_id in quests), None)


def _count(quest: JobQuest) -> int:
    """0: only things are asked for."""
    hunts = (step for step in quest.steps if step.do == "gather")
    return max((sum(item.count for item in step.items if item.quest) for step in hunts), default=0)


def _left(s: Situation, quest: JobQuest) -> int:
    """So many are still to be killed. Some give several quests in one talk."""
    entries = [entry for entry in s.frame.quests or () if entry.quest_id in quest.quests]
    goals = (goal for entry in entries if not entry.complete for goal in entry.objectives)
    kills = sum(max(0, goal.need - goal.count) for goal in goals) if entries else _count(quest)
    brings = quest.reward.brings if quest.reward is not None else ()
    missing = [
        math.ceil(max(0, count - goods.have(s, item)) * 100 / chance) for item, count, chance in brings if chance > 0
    ]
    return max(kills, *missing, 0)


def _is_done(s: Situation, quest: JobQuest) -> bool:
    """Only to be handed in. The log says nothing of a quest that only wants something brought."""
    entries = [entry for entry in s.frame.quests or () if entry.quest_id in quest.quests]
    return bool(entries) and all(e.complete or not e.objectives for e in entries) and _left(s, quest) == 0


def _resting(s: Situation, reward: Reward) -> bool:
    """It cannot be had again yet."""
    if not reward.again:
        return False
    entry = _entry(s, frozenset({reward.again}))
    return entry is not None and (entry.ends_at_ms is None or entry.ends_at_ms > s.now)


def _has_another(s: Situation, reward: Reward) -> bool:
    """One of those of the same giver is in the log, of which one may be had at a time. When its time is over, it is
    struck off by whoever is asked for a new one."""
    if not any(entry.quest_id in reward.shares for entry in s.frame.quests or ()):
        return False
    since = _entry(s, frozenset({reward.again})) if reward.again else None
    return since is None or since.ends_at_ms is None or since.ends_at_ms > s.now


def _worth(s: Situation, o: Offers, quest: JobQuest) -> float:
    """How much more it gives than our own ground, as a factor. 0: not enough, or it cannot be had now."""
    reward, level, begun = quest.reward, s.me.base_level or 0, _entry(s, quest.quests) is not None
    assert reward is not None
    anyway = _anyway(s, quest)
    if level < reward.levels[0] or o.rests.why_not(quest.name, s.now, level) or not _is_open(s, quest):
        return 0
    if anyway and s.memory.chains.rested.why_not(quest.name, s.now):
        return 0
    if begun and _is_outgrown(s, quest):
        return 0
    if not begun and _has_another(s, reward):
        # Its giver has nothing for us before the other one is handed in.
        return 0
    above = _average(reward, 0) - level
    if not begun and (_resting(s, reward) or level > reward.levels[1] or above > _most_above(s)):
        return 0
    if not _strikes_there(s, o, reward) or _deadly(s, o, reward):
        return 0
    here = areas.on_ground(s) and s.here == reward.map
    way = HERE_MIN if here else reward.way_min
    left, each = _left(s, quest), _each(s, reward)
    if o.own.ms >= MEASURE_MS and o.own.rate:
        rate = o.own.rate
    elif (usual := _usual(s, o)) > 0:
        rate = usual
    else:
        return reward.base / (way + left)
    minutes = way + left * max(KILL_MIN, each / rate * _tougher(s, o, reward, each))
    factor = (reward.base * o.bonus + left * each) / minutes / rate
    return factor if anyway or factor * 100 >= 100 + s.config.exp_quests.better_by_pct else 0


def _is_open(s: Situation, quest: JobQuest) -> bool:
    """The piece of a story is done without which its giver has nothing for us. Whoever has the quest, or the time to
    wait for it, has done that piece."""
    reward, done = quest.reward, s.memory.chains.finished
    assert reward is not None
    if done | s.profile.stories_done >= {*reward.after}:
        return True
    if _entry(s, quest.quests) is None and not _resting(s, reward):
        return False
    done |= {*reward.after}
    return True


def _is_outgrown(s: Situation, quest: JobQuest) -> bool:
    """One that was begun is done to the end, but not by who is so far above its levels by now; only the reward is still
    fetched. Seen live: a soul ascetic of Base 200 went back to the coyotes of a quest for Base 90 to 115, taken as a
    soul reaper."""
    reward, done = quest.reward, _is_done(s, quest)
    most = s.config.exp_quests.outgrown_levels
    return reward is not None and not done and (s.me.base_level or 0) > reward.levels[1] + most


def _most_above(s: Situation) -> int:
    """Without the skills of the job only what is no stronger than we are. Seen live: a blacksmith 86/1 with the axe of
    a novice went to ra_fild04, and was dead twice within a minute."""
    return s.config.exp_quests.levels_above if (s.me.job_level or 0) >= SKILLED else 0


def _strikes_there(s: Situation, o: Offers, reward: Reward) -> bool:
    """Not from a ground where our skills work to one where they do not: the pace would be another. Seen live: a high
    priest with Heal and Turn Undead left the undead for a hunt of moles, and hit one of them with its staff for five
    minutes."""
    elements = s.profile.exp_quests.elements
    ours = [elements.get(mob, "") for mob in o.prey]
    theirs = [element for element, row in zip(reward.elements, reward.mobs, strict=False) for _ in range(row[2])]
    return _struck(s, ours) < MOST or _struck(s, theirs) >= MOST


def _deadly(s: Situation, o: Offers, reward: Reward) -> bool:
    """The levels do not say how hard they strike, nor how much we can take: a dancer has half the HP of a priest."""
    if not reward.bodies or not s.me.max_hp:
        return False
    book, own = s.profile.exp_quests, 0.0
    if ours := [book.bodies[mob][1] for mob in o.prey if mob in book.bodies]:
        own = sum(ours) / len(ours)
    total = sum(mob[2] for mob in reward.mobs)
    theirs = sum(attack * mob[2] for (_, attack), mob in zip(reward.bodies, reward.mobs, strict=True)) / max(1, total)
    return theirs > max(s.config.exp_quests.max_hit_pct * s.me.max_hp / 100, AS_HARD * own)


def _tougher(s: Situation, o: Offers, reward: Reward, each: float) -> float:
    """How much more HP must be struck off there for the same experience. Seen live: an arch bishop needed 100 seconds
    for each monster that gives twice as much as those before, and has four times the HP."""
    book, level = s.profile.exp_quests, s.me.base_level or 0
    ours = [(book.bodies[mob][0], *book.mobs[mob]) for mob in o.prey if mob in book.bodies and mob in book.mobs]
    given = sum(exp * book.share(of - level) for _, of, exp in ours)
    if not reward.bodies or given <= 0 or each <= 0:
        return 1
    total = sum(mob[2] for mob in reward.mobs)
    hp = sum(hp * mob[2] for (hp, _), mob in zip(reward.bodies, reward.mobs, strict=True)) / max(1, total)
    return max(1.0, (hp / each) / (sum(row[0] for row in ours) / given))


def _struck(s: Situation, elements: list[str]) -> float:
    """The share of these that a learned skill of the plan may be used on."""
    learned = {skill.skill_id for skill in s.frame.skills if skill.level > 0}
    rules = [r for r in s.config.attack_skills if id_of(s.profile.names, "skill", r.skill) in learned]
    if not rules or not elements or any(not rule.target_elements for rule in rules):
        return 1
    reached = {element for rule in rules for element in rule.target_elements}
    return sum(element in reached for element in elements) / len(elements)


def _usual(s: Situation, o: Offers) -> float:
    """What our own ground should give in a minute, by the monsters that we hunt there."""
    book, level = s.profile.exp_quests, s.me.base_level or 0
    given = [exp * book.share(of - level) for of, exp in (book.mobs[mob] for mob in o.prey if mob in book.mobs)]
    return USUAL_KILLS * sum(given) / len(given) if given else 0


def _average(reward: Reward, at: int) -> float:
    return sum(mob[at] * mob[2] for mob in reward.mobs) / max(1, sum(mob[2] for mob in reward.mobs))


def _each(s: Situation, reward: Reward) -> float:
    """What one of its monsters gives us, by the table."""
    book, level = s.profile.exp_quests, s.me.base_level or 0
    rows = tuple((mob, exp * (1 if reward.flat else book.share(mob - level)), n) for mob, exp, n in reward.mobs)
    return sum(exp * n for _, exp, n in rows) / max(1, sum(n for *_, n in rows))


def ran_dry(s: Situation) -> None:
    """All potions went at one of these soon after we came."""
    o = s.memory.offers
    quest = s.profile.exp_quests.known.get(o.name)
    if quest is not None and is_gathering(s.profile.name):
        if _is_done(s, quest) and not o.task.spared:
            # Seen live: fifteen gasters, ten powders and the rare one were together, and with new potions the ranger
            # went home and laid all of it into the storage. Once more, only to hand it in.
            o.task.spared = True
            return
        o.rests.put_off(o.name, level=(s.me.base_level or 0) + s.config.exp_quests.again_after_levels)


def _is_ruinous(s: Situation, o: Offers) -> bool:
    """Seen at a glance. Seen live: a smith of level 80 drank 480 orange potions, 24,000 Zeny, in the first four minutes
    at one of these, in which nobody looked yet."""
    if o.task.ms < GLANCE_MS:
        return False
    return o.task.costs * RUIN_MIN * 100 > s.config.exp_quests.potion_zeny_pct * (goods.worth(s) + o.potions)


def _goes_on(s: Situation, o: Offers, quest: JobQuest) -> bool:
    reward, entry, rule = quest.reward, _entry(s, quest.quests), s.config.exp_quests
    assert reward is not None
    if o.rests.why_not(quest.name, s.now, s.me.base_level or 0):
        return False
    if _is_outgrown(s, quest):
        return False
    if entry is None and _has_another(s, reward):
        # Some givers draw lots: this is not the one that we have asked for, but it is ours now.
        return False
    if entry is None:
        if o.taken and not reward.again:
            # Handed in. Those without a time to wait are done once a day, when all are wanted.
            s.memory.chains.rested.put_off(quest.name, until_ms=s.now + REST_MS)
            return False
        # Its giver may first want something brought to him: not for ever.
        o.taken = False
        return not _resting(s, reward) and o.task.ms < rule.max_min * MINUTE
    if not o.taken:
        o.taken, o.task = True, Pace()
    done = sum(goal.count for goal in entry.objectives)
    complete = _is_done(s, quest)
    if not complete and _is_ruinous(s, o):
        s.skip(quest.goal, f"每分鐘要喝掉 {o.task.costs:,.0f} Zeny 的藥水，那裡的怪太痛，先不做")
        o.rests.put_off(quest.name, level=(s.me.base_level or 0) + rule.again_after_levels)
        return False
    if complete or o.task.ms < NONE_MS or (done and o.task.ms < LOOK_MS and not o.task.drunk):
        return True
    left = _left(s, quest)
    minutes = left * o.task.ms / MINUTE / done if done else rule.max_min + 1
    # These quests pay no money. Seen live: an oboro of Base 143 in dic_dun01 drank 156 of 1,500 Zeny in nine minutes,
    # had 9,000 Zeny left of 231,000, and died there.
    if o.task.costs * minutes * 100 > rule.potion_zeny_pct * (goods.worth(s) + o.potions):
        s.skip(quest.goal, f"每分鐘要喝掉 {o.task.costs:,.0f} Zeny 的藥水，錢不夠打完，先不做")
        o.rests.put_off(quest.name, until_ms=_later(s))
        return False
    if o.task.ms < LOOK_MS and done:
        return True
    if o.own.ms >= MEASURE_MS and o.own.rate and not _anyway(s, quest):
        pays = (reward.base * o.bonus + left * _each(s, reward)) / max(1, minutes) >= o.own.rate
    else:
        pays = minutes <= rule.max_min
    if not pays:
        s.skip(quest.goal, "比自己練功還慢，先不做")
        o.rests.put_off(quest.name, until_ms=_later(s))
    return pays


# --- what the grounds give ------------------------------------------------------------------------


def _watch(s: Situation, o: Offers) -> None:
    gone = s.now - o.seen_ms if 0 <= o.seen_ms <= s.now else PAUSE_MS + 1
    tasked = is_gathering(s.profile.name)
    if not tasked:
        plan = s.profile.training
        ground = (plan.current if plan is not None else None) or str(s.config.lock_map.map)
        if ground != o.ground:
            o.ground, o.own = ground, Pace()
            rules = s.profile.settings.monsters.rules
            o.prey = tuple(key for key, rule in rules.items() if rule.policy == "attack" and isinstance(key, int))
    hunting = areas.on_ground(s) and s.memory.town.trip is None
    pace = (o.task if tasked and o.name else None if tasked else o.own) if hunting else None
    before, o.potions = o.potions, _potions(s)
    if pace is not None and gone <= PAUSE_MS:
        pace.ms += gone
        pace.drunk += max(0, before - o.potions)
    exp = _killed(s, o, pace is not None)
    if pace is not None:
        pace.exp += exp
    _reward(s, o, exp)
    deaths = s.context.counters.get("deaths", 0)
    # Died at one, or a blow took so much of our HP: it is too hard until so many levels later, and each time so many
    # more. Seen live: with 12,000 HP on ice_d03_i, where a blow takes 8,000, back again after the first death.
    rule = s.config.exp_quests
    hard = hunting and s.memory.worst_hit() * 100 >= rule.hard_blow_pct * (s.me.max_hp or math.inf)
    level = s.me.base_level or 0
    if tasked and o.name and (deaths > o.deaths or hard) and level >= o.rests.about(o.name).level:
        o.rests.put_off(o.name, level=level + rule.again_after_levels * o.rests.once_more(o.name))
    o.deaths = deaths


def _potions(s: Situation) -> int:
    """What those in the bag cost."""
    prices = potions.prices(s)
    return sum(item.amount * prices.get(item.item_id, 0) for item in s.frame.bag)


def _killed(s: Situation, o: Offers, counts: bool) -> float:
    """What has fallen since we last looked was worth so much."""
    book, level, total = s.profile.exp_quests, s.me.base_level or 0, 0.0
    counters = s.context.counters
    if counters.get("kills", 0) == o.killed.get("kills", 0):
        return 0.0
    for name, amount in counters.items():
        kind, _, mob = name.partition(":")
        if kind == "kills" and (new := amount - o.killed.get(name, 0)) > 0:
            o.killed[name] = amount
            if counts and mob.isdecimal() and int(mob) in book.mobs:
                of, exp = book.mobs[int(mob)]
                total += new * exp * book.share(of - level)
    return total


def _reward(s: Situation, o: Offers, exp: float) -> None:
    """What the bar shows, for kills and for a reward. Within one level only: at its end some of it is lost."""
    if s.me.base_level is None or s.me.base_exp is None:
        return
    now, quest = (s.me.base_level, s.me.base_exp), s.profile.exp_quests.known.get(o.name)
    entry = _entry(s, quest.quests) if quest is not None else None
    if entry is not None:
        if not entry.complete:
            o.before = None
        elif s.frame.dialog is None or not s.frame.dialog.open:
            assert quest is not None and quest.reward is not None
            o.before, o.due, o.handed_ms = now, quest.reward.base, None
    elif o.before is not None:
        o.handed_ms = s.now if o.handed_ms is None else o.handed_ms
        gained = now[1] - o.before[1]
        if now[0] == o.before[0] and gained > 0 and o.shown > 0 and o.table > 0:
            o.bonus = gained / o.due / (o.shown / o.table)
            o.before = None
        elif now[0] != o.before[0] or s.now - o.handed_ms > REWARD_MS:
            o.before = None
        o.had = now
        return
    if o.had is not None and o.had[0] == now[0] and not (entry is not None and entry.complete):
        o.shown += max(0, now[1] - o.had[1])
        o.table += exp
    o.had = now
