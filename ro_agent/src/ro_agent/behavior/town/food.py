"""Food and drink that monsters drop: eaten where it is found, before what was bought (265 §5.24). What heals too little
or is worth more to a shop is loot. Potions, herbs and leaves are another matter: town.potions."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import dataclass

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import HIT_MEMORY_MS
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town.drinker import drinker, level_of, prices
from ro_agent.behavior.town.state import count
from ro_agent.config.models import Supply
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority
from ro_agent.rules.conditions import percent
from ro_agent.rules.food import MEALS, SP_ZENY, SP_ZENY_BY_HAND, Eater, price_of_hp
from ro_agent.rules.food_table import FOODS as FOODS
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.potions import ENOUGH, KINDS
from ro_agent.rules.resources import item_key

SP_RECOVERY = 9  # MG_SRECOVERY, 禪心
# Below this share of HP; potions wait until 70 % and less. On a trip what fits in is eaten: less to carry about.
HUNGRY = 0.88
# Below this share of SP: who fights with magic, and who can strike by hand as well.
THIRSTY, THIRSTY_BY_HAND = 0.5, 0.3
# So much of what it heals must have room in the gap.
FITS = 0.8
# With somebody at us and less than this share of HP the strongest that there is goes first.
PRESSED = 0.45
# With no potion left what is dear is eaten too.
IN_NEED = 0.5
# Between two bites, as with potions (RecoveryItem.cooldown_sec). With the answer of the server one takes so long.
AGAIN_MS, BITE_MS = 500, 600
# No more of it is carried than this share of the weight, nor more than so many times the whole HP and SP.
CARRY_PCT, ENOUGH_SP = 10, 5
# Potions are half of the supply at the least: food is weak, and does not help against hard blows.
HALF = 0.5
CRITICAL = 0.25


@dataclass(frozen=True, slots=True)
class Meal:
    """What is to be eaten next: no potion for the same comes in between."""

    hp: bool
    sp: bool
    # None: the last bite was only a moment ago.
    bite: Intent | None


def is_on(s: Situation) -> bool:
    return s.profile.settings.items.potions.eat_found


def is_free(s: Situation, item_id: int) -> bool:
    """Nobody else has a say in it: no line of the player, no quest, no pet and no rule of the settings."""
    if not is_on(s) or item_id not in MEALS:
        return False
    items, names = s.profile.settings.items, s.profile.names
    companions = (s.frame.pet, s.frame.homunculus)
    if any(c is not None and c.food_item_id == item_id for c in companions):
        return False
    if item_id in progress.keeps(s) or item_id in progress.needed_later(s):
        return False
    # A name that could not be looked up may be this one.
    named = [*items.potions.never_eat, *items.supplies, *items.pickup.skip_items, *_sold_by_the_player(s)]
    rules = [rule.item for rule in s.config.recovery_items]
    return is_any(names, "item", [*named, *rules], item_id) is False


def _sold_by_the_player(s: Situation) -> Iterator[int | str]:
    """The lists that come with the program only say what a map drops."""
    for index, ref in enumerate(s.profile.settings.items.sell_whitelist):
        source = s.profile.where("items", "sell_whitelist", index)
        if source is None or not source.file.startswith("presets/"):
            yield ref


def _eater(s: Situation) -> Eater | None:
    if (who := drinker(s)) is None:
        return None
    base, bonus, _ = (s.me.stats or {}).get("int", (0, 0, 0))
    rate = 1 + (base + bonus) * 0.02 + level_of(s, SP_RECOVERY) * 0.10
    return Eater(who, s.me.max_sp or 0, rate, _sp_zeny(s))


def _sp_zeny(s: Situation) -> float:
    """What an SP is worth to us."""
    if not s.by_hand or _heals_itself(s):
        return SP_ZENY
    return SP_ZENY_BY_HAND if any(skill.sp_cost for skill in s.attack_skills()) else 0.0


def _heals_itself(s: Situation) -> bool:
    ids = {id_of(s.profile.names, "skill", rule.skill) for rule in s.config.buffs if rule.hp_below is not None}
    return any(level_of(s, skill_id) for skill_id in ids if skill_id is not None)


def _sells(s: Situation) -> bool:
    return s.config.town_service.enabled and s.profile.settings.items.sells


def is_ours(s: Situation, item_id: int) -> bool:
    """To be eaten: it heals enough of what we lack, and no shop pays more than that is worth."""
    if item_id not in MEALS or not is_free(s, item_id) or (eater := _eater(s)) is None:
        return False
    return _is_food(s, eater, item_id)


def _is_food(s: Situation, eater: Eater, item_id: int) -> bool:
    return eater.can_use(item_id) and (not _sells(s) or eater.is_worth(item_id, price_of_hp(eater.who, prices(s))))


def to_keep(s: Situation) -> dict[int, int]:
    """Item id to how many of those in the bag stay there, the light ones first."""
    ids = {b.item_id for b in s.frame.bag if b.amount > 0 and b.item_id in MEALS}
    if not ids or (eater := _eater(s)) is None or not s.me.max_weight:
        return {}
    room = s.me.max_weight * CARRY_PCT // 100
    hp, sp = float(ENOUGH * eater.who.max_hp), float(ENOUGH_SP * eater.max_sp)
    kept: dict[int, int] = {}
    ours = [i for i in ids if is_free(s, i) and _is_food(s, eater, i)]
    for i in sorted(ours, key=lambda i: (-_lightness(eater, i), i)):
        lacking = max(hp / eater.hp(i) if eater.hp(i) else 0, sp / eater.sp(i) if eater.sp(i) else 0)
        amount = min(count(s.frame.bag, i), int(room // max(1, MEALS[i].weight)), int(lacking))
        if amount > 0:
            kept[i] = amount
            room -= amount * MEALS[i].weight
            hp, sp = max(0.0, hp - amount * eater.hp(i)), max(0.0, sp - amount * eater.sp(i))
    return kept


def _lightness(eater: Eater, item_id: int) -> float:
    return (eater.hp(item_id) + eater.sp(item_id)) / max(1, MEALS[item_id].weight)


def supplies(s: Situation) -> Iterator[tuple[int, str, Supply]]:
    """For goods.supplies: what is more than that is loot."""
    for item_id, amount in to_keep(s).items():
        yield item_id, MEALS[item_id].name, Supply(keep=amount)


def holds(s: Situation, wanted: float) -> float:
    """HP in the food of the bag, as far as they stand for potions when ``wanted`` are to be carried."""
    kept = to_keep(s)
    if not kept or (eater := _eater(s)) is None:
        return 0.0
    return min(HALF * wanted, sum(eater.hp(i) * amount for i, amount in kept.items()))


def is_loot(s: Situation, item: BagItem) -> bool:
    """Not eaten, or more than can be: for the shop. It used to lie in the storage for good."""
    return bool(MEALS[item.item_id].pays) if item.item_id in MEALS and is_free(s, item.item_id) else False


def is_wanted(s: Situation, item_id: int) -> bool:
    """To be picked up however full the bag is."""
    if item_id not in MEALS or not is_ours(s, item_id):
        return False
    held = sum(MEALS[i].weight * amount for i, amount in to_keep(s).items())
    return held + MEALS[item_id].weight <= (s.me.max_weight or 0) * CARRY_PCT // 100


def is_at_hand(s: Situation) -> bool:
    """Something against low HP is in the bag."""
    kept = to_keep(s)
    return any(MEALS[i].hp for i in kept)


# --- eating ----------------------------------------------------------------------------------------


def next_meal(s: Situation) -> Meal | None:
    """None: nothing is to be eaten now, or a potion is better."""
    hp, max_hp = s.me.hp, s.me.max_hp
    stacks = {b.item_id: b for b in reversed(s.frame.bag) if b.amount > 0 and b.item_id in MEALS}
    if not stacks or not is_on(s) or hp is None or not max_hp or (eater := _eater(s)) is None:
        return None
    free = [i for i in stacks if is_free(s, i) and s.memory.why_suspended(item_key(i)) is None]
    food = [i for i in free if _is_food(s, eater, i)]
    bottles = [i for i in KINDS if count(s.frame.bag, i) and KINDS[i].level <= eater.who.level]
    pressed = bool(s.on_us) and hp < PRESSED * max_hp
    item_id = None
    if not bottles and s.on_us and hp < IN_NEED * max_hp:
        # Whatever a shop would pay for it.
        item_id = max((i for i in free if eater.can_use(i) and eater.hp(i)), key=eater.hp, default=None)
    elif hp < (1.0 if s.memory.town.trip is not None else HUNGRY) * max_hp:
        # More than what the blows of the last seconds take away in the time of one bite.
        lost = sum(amount for _, amount in s.memory.hits) * BITE_MS / HIT_MEMORY_MS if bottles and s.on_us else 0.0
        strongest = max((eater.who.gets(i) for i in bottles), default=0.0) if pressed else 0.0
        least = max(lost, strongest)
        fits = [i for i in food if eater.hp(i) > least and FITS * eater.hp(i) <= max_hp - hp]
        # The heavy ones first: that makes the bag lighter.
        item_id = min(fits, key=lambda i: (eater.hp(i) / max(1, MEALS[i].weight), i), default=None)
    if item_id is not None:
        why = f"HP {percent(hp, max_hp)}，先吃撿到的"
        return Meal(True, False, _bite(s, stacks[item_id], why, critical=hp < CRITICAL * max_hp))
    sp, share = s.me.sp, THIRSTY if eater.sp_zeny == SP_ZENY else THIRSTY_BY_HAND
    if pressed or sp is None or not eater.max_sp or sp >= share * eater.max_sp:
        return None
    fits = [i for i in food if eater.sp(i) and FITS * eater.sp(i) <= eater.max_sp - sp]
    item_id = min(fits, key=lambda i: (eater.sp(i) / max(1, MEALS[i].weight), i), default=None)
    if item_id is None:
        return None
    return Meal(False, True, _bite(s, stacks[item_id], f"SP {percent(sp, eater.max_sp)}，先吃撿到的", critical=False))


def _bite(s: Situation, stack: BagItem, why: str, *, critical: bool) -> Intent | None:
    last = max((at for what, at in s.memory.last_used.items() if what in _KEYS), default=None)
    too_soon = last is not None and s.now - last < AGAIN_MS
    if too_soon or (stack.ready_at_ms is not None and stack.ready_at_ms > s.now):
        return None
    food = MEALS[stack.item_id]
    return s.intent(
        ActionKind.USE_ITEM,
        {"index": stack.index, "item_id": stack.item_id, "fingerprint": stack.fingerprint, "amount": 1},
        Priority.CRITICAL if critical else Priority.RECOVERY,
        f"{food.name} × 1",
        f"{why}，剩 {count(s.frame.bag, stack.item_id)} 個",
        s.profile.where("items", "potions", "eat_found"),
        {item_key(stack.item_id): 1},
    )


_KEYS = frozenset(item_key(item_id) for item_id in MEALS)
