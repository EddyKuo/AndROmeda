"""What we carry, what of the rest is for sale, and what the money allows (263 §11). Worked out anew from every frame.

What is stored is in storing, what is bought in buying."""

from __future__ import annotations

from collections.abc import Iterator, Mapping, Sequence
from dataclasses import dataclass, replace

from ro_agent.behavior import boosts, bows, claims, combat, outfit, setbacks, shafts, weapons
from ro_agent.behavior.claims import Who
from ro_agent.behavior.groups import beyond, enough, group_of, players_word, word_for
from ro_agent.behavior.job_quest import progress, untaught
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import (
    arrows,
    blue_herbs,
    brews,
    catalysts,
    food,
    magnify,
    money,
    pace,
    potions,
    quivers,
    stock,
    warper,
)
from ro_agent.behavior.town.counter import Move
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.state import count, damaged, items_of, wings_home
from ro_agent.config.models import Supply
from ro_agent.engine.types import ActionKind, BagItem, Ticket
from ro_agent.rules import job_tree, pharmacist
from ro_agent.rules.arrow_table import ARROWS as ARROW_KINDS
from ro_agent.rules.arrow_table import GHOSTS
from ro_agent.rules.bag import (
    BUTTERFLY_WING,
    FLY_WING,
    FREE_BUTTERFLY_WING,
    FREE_FLY_WING,
    MAX_WEIGHT_PCT,
    MAX_WEIGHT_WHEN_RESTING_PCT,
    OVERWEIGHT_PCT,
    WING_ZENY,
)
from ro_agent.rules.boost_table import SYRUP
from ro_agent.rules.bow_table import BOWS
from ro_agent.rules.eden_gear import EDEN_GEAR
from ro_agent.rules.first_jobs import ACADEMY_GEAR, JOB_LEVEL, NOVICES, first_job
from ro_agent.rules.gear_fit import can_wear
from ro_agent.rules.gear_table import GEAR, LINE_OF
from ro_agent.rules.names import id_of, is_any, map_key
from ro_agent.rules.needs_table import AMMO
from ro_agent.rules.potions import KINDS
from ro_agent.rules.quiver_table import AMMUNITION, QUIVERS
from ro_agent.rules.story_gear import STORY_GEAR
from ro_agent.rules.unstorable_table import UNSTORABLE
from ro_agent.rules.worth_table import PAYS

# Arrows and silver arrows: every plan has them among its supplies, from presets/control/items.yaml.
ARROWS = frozenset({1750, 1751})
# Metals, ores and gems: hard to come by, wanted for refining, quests and crafts.
PRECIOUS = frozenset(
    {714, 756, 757, 969, 984, 985, 1010, 1011, 6090, 6223, 6224, 6240, 6241, 7444, 7619, 7620}
    | {*range(718, 731), *range(990, 1004), *range(7289, 7298)}
)
# Of them those that a shop pays thousands for and few quests want.
JEWELS = frozenset(range(718, 731))
# With no price known: less than this does not buy ammunition to go on with.
FEW_ZENY = 300
# So much stays when more than one wing is bought: the fee of a storage and a few potions.
SPARE_FOR_WINGS = 200
# The wings for a long way through monsters that a quest leads (job_quest/beset.py flies it, but keeps 8) cost no more
# than this part of the purse.
WAY_PRICE = 4
# What the storage asks for at most, about.
FEE_ZENY = 100
# No storage opens for less (rathena npc/kafras/kafras.txt, the fourth number after F_Kafra).
LEAST_FEE_ZENY = 20
# What the ones of Prontera ask for. Seen live: a mage with 28 Zeny walked 33 seconds to be told so.
CAPITAL, CAPITAL_FEE_ZENY = "prontera", 40
# So many times the arrows of a hunt go into a private instance. Seen live: 930 were shot at the first 80 of the 162
# guards in Sara's memories, and an archer took 1,350 through the village of the porings.
INSTANCE_TIMES, LEAST_WEIGHT = 3, 1
# The weight of a handful of potions.
FEW_POTIONS = 500
# Garment, body and shoes; and what one of them weighs at the shops, about (GEAR).
CLOTHES, COAT_WEIGHT = (4, 16, 64), 400
# What a piece of the first loot brings on average, when the table has no price for it (live, 2026-12-26).
THING_ZENY = 16
# A pet's food and the like that a shop pays so much for goes too when the wing home hangs on it.
DEAR_ZENY = 500
# For this part of ``job_quests.wait_for_wing_min`` a novice of Job 10 earns the wing for the way back from its guild.
# After that it goes there and walks back.
NOVICE_WAITS = 1 / 6

#: So much of the limit may always go into fly wings that are used fast. More only when the bag has room, and then
#: TO_SPARE stays free below the weight with which one may set out.
WINGS_ANYWAY = 15
TO_SPARE = 3


def _may_change(s: Situation) -> tuple[object, ...]:
    """What the lists below go by and a step may write before the next one asks. Whatever else they read is written
    before the first step, by Memory.observe."""
    q, town = s.memory.quest, s.memory.town
    trip = town.trip
    return (
        # job_quest.choice: a quest is chosen, or given up.
        s.quest,
        # job_quest: run, dialog, gather, way and seek. With put_off all of it is new.
        *(q.job, q.order, q.heard, q.talk is None, q.tidied, q.log, q.came_from, len(q.wrong)),
        *(q.foe, q.begun, q.earning, q.saves_for, q.wings, q.wings_back, q.wild),
        # progress.keep_receipt and readiness, both asked by job_quest.
        *(tuple(s.memory.paid.items()), town.trial_gear, town.trial_zeny),
        # departure.start, which forgets the prices with it; and whoever ends a trip.
        *(trip, town.prices, town.allowance),
        # The errands settle the potions; trip.step, barrow and mend have them settled again.
        *(None if trip is None else trip.potions, trip is not None and trip.looks.buying),
        None if trip is None else frozenset(trip.had),
        # And whether herbs go to the old pharmacist on this trip.
        *(blue_herbs.flasks_to_buy(s), blue_herbs.made(s)),
        # Errands too: steeds, fletching, magnify. The last two are for the wing to the guild (guild_is_far, why_go).
        *(town.far_errand, town.bench.off_ms, len(town.no_glasses), town.wing_near, town.ripe_ms is None),
    )


@once_a_look(_may_change)
def supplies(s: Situation) -> Sequence[tuple[int, str, Supply]]:
    return tuple(_supplies(s))


def _supplies(s: Situation) -> Iterator[tuple[int, str, Supply]]:
    yield from written(s)
    for item_id, amount in _potions(s).items():
        yield item_id, KINDS[item_id].name, Supply(keep=amount, buy_to=amount)
    if not no_wing_home(s):
        yield from food.supplies(s)
    ours = {item_id for item_id, _, _ in written(s)}
    for item_id, name, amount in boosts.to_carry(s, budget(s)):
        if item_id not in ours:
            yield item_id, name, Supply(keep=amount, buy_to=amount)
    for item_id, name, amount in catalysts.to_carry(s, budget(s)):
        if item_id not in ours:
            yield item_id, name, Supply(keep=amount, buy_to=amount)
    if flasks := blue_herbs.flasks_to_buy(s):
        bottles = Supply(keep=flasks, buy_to=flasks, max_price=pharmacist.FLASK_ZENY)
        yield pharmacist.FLASK, pharmacist.NAMES[pharmacist.FLASK], bottles
    if (glasses := _glasses(s)) is not None:
        yield magnify.GLASS, magnify.LABEL, glasses
    if (arrow := shafts.belongs(s)) is not None and arrow not in ours:
        # Never a reason to go home, and not bought here: far_arrows fetches thousands. The rest lies in the storage.
        a_trip = round(s.memory.town.pace.of([arrow]) * s.config.town_service.hunt_min * pace.MARGIN)
        light = s.profile.settings.items.light_bag
        least = light.own_arrows if s.memory.town.pace.known else light.own_arrows_first
        yield arrow, s.label("item", arrow), Supply(keep=max(least, a_trip))


def written(s: Situation) -> Iterator[tuple[int, str, Supply]]:
    for ref, supply in s.profile.settings.items.supplies.items():
        item_id = id_of(s.profile.names, "item", ref)
        if item_id is not None and not potions.is_ours(s, item_id) and not _no_use(s, ref, item_id):
            supply = _lighter(s, ref, item_id, supply)
            more = _more_wings(s, supply) if item_id == BUTTERFLY_WING else 0
            if item_id == FLY_WING and (back := s.memory.quest.wings_back) > supply.buy_to:
                supply = supply.model_copy(update={"min": back, "buy_to": back, "keep": back})
            elif item_id == FLY_WING and s.memory.quest.wild:
                # Also while we earn the money for it: here too they would be sold at half price.
                # For a few monsters among many stronger ones: 40 last four minutes (seen live: 61 wings in six).
                many = s.config.job_quests.wild_wings
                wild = {"keep": max(supply.keep, many)}
                if s.memory.quest.in_the_wild:
                    wild |= {"buy_to": max(supply.buy_to, many), "min": max(supply.min, many // 8)}
                supply = supply.model_copy(update=wild)
            elif item_id == FLY_WING and (s.memory.quest.begun is not None or s.memory.quest.saves_for is not None):
                # Seen live: 84 of them sold at half price to earn the money for the next visit to a shadow, and 31
                # after the start of another run, which did not know that the fight had begun.
                supply = supply.model_copy(update={"keep": max(supply.keep, s.config.job_quests.boss_wings)})
            elif item_id == FLY_WING and (more_of_them := _over_their_heads(s)) > supply.buy_to:
                supply = supply.model_copy(update={"buy_to": more_of_them, "keep": max(supply.keep, more_of_them)})
            if more:
                supply = supply.model_copy(update={"buy_to": more, "keep": more})
            supply = _beside_the_potions(s, item_id, _as_long_as_the_bag(s, ref, item_id, supply))
            yield item_id, s.label("item", ref), supply


def _beside_the_potions(s: Situation, item_id: int, supply: Supply) -> Supply:
    """For a foe the least of everything comes first, and only what is left over then is for more wings and syrups.
    Seen live: 135,000 Zeny went into 116 wings, 15 blue syrups and one potion, and the stalker lay dead beside the
    shadow after half a minute."""
    least = {FLY_WING: potions.FOE_LEAST_WINGS, SYRUP: potions.FOE_LEAST_SYRUPS}.get(item_id)
    if s.memory.quest.foe is None or least is None or supply.buy_to <= least:
        return supply
    each = WING_ZENY[FLY_WING] if item_id == FLY_WING else potions.SYRUP_ZENY
    more = max(0, budget(s) - potions.missing_for_the_foe(s)) // 2 // each
    return supply.model_copy(update={"buy_to": min(supply.buy_to, max(least, have(s, item_id)) + more)})


def out_of_wings_for_the_way(s: Situation) -> bool:
    """Seen live: 60 of them took a mastersmith through a third of Juperos; it went back in without one, five times."""
    return have(s, FLY_WING) < _over_their_heads(s) // 3


def _over_their_heads(s: Situation) -> int:
    """How many wings, when the quest leads through a place where all come at us and it is worth more to fly. Seen live:
    a whitesmith with 5 wings walked the heart of Juperos, fought each Dimik on the way, and was four times back home
    without potions. And a lord knight with 47,000 Zeny bought potions for 22,000 and no wing, and died twice."""
    step, quest = progress.due(s), s.quest
    if step is None or quest is None or not step.stock_up or not any(other.fight_back for other in quest.steps):
        return 0
    return min(s.config.job_quests.way_wings, budget(s) // (WAY_PRICE * WING_ZENY[FLY_WING]))


def _more_wings(s: Situation, supply: Supply) -> int:
    """How many in all, when the settings' number is too small. 0: it will do."""
    least = max(supply.buy_to, supply.keep)
    if s.memory.town.far_errand:
        return least + 1
    # One for each far town of the quest, as far as the money goes. Seen live: a hunter with 2,239 Zeny bought one,
    # used it up in Hugel and walked home from Payon.
    held = have(s, BUTTERFLY_WING)
    more = min(s.memory.quest.wings, held + max(0, budget(s) - SPARE_FOR_WINGS) // wing_price(s))
    return more if supply.buy_to and more > least else 0


def _is_preset(s: Situation, ref: str | int) -> bool:
    """A number of the player's own stays as it is."""
    source = s.profile.where("items", "supplies", ref)
    return source is not None and source.file.startswith("presets/")


def _lighter(s: Situation, ref: str | int, item_id: int, supply: Supply) -> Supply:
    """Fewer of what only fills the bag of somebody with little STR. Seen at the owner's: a ranger who can carry 3,230
    set out with half of it, 265 in fly wings and 200 in two kinds of arrows that he never shot, and was home again
    after a few minutes, for there was room for 580 of loot."""
    light = s.profile.settings.items.light_bag
    if not light.enabled or not s.me.max_weight or not _is_preset(s, ref):
        return supply
    most = None
    if item_id == FLY_WING:
        weighs = s.memory.town.weights.get(item_id) or 50
        most = max(light.fly_wings_least, s.me.max_weight * light.fly_wings_pct // 100 // weighs)
    elif item_id in ARROW_KINDS and (pair := shafts.belongs(s)) not in (None, item_id):
        enough = have(s, pair) + s.memory.town.stored.get(pair, 0) >= light.own_arrows
        most = light.other_arrows if enough and map_key(s.me.map) not in GHOSTS else None
    if most is None or most >= max(supply.keep, supply.buy_to):
        return supply
    fewer = {"min": min(supply.min, most // 2), "keep": min(supply.keep, most), "buy_to": min(supply.buy_to, most)}
    return supply.model_copy(update=fewer)


def _as_long_as_the_bag(s: Situation, ref: str | int, item_id: int, supply: Supply) -> Supply:
    """More arrows and fly wings than the presets say when they would be gone before the bag is full. A number of the
    player's own stays as it is."""
    seen, each = s.memory.town.pace, s.memory.town.weights.get(item_id)
    inside = item_id in AMMUNITION and _into_an_instance(s)
    if inside and not each:
        each = LEAST_WEIGHT  # Never had one of them: those for the hunting ground are only bought now.
    if not supply.buy_to or not each or not _is_preset(s, ref):
        return supply
    if item_id not in AMMUNITION and not (item_id == FLY_WING and s.config.teleport_search.use_wings):
        return supply
    wanted = round(seen.of([item_id]) * s.config.town_service.hunt_min * pace.MARGIN)
    if inside:
        wanted = max(wanted, INSTANCE_TIMES * supply.buy_to)
    share = s.profile.settings.items.more_supplies_weight_pct[item_id == FLY_WING]
    most = (s.me.max_weight or 0) * share // 100 // each
    if item_id == FLY_WING:
        most = min(most, max(_fit_beside_the_rest(s, each), (s.me.max_weight or 0) * WINGS_ANYWAY // 100 // each))
    more = max(supply.buy_to, min(wanted, most))
    return supply if more == supply.buy_to else supply.model_copy(update={"buy_to": more, "keep": more})


def _into_an_instance(s: Situation) -> bool:
    """Next comes a private instance with all that has to be fought there. Nobody goes out for more in between."""
    if (step := progress.due(s)) is None or s.quest is None or not step.stock_up or progress.saving(s):
        return False
    return any(other.do == "trial" and other.kind == "tour" for other in s.quest.steps)


def _fit_beside_the_rest(s: Situation, each: int) -> int:
    """How many wings fit in before the bag is too heavy to set out. Seen live: a ranger came home every 16 minutes for
    want of wings, with 37 % in the bag, and set out again with 41 %."""
    if s.me.weight is None or not s.me.max_weight:
        return 0
    others = s.me.weight - have(s, FLY_WING) * each
    return max(0, s.me.max_weight * (s.config.town_service.resume_weight_pct - TO_SPARE) // 100 - others) // each


def _no_use(s: Situation, ref: str | int, item_id: int) -> bool:
    """The arrows of the presets, for somebody who shoots none: they took half the money of a novice on the way to the
    taekwon master. Nor for an archer before it has a bow."""
    if (item_id in ARROWS and s.no_bow) or not s.fires(item_id):
        return True
    if item_id in brews.for_the_shop(s) or (item_id == pharmacist.FLASK and blue_herbs.flasks_to_buy(s)):
        return True
    # Until a route is chosen the settings of everybody are those of an archer. A high novice on the way to the swordmen
    # gave them a quarter of its money.
    shoots = s.config.combat.auto_ammo and (s.me.job_id not in NOVICES or any(b.item_id in BOWS for b in s.frame.bag))
    if item_id not in ARROWS or shoots or s.me.ammo_item_id:
        return False
    source = s.profile.where("items", "supplies", ref)
    return source is not None and source.file.startswith("presets/control/")


def _glasses(s: Situation) -> Supply | None:
    if any(item_id == magnify.GLASS for item_id, _, _ in written(s)):
        return None
    return magnify.supply(s, for_glasses(s))


def _potions(s: Situation) -> dict[int, int]:
    if not s.profile.settings.items.potions.enabled:
        return {}
    town = s.memory.town
    if town.trip is None:
        return potions.bag(s)
    return reckon(s) if town.trip.potions is None else town.trip.potions


@once_a_look(_may_change)
def reckon(s: Situation) -> dict[int, int]:
    """The potions to have, with room for the other things that are to be bought."""
    limit, weight = weight_limit(s), s.me.weight
    if limit is None or weight is None:
        return potions.bag(s)
    others = sum(
        max(0, supply.buy_to - have(s, item_id)) * s.memory.town.weights.get(item_id, 0)
        for item_id, _, supply in written(s)
    )
    room = max(0, limit - weight - _room_for_clothes(s))
    room = max(room - others, room // 2)
    share = most_share(s)
    most = share * (s.me.max_weight or 0) // 100 - weight - _room_for_clothes(s)
    if (step := progress.due(s)) is not None and step.stock_up:
        # Before a long fight, not a hunt: no loot is to come. Seen live: 7 potions with 499,000 Zeny.
        town = s.config.town_service
        share = min(town.resume_weight_pct, town.return_weight_pct - town.least_loot_pct, most_pct(s))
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
    shot = {i: supply for i, _, supply in written(s) if i in ammo(s)}
    # What the skills want of each kind; within one kind the cheapest will do.
    kinds: dict[str | None, int] = {}
    for item_id, supply in shot.items():
        if (price := price_of(s, item_id)) is not None and loaded_with(s, item_id) < supply.min:
            kind, cost = AMMO.get(item_id), price * supply.buy_to
            kinds[kind] = min(cost, kinds.get(kind, cost))
    return min(sum(kinds.values()), budget(s) * ammo_pct(s) // 100)


def ammo_pct(s: Situation) -> int:
    """Of the money, for more ammunition than the least, before the potions."""
    share = s.profile.settings.items.ammo_zeny_pct
    return max(1, share * 2 // 5) if progress.saving(s) else share


def most_share(s: Situation) -> int:
    """More percent than one would like to carry, for what we cannot go without."""
    town = s.config.town_service
    return min(town.return_weight_pct - town.least_loot_pct, most_pct(s) - town.room_for_loot_pct)


def _room_for_clothes(s: Situation) -> int:
    """For what the errand after this one buys. Seen live: a new gunslinger filled up to the limit with 71 potions, no
    coat was light enough after that, and it died three times in ten minutes."""
    care = s.profile.settings.items.gear
    if not (care.enabled and care.zeny_pct and s.config.town_service.gear_shops) or s.me.job_id in NOVICES:
        return 0
    worn = [item.worn_in or 0 for item in s.frame.bag if item.equipped]
    return COAT_WEIGHT * sum(not any(slots & place for slots in worn) for place in CLOTHES)


def have(s: Situation, item_id: int) -> int:
    """In the bag, with the arrows in quivers and what a novice was given of the same. In the field also what our loot
    makes of it: in town it is made before anything is bought."""
    free = {BUTTERFLY_WING: FREE_BUTTERFLY_WING, FLY_WING: FREE_FLY_WING}.get(item_id)
    given = count(s.frame.bag, free) if free is not None else 0
    made = arrow_plan(s).makes.get(item_id, 0) if item_id in ARROW_KINDS and in_field_crafts(s) else 0
    return count(s.frame.bag, item_id) + quivers.held(s, item_id) + given + made


@once_a_look(_may_change)
def arrow_plan(s: Situation) -> arrows.Plan:
    """What of the loot becomes arrows."""
    wanted = {item_id: supply.buy_to for item_id, _, supply in written(s) if supply.buy_to}
    return arrows.plan(s, wanted, PRECIOUS)


def crafts(s: Situation) -> bool:
    """Whether arrows can be made now, and there is something to make them of."""
    known = arrows.skill(s) if arrows.is_on(s) else None
    if known is None or s.now < s.memory.town.bench.off_ms or (s.me.sp or 0) < (known.sp_cost or 0):
        return False
    # As heavy as when nothing comes back by itself any more, this skill is refused (skill_db.yml Recover_Weight_Rate).
    return not s.no_regen and bool(arrow_plan(s).now)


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


# Why the settings sell now what they would store with more in the purse.
FOR_THE_MONEY = "身上的錢不夠，這趟先賣掉"
# The free wings of the academy.
GIVEN = frozenset({FREE_BUTTERFLY_WING, FREE_FLY_WING})


def in_use(s: Situation) -> set[int]:
    """Named by a rule of the settings: never put away or sold, however many there are."""
    return set(_uses(s))


def _uses(s: Situation) -> dict[int, str]:
    """The same, and what for."""
    config = s.config
    refs = [
        *(rule.item for rule in config.recovery_items),
        *shafts.refs(s),
        *(ref for rule in config.equip_rules for ref in (rule.right_hand, rule.left_hand) if ref is not None),
    ]
    found = {item_id for ref in refs if (item_id := id_of(s.profile.names, "item", ref)) is not None}
    found -= brews.for_the_shop(s) | brews.kept(s)
    # Herbs that are gathered are not drunk, and 70 of them in the bag would only be weight.
    found -= {item_id for item_id in found if stock.is_wanted(s, item_id) and potions.saved(s, item_id)}
    if config.town_service.save_map is not None:
        found.add(BUTTERFLY_WING)
    if s.me.ammo_item_id:
        found.add(s.me.ammo_item_id)
    given = {item_id for item_id in ACADEMY_GEAR if not is_outworn(s, item_id)} | GIVEN
    return (
        dict.fromkeys(given, "學院給的，留在身上")
        | dict.fromkeys(found, "設定裡會用到")
        | dict.fromkeys(progress.keeps(s), "任務要用")
    )


def is_outworn(s: Situation, item_id: int) -> bool:
    """The clothes of the academy, once we are no novice. No storage takes them, and they cannot be dropped. Seen live:
    a knight with 1,300,000 Zeny stood before the storage with four of them, for the valkyrie wants empty hands."""
    line, gear = LINE_OF.get(s.me.job_id or 0), GEAR.get(item_id)
    if item_id not in ACADEMY_GEAR or item_id not in UNSTORABLE or gear is None or line is None:
        return False
    return not can_wear(gear, line)


def goes_for_nothing(s: Situation, item_id: int) -> bool:
    """What is to be sold although no shop pays for it: there is no other way to be rid of it."""
    return item_id in EDEN_GEAR or is_outworn(s, item_id)


@dataclass(slots=True)
class Verdict:
    """What becomes of one thing in the bag on a trip, and why. What is neither sold nor stored (storing.verdicts)
    stays."""

    item: BagItem
    # So many of it are more than what is to be carried.
    spare: int
    why: str
    sell: int = 0
    store: int = 0


def to_be_sold(s: Situation, rules: Mapping[int, Supply]) -> list[Verdict]:
    """All of the bag, with what is for sale."""
    found, trip = [Verdict(*stays) for stays in _looked_through(s, rules)], s.memory.town.trip
    if (why := _sells_nothing(s)) is not None:
        for one in found:
            one.why = why if one.spare > 0 else one.why
        return found
    refused, unsold = s.memory.town.refused(ActionKind.SHOP_SELL), s.memory.town.unsold
    later, left = arrow_plan(s).later, dict[int, int]()
    for one in found:
        item, amount = one.item, one.spare
        if amount <= 0:
            continue
        sold, one.why = _is_for_sale(s, item)
        if not sold:
            continue
        if (more := too_many(s, item)) is not None:
            # Of what is kept up to a number only the rest is sold.
            amount = min(amount, left.setdefault(item.item_id, more))
            left[item.item_id] -= amount
            one.why = one.why if amount else _to_the_storage(group_of(item.item_id) or "")
        # The rest of the stack still goes.
        ore = for_the_smith(s, item)
        amount -= later.get(item.item_id, 0) + ore
        if item.item_id in refused:
            one.why = f"這趟被拒絕：{refused[item.item_id]}"
        elif item.fingerprint in unsold:
            one.why = "商店不收"
        elif amount > 0:
            one.sell = amount
        elif ore:
            one.why = why_with_us(item.item_id)
        elif later.get(item.item_id):
            one.why = "要拿來做箭"
    if any(one.sell for one in found) or trip is None or not stranded(s):
        return found
    if s.config.town_service.auto_storage and "storage" not in trip.done and fee_is_worth_it(s):
        # First what lies in the storage.
        return found
    pawned = {move.item.index: move.amount for move in _pawned(s)}
    for one in found:
        if one.item.item_id not in refused and one.item.fingerprint not in unsold:
            one.sell = pawned.get(one.item.index, 0)
            one.why = "沒有錢買彈藥，先賣一半" if one.sell else one.why
    return found


def _sells_nothing(s: Situation) -> str | None:
    town, trip = s.config.town_service, s.memory.town.trip
    if not sells(s):
        on = town.auto_sell_whitelist and town.shop_npc
        return "設定裡沒有要賣的東西" if on else "沒有開自動賣東西"
    return "先鑑定裝備，再賣東西" if trip is not None and trip.looks.buying else None


def _looked_through(s: Situation, rules: Mapping[int, Supply]) -> Iterator[tuple[BagItem, int, str]]:
    """All of the bag: how many of each thing are more than what is to be carried, and why the others stay."""
    needed, zeny = dict.fromkeys(quivers.in_use(s), "補給用的箭筒") | _uses(s), for_glasses(s)
    if rules.keys() & KINDS.keys():
        # With better ones chosen the rest is only weight. Seen live: a priest of 7,000 HP carried 161 red herbs and 290
        # novice potions, more than all its loot, for a rule of its script names them.
        needed = {i: why for i, why in needed.items() if i not in KINDS or not potions.is_ours(s, i)}
    left = {item_id: count(s.frame.bag, item_id) - carried(supply) for item_id, supply in rules.items()}
    for item in sorted(s.frame.bag, key=lambda i: i.index):
        if (why := _why_untouched(s, item, zeny)) is not None:
            yield item, 0, why
            continue
        why = needed.get(item.item_id, "")
        if (supply := rules.get(item.item_id)) is not None:
            amount = min(item.amount, max(0, left[item.item_id]))
            left[item.item_id] -= amount
            why = f"補給，要帶 {carried(supply):,} 個" if carried(supply) else "設定為留在身上"
        elif item.item_id == FLY_WING and s.config.teleport_search.use_wings:
            # The settings buy none while we save up, and those that we have find us the next monster sooner. Seen live:
            # a merchant sold 14 just bought and looked for one for 99 seconds.
            stay = s.config.teleport_search.unsold_wings
            amount, why = max(0, item.amount - stay), f"找怪用，留 {stay} 個"
        else:
            amount = 0 if why else item.amount
        # What becomes arrows here, and what a quest for a skill will ask for.
        arrows_now, lesson = arrow_plan(s).now.get(item.item_id, 0), untaught.reserve(s).get(item.item_id, 0)
        brew = brews.plan(s).uses.get(item.item_id, 0)
        if arrows_now + lesson + brew >= item.amount and amount:
            why = "要拿來做箭" if arrows_now else "技能任務要用" if lesson else "等一下要做藥水"
        yield item, max(0, min(amount, item.amount - arrows_now - lesson - brew)), why


def _why_untouched(s: Situation, item: BagItem, zeny: int) -> str | None:
    """Whatever the settings say about such a thing, now is not the time."""
    if item.equipped:
        return "正在用"
    if item.favorite:
        return "你鎖定的東西"
    # Broken gear is to be repaired and then worn again. After a restart nothing tells that it was worn.
    if item.damaged:
        return "壞了，等修理"
    if item.index in s.memory.town.broken:
        return "修好了，要穿回去"
    if item.amount <= 0:
        return "沒有了"
    if magnify.on(s) and item.item_id in magnify.GLASSES:
        return "鑑定裝備用"
    if magnify.waits(s, item, zeny):
        return "先鑑定，再決定要不要留"
    if item.category != "equipment":
        return None
    if outfit.goes_on(s, item):
        return outfit.why_kept(s, item) or "比身上的好，要換上"
    if outfit.is_gift(s, item):
        return "轉職任務送的，留著戴"
    if _is_for_the_smith(s, item):
        return "等一下要精煉，或精煉爆掉時替補"
    return "手上沒有武器，留著用" if weapons.is_the_one(s, item) else None


def for_the_smith(s: Situation, item: BagItem) -> int:
    """How much of a stack of ore, cards or herbs this trip uses. The gear for him is not spare to begin with."""
    trip = s.memory.town.trip
    if trip is None or trip.for_the_smith is None or item.category == "equipment":
        return 0
    return trip.for_the_smith.get(item.item_id, 0)


def why_with_us(item_id: int) -> str:
    return "等一下要換成藥水" if item_id in pharmacist.NAMES else "等一下精煉或插卡要用"


def _is_for_the_smith(s: Situation, item: BagItem) -> bool:
    """Gear that this trip needs at the smith's (forge.py). Of several that are alike the best."""
    trip = s.memory.town.trip
    most = 0 if trip is None or trip.for_the_smith is None else trip.for_the_smith.get(item.item_id, 0)
    alike = [other for other in s.frame.bag if other.item_id == item.item_id]
    alike.sort(key=lambda other: (not other.equipped, -(other.refine or 0), other.index))
    return any(other.index == item.index for other in alike[:most])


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
    jewel = item.item_id in JEWELS and players_word(s, item.item_id) not in ("store", "keep")
    if item.item_id in PRECIOUS and not (jewel and (progress.saving(s) or limit)):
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
    """None: the settings give it away, and all that matters about it is known."""
    sold, why = _is_for_sale(s, item)
    return None if sold else why


def _is_for_sale(s: Situation, item: BagItem) -> tuple[bool, str]:
    """Whether it is for sale, and why or why not. Only plain things are."""
    items, names = s.profile.settings.items, s.profile.names
    gear, why = item.category == "equipment", "設定為可以賣"
    if is_outworn(s, item.item_id):
        return _if_plain(item, "已經不能穿了")
    if gear and item.item_id in EDEN_GEAR:
        if job_tree.may_be_reborn(s.me.job_id):
            return False, "轉生以後還要從頭穿一次，留在身上"
        if not items.gear.sell_eden_gear:
            return False, "設定寫了伊甸園的裝備留著（sell_eden_gear）"
    if brews.may_be_sold(s, item):
        return _if_plain(replace(item, cards=()) if brews.is_signed(item) else item, "喝糖漿比較划算，做好的藥水賣掉")
    if item.item_id in brews.kept(s):
        return False, "要拿來做藥水，不賣"
    if (claim := _claim_on(s, item)) is not None:
        # Also when a list names it: the ones that come with the program do, and nothing is lost by storing it.
        return False, f"{claim}，不賣"
    if _is_named(s, item.item_id):
        return _if_plain(item, why)
    if item.item_id in STORY_GEAR:
        return False, "劇情任務送的，只給一次，不賣"
    if gear and items.equipment != "sell" and (word_for(s, item.item_id) or ("",))[0] != "sell":
        return False, "沒穿的裝備設定為不賣"
    if gear and outfit.is_gift(s, item):
        return False, "轉職任務送的，留著戴"
    if gear and bows.is_better(s, item):
        return False, "比手上的弓好，不賣"
    if gear and weapons.is_the_one(s, item):
        return False, "手上沒有武器，留著用"
    if gear and (kept := outfit.why_kept(s, item)) is not None:
        return False, kept
    word, group = word_for(s, item.item_id) or ("", "")
    if word and word != "sell":
        if _is_too_many(s, item):
            why = f"「{group}」留夠了，多的賣掉"
        elif not gear and _sold_for_the_money(s, item):
            why = FOR_THE_MONEY
        else:
            return False, f"屬於「{group}」，留在身上" if word == "keep" else _to_the_storage(group)
    if not (gear or word or items.sell_others or food.is_loot(s, item)):
        if not _sold_for_the_money(s, item):
            return False, "不在可賣清單"
        why = FOR_THE_MONEY
    if potions.is_ours(s, item.item_id):
        return False, "補血藥水留著喝"
    if item.item_id in QUIVERS:
        return False, "箭筒存倉庫，不賣"
    # A name that could not be looked up may be this very thing.
    surplus = item.item_id == FLY_WING and _sold_for_the_money(s, item)
    kinds = [*items.supplies, *(() if word else items.pickup.priority_items)]
    if not surplus and is_any(names, "item", kinds, item.item_id) is not False:
        return False, "補給和優先撿的東西，沒有寫要賣（sell）就不賣"
    return _if_plain(item, why)


def _claim_on(s: Situation, item: BagItem) -> Who | None:
    """The first that speaks against selling any of it. What the quest of the moment wants stays in the bag anyway
    (``_uses``)."""
    for claim in claims.of(s, now=False).on(item.item_id):
        given = claims.given_away(s, item.item_id) if claim.who in (Who.JOB, Who.SKILL) else 0
        if not given or not _is_more_than(s, item, given):
            return claim.who
    return None


def _to_the_storage(group: str) -> str:
    return f"屬於「{group}」，存倉庫"


def _if_plain(item: BagItem, why: str) -> tuple[bool, str]:
    return (True, why) if (special := _not_plain(item)) is None else (False, special)


def _is_named(s: Situation, item_id: int) -> bool:
    if is_any(s.profile.names, "item", s.profile.settings.items.sell_whitelist, item_id) is True:
        return True
    trip = s.memory.town.trip if s.memory else None
    return trip is not None and item_id in trip.sells and all(item_id != wanted for wanted, _, _ in supplies(s))


def _is_too_many(s: Situation, item: BagItem) -> bool:
    """For a thing in the bag, and for one in the storage."""
    most = enough(s, item.item_id)
    return most is not None and _is_more_than(s, item, most)


def _is_more_than(s: Situation, item: BagItem, most: int) -> bool:
    return s.memory.town.stored.get(item.item_id, 0) > most or bool(beyond(s, item.item_id, most))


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
    if gear and item.fits_in == 0:
        # What a pet wears is gear as well, and the game sells none of it.
        return "寵物的裝備，不賣"
    if item.refine or item.options or item.bound or item.grade or item.rented or any(item.cards or ()):
        return "有精煉、插卡、附加能力、綁定或租用，不賣"
    return None


def sells(s: Situation) -> bool:
    town = s.config.town_service
    return town.auto_sell_whitelist and bool(town.shop_npc) and s.profile.settings.items.sells


def to_sell(s: Situation) -> list[Move]:
    rules = {item_id: supply for item_id, _, supply in supplies(s)}
    return [Move(one.item, one.sell, name_of(s, one.item)) for one in to_be_sold(s, rules) if one.sell]


def sale_pays(s: Situation) -> bool:
    """Something to sell that a shop gives Zeny for. Seen live: two new swordmen walked from their guild in Izlude to
    the shop of Prontera with the outgrown gear of the academy only, 90 and 210 seconds, and got 0 Zeny for it. It
    goes along with the next sale."""
    return any(move.item.item_id not in ACADEMY_GEAR | EDEN_GEAR for move in to_sell(s))


def too_many(s: Situation, item: BagItem) -> int | None:
    """None: no number is set, or it is sold for another reason."""
    if brews.may_be_sold(s, item):
        return brews.how_many_are_sold(s, item)
    if _is_named(s, item.item_id) or (item.category != "equipment" and _sold_for_the_money(s, item)):
        # But never what a quest will ask for.
        asked = claims.given_away(s, item.item_id)
        return beyond(s, item.item_id, asked) if asked else None
    return beyond(s, item.item_id)


def stranded(s: Situation) -> bool:
    """A run that is to go on cannot strike a blow, and has not the money for what is missing. Not when it is the
    player's limit that is in the way: more Zeny would not help."""
    if not setbacks.goes_on(s) or s.me.zeny is None:
        return False
    zeny, most = s.me.zeny - s.config.town_service.min_zeny_reserve, money.limit(s)
    if s.me.weapon_broken:
        # All that is broken is repaired at once.
        price = s.config.town_service.repair_zeny * max(1, damaged(s.frame))
        return zeny < price and (most is None or most >= price)
    if (s.me.weight or 0) * 100 >= OVERWEIGHT_PCT * (s.me.max_weight or s.me.weight or 1):
        # Too heavy to strike a blow, and the storage wants its fee. What is sold for it makes the bag lighter too.
        uses = s.config.town_service.auto_storage and s.config.town_service.storage_npc
        return bool(uses) and zeny < FEE_ZENY and (most is None or most >= FEE_ZENY)
    if most is not None and most <= 0:
        return False
    return zeny < for_the_first_shots(s)


def for_the_first_shots(s: Situation) -> int:
    """What the least of the cheapest ammunition costs. 0: there is some, or the settings do not say what to buy."""
    if not combat.out_of_ammo(s):
        return 0
    known = [dict(goods) for goods in s.config.town_service.goods.values()] + [s.memory.town.prices]
    wanted = [(item_id, supply) for item_id, _, supply in written(s) if item_id in ammo(s)]
    costs = [goods[i] * max(1, supply.min) for goods in known for i, supply in wanted if goods.get(i)]
    return min(costs, default=FEW_ZENY) if wanted else 0


def out_of_reach(s: Situation, about: str) -> bool:
    """A wing that we have no money for: the way home for it is on foot, and nothing comes of it."""
    price = next((p for wing, p in WING_ZENY.items() if str(wing) == about), None)
    return price is not None and budget(s) < s.memory.town.prices.get(int(about), price)


def for_wings(s: Situation, money: int) -> int:
    return money * s.profile.settings.items.wings_zeny_pct // 100


def saves_for_the_wing(s: Situation) -> bool:
    """All that is missing for the first job. Seen live: with 887 of the 1,000 Zeny ten green potions were bought."""
    return guild_is_far(s) and no_wing_home(s)


def pays_for_the_wing(s: Situation) -> bool:
    return worth(s) >= wing_price(s)


def wing_price(s: Situation) -> int:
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
    return budget(s) + loot_zeny(s)


def loot_zeny(s: Situation) -> int:
    """Also what rides in the pushcart. Seen live: an alchemist to be, with the 130,000 Zeny for the quest long together
    in the cart, went on for half an hour among the zombies to earn them."""
    things = [(move.item.item_id, move.amount) for move in to_sell(s)]
    things += [(item.item_id, item.amount) for item in in_the_cart(s)]
    return sum(PAYS.get(item_id, THING_ZENY) * amount for item_id, amount in things)


def in_the_cart(s: Situation) -> list[BagItem]:
    """What the shop is to have of it (behavior.town.barrow carries it there)."""
    if not s.profile.settings.items.cart.enabled or s.frame.has_cart is not True or not sells(s):
        return []
    kept = in_use(s) | {item_id for item_id, _, _ in supplies(s)}
    refused = s.memory.town.refused(ActionKind.SHOP_SELL)
    return [
        item
        for item in sorted(s.frame.cart or (), key=lambda i: i.index)
        if item.amount > 0
        and item.item_id not in kept
        and item.item_id not in refused
        and item.fingerprint not in s.memory.town.unsold
        and why_not_sold(s, item) is None
    ]


def no_wing_home(s: Situation) -> bool:
    """No butterfly wing, no money for one, and the plan would buy it."""
    return lacks_the_wing(s) and out_of_reach(s, str(BUTTERFLY_WING))


def lacks_the_wing(s: Situation) -> bool:
    wanted = any(item_id == BUTTERFLY_WING and supply.buy_to for item_id, _, supply in written(s))
    return wanted and not wings_home(s.frame.bag)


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
    return max(0, budget(s) - wing_price(s)) if guild_is_far(s) and lacks_the_wing(s) else budget(s)


def ammo(s: Situation) -> set[int]:
    found = (id_of(s.profile.names, "item", ref) for ref in shafts.refs(s))
    return {item_id for item_id in found if item_id is not None}


def loaded_with(s: Situation, item_id: int) -> int:
    """How many there are of it, and of what does as well. A shuriken is no kunai: another skill throws it. Seen live:
    a kagerou without a kunai and with 508 shuriken had 9,699 Zeny and bought none, and hunted on at a ninth of the
    damage."""
    kind = AMMO.get(item_id)
    return sum(have(s, other) for other in {item_id, *ammo(s)} if AMMO.get(other) == kind)


def is_low_on_ammo(s: Situation) -> bool:
    """Less than half of what is bought for a hunt: too little for a long fight that nobody can leave and come back to.
    Seen live: a ranger went into Sara's memories without an arrow of the kinds it shoots, flew home from the first
    guard, and nobody is let in again on the same day."""
    shot = ammo(s)
    return any(
        item_id in shot and loaded_with(s, item_id) < supply.buy_to // 2 and pays_for(s, item_id, supply.min)
        for item_id, _, supply in written(s)
    )


def price_of(s: Situation, item_id: int) -> int | None:
    """In the cheapest shop of the plan."""
    return min((sold[item_id] for sold in s.config.town_service.goods.values() if item_id in sold), default=None)


def pays_for(s: Situation, item_id: int, amount: int) -> bool:
    """The part of the money, with that for the loot, that is for ammunition."""
    price = price_of(s, item_id)
    return price is None or worth(s) * ammo_pct(s) // 100 >= price * amount


def is_out_of_the_best(s: Situation) -> bool:
    """What the strongest skill throws is gone and too dear, and only that of a weaker one is left. Seen live: an oboro
    of Base 126 with 10,266 Zeny and shuriken instead of kunai needed a minute for each fox, and died of the third."""
    listed = [id_of(s.profile.names, "item", ref) for ref in s.config.combat.auto_ammo]
    kinds = [AMMO.get(item_id) for item_id in listed if item_id is not None]
    if len({*kinds}) < 2:
        return False
    least = next((supply.min for item_id, _, supply in written(s) if item_id == listed[0]), 0)
    first = listed[0]
    return first is not None and loaded_with(s, first) < least and not pays_for(s, first, least)


def _pawned(s: Situation) -> Iterator[Move]:
    """Half of the potions and wings we carry. They were bought for a hunt that cannot go on without ammunition."""
    bought = {item_id for item_id, _, _ in written(s)} - ammo(s)
    done = s.memory.town.trip.pawned if s.memory.town.trip else set()
    for item in sorted(s.frame.bag, key=lambda i: i.index):
        ours = item.item_id not in done and (item.item_id in bought or potions.is_ours(s, item.item_id))
        plain = not (item.equipped or item.favorite or item.damaged) and item.category in ("healing", "usable")
        if ours and plain and item.amount > 0 and _not_plain(item) is None:
            yield Move(item, -(-item.amount // 2), name_of(s, item))


def to_buy(s: Situation) -> list[tuple[int, int, str, Supply]]:
    trip = s.memory.town.trip
    if trip is not None and trip.looks.buying:
        many = magnify.order(s, for_glasses(s))
        return [(magnify.GLASS, many, magnify.LABEL, Supply(buy_to=many))] if many else []
    # What was bought a moment ago and is being drunk is no reason to open the shop again for every single one. Nor is
    # what we use on the way out: seen live, back from the ice cave to Prontera for the one fly wing used in it.
    bought = trip.bought if trip is not None else ()
    # Seen live: a windhawk at 25 % HP drank its last two red potions on the way to the dealer in syrups, turned round
    # for two more and drank those: 146 times, for four and a half minutes.
    had = {i for i in trip.had if potions.is_ours(s, i)} if trip is not None else set()
    under_way = trip is not None and trip.now == "back"
    # Those for the search get a share of the money, once: a quarter of what is left, again and again, is all of it.
    done = {FLY_WING} & set(bought) if s.config.teleport_search.use_wings else set()
    # Seen live: a new archer sold potions for its first arrows, and at the same counter bought them back.
    only_ammo = 0 < budget(s) <= for_the_first_shots(s)
    if count(s.frame.bag, FREE_FLY_WING) >= s.config.teleport_search.unsold_wings:
        # Seen live: 1,344 of a merchant's 6,042 Zeny for seven more, with 41 of the academy's in the bag.
        done.add(FLY_WING)
    saving = no_wing_home(s)
    return [
        (item_id, supply.buy_to - there, label, supply)
        for item_id, label, supply in supplies(s)
        if (there := have(s, item_id) + quivers.to_come(s, item_id) + arrows.instead(s, item_id)) < supply.buy_to
        and item_id not in done
        and item_id not in had
        and not (only_ammo and item_id not in ammo(s))
        and not ((under_way or item_id in bought) and there * 2 >= supply.buy_to)
        # A share of the money too, and once: an archer with 639 Zeny gave a fifth of the rest twelve times, down to 46.
        and not (item_id in bought and item_id in AMMUNITION and there >= supply.min)
        and not (saving and _can_wait(s, item_id, supply))
    ]


def _can_wait(s: Situation, item_id: int, supply: Supply) -> bool:
    """Only good to have. Seen live: at Job 10 a swordman gave 320 of his 343 Zeny for eight green potions, and had
    no wing home for the next two maps."""
    needed = supply.min > 0 or item_id in WING_ZENY or item_id in ammo(s) or item_id in progress.materials(s)
    return not needed and not potions.is_ours(s, item_id)


def most_pct(s: Situation) -> int:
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
        min(most_pct(s), town.resume_weight_pct, town.return_weight_pct - town.room_for_loot_pct)
        * s.me.max_weight
        // 100
    )


def budget(s: Situation, what: For = For.TRIP) -> int:
    """How much may be spent on it now: the one way in for all that costs Zeny."""
    return money.left(s, what, progress.set_aside(s) if what in money.FOR_A_TRIP else 0)
