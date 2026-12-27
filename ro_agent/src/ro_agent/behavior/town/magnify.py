"""What there is to make out with a magnifier, and with what (263 §11). Gear drops unidentified: until it is made out
nobody can wear it, and nobody can tell what it is worth."""

from __future__ import annotations

from dataclasses import dataclass

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town.state import Trip, count
from ro_agent.config.models import Supply
from ro_agent.engine.types import ActionKind, BagItem, ShopRow, SkillState

#: 放大鏡, and the one that beginners are given. rAthena item_db: itemskill "MC_IDENTIFY". The free one goes first.
GLASS, FREE_GLASS = 611, 12325
GLASSES = (FREE_GLASS, GLASS)
# 鑑定 of merchants. It asks for no magnifier.
IDENTIFY_SKILL = 40
LABEL = "放大鏡"
# What the tool dealers ask, until one has told his price.
USUAL_PRICE = 40
# How heavy we may get with what is taken out: it goes back on the same trip. From 90% on nothing can be cast.
MAX_LOAD_PCT = 85
# How often on one trip the storage is opened to take such things out.
MAX_ROUNDS = 5


@dataclass(frozen=True, slots=True)
class Seller:
    # As the errand is called: "shop", or "shop:0" for the first of more_shops.
    errand: str
    place: str


def on(s: Situation) -> bool:
    return s.config.town_service.enabled and s.profile.settings.items.identify.enabled


def skill(s: Situation) -> SkillState | None:
    return next((k for k in s.frame.skills if k.skill_id == IDENTIFY_SKILL and k.level > 0), None)


def glasses(s: Situation) -> list[BagItem]:
    found = [item for item in s.frame.bag if item.item_id in GLASSES and item.amount > 0]
    return sorted(found, key=lambda item: (GLASSES.index(item.item_id), item.index))


def casts(s: Situation) -> int:
    """How often the SP will do for the skill."""
    known, sp = skill(s), s.me.sp
    if known is None or sp is None or known.sp_cost is None:
        return 0
    return sp // known.sp_cost if known.sp_cost else s.profile.settings.items.identify.per_trip


def means(s: Situation) -> int:
    """How many things can be made out with what we have: each takes a magnifier of its own."""
    return casts(s) + sum(item.amount for item in glasses(s))


def left(s: Situation, trip: Trip) -> int:
    return max(0, s.profile.settings.items.identify.per_trip - trip.looks.used)


def unknown(s: Situation) -> list[BagItem]:
    return [item for item in s.frame.bag if item.identified is False and item.amount > 0]


def wanted(s: Situation, trip: Trip) -> list[BagItem]:
    """In the bag and still to be made out on this trip."""
    if not on(s) or trip.looks.off:
        return []
    return [item for item in unknown(s) if key(item) not in trip.looks.tried][: left(s, trip)]


def key(item: BagItem) -> str:
    return f"{item.index}:{item.fingerprint}"


def due(s: Situation, trip: Trip) -> bool:
    # A batch out of the storage is taken together: the storage costs a fee each time it is opened.
    return bool(wanted(s, trip)) and means(s) > 0 and not taking(s, trip)


def waits(s: Situation, item: BagItem, zeny: int) -> bool:
    """Neither sold nor put away yet: it is made out first."""
    trip = s.memory.town.trip
    if item.identified is not False or trip is None:
        return False
    soon = means(s) > 0 and "identify" not in trip.done
    return (soon or to_order(s, trip, zeny)) and item in wanted(s, trip)


# --- magnifiers ----------------------------------------------------------------------------------


def seller(s: Situation) -> Seller | None:
    """The nearest shop that has them, or may have them."""
    town = s.config.town_service
    for number, place in enumerate((town.shop_npc, *town.more_shops), start=-1):
        known = town.goods.get(" ".join(place.split()))
        if place and (GLASS in known if known is not None else place not in s.memory.town.no_glasses):
            return Seller("shop" if number < 0 else f"shop:{number}", place)
    return None


def see_shop(s: Situation, place: str, rows: tuple[ShopRow, ...]) -> None:
    if all(row.item_id != GLASS for row in rows):
        s.memory.town.no_glasses.add(place)


def price(s: Situation) -> int:
    asked = s.memory.town.prices.get(GLASS)
    known = (goods.get(GLASS) for goods in s.config.town_service.goods.values())
    return max(1, asked or next((p for p in known if p), USUAL_PRICE))


def supply(s: Situation, zeny: int) -> Supply | None:
    """Some to carry, so that what the next round brings is made out before it goes to the storage."""
    if not on(s) or skill(s) is not None:
        return None
    have, carry = count(s.frame.bag, GLASS), s.profile.settings.items.identify.carry
    # Not another visit to the shop for one or two.
    few = have * 2 <= carry and seller(s) is not None
    return Supply(keep=carry, buy_to=min(carry, have + _for_glasses(s, zeny) // price(s)) if few else 0, excess="keep")


def _for_glasses(s: Situation, zeny: int) -> int:
    return zeny * s.profile.settings.items.identify.zeny_pct // 100


def order(s: Situation, zeny: int) -> int:
    """How many to buy before anything else is done in town."""
    trip = s.memory.town.trip
    if trip is None or skill(s) is not None or means(s) > 0 or s.memory.town.failed(ActionKind.SHOP_BUY):
        return 0
    if GLASS in trip.bought:
        # That was the share for it. A quarter of what is left, again and again, comes to nearly all of it.
        return 0
    things = len(wanted(s, trip)) + (s.memory.town.dusty if fetches(s) else 0)
    carry = s.profile.settings.items.identify.carry
    # What is left of them is carried along: no second visit for those.
    many = min(left(s, trip), things) if things > carry else carry
    return min(many, _for_glasses(s, zeny) // price(s)) if things and not trip.looks.off else 0


def to_order(s: Situation, trip: Trip, zeny: int) -> bool:
    return "glass" not in trip.done and seller(s) is not None and order(s, zeny) > 0


# --- what lies in the storage --------------------------------------------------------------------


def fetches(s: Situation) -> bool:
    town = s.config.town_service
    return on(s) and town.auto_storage and bool(town.storage_npc)


def room(s: Situation, trip: Trip) -> int:
    """How many more to take out now."""
    if not fetches(s) or trip.looks.off or trip.looks.full:
        return 0
    return min(means(s), left(s, trip)) - len(wanted(s, trip))


def liftable(s: Situation, item: BagItem) -> bool:
    if item.unit_weight is None or s.me.weight is None or not s.me.max_weight:
        return False
    return (s.me.weight + item.unit_weight) * 100 <= MAX_LOAD_PCT * s.me.max_weight


def to_fetch(s: Situation, trip: Trip) -> bool:
    rounds = trip.looks.rounds
    return s.memory.town.dusty > 0 and room(s, trip) > 0 and (trip.looks.used in rounds or len(rounds) < MAX_ROUNDS)


def taking(s: Situation, trip: Trip) -> bool:
    store = s.frame.storage
    return store is not None and store.open and "fetch" not in trip.done and to_fetch(s, trip)
