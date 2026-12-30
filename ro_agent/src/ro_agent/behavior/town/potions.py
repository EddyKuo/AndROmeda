"""HP potions that the settings leave to us (``items.potions``): how many of which to have when setting out."""

from __future__ import annotations

import math
from collections.abc import Mapping

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import HIT_MEMORY_MS
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import brews, food, pace
from ro_agent.behavior.town.drinker import drinker as drinker
from ro_agent.behavior.town.drinker import prices as prices
from ro_agent.behavior.town.state import count
from ro_agent.rules.bag import FLY_WING, NO_REGEN_PCT, WING_ZENY
from ro_agent.rules.boost_table import SYRUP
from ro_agent.rules.potions import FOUND, KINDS, Drinker, choose, is_feeble
from ro_agent.rules.worth_table import PAYS

RECOVERY = 4  # SM_RECOVERY, 快速回復
# While a quest counts the minutes: seen live, a trip took two and a half of the ten that a wanderer has for fifty.
LEFT_IN_A_HURRY = 0.5
# The same before a trial, where nobody can go for more. Seen live: 8 times the HP were drunk within 83 of 310 seconds,
# and the knight died. Or this share of what there was money for the last time.
TRIAL_SHARE = 0.8
# For a foe of some 200,000 HP. Seen live with every SP going into Backstab: a stalker drinks 10 white syrups and 9 blue
# ones in the two minutes, a rogue 22 and 5 for little more than half of it, so 20 times the HP; the rest is for the way
# there and a second try (``job_quests.boss_potions``). To go there with less than ``boss_ready_pct`` of it
# is no use.
# The same once it has been struck: it costs two or three potions a visit, and the damage stays. Seen live: a stalker
# with 43 white syrups and a shadow at 80 % was sent to earn the money for five more.
AGAIN, AGAIN_SYRUPS = 0.3, 3
# With little left of it, so many times more than its share. Five minutes after the last player has gone the map is
# emptied, and it stands there whole again. Seen live: a stalker left one with 10 % and went to earn 52,000 Zeny.
SPARE, ITS_DAMAGE_STAYS_MS = 1.5, 240_000
# It is found by flying, with about 17 wings each time.
FOE_LEAST_WINGS = 60
FOE_LEAST_SYRUPS, SYRUP_ZENY = 6, 7_000
LONG_FIGHT = 40.0
# So many times the whole HP go into the 310 seconds of the Rune Knights' first trial. Measured: a knight with armour
# of 55 and a sword of 160 drank 22 times his HP in 248 seconds, and died when nothing was left.
WON = 27.0
# So many times the whole HP for a hunt by wing among stronger monsters (``fly`` of a place), and with less than the
# second we do not set out. There only such potions count as heal this share of the whole HP at once: seen live, 40 of
# 100 to 250 HP were drunk within 15 seconds by a wizard with 6,400, and he died with a hand full of them.
WILD, WILD_LEAST, QUICK = 12.0, 6.0, 0.1
# Whoever cannot pay so many of those buys what the purse gives.
A_FEW = 5
# What a hunt brings, by its category.
LOOT = ("material", "equipment", "card")
# Above a share of HP (``cheap_first_above_pct``) a potion waits for one whose HP cost this much less, if that heals as
# much more as we lose between two of them. Seen live: 32 syrups an hour at half of the HP, where 100 HP were lost now
# and then.
CHEAPER, CHEAP_MARGIN, CHEAP_EACH_MS = 1.5, 1.5, 800


def is_ours(s: Situation, item_id: int) -> bool:
    known = s.profile.settings.items.potions.enabled and item_id in KINDS
    return known and not saved(s, item_id) and item_id not in brews.for_the_shop(s)


def saved(s: Situation, item_id: int) -> bool:
    """A quest will ask for these herbs, or an alchemist makes potions of them, and no shop has them. In town also the
    potions that are for sale: making them takes SP, and the rule for that would drink the blue ones."""
    if item_id in brews.kept(s) or (s.memory.town.trip is not None and item_id in brews.for_the_shop(s)):
        return True
    # Seen live: of the six fruits of Yggdrasil that a story gives one by one, one was eaten on the way to the patient,
    # and five are too few.
    if item_id in progress.handed_over(s):
        return True
    if item_id not in FOUND:
        return False
    if item_id in progress.keeps(s):
        return True
    # More than the quest will ask for: the rest is drunk like all others.
    asked, there = (
        progress.many_later(s).get(item_id),
        s.memory.town.stored.get(item_id, 0) + count(s.frame.bag, item_id),
    )
    return item_id in progress.needed_later(s) and (asked is None or there <= asked)


def bag(s: Situation) -> dict[int, int]:
    """What no shop has does not count once it no longer keeps up with what hits us: 300 novice potions hold a lot."""
    left_out = brews.for_the_shop(s)
    have = {i: n for i in KINDS if i not in left_out and (n := count(s.frame.bag, i)) and not saved(s, i)}
    if (who := drinker(s)) is None:
        return have
    return {i: n for i, n in have.items() if i not in FOUND or not is_feeble(who, i)}


def cheaper_will_do(s: Situation, item_id: int) -> int | None:
    """What is in the bag as well, heals for much less money, and faster than we are hurt now. Not when HP are really
    low, and not in a fight that counts."""
    who, hp = drinker(s), s.me.hp
    above = s.profile.settings.items.potions.cheap_first_above_pct
    if who is None or hp is None or item_id not in KINDS or item_id in FOUND or hp * 100 < above * who.max_hp:
        return None
    if s.memory.quest.foe is not None or s.config.encounter is not None or _long_fight(s):
        return None
    lost = sum(amount for _, amount in s.memory.hits) * CHEAP_EACH_MS / HIT_MEMORY_MS

    asked = prices(s)

    def zeny(i: int) -> float:
        return (asked.get(i) or 2 * PAYS.get(i, 0)) / who.gets(i)

    others = [i for i in KINDS if i != item_id and KINDS[i].level <= who.level and count(s.frame.bag, i)]
    fit = [i for i in others if zeny(i) * CHEAPER <= zeny(item_id) and who.gets(i) >= CHEAP_MARGIN * lost]
    return max(fit, key=who.gets, default=None)


def in_cart(s: Situation) -> dict[int, int]:
    """More of them, two steps from the bag (behavior.cart)."""
    if not s.profile.settings.items.cart.enabled or not s.frame.has_cart:
        return {}
    return {item_id: n for item_id in KINDS if (n := count(s.frame.cart or (), item_id))}


def pace_of(s: Situation) -> float | None:
    """HP out of potions in a minute of hunting; None: not measured yet."""
    who = drinker(s)
    return None if who is None else s.memory.town.pace.healing({i: who.gets(i) for i in KINDS})


def enough(s: Situation, who: Drinker) -> float:
    """HP to set out with: for as long as we mean to stay. A rise of the pace shows on the next trip."""
    if s.memory.quest.foe is not None:
        return s.config.job_quests.boss_potions * who.max_hp
    if _long_fight(s):
        # Before a fight that the quest calls a long one (``stock_up``) the pace of the hunt says nothing. Seen live: an
        # assassin set out with 50 syrups; two dogs of the mansion took half of them, the priest the rest in 50 s.
        return LONG_FIGHT * who.max_hp
    if s.memory.quest.in_the_wild:
        return WILD * who.max_hp
    rule = s.profile.settings.items.potions
    if (each := pace_of(s)) is None:
        return rule.first_trip_hp_times * who.max_hp
    wanted = each * s.config.town_service.hunt_min * pace.MARGIN + rule.spare_hp_times * who.max_hp
    least, most = rule.carry_hp_times
    return min(max(wanted, least * who.max_hp), most * who.max_hp)


def _food(s: Situation, wanted: float) -> float:
    """HP in what was found, as far as it stands for potions. Not in a long fight: there it is too weak."""
    quest = s.memory.quest
    return 0.0 if quest.foe is not None or quest.in_the_wild or _long_fight(s) else food.holds(s, wanted)


def _long_fight(s: Situation) -> bool:
    """Not yet while we hunt for the money for it."""
    return (step := progress.due(s)) is not None and step.stock_up and not progress.saving(s)


def _share(s: Situation, have: Mapping[int, int]) -> int:
    """Weight for potions: the player's limit, or less, so that they are gone when loot has filled the bag."""
    if _long_fight(s):
        # No loot is to come, so only the limit for setting out counts (goods.reckon). Seen live: a lord knight with
        # 142,000 Zeny and half a bag of room went into a trial of 310 seconds with 55 syrups, and died after 248.
        return s.me.max_weight or 0
    most = (s.me.max_weight or 0) * s.profile.settings.items.potions.weight_pct // 100
    if s.memory.quest.in_the_wild:
        return most
    seen = s.memory.town.pace
    gain = seen.loot()
    if gain is None or s.me.weight is None:
        # Nobody knows how many it takes. Seen live: 35 percent of the bag for potions on the first trip, and 60 of 100
        # came home again.
        first = (s.me.max_weight or 0) * s.profile.settings.items.potions.first_trip_pct // 100
        return min(most, first) if s.memory.quest.foe is None else most
    # What was drunk lately tells how heavy a minute is.
    weight = seen.healing({i: kind.weight for i, kind in KINDS.items()}) or 0.0
    if not weight + gain:
        return most
    # The loot is gone before we set out. Seen live: with a full bag there was no room for potions, all 63 went
    # into the storage, and 58 of the same were bought a minute later, on every trip.
    loot = sum(i.amount * (i.unit_weight or 0) for i in s.frame.bag if not i.equipped and i.category in LOOT)
    others = max(0, s.me.weight - sum(KINDS[i].weight * amount for i, amount in have.items()) - loot)
    room = (NO_REGEN_PCT - 1) * (s.me.max_weight or 0) // 100 - others
    # Loot can be left lying. Less on the easy ground where we earn the price of the next job: seen live, a priest drank
    # one potion in a quarter of an hour there, carried 9,700 of them by weight, and went home every four minutes.
    usual, saving = s.profile.settings.items.potions.room_pct
    least = (saving if progress.saving(s) else usual) / 100
    return min(most, round(max(0, room) * max(least, weight / (weight + gain))))


def pick(s: Situation, *, room: int, zeny: int) -> dict[int, int]:
    """Item id to how many to have in the bag. ``zeny``: all that may be spent."""
    have, who = bag(s), drinker(s)
    auto = s.profile.settings.items.potions
    if who is None or not s.me.max_weight:
        return have
    asked, wild = prices(s), s.memory.quest.in_the_wild
    if wild:
        quick = _quick(who, asked)
        if any(KINDS[i].level <= who.level and price * A_FEW <= zeny for i, price in quick.items()):
            # The weak ones wait in the storage: they are heavy, and would pass for something.
            asked, have = quick, _quick(who, have)
    share = _share(s, have)
    # More than their share leaves no room for arrows and loot: the rest goes into the storage, the weak ones first.
    for i in sorted(have, key=lambda i: who.gets(i) / KINDS[i].weight, reverse=True):
        have[i] = min(have[i], share // KINDS[i].weight)
        share -= have[i] * KINDS[i].weight
    room = min(room, share)
    foe = s.memory.quest.foe is not None or wild
    if not foe:
        # Also long before its level is there: at normal rates the dear ones ate what the rebirth was to be paid with.
        # And the gear for a trial goes before the potions for it. Seen live: a lord knight sold loot for 58,000 Zeny,
        # and 57,000 of it went for syrups while he hunted for a sword.
        put_by = progress.put_by(s) + s.memory.town.trial_gear
        zeny = min(zeny, max(auto.saving_zeny, 0 if progress.saving(s) else zeny - put_by))
    # Only what the player keeps back (``zeny`` is without it) is not for the fight that the whole quest is about. For
    # a foe there are the syrups for SP to be paid as well.
    share_pct = (
        max(auto.zeny_pct, s.config.job_quests.boss_zeny_pct) if foe else 100 if _long_fight(s) else auto.zeny_pct
    )
    spend = max(zeny * share_pct // 100, min(zeny, auto.small_change_zeny))
    wanted = enough(s, who)
    wanted -= who.holds(in_cart(s)) + _food(s, wanted)
    # A fight that counts is not like the hunt.
    each = None if foe or _long_fight(s) else pace_of(s)
    more = choose(who, asked, have, room=max(0, room), zeny=spend, wealth=zeny, enough=wanted, pace=each)
    return {i: n for i in KINDS if (n := have.get(i, 0) + more.get(i, 0))}


def wants_more(s: Situation) -> bool:
    """With the cart it need not end with what the bag has room for."""
    who = drinker(s)
    if who is None:
        return False
    wanted = 0.8 * enough(s, who)
    return who.holds(bag(s)) + who.holds(in_cart(s)) + _food(s, wanted) < wanted


def price_for_a_trial(s: Situation) -> int:
    """What the potions still cost that a trial of five minutes takes, by the strongest that are sold."""
    return _price_of(s, WON, 0.9 * WON)


def price_for_the_wild(s: Situation) -> int:
    """The same for a hunt by wing among stronger monsters. 0: we have enough to set out."""
    return _price_of(s, WILD, WILD_LEAST)


def _price_of(s: Situation, times: float, will_do: float) -> int:
    who = drinker(s)
    if who is None:
        return 0
    sold = {i: price for i, price in prices(s).items() if KINDS[i].level <= who.level}
    ours = (bag(s), in_cart(s))
    held = sum(who.holds(_quick(who, have) if s.memory.quest.wild else have) for have in ours)
    missing = times * who.max_hp - held
    if not sold or held >= will_do * who.max_hp:
        return 0
    best = max(sold, key=lambda i: who.gets(i) / KINDS[i].weight)
    return math.ceil(missing / who.gets(best)) * sold[best]


def _quick(who: Drinker, kinds: Mapping[int, int]) -> dict[int, int]:
    """Those of ``kinds`` that count when several strong ones hit at once. Seen live: 404 leaves of 38 HP each passed
    for half of what the hunt takes, and a high wizard set out with nine syrups."""
    return {i: n for i, n in kinds.items() if who.gets(i) >= QUICK * who.max_hp}


def last_a_while(s: Situation, have: Mapping[int, int]) -> bool:
    who = drinker(s)
    if who is None:
        return True
    least = s.profile.settings.items.potions.spare_hp_times * who.max_hp
    return who.holds(have) + _food(s, least) >= least


def worth_a_trip(s: Situation, zeny: int) -> bool:
    who = drinker(s)
    if who is None:
        return False
    more = pick(s, room=(s.me.max_weight or 0), zeny=zeny)
    least = s.profile.settings.items.potions.worth_hp_pct / 100 * who.max_hp
    if s.profile.training is None:
        # Those that are gone again at once are not worth it: rather sit down now and then. With a route the next map is
        # an easier one instead (behavior.town.trip).
        least = max(least, s.config.town_service.potions_worth_min * (pace_of(s) or 0.0))
    return who.holds(more) - who.holds(bag(s)) >= least


def too_few(s: Situation) -> bool:
    """Not enough to set out with, and the money for more is there."""
    who = drinker(s)
    if not s.profile.settings.items.potions.enabled or who is None or not prices(s):
        return False
    enough = s.config.town_service.potions_left_times * who.max_hp
    return who.holds(bag(s)) + _food(s, enough) < enough


def missing_for_the_foe(s: Situation) -> int:
    """Zeny for the potions without which that fight cannot be won. 0: we have them, or buy none."""
    who, known = drinker(s), prices(s)
    if s.memory.quest.foe is None or not s.profile.settings.items.potions.enabled or who is None or not known:
        return 0
    again, seen = s.memory.quest.begun == s.memory.quest.foe, s.memory.quest.foe_left
    ready = s.config.job_quests.boss_ready_pct / 100
    share, blue = (AGAIN, AGAIN_SYRUPS) if again else (ready, FOE_LEAST_SYRUPS)
    if again and seen is not None and s.now - seen[1] < ITS_DAMAGE_STAYS_MS and seen[0] * SPARE * ready < share:
        share = seen[0] * SPARE * ready
        blue = round(AGAIN_SYRUPS * share / AGAIN)
    # Between two trips what lies in the storage is as good as ours, for the next one fetches it. Seen live: 31 syrups
    # of a stalker that went there while the money was earned were to be paid for once more.
    lying = s.memory.town.stored if s.memory.town.trip is None else {}
    ours = who.holds(bag(s)) + who.holds(in_cart(s))
    ours += who.holds({i: n for i, n in lying.items() if i in KINDS and not is_feeble(who, i) and not saved(s, i)})
    lacking = share * s.config.job_quests.boss_potions * who.max_hp - ours
    drunk = [price / who.gets(i) for i, price in known.items() if KINDS[i].level <= who.level]
    # Those of the strong kinds, for the others do not keep up; the cheap HP of a red potion tell nothing.
    each = min(
        (known[i] / who.gets(i) for i in (11623, 11622) if i in known and KINDS[i].level <= who.level), default=0
    )
    syrups = max(0, blue - count(s.frame.bag, SYRUP) - lying.get(SYRUP, 0)) * SYRUP_ZENY
    # Also while the settings of before are in use, that do not fly. Seen live: a stalker had enough with those, and
    # 13,750 Zeny too little with the ones for the foe. It stood in the shop and changed settings 280 times.
    wings = max(0, min(FOE_LEAST_WINGS, s.config.job_quests.boss_wings) - count(s.frame.bag, FLY_WING))
    wings *= WING_ZENY[FLY_WING]
    return (
        syrups
        + wings
        + max(0, round(lacking * (each or min(drunk, default=0.0)) * 100 / s.config.job_quests.boss_zeny_pct))
    )


def in_a_hurry(s: Situation) -> bool:
    hurry = s.memory.quest.hurry
    ends = (quest.ends_at_ms for quest in s.frame.quests or () if hurry and quest.quest_id == hurry)
    return any(end is not None and end > s.now for end in ends)


def short(s: Situation, zeny: int, *, trial: bool = False) -> str | None:
    """Why it is time to go home for more. Without the money for more there is none."""
    who = drinker(s)
    if not s.profile.settings.items.potions.enabled or who is None or not prices(s):
        return None
    planned: Mapping[int, int] | None = s.memory.town.potions
    town = s.config.town_service
    times, share = town.potions_left_times, town.potions_left_pct / 100
    if trial:
        times, share = s.config.job_quests.trial_potions, TRIAL_SHARE
    if not share:
        return None
    enough = times * who.max_hp
    if planned is not None:
        enough = min(enough, share * who.holds(planned))
    if in_a_hurry(s):
        enough = min(enough, LEFT_IN_A_HURRY * who.max_hp)
    left = who.holds(bag(s)) + who.holds(in_cart(s)) + (0.0 if trial else _food(s, enough))
    if left >= enough or not worth_a_trip(s, zeny):
        return None
    return f"補血藥水只夠補 {int(left):,} HP"
