"""How many of what to store, take out, sell and buy (263 §11). Worked out anew from every frame."""

from __future__ import annotations

from collections.abc import Iterable, Iterator, Mapping
from dataclasses import dataclass, replace

from ro_agent.behavior import boosts, bows, combat, outfit, setbacks, weapons
from ro_agent.behavior.groups import beyond, enough, group_of, word_for
from ro_agent.behavior.job_quest import lessons, progress
from ro_agent.behavior.loot import MAX_WEIGHT_PCT, MAX_WEIGHT_WHEN_RESTING_PCT
from ro_agent.behavior.situation import BOW_ZENY, Situation
from ro_agent.behavior.town import arrows, catalysts, food, magnify, pace, potions, quivers, stock, warper
from ro_agent.behavior.town.state import (
    BUTTERFLY_WING,
    FREE_FLY_WING,
    FREE_WING,
    count,
    damaged,
    items_of,
    wings_home,
)
from ro_agent.config.models import ItemsFile, Supply
from ro_agent.config.rules import NO_REGEN_PCT, OVERWEIGHT_PCT
from ro_agent.engine.types import BagItem, ShopRow, Ticket
from ro_agent.rules.arrow_table import ARROWS as ARROW_KINDS
from ro_agent.rules.boost_table import SYRUP
from ro_agent.rules.first_jobs import ACADEMY_GEAR, JOB_LEVEL, NOVICES, first_job
from ro_agent.rules.gear_table import GEAR, LINE_OF
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.one_way_table import ONE_WAY
from ro_agent.rules.potions import KINDS
from ro_agent.rules.quiver_table import AMMUNITION, QUIVERS
from ro_agent.rules.unstorable_table import UNSTORABLE
from ro_agent.rules.worth_table import PAYS

# The shops take no more than this many of one thing at once.
MOST_AT_ONCE = 30_000
NOT_SOLD = "商店沒有賣"
FLY_WING = 601
# Arrows and silver arrows: every plan has them among its supplies, from presets/control/items.yaml.
ARROWS = frozenset({1750, 1751})
# What a wing costs as long as no shop has told us.
WING_ZENY = {FLY_WING: 250, BUTTERFLY_WING: 1_000}
# Fly wings to search with are worth a way to town from so many on.
WINGS_WORTH_IT = 30
# So much of it is left for the loot when potions would hardly have a place otherwise.
LEAST_LOOT_PCT = 5
# Metals, ores and gems: hard to come by, wanted for refining, quests and crafts.
PRECIOUS = frozenset(
    {714, 756, 757, 969, 984, 985, 1010, 1011, 6090, 6223, 6224, 6240, 6241, 7444, 7619, 7620}
    | {*range(718, 731), *range(990, 1004), *range(7289, 7298)}
)
# Of them those that a shop pays thousands for and few quests want.
JEWELS = frozenset(range(718, 731))
# What no shop wants waits for the next visit to the storage below this share of the weight.
LEFTOVER_PCT = 10
# With no price known: less than this does not buy ammunition to go on with.
FEW_ZENY = 300
# Less than this buys nothing that is worth the way to the shop.
POOR_ZENY = 50
# For what a trip costs, on top of what it is made for.
SPARE_ZENY = 5_000
# So much stays when more than one wing is bought: the fee of a storage and a few potions.
SPARE_FOR_WINGS = 200
# So many fly wings stay when the settings name no number and we look for monsters by wing.
WINGS_FOR_THE_SEARCH = 25
# For a long way through monsters that a quest leads (job_quest/beset.py flies it, but keeps 8), when the purse holds
# four times their price.
WINGS_FOR_THE_WAY, WAY_PRICE = 60, 4
# What the storage asks for at most, about.
FEE_ZENY = 100
# No storage opens for less (rathena npc/kafras/kafras.txt, the fourth number after F_Kafra).
LEAST_FEE_ZENY = 20
# What the ones of Prontera ask for. Seen live: a mage with 28 Zeny walked 33 seconds to be told so.
CAPITAL, CAPITAL_FEE_ZENY = "prontera", 40
# The weight of a handful of potions.
FEW_POTIONS = 500
# So much is taken out of the storage of ammunition that no supply is written for.
SOME_AMMO = 500
# Out of the storage at most so many things at once, to be sold when there is no money at all.
MOST_FOR_SALE = 10
# What is of no use comes out of the storage to be sold when the lot of it brings this much: each one takes a second.
LOT_ZENY = 1_000


@dataclass(frozen=True, slots=True)
class Move:
    item: BagItem
    amount: int
    label: str


# So many different things in the bag are worth the way to a shop, for who cannot pay a wing.
THINGS_TO_SELL = 5
# Garment, body and shoes; and what one of them weighs at the shops, about (GEAR).
CLOTHES, COAT_WEIGHT = (4, 16, 64), 400
# What a piece of the first loot brings on average, when the table has no price for it (live, 2026-12-26).
THING_ZENY = 16
# A pet's food and the like that a shop pays so much for goes too when the wing home hangs on it.
DEAR_ZENY = 500
# For this part of ``job_quests.wait_for_wing_min`` a novice of Job 10 earns the wing for the way back from its guild.
# After that it goes there and walks back.
NOVICE_WAITS = 1 / 6


@dataclass(frozen=True, slots=True)
class Purchase:
    item_id: int
    amount: int
    price: int
    label: str


def supplies(s: Situation) -> Iterator[tuple[int, str, Supply]]:
    yield from _written(s)
    for item_id, amount in _potions(s).items():
        yield item_id, KINDS[item_id].name, Supply(keep=amount, buy_to=amount)
    if not no_wing_home(s):
        yield from food.supplies(s)
    ours = {item_id for item_id, _, _ in _written(s)}
    for item_id, name, amount in boosts.to_carry(s, budget(s)):
        if item_id not in ours:
            yield item_id, name, Supply(keep=amount, buy_to=amount)
    for item_id, name, amount in catalysts.to_carry(s, budget(s)):
        if item_id not in ours:
            yield item_id, name, Supply(keep=amount, buy_to=amount)
    if (glasses := _glasses(s)) is not None:
        yield magnify.GLASS, magnify.LABEL, glasses


def _written(s: Situation) -> Iterator[tuple[int, str, Supply]]:
    for ref, supply in s.profile.settings.items.supplies.items():
        item_id = id_of(s.profile.names, "item", ref)
        if item_id is not None and not potions.is_ours(s, item_id) and not _no_use(s, ref, item_id):
            more = _more_wings(s, supply) if item_id == BUTTERFLY_WING else 0
            if item_id == FLY_WING and (back := s.memory.quest.wings_back) > supply.buy_to:
                supply = supply.model_copy(update={"min": back, "buy_to": back, "keep": back})
            elif item_id == FLY_WING and s.memory.quest.begun is not None:
                # Seen live: 84 of them sold at half price to earn the money for the next visit to a shadow.
                supply = supply.model_copy(update={"keep": max(supply.keep, s.config.job_quests.boss_wings)})
            elif item_id == FLY_WING and _over_their_heads(s):
                more_of_them = max(supply.buy_to, WINGS_FOR_THE_WAY)
                supply = supply.model_copy(update={"buy_to": more_of_them, "keep": max(supply.keep, more_of_them)})
            if more:
                supply = supply.model_copy(update={"buy_to": more, "keep": more})
            yield item_id, s.label("item", ref), _as_long_as_the_bag(s, ref, item_id, supply)


def _over_their_heads(s: Situation) -> bool:
    """The quest leads through a place where all come at us, and it is worth more to fly. Seen live: a whitesmith with
    5 wings walked the heart of Juperos, fought each Dimik on the way, and was four times back home without potions."""
    step, quest = progress.due(s), progress.current(s)
    if step is None or quest is None or not step.stock_up or not any(other.fight_back for other in quest.steps):
        return False
    return budget(s) >= WAY_PRICE * WINGS_FOR_THE_WAY * WING_ZENY[FLY_WING]


def _more_wings(s: Situation, supply: Supply) -> int:
    """How many in all, when the settings' number is too small. 0: it will do."""
    least = max(supply.buy_to, supply.keep)
    if s.memory.town.far_errand:
        return least + 1
    # One for each far town of the quest, as far as the money goes. Seen live: a hunter with 2,239 Zeny bought one,
    # used it up in Hugel and walked home from Payon.
    held = have(s, BUTTERFLY_WING)
    more = min(s.memory.quest.wings, held + max(0, budget(s) - SPARE_FOR_WINGS) // _wing_price(s))
    return more if supply.buy_to and more > least else 0


def _as_long_as_the_bag(s: Situation, ref: str | int, item_id: int, supply: Supply) -> Supply:
    """More arrows and fly wings than the presets say when they would be gone before the bag is full. A number of the
    player's own stays as it is."""
    seen, each = s.memory.town.pace, s.memory.town.weights.get(item_id)
    source = s.profile.where("items", "supplies", ref)
    if not supply.buy_to or not each or source is None or not source.file.startswith("presets/"):
        return supply
    if item_id not in AMMUNITION and not (item_id == FLY_WING and s.config.teleport_search.use_wings):
        return supply
    wanted = round(seen.of([item_id]) * s.config.town_service.hunt_min * pace.MARGIN)
    share = s.profile.settings.items.more_supplies_weight_pct[item_id == FLY_WING]
    most = (s.me.max_weight or 0) * share // 100 // each
    more = max(supply.buy_to, min(wanted, most))
    return supply if more == supply.buy_to else supply.model_copy(update={"buy_to": more, "keep": more})


def _no_use(s: Situation, ref: str | int, item_id: int) -> bool:
    """The arrows of the presets, for somebody who shoots none: they took half the money of a novice on the way to the
    taekwon master. Nor for an archer before it has a bow."""
    if item_id in ARROWS and s.no_bow:
        return True
    if item_id not in ARROWS or s.config.combat.auto_ammo or s.me.ammo_item_id:
        return False
    source = s.profile.where("items", "supplies", ref)
    return source is not None and source.file.startswith("presets/control/")


def _glasses(s: Situation) -> Supply | None:
    if any(item_id == magnify.GLASS for item_id, _, _ in _written(s)):
        return None
    return magnify.supply(s, for_glasses(s))


def _potions(s: Situation) -> dict[int, int]:
    if not s.profile.settings.items.potions.enabled:
        return {}
    town = s.memory.town
    if town.trip is None:
        return potions.bag(s)
    if town.trip.potions is not None:
        return town.trip.potions
    if town.reckoned is None or town.reckoned[0] != s.now:
        town.reckoned = s.now, reckon(s)
    return town.reckoned[1]


def reckon(s: Situation) -> dict[int, int]:
    """The potions to have, with room for the other things that are to be bought."""
    limit, weight = weight_limit(s), s.me.weight
    if limit is None or weight is None:
        return potions.bag(s)
    others = sum(
        max(0, supply.buy_to - have(s, item_id)) * s.memory.town.weights.get(item_id, 0)
        for item_id, _, supply in _written(s)
    )
    room = max(0, limit - weight - _room_for_clothes(s))
    room = max(room - others, room // 2)
    share = most_share(s)
    most = share * (s.me.max_weight or 0) // 100 - weight - _room_for_clothes(s)
    if (step := progress.due(s)) is not None and step.stock_up:
        # Before a long fight, not a hunt: no loot is to come. Seen live: 7 potions with 499,000 Zeny.
        town = s.config.town_service
        share = min(town.resume_weight_pct, town.return_weight_pct - LEAST_LOOT_PCT, _most_pct(s))
        room = max(room, share * (s.me.max_weight or 0) // 100 - weight)
    money = max(0, budget(s) - _for_ammo(s))
    picked = potions.pick(s, room=room, zeny=money)
    while room < most and not potions.last_a_while(s, picked):
        # Hardly any: then we are home again at once, or sit about. So a bit more than one would like to carry.
        room = min(most, max(2 * room, FEW_POTIONS))
        picked = potions.pick(s, room=room, zeny=money)
    return picked


def _for_ammo(s: Situation) -> int:
    """The part of the money that is for the first kind of ammunition, sold at another counter than the potions. Seen
    live: a ninja with 8,192 Zeny bought 81 potions, and what was left was 44 knives to throw."""
    shot, shops = _ammo(s), s.config.town_service.goods.values()
    if sum(have(s, item_id) for item_id in shot) >= max((w.min for i, _, w in _written(s) if i in shot), default=0):
        return 0
    wares = [(sold[i], supply.buy_to) for i, _, supply in _written(s) if i in shot for sold in shops if i in sold]
    return min(min(price * amount for price, amount in wares), budget(s) * _ammo_pct(s) // 100) if wares else 0


def _ammo_pct(s: Situation) -> int:
    """Of the money, for more ammunition than the least, before the potions."""
    share = s.profile.settings.items.ammo_zeny_pct
    return max(1, share * 2 // 5) if progress.saving(s) else share


def most_share(s: Situation) -> int:
    """More percent than one would like to carry, for what we cannot go without."""
    return min(
        s.config.town_service.return_weight_pct - LEAST_LOOT_PCT, _most_pct(s) - s.config.town_service.room_for_loot_pct
    )


def _room_for_clothes(s: Situation) -> int:
    """For what the errand after this one buys. Seen live: a new gunslinger filled up to the limit with 71 potions, no
    coat was light enough after that, and it died three times in ten minutes."""
    care = s.profile.settings.items.gear
    if not (care.enabled and care.zeny_pct and s.config.town_service.gear_shops) or s.me.job_id in NOVICES:
        return 0
    worn = [item.equip_slots or 0 for item in s.frame.bag if item.equipped]
    return COAT_WEIGHT * sum(not any(slots & place for slots in worn) for place in CLOTHES)


def have(s: Situation, item_id: int) -> int:
    """In the bag, with the arrows in quivers and what a novice was given of the same. In the field also what our loot
    makes of it: in town it is made before anything is bought."""
    free = {BUTTERFLY_WING: FREE_WING, FLY_WING: FREE_FLY_WING}.get(item_id)
    given = count(s.frame.bag, free) if free is not None else 0
    made = arrow_plan(s).makes.get(item_id, 0) if item_id in ARROW_KINDS and in_field_crafts(s) else 0
    return count(s.frame.bag, item_id) + quivers.held(s, item_id) + given + made


def arrow_plan(s: Situation) -> arrows.Plan:
    """What of the loot becomes arrows. The same for all who ask about one frame."""
    town = s.memory.town
    if town.arrows is None or town.arrows[0] != s.now:
        wanted = {item_id: supply.buy_to for item_id, _, supply in _written(s) if supply.buy_to}
        town.arrows = s.now, arrows.plan(s, wanted, PRECIOUS)
    return town.arrows[1]


def crafts(s: Situation) -> bool:
    """Whether arrows can be made now, and there is something to make them of."""
    known = arrows.skill(s) if arrows.is_on(s) else None
    if known is None or s.now < s.memory.town.bench.off_ms or (s.me.sp or 0) < (known.sp_cost or 0):
        return False
    # As heavy as when nothing comes back by itself any more, this skill is refused (skill_db.yml Recover_Weight_Rate).
    heavy = (s.me.weight or 0) * 100 >= NO_REGEN_PCT * (s.me.max_weight or 1)
    return not heavy and bool(arrow_plan(s).now)


def crafts_later(s: Situation) -> bool:
    """On this trip, once there is something to do it with."""
    return s.now >= s.memory.town.bench.off_ms


def in_field_crafts(s: Situation) -> bool:
    return s.memory.town.trip is None and crafts(s)


def carried(supply: Supply) -> int:
    return max(supply.min, supply.keep, supply.buy_to)


def name_of(s: Situation, item: BagItem) -> str:
    return item.name or s.label("item", item.item_id)


def called(s: Situation, item_id: int) -> str:
    """The settings do not name the loot, but it was seen in the bag or in the storage."""
    return s.memory.town.names.get(item_id) or s.label("item", item_id)


def names_of(s: Situation, ticket: Ticket) -> str:
    """What a trade was about, also when nothing of it is in the bag any more."""
    return "、".join(called(s, item_id) for item_id in items_of(ticket))


# The free wings of the academy.
GIVEN = frozenset({FREE_WING, FREE_FLY_WING})


def in_use(s: Situation) -> set[int]:
    """Named by a rule of the settings: never put away or sold, however many there are."""
    config = s.config
    refs = [
        *(rule.item for rule in config.recovery_items),
        *config.combat.auto_ammo,
        *(ref for rule in config.equip_rules for ref in (rule.right_hand, rule.left_hand) if ref is not None),
    ]
    found = {item_id for ref in refs if (item_id := id_of(s.profile.names, "item", ref)) is not None}
    if config.town_service.save_map is not None:
        found.add(BUTTERFLY_WING)
    if s.me.ammo_item_id:
        found.add(s.me.ammo_item_id)
    return found | progress.keeps(s) | {item_id for item_id in ACADEMY_GEAR if not is_outworn(s, item_id)} | GIVEN


def is_outworn(s: Situation, item_id: int) -> bool:
    """The clothes of the academy, once we are no novice. No storage takes them, and they cannot be dropped. Seen live:
    a knight with 1,300,000 Zeny stood before the storage with four of them, for the valkyrie wants empty hands."""
    line, gear = LINE_OF.get(s.me.job_id or 0), GEAR.get(item_id)
    if item_id not in ACADEMY_GEAR or item_id not in UNSTORABLE or gear is None or line is None:
        return False
    return not outfit.can_wear(gear, line)


def _spare(s: Situation) -> Iterator[Move]:
    """Everything in the bag beyond what is to be carried."""
    rules = {item_id: supply for item_id, _, supply in supplies(s)}
    needed, zeny = in_use(s) | quivers.in_use(s), for_glasses(s)
    if rules.keys() & KINDS.keys():
        # With better ones chosen the rest is only weight. Seen live: a priest of 7,000 HP carried 161 red herbs and 290
        # novice potions, more than all its loot, for a rule of its script names them.
        needed -= {item_id for item_id in KINDS if potions.is_ours(s, item_id)}
    left = {item_id: count(s.frame.bag, item_id) - carried(supply) for item_id, supply in rules.items()}
    for item in sorted(s.frame.bag, key=lambda i: i.index):
        # Broken gear is to be repaired and then worn again. After a restart nothing tells that it was worn.
        if item.equipped or item.favorite or item.amount <= 0 or item.damaged or item.index in s.memory.town.broken:
            continue
        if (magnify.on(s) and item.item_id in magnify.GLASSES) or magnify.waits(s, item, zeny):
            continue
        if item.category == "equipment" and (
            outfit.goes_on(s, item) or outfit.is_gift(s, item) or weapons.is_the_one(s, item)
        ):
            continue
        if item.item_id in rules:
            amount = min(item.amount, max(0, left[item.item_id]))
            left[item.item_id] -= amount
        elif item.item_id == FLY_WING and s.config.teleport_search.use_wings:
            # The settings buy none while we save up, and those that we have find us the next monster sooner. Seen live:
            # a merchant sold 14 just bought and looked for one for 99 seconds.
            amount = max(0, item.amount - WINGS_FOR_THE_SEARCH)
        else:
            amount = 0 if item.item_id in needed else item.amount
        # What becomes arrows here, and what a quest for a skill will ask for.
        ours = arrow_plan(s).now.get(item.item_id, 0) + lessons.reserve(s).get(item.item_id, 0)
        amount = min(amount, item.amount - ours)
        if amount > 0:
            yield Move(item, amount, name_of(s, item))


def _sold_for_the_money(s: Situation, item: BagItem) -> bool:
    """What is only stored otherwise. What a monster drops has to pay for the arrows and potions in the end."""
    limit, trip = s.profile.settings.items.sell_others_below_zeny, s.memory.town.trip if s.memory else None
    # At x100 drops 112 fly wings lay in the bag after ten minutes, a tenth of all that was found.
    wings = item.item_id == FLY_WING and s.memory is not None and progress.saving(s)
    dear = wings or (item.category == "usable" and PAYS.get(item.item_id, 0) >= DEAR_ZENY)
    if not (dear or item.category in ("material", "healing")) or s.memory is None:
        return False
    # Seen live: a hunter who saved up for the rebirth put 13 opals for 39,000 Zeny away and sold the rest for 15,000.
    # Seen live: a gunslinger with 1,588 Zeny and hardly a potion stored six pearls worth 18,000.
    if item.item_id in PRECIOUS and not (item.item_id in JEWELS and (progress.saving(s) or limit)):
        return False
    if trip is None:
        # In the field: what it would bring decides whether we go. Seen live: only the gear was counted, and a novice
        # stayed three minutes longer than it had to. And with 205 Zeny an oboro went on for a quarter of an hour among
        # the sea otters, with pearls and sapphires for 150,000 in the bag.
        return bool(limit) and (no_wing_home(s) or progress.saving(s) or s.broke or (s.me.zeny or 0) < limit)
    if trip.short is None:
        # Once for the trip: with the first things sold the others would have to go back to the storage.
        if s.me.zeny is None:
            return False
        if limit and progress.saves_up(s):
            # Whoever may sell for want of money does so until the next job can be paid.
            limit = max(limit, s.me.zeny + 1)
        trip.poor = no_wing_home(s)
        trip.short = s.me.zeny < limit or trip.poor
    # Herbs and meat only for the way home.
    return trip.short and (trip.poor or wings or item.category == "material")


def why_not_sold(s: Situation, item: BagItem) -> str | None:
    """Only plain things that the settings give away, and only when all that matters about them is known."""
    items, names = s.profile.settings.items, s.profile.names
    gear = item.category == "equipment"
    if is_outworn(s, item.item_id):
        return _not_plain(item)
    if item.item_id in progress.needed_later(s):
        # Also when a list names it: the ones that come with the program do, and nothing is lost by storing it.
        return "轉職任務要用，不賣"
    if stock.is_wanted(s, item.item_id):
        return "goal.stock 要存的，不賣"
    if not _is_named(s, item.item_id):
        if gear and items.equipment != "sell" and (word_for(s, item.item_id) or ("",))[0] != "sell":
            return "沒穿的裝備設定為不賣"
        if gear and outfit.is_gift(s, item):
            return "轉職任務送的，留著戴"
        if gear and bows.is_better(s, item):
            return "比手上的弓好，不賣"
        if gear and weapons.is_the_one(s, item):
            return "手上沒有武器，留著用"
        if gear and (why := outfit.why_kept(s, item)) is not None:
            return why
        word, group = word_for(s, item.item_id) or ("", "")
        if word and word != "sell" and not _is_too_many(s, item) and (gear or not _sold_for_the_money(s, item)):
            return f"屬於「{group}」，{'留在身上' if word == 'keep' else '存倉庫'}"
        if not (gear or word or items.sell_others or food.is_loot(s, item) or _sold_for_the_money(s, item)):
            return "不在可賣清單"
        if potions.is_ours(s, item.item_id):
            return "補血藥水留著喝"
        if item.item_id in QUIVERS:
            return "箭筒存倉庫，不賣"
        # A name that could not be looked up may be this very thing.
        surplus = item.item_id == FLY_WING and _sold_for_the_money(s, item)
        if (
            not surplus
            and is_any(names, "item", [*items.supplies, *(() if word else items.pickup.priority_items)], item.item_id)
            is not False
        ):
            return "補給和優先撿的東西，沒有寫 sell 就不賣"
    return _not_plain(item)


def _is_named(s: Situation, item_id: int) -> bool:
    if is_any(s.profile.names, "item", s.profile.settings.items.sell_whitelist, item_id) is True:
        return True
    trip = s.memory.town.trip if s.memory else None
    return trip is not None and item_id in trip.sells and all(item_id != wanted for wanted, _, _ in supplies(s))


def _is_too_many(s: Situation, item: BagItem) -> bool:
    """For a thing in the bag, and for one in the storage."""
    most = enough(s, item.item_id)
    return most is not None and (s.memory.town.stored.get(item.item_id, 0) > most or bool(beyond(s, item.item_id)))


def _not_plain(item: BagItem) -> str | None:
    gear = item.category == "equipment"
    if item.category is None or item.identified is None or not (item.identified or gear):
        # Gear drops unidentified, and a shop pays the same for it.
        return "種類不明或未鑑定，不賣"
    if None in (item.refine, item.options, item.cards):
        # bound is not among these: the game leaves it open for what cannot be bound.
        return "不知道有沒有精煉、插卡或附加能力，不賣"
    if item.category == "card":
        return "卡片一律不賣"
    if gear and item.wear_slots == 0:
        # What a pet wears is gear as well, and the game sells none of it.
        return "寵物的裝備，不賣"
    if item.refine or item.options or item.bound or item.grade or item.rented or any(item.cards or ()):
        return "有精煉、插卡、附加能力、綁定或租用，不賣"
    return None


def sells(s: Situation) -> bool:
    town = s.config.town_service
    return town.auto_sell_whitelist and bool(town.shop_npc) and s.profile.settings.items.sells


def to_sell(s: Situation) -> list[Move]:
    trip = s.memory.town.trip
    if not sells(s) or (trip is not None and trip.looks.buying):
        return []
    refused, unsold = trip.refused if trip else {}, s.memory.town.unsold
    found = _what_is_too_many(s, [move for move in _spare(s) if why_not_sold(s, move.item) is None])
    if later := arrow_plan(s).later:
        # The rest of the stack still goes.
        found = [replace(m, amount=m.amount - later.get(m.item.item_id, 0)) for m in found]
        found = [move for move in found if move.amount > 0]
    found = [m for m in found if m.item.item_id not in refused and m.item.fingerprint not in unsold]
    if found or trip is None or not stranded(s):
        return found
    if s.config.town_service.auto_storage and "storage" not in trip.done and fee_is_worth_it(s):
        # First what lies in the storage.
        return []
    return [m for m in _pawned(s) if m.item.item_id not in refused and m.item.fingerprint not in unsold]


def _what_is_too_many(s: Situation, moves: list[Move]) -> list[Move]:
    """Of what is kept up to a number only the rest is sold."""
    left: dict[int, int] = {}
    found = []
    for move in moves:
        if (more := _too_many(s, move.item)) is not None:
            amount = min(move.amount, left.setdefault(move.item.item_id, more))
            left[move.item.item_id] -= amount
            move = replace(move, amount=amount)
        if move.amount > 0:
            found.append(move)
    return found


def _too_many(s: Situation, item: BagItem) -> int | None:
    """None: no number is set, or it is sold for another reason."""
    if _is_named(s, item.item_id) or (item.category != "equipment" and _sold_for_the_money(s, item)):
        return None
    return beyond(s, item.item_id)


def stranded(s: Situation) -> bool:
    """A run that is to go on cannot strike a blow, and has not the money for what is missing. Not when it is the
    player's limit that is in the way: more Zeny would not help."""
    if not setbacks.goes_on(s) or s.me.zeny is None:
        return False
    money, most = s.me.zeny - s.config.town_service.min_zeny_reserve, _allowed(s)
    if s.me.weapon_broken:
        # All that is broken is repaired at once.
        price = s.config.town_service.repair_zeny * max(1, damaged(s.frame))
        return money < price and (most is None or most >= price)
    if (s.me.weight or 0) * 100 >= OVERWEIGHT_PCT * (s.me.max_weight or s.me.weight or 1):
        # Too heavy to strike a blow, and the storage wants its fee. What is sold for it makes the bag lighter too.
        uses = s.config.town_service.auto_storage and s.config.town_service.storage_npc
        return bool(uses) and money < FEE_ZENY and (most is None or most >= FEE_ZENY)
    if not combat.out_of_ammo(s) or (most is not None and most <= 0):
        return False
    known = [dict(goods) for goods in s.config.town_service.goods.values()] + [s.memory.town.prices]
    wanted = [(item_id, supply) for item_id, _, supply in _written(s) if item_id in _ammo(s)]
    if not wanted:
        # The settings do not say what to buy, so Zeny is not what is missing.
        return False
    costs = [goods[i] * max(1, supply.min) for goods in known for i, supply in wanted if goods.get(i)]
    return money < min(costs, default=FEW_ZENY)


def out_of_reach(s: Situation, about: str) -> bool:
    """A wing that we have no money for: the way home for it is on foot, and nothing comes of it."""
    price = next((p for wing, p in WING_ZENY.items() if str(wing) == about), None)
    return price is not None and budget(s) < s.memory.town.prices.get(int(about), price)


def out_of_wings(s: Situation) -> bool:
    """None left to look for monsters with, and the money for a good many: on foot that takes most of the time."""
    search = s.config.teleport_search
    if not search.enabled or not search.use_wings or s.config.party_follow.enabled:
        return False
    if s.memory.quest.foe is not None:
        # There is one on the whole map, and all the others are at us on the way. Without the money for more it is
        # earned first (potions.missing_for_the_foe). Seen live: a rogue looked for one on foot for four and a half
        # minutes, for 57 potions.
        return have(s, FLY_WING) <= s.wings_kept and not s.foe_is_here
    price = next((goods[FLY_WING] for goods in s.config.town_service.goods.values() if FLY_WING in goods), None)
    if price is None or not s.memory.town.pace.of([FLY_WING]):
        return False
    return have(s, FLY_WING) <= search.keep_wings and _for_wings(s, budget(s)) // price >= search.trip_from


def _for_wings(s: Situation, money: int) -> int:
    return money * s.profile.settings.items.wings_zeny_pct // 100


def can_wait(s: Situation, about: str) -> bool:
    """One kind that ran out in the field is no reason to go: without a wing the way home for one is on foot, and with
    other arrows the hunt goes on. It is bought when there is something else to do in town."""
    if about == str(BUTTERFLY_WING):
        # But the way to the guild of the first job hangs on it.
        return lacks_the_wing(s) and not guild_is_far(s)
    shot = _ammo(s)
    if s.nothing_to_throw and about.isdecimal() and int(about) in shot:
        return True
    least = next((supply.min for item_id, _, supply in _written(s) if str(item_id) == about and item_id in shot), None)
    return least is not None and sum(have(s, item_id) for item_id in shot) >= least


def brings_money(s: Situation) -> bool:
    """Enough to sell to look at a shop before a long way; for the first job as much as the wing costs."""
    if saves_for_the_wing(s):
        # Kept, since what is for sale depends in its turn on whether we still wait for the wing.
        s.memory.town.wing_near = worth(s) * 2 >= _wing_price(s)
        return pays_for_the_wing(s)
    return len(to_sell(s)) >= THINGS_TO_SELL


def saves_for_the_wing(s: Situation) -> bool:
    """All that is missing for the first job. Seen live: with 887 of the 1,000 Zeny ten green potions were bought."""
    return guild_is_far(s) and no_wing_home(s)


def pays_for_the_wing(s: Situation) -> bool:
    return worth(s) >= _wing_price(s)


def _wing_price(s: Situation) -> int:
    return s.memory.town.prices.get(BUTTERFLY_WING, WING_ZENY[BUTTERFLY_WING])


def is_poor(s: Situation) -> bool:
    """Not even the potions and the wing home of the next trip. Seen live: a blacksmith 89/22 with 436 Zeny took a hunt
    far away with its last wing, bought potions, and walked home for five minutes; before that it had died seven times
    with next to nothing."""
    return s.me.zeny is not None and worth(s) < s.config.when_poor.below_zeny


def is_well_off(s: Situation) -> bool:
    """Enough to leave the ground where money is earned: a few trips, or the next one would lead back here."""
    return worth(s) >= s.config.when_poor.until_zeny


def worth(s: Situation) -> int:
    """The money, and what the loot will bring."""
    return budget(s) + _loot(s)


def _loot(s: Situation) -> int:
    return sum(PAYS.get(move.item.item_id, THING_ZENY) * move.amount for move in to_sell(s))


def completes_the_price(s: Situation) -> str | None:
    """The loot brings the last of the money for the next job. Seen live: 70,000 of 1,288,000 Zeny were missing, and
    the hunt went on for ten minutes more, until the bag was full."""
    if s.broke:
        what = "弓" if s.no_bow else "彈藥" if s.nothing_to_throw else "藥水"
        price = max(0, BOW_ZENY - (s.me.zeny or 0)) if s.no_bow else s.for_ammo
        return f"賣掉身上的東西就買得起{what}" if _loot(s) >= price + SPARE_ZENY else None
    if s.me.job_id not in NOVICES and no_wing_home(s) and worth(s) >= _wing_price(s) + s.for_potions:
        # Without it only the grounds near the town will do. Seen live: a rebellion of Base 110 with 27 Zeny beat hunter
        # flies of level 42 for twelve minutes, and would have gone on until the bag was full.
        return "賣掉身上的東西就買得起蝴蝶翅膀"
    if not progress.saving(s) or not (short := progress.missing(s)) or _loot(s) < short + SPARE_ZENY:
        return None
    return f"賣掉身上的東西就湊齊轉職要的錢，還差 {short} Zeny"


def no_wing_home(s: Situation) -> bool:
    """No butterfly wing, no money for one, and the plan would buy it."""
    return lacks_the_wing(s) and out_of_reach(s, str(BUTTERFLY_WING))


def lacks_the_wing(s: Situation) -> bool:
    wanted = any(item_id == BUTTERFLY_WING and supply.buy_to for item_id, _, supply in _written(s))
    return wanted and not wings_home(s.frame.bag)


def needs_the_wing(s: Situation) -> bool:
    """From where we go next only a wing or the Kafra leads home."""
    ground = (s.config.lock_map.map or "").casefold()
    return ground in ONE_WAY or s.memory.town.stranded or guild_is_far(s)


def guild_is_far(s: Situation) -> bool:
    """The same of the guild that comes next, or it is minutes away on foot. Seen live: an archer of Job 1 walked for
    seven minutes from Payon. The Zeny for the wing is earned in less."""
    if s.me.job_id not in NOVICES or (s.me.job_level or 0) < JOB_LEVEL:
        return False
    # The first of them is where we go from here, now and after the rebirth.
    found = next(((entry, known) for entry in s.config.job_change if (known := first_job(entry.to))), None)
    if found is None or found[0].npc:
        return False
    if found[1].one_way or not s.config.server_features.tw_warper:
        return found[1].one_way
    town = s.memory.town
    town.ripe_ms = s.now if town.ripe_ms is None else town.ripe_ms
    # Seen live: the wait was over with 900 of the 1,000 Zeny, and the walk from Payon took six minutes.
    patience = s.config.job_quests.wait_for_wing_min * 60_000 * NOVICE_WAITS * (2 if town.wing_near else 1)
    return found[1].town not in warper.NEAR and s.now - town.ripe_ms < patience


def penniless(s: Situation) -> bool:
    """A new character without even the fee of the storage: the way to town would be for nothing."""
    return s.me.job_id in NOVICES and (s.me.zeny or 0) < LEAST_FEE_ZENY


def least_fee(s: Situation) -> int:
    at_home = (s.config.town_service.storage_npc or "").casefold().startswith(CAPITAL)
    return CAPITAL_FEE_ZENY if at_home else LEAST_FEE_ZENY


def fee_is_worth_it(s: Situation) -> bool:
    """The storage takes its fee each time. Not when that keeps us from having the weapon repaired, and not again and
    again without money when nothing in it was of any help."""
    if stranded(s):
        return s.now >= s.memory.town.searched_ms
    return not (
        saves_for_repair(s) and budget(s) < s.config.town_service.repair_zeny * max(1, damaged(s.frame)) + FEE_ZENY
    )


def saves_for_repair(s: Situation) -> bool:
    town = s.config.town_service
    return bool(s.me.weapon_broken and town.auto_repair and town.repair_npc)


def for_glasses(s: Situation) -> int:
    """Zeny for magnifiers. None before we can strike a blow again, and the wing to the guild goes first: a novice with
    1,270 Zeny bought seven of them and was ten Zeny short of it (live)."""
    if stranded(s) or saves_for_repair(s):
        return 0
    return max(0, budget(s) - _wing_price(s)) if guild_is_far(s) and lacks_the_wing(s) else budget(s)


def _ammo(s: Situation) -> set[int]:
    found = (id_of(s.profile.names, "item", ref) for ref in s.config.combat.auto_ammo)
    return {item_id for item_id in found if item_id is not None}


def _pawned(s: Situation) -> Iterator[Move]:
    """Half of the potions and wings we carry. They were bought for a hunt that cannot go on without ammunition."""
    bought = {item_id for item_id, _, _ in _written(s)} - _ammo(s)
    done = s.memory.town.trip.pawned if s.memory.town.trip else set()
    for item in sorted(s.frame.bag, key=lambda i: i.index):
        ours = item.item_id not in done and (item.item_id in bought or potions.is_ours(s, item.item_id))
        plain = not (item.equipped or item.favorite or item.damaged) and item.category in ("healing", "usable")
        if ours and plain and item.amount > 0 and _not_plain(item) is None:
            yield Move(item, -(-item.amount // 2), name_of(s, item))


def _less(s: Situation, moves: Iterable[Move], for_sale: Mapping[int, int]) -> Iterator[Move]:
    """Without what is to be sold. A stack is only divided when a number says how much of it is worth keeping."""
    for move in moves:
        if (sold := for_sale.get(move.item.index)) is None:
            yield move
        elif sold < move.amount and (_too_many(s, move.item) is not None or arrow_plan(s).later.get(move.item.item_id)):
            yield replace(move, amount=move.amount - sold)


def for_sale_in(s: Situation, stored: tuple[BagItem, ...]) -> BagItem | None:
    """With no money at all: something out of the storage that the settings let us sell. Who saves for the next job only
    takes the jewels: seen live, 24 opals for 72,000 Zeny lay there from before. So does who has nothing for potions: a
    gunslinger went out with 53 Zeny and four potions, and six pearls for 18,000 lay there."""
    if not sells(s):
        return None
    poor, items = stranded(s), s.profile.settings.items
    jewels = bool(items.sell_others_below_zeny) and (progress.saving(s) or s.broke)
    # Once the shop has been left, what comes out would only be carried along.
    clears = items.clear_storage and (s.memory.town.trip is None or "shop" not in s.memory.town.trip.done)
    if not (poor or jewels or clears):
        return None
    if (poor or clears) and len(to_sell(s)) >= MOST_FOR_SALE:
        return None
    refused = s.memory.town.trip.refused if s.memory.town.trip else {}
    carried_along = {item_id for item_id, _, _ in supplies(s)} | in_use(s)
    return next(
        (
            item
            for item in sorted(stored, key=lambda i: i.index)
            if item.amount > 0
            and (poor or (jewels and item.item_id in JEWELS) or (clears and _is_only_in_the_way(s, item)))
            and item.item_id not in carried_along
            and item.item_id not in refused
            and item.fingerprint not in s.memory.town.unsold
            and why_not_sold(s, item) is None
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


def _excess(items: ItemsFile, item: BagItem) -> str:
    if item.item_id in QUIVERS:
        return "store"
    if (word := items.groups.get(group_of(item.item_id) or "")) in ("store", "keep"):
        return word
    if item.category == "equipment" and items.equipment in ("store", "keep"):
        return items.equipment
    return items.default_excess


def to_store(s: Situation) -> list[Move]:
    items = s.profile.settings.items
    rules = {item_id: supply.excess for item_id, _, supply in supplies(s)}
    trip = s.memory.town.trip
    refused = trip.refused if trip else {}
    for_sale = {m.item.index: m.amount for m in to_sell(s)}
    return [
        move
        for move in _less(s, _spare(s), for_sale)
        if (rules.get(move.item.item_id, _excess(items, move.item)) == "store" or stock.is_wanted(s, move.item.item_id))
        and move.item.item_id not in refused
        and (trip is None or move.item.fingerprint not in trip.leftover)
        # Such things stay with the character; the storage may refuse them. Seen live: it says nothing when it does,
        # and each trip stood there for twenty seconds.
        and not move.item.bound
        and move.item.item_id not in UNSTORABLE
    ]


def leftover_is_heavy(s: Situation) -> bool:
    """Whether what no shop would have is worth a second way to the storage."""
    trip = s.memory.town.trip
    if trip is None or not trip.leftover:
        return False
    left = [item for item in s.frame.bag or () if item.fingerprint in trip.leftover]
    if not s.me.max_weight or any(item.unit_weight is None for item in left):
        return True
    return sum((item.unit_weight or 0) * item.amount for item in left) * 100 >= LEFTOVER_PCT * s.me.max_weight


def to_take(s: Situation) -> list[tuple[int, int, str]]:
    """(item id, how many are missing, label), whether or not the storage has them."""
    refused = s.memory.town.trip.refused if s.memory.town.trip else {}
    # Quivers lie there for nothing while arrows are bought.
    wanted = {item_id: (_to_have(s, item_id, supply), label) for item_id, label, supply in supplies(s)}
    if combat.out_of_ammo(s):
        # Any kind that can be shot will do, also one that we do not usually carry.
        kinds = {ref: id_of(s.profile.names, "item", ref) for ref in s.config.combat.auto_ammo}
        wanted |= {i: (SOME_AMMO, s.label("item", r)) for r, i in kinds.items() if i is not None and i not in wanted}
    wanted |= {item.item: (item.count, item.name) for item in progress.to_fetch(s)}
    missing = [
        (item_id, keep - there, label)
        for item_id, (keep, label) in wanted.items()
        if (there := have(s, item_id)) < keep and item_id not in refused
    ]
    loot = arrow_plan(s).fetch if crafts_later(s) else {}
    return [*missing, *((i, n, called(s, i)) for i, n in loot.items() if i not in refused and i not in wanted)]


def _to_have(s: Situation, item_id: int, supply: Supply) -> int:
    return max(supply.keep, supply.buy_to) if item_id in s.memory.town.quivers else supply.keep


def to_buy(s: Situation) -> list[tuple[int, int, str, Supply]]:
    trip = s.memory.town.trip
    if trip is not None and trip.looks.buying:
        many = magnify.order(s, for_glasses(s))
        return [(magnify.GLASS, many, magnify.LABEL, Supply(buy_to=many))] if many else []
    # What was bought a moment ago and is being drunk is no reason to open the shop again for every single one. Nor is
    # what we use on the way out: seen live, back from the ice cave to Prontera for the one fly wing used in it.
    bought = trip.bought if trip is not None else ()
    under_way = trip is not None and trip.now == "back"
    # Those for the search get a share of the money, once: a quarter of what is left, again and again, is all of it.
    done = {FLY_WING} & set(bought) if s.config.teleport_search.use_wings else set()
    if count(s.frame.bag, FREE_FLY_WING) >= WINGS_FOR_THE_SEARCH:
        # Seen live: 1,344 of a merchant's 6,042 Zeny for seven more, with 41 of the academy's in the bag.
        done.add(FLY_WING)
    return [
        (item_id, supply.buy_to - there, label, supply)
        for item_id, label, supply in supplies(s)
        if (there := have(s, item_id) + quivers.to_come(s, item_id) + arrows.instead(s, item_id)) < supply.buy_to
        and item_id not in done
        and not ((under_way or item_id in bought) and there * 2 >= supply.buy_to)
        # A share of the money too, and once: an archer with 639 Zeny gave a fifth of the rest twelve times, down to 46.
        and not (item_id in bought and item_id in AMMUNITION and there >= supply.min)
    ]


def _most_pct(s: Situation) -> int:
    return MAX_WEIGHT_WHEN_RESTING_PCT if s.config.sit_auto.enabled else MAX_WEIGHT_PCT


def weight_limit(s: Situation) -> int | None:
    """What we may weigh when setting out."""
    if not s.me.max_weight:
        return None
    if (trip := s.memory.town.trip) is not None and trip.looks.buying:
        # The loot is still with us, and magnifiers go again before we set out.
        return MAX_WEIGHT_PCT * s.me.max_weight // 100
    town = s.config.town_service
    return (
        min(_most_pct(s), town.resume_weight_pct, town.return_weight_pct - town.room_for_loot_pct)
        * s.me.max_weight
        // 100
    )


def _at_least(s: Situation, item_id: int, wanted: int, amount: int, weight: int, each: int) -> int:
    """``amount``, or more when that leaves us below supply.min: a heavy bag that cannot be made lighter is no reason to
    stand in town without an arrow. Never so much that we could not fight or rest any more."""
    least = next((supply.min for i, _, supply in _written(s) if i == item_id), 0)
    if item_id == magnify.GLASS:
        # They weigh next to nothing, and with none we go to the shop first the next time.
        least = max(least, s.profile.settings.items.identify.carry)
    there = have(s, item_id)
    # The second leaves room for the loot of a round, as long as there is any.
    town = s.config.town_service
    for share in (town.return_weight_pct - 1, _most_pct(s) - town.room_for_loot_pct, _most_pct(s)):
        if there + amount >= least or not each:
            break
        room = min(share, _most_pct(s)) * (s.me.max_weight or 0) // 100 - weight
        amount = max(amount, min(wanted, room // each))
    return amount


def fits(s: Situation, item_id: int, wanted: int) -> int | None:
    """How many of ``wanted`` can be taken along, with what is to be sold gone; None: a weight is not known."""
    limit, each = weight_limit(s), s.memory.town.weights.get(item_id)
    if limit is not None and s.me.max_weight and item_id in progress.materials(s):
        # A few things that a quest waits for, whatever is carried besides.
        limit = MAX_WEIGHT_PCT * s.me.max_weight // 100
    if limit is None or s.me.weight is None or not s.me.max_weight or each is None:
        return None
    for_sale = sum(m.amount * (m.item.unit_weight or 0) for m in to_sell(s))
    now = MAX_WEIGHT_PCT * s.me.max_weight // 100 - s.me.weight
    room = max(0, min(now, limit - (s.me.weight - for_sale)))
    return wanted if each == 0 else _at_least(s, item_id, wanted, min(wanted, room // each), s.me.weight, each)


def fits_to_sell(s: Situation, item: BagItem) -> int:
    """How many can go from the storage to the shop. They are gone before we set out."""
    each = s.memory.town.weights.get(item.item_id, item.unit_weight)
    if s.me.weight is None or not s.me.max_weight or each is None:
        return 0
    room = max(0, MAX_WEIGHT_PCT * s.me.max_weight // 100 - s.me.weight)
    amount = item.amount if stranded(s) else too_many_in(s, item)
    return min(amount, room // each) if each else amount


def budget(s: Situation) -> int:
    """What may be spent now: less the reserve, and within the goal for the whole run."""
    if s.me.zeny is None:
        return 0
    left = s.me.zeny - s.config.town_service.min_zeny_reserve - progress.set_aside(s)
    if s.no_bow:
        # The bow before the arrows and the potions.
        left -= BOW_ZENY
    if (over := stock.over_the_goal(s)) is not None:
        # Seen live: 73,460 with 60,000 for a goal, and 27,360 once the next hunt had been bought for.
        left = min(left, over)
    most = _allowed(s)
    return max(0, left if most is None else min(left, most))


def _allowed(s: Situation) -> int | None:
    """What the player's limits let us spend now, however much Zeny there is. None: no limit."""
    limits = [] if s.frame.pay_once is None else [s.frame.pay_once]
    if goal := s.config.goal.max_zeny_spent:
        limits.append(goal - s.context.counters.get("zeny_spent", 0))
    return min(limits, default=None)


def sold_at(s: Situation, place: str) -> bool:
    """Whether the shop has something that is to be bought; also when it is not known what it has."""
    key, trip = " ".join(place.split()), s.memory.town.trip
    known = s.config.town_service.goods.get(key)
    # Seen live: at the dealer in arrows a new ground was chosen, and an archer walked half a minute back to the shop
    # that it had just left, for the wings that it had no money for, and then to the arrows again.
    passed = trip.passed.get(key, set()) if trip is not None else set()
    return known is None or any(item_id in known and item_id not in passed for item_id, *_ in to_buy(s))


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
        or (fits(s, i, wanted) != 0 and not out_of_reach(s, str(i)) and _pays_a_wing(s, i, supply, budget(s)) != 0)
        for i, wanted, _, supply in to_buy(s)
    )


def _pays_a_wing(s: Situation, item_id: int, supply: Supply, left: int, price: int | None = None) -> int | None:
    """The most wings of this kind that this much money may go on. None: it is no wing."""
    price = price or s.memory.town.prices.get(item_id) or WING_ZENY.get(item_id)
    if price is None:
        return None
    if item_id == FLY_WING:
        # They go fast when they are used for the search, and must not take the money for potions and arrows.
        return _for_wings(s, left) // price if s.config.teleport_search.use_wings else None
    if item_id != BUTTERFLY_WING:
        return None
    # They cost as much as twenty potions: with little money no more than the player wants at least.
    share = max(max(1, supply.min) - have(s, item_id), _for_wings(s, left) // price)
    # But for the towns of a quest each: without one the next stop is this shop again. Seen live: a merchant with 6,042
    # Zeny bought one three times, and walked out of the city 33 seconds each time.
    ahead = min(s.memory.quest.wings, supply.buy_to) - have(s, item_id)
    return max(share, min(ahead, (left - SPARE_FOR_WINGS) // price))


def purchases(s: Situation, rows: tuple[ShopRow, ...]) -> tuple[list[Purchase], list[str]]:
    """What to buy at these prices, and why something wanted is not bought or not in full."""
    trip_prices, left, allowance = s.memory.town.prices, budget(s), s.memory.town.allowance
    capped = allowance is not None and allowance < left
    if capped:
        left = allowance or 0
    # With no limit set the game tells what there is in the purse: then that is the reason, not the settings.
    by_game = not capped and left == s.frame.pay_once and left < (s.me.zeny or 0)
    if saves_for_repair(s):
        # The repair comes after the shop when the money has to come from there, and arrows are of no use without it.
        left, by_game = max(0, left - s.config.town_service.repair_zeny * max(1, damaged(s.frame)) - FEE_ZENY), False
    limit, weight = weight_limit(s), s.me.weight
    out: list[Purchase] = []
    notes: list[str] = []
    # First what the player wants at least, or a wing to search with takes the money for the one that brings us home;
    # then potions, then what is only good to have.
    # Before all of it the wing without which there is no way back from where we go next.
    needed = BUTTERFLY_WING if needs_the_wing(s) else None
    # Ammunition comes before the potions too: an archer went out with one arrow more, the money gone on red potions.
    shot = _ammo(s)
    # Seen live: with 938 red bullets in the bag a gunslinger gave 1,585 of its 1,588 Zeny for bullets of poison.
    loaded = sum(have(s, item_id) for item_id in shot)

    def held(item_id: int) -> int:
        return loaded if item_id in shot else have(s, item_id)

    # SP decide that fight. Seen live: 47 potions filled the bag, and none of the 12 syrups found room.
    foes = SYRUP if s.memory.quest.foe is not None else None

    def rank(ware: tuple[int, int, str, Supply]) -> int:
        if ware[0] == needed and not have(s, ware[0]):
            return -1
        if held(ware[0]) < max(ware[3].min, max(1, s.memory.quest.wings) if ware[0] == BUTTERFLY_WING else 0):
            # Also without a ``min``: the way home on foot takes longer than all the shopping.
            return 0

        if (ware[0] in shot and have(s, ware[0]) >= ware[3].min) or ware[0] == foes:
            return 1
        return 2 if potions.is_ours(s, ware[0]) else 3

    missing = sorted(to_buy(s), key=rank)
    if saves_for_the_wing(s):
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
            notes.append(f"{label}一個 {row.price} Zeny，超過設定的 {supply.max_price}")
            continue
        if row.price > first:
            notes.append(f"{label}從 {first} 漲到 {row.price} Zeny，先不買")
            continue
        each = s.memory.town.weights.get(item_id)
        if each is None or limit is None or weight is None:
            notes.append(f"{label}的重量未知，不買")
            continue
        amount = min(wanted, MOST_AT_ONCE, wanted if row.stock is None else row.stock)
        # What a quest waits for is a few things, and not shared out: of one rosary that would be none.
        shared = room < heavy and not potions.is_ours(s, item_id) and item_id not in quest
        if each and shared and (share := wanted * room // heavy) < amount:
            if (most := _at_least(s, item_id, amount, share, weight, each)) < amount:
                amount = most
                notes.append(f"{label}受負重上限限制，只買 {amount} 個")
        if (wings := _pays_a_wing(s, item_id, supply, left, row.price)) is not None:
            amount = min(amount, wings)
        elif item_id in shot:
            # Seen live: a ninja who saved up for the next job gave all of its 25,207 Zeny for 840 knives to throw.
            # What is in the bag counts as paid for, or the next purchase takes its part of the rest, and so on until
            # nothing is left: eight times in one visit, by an archer who never had the money for the way to the guild.
            most = (left + loaded * row.price) * _ammo_pct(s) // 100 // row.price
            # And never just the least: the first shot in the field would end the hunt.
            hunt = min(2 * supply.min, loaded + left // 2 // row.price) if loaded < supply.min else 0
            amount = min(amount, max(supply.min, most, hunt) - loaded)
        if left // row.price < amount:
            amount = left // row.price
            if by_game:
                notes.append(f"設定.yaml 的花費上限只剩 {left} Zeny 可以花，{label}只買 {amount} 個")
            elif not capped:
                notes.append(f"預算剩 {left} Zeny，{label}只買得起 {amount} 個")
        if each and s.me.max_weight:
            # What the last one was allowed beyond the usual limit is not there for the next.
            amount = min(amount, max(0, _most_pct(s) * s.me.max_weight // 100 - weight) // each)
        if amount > 0:
            out.append(Purchase(item_id, amount, row.price, label))
            left -= amount * row.price
            weight += amount * each
    return out, notes
