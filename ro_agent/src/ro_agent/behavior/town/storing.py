"""What goes into the storage and what comes out of it, and with that the last word on each thing in the bag."""

from __future__ import annotations

from ro_agent.behavior import combat, shafts
from ro_agent.behavior.groups import enough, group_of
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import brews, goods, ores, stock
from ro_agent.behavior.town.counter import Move
from ro_agent.config.models import ItemsFile, Supply
from ro_agent.engine.types import ActionKind, BagItem
from ro_agent.rules.bag import MAX_WEIGHT_PCT
from ro_agent.rules.names import id_of
from ro_agent.rules.quiver_table import QUIVERS
from ro_agent.rules.unstorable_table import UNSTORABLE
from ro_agent.rules.worth_table import PAYS

# What no shop wants waits for the next visit to the storage below this share of the weight.
LEFTOVER_PCT = 10
# So much is taken out of the storage of ammunition that no supply is written for.
SOME_AMMO = 500
# Out of the storage at most so many things at once, to be sold when there is no money at all.
MOST_FOR_SALE = 10
# What is of no use comes out of the storage to be sold when the lot of it brings this much: each one takes a second.
LOT_ZENY = 1_000


def verdicts(s: Situation) -> list[goods.Verdict]:
    """The one answer to it: the trip goes by this, and the console shows it."""
    rules = {item_id: supply for item_id, _, supply in goods.supplies(s)}
    found, later = goods.to_be_sold(s, rules), goods.arrow_plan(s).later
    for one in found:
        rest = one.spare
        if one.sell:
            # A stack is only divided when a number says how much of it is worth keeping.
            divided = one.sell < rest and (goods.too_many(s, one.item) is not None or later.get(one.item.item_id))
            rest = rest - one.sell if divided else 0
        if rest <= 0:
            continue
        rule = rules.get(one.item.item_id)
        stays = _why_not_stored(s, one.item, rule)
        if stays is None:
            one.store = max(0, rest - goods.for_the_smith(s, one.item))
        if one.sell:
            continue
        if stays is not None:
            one.why = stays
        elif not one.store:
            one.why = "等一下精煉或插卡要用"
        elif (waits := ores.why_put_by(s, one.item)) is not None:
            one.why = waits
        elif rule is not None:
            one.why = f"超過要帶的 {goods.carried(rule):,} 個"
    return found


def _why_not_stored(s: Situation, item: BagItem, rule: Supply | None) -> str | None:
    refused, trip = s.memory.town.refused(ActionKind.STORAGE_PUT), s.memory.town.trip
    word = rule.excess if rule is not None else _excess(s.profile.settings.items, item)
    if word != "store" and not stock.is_wanted(s, item.item_id):
        return "設定為留在身上"
    if item.item_id in refused:
        return f"這趟被拒絕：{refused[item.item_id]}"
    if trip is not None and item.fingerprint in trip.leftover:
        return "商店不收，下次回城再存倉"
    if item.bound:
        # Such things stay with the character; the storage may refuse them. Seen live: it says nothing when it does,
        # and each trip stood there for twenty seconds.
        return "綁定的東西，留在身上"
    return "倉庫不收，留在身上" if item.item_id in UNSTORABLE else None


def _excess(items: ItemsFile, item: BagItem) -> str:
    if item.item_id in QUIVERS:
        return "store"
    if (word := items.groups.get(group_of(item.item_id) or "")) in ("store", "keep"):
        return word
    if item.category == "equipment" and items.equipment in ("store", "keep"):
        return items.equipment
    return items.default_excess


def to_store(s: Situation) -> list[Move]:
    return [Move(one.item, one.store, goods.name_of(s, one.item)) for one in verdicts(s) if one.store]


def leftover_is_heavy(s: Situation) -> bool:
    """Whether what no shop would have is worth a second way to the storage."""
    trip = s.memory.town.trip
    if trip is None or not trip.leftover:
        return False
    left = [item for item in s.frame.bag or () if item.fingerprint in trip.leftover]
    if not s.me.max_weight or any(item.unit_weight is None for item in left):
        return True
    return sum((item.unit_weight or 0) * item.amount for item in left) * 100 >= LEFTOVER_PCT * s.me.max_weight


def for_sale_in(s: Situation, stored: tuple[BagItem, ...]) -> BagItem | None:
    """With no money at all: something out of the storage that the settings let us sell, but no gear. Who saves
    for the next job only takes the jewels: seen live, 24 opals for 72,000 Zeny lay there from before. So does who has
    nothing for potions: a gunslinger went out with 53 Zeny and four potions, and six pearls for 18,000 lay there."""
    if not goods.sells(s):
        return None
    poor, items = goods.stranded(s), s.profile.settings.items
    jewels = bool(items.sell_others_below_zeny) and (progress.saving(s) or s.broke)
    # Once the shop has been left, what comes out would only be carried along.
    clears = items.clear_storage and (s.memory.town.trip is None or "shop" not in s.memory.town.trip.done)
    if not (poor or jewels or clears):
        return None
    if (poor or clears) and len(goods.to_sell(s)) >= MOST_FOR_SALE:
        return None
    refused = {*s.memory.town.refused(ActionKind.STORAGE_TAKE), *s.memory.town.refused(ActionKind.SHOP_SELL)}
    carried_along = {item_id for item_id, _, _ in goods.supplies(s)} | goods.in_use(s)
    return next(
        (
            item
            for item in sorted(stored, key=lambda i: i.index)
            if item.amount > 0
            and (
                # The storage is that of the whole account: the gear in it may be for another character.
                (poor and item.category != "equipment")
                or (jewels and item.item_id in goods.JEWELS)
                or (clears and _is_only_in_the_way(s, item))
            )
            and item.item_id not in carried_along
            and item.item_id not in refused
            and item.fingerprint not in s.memory.town.unsold
            and goods.why_not_sold(s, item) is None
        ),
        None,
    )


def _is_only_in_the_way(s: Situation, item: BagItem) -> bool:
    """No gear: the player may have put it there for another character. And once a trip: seen live, what counted as too
    much in the storage was too little once it was in the bag, and went to and fro eight times a second."""
    if item.category == "equipment" or (s.memory.town.trip is not None and item.item_id in s.memory.town.trip.cleared):
        return False
    return PAYS.get(item.item_id, 0) * too_many_in(s, item) >= LOT_ZENY


def too_many_in(s: Situation, item: BagItem) -> int:
    """How many of a stack in the storage are to be sold."""
    most = enough(s, item.item_id, of_the_account=True)
    return item.amount if most is None else max(0, item.amount - most)


def fits_to_sell(s: Situation, item: BagItem) -> int:
    """How many can go from the storage to the shop. They are gone before we set out."""
    each = s.memory.town.weights.get(item.item_id, item.unit_weight)
    if s.me.weight is None or not s.me.max_weight or each is None:
        return 0
    room = max(0, MAX_WEIGHT_PCT * s.me.max_weight // 100 - s.me.weight)
    amount = item.amount if goods.stranded(s) else too_many_in(s, item)
    return min(amount, room // each) if each else amount


def to_take(s: Situation) -> list[tuple[int, int, str]]:
    """(item id, how many are missing, label), whether or not the storage has them."""
    refused = s.memory.town.refused(ActionKind.STORAGE_TAKE)
    # Quivers lie there for nothing while arrows are bought.
    wanted = {item_id: (_to_have(s, item_id, supply), label) for item_id, label, supply in goods.supplies(s)}
    if combat.out_of_ammo(s):
        # Any kind that can be shot will do, also one that we do not usually carry.
        kinds = {ref: id_of(s.profile.names, "item", ref) for ref in shafts.refs(s)}
        wanted |= {i: (SOME_AMMO, s.label("item", r)) for r, i in kinds.items() if i is not None and i not in wanted}
    wanted |= {item_id: (count, goods.called(s, item_id)) for item_id, count in progress.lacked(s).items()}
    wanted |= {item.item: (item.count, item.name) for item in progress.to_fetch(s)}
    missing = [
        (item_id, keep - there, label)
        for item_id, (keep, label) in wanted.items()
        if (there := goods.have(s, item_id)) < keep and item_id not in refused
    ]
    loot = goods.arrow_plan(s).fetch if goods.crafts_later(s) else {}
    # Herbs for potions, and what it takes to make them.
    loot = {**loot, **brews.plan(s).fetch}
    return [*missing, *((i, n, goods.called(s, i)) for i, n in loot.items() if i not in refused and i not in wanted)]


def _to_have(s: Situation, item_id: int, supply: Supply) -> int:
    return max(supply.keep, supply.buy_to) if item_id in s.memory.town.quivers else supply.keep
