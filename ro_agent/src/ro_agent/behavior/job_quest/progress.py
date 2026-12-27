"""How far a quest has come, as this frame shows it."""

from __future__ import annotations

from ro_agent.behavior.job_quest import lessons, offers
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import jobs
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import JobQuest, Material, QuestStep, When

# What the Kafra takes for opening the storage a few times, before a quest is begun that costs all that we have.
FEES = 1_000
# The same for a quest that asks for no more than the fare home. With 1,201 Zeny of 1,200 an archer set out, paid 40 for
# the storage and went back to the hunt.
TIDY_FEES = 100
# Left for the ways after a fight for which all is spent on potions (Material.foe). Seen live: a stalker with 27 Zeny
# hunted for the money for a wing home two minutes before the end of the quest.
FOE_LEAVES = 6_000


def current(s: Situation) -> JobQuest | None:
    """The quest to be done now: for the next job, else for a skill, else one that is done for its experience."""
    return _for_a_job(s) or lessons.current(s) or offers.current(s)


def _for_a_job(s: Situation) -> JobQuest | None:
    at = jobs.ripe(s)
    quest = None if at is None else jobs.quest_for(s, s.config.job_change[at])
    if quest is not None and s.now < s.memory.put_off.get(quest.job, (0, 0))[1]:
        s.skip(quest.goal, "上次卡住了，先練功，晚一點再試", s.where("job_change", at or 0))
        return None
    if quest is None or s.frame.quests is None or under_way(s, quest):
        return quest
    # Hunting goes on until there is enough.
    if (wanted := _price(s, quest)) > (s.me.zeny or 0):
        text = f"任務要買東西，先存到 {wanted} Zeny，現在有 {s.me.zeny or 0}"
    elif short := awaited(s):
        text = f"要先有{'、'.join(f'{item.name} {item.count} 個' for item in short)}，請放在背包或倉庫"
    else:
        return quest
    s.skip(quest.goal, text, s.where("job_change", at or 0))
    return None


def _price(s: Situation, quest: JobQuest) -> int:
    """What is never to be spent comes on top."""
    q, cost, paid = s.memory.quest, quest.zeny, sum(step.cost for step in quest.steps)
    if paid and q.tidied and q.job == quest.job:
        # The fees have been paid out of the rest. Seen live: 1,288,002 Zeny, 40 of them for the storage, and it went
        # back to the hunt.
        cost = paid
    cost += quest.fare_home + _tidy_fees(s, quest)
    return cost + s.config.town_service.min_zeny_reserve if cost else 0


def _tidy_fees(s: Situation, quest: JobQuest) -> int:
    """What the storage takes before the quest is begun, where its price has no room for it."""
    q = s.memory.quest
    if not quest.fare_home or (q.tidied and q.job == quest.job) or any(step.cost for step in quest.steps):
        return 0
    return TIDY_FEES


def saving(s: Situation) -> bool:
    """Only the money is missing before a quest can be begun, or for what it wants from a shop now: none of it goes for
    what we can do without."""
    if s.memory.quest.earning:
        return True
    quest = ripe(s)
    if quest is None:
        return False
    if not under_way(s, quest):
        return _price(s, quest) > (s.me.zeny or 0)
    found = None if unread(s) else next_step(s, quest)
    if found is None:
        return False
    trial = found[1].gear_up > 0 or found[1].do == "wait"
    return _still_to_pay(s, found[1]) > 0 or (trial and s.memory.town.trial_zeny > (s.me.zeny or 0))


def _still_to_pay(s: Situation, step: QuestStep) -> int:
    """What is still to be bought that no monster has."""
    return sum(
        item.shop.price * (item.count - count(s.frame.bag, item.item))
        for item in step.items
        if item.shop is not None and not item.places and count(s.frame.bag, item.item) < item.count
    )


def saves_up(s: Situation) -> bool:
    """The next job costs more than we have, also when its level is still far away: 1,285,000 for the rebirth."""
    if saving(s):
        return True
    at = jobs.following(s)
    quest = None if at is None else jobs.quest_for(s, s.config.job_change[at])
    return quest is not None and not under_way(s, quest) and _price(s, quest) > (s.me.zeny or 0)


def missing(s: Situation) -> int:
    """How much more the next job costs than we have."""
    if wanted := s.memory.quest.earning:
        # Without it the loot went into the storage as soon as there were 30,000 Zeny, and 75,000 were wanted.
        return max(0, wanted - (s.me.zeny or 0))
    at = jobs.following(s)
    quest = None if at is None else jobs.quest_for(s, s.config.job_change[at])
    return 0 if quest is None or under_way(s, quest) else max(0, _price(s, quest) - (s.me.zeny or 0))


def put_by(s: Situation) -> int:
    """What the quest of the next job asks us to have saved, as far as we should have come with it by now."""
    at = jobs.following(s)
    entry = s.config.job_change[at] if at is not None else None
    quest = jobs.quest_for(s, entry) if entry is not None else None
    if entry is None or quest is None or not quest.zeny:
        return 0
    level, wanted = s.me.job_level, jobs.level_of(s, entry)
    return quest.zeny if level is None or level >= wanted else quest.zeny * level // wanted


def set_aside(s: Situation) -> int:
    """What the quest wants us to have, once we have it: a round of supplies on the way there would send us back to
    save again, and so on for ever. The fare home stays with us to the end. Seen live: an assassin with 723 Zeny flew to
    the new save point in Morroc and walked home by way of Comodo and Alberta, twelve minutes."""
    quest = ripe(s)
    if quest is None:
        return 0
    if under_way(s, quest):
        if s.memory.quest.foe is not None:
            return min(FOE_LEAVES, s.me.zeny or 0)
        # Seen live: a ninja had 60,548 Zeny, 25,000 of them for metal, and threw 23,270 away on knives before it went.
        kept = quest.fare_home + sum(step.cost for step in quest.steps if _is_ahead(s, quest, step))
        return kept if kept <= (s.me.zeny or 0) else min(quest.fare_home, s.me.zeny or 0)
    fees = _tidy_fees(s, quest)
    if (s.me.zeny or 0) < quest.zeny + quest.fare_home + fees:
        return 0
    # Seen live: a gunslinger came to town with 9,276 Zeny, went round four shops, and lacked 109 of the 2,000 then.
    return quest.fare_home + fees + quest.zeny + (FEES if any(step.cost for step in quest.steps) else 0)


def _is_ahead(s: Situation, quest: JobQuest, step: QuestStep) -> bool:
    """It comes next, or only with a later quest than those in the log."""
    if not step.cost or unread(s):
        return False
    own = [entry.quest_id for entry in s.frame.quests or () if entry.quest_id in quest.quests]
    if own and step.when.quests and max(own) < min(step.when.quests):
        return True
    found = next_step(s, quest)
    return found is not None and found[1] is step


def ripe(s: Situation) -> JobQuest | None:
    at = jobs.ripe(s)
    return None if at is None else jobs.quest_for(s, s.config.job_change[at])


def awaited(s: Situation) -> list[Material]:
    """What is missing before the quest can be begun, though there is money enough."""
    quest = ripe(s)
    if quest is None or unread(s) or under_way(s, quest) or quest.zeny > (s.me.zeny or 0):
        return []
    return [item for item in quest.awaits if count(s.frame.bag, item.item) < item.count]


def to_fetch(s: Situation) -> tuple[Material, ...]:
    """What only the player can give us, and is needed now: the storage may have it."""
    quest = ripe(s)
    if quest is None or unread(s):
        return ()
    if not under_way(s, quest):
        return quest.awaits
    found = next_step(s, quest)
    return tuple(item for item in found[1].items if not item.places and item.shop is None) if found else ()


def unread(s: Situation) -> bool:
    """An empty quest log would look like the very beginning."""
    return s.frame.quests is None or bool({"quests", "bag"} & set(s.frame.unread)) or s.me.map is None


def begun(s: Situation, quest: JobQuest) -> bool:
    return any(entry.quest_id in quest.quests for entry in s.frame.quests or ())


def under_way(s: Situation, quest: JobQuest) -> bool:
    """Also before anything stands in the quest log: the start has been paid for, or is in the talk that is open."""
    q = s.memory.quest
    return begun(s, quest) or (q.job == quest.job and (q.order > 0 or q.talk is not None))


def next_step(s: Situation, quest: JobQuest) -> tuple[int, QuestStep] | None:
    """The first one that fits."""
    return next(((at, step) for at, step in enumerate(quest.steps) if _holds(s, quest, step.when)), None)


def due(s: Situation) -> QuestStep | None:
    quest = current(s)
    found = None if quest is None or unread(s) else next_step(s, quest)
    return None if found is None else found[1]


def is_bare(s: Situation) -> bool:
    """All of what we wear goes into the storage now (``bare``): nothing is put on."""
    return (step := due(s)) is not None and step.bare is not None


def is_light(s: Situation) -> bool:
    """What comes now is done with nothing but what the quest has given."""
    return (step := due(s)) is not None and (step.bare is not None or step.light)


def _holds(s: Situation, quest: JobQuest, when: When) -> bool:
    if when.no_quest and begun(s, quest):
        return False
    if when.guess and not may_be(s, when.guess):
        return False
    if when.quests and not any(entry.quest_id in when.quests for entry in s.frame.quests or ()):
        return False
    if when.timer and (time_left(s, when.quests) > 0) != (when.timer == "running"):
        return False
    if when.hunted and not all(entry.complete for entry in s.frame.quests or () if entry.quest_id in when.quests):
        return False
    if when.heard and not any(part in s.memory.quest.heard for part in when.heard):
        return False
    here = (s.me.map or "").casefold()
    if (when.map and here != when.map) or (when.not_map and here == when.not_map):
        return False
    if when.areas and not (s.me.cell and any(within(area, s.me.cell) for area in when.areas)):
        return False
    if when.orders and s.memory.quest.order not in when.orders:
        return False
    on = s.me.statuses or ()
    if (when.status and when.status not in on) or (when.not_status and when.not_status in on):
        return False
    for item_id, refine in when.refined:
        if not any(item.item_id == item_id and (item.refine or 0) >= refine for item in s.frame.bag):
            return False
    if (s.me.zeny or 0) < when.zeny:
        return False
    bag = s.frame.bag
    return (
        all(count(bag, item) >= amount for item, amount in when.has)
        and (not when.has_any or any(count(bag, item) >= amount for item, amount in when.has_any))
        and all(count(bag, item) < amount for item, amount in when.lacks)
    )


def time_left(s: Situation, quests: tuple[int, ...]) -> int:
    """Milliseconds until the time of these is over. 0: it is, or they have none."""
    ends = [entry.ends_at_ms for entry in s.frame.quests or () if entry.quest_id in quests]
    return max(0, *(end - s.now for end in ends if end is not None), 0)


def may_be(s: Situation, guess: int) -> bool:
    """Whether we may be on the way that began with this quest: the log says so, or did before; or nobody has seen what
    it said before, and we have not been sent off there."""
    q = s.memory.quest
    return guess not in q.wrong and (guess in q.log or not q.came_from or guess in q.came_from)


def read_log(s: Situation, quest: JobQuest) -> None:
    q = s.memory.quest
    log = frozenset(entry.quest_id for entry in s.frame.quests or ()) & quest.quests
    if log != q.log:
        q.log, q.came_from, q.wrong = log, q.log, set()


def within(area: tuple[int, int, int, int], cell: tuple[int, int]) -> bool:
    return area[0] <= cell[0] <= area[2] and area[1] <= cell[1] <= area[3]


def have(s: Situation, item: Material) -> int:
    """So many are in the bag, or have been killed."""
    if not item.quest:
        return count(s.frame.bag, item.item)
    log = (entry for entry in s.frame.quests or () if entry.quest_id == item.quest)
    return next((goal.count for entry in log for goal in entry.objectives if goal.monster_id in (item.item, None)), 0)


def materials(s: Situation) -> frozenset[int]:
    """What is being gathered now."""
    quest = current(s)
    found = None if quest is None or unread(s) else next_step(s, quest)
    return frozenset(item.item for item in found[1].items if not item.quest) if found is not None else frozenset()


def needed_later(s: Situation) -> frozenset[int]:
    """What the quests of the jobs still to come may ask for. Which set it will be is known only once one has begun."""
    quests = [jobs.quest_for(s, entry) for entry in jobs.to_come(s)]
    items = (item for quest in quests if quest is not None for step in quest.steps for item in step.items)
    return frozenset(item.item for item in items if not item.quest)


def keeps(s: Situation) -> frozenset[int]:
    """What is not to be sold or put away now."""
    quest = current(s)
    if quest is None:
        return frozenset(item.item for item in to_fetch(s))
    found = None if unread(s) else next_step(s, quest)
    items = list(found[1].items) if found is not None else []
    if found is not None and found[1].when.guess:
        # Only a question comes first. What has been gathered so far may still be wanted.
        items += [item for step in quest.steps if step.items and _holds(s, quest, step.when) for item in step.items]
    # The step is there because of these: put away, they would be fetched and put away for ever.
    had = {item for item, _ in (*found[1].when.has, *found[1].when.has_any)} if found is not None else set()
    return quest.keep | {item.item for item in items if not item.quest} | had
