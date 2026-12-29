"""The arrows that belong to our bow (behavior/shafts.py), from the one dealer in the country who has them. He is far
away, so many are bought at once: some thousands lie in the storage, and each trip takes a share of them out."""

from __future__ import annotations

from ro_agent.behavior import shafts
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import counter, goods, outfitting, talk, travel, warper
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import menu_entry, parse_place
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import ActionKind, ShopState, Unit
from ro_agent.rules.arrow_table import FAR
from ro_agent.rules.bag import OVERWEIGHT_PCT
from ro_agent.rules.first_jobs import STORAGE_LEVEL

ERRAND = "far_arrows"
LABEL = "買配弓的箭"
# In the bag and the storage together. With fewer we go; and never for less than a thousand, or for more than this.
LOW, LEAST, MOST = 500, 1_000, 6_000
# One of so many parts of what is there to spend.
SHARE = 3
# He sells only to who has so much room (quivers.txt: 200, here in tenths).
ROOM = 2_000
MAX_REFUSALS, MAX_VISITS = 2, 2
SHUT_MS = 60 * 60_000


def is_away(trip: Trip) -> bool:
    """On the way to him, there, or not yet back."""
    return trip.shafts != 0


def due(s: Situation, trip: Trip) -> bool:
    if is_away(trip):
        return True
    town, arrow = s.config.town_service, shafts.belongs(s)
    if arrow is None or arrow not in FAR or arrow in trip.refused.get(ActionKind.SHOP_BUY, {}):
        return False
    if s.memory.town.wardrobe is None and town.auto_storage and town.storage_npc and s.knows_basics(STORAGE_LEVEL):
        # Some may lie there.
        return False
    busy = progress.saving(s) or s.memory.quest.foe is not None or s.memory.quest.hurry is not None
    if busy or not outfitting.may_go_far(s) or s.memory.town.shut.why_not(FAR[arrow][0], s.now):
        return False
    return _left(s, arrow) < LOW and _amount(s, arrow) > 0


def _left(s: Situation, arrow: int) -> int:
    return goods.have(s, arrow) + s.memory.town.stored.get(arrow, 0)


def _amount(s: Situation, arrow: int) -> int:
    """How many to buy. 0: too few to go for."""
    _, price, each = FAR[arrow]
    room = (s.me.max_weight or 0) * OVERWEIGHT_PCT // 100 - (s.me.weight or 0)
    if (s.me.max_weight or 0) - (s.me.weight or 0) < ROOM:
        return 0
    money = min((goods.budget(s) - outfitting.WING_MONEY) // SHARE, goods.budget(s, For.PURCHASE))
    many = min(MOST - _left(s, arrow), money // price, room // max(1, each)) // 100 * 100
    return many if many >= LEAST else 0


def fetch(s: Situation, trip: Trip) -> Outcome:
    """None: we have them, or it came to nothing. Never a reason to stop: there are others to shoot."""
    arrow = trip.shafts = trip.shafts or shafts.belongs(s) or 0
    if not arrow:
        return None
    if arrow not in trip.bought and arrow not in trip.refused.get(ActionKind.SHOP_BUY, {}):
        out = _shop(s, trip, arrow)
        if not isinstance(out, Halt):
            return out
        _give_up(s, trip, arrow, out.reason)
    out = outfitting.homewards(s)
    if out is None:
        trip.shafts = 0
        if arrow in trip.bought:
            # The errands of this round are written down already: a new round begins with the storage.
            # The shop comes after it: the way back has taken the wing that was meant for the next way home.
            trip.done -= {"storage", "shop"}
            return Hold("多的箭先放進倉庫")
    return out


def _give_up(s: Situation, trip: Trip, arrow: int, why: str) -> None:
    s.memory.town.talk = None
    s.memory.town.shut.put_off(FAR[arrow][0], until_ms=s.now + SHUT_MS)
    trip.refuse(ActionKind.SHOP_BUY, arrow, why)
    trip.note(f"沒買到{s.label('item', arrow)}：{why}")


def _shop(s: Situation, trip: Trip, arrow: int) -> Outcome:
    town, name, (at, most, _) = s.memory.town, s.label("item", arrow), FAR[arrow]
    if (why := counter.refused(s, MAX_REFUSALS, ActionKind.SHOP_BUY, ActionKind.SHOP_OPEN)) is not None:
        return Halt("refused", why)
    label, source = f"買{name}", s.where("combat", "auto_ammo")
    window = counter.window(s, counter.BUY, label, LABEL, source, ours=trip.trading == ERRAND)
    if isinstance(window, ShopState):
        row, many = counter.ware(window, arrow), _amount(s, arrow)
        if row is None or row.price > most or not many:
            return Halt("not_sold", "商店沒有賣、變貴了，或錢不夠")
        why = f"配手上的弓傷害多 {shafts.more(s)}%，還有 {_left(s, arrow)} 支"
        return counter.buy(s, window, [counter.Purchase(arrow, many, row.price, name)], label, why, source)
    if window is not None:
        return window
    place = parse_place(at)
    assert place is not None
    if (out := outfitting.to_the_town(s, warper.town_of(place.map), place)) is not None:
        return out
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    if town.talk is None:
        trip.fittings += 1
        if trip.fittings > MAX_VISITS:
            return Halt("shop_missing", f"{place}的商店開了 {MAX_VISITS} 次還沒買成")
    trip.trading = ERRAND
    return counter.speak(s, npc, place, ERRAND, label, source, entry=menu_entry(at), patience_ms=talk.ANSWER_MS)
