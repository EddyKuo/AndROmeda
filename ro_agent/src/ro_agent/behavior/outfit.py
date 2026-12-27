"""What we wear (265 §5.19): gear in the bag that is better than what is on goes on, and nobody sells it before. Which
kind of weapon suits us is told by the skills we fight with, what we have learned and what we hold. An empty hand is the
business of ``weapons`` and ``bows``; what the player has written about a hand or a thing goes first."""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass

from ro_agent.behavior import bows, weapons
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules.gear_styles import STYLES, Style, weapon_of
from ro_agent.rules.gear_table import GEAR, LINE_OF, LINES, MAGIC_SKILLS, SKILL_KINDS, Gear
from ro_agent.rules.job_forms import form_of
from ro_agent.rules.names import id_of, is_any

LEFT_HAND = 32
BOTH_HANDS = RIGHT_HAND | LEFT_HAND
# What one refinement adds, by the level of the weapon; 0 stands for armour (rathena db/re/refine.yml).
REFINEMENT = (1, 2, 3, 5, 7, 8)
# What drops on the maps from this level on has chance options as a rule (db/re/map_drops.yml), so they do not say that
# somebody chose the thing: it gives way to a better one. Below, what has options is the player's own.
ENCHANTED = 99
# Useless without ammunition.
SHOOTING = frozenset({"Bow", "Revolver", "Rifle", "Shotgun", "Gatling"})
# These leave a hand for the shield.
ONE_HANDED = frozenset({"1hSword", "1hAxe", "1hSpear", "Mace", "Staff", "Dagger", "Book", "Knuckle", "Musical", "Whip"})
# A change shows in the bag within this time. What was put on and is not on is left alone for the other.
SETTLE_MS, FAILED_MS = 2_000, 30_000
MOST_REFUSALS = 3
# What every quest for a fourth job gives, from which base level it can be worn, and where: up to 6 more of all six
# traits. Its numbers say nothing (gear_table leaves it out), and no storage takes it. Those of the third jobs are
# written in their quests (JobQuest.gifts).
ACCESSORIES = 8 | 128
GIFTS = {490087: (200, ACCESSORIES)}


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
    if "bag" in s.frame.unread or s.waiting(ActionKind.EQUIP) is not None or bows.is_busy(s):
        return None
    if s.now - s.memory.last_used.get("worn", -SETTLE_MS) < SETTLE_MS:
        return None
    if progress.is_light(s):
        return None
    if (worn := _again(s)) is not None:
        return worn
    if not is_on(s):
        return None
    if (found := best(s, s.frame.bag)) is None:
        return _put_on_a_gift(s)
    item, change = found
    args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}
    label = f"換上{item.name or s.label('item', item.item_id)}"
    what = "攻擊" if change.weapon else "防禦"
    why = f"比身上的好（{what} {change.now} → {change.then}）"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, why, s.profile.where("items", "gear"))


def _again(s: Situation) -> Outcome:
    """What we wore before a quest had us take it all off."""
    kept = s.memory.town.undressed
    for item in s.frame.bag:
        if (mark(item) in kept) and (item.equipped or _is_at_rest(s, item.item_id) or not _still_fits(s, item)):
            # On again, or the new job cannot wear it: from now on it is like any other thing.
            kept.remove(mark(item))
    worn = next((item for item in s.frame.bag if was_worn(s, item)), None)
    if worn is None:
        return None
    args = {"index": worn.index, "item_id": worn.item_id, "fingerprint": worn.fingerprint}
    label = f"換上{worn.name or s.label('item', worn.item_id)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "任務前脫下來的，穿回去", None)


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
            if not _slots(item):
                return None
            taken |= _slots(item)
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
        args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}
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
    found = [(item, change) for item in items if (change := improves(s, item)) is not None]
    return max(found, key=lambda pair: (pair[1].weapon, pair[1].gain, -pair[0].index), default=None)


def improves(s: Situation, item: BagItem, *, later: bool = False) -> Change | None:
    """Better than what is on, and it can be worn now. ``later``: once we have the level, or it is not refused."""
    gear = GEAR.get(item.item_id)
    if gear is None or item.equipped or item.amount <= 0 or item.damaged or item.identified is False:
        return None
    if item.rented or item.has_cards or is_named(s, item.item_id) or not suits(s, gear, later=later):
        # Gear with cards that lies in the bag is there for some use that the player has for it.
        return None
    if s.memory.refused_times(f"equip:{item.item_id}") >= MOST_REFUSALS or (not later and _is_at_rest(s, item.item_id)):
        return None
    if not later and weapons.is_stripped(s, gear.slots):
        return None
    then = worth(s, gear, item.refine or 0) + s.profile.settings.items.gear.card_slot_points * gear.holes
    change = compare(s, gear, then)
    if change is None or change.gain <= 0 or item.item_id in progress.keeps(s):
        # What a quest asks for has to be handed over, and what is worn cannot be.
        return None
    return change


def why_kept(s: Situation, item: BagItem) -> str | None:
    """Why this is not for sale. Of several that are alike one is enough."""
    if was_worn(s, item):
        return "任務前脫下來的，要穿回去"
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
    return GEAR[item.item_id].level <= (s.me.base_level or 0)


def suits(s: Situation, gear: Gear, *, later: bool = False) -> bool:
    level, line = s.me.base_level, LINE_OF.get(s.me.job_id) if s.me.job_id is not None else None
    if line is None or level is None or not can_wear(gear, line) or gear.own == 2:
        return False
    if gear.classes and not gear.classes & form_of(s.me.job_id or 0):
        # Of a fourth job, say, and we are not there yet; whether it is for later, no number of a level tells.
        return False
    return (later or gear.level <= level) and (not gear.until or level <= gear.until)


def can_wear(gear: Gear, line: str) -> bool:
    return bool(gear.wearers >> LINES.index(line) & 1)


def _is_at_rest(s: Situation, item_id: int) -> bool:
    """Refused a moment ago, or said to be on and not on."""
    subject = f"equip:{item_id}"
    asked = s.memory.last_used.get(subject)
    return s.memory.why_suspended(subject) is not None or (asked is not None and s.now - asked < FAILED_MS)


def is_named(s: Situation, item_id: int) -> bool:
    """The player has said something about it: a rule, a number to carry, or that it is to be sold."""
    items = s.profile.settings.items
    hands = [ref for rule in s.config.equip_rules for ref in (rule.right_hand, rule.left_hand) if ref is not None]
    refs = [*items.supplies, *items.sell_whitelist, *hands]
    return is_any(s.profile.names, "item", refs, item_id) is True


# --- comparing -----------------------------------------------------------------------------------


def unarmed(s: Situation) -> bool:
    """With bare hands, or an archer with a knife: whatever does the work is better than that."""
    fight = fighting(s)
    held = next((g.kind for i in s.frame.bag if i.equipped and (g := GEAR.get(i.item_id)) and g.kind), "")
    return not held or (fight is not None and bool(fight.kinds & SHOOTING) and held not in fight.kinds)


def compare(s: Situation, gear: Gear, then: int) -> Change | None:
    """``then``: what the new thing is worth. None: these places are not ours to change."""
    worn = [item for item in s.frame.bag if item.equipped and item.category == "equipment"]
    if any(not _slots(item) for item in worn):
        # Nobody knows where that one is.
        return None
    fight, right = fighting(s), next((item for item in worn if _slots(item) & RIGHT_HAND), None)
    if gear.kind:
        if fight is None or gear.kind not in fight.kinds or _told(s) & RIGHT_HAND:
            return None
        off = _weapon_off(s, gear, fight, worn)
    elif gear.slots & LEFT_HAND:
        off = _shield_off(s, fight, right, worn)
    else:
        off = [item for item in worn if _slots(item) & gear.slots]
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
    left = next((i for i in worn if _slots(i) & LEFT_HAND and not _slots(i) & RIGHT_HAND), None)
    if gear.slots == BOTH_HANDS and left is not None and fight.kinds & ONE_HANDED:
        # A weapon for one hand will do, and the shield stays.
        return None
    if gear.slots == BOTH_HANDS and left is not None and (_told(s) & LEFT_HAND or _worth_on(s, left) is None):
        return None
    return [item for item in worn if _slots(item) & RIGHT_HAND]


def _shield_off(s: Situation, fight: Fight | None, right: BagItem | None, worn: list[BagItem]) -> list[BagItem] | None:
    if _told(s) & LEFT_HAND or (right is not None and _slots(right) & LEFT_HAND):
        return None
    if fight is not None and (right is None or not fight.kinds & ONE_HANDED):
        # What the hand is still to get may take both.
        return None
    off = [item for item in worn if _slots(item) & LEFT_HAND]
    # A second weapon there is no shield.
    return None if any((g := GEAR.get(i.item_id)) is None or g.kind for i in off) else off


def _slots(item: BagItem) -> int:
    return item.equip_slots or item.wear_slots or 0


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
    if item.item_id in progress.keeps(s):
        # A quest has it worn.
        return None
    if gear is None or gear.own == 2 or item.damaged or None in (item.refine, item.options, item.cards):
        return None
    if item.has_cards or item.grade or item.rented or is_named(s, item.item_id):
        return None
    if item.options and gear.level < ENCHANTED:
        return None
    points = s.profile.settings.items.gear
    # What it does besides its numbers these do not tell, so it takes more to replace it.
    effects = points.effect_points * (gear.own + bool(item.options))
    return worth(s, gear, item.refine or 0) + points.card_slot_points * gear.holes + effects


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
    held = next((g.kind for i in s.frame.bag if i.equipped and (g := GEAR.get(i.item_id)) and g.kind), "")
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
    for skill in skills:
        kinds = kinds & {*SKILL_KINDS.get(skill, ())} or kinds
    return Fight(kinds, style.magic)
