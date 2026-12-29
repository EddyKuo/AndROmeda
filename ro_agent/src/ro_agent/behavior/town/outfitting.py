"""New gear from the shops of the town (265 §5.19). Only with money that is left over once the trip has what it came
for, only what is clearly better than what we wear, and nothing that we have already or have just sold. What the career
has on its list (town/gear_goals.py) goes first, whatever the numbers say."""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass, replace

from ro_agent.behavior import needs, outfit, wishes
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import LEFT_HAND, Halt, Outcome, Situation, places_of
from ro_agent.behavior.town import (
    buying,
    counter,
    departure,
    gear_goals,
    goods,
    jobs,
    next_job,
    potions,
    talk,
    travel,
    warper,
)
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place, menu_entry, parse_place
from ro_agent.behavior.town.state import Trip, damaged, wings_home
from ro_agent.config.models import GearCare
from ro_agent.engine.types import ActionKind, BagItem, ShopState, Unit
from ro_agent.rules import job_tree, map_names
from ro_agent.rules.bag import BAG_SLOTS, OVERWEIGHT_PCT, WING_ZENY
from ro_agent.rules.first_jobs import NOVICES, STORAGE_LEVEL
from ro_agent.rules.gear_styles import STYLES
from ro_agent.rules.gear_table import GEAR, LINE_OF, SOLD, Gear

ERRAND = "gear"
# In memory.last_used: not before then do we look again for a weapon that is far too weak.
SMITH = "smith"
LABEL = "買裝備"
# Clearly better: by at least so much, and by the part of what we have that the settings say.
LEAST_ATTACK, LEAST_DEFENCE = 10, 4
# A novice with money buys a weapon for the ten levels too, if this many of it could be had: a high novice comes back
# with bare hands, and what is worn after that was bought for the job to come.
FOR_NOW = 20
# For a weapon from another town: only for so much more than what the shops at home have.
FAR_PCT, FAR_LEAST = 150, 30
# For who has at least so many times its price to spend this much more will do. Seen live: a ranger went from Base 99 to
# 200 with a horn bow (100), the money for a hunter bow (125) always in the purse.
RICH, RICH_PCT, RICH_LEAST = 3, 120, 20
# From here on the shops have nothing better to save for: what can be paid is worth the way.
LAST_LEVEL = 99
# Far too weak (``fetch_weapon_times``): another would do at least so much more. For that we also go home from the
# field, and not again for the time given.
WEAK_LEAST = 40
LOOK_MS, AGAIN_MS = 30_000, 30 * 60_000
# A dealer who was not there is not looked for again so soon: each trip of a quest led to Payon and back for a bow.
SHUT_MS = 60 * 60_000
# What the wing back from another town may cost before we have one.
WING_MONEY = 5_000
# A weapon out of the money for the next job: it has to bring in so many times its price by then.
PAYS_BACK = 4
# So many times what we strike with now: the fights take half as long, and so many potions are saved.
FAR_BETTER = 2
# Where nothing is worn this part of what is still missing for the next job may go, however much that is.
BARE_PCT = 3
# Before a trial: so much better than ours, and it is bought first. And where an armour goes (worn_in).
TRIAL_PCT, TRIAL_LEAST = 130, 20
BODY = 16
# While a piece of the list is still too dear, a stopgap for its place may cost so much of its price.
STOPGAP = 4
# So much of what we have a piece of the list may cost while we still save for the next job.
LISTED_PART = 5
MAX_REFUSALS = 2
MAX_VISITS = 3


@dataclass(frozen=True, slots=True)
class Offer:
    item_id: int
    place: str
    price: int
    now: int
    then: int
    weapon: bool
    # The town of the shop, when that is not ours.
    town: str = ""
    # A shield that skills of ours do not work without.
    needed: bool = False
    # Where it goes, when it is a piece of the list. 0: it is none.
    listed: int = 0

    @property
    def slots(self) -> int:
        return self.listed or GEAR[self.item_id].slots


def before_setting_out(s: Situation) -> Outcome:
    """In town with a weapon that is worse than what we can pay: once in a run a trip begins with the smith. It would
    else wait for the potions to run out. With one that is far too weak from the field as well: seen live, a windhawk
    of level 250 shot with a bow of 15 until the run was over, and others with their bare hands."""
    town = s.memory.town
    if town.trip is not None or town.job is not None or not s.safe or not _may_buy(s):
        return None
    if s.config.party_follow.enabled or jobs.due(s) is not None or progress.is_light(s) or potions.in_a_hurry(s):
        # In a hurry: a quest counts the minutes, and the way to the smith and back takes three of the ten.
        return None
    if s.memory.quest.hurry is not None:
        # The clock runs on what we are after (job_quest/gather.py): the way to the smith costs more than it gives.
        return None
    first = town.last_trip is None and travel.is_home(s, s.me.map)
    if not first:
        if s.now < s.memory.last_used.get(SMITH, 0):
            return None
        s.memory.last_used[SMITH] = s.now + LOOK_MS
    offer = choice(s)
    if offer is None or not (
        offer.needed or (offer.weapon and (first or s.no_bow or _is_far_too_weak(offer, _rule(s))))
    ):
        return None
    s.memory.last_used[SMITH] = s.now + AGAIN_MS
    if offer.needed:
        return departure.start(s, ERRAND, "有技能要拿盾牌才能用，先去買一面")
    return departure.start(
        s, ERRAND, f"{'出門前' if first else '武器太弱，'}先買武器（攻擊 {offer.now} → {offer.then}）"
    )


def _rule(s: Situation) -> GearCare:
    return s.profile.settings.items.gear


def _is_far_too_weak(offer: Offer, rule: GearCare) -> bool:
    times = rule.fetch_weapon_times
    return bool(times) and offer.then >= times * offer.now and offer.then - offer.now >= WEAK_LEAST


def is_away(s: Situation, trip: Trip) -> bool:
    """On the way to the shop of another town, there, or not yet back."""
    return s.memory.town.abroad or (trip.offer is not None and bool(trip.offer.town))


def due(s: Situation, trip: Trip) -> bool:
    if not _may_buy(s):
        return False
    town = s.config.town_service
    if s.memory.town.wardrobe is None and town.auto_storage and town.storage_npc and s.knows_basics(STORAGE_LEVEL):
        # What lies there is not bought a second time.
        return False
    if trip.offer is None and not outfit.unarmed(s) and not progress.saving(s) and soon_another(s):
        return False
    # What the trip came for goes first, and an open purchase is brought to its end.
    return trip.offer is not None or (not lacks_something(s) and choice(s) is not None)


def soon_another(s: Situation) -> bool:
    """In a moment we have another job, and its quest may want the money. Not when there is a trial or a great
    foe to be beaten for it, or a way through monsters. Seen live: a lord knight with 43,000 Zeny left for the trials
    of the Rune Knights with the scimitar of a novice; a rogue with 298,000 left for the shadows with a coat and no
    shield, shoes or hat; and a whitesmith with 780,000 went to the Dimiks of Juperos with the axe of a novice, was at
    each for 14 seconds, and drank 100 potions there."""
    if s.memory.quest.foe is not None:
        return False
    quest = progress.ripe(s)
    fights = quest is not None and any(
        step.do == "trial" or step.fight_back or any(i.foe for i in step.items) for step in quest.steps
    )
    return next_job.ripe(s) is not None and not fights


def clear_offers(s: Situation) -> list[Offer]:
    """What the shops have that is clearly better than ours, whatever it costs."""
    return [offer for offer in _offers(s) if _is_clear(offer, _rule(s))] if _may_buy(s) else []


def look_first(s: Situation, trip: Trip) -> bool:
    """Something is to be bought, and nobody has seen yet what lies in the storage; or it has something for us."""
    if not outfit.is_on(s) or trip.stored:
        return False
    if s.memory.town.wardrobe is None:
        return _may_buy(s) and choice(s) is not None
    return from_storage(s, s.memory.town.wardrobe) is not None


def from_storage(
    s: Situation, stored: tuple[BagItem, ...], can_carry: Callable[[int], bool] = lambda _: True
) -> BagItem | None:
    """Better than what we wear and than all in the bag. What the bag has a better one for, or no room, does not keep
    the rest from being fetched. Seen live: a Ranger took his bow out, which goes on only when the storage is closed. A
    worse bow was then the best of what lay there, and he hunted from level 99 to 170 without armour, shoes and cloak;
    on the next visit the armour was too heavy, and the shoes were not asked for either."""
    if not outfit.is_on(s):
        return None
    town = s.memory.town
    tried = {*town.refused(ActionKind.STORAGE_TAKE), *(town.trip.fetched if town.trip else ())}
    for item, change in outfit.by_worth(s, (item for item in stored if item.item_id not in tried)):
        slots = _slots(s, item.item_id)
        rivals = (other for other in s.frame.bag if _slots(s, other.item_id) & slots)
        mine = outfit.best(s, rivals)
        if (mine is None or change.gain > mine[1].gain) and can_carry(item.item_id):
            return item
    return None


def _slots(s: Situation, item_id: int) -> int:
    goal, gear = wishes.of(s).to_wear(item_id), GEAR.get(item_id)
    return goal.slots if goal is not None else gear.slots if gear is not None else 0


def _may_buy(s: Situation) -> bool:
    care, town = s.profile.settings.items.gear, s.config.town_service
    shops = bool(town.gear_shops) or wishes.career(s) is not None
    return outfit.is_on(s) and care.zeny_pct > 0 and town.enabled and shops


def lacks_something(s: Situation) -> bool:
    if s.me.weapon_broken or damaged(s.frame) or s.memory.town.broken or goods.stranded(s):
        return True
    if s.no_bow:
        return False
    return any(goods.have(s, item_id) < supply.min for item_id, _, supply in goods.supplies(s))


# --- the money -----------------------------------------------------------------------------------


def to_spend(s: Situation, bare: bool = False) -> int:
    """A part of what is left over: the reserve, another round of supplies, a repair and the next job stay with us.
    ``bare``: for a place where we wear nothing at all the next round is not held back. Seen live: a rogue who had just
    changed went off naked with 93,000 Zeny, for his next round was reckoned at 89,500, and three kills cost him a
    hundred potions. And a little of the savings goes for it: a knight earned the 1,285,000 Zeny of the rebirth for
    hours without any body armour, with 280,000 in the purse."""
    little = progress.missing(s) * BARE_PCT // 100 if bare else 0
    spare = left_over(s, bare) * _rule(s).zeny_pct // 100
    return min(max(little, spare), goods.budget(s, For.PURCHASE))


def left_over(s: Situation, bare: bool = False) -> int:
    """All of it, before anybody says how much may go."""
    if progress.saving(s) and not s.memory.town.trial_gear:
        return 0
    kept = progress.put_by(s) + (0 if bare else _next_round(s))
    town = s.config.town_service
    if town.auto_repair and town.repair_npc:
        kept += s.config.town_service.repair_zeny
    items = s.profile.settings.items
    # Below that the loot is sold, and that is no reason to go off naked: seen live, a new gunslinger with 49,600 Zeny.
    return max(0, goods.budget(s) - (kept if bare else max(kept, items.sell_others_below_zeny)))


def _to_spend_on(s: Situation, offer: Offer) -> int:
    """For a weapon that comes back also out of the money for the next job. Seen live: a priest of level 99 went for the
    1,285,000 Zeny of the rebirth with the hammer of a novice, and made a third of what others do."""
    if s.no_bow and offer.weapon:
        return goods.budget(s, For.BOW)
    return min(_worth_spending_on(s, offer), goods.budget(s, For.PURCHASE))


def _worth_spending_on(s: Situation, offer: Offer) -> int:
    most, missing = to_spend(s, _is_bare(offer)), progress.missing(s)
    if offer.listed and not progress.saving(s):
        # It is what the money is for: all but the next round and what the next job costs, and a part of that too, for
        # who is well equipped earns it sooner.
        free = goods.budget(s) - _next_round(s) - s.config.town_service.repair_zeny
        most = max(most, free - progress.put_by(s), free // LISTED_PART)
    # All but the next repair.
    rest = max(0, goods.budget(s) - s.config.town_service.repair_zeny)
    if offer.weapon and offer.then >= FAR_BETTER * offer.now and not missing:
        # Nor does the next round wait for it. Seen live: a lord knight of level 99 with 43,000 Zeny went on with the
        # scimitar of a novice, attack 38, for that round was reckoned at 53,700.
        most = max(most, rest)
    if s.memory.town.trial_gear and (offer.weapon or offer.slots == BODY):
        # That is what we have saved for.
        most = max(most, rest)
    if not offer.weapon or offer.price * PAYS_BACK * offer.then > missing * (offer.then - offer.now):
        return most
    return max(most, goods.budget(s) - _next_round(s))


def _next_round(s: Situation) -> int:
    if s.memory.quest.foe is not None:
        # There is one such fight, and what is worn decides it. Seen live: 192,000 Zeny of potions bought, as much held
        # back for the next time, and out with a dagger for 19,500 and no coat.
        return 0
    known = s.memory.town.prices
    listed = {i: price for sold in s.config.town_service.goods.values() for i, price in sold.items()}

    def price(item_id: int, most: int) -> int:
        return known.get(item_id) or listed.get(item_id) or WING_ZENY.get(item_id, most)

    return sum(supply.buy_to * price(item_id, supply.max_price) for item_id, _, supply in goods.supplies(s))


def for_a_trial(s: Situation, most: int) -> int:
    """What the best weapon and body armour cost that are much better than ours, none of them more than ``most``. The
    wing home for the way to the shops of the other towns comes on top when we have none."""
    if not _may_buy(s):
        return 0
    offers = [offer for offer in _offers(s, ahead=True) if offer.price <= most]
    arms = [o for o in offers if o.weapon and o.then * 100 >= TRIAL_PCT * o.now and o.then - o.now >= TRIAL_LEAST]
    mail = [o for o in offers if o.slots == BODY and o.then - o.now >= TRIAL_LEAST]
    best = (max(found, key=lambda o: (o.then, -o.price), default=None) for found in (arms, mail))
    price = sum(offer.price for offer in best if offer is not None)
    return price + WING_MONEY if price and not wings_home(s.frame.bag) else price


# --- the choice ----------------------------------------------------------------------------------


def choice(s: Situation) -> Offer | None:
    """The weapon first, then what adds most to the defence."""
    if len(s.frame.bag) >= BAG_SLOTS - s.config.loot.min_free_slots:
        return None
    listed, trip, unarmed = _listed(s), s.memory.town.trip, outfit.unarmed(s)
    may_more = trip is None or trip.outfits < _rule(s).per_trip
    paid = next((offer for offer in listed if offer.price <= _to_spend_on(s, offer)), None) if may_more else None
    if paid is not None and (paid.weapon or not unarmed):
        return paid
    found = _by_itself(s, listed, unarmed)
    # With an empty hand the coat of the list comes after the weapon.
    return found if paid is None or (found is not None and found.weapon) else paid


def _by_itself(s: Situation, listed: Sequence[Offer], unarmed: bool) -> Offer | None:
    """What no list names."""
    offers, trip = [offer for offer in _offers(s) if not _waits_for_the_list(s, offer, listed)], s.memory.town.trip
    if needs.wants_a_shield(s):
        offers = [replace(offer, needed=offer.slots == LEFT_HAND) for offer in offers]
    ours = max((offer.then for offer in offers if offer.weapon and not offer.town), default=0)
    wanted = [offer for offer in offers if _is_clear(offer, _rule(s)) or (unarmed and offer.weapon)]
    wanted = [offer for offer in wanted if _is_worth_the_way(offer, ours, _to_spend_on(s, offer), s.me.base_level or 0)]
    waits = [offer for offer in wanted if any(_worth_waiting(offer, other, _rule(s)) for other in wanted)]
    found = [offer for offer in wanted if offer.price <= _to_spend_on(s, offer) and offer not in waits]
    if trip is not None and trip.outfits >= s.profile.settings.items.gear.per_trip:
        # Better things come one after the other, but nobody goes out half naked with the money in hand. Seen live: a
        # rogue who had just changed needed four trips for a shield, a coat, shoes and a hood.
        found = [offer for offer in found if _is_bare(offer) or offer.needed or (unarmed and offer.weapon)]
    if not any(offer.weapon or offer.needed for offer in found) and (missing := list(filter(_is_bare, found))):
        found = _most_for(missing, to_spend(s, bare=True))
    return max(found, key=lambda o: (o.weapon, o.needed, o.then - o.now, -o.price, -o.item_id), default=None)


def _most_for(offers: Sequence[Offer], most: int) -> list[Offer]:
    """One for each place where nothing is worn, so that all of them together protect the most. Seen live: a rogue put
    65,000 of 66,000 Zeny into a coat, and went to a foe of 240,000 HP without shield, shoes, cloak and hat."""
    places: dict[int, list[Offer]] = {}
    for offer in offers:
        places.setdefault(offer.slots, []).append(offer)
    ways: list[tuple[int, int, tuple[Offer, ...]]] = [(0, 0, ())]
    for choices in places.values():
        more = [(cost + o.price, gain + o.then - o.now, (*taken, o)) for cost, gain, taken in ways for o in choices]
        best, ways = -1, sorted([*ways, *(way for way in more if way[0] <= most)], key=lambda w: (w[0], -w[1]))
        # What costs more and protects no better leads nowhere.
        kept = []
        for way in ways:
            if way[1] > best:
                best = way[1]
                kept.append(way)
        ways = kept
    return list(ways[-1][2])


def _listed(s: Situation) -> list[Offer]:
    """What the list wants us to buy now, in its order."""
    found, town = [], s.memory.town
    for plan in gear_goals.plans(s):
        goal, way = plan.goal, plan.way
        shop = gear_goals.shop_of(s, way) if way is not None and way.kind == "buy" else None
        if shop is None or goal.item in town.refused(ActionKind.SHOP_BUY) or wishes.is_named(s, goal.item):
            continue
        afar = gear_goals.town_of(s, shop)
        if afar and not _can_come_back(s):
            continue
        gear, worn = GEAR.get(goal.item), [i for i in s.frame.bag if i.equipped and places_of(i) & goal.slots]
        now = sum(outfit.strength(s, item) for item in worn)
        then = outfit.worth(s, gear, 0) if gear is not None else 0
        found.append(Offer(goal.item, shop.place, shop.price, now, then, goal.weapon, afar, listed=goal.slots))
    return found


def _waits_for_the_list(s: Situation, offer: Offer, listed: Sequence[Offer]) -> bool:
    """The money goes to the piece that is wanted there, unless nothing is worn there or this one costs next to nothing
    beside it. Where the list wants something that is not sold, the others go on as ever."""
    wanted = next((other for other in listed if other.slots & offer.slots), None)
    if wanted is None or _is_bare(offer) or (offer.weapon and outfit.unarmed(s)):
        return False
    return offer.price * STOPGAP > wanted.price


def _offers(s: Situation, ahead: bool = False) -> list[Offer]:
    town, found = s.memory.town, dict[int, Offer]()
    ours = [*s.frame.bag, *(town.wardrobe or ())]
    have = {item.item_id for item in ours} | town.traded | town.refused(ActionKind.SHOP_BUY).keys()
    limit = goods.weight_limit(s)
    lines, most_now = _lines_to_come(s), to_spend(s)
    # Also what could not be put on a moment ago. Seen live: no answer about a pair of shoes, and another was bought.
    better = [
        (_slots(s, item.item_id), change.then)
        for item in ours
        if (change := outfit.improves(s, item, later=outfit.goes_on(s, item))) is not None
    ]
    for town_map, place in _shops(s, ahead):
        if town.shut.why_not(place, s.now):
            continue
        for item_id, price in s.config.town_service.goods.get(" ".join(place.split()), {}).items():
            gear = GEAR.get(item_id)
            if gear is None or item_id in have or wishes.is_named(s, item_id) or not outfit.suits(s, gear):
                continue
            for_now = gear.kind and s.me.job_id in NOVICES and price * FOR_NOW <= most_now
            if s.memory.refused_times(f"equip:{item_id}"):
                continue
            if not for_now and not all(_goes_on_with(gear, line) for line in lines):
                continue
            then = outfit.worth(s, gear, 0)
            change = outfit.compare(s, gear, then)
            # In the field the bag is full of what is sold first, and the potions of the trip fill it up to the limit.
            # Seen live: a windhawk came to town for the bow, bought 27 potions and left with the old one.
            most = (s.me.max_weight or 0) * OVERWEIGHT_PCT // 100 if gear.kind else limit
            if not gear.kind and change is not None and change.now <= 0:
                # A hungry job takes more potions than the usual limit, and goods.reckon keeps the room for this.
                most = goods.most_share(s) * (s.me.max_weight or 0) // 100
            if most is None or s.me.weight is None or s.me.weight + gear.weight > most:
                continue
            if change is None or any(slots & gear.slots and then <= other for slots, other in better):
                continue
            if town_map and not change.weapon:
                continue
            if item_id not in found or price < found[item_id].price:
                found[item_id] = Offer(item_id, place, price, change.now, then, change.weapon, town_map)
    return list(found.values())


def _shops(s: Situation, ahead: bool) -> list[tuple[str, str]]:
    """(the town, empty for ours; the place). To the others only the free warper leads. ``ahead``: what we save for, so
    the wing home need not be there yet."""
    service = s.config.town_service
    found = [("", place) for place in service.gear_shops]
    if _may_go_far(s) and (_can_come_back(s) or (ahead and _is_near(s))):
        found += [(town, place) for town, places in service.far_armouries.items() for place in places]
    return found


def _may_go_far(s: Situation) -> bool:
    from_level = _rule(s).other_towns_from_level
    return s.config.server_features.tw_warper and 0 < from_level <= (s.me.base_level or 0)


def may_go_far(s: Situation) -> bool:
    """To a shop of another town, for something other than gear."""
    return _may_buy(s) and can_go_far(s)


def can_go_far(s: Situation) -> bool:
    """Also for whoever buys no gear by himself."""
    return _may_go_far(s) and _can_come_back(s)


def _is_near(s: Situation) -> bool:
    home = s.config.town_service.save_map
    return home is not None and s.label("map", home).casefold() in warper.NEAR


def _can_come_back(s: Situation) -> bool:
    near = _is_near(s)
    if near and s.memory.town.trip is None and goods.lacks_the_wing(s) and goods.budget(s) >= WING_MONEY:
        # The trip buys one first, with the supplies.
        return True
    return near and wings_home(s.frame.bag) > 0


def _is_worth_the_way(offer: Offer, ours: int, most: int, level: int) -> bool:
    have = max(offer.now, ours)
    rich = offer.price * RICH <= most or level >= LAST_LEVEL
    pct, least = (RICH_PCT, RICH_LEAST) if rich else (FAR_PCT, FAR_LEAST)
    return not offer.town or (offer.then * 100 >= pct * have and offer.then - have >= least)


def _is_bare(offer: Offer) -> bool:
    return not offer.weapon and offer.now <= 0


def _is_clear(offer: Offer, rule: GearCare) -> bool:
    weapon = (LEAST_ATTACK, rule.better_weapon_pct)
    least, share = weapon if offer.weapon else (LEAST_DEFENCE, rule.better_armour_pct)
    gain = offer.then - offer.now
    return gain >= least and gain * 100 >= share * offer.now


def _worth_waiting(offer: Offer, other: Offer, rule: GearCare) -> bool:
    if offer.weapon != other.weapon or not offer.slots & other.slots:
        return False
    dearer = offer.price < other.price <= offer.price * (100 + rule.save_for_better_pct) // 100
    return dearer and _is_clear(replace(other, now=offer.then), rule)


def _lines_to_come(s: Situation) -> list[str]:
    """The next job of the plan: a novice buys nothing that a mage cannot use. Who is born anew comes back to all this
    as the reborn second job, so that is the one to look at then."""
    known = next((job_tree.find(entry.to) for entry in next_job.to_come(s) if entry.to != job_tree.REBIRTH), None)
    line = LINE_OF.get(min(known.ids)) if known is not None else None
    return [] if line is None else [line]


def is_for_the_next_job(s: Situation, gear: Gear) -> bool:
    """Whatever is made better now goes on being used."""
    return all(_goes_on_with(gear, line) for line in _lines_to_come(s))


def _goes_on_with(gear: Gear, line: str) -> bool:
    kinds = {kind for style in STYLES.get(line, ()) for kind in style.kinds}
    return outfit.can_wear(gear, line) and (not gear.kind or gear.kind in kinds)


# --- the errand ----------------------------------------------------------------------------------


def shop(s: Situation, trip: Trip) -> Outcome:
    """None: bought, or it came to nothing. Never a reason to stop: we have hunted without it so far."""
    if trip.offer is None and (out := homewards(s)) is not None:
        return out
    offer = trip.offer = trip.offer or choice(s)
    if offer is None:
        return None
    out = _shop(s, trip, offer)
    if isinstance(out, Halt):
        s.memory.town.talk = None
        out = _give_up(trip, offer, out.reason)
    # Else the errand is done, and the rest of the trip would go on from there.
    return homewards(s) if out is None else out


def to_the_town(s: Situation, town: str, place: Place) -> Outcome:
    """None: we are there, or it is so near that we walk. Never on foot to one that is far."""
    here = s.here
    if here in (town, place.map.casefold()):
        s.memory.town.abroad = True
        return None
    if town in warper.NEAR:
        return None
    if here in warper.NEAR:
        return travel.by_warper(s, town) or Halt("no_route", f"免費傳送師沒有送到{map_names.told(town)}")
    return _hop(s) or Halt("no_route", "回不了城，坐不到免費傳送師")


def _hop(s: Situation) -> Outcome:
    home = s.config.town_service.save_map
    return None if home is None else travel.hop(s, s.label("map", home))


def homewards(s: Situation) -> Outcome:
    """None: we are there, or go on foot."""
    town = s.memory.town
    if not town.abroad:
        return None
    out = talk.close_windows(s) or _hop(s)
    town.abroad = out is not None
    return out


def _give_up(trip: Trip, offer: Offer, why: str) -> Outcome:
    trip.refuse(ActionKind.SHOP_BUY, offer.item_id, why)
    trip.offer = None
    trip.note(f"沒買到裝備：{why}")
    return None


def _shop(s: Situation, trip: Trip, offer: Offer) -> Outcome:
    town, name = s.memory.town, SOLD.get(offer.item_id) or s.label("item", offer.item_id)
    source = s.profile.where("items", "gear")
    for kind in (ActionKind.SHOP_BUY, ActionKind.SHOP_OPEN):
        if (why := counter.refused(s, MAX_REFUSALS, kind)) is not None:
            return _give_up(trip, offer, f"{name}被拒絕：{why}")
    label = f"買{name}"
    window = counter.window(s, counter.BUY, label, LABEL, source, ours=trip.trading == ERRAND)
    if isinstance(window, ShopState):
        return _buy(s, trip, offer, window)
    if window is not None:
        return window
    place, entry = parse_place(offer.place), menu_entry(offer.place)
    if place is None:
        return Halt("bad_place", "裝備商店的位置要寫成「地圖 X Y」")
    if offer.town and not town.abroad and (out := to_the_town(s, offer.town, place)) is not None:
        return out if not isinstance(out, Halt) else _give_up(trip, offer, out.reason)
    npc = travel.to_npc(s, place, label, source)
    if isinstance(npc, Halt) and npc.code == "npc_missing":
        town.shut.put_off(offer.place, until_ms=s.now + SHUT_MS)
        return _give_up(trip, offer, npc.reason)
    if not isinstance(npc, Unit):
        return npc
    if town.talk is None:
        trip.fittings += 1
        if trip.fittings > MAX_VISITS:
            return _give_up(trip, offer, f"{place}的商店開了 {MAX_VISITS} 次還沒買成")
    trip.trading = ERRAND
    patience = 0 if entry is None else talk.ANSWER_MS
    return counter.speak(s, npc, place, ERRAND, label, source, entry=entry, patience_ms=patience)


def _buy(s: Situation, trip: Trip, offer: Offer, window: ShopState) -> Outcome:
    name = SOLD.get(offer.item_id) or s.label("item", offer.item_id)
    row = counter.ware(window, offer.item_id)
    if row is None or row.price > offer.price:
        return _give_up(trip, offer, f"{buying.NOT_SOLD}{name}，或比 {offer.price:,} Zeny 貴")
    if row.price > (most := _to_spend_on(s, offer)):
        return _give_up(trip, offer, f"{name}要 {row.price:,} Zeny，多出來的錢不夠")
    what = "攻擊" if offer.weapon else "防禦"
    gain = "裝備清單要的" if offer.listed else f"{what} {offer.now} → {offer.then}"
    why = f"{gain}，{row.price:,} Zeny，可以花 {most:,}"
    piece = counter.Purchase(offer.item_id, 1, row.price, name)
    return counter.buy(s, window, [piece], f"購買{name}", why, s.profile.where("items", "gear"))
