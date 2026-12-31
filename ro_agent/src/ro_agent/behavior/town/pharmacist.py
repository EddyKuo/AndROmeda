"""To the old pharmacist of Alberta with the blue herbs that we have found, and home with the potions, for the shop.

The herbs come out of the storage with what else the trip needs from there (errands), the bottles from the shop where
the supplies are bought. Then the free warper takes us to him, and a wing brings us home. Not before there are enough
herbs to pay for the time, and never twice for the same: what he has been paid for either shows in the bag or not."""

from __future__ import annotations

from ro_agent.behavior import claims
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import blue_herbs, brews, buying, gear_goals, goods, outfitting, talk, travel
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip, Visit, count
from ro_agent.engine.types import SourceRef, Unit
from ro_agent.rules.pharmacist import (
    FEE_ZENY,
    FLASK,
    FLASK_ZENY,
    HERB,
    HERBS_EACH,
    NAMES,
    POTION,
    ROOM,
    WEIGHT,
)
from ro_agent.rules.worth_table import PAYS

ERRAND = "old_pharmacist"
LABEL = "請老藥劑師做藥水"
TOWN, PLACE = "alberta", Place("alberta_in", (16, 28))
# What is answered to him, one menu after the other. Never "I want to choose an amount": then he takes the fee for as
# many as the herbs would do for (seen in his script, and tried).
ANSWERS = (
    ("製作藥水", "Make Potion"),
    ("藍色藥水。", "Blue Potion."),
    ("能做多少就做多少。", "Make as many as I can."),
)
# There, back, and to the shop once more. Not for less than ten potions: the time is missing for the hunt too.
MINUTES, WAY_ZENY, LEAST = 3, 1_500, 10
# So much of what we can carry, and one part of so many of the money for the trip.
WEIGHT_PCT, MONEY_PART = 25, 2
FOR_HIM = (HERB, FLASK)
# After the talk the bag shows what he has made within this time.
SHOWN_MS = 3_000
MOST_BACK = 3
SHUT_MS = 60 * 60_000


# --- how many ------------------------------------------------------------------------------------


def _herbs(s: Situation) -> int:
    """In the bag and in the storage, without those that somebody else has a claim on."""
    if any(item.favorite for item in s.frame.bag if item.item_id == HERB):
        # He takes what there is, also what the player has locked.
        return 0
    there = _there(s, HERB)
    for claim in claims.of(s).on(HERB):
        if claim.many is None:
            return 0
        there -= claim.many
    return max(0, there - brews.scells_for_blue(s))


def _there(s: Situation, item_id: int) -> int:
    return count(s.frame.bag, item_id) + s.memory.town.stored.get(item_id, 0)


def _affordable(s: Situation, flasks: int) -> int:
    """For so many potions there is the money, with so many bottles there already."""
    money = min(goods.budget(s, For.PURCHASE), goods.budget(s, For.FARE)) // MONEY_PART
    if money <= flasks * FEE_ZENY:
        return money // FEE_ZENY
    more = (money - flasks * FEE_ZENY) // (FLASK_ZENY + FEE_ZENY) if _can_buy_flasks(s) else 0
    return flasks + more


def _can_buy_flasks(s: Situation) -> bool:
    town = s.config.town_service
    if FLASK not in blue_herbs.kept(s):
        return False
    known = [town.goods.get(" ".join(place.split())) for place in (town.shop_npc, *town.more_shops) if place]
    return any(sold is None or FLASK in sold for sold in known)


def _is_worth(s: Situation, potions: int, bottles: int) -> bool:
    """``bottles``: how many of them have to be bought."""
    brings = potions * (blue_herbs.pays(s) - FEE_ZENY - HERBS_EACH * PAYS[HERB]) - bottles * FLASK_ZENY
    return potions >= LEAST and brings >= gear_goals.income(s) * MINUTES / 60 + WAY_ZENY


def _may_go(s: Situation) -> bool:
    quest = s.memory.quest
    busy = quest.foe is not None or quest.hurry is not None
    return blue_herbs.is_on(s) and not busy and not s.memory.town.shut.why_not(ERRAND, s.now)


def from_storage(s: Situation) -> dict[int, int]:
    """Herbs and bottles that this trip is to have with it, out of the bag and the storage. Empty: not worth it yet."""
    if not _may_go(s) or not outfitting.will_go_far(s):
        return {}
    flasks = _there(s, FLASK)
    room = (s.me.max_weight or 0) * WEIGHT_PCT // 100 // WEIGHT
    potions = min(_herbs(s) // HERBS_EACH, room, _affordable(s, flasks))
    if not _is_worth(s, potions, max(0, potions - flasks)):
        return {}
    return {HERB: potions * HERBS_EACH, FLASK: min(potions, flasks)}


# --- the trip ------------------------------------------------------------------------------------


def is_away(trip: Trip) -> bool:
    """On the way to him, there, or not yet back."""
    return trip.visit is not None and trip.visit.away


def due(s: Situation, trip: Trip) -> bool:
    return is_away(trip) or (trip.visit is None and bool(_wanted(trip)) and _can_set_out(s))


def _wanted(trip: Trip) -> int:
    return (trip.for_the_smith or {}).get(HERB, 0)


def _can_set_out(s: Situation) -> bool:
    herbs, room = count(s.frame.bag, HERB), (s.me.max_weight or 0) - (s.me.weight or 0)
    potions = min(herbs // HERBS_EACH, count(s.frame.bag, FLASK))
    if not _may_go(s) or not outfitting.can_go_far(s) or room < ROOM or herbs > _herbs(s):
        return False
    return _is_worth(s, potions, 0) and potions * FEE_ZENY <= goods.budget(s, For.FARE)


def goes_back(s: Situation, trip: Trip) -> bool:
    """With the shopping done once more to the storage: for the herbs that there was no room for beside the loot, or to
    put them away when we cannot go to him after all."""
    if not _wanted(trip) or trip.visit is not None or "storage" not in trip.done:
        return False
    if 2 * count(s.frame.bag, HERB) < _wanted(trip) and trip.back_for_herbs < MOST_BACK and buying.fits(s, HERB, 1):
        trip.back_for_herbs += 1
    elif _can_set_out(s):
        return False
    else:
        _forget(trip)
    trip.stored = False
    trip.done.discard("storage")
    return True


def _forget(trip: Trip) -> None:
    trip.for_the_smith = {i: n for i, n in (trip.for_the_smith or {}).items() if i not in FOR_HIM}


def step(s: Situation, trip: Trip) -> Outcome:
    """None: he has made them, or it came to nothing. Never a reason to stop: the herbs keep."""
    visit = trip.visit = trip.visit or Visit(had=count(s.frame.bag, POTION))
    if not visit.made and not s.memory.town.shut.why_not(ERRAND, s.now):
        out = _ask(s, visit)
        if out is not None and not isinstance(out, Halt):
            return out
        s.memory.town.talk = None
        if out is not None:
            s.memory.town.shut.put_off(ERRAND, until_ms=s.now + SHUT_MS)
            trip.note(f"老藥劑師沒有做藥水：{out.reason}")
    _forget(trip)
    if (home := outfitting.homewards(s)) is not None:
        return home
    visit.away = False
    # The errands of this round are written down already: a new round begins with the storage and the shop.
    trip.stored = False
    trip.done -= {"storage", "shop"}
    return Hold(f"帶著 {visit.made} 瓶{NAMES[POTION]}回來了" if visit.made else "藥草放回倉庫")


def _ask(s: Situation, visit: Visit) -> Outcome:
    """None: they are in the bag. In a talk, once: nobody pays him again when nothing shows for it."""
    town, source = s.memory.town, _source(s)
    more = count(s.frame.bag, POTION) - visit.had
    if more > 0 and not (s.frame.dialog is not None and s.frame.dialog.open):
        visit.made = more
        return None
    if (out := talk.close_windows(s) or outfitting.to_the_town(s, TOWN, PLACE)) is not None:
        return out
    npc = travel.to_npc(s, PLACE, LABEL, source)
    if not isinstance(npc, Unit):
        return npc
    if (out := talk.converse(s, npc, ERRAND, talk.by_words(s, ANSWERS), LABEL, source)) is not None:
        return out
    if town.talk is not None and s.now - town.talk.last_ms < SHOWN_MS:
        return Hold(f"{LABEL}：等東西進背包")
    return Halt("not_sold", "話說完了，背包裡沒有看到，不再付一次")


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "craft", "old_pharmacist")
