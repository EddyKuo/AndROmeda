"""How far a quest has come, as this frame shows it."""

from __future__ import annotations

from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import next_job
from ro_agent.behavior.town.state import count
from ro_agent.config.job_quests import FINISHED, STORY, JobQuest, Leave, Material, QuestStep, When
from ro_agent.rules.gear_fit import suits
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.geometry import square_distance

# What the Kafra takes for opening the storage a few times, before a quest is begun that costs all that we have.
FEES = 1_000
# The same for a quest that asks for no more than the fare home. With 1,201 Zeny of 1,200 an archer set out, paid 40 for
# the storage and went back to the hunt.
TIDY_FEES = 100
# Left for the ways after a fight for which all is spent on potions (Material.foe). Seen live: a stalker with 27 Zeny
# hunted for the money for a wing home two minutes before the end of the quest.
FOE_LEAVES = 6_000
# So many visits to a shop that bring nothing.
SOLD_OUT = 2
# So many talks with whoever is to carry us out.
MAX_ASKED_OUT = 3
# So near to them one is in their hall. The next room of prt_in is 24 cells from the minstrels.
HALL = 15


def for_a_job(s: Situation) -> JobQuest | None:
    """The one for the next job, when it can be begun, or goes on."""
    at = next_job.ripe(s)
    quest = None if at is None else next_job.quest_for(s, s.config.job_change[at])
    if quest is not None and (why := s.memory.quest_rests.why_not(quest.job, s.now)):
        s.skip(quest.goal, f"先練功，晚一點再試。上次卡住了：{why}", s.where("job_change", at or 0))
        return None
    if quest is None or s.frame.quests is None or under_way(s, quest):
        return quest
    # Hunting goes on until there is enough.
    if (wanted := _price(s, quest)) > (s.me.zeny or 0):
        text = f"任務要買東西，先存到 {wanted:,} Zeny，現在有 {s.me.zeny or 0:,}"
    elif short := awaited(s):
        text = f"要先有{'、'.join(f'{item.name} {item.count:,} 個' for item in short)}，請放在背包或倉庫"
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
    at = next_job.following(s)
    quest = None if at is None else next_job.quest_for(s, s.config.job_change[at])
    return quest is not None and not under_way(s, quest) and _price(s, quest) > (s.me.zeny or 0)


def missing(s: Situation) -> int:
    """How much more the next job costs than we have."""
    if wanted := s.memory.quest.earning:
        # Without it the loot went into the storage as soon as there were 30,000 Zeny, and 75,000 were wanted.
        return max(0, wanted - (s.me.zeny or 0))
    at = next_job.following(s)
    quest = None if at is None else next_job.quest_for(s, s.config.job_change[at])
    return 0 if quest is None or under_way(s, quest) else max(0, _price(s, quest) - (s.me.zeny or 0))


def to_earn(s: Situation) -> int:
    """How much more there has to be before it goes on: for the next job, or for the gear and potions of a trial."""
    return missing(s) or max(0, s.memory.town.trial_zeny - (s.me.zeny or 0))


def put_by(s: Situation) -> int:
    """What the quest of the next job asks us to have saved, as far as we should have come with it by now."""
    at = next_job.following(s)
    entry = s.config.job_change[at] if at is not None else None
    quest = next_job.quest_for(s, entry) if entry is not None else None
    if entry is None or quest is None or not quest.zeny:
        return 0
    level, wanted = s.me.job_level, next_job.level_of(s, entry)
    part = 1.0 if level is None or level >= wanted else level / wanted
    base, there = s.me.base_level or 0, next_job.base_level_of(s, entry)
    if 0 < base < there:
        # Job 50 comes long before Base 99, and most of the money after it: it grows about as the time does. Seen live:
        # a blacksmith of 62/50 with 400,000 Zeny kept all of it for the 1,288,000 of the rebirth, and bought nothing.
        part = min(part, (base / there) ** 3)
    return int(quest.zeny * part)


def fare_home(s: Situation) -> int:
    """What the quest under way has kept for the Kafra of the town that it saves us in: to be spent on her."""
    quest = ripe(s)
    return min(quest.fare_home, s.me.zeny or 0) if quest is not None and under_way(s, quest) else 0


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
    """It comes next, or only with a later quest than those in the log, or it waits for what is hunted now."""
    if not step.cost or unread(s):
        return False
    own = [entry.quest_id for entry in s.frame.quests or () if entry.quest_id in quest.quests]
    if own and step.when.quests and max(own) < min(step.when.quests):
        return True
    # Seen live: 7 Zeny left of 8,462 while a novice hunted for the ninja, and the metal costs 400 after that.
    if {*own} & {*step.when.quests} and any(count(s.frame.bag, item) < amount for item, amount in step.when.has):
        return True
    found = next_step(s, quest)
    return found is not None and found[1] is step


def ripe(s: Situation) -> JobQuest | None:
    at = next_job.ripe(s)
    return None if at is None else next_job.quest_for(s, s.config.job_change[at])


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


def lacked(s: Situation) -> dict[int, int]:
    """What the present step is there for the want of. A crusader-to-be with three bottles of Holy Water in the storage
    was to buy the coin for a fourth: the step asks for the coin, and only that was looked for."""
    quest = None if unread(s) else ripe(s)
    found = next_step(s, quest) if quest is not None and under_way(s, quest) else None
    return dict(found[1].when.lacks) if found is not None else {}


def unread(s: Situation) -> bool:
    """An empty quest log would look like the very beginning."""
    return s.frame.quests is None or bool({"quests", "bag"} & set(s.frame.unread)) or s.me.map is None


def begun(s: Situation, quest: JobQuest) -> bool:
    return any(entry.quest_id in quest.quests for entry in s.frame.quests or ())


def under_way(s: Situation, quest: JobQuest) -> bool:
    """Also before anything stands in the quest log: the start has been paid for, or is in the talk that is open."""
    q = s.memory.quest
    at_it = q.job == quest.job and (q.order > 0 or q.talk is not None)
    return at_it or quest.job in s.memory.paid or begun(s, quest)


def keep_receipt(s: Situation, quest: JobQuest) -> None:
    """Of what has been paid for and shows nowhere: 1,285,000 Zeny for the rebirth, and until the book has been read
    only the words of him who took them tell of it. Without it a new start would save up for the same thing again."""
    q = s.memory.quest
    if quest.family == STORY:
        # Its pieces are long, and between two quests nothing in the log tells how far we are: so also over a new start.
        if q.job == quest.job and 0 < q.order < FINISHED:
            s.memory.paid[quest.job] = q.order
        return
    if begun(s, quest):
        s.memory.paid.pop(quest.job, None)
        return
    if q.job != quest.job:
        return
    # As soon as he says so: his window may be the last thing that this run sees.
    order = max(q.order, q.talk.told if q.talk is not None else 0)
    if any(step.cost and 0 < step.then <= order for step in quest.steps):
        s.memory.paid[quest.job] = order


def next_step(s: Situation, quest: JobQuest) -> tuple[int, QuestStep] | None:
    """The first one that fits."""
    return next(((at, step) for at, step in enumerate(quest.steps) if _holds(s, quest, step.when)), None)


def weapon_levels(s: Situation, quest: JobQuest) -> tuple[int, ...]:
    """What the steps from here on ask of the weapon in the hand (``QuestStep.weapon_level``)."""
    now = next_step(s, quest)
    return tuple(step.weapon_level for step in quest.steps[0 if now is None else now[0] :] if step.weapon_level)


def leads_into_the_wild(s: Situation, quest: JobQuest) -> bool:
    """What it needs now a few monsters have that live among many stronger ones (``fly`` of a place)."""
    found = None if unread(s) else next_step(s, quest)
    return found is not None and any(place.fly for item in found[1].items for place in item.places)


def due(s: Situation) -> QuestStep | None:
    quest = s.quest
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
    if when.orders and (s.memory.quest.order or s.memory.paid.get(quest.job, 0)) not in when.orders:
        return False
    return holds(s, when)


def holds(s: Situation, when: When) -> bool:
    """All of it that does not ask how far one quest has come."""
    if (s.me.base_level or 0) < when.base_level or (when.mercenary and s.frame.mercenary is None):
        return False
    if when.quests and not any(entry.quest_id in when.quests for entry in s.frame.quests or ()):
        return False
    if when.timer and (time_left(s, when.quests) > 0) != (when.timer == "running"):
        return False
    if when.hunted and not all(entry.complete for entry in s.frame.quests or () if entry.quest_id in when.quests):
        return False
    if when.sold_out and not sells_none(s, when.sold_out):
        return False
    if when.heard and not any(part in s.memory.quest.heard for part in when.heard):
        return False
    here = s.here
    if (when.map and here != when.map) or here in when.not_map:
        return False
    if when.areas and not (s.me.cell and any(within(area, s.me.cell) for area in when.areas)):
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


def sells_none(s: Situation, item_id: int) -> bool:
    return s.memory.quest.unsold.get(item_id, 0) >= SOLD_OUT


def note_the_visit(s: Situation) -> None:
    """Whether the shop had it, once the trip there is over. Seen live: a professor bought one stone of earth, came back
    with 80,000 Zeny for fifteen, and turned away at the counter to hunt for another kind: each visit had been counted
    as one in vain, and that when it began."""
    q = s.memory.quest
    if q.visit is None or s.memory.town.trip is not None:
        return
    (item_id, had), q.visit = q.visit, None
    if count(s.frame.bag, item_id) > had:
        q.unsold.pop(item_id, None)
    else:
        q.unsold[item_id] = q.unsold.get(item_id, 0) + 1


def have(s: Situation, item: Material) -> int:
    """So many are in the bag, or have been killed."""
    if item.tally:
        fallen = s.context.counters.get(f"kills:{item.item}", 0)
        return fallen - s.memory.quest.tallied.setdefault(item.item, fallen)
    if not item.quest:
        return count(s.frame.bag, item.item)
    log = (entry for entry in s.frame.quests or () if entry.quest_id == item.quest)
    return next((goal.count for entry in log for goal in entry.objectives if goal.monster_id in (item.item, None)), 0)


def materials(s: Situation) -> frozenset[int]:
    """What is being gathered now."""
    quest = s.quest
    found = None if quest is None or unread(s) else next_step(s, quest)
    return frozenset(item.item for item in found[1].items if not item.quest) if found is not None else frozenset()


def asked_for(s: Situation, item_id: int) -> int:
    """How many of it the quest that we are at takes, over all of its steps. Seen live: a hunter bought the red potion
    for his lesson, drank it with the change back to the usual settings, and went to the shop for another, 13 times."""
    steps = s.quest.steps if s.quest is not None else ()
    return sum(item.count for step in steps for item in step.items if item.item == item_id and not item.quest)


# It reads only the frame and the settings.
@once_a_look()
def many_later(s: Situation) -> dict[int, int]:
    """No set of a quest to come will ask for more than so many. The rest is money: a thief who goes on to the rogues
    would keep every shell and every tooth for fifty levels."""
    many: dict[int, int] = {}
    for quest in (next_job.quest_for(s, entry) for entry in next_job.to_come(s)):
        # The same thing in several steps may be several sets, or one after the other. Better too many than too few.
        for item in (item for step in (quest.steps if quest is not None else ()) for item in step.items):
            if not item.quest:
                many[item.item] = many.get(item.item, 0) + item.count
    return many


def asks_for(s: Situation) -> frozenset[int]:
    """What ``keeps`` names, but not what the quest itself has given us: that is kept to be worn. Seen live: a hunter
    went through the later courses of the Eden Group with the new bow and uniform in the bag."""
    return keeps(s, given=False)


def keeps(s: Situation, *, given: bool = True) -> frozenset[int]:
    """What is not to be sold or put away now."""
    quest, waits = s.quest, frozenset(for_a_story(s)).union(*(_held(one, given=given) for one in _waiting(s)))
    waits |= _for_a_hunt(s)
    waits |= _arms(s) if given else frozenset()
    if quest is None:
        return waits | {item.item for item in to_fetch(s)}
    found = None if unread(s) else next_step(s, quest)
    items = list(found[1].items) if found is not None else []
    if found is not None and found[1].when.guess:
        # Only a question comes first. What has been gathered so far may still be wanted.
        items += [item for step in quest.steps if step.items and _holds(s, quest, step.when) for item in step.items]
    # The step is there because of these: put away, they would be fetched and put away for ever.
    had = {item for item, _ in (*found[1].when.has, *found[1].when.has_any)} if found is not None else set()
    # Some of what it lacks may be there already.
    lacks = {item for item, _ in found[1].when.lacks} if found is not None else set()
    return waits | _held(quest, given=given) | {item.item for item in items if not item.quest} | had | lacks


@once_a_look()
def _arms(s: Situation) -> frozenset[int]:
    """The weapon that something on the way of a story yields to (``QuestStep.weapon_level``), while another one is in
    the hand: the best one of that level, from the day when the piece could begin. Seen live: a ranger sold it on the
    first trip to a shop, and no shop has another."""
    done, level = s.memory.chains.finished | s.profile.stories_done, s.me.base_level or 0
    ahead = [
        quest
        for name, quest in s.profile.story_quests.items()
        if quest.chain is not None
        and name not in done
        and level >= quest.chain.levels[0]
        and all(first in done for first in quest.chain.after)
    ]
    if s.quest is not None and s.quest not in ahead:
        ahead.append(s.quest)
    kept = set()
    for wanted in {asked for quest in ahead for asked in weapon_levels(s, quest)}:
        fit = [
            (item.equipped, gear.power, item.item_id)
            for item in s.frame.bag
            if (gear := GEAR.get(item.item_id)) is not None
            and gear.weapon_level == wanted
            and item.identified is not False
            and suits(gear, s.me.job_id, s.me.base_level)
        ]
        kept |= {max(fit)[2]} if fit else set()
    return frozenset(kept)


def handed_over(s: Situation) -> frozenset[int]:
    """What the files of the quests under way tell us to keep, whatever else it is good for."""
    quest = s.quest
    at_it = quest.keep if quest is not None and begun(s, quest) else frozenset[int]()
    return at_it.union(*(one.keep for one in _waiting(s)))


def _held(quest: JobQuest, *, given: bool) -> frozenset[int]:
    return quest.keep if given or quest.chain is None else quest.keep - frozenset(quest.chain.gifts)


@once_a_look()
def _waiting(s: Situation) -> tuple[JobQuest, ...]:
    """A course or a story that was begun gives way to the shops, and to a rest. Seen live: on the trip for arrows the
    six certificates for the minister of El Dicastes went into the storage, where nobody looks for them."""
    log = {entry.quest_id for entry in s.frame.quests or ()}
    known = (*s.profile.eden_quests.values(), *s.profile.story_quests.values()) if log else ()
    return tuple(q for q in known if q.chain is not None and q.keep and log & (q.quests - q.chain.left))


@once_a_look()
def _for_a_hunt(s: Situation) -> frozenset[int]:
    """What a hunt in the log wants brought, also while it is left alone for some levels. Seen live: 19 of the 20
    bookmarks for New Oz were sold on the trip home, right after the place had proved too hard."""
    log, level = {entry.quest_id for entry in s.frame.quests or ()}, s.me.base_level or 0
    most = s.config.exp_quests.outgrown_levels
    rewards = [quest.reward for quest in s.profile.exp_quests.known.values() if log & quest.quests]
    return frozenset(
        item
        for reward in rewards
        if reward is not None and level <= reward.levels[1] + most
        for item, _, _ in reward.brings
    )


@once_a_look()
def for_a_story(s: Situation) -> dict[int, int]:
    """What has to be in the bag before the next piece of a story begins. The errands of El Dicastes give one
    certificate each, and each trip home would put it away again: six for the minister would never come together."""
    done, level = s.memory.chains.finished | s.profile.stories_done, s.me.base_level or 0
    wanted: dict[int, int] = {}
    for name, quest in s.profile.story_quests.items():
        chain = quest.chain
        if chain is None or not chain.needs or name in done or level < chain.levels[0] or begun(s, quest):
            continue
        if all(first in done for first in chain.after):
            wanted |= {item: max(amount, wanted.get(item, 0)) for item, amount in chain.needs}
    return wanted


def way_out_of_the_hall(s: Situation) -> Leave | None:
    """Of the hall where we have changed, when no way leads out of it but by asking somebody."""
    here, cell = s.here, s.me.cell
    quests = (quest for quest in s.profile.job_quests.values() if s.me.job_id in quest.ids)
    leave = next((quest.leave for quest in quests if quest.leave is not None and quest.leave.npc[0] == here), None)
    # Other rooms of the same map have doors: the shop of Prontera shares one with the hall of the minstrels.
    if leave is None or cell is None or square_distance(cell, leave.npc[1:]) > HALL:
        return None
    return None if s.memory.quest.not_left >= MAX_ASKED_OUT else leave
