"""The pushcart: supplies out of it, loot into it, only while nothing is at us (265 §6.2, §5.20).
What is done with it in town is in behavior.town.barrow."""

from __future__ import annotations

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.mech import FUEL
from ro_agent.behavior.memory import WINGS
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import departure, food, goods, jobs, potions, pushcart, steeds, travel
from ro_agent.behavior.town.state import count
from ro_agent.config.models import Supply
from ro_agent.config.values import Ref
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority, SourceRef
from ro_agent.rules.conditions import percent
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.potions import KINDS
from ro_agent.rules.resources import amount_of, item_key

# Taking things out must not bring us to the weight at which we could no longer fight.
MOST_WEIGHT_PCT = 85
LOOT_CATEGORIES = ("material", "card")
# Of other supplies: below this part of what we set out with.
LOW_PART = 4
# The change shows a moment after the answer.
SETTLE_MS = 1_000


def before_setting_out(s: Situation) -> Outcome:
    """What the plan needs for hire is fetched at the start, when we stand in the town that has it. Seen live: a knight
    went to the hunting ground first and came straight back for his Peco Peco. In a party the part in it, taken up in
    town, may ask for one too: a leader came through a gate, turned round for a gryphon and two of us died there."""
    town = s.memory.town
    us = s.memory.company
    if town.trip is not None or not travel.is_home(s, s.me.map) or (town.last_trip is not None and us.part is None):
        return None
    if (s.config.party_follow.enabled and us.part is None) or jobs.due(s) is not None:
        return None
    return _for_hire(s)


def _for_hire(s: Situation) -> Outcome:
    if s.safe and pushcart.lacks(s) and goods.budget(s) >= pushcart.FEE and departure.can_request(s, pushcart.ERRAND):
        return departure.start(s, pushcart.ERRAND, "技能要用手推車，回城租一台")
    if s.safe and (steed := steeds.wanted(s)) is not None and departure.can_request(s, steeds.ERRAND):
        return departure.start(s, steeds.ERRAND, f"流派要有{steed.rental.thing}，去租")
    return None


def look_after(s: Situation) -> Outcome:
    if (out := _for_hire(s)) is not None:
        return out
    cart = s.profile.settings.items.cart
    if not cart.enabled:
        return None
    if s.frame.has_cart is not True or s.frame.cart is None:
        text = "沒有帶手推車" if s.frame.has_cart is False else "讀不到手推車的內容"
        s.skip("手推車", text, s.profile.where("items", "cart"))
        return None
    if not s.safe or s.me.casting is not False:
        return None
    if s.waiting(ActionKind.CART_TAKE, ActionKind.CART_PUT) is not None:
        # The weight is about to change: too much of it now is no reason yet to pause or to go to town.
        return Hold("等待手推車搬動的結果")
    if s.locked(ActionKind.CART_TAKE, ActionKind.CART_PUT) is not None:
        s.skip("手推車", "上一次搬動的結果不明，對帳前不再搬", s.profile.where("items", "cart"))
        return None
    return _refill(s) or _potions(s) or _supplies(s) or _for_the_quest(s) or _put_loot(s)


def _refill(s: Situation) -> Intent | None:
    for ref, rule in s.profile.settings.items.cart.refill_to_bag.items():
        label, item_id = s.label("item", ref), id_of(s.profile.names, "item", ref)
        source = s.profile.where("items", "cart", "refill_to_bag", ref)
        if item_id is None:
            s.skip(label, "查不到這個物品", source)
            continue
        have = amount_of(s.frame, item_key(item_id))
        if have is None or have >= rule.bag_min or _not_now(s, item_id, label, source):
            continue
        stacks = [b for b in s.frame.cart or () if b.item_id == item_id and b.amount > 0]
        if not stacks:
            s.skip(label, "手推車裡沒有", source)
            continue
        stack = min(stacks, key=lambda b: b.index)
        amount = min(max(rule.bag_keep, rule.bag_min) - have, stack.amount, _room(s, stack))
        if amount <= 0:
            s.skip(label, "拿了會太重，或重量未知", source)
            continue
        reason = f"身上 {have} 個，少於 {rule.bag_min}"
        return moved(s, ActionKind.CART_TAKE, stack, amount, f"從手推車拿{label} × {amount}", reason, source)
    return None


def _potions(s: Situation) -> Intent | None:
    who, source = potions.drinker(s), s.profile.where("items", "cart")
    if who is None or not s.profile.settings.items.potions.enabled:
        return None
    low, full = s.profile.settings.items.cart.potions_hp_times
    if (left := who.holds(potions.bag(s))) >= low * who.max_hp:
        return None
    stacks = [b for b in s.frame.cart or () if b.item_id in KINDS and KINDS[b.item_id].level <= who.level]
    for stack in sorted(stacks, key=lambda b: (-who.gets(b.item_id), b.index)):
        label = KINDS[stack.item_id].name
        wanted = -(-(full * who.max_hp - left) // who.gets(stack.item_id))
        amount = min(int(wanted), stack.amount, _room(s, stack))
        if amount > 0 and not _not_now(s, stack.item_id, label, source):
            reason = f"身上的藥水只夠補 {int(left)} HP"
            return moved(s, ActionKind.CART_TAKE, stack, amount, f"從手推車拿{label} × {amount}", reason, source)
    return None


def _supplies(s: Situation) -> Intent | None:
    """Arrows and wings that were put there in town, or found."""
    source = s.profile.where("items", "cart")
    for item_id, label, supply in goods.supplies(s):
        have, wanted = goods.have(s, item_id), max(supply.keep, supply.buy_to)
        if item_id in KINDS or have >= max(supply.min, -(-wanted // LOW_PART)):
            continue
        stack = next((b for b in s.frame.cart or () if b.item_id == item_id and b.amount > 0), None)
        if stack is None or (amount := min(wanted - have, stack.amount, _room(s, stack))) <= 0:
            continue
        if not _not_now(s, item_id, label, source):
            reason = f"身上剩 {count(s.frame.bag, item_id)} 個"
            return moved(s, ActionKind.CART_TAKE, stack, amount, f"從手推車拿{label} × {amount}", reason, source)
    return None


def _for_the_quest(s: Situation) -> Intent | None:
    """The NPC takes it out of the bag only."""
    step = progress.due(s)
    for item in step.items if step is not None else ():
        have = count(s.frame.bag, item.item)
        stack = next((b for b in s.frame.cart or () if b.item_id == item.item and b.amount > 0), None)
        if stack is None or (amount := min(item.count - have, stack.amount, _room(s, stack))) <= 0:
            continue
        source = s.profile.where("items", "cart")
        if not _not_now(s, item.item, item.name, source):
            label = f"從手推車拿{item.name} × {amount}"
            return moved(s, ActionKind.CART_TAKE, stack, amount, label, "轉職任務要用", source)
    return None


def _room(s: Situation, stack: BagItem) -> int:
    if stack.unit_weight == 0:
        return stack.amount
    if stack.unit_weight is None or s.me.weight is None or not s.me.max_weight:
        return 0
    return max(0, s.me.max_weight * MOST_WEIGHT_PCT // 100 - s.me.weight) // stack.unit_weight


def _put_loot(s: Situation) -> Intent | None:
    limit = s.profile.settings.items.cart.put_loot_when_bag_weight_above
    source = s.profile.where("items", "cart", "put_loot_when_bag_weight_above")
    if s.me.weight is None or not s.me.max_weight or s.me.weight * 100 <= limit * s.me.max_weight:
        return None
    needed = _needed(s)
    # Seen live: the one ore for the blacksmith went into the cart, and off we were for another.
    quest = progress.keeps(s)
    loot = [b for b in s.frame.bag if b.item_id not in quest and _is_loot(s, b, needed)]
    for stack in sorted(loot, key=lambda b: (-(b.unit_weight or 0) * b.amount, b.index)):
        label = stack.name or s.label("item", stack.item_id)
        if _not_now(s, stack.item_id, label, source):
            continue
        reason = f"負重 {percent(s.me.weight, s.me.max_weight)}，超過 {limit}%"
        return moved(
            s, ActionKind.CART_PUT, stack, stack.amount, f"把{label} × {stack.amount} 放進手推車", reason, source
        )
    return None


def _needed(s: Situation) -> list[Ref]:
    """What the settings name for use: none of it is loot."""
    config, items = s.config, s.profile.settings.items
    gear = [ref for rule in config.equip_rules for ref in (rule.right_hand, rule.left_hand) if ref is not None]
    return [
        *(rule.item for rule in config.recovery_items),
        *config.combat.auto_ammo,
        *gear,
        # Without a number it only says where the rest goes.
        *(ref for ref, supply in items.supplies.items() if supply.excess == "keep" or supply != Supply()),
        *items.cart.refill_to_bag,
    ]


def _is_loot(s: Situation, stack: BagItem, needed: list[Ref]) -> bool:
    companions = (s.frame.pet, s.frame.homunculus)
    kept = {*WINGS, FUEL, *(c.food_item_id for c in companions if c is not None)}
    if stack.amount <= 0 or stack.equipped or stack.favorite or stack.item_id in kept:
        return False
    if is_any(s.profile.names, "item", needed, stack.item_id) is not False or potions.is_ours(s, stack.item_id):
        # Also when a name could not be looked up: it may be this one.
        return False
    if food.is_ours(s, stack.item_id):
        return False
    return stack.category in LOOT_CATEGORIES or s.context.counters.get(f"collected:{stack.item_id}", 0) > 0


def _not_now(s: Situation, item_id: int, label: str, source: SourceRef | None) -> bool:
    if (refused := s.memory.why_suspended(f"cart:{item_id}")) is not None:
        s.skip(label, refused, source)
        return True
    return s.now - s.memory.last_used.get(f"cart:{item_id}", -SETTLE_MS) < SETTLE_MS


def moved(
    s: Situation, kind: ActionKind, stack: BagItem, amount: int, label: str, reason: str, source: SourceRef | None
) -> Intent:
    args = {"index": stack.index, "item_id": stack.item_id, "fingerprint": stack.fingerprint, "amount": amount}
    return s.intent(kind, args, Priority.SUPPORT, label, reason, source)
