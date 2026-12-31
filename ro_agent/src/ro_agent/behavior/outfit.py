"""What we wear (265 §5.19): gear in the bag that is better than what is on goes on, and nobody sells it before. Which
kind of weapon suits us is told by the skills we fight with, what we have learned and what we hold. An empty hand is the
business of ``weapons`` and ``bows``; what the player has written about a hand or a thing goes first."""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass

from ro_agent.behavior import weapons, wishes
from ro_agent.behavior.gear import FAILED_MS, SETTLE_MS
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.job_quest.rewards import REFINEMENT
from ro_agent.behavior.situation import LEFT_HAND, Outcome, Situation, places_of
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.behavior.wishes import ACCESSORIES, is_named
from ro_agent.config.gear_goals import Goal
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules import gear_fit
from ro_agent.rules.card_table import CARDS
from ro_agent.rules.first_jobs import ACADEMY_GEAR
from ro_agent.rules.gear_styles import STYLES, Style, weapon_of
from ro_agent.rules.gear_table import GEAR, LINE_OF, MAGIC_SKILLS, SKILL_KINDS, Gear
from ro_agent.rules.names import id_of, is_any

BOTH_HANDS = RIGHT_HAND | LEFT_HAND
# What drops on the maps from this level on has chance options as a rule (db/re/map_drops.yml), so they do not say that
# somebody chose the thing: it gives way to a better one. Below, what has options is the player's own.
ENCHANTED = 99
# Useless without ammunition.
SHOOTING = frozenset({"Bow", "Revolver", "Rifle", "Shotgun", "Gatling"})
# These leave a hand for the shield.
ONE_HANDED = frozenset({"1hSword", "1hAxe", "1hSpear", "Mace", "Staff", "Dagger", "Book", "Knuckle", "Musical", "Whip"})
MOST_REFUSALS = wishes.MOST_REFUSALS
# The gear of the Eden Group, each better than the one before in all that it does (item_db_equip.yml; doc 565 §6.1,
# 566 §5.2). What they do besides their numbers is the same kind of thing, so it holds nobody back. Seen live: a
# swordsman carried the second uniform and boots in the bag, and the first ones stayed on.
SERIES = ((2456, 2457, 2458, 2473), (15009, 15010, 15011, 15031), (2560, 2571), (5583, 18514))
# These are handed over to be enchanted (doc 566 §4), and come back unworn, with the enchantments where cards would be.
# Seen live: the armour stayed in the bag from then on, and so did the two-hand sword and the bow that the second of the
# advanced courses had made stronger.
ENCHANTABLE = frozenset({15031, 2571, 2473}) | {
    *(1197, 13434, 1434, 13066, 1289, 16014, 1391, 1658, 1583, 1831, 18106, 1931, 1986, 13310, 13114, 26101)
}
# What every quest for a fourth job gives, from which base level it can be worn, and where: up to 6 more of all six
# traits. Its numbers say nothing (gear_table leaves it out), and no storage takes it. Those of the third jobs are
# written in their quests (JobQuest.gifts).
GIFTS = {490087: (200, ACCESSORIES)}
PLAIN_CARDS = frozenset(card.item_id for card in CARDS)


@dataclass(frozen=True, slots=True)
class Fight:
    """The weapons that suit us, and whether their magic counts."""

    kinds: frozenset[str]
    magic: bool


@dataclass(frozen=True, slots=True)
class Change:
    """What is on in these places is worth ``now``, the other thing ``then``. A weapon goes before the rest."""

    now: int
    then: int
    weapon: bool

    @property
    def gain(self) -> int:
        return self.then - self.now


def is_on(s: Situation) -> bool:
    return s.profile.settings.items.gear.enabled and "bag" not in s.frame.unread


def put_on(s: Situation) -> Outcome:
    """None: nothing better is in the bag, or this is not the moment."""
    if not (is_on(s) or s.memory.town.undressed) or s.me.weapon_broken or s.memory.town.broken:
        return None
    if "bag" in s.frame.unread or s.waiting(ActionKind.EQUIP) is not None or weapons.is_busy(s):
        return None
    if s.now - s.memory.last_used.get("worn", -SETTLE_MS) < SETTLE_MS:
        return None
    if progress.is_light(s) or s.memory.town.undressing or _is_armed_for_a_quest(s):
        return None
    if (worn := _again(s)) is not None:
        return worn
    if not is_on(s):
        return None
    if (found := best(s, s.frame.bag)) is None:
        return _put_on_a_gift(s)
    item, change = found
    if (other := _in_the_way(s, item)) is not None:
        label = f"脫下{other.name or s.label('item', other.item_id)}"
        why = f"換{item.name or s.label('item', item.item_id)}要先空出那一邊"
        return s.intent(
            ActionKind.UNEQUIP, other.args(), Priority.SUPPORT, label, why, s.profile.where("items", "gear")
        )
    args = item.args()
    label = f"換上{item.name or s.label('item', item.item_id)}"
    what = "攻擊" if change.weapon else "防禦"
    why = f"比身上的好（{what} {change.now} → {change.then}）"
    if wishes.of(s).to_wear(item.item_id) is not None:
        why = "裝備清單這個等級要穿的"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, why, s.profile.where("items", "gear"))


def _is_armed_for_a_quest(s: Situation) -> bool:
    """The weapon in the right hand is one of the level that the step asks for: it stays there until that is over."""
    step = progress.due(s)
    return step is not None and step.weapon_level > 0 and holds_level(s, step.weapon_level)


def holds_level(s: Situation, level: int) -> bool:
    """A weapon of this level is in the right hand; what an assassin has in the left one does not count."""
    held = (item for item in s.frame.bag if item.equipped and places_of(item) & RIGHT_HAND)
    return any((gear := GEAR.get(item.item_id)) is not None and gear.weapon_level == level for item in held)


def _again(s: Situation) -> Outcome:
    """What we wore before a quest had us take it all off."""
    kept = s.memory.town.undressed
    for item in s.frame.bag:
        if (mark(item) in kept) and (item.equipped or not _still_fits(s, item) or _asked_in_vain(s, item.item_id)):
            # On again, or the new job cannot wear it: from now on it is like any other thing.
            kept.remove(mark(item))
            s.memory.town.redressed.pop(item.item_id, None)
    # What was refused once may go on later: armour with a card in it would stay in the bag for good.
    worn = next((item for item in s.frame.bag if was_worn(s, item) and not _is_at_rest(s, item.item_id)), None)
    if worn is None:
        return None
    args = worn.args()
    label = f"換上{worn.name or s.label('item', worn.item_id)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "任務前脫下來的，穿回去", None)


def _asked_in_vain(s: Situation, item_id: int) -> bool:
    """So many times, and the last one has had its time to be seen."""
    return s.memory.town.redressed.get(item_id, 0) >= MOST_REFUSALS and not _is_at_rest(s, item_id)


def mark(item: BagItem) -> tuple[int, int, tuple[int, ...]]:
    return item.item_id, item.refine or 0, item.cards or ()


def was_worn(s: Situation, item: BagItem) -> bool:
    # The questions about the goods are also asked without a run, so without its memory.
    kept = s.memory.town.undressed if s.memory else ()
    return not item.equipped and item.amount > 0 and mark(item) in kept


def fits_now(s: Situation, item_id: int) -> bool:
    """After a rebirth most of it stays in the storage: it is for the job and the level to come."""
    gear = GEAR.get(item_id)
    return gear is None or suits(s, gear)


def _still_fits(s: Situation, item: BagItem) -> bool:
    gear = GEAR.get(item.item_id)
    return gear is None or suits(s, gear, later=True)


def _put_on_a_gift(s: Situation) -> Outcome:
    taken = 0
    for item in s.frame.bag:
        if item.equipped and item.category == "equipment":
            if not places_of(item):
                return None
            taken |= places_of(item)
    gifts = _gifts(s)
    for item in s.frame.bag:
        if not is_gift(s, item) or item.equipped:
            continue
        level, places = gifts[item.item_id]
        # An accessory goes on either side. What the player wears there is left alone.
        free = places & ~taken if places == ACCESSORIES else not places & taken
        if not free or level > (s.me.base_level or 0):
            continue
        if s.memory.refused_times(f"equip:{item.item_id}") >= MOST_REFUSALS or _is_at_rest(s, item.item_id):
            continue
        args = item.args()
        label = f"戴上{item.name or s.label('item', item.item_id)}"
        where = s.profile.where("items", "gear")
        return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "轉職任務送的，那個位置還空著", where)
    return None


def _gifts(s: Situation) -> dict[int, tuple[int, int]]:
    ours = [quest.gifts for quest in s.profile.job_quests.values() if quest.gifts and s.me.job_id in quest.ids]
    return GIFTS | {item: gift for gifts in ours for item, gift in gifts.items()}


def is_gift(s: Situation, item: BagItem) -> bool:
    """Neither sold nor put away, unless the player has said something else about it."""
    return item.item_id in _gifts(s) and not is_named(s, item.item_id)


def best(s: Situation, items: Iterable[BagItem]) -> tuple[BagItem, Change] | None:
    """The one of ``items`` that is the most worth to be put on now."""
    return next(iter(by_worth(s, items)), None)


def by_worth(s: Situation, items: Iterable[BagItem]) -> list[tuple[BagItem, Change]]:
    """All of them that are better than what is on, the best first, a weapon before the rest."""
    found = [(item, change) for item in items if (change := improves(s, item)) is not None]
    return sorted(found, key=lambda pair: (not pair[1].weapon, -pair[1].gain, pair[0].index))


def improves(s: Situation, item: BagItem, *, later: bool = False) -> Change | None:
    """Better than what is on, and it can be worn now. ``later``: once we have the level, or it is not refused."""
    if (goal := wishes.of(s).to_wear(item.item_id)) is not None and not _is_passed(s, goal):
        return _as_wished(s, item, goal, later=later)
    gear = GEAR.get(item.item_id)
    if gear is None or item.equipped or item.amount <= 0 or item.damaged or item.identified is False:
        return None
    if gear.slots & wishes.of(s).places:
        # What goes there has been chosen.
        return None
    if wishes.waits(s, item):
        # The list has reckoned it with what it does for each level; the numbers here know the plain ATK.
        return None
    cards = card_points(s, item)
    carded = cards is None and item.item_id not in ENCHANTABLE
    if item.rented or carded or is_named(s, item.item_id) or not suits(s, gear, later=later):
        # Gear with cards that lies in the bag is there for some use that the player has for it.
        return None
    if s.memory.refused_times(f"equip:{item.item_id}") >= MOST_REFUSALS or (not later and _is_at_rest(s, item.item_id)):
        return None
    if not later and s.is_stripped(gear.slots):
        return None
    then = worth(s, gear, item.refine or 0) + (cards or 0)
    then += s.profile.settings.items.gear.card_slot_points * _free_holes(gear, item)
    if _follows(s, item):
        then += s.profile.settings.items.gear.effect_points
    change = compare(s, gear, then)
    if change is None or change.gain <= 0 or item.item_id in progress.asks_for(s):
        # What a quest asks for has to be handed over, and what is worn cannot be.
        return None
    return change


def _as_wished(s: Situation, item: BagItem, goal: Goal, *, later: bool) -> Change | None:
    """Of the list of gear: whatever the numbers say, but not over what the player has chosen."""
    if item.equipped or item.amount <= 0 or item.damaged or item.identified is False or item.rented:
        return None
    subject = f"equip:{item.item_id}"
    if s.memory.refused_times(subject) >= MOST_REFUSALS or (not later and _is_at_rest(s, item.item_id)):
        return None
    if (not later and s.is_stripped(goal.slots)) or is_named(s, item.item_id) or _is_handed_over(s, item.item_id):
        return None
    if (off := _taken_off(s, goal, item)) is None:
        return None
    gear = GEAR.get(item.item_id)
    now, then = sum(strength(s, other) for other in off), worth(s, gear, item.refine or 0) if gear is not None else 0
    return Change(now, max(then, now + 1), goal.weapon)


def _is_passed(s: Situation, goal: Goal) -> bool:
    """The list wants something else there by now, and what is on is not of the list: the numbers say what is better."""
    if goal in wishes.of(s).aims or goal.slots == ACCESSORIES:
        return False
    on = (other for other in s.frame.bag if other.equipped and places_of(other) & goal.slots)
    return any(not _is_listed(s, other) for other in on)


def _is_handed_over(s: Situation, item_id: int) -> bool:
    """A quest asks for it. Not when the quest is about getting it."""
    return item_id in progress.asks_for(s) and (s.quest is None or s.quest.piece != item_id)


def strength(s: Situation, item: BagItem) -> int:
    """0: its numbers are not known."""
    gear = GEAR.get(item.item_id)
    return 0 if gear is None else worth(s, gear, item.refine or 0)


def _taken_off(s: Situation, goal: Goal, item: BagItem | None = None) -> list[BagItem] | None:
    """What makes room for it. None: there is no room, or what is on is as good. ``item``: the very one."""
    worn = [other for other in s.frame.bag if other.equipped and other.category == "equipment"]
    if any(not places_of(other) for other in worn):
        return None
    if (goal.weapon and _told(s) & goal.slots) or (goal.slots & LEFT_HAND and _told(s) & LEFT_HAND):
        return None
    listed, alike = wishes.of(s), [other for other in worn if other.item_id == goal.item]
    if len(alike) >= listed.count(goal.item):
        # The same again, when it is refined higher and has no fewer cards.
        worst = min(alike, key=lambda other: (other.refine or 0, _cards(other)))
        better = item is not None and (item.refine or 0) > (worst.refine or 0) and _cards(item) >= _cards(worst)
        return [worst] if better else None
    if goal.slots == ACCESSORIES:
        taken = [other for other in worn if places_of(other) & ACCESSORIES]
        if len(taken) < 2 and not any(places_of(other) == ACCESSORIES for other in taken):
            return []
        ours = [other for other in taken if listed.to_wear(other.item_id) is None and not is_the_players(s, other)]
        # The game puts it on the left when both are taken.
        return [max(ours, key=places_of)] if ours else None
    off = [other for other in worn if places_of(other) & goal.slots]
    if not goal.weapon and any(places_of(other) & BOTH_HANDS == BOTH_HANDS for other in off):
        # No shield for a weapon that takes both hands.
        return None
    if any(is_the_players(s, other) for other in off if not _is_listed(s, other)):
        return None
    if any((now := listed.to_wear(other.item_id)) is not None and now.level > goal.level for other in off):
        return None
    if goal.weapon and (gear := GEAR.get(goal.item)) is not None:
        held = max((strength(s, other) for other in off if not _is_listed(s, other)), default=0)
        stays = s.profile.settings.items.gear.keep_stronger_pct
        if held * 100 >= stays * worth(s, gear, item.refine or 0 if item is not None else 0) > 0:
            return None
    return off


def has_room(s: Situation, goal: Goal, item: BagItem | None = None) -> bool:
    """Whether it would be put on, so that it is worth being fetched. ``item``: as it is to be by then."""
    return _taken_off(s, goal, item) is not None


def _cards(item: BagItem) -> int:
    return len([card for card in item.cards or () if card])


def _is_listed(s: Situation, item: BagItem) -> bool:
    """Of the list for this career, whenever it was wanted."""
    ours = wishes.career(s)
    return ours is not None and any(goal.item == item.item_id for goal in ours.goals)


def is_the_players(s: Situation, item: BagItem) -> bool:
    """Chosen by somebody for more than its numbers: it stays on."""
    if is_named(s, item.item_id) or is_gift(s, item) or item.rented or item.grade:
        return True
    gear = GEAR.get(item.item_id)
    if gear is None or None in (item.refine, item.options, item.cards):
        # Nothing puts on what it does not know the numbers of, so somebody else did.
        return not _is_listed(s, item) and item.item_id not in ACADEMY_GEAR
    # Cards that we have put in by ourselves say nothing (card_points). Seen live: two of them in a Katar, and nothing
    # of the list was fetched for the right hand from then on.
    carded = card_points(s, item) is None and item.item_id not in ENCHANTABLE
    return bool(item.options and gear.level < ENCHANTED) or carded


def is_made_over(s: Situation, item: BagItem) -> bool:
    """Somebody has put more into it than we ever do: a grade, options, an enchantment, or a card that is not one of
    ours. No card of ours goes into that, for good (town/cards.py), and it is not put at stake (town/forge.py).

    Not the same as ``is_the_players``, which is about what stays on. That only the player can have put it on says
    nothing here: so it is with every accessory, and there are cards for those. Nor do the cards that the list names for
    it, for we put them in, and after the first one the second hole would stay empty. Nor the options of what is on the
    list: the crimson weapons for Base 70 drop with them (rathena db/re/mob_db.yml), and we hunt for those."""
    ours, gear = wishes.career(s), GEAR.get(item.item_id)
    goals = [goal for goal in ours.goals if goal.item == item.item_id] if ours is not None else []
    if item.grade or (item.options and not goals and (gear is None or gear.level < ENCHANTED)):
        return True
    named = PLAIN_CARDS | {card for goal in goals for card, _ in goal.cards}
    return item.has_cards and any(
        card and card not in named and not _is_preferred(s, card) for card in item.cards or ()
    )


def _in_the_way(s: Situation, item: BagItem) -> BagItem | None:
    """Of two accessories the game takes off the one on the left: the one on the right has to go first."""
    goal = wishes.of(s).to_wear(item.item_id)
    if goal is None or goal.slots != ACCESSORIES:
        return None
    off, worn = _taken_off(s, goal, item) or [], [other for other in s.frame.bag if other.equipped]
    both = sum(places_of(other) for other in worn if places_of(other) & ACCESSORIES) == ACCESSORIES
    return off[0] if both and off and places_of(off[0]) != 128 else None


def _follows(s: Situation, item: BagItem) -> bool:
    """An earlier one of its series is on."""
    before = next((row[: row.index(item.item_id)] for row in SERIES if item.item_id in row), ())
    return any(worn.equipped and worn.item_id in before for worn in s.frame.bag)


def why_kept(s: Situation, item: BagItem) -> str | None:
    """Why this is not for sale. Of several that are alike one is enough."""
    if was_worn(s, item):
        return "任務前脫下來的，要穿回去"
    if (wished := wishes.why_kept(s, item)) is not None:
        return wished
    if not is_on(s) or (change := improves(s, item, later=True)) is None:
        return None
    if goes_on(s, item):
        return "比身上的好，要換上"
    gear = GEAR[item.item_id]
    for other in (*s.frame.bag, *(s.memory.town.wardrobe or ())):
        its = GEAR.get(other.item_id)
        if other is item or its is None or not its.slots & gear.slots or its.level > gear.level:
            continue
        rival = improves(s, other, later=True)
        if rival is not None and (rival.gain, -other.index) > (change.gain, -item.index):
            return None
    return f"比身上的好，Base {gear.level} 就能穿"


def goes_on(s: Situation, item: BagItem) -> bool:
    """About to be put on: neither sold nor put away."""
    if was_worn(s, item):
        return True
    if not is_on(s) or improves(s, item, later=True) is None:
        return False
    if wishes.of(s).to_wear(item.item_id) is not None:
        return True
    return GEAR[item.item_id].level <= (s.me.base_level or 0)


def suits(s: Situation, gear: Gear, *, later: bool = False) -> bool:
    return gear_fit.suits(gear, s.me.job_id, s.me.base_level, later=later)


def _is_at_rest(s: Situation, item_id: int) -> bool:
    """Refused a moment ago, or said to be on and not on."""
    subject = f"equip:{item_id}"
    asked = s.memory.last_used.get(subject)
    return s.memory.why_suspended(subject) is not None or (asked is not None and s.now - asked < FAILED_MS)


# --- comparing -----------------------------------------------------------------------------------


def _kind_in_hand(s: Situation) -> str:
    """The kind of weapon we hold; "": none that we know."""
    return next((g.kind for i in s.frame.bag if i.equipped and (g := GEAR.get(i.item_id)) and g.kind), "")


def unarmed(s: Situation) -> bool:
    """With bare hands, or an archer with a knife: whatever does the work is better than that."""
    fight = fighting(s)
    held = _kind_in_hand(s)
    return not held or (fight is not None and bool(fight.kinds & SHOOTING) and held not in fight.kinds)


def compare(s: Situation, gear: Gear, then: int) -> Change | None:
    """``then``: what the new thing is worth. None: these places are not ours to change."""
    worn = [item for item in s.frame.bag if item.equipped and item.category == "equipment"]
    if any(not places_of(item) for item in worn):
        # Nobody knows where that one is.
        return None
    fight, right = fighting(s), next((item for item in worn if places_of(item) & RIGHT_HAND), None)
    if gear.kind:
        if fight is None or gear.kind not in fight.kinds or _told(s) & RIGHT_HAND:
            return None
        off = _weapon_off(s, gear, fight, worn)
    elif gear.slots & LEFT_HAND:
        off = _shield_off(s, fight, right, worn)
    else:
        off = [item for item in worn if places_of(item) & gear.slots]
    if off is None:
        return None
    values = [_worth_on(s, item) for item in off]
    if gear.kind and fight is not None and None not in values and unarmed(s):
        # Its holes do not make a knife shoot.
        return Change(0, then, True)
    if any(value is None for value in values):
        return None
    return Change(sum(value or 0 for value in values), then, bool(gear.kind))


def _weapon_off(s: Situation, gear: Gear, fight: Fight, worn: list[BagItem]) -> list[BagItem] | None:
    left = next((i for i in worn if places_of(i) & LEFT_HAND and not places_of(i) & RIGHT_HAND), None)
    if gear.slots == BOTH_HANDS and left is not None and fight.kinds & ONE_HANDED:
        # A weapon for one hand will do, and the shield stays.
        return None
    if gear.slots == BOTH_HANDS and left is not None and (_told(s) & LEFT_HAND or _worth_on(s, left) is None):
        return None
    return [item for item in worn if places_of(item) & RIGHT_HAND]


def _shield_off(s: Situation, fight: Fight | None, right: BagItem | None, worn: list[BagItem]) -> list[BagItem] | None:
    if _told(s) & LEFT_HAND or (right is not None and places_of(right) & LEFT_HAND):
        return None
    if fight is not None and (right is None or not fight.kinds & ONE_HANDED):
        # What the hand is still to get may take both.
        return None
    off = [item for item in worn if places_of(item) & LEFT_HAND]
    # A second weapon there is no shield.
    return None if any((g := GEAR.get(i.item_id)) is None or g.kind for i in off) else off


def worth(s: Situation, gear: Gear, refine: int) -> int:
    """In attack, magic attack or defence."""
    fight = fighting(s) if gear.kind else None
    if fight is not None and not fight.magic and gear.kind not in fight.kinds and fight.kinds & SHOOTING:
        # A knife in the hand of an archer.
        return 0
    power = gear.magic if fight is not None and fight.magic else gear.power
    whole = power + refine * REFINEMENT[gear.weapon_level]
    # The skills we fight with ask for another kind. Seen live: a Dragon Knight kept a one-handed sword of 150 and could
    # not use what it had learned, for a two-handed one has 160.
    return whole // 2 if fight is not None and gear.kind not in fight.kinds else whole


def _worth_on(s: Situation, item: BagItem) -> int | None:
    """None: it stays on, for it is more than its numbers, or they are not known."""
    gear = GEAR.get(item.item_id)
    if item.item_id in progress.asks_for(s):
        # A quest has it worn.
        return None
    if gear is None or gear.own == 2 or item.damaged or None in (item.refine, item.options, item.cards):
        return None
    cards = card_points(s, item)
    if cards is None or item.grade or item.rented or is_named(s, item.item_id):
        return None
    if item.options and gear.level < ENCHANTED:
        return None
    points = s.profile.settings.items.gear
    # What it does besides its numbers these do not tell, so it takes more to replace it.
    effects = points.effect_points * (gear.own + bool(item.options))
    return worth(s, gear, item.refine or 0) + points.card_slot_points * _free_holes(gear, item) + cards + effects


def card_points(s: Situation, item: BagItem) -> int | None:
    """What the cards in it count for. None: the player has put them in and has a use for them. Those that we put in by
    ourselves (town/cards.py) must not keep a thing on for ever."""
    if not item.has_cards:
        return 0
    care, found = s.profile.settings.items.cards, [card for card in item.cards or () if card]
    if not care.enabled or any(card not in PLAIN_CARDS and not _is_preferred(s, card) for card in found):
        return None
    return care.points * len(found)


def _is_preferred(s: Situation, card: int) -> bool:
    return is_any(s.profile.names, "item", s.profile.settings.items.cards.prefer, card) is True


def _free_holes(gear: Gear, item: BagItem) -> int:
    return gear.holes if not item.has_cards else max(0, gear.holes - sum(1 for card in item.cards or () if card))


def _told(s: Situation) -> int:
    """The hands that the player's rules fill."""
    hands = 0
    for rule in s.config.equip_rules:
        if rule.when_weapon_broken:
            continue
        for ref, hand in ((rule.right_hand, RIGHT_HAND), (rule.left_hand, LEFT_HAND)):
            if ref is not None:
                gear = GEAR.get(id_of(s.profile.names, "item", ref) or 0)
                hands |= hand | (gear.slots if gear is not None else 0)
    return hands


# --- the way we fight ----------------------------------------------------------------------------


def fighting(s: Situation) -> Fight | None:
    """None: with bare hands, or with a weapon that lacks its ammunition."""
    line = LINE_OF.get(s.me.job_id) if s.me.job_id is not None else None
    shoots = bool(s.config.combat.auto_ammo or s.me.ammo_item_id or s.profile.training is not None)
    styles = [style for style in STYLES.get(line or "", ()) if shoots or not SHOOTING & {*style.kinds}]
    if not styles:
        return None
    held = _kind_in_hand(s)
    build = s.profile.builds.get(s.me.job_id) if s.me.job_id is not None else None
    named = weapon_of(build.style, s.me.job_id) if build is not None and s.me.job_id is not None else None
    if shoots and (own := [style for style in styles if style.name == named and SHOOTING & {*style.kinds}]):
        # Seen live: with the rifle that every gunslinger is given, one whose plan is about pistols was at Base 99, no
        # skill of the plan would go off with it, and no pistol was ever thought better.
        styles = own
    elif held in SHOOTING and shoots:
        styles = [style for style in styles if held in style.kinds] or styles
    skills = [skill.skill_id for skill in s.attack_skills()]
    learned = {skill.skill_id: skill.level for skill in s.frame.skills}
    # A monk of a minute ago has none of his skills yet; what the plan names tells it. By the rod that he still held as
    # an acolyte he was taken for a caster, and sold the knuckles that he had been given.
    asked = [id_of(s.profile.names, "skill", rule.skill) for rule in s.config.attack_skills]
    ways = skills or [skill for skill in asked if skill is not None]
    magic = 2 * sum(skill in MAGIC_SKILLS for skill in ways) > len(ways)

    def fits(style: Style) -> tuple[bool, int, bool, int, bool]:
        usable = sum(not (kinds_of := SKILL_KINDS.get(skill)) or bool({*kinds_of} & {*style.kinds}) for skill in skills)
        by_magic, level = not ways or style.magic == magic, learned.get(style.mastery, 0)
        # An assassin has learnt all of Double Attack as a thief: the levels alone would keep the dagger in its hand.
        return style.name == named, usable, by_magic, level, held in style.kinds

    # Of those that are alike the first.
    style = max(styles, key=fits)
    kinds = frozenset(style.kinds)
    for skill in [] if style.either else skills:
        kinds = kinds & {*SKILL_KINDS.get(skill, ())} or kinds
    return Fight(kinds, style.magic)
