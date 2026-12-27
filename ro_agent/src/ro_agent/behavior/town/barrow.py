"""The pushcart in town: emptied into the storage and the shop, filled with potions (265 §5.20). behavior.town.pushcart
rents it."""

from __future__ import annotations

from ro_agent.behavior import cart
from ro_agent.behavior.loot import BAG_SLOTS
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import goods, potions, travel
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import ActionKind, BagItem, Intent, StorageState
from ro_agent.rules.potions import KINDS
from ro_agent.rules.unstorable_table import UNSTORABLE

# As much of it as the bag takes, for the sale (goods.fits would leave room for the way).
FULL_PCT = 85
# How often what is in the cart is carried to the shop, and how often it is filled with potions, on one trip.
MOST_LOADS, MOST_FILLS = 8, 2
# So many times our own HP stay in the bag, the other potions ride in the cart.
AT_HAND = 6
UNLOAD, FILL = "unload", "fill"


def _on(s: Situation) -> bool:
    return s.profile.settings.items.cart.enabled


def _there(s: Situation) -> bool:
    return _on(s) and s.frame.has_cart is True and s.frame.cart is not None


# --- emptying ------------------------------------------------------------------------------------


def _for_sale(s: Situation) -> list[BagItem]:
    trip = s.memory.town.trip
    if not goods.sells(s) or trip is None or trip.loads >= MOST_LOADS:
        return []
    kept = goods.in_use(s) | {item_id for item_id, _, _ in goods.supplies(s)}
    return [
        item
        for item in sorted(s.frame.cart or (), key=lambda i: i.index)
        if item.amount > 0
        and item.item_id not in kept
        and item.item_id not in trip.refused
        and item.fingerprint not in s.memory.town.unsold
        and goods.why_not_sold(s, item) is None
    ]


def to_unload(s: Situation) -> bool:
    """When the bag has nothing more to sell, and before the money for the potions is reckoned."""
    if goods.to_sell(s):
        return False
    return _there(s) and not s.memory.town.failed(ActionKind.CART_TAKE) and bool(_for_sale(s))


def unload(s: Situation, trip: Trip) -> Outcome:
    """Into the bag as much as it holds; the shop comes next, and then the rest."""
    if (closing := travel.close_windows(s)) is not None:
        return closing
    if (waits := _moving(s)) is not None:
        return waits
    most = FULL_PCT * (s.me.max_weight or 0) // 100
    for item in _for_sale(s):
        each = item.unit_weight or 0
        amount = min(item.amount, max(0, most - (s.me.weight or 0)) // each if each else item.amount)
        if amount > 0 and len(s.frame.bag) < BAG_SLOTS - 1:
            # Now: with this in the bag there may be no room for more, and then it is not our turn again.
            trip.done.discard("shop")
            label = f"從手推車拿{goods.name_of(s, item)} × {amount}"
            source = s.profile.where("items", "cart")
            return cart.moved(s, ActionKind.CART_TAKE, item, amount, label, "拿去賣", source)
    trip.loads += 1
    trip.done.discard("shop")
    return None


def to_put_away(s: Situation) -> BagItem | None:
    """Of the cart, straight into the storage: neither for sale nor a supply."""
    trip = s.memory.town.trip
    if not _there(s) or trip is None or s.profile.settings.items.default_excess != "store":
        return None
    if s.memory.town.failed(ActionKind.CART_TO_STORAGE):
        return None
    kept = goods.in_use(s) | {item_id for item_id, _, _ in goods.supplies(s)}
    for item in sorted(s.frame.cart or (), key=lambda i: i.index):
        ours = item.item_id in kept or item.item_id in KINDS or item.item_id in trip.refused or item.bound
        ours = ours or item.item_id in UNSTORABLE
        if item.amount > 0 and not ours and goods.why_not_sold(s, item) is not None:
            return item
    return None


def put_away(s: Situation, store: StorageState) -> Intent | Hold | None:
    item = to_put_away(s)
    if item is None:
        return None
    if (waits := _moving(s)) is not None:
        return waits
    if store.used is not None and store.max is not None and store.used >= store.max:
        return None
    label = f"存倉：{goods.name_of(s, item)} × {item.amount}（手推車）"
    source = s.where("town_service", "auto_storage")
    return cart.moved(s, ActionKind.CART_TO_STORAGE, item, item.amount, label, "手推車裡的戰利品", source)


# --- filling -------------------------------------------------------------------------------------


def to_fill(s: Situation, trip: Trip) -> bool:
    """Once the bag has its potions, what is more than we need at hand rides in the cart, and more is bought."""
    who = potions.drinker(s)
    if not _there(s) or who is None or trip.fills >= MOST_FILLS or not s.profile.settings.items.potions.enabled:
        return False
    if s.memory.town.failed(ActionKind.CART_PUT) or potions.pace_of(s) is None or not trip.bought & KINDS.keys():
        return False
    return potions.wants_more(s) and _next(s) is not None


def _next(s: Situation) -> tuple[BagItem, int] | None:
    who, trip = potions.drinker(s), s.memory.town.trip
    if who is None:
        return None
    # Seen live: a blacksmith bought 63 red potions, pushed them, had none in the bag and bought 63 again, eleven times,
    # until there were 3,146 of 15,629 Zeny left. The shop came before this could count a round.
    pushed = {} if trip is None else trip.pushed
    over = who.holds(potions.bag(s)) - AT_HAND * who.max_hp
    # The weak and heavy ones go first.
    stacks = [b for b in s.frame.bag if b.amount > 0 and potions.is_ours(s, b.item_id)]
    stacks = [b for b in stacks if pushed.get(b.item_id, 0) < MOST_FILLS]
    for stack in sorted(stacks, key=lambda b: (who.gets(b.item_id) / KINDS[b.item_id].weight, b.index)):
        if (amount := min(stack.amount, int(over // who.gets(stack.item_id)))) > 0:
            return stack, amount
    return None


def fill(s: Situation, trip: Trip) -> Outcome:
    if (closing := travel.close_windows(s)) is not None:
        return closing
    if (waits := _moving(s)) is not None:
        return waits
    if (found := _next(s)) is not None and not s.memory.town.failed(ActionKind.CART_PUT):
        stack, amount = found
        trip.pushed[stack.item_id] = trip.pushed.get(stack.item_id, 0) + 1
        label = f"把{goods.name_of(s, stack)} × {amount} 放進手推車"
        return cart.moved(
            s, ActionKind.CART_PUT, stack, amount, label, "身上夠用了，其他的用推的", s.profile.where("items", "cart")
        )
    trip.fills += 1
    trip.potions = None
    trip.bought.clear()
    trip.done = {name for name in trip.done if not name.startswith("shop")}
    return None


def _moving(s: Situation) -> Hold | None:
    kinds = (ActionKind.CART_TAKE, ActionKind.CART_PUT, ActionKind.CART_TO_STORAGE)
    if s.waiting(*kinds) is not None or s.locked(*kinds) is not None:
        return Hold("等待手推車搬動的結果")
    return None
