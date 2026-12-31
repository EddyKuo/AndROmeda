"""What is refined, how far and with what (265 §5.28): the thinking of the errand in refine.py.

What we wear goes up to where nothing can go wrong, the weapon first. Beyond that only by what the settings say. Money
goes the way that gives the most for it: a piece waits when the next one of the shops is the cheaper point."""

from __future__ import annotations

import math
from collections import Counter
from collections.abc import Iterator, Mapping
from dataclasses import dataclass, field, replace

from ro_agent.behavior import outfit, wishes
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import LEFT_HAND, Situation, places_of
from ro_agent.behavior.town import gear_goals, goods, money, outfitting
from ro_agent.behavior.town.anvil import REFINE
from ro_agent.behavior.town.balance import LEAST_MIN, Balance
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.ores import Till, care, dealer, everywhere, in_the_bag, is_on, locked, sure, to_use
from ro_agent.behavior.town.outfitting import Offer
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.config.gear_goals import Goal
from ro_agent.engine.types import BagItem
from ro_agent.rules import refining
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.refining import BLESSING, SURE, Choice
from ro_agent.rules.refining_table import EXCHANGES
from ro_agent.rules.worth_table import PAYS

# Body, shield, cloak, shoes, hat: in this order after the weapon.
ORDER = (RIGHT_HAND, 16, LEFT_HAND, 4, 64, 256, 512, 1)
# What another one costs that no shop near us has: it has to be found again.
FOUND_AGAIN = 50_000


@dataclass(frozen=True, slots=True)
class Blow:
    """One try."""

    item: BagItem
    # From this level to the next.
    at: int
    choice: Choice


@dataclass(frozen=True, slots=True)
class Plan:
    blows: tuple[Blow, ...] = ()
    # To be had from the dealer: ore for Zeny, and ore for other ore.
    buy: Mapping[int, int] = field(default_factory=dict)
    swap: Mapping[int, int] = field(default_factory=dict)
    zeny: int = 0

    @property
    def uses(self) -> Counter[int]:
        """Out of our own stock."""
        used = Counter[int]()
        for blow in self.blows:
            used[blow.choice.way.material] += 1
            used[BLESSING] += blow.choice.blessings
        for item_id, amount in self.swap.items():
            for need, each in EXCHANGES[item_id][0].needs.items():
                used[need] += each * amount
        return +(used - Counter(self.buy) - Counter(self.swap))


# --- when ----------------------------------------------------------------------------------------


def due(s: Situation) -> bool:
    if (
        REFINE in s.memory.town.anvil.over
        or not is_on(s)
        or outfitting.soon_another(s)
        or outfitting.lacks_something(s)
    ):
        return False
    found = plan(s, to_use(s, in_the_bag(s)), to_spend(s))
    return bool(found.blows) and _is_worth_the_way(s, found)


def _is_worth_the_way(s: Situation, found: Plan) -> bool:
    points = 0.0
    for blow in found.blows:
        if GEAR[blow.item.item_id].kind:
            return True
        points += _adds(blow)
    return points >= s.profile.settings.items.refine.least_points


def _adds(blow: Blow) -> float:
    return refining.adds(blow.item.item_id, blow.at + 1) - refining.adds(blow.item.item_id, blow.at)


def to_spend(s: Situation) -> int:
    """What is left of our share of the money. It is measured when we begin: what we pay counts from then on."""
    purse = s.memory.town.anvil.purse
    if purse is None:
        return min(outfitting.left_over(s) * care(s).zeny_pct // 100, goods.budget(s, For.PURCHASE))
    most, limit = purse[1] - max(0, purse[0] - (s.me.zeny or 0)), money.limit(s)
    # Not goods.budget: with the bow in the bag it would hold back the price of another one.
    return max(0, most if limit is None else min(most, limit))


# --- what we have --------------------------------------------------------------------------------


def from_storage(s: Situation) -> Mapping[int, int]:
    """What this trip is to have with it of what lies in the bag and in the storage."""
    if not is_on(s) or outfitting.soon_another(s):
        return {}
    # The sale comes after the storage.
    sale = sum(move.amount * PAYS.get(move.item.item_id, 0) for move in goods.to_sell(s))
    stock = to_use(s, everywhere(s), {})
    lying = _lying(s)
    found = plan(s, stock, to_spend(s) + sale * care(s).zeny_pct // 100, lying)
    # With what is bought and changed on the way to him: a trip may look into the storage once more before it is there.
    uses = found.uses + Counter(found.buy) + Counter(found.swap)
    # What is not worn yet would be put away or sold before the smith has seen it, and so would the spare.
    others = [blow.item for blow in found.blows if not is_ours(s, blow.item)]
    risked = [blow.item for blow in found.blows if blow.choice.can_break and is_ours(s, blow.item)]
    if care(s).beyond_safe == "if_it_pays":
        # Whether it pays shows on a later trip, and by then the spare would be sold.
        ours = (item for item in pieces(s) if _has_its_like(s, item) and is_ours(s, item))
        risked += [item for item in ours if _may_be_risked_later(s, item)]
    others += [spare for item in risked if not _for_sale(s, item) and (spare := _spare(s, item, lying)) is not None]
    on_us = Counter(item.item_id for item in s.frame.bag if item.equipped)
    uses |= {item.item_id: on_us[item.item_id] + 1 for item in others}
    for choice in (blow.choice for blow in found.blows if not blow.choice.is_sure):
        # Only the first of those tries is planned, and nobody knows how many it takes. Seen live: four of five
        # blessings went into the storage, and there was one try.
        ore = choice.way.material
        uses[ore] = max(uses[ore], min(stock[ore], care(s).tries_per_trip))
        if choice.blessings:
            uses[BLESSING] = stock[BLESSING]
    return uses


def _lying(s: Situation) -> tuple[BagItem, ...]:
    """The gear in the storage. A place there is no place in the bag."""
    return tuple(replace(item, index=-1 - item.index) for item in s.memory.town.wardrobe or ())


# --- which pieces --------------------------------------------------------------------------------


def pieces(s: Situation, lying: tuple[BagItem, ...] = ()) -> list[BagItem]:
    """What we wear, or have taken off for this; and what is to be worn once it is refined, before what it replaces.
    ``lying``: what may be had out of the storage."""
    among = (*s.frame.bag, *lying)
    found = [i for i in among if i.item_id in GEAR and (is_ours(s, i) or _waits_for_it(s, i, among))]
    found = [item for item in found if why_left_alone(s, item) is None]
    return sorted(found, key=lambda item: (turn(GEAR[item.item_id].slots), is_ours(s, item), item.index))


def is_ours(s: Situation, item: BagItem) -> bool:
    return item.equipped or s.memory.town.anvil.took_off(item)


@once_a_look(lambda s: tuple(s.memory.town.anvil.off.items()))
def dressed(s: Situation) -> Situation:
    """With all of it on that has come off for this work: so whatever is still on is asked about as it was before the
    first piece came off. With an empty hand no shield is compared, and a rogue with a bow is taken for one with a
    dagger."""
    off = {item.index for item in s.frame.bag if not item.equipped and s.memory.town.anvil.took_off(item)}
    if not off:
        return s

    def on(item: BagItem) -> BagItem:
        return replace(item, equipped=True, worn_in=GEAR[item.item_id].slots if item.item_id in GEAR else item.fits_in)

    bag = tuple(on(item) if item.index in off else item for item in s.frame.bag)
    return replace(s, context=replace(s.context, frame=replace(s.frame, bag=bag)))


def _listed(s: Situation, item: BagItem) -> Goal | None:
    return wishes.of(s).about(item.item_id)


def _waits_for_it(s: Situation, item: BagItem, among: tuple[BagItem, ...]) -> bool:
    """The list of our career has it, but not to be worn before it is refined so far. The best one of its kind."""
    goal, level = _listed(s, item), item.refine or 0
    if goal is None or level >= goal.wear_at or item.equipped:
        return False
    if any(i.index != item.index and i.item_id == item.item_id and _rank(i) > _rank(item) for i in among):
        return False
    if goal.wear_at > _goal(s, item) or not outfit.has_room(s, goal, replace(item, refine=goal.wear_at)):
        return False
    if goal.wear_at > refining.safe_limit(item.item_id) and care(s).beyond_safe == "never":
        why = f"要精煉到 +{goal.wear_at} 才值得穿，超過安全值可能會爆。設定「beyond_safe: if_it_pays」才會去衝"
        s.skip(f"精煉{goal.name}", why, s.profile.where("items", "refine"))
        return False
    return True


def _rank(item: BagItem) -> tuple[bool, int, int]:
    return item.equipped, item.refine or 0, item.index


def next_is_near(s: Situation, item: BagItem) -> bool:
    """The list has something else for this place, and it is to be had before long: whatever is done to ours is lost."""
    if s.memory.town.anvil.took_off(item):
        # With nothing on there everything has room; and it was looked at before it came off. Seen live: a Katar was
        # taken off for the smith and put on again, trip after trip, and he never got it.
        return False
    return any(
        plan.way is not None
        and plan.hours <= s.profile.settings.items.refine.wait_hours
        and plan.goal.slot & places_of(item)
        # What ore is fetched for is the better for each blow.
        and plan.goal.item != item.item_id
        for plan in gear_goals.plans(s)
    )


def turn(slots: int) -> int:
    return next((at for at, slot in enumerate(ORDER) if slots & slot), len(ORDER))


def why_left_alone(s: Situation, item: BagItem) -> str | None:
    """Neither the smith nor a card changes it (cards.py)."""
    if item.item_id in s.memory.town.anvil.spoiled:
        return "這趟被拒絕過"
    if item.damaged or item.identified is False:
        return "壞的或沒鑑定"
    if item.rented:
        return "租來的"
    if item.favorite:
        return "你鎖定的"
    if wishes.is_named(s, item.item_id):
        return "設定裡另外寫了怎麼處理"
    if item.item_id in progress.asks_for(s):
        return "轉職任務要用"
    gear = GEAR.get(item.item_id)
    if gear is not None and _listed(s, item) is None and not outfitting.is_for_the_next_job(s, gear):
        return "下一個職業用不到"
    if gear is not None and gear.kind and item.equipped and places_of(item) == LEFT_HAND:
        # Once it is off, the game would put it into the other hand.
        return "左手的武器"
    return None


def below_its_goal(s: Situation) -> tuple[BagItem, int] | None:
    """The first of what we wear that is to be refined further, and up to where."""
    return next(((item, goal) for item in pieces(s) if (goal := still_to(s, item))), None)


def still_to(s: Situation, item: BagItem) -> int:
    """Up to where this one is to be refined. 0: it stays as it is."""
    if item.refine is None or item.item_id not in GEAR or not is_on(s) or why_left_alone(s, item) is not None:
        return 0
    goal = _goal(s, item)
    return goal if item.refine < goal else 0


def _goal(s: Situation, item: BagItem) -> int:
    """As far as the settings or the list of our career want it, whether or not that is safe."""
    said = care(s).weapon if GEAR[item.item_id].kind else care(s).armour
    if said == "safe":
        said = max(refining.safe_limit(item.item_id), gear_goals.wanted_refine(s, item))
    return min(said, len(refining.steps_of(item.item_id)))


def _goes_beyond(s: Situation, item: BagItem) -> bool:
    return refining.safe_limit(item.item_id) <= (item.refine or 0) < _goal(s, item)


def _may_be_risked_later(s: Situation, item: BagItem) -> bool:
    level, limit = item.refine or 0, refining.safe_limit(item.item_id)
    return max(level, limit) < _goal(s, item) and (level < limit or _hunt(s).minutes < LEAST_MIN)


def may_break(s: Situation, item: BagItem) -> bool:
    """It is to go on beyond the safe limit, or may be once we know whether that pays. No card before that: it would be
    lost too, and what holds one is not tried. Seen live: two cards went in on the way to the smith."""
    if not is_on(s) or care(s).beyond_safe != "if_it_pays" or not is_ours(s, item) or not _has_its_like(s, item):
        return False
    level, goal, lying = item.refine or 0, _goal(s, item), _lying(s)
    if max(level, refining.safe_limit(item.item_id)) >= goal or _another(s, item, lying) is None:
        return False
    if _may_be_risked_later(s, item):
        return True
    till = Till(to_use(s, everywhere(s), {}), to_spend(s), dealer(s), locked(s))
    return _dared(s, item, level, goal, till, lying) is not None


def within_reach(s: Situation) -> int:
    return s.profile.settings.items.refine.wait_trips * max(1, outfitting.left_over(s))


def _waits_for_a_better_one(s: Situation, item: BagItem, zeny: float, points: float, offers: list[Offer]) -> bool:
    """The next one of the shops gives more for the money, and is not out of reach."""
    if s.memory.town.anvil.took_off(item):
        # It was looked at before it came off.
        return False
    slots, most = GEAR[item.item_id].slots, within_reach(s)
    return any(
        GEAR[offer.item_id].slots & slots
        and offer.price <= most
        and refining.is_dearer(zeny, points, offer.price, offer.then - offer.now)
        for offer in offers
    )


# --- the plan ------------------------------------------------------------------------------------


def plan(s: Situation, stock: Mapping[int, int], zeny: int, lying: tuple[BagItem, ...] = ()) -> Plan:
    """Up to the safe limits first, piece by piece; then the tries that can fail."""
    till, blows = Till(stock, zeny, dealer(s), locked(s)), list[Blow]()
    left = care(s).tries_per_trip - s.memory.town.anvil.tries
    whole = dressed(s)
    offers = outfitting.clear_offers(whole)
    ours = [(item, _goal(s, item)) for item in pieces(s, lying)]
    for item, goal in ours:
        steps, found, trial = refining.steps_of(item.item_id), list[Blow](), till.copy()
        for at in range(item.refine or 0, min(goal, refining.safe_limit(item.item_id))):
            choice = sure(steps[at], trial) if len(found) + len(blows) < left else None
            if choice is None:
                break
            trial.strike(choice)
            found.append(Blow(item, at, choice))
        points = sum(map(_adds, found))
        if (
            found
            and not next_is_near(whole, item)
            and not _waits_for_a_better_one(s, item, till.zeny - trial.zeny, points, offers)
        ):
            till, blows = trial, blows + found
    if len(blows) < left:
        blows += _risky(s, ours, till, blows, left - len(blows), lying)
    return Plan(tuple(blows), dict(till.buy), dict(till.swap), zeny - till.zeny)


def _risky(
    s: Situation,
    ours: list[tuple[BagItem, int]],
    till: Till,
    before: list[Blow],
    left: int,
    lying: tuple[BagItem, ...],
) -> Iterator[Blow]:
    """The next try of the first piece that stands at its limit and is to go further. More ore is bought at once."""
    if care(s).beyond_safe == "never":
        return
    begun = {blow.item.index for blow in before}
    for item, goal in ours:
        at = item.refine or 0
        if item.index in begun or not _goes_beyond(s, item) or next_is_near(dressed(s), item):
            continue
        choice = _dared(s, item, at, goal, till, lying)
        if choice is None:
            continue
        yield Blow(item, at, choice)
        till.strike(choice)
        ore = choice.way.material
        for _ in range(min(s.profile.settings.items.refine.spare_ore, left) - 1):
            if ore not in till.buy or till.zeny < choice.way.fee + (till.cost(ore) or 0):
                break
            till.take(ore)
            till.zeny -= choice.way.fee
        return


def _dared(s: Situation, item: BagItem, at: int, goal: int, till: Till, lying: tuple[BagItem, ...]) -> Choice | None:
    step, may_break = refining.steps_of(item.item_id)[at], care(s).beyond_safe == "if_it_pays"
    ores = {way.material for steps in refining.steps_of(item.item_id)[:goal] for way in steps.ways}
    prices = {ore: float(cost or PAYS.get(ore, 0)) for ore in ores if (cost := till.cost(ore)) is not None}
    if till.stock[BLESSING] >= max(1, step.blessings):
        prices[BLESSING] = 0.0
    if not may_break:
        found = refining.choices(step, prices, may_break=False)
        best = min(found, key=lambda c: refining.price_of(c, prices) * SURE / max(1, c.way.chance), default=None)
    else:
        piece = _another(s, item, lying)
        worth = {level: worth_of(s, item, level) for level in range(at + 1, goal + 1)}
        # With ore for this step only the way may still be shut: then nothing is tried.
        pays = refining.highest_that_pays(item.item_id, at, goal, prices, piece, worth)
        way = refining.expected(item.item_id, at, pays, prices, piece=piece) if pays > at else None
        best = way.choices[0] if way is not None else None
        if best is not None and best.can_break and piece is None:
            best = None
    if best is None or best.way.fee + (till.cost(best.way.material) or 0) > till.zeny:
        return None
    return best


def _has_its_like(s: Situation, item: BagItem) -> bool:
    """Another one of the kind is as good: no card would be lost with it, nor what somebody has put into it."""
    return not item.has_cards and not outfit.is_made_over(s, item)


def _another(s: Situation, item: BagItem, lying: tuple[BagItem, ...] = ()) -> float | None:
    """What it costs when this one breaks. None: there is nothing to take its place."""
    if not _has_its_like(s, item):
        return None
    if not is_ours(s, item):
        # As it is it does not get worn.
        return 0.0
    if (price := _for_sale(s, item)) is not None:
        return float(price)
    if _spare(s, item, lying) is None:
        return None
    return float(max(FOUND_AGAIN, 2 * PAYS.get(item.item_id, 0)))


def _for_sale(s: Situation, item: BagItem) -> int | None:
    """The price of the same again, when we have the money."""
    sold = [prices[item.item_id] for prices in s.config.town_service.goods.values() if item.item_id in prices]
    return min(sold) if sold and min(sold) <= outfitting.left_over(s) else None


def _spare(s: Situation, item: BagItem, lying: tuple[BagItem, ...]) -> BagItem | None:
    """The best other thing for its place that can be worn now."""
    gear, found = GEAR[item.item_id], list[tuple[int, int, BagItem]]()
    for other in (*s.frame.bag, *lying):
        its = GEAR.get(other.item_id)
        if other.index == item.index or other.equipped or its is None or other.damaged or other.identified is False:
            continue
        if its.slots & gear.slots and bool(its.kind) == bool(gear.kind) and outfit.suits(s, its):
            # Rather one that is at hand already.
            found.append((outfit.strength(s, other), other.index, other))
    return max(found, key=lambda row: row[:2], default=(0, 0, None))[2]


# --- what it is worth ----------------------------------------------------------------------------


def worth_of(s: Situation, item: BagItem, level: int) -> float:
    """Zeny that the gain brings in the time of ``pays_back_hours``; 0 while nobody knows what the hunt brings."""
    if not is_ours(s, item):
        # The list says that it is the better one from there on. How much better nobody has reckoned.
        listed = _listed(s, item)
        return float(within_reach(s)) if listed is not None and level >= listed.wear_at else 0.0
    known = _hunt(s)
    if known.minutes < LEAST_MIN:
        return 0.0
    more = refining.adds(item.item_id, level) - refining.adds(item.item_id, item.refine or 0)
    weapon = bool(GEAR[item.item_id].kind)
    an_hour = refining.zeny_an_hour(
        attack=_attack(s),
        defence=_defence(s),
        more_attack=more if weapon else 0.0,
        more_defence=0.0 if weapon else more,
        brought=known.brought / known.minutes * 60,
        drunk=known.spent / known.minutes * 60,
    )
    return an_hour * care(s).pays_back_hours


def _hunt(s: Situation) -> Balance:
    return s.memory.town.ground_balance or s.memory.town.balance


def _attack(s: Situation) -> float:
    """Roughly what a blow is made of: the weapon and what the points give."""
    held = next((i for i in pieces(s) if GEAR[i.item_id].kind and is_ours(s, i)), None)
    weapon = outfit.worth(s, GEAR[held.item_id], held.refine or 0) if held is not None else 0
    fight = outfit.fighting(s)
    magic, shoots = fight is not None and fight.magic, fight is not None and bool(fight.kinds & outfit.SHOOTING)
    base, bonus, _ = (s.me.stats or {}).get("int" if magic else "dex" if shoots else "str", (0, 0, 0))
    return weapon + base + bonus + math.floor((s.me.base_level or 0) / 4)


def _defence(s: Situation) -> float:
    worn = [i for i in s.frame.bag if i.equipped and i.item_id in GEAR and not GEAR[i.item_id].kind]
    return sum(GEAR[i.item_id].power + refining.adds(i.item_id, i.refine or 0) for i in worn)
