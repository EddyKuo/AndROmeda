"""What to buy with the money and the room that there are, and whether a shop is worth the way."""

from __future__ import annotations

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods, magnify, potions
from ro_agent.behavior.town.counter import Purchase
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.state import damaged, wings_home
from ro_agent.config.models import Supply
from ro_agent.engine.types import ShopRow
from ro_agent.rules.bag import BUTTERFLY_WING, FLY_WING, MAX_WEIGHT_PCT, WING_ZENY
from ro_agent.rules.boost_table import SYRUP
from ro_agent.rules.one_way_table import ONE_WAY

# The shops take no more than this many of one thing at once.
MOST_AT_ONCE = 30_000
NOT_SOLD = "商店沒有賣"
# Less than this buys nothing that is worth the way to the shop.
POOR_ZENY = 50


def sold_at(s: Situation, place: str) -> bool:
    """Whether the shop has something that is to be bought; also when it is not known what it has."""
    key, trip = " ".join(place.split()), s.memory.town.trip
    known = s.config.town_service.goods.get(key)
    # Seen live: at the dealer in arrows a new ground was chosen, and an archer walked half a minute back to the shop
    # that it had just left, for the wings that it had no money for, and then to the arrows again.
    passed = trip.passed.get(key, set()) if trip is not None else set()
    return known is None or any(item_id in known and item_id not in passed for item_id, *_ in goods.to_buy(s))


def takes_any(s: Situation) -> bool:
    """Whether there is room and money for any of what is to be bought. Else the way to the shop is for nothing."""
    trip = s.memory.town.trip
    if trip is not None and trip.looks.buying:
        return True
    if (s.me.zeny or 0) < POOR_ZENY and not combat.out_of_ammo(s):
        # Seen live: a new thief walked for half a minute to the shop with 11 Zeny.
        return False
    # Of the potions there are as many wanted as there is room for.
    # Seen live: a mage with 447 Zeny went to the shop for a wing of 1,000 and came out as it went in.
    # Seen live: a novice with one wing of three and 3,385 Zeny walked back over half the town and bought nothing, for a
    # second wing may cost no more than a quarter of the money.
    return any(
        potions.is_ours(s, i)
        or (
            fits(s, i, wanted) != 0
            and not goods.out_of_reach(s, str(i))
            and _pays_a_wing(s, i, supply, goods.budget(s)) != 0
        )
        for i, wanted, _, supply in goods.to_buy(s)
    )


def fits(s: Situation, item_id: int, wanted: int) -> int | None:
    """How many of ``wanted`` can be taken along, with what is to be sold gone; None: a weight is not known."""
    limit, each = goods.weight_limit(s), s.memory.town.weights.get(item_id)
    if limit is not None and s.me.max_weight and (item_id in progress.materials(s) or _leads_home(s, item_id)):
        # A few things that a quest waits for, whatever is carried besides. And the wing. Seen live: a Ranger with
        # 121,000 Zeny set out at 59 percent, with none, and walked home from Payon for three and four minutes.
        limit = MAX_WEIGHT_PCT * s.me.max_weight // 100
    if limit is None or s.me.weight is None or not s.me.max_weight or each is None:
        return None
    for_sale = sum(m.amount * (m.item.unit_weight or 0) for m in goods.to_sell(s))
    now = MAX_WEIGHT_PCT * s.me.max_weight // 100 - s.me.weight
    room = max(0, min(now, limit - (s.me.weight - for_sale)))
    return wanted if each == 0 else _at_least(s, item_id, wanted, min(wanted, room // each), s.me.weight, each)


def _leads_home(s: Situation, item_id: int) -> bool:
    """The one wing back to town, while there is none."""
    return item_id == BUTTERFLY_WING and not wings_home(s.frame.bag)


def _at_least(s: Situation, item_id: int, wanted: int, amount: int, weight: int, each: int) -> int:
    """``amount``, or more when that leaves us below supply.min: a heavy bag that cannot be made lighter is no reason to
    stand in town without an arrow. Never so much that we could not fight or rest any more."""
    least = next((supply.min for i, _, supply in goods.written(s) if i == item_id), 0)
    if item_id == magnify.GLASS:
        # They weigh next to nothing, and with none we go to the shop first the next time.
        least = max(least, s.profile.settings.items.identify.carry)
    there = goods.have(s, item_id)
    # The second leaves room for the loot of a round, as long as there is any.
    town = s.config.town_service
    for share in (town.return_weight_pct - 1, goods.most_pct(s) - town.room_for_loot_pct, goods.most_pct(s)):
        if there + amount >= least or not each:
            break
        room = min(share, goods.most_pct(s)) * (s.me.max_weight or 0) // 100 - weight
        amount = max(amount, min(wanted, room // each))
    return amount


def _pays_a_wing(s: Situation, item_id: int, supply: Supply, left: int, price: int | None = None) -> int | None:
    """The most wings of this kind that this much money may go on. None: it is no wing."""
    price = price or s.memory.town.prices.get(item_id) or WING_ZENY.get(item_id)
    if price is None:
        return None
    if item_id == FLY_WING:
        # They go fast when they are used for the search, and must not take the money for potions and arrows.
        if not s.config.teleport_search.use_wings:
            return None
        # But the least for the boss of a quest: that one is found with wings only. Seen live: 25 of the 54 that were
        # missing were bought, with money for all of them, and so the stalker went back to earn some more.
        foe = s.memory.quest.foe is not None
        least = min(potions.FOE_LEAST_WINGS, supply.buy_to) - goods.have(s, item_id) if foe else 0
        return max(goods.for_wings(s, left) // price, min(least, left // price))
    if item_id != BUTTERFLY_WING:
        return None
    # They cost as much as twenty potions: with little money no more than the player wants at least.
    share = max(max(1, supply.min) - goods.have(s, item_id), goods.for_wings(s, left) // price)
    # But for the towns of a quest each: without one the next stop is this shop again. Seen live: a merchant with 6,042
    # Zeny bought one three times, and walked out of the city 33 seconds each time.
    ahead = min(s.memory.quest.wings, supply.buy_to) - goods.have(s, item_id)
    return max(share, min(ahead, (left - goods.SPARE_FOR_WINGS) // price))


def _needs_the_wing(s: Situation) -> bool:
    """From where we go next only a wing or the Kafra leads home."""
    ground = (s.config.lock_map.map or "").casefold()
    return ground in ONE_WAY or s.memory.town.stranded or goods.guild_is_far(s)


def purchases(s: Situation, rows: tuple[ShopRow, ...]) -> tuple[list[Purchase], list[str]]:
    """What to buy at these prices, and why something wanted is not bought or not in full."""
    trip_prices, left = s.memory.town.prices, goods.budget(s, For.PURCHASE)
    capped = left < goods.budget(s)
    # With no limit set the game tells what there is in the purse: then that is the reason, not the settings.
    by_game = not capped and left == s.frame.pay_once and left < (s.me.zeny or 0)
    if goods.saves_for_repair(s):
        # The repair comes after the shop when the money has to come from there, and arrows are of no use without it.
        left, by_game = (
            max(0, left - s.config.town_service.repair_zeny * max(1, damaged(s.frame)) - goods.FEE_ZENY),
            False,
        )
    limit, weight = goods.weight_limit(s), s.me.weight
    shot = goods.ammo(s)
    if not any(row.item_id in shot for row in rows) and (first_shots := goods.for_the_first_shots(s)):
        # The shop with the ammunition is still to come.
        left, by_game = max(0, left - first_shots), False
    out: list[Purchase] = []
    notes: list[str] = []
    # First what the player wants at least, or a wing to search with takes the money for the one that brings us home;
    # then potions, then what is only good to have.
    # Before all of it the wing without which there is no way back from where we go next.
    needed = BUTTERFLY_WING if _needs_the_wing(s) else None
    # Ammunition comes before the potions too: an archer went out with one arrow more, the money gone on red potions.

    # Seen live: with 938 red bullets in the bag a gunslinger gave 1,585 of its 1,588 Zeny for bullets of poison.
    def held(item_id: int) -> int:
        return goods.loaded_with(s, item_id) if item_id in shot else goods.have(s, item_id)

    # SP decide that fight. Seen live: 47 potions filled the bag, and none of the 12 syrups found room.
    foes = SYRUP if s.memory.quest.foe is not None else None

    def rank(ware: tuple[int, int, str, Supply]) -> int:
        if ware[0] == needed and not goods.have(s, ware[0]):
            return -1
        if held(ware[0]) < max(ware[3].min, max(1, s.memory.quest.wings) if ware[0] == BUTTERFLY_WING else 0):
            # Also without a ``min``: the way home on foot takes longer than all the shopping.
            return 0

        if (ware[0] in shot and goods.have(s, ware[0]) >= ware[3].min) or ware[0] == foes:
            return 1
        return 2 if potions.is_ours(s, ware[0]) else 3

    missing = sorted(goods.to_buy(s), key=rank)
    if goods.saves_for_the_wing(s):
        missing = [ware for ware in missing if ware[0] == BUTTERFLY_WING or potions.is_ours(s, ware[0])]
    # Too heavy to take all of it: some of everything then, or the first kind leaves no room for the others. There were
    # as many potions planned as there is room for.
    weights = {item_id: wanted * (s.memory.town.weights.get(item_id) or 0) for item_id, wanted, _, _ in missing}
    drinks = sum(heavy for item_id, heavy in weights.items() if potions.is_ours(s, item_id))
    heavy = sum(weights.values()) - drinks
    room = max(0, limit - weight - drinks) if limit is not None and weight is not None else 0
    quest = {*progress.materials(s), foes}
    for item_id, wanted, label, supply in missing:
        offers = [row for row in rows if row.item_id == item_id and row.price > 0]
        if not offers:
            if s.memory.town.trip is None or item_id not in s.memory.town.trip.offered:
                notes.append(f"{NOT_SOLD}{label}")
            continue
        row = min(offers, key=lambda r: r.price)
        first = trip_prices.get(item_id, row.price)
        if supply.max_price and row.price > supply.max_price:
            notes.append(f"{label}一個 {row.price:,} Zeny，超過設定的 {supply.max_price:,}")
            continue
        if row.price > first:
            notes.append(f"{label}從 {first:,} 漲到 {row.price:,} Zeny，先不買")
            continue
        each = s.memory.town.weights.get(item_id)
        if each is None or limit is None or weight is None:
            notes.append(f"{label}的重量未知，不買")
            continue
        amount = min(wanted, MOST_AT_ONCE, wanted if row.stock is None else row.stock)
        # What a quest waits for is a few things, and not shared out: of one rosary that would be none.
        shared = room < heavy and not potions.is_ours(s, item_id) and item_id not in quest
        if each and shared and (share := wanted * room // heavy) < amount:
            most = _at_least(s, item_id, amount, share, weight, each)
            # The shares are rounded down, and a fifth of five wings is none. Seen live: a Ranger with 272,000 Zeny went
            # without one from the shop in Prontera to the camp of the expedition, and stood there.
            if (most := max(most, 1) if _leads_home(s, item_id) else most) < amount:
                amount = most
                notes.append(f"{label}受負重上限限制，只買 {amount:,} 個")
        if (wings := _pays_a_wing(s, item_id, supply, left, row.price)) is not None:
            amount = min(amount, wings)
        elif item_id in shot:
            # Seen live: a ninja who saved up for the next job gave all of its 25,207 Zeny for 840 knives to throw.
            # What is in the bag counts as paid for, or the next purchase takes its part of the rest, and so on until
            # nothing is left: eight times in one visit, by an archer who never had the money for the way to the guild.
            loaded = held(item_id)
            most = (left + loaded * row.price) * goods.ammo_pct(s) // 100 // row.price
            # And never just the least: the first shot in the field would end the hunt.
            hunt = min(2 * supply.min, loaded + left // 2 // row.price) if loaded < supply.min else 0
            amount = min(amount, max(supply.min, most, hunt) - loaded)
        if left // row.price < amount:
            amount = left // row.price
            if by_game:
                notes.append(f"設定.yaml 的花費上限只剩 {left:,} Zeny 可以花，{label}只買 {amount:,} 個")
            elif not capped:
                notes.append(f"預算剩 {left:,} Zeny，{label}只買得起 {amount:,} 個")
        if each and s.me.max_weight:
            # What the last one was allowed beyond the usual limit is not there for the next.
            amount = min(amount, max(0, goods.most_pct(s) * s.me.max_weight // 100 - weight) // each)
        if amount > 0:
            out.append(Purchase(item_id, amount, row.price, label))
            left -= amount * row.price
            weight += amount * each
    return out, notes
