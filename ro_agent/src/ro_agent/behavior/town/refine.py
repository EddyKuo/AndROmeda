"""To the smith (265 §5.28): the ore first, then he, and all of it on again. What is refined and how
far is for forge.py.

He takes nothing that is worn, and while his window is open the server lets us neither walk nor dress. So what is to be
refined comes off beside him, and the window is closed before anything else is done."""

from __future__ import annotations

from collections.abc import Callable

from ro_agent.behavior.gear import SETTLE_MS
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import buying, counter, forge, goods, ledger, ores, outfitting, talk, travel
from ro_agent.behavior.town.anvil import REFINE, WORK
from ro_agent.behavior.town.forge import Blow, Plan
from ro_agent.behavior.town.places import Place, parse_place
from ro_agent.behavior.town.state import TALKING, Trip
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    JsonValue,
    Priority,
    RefineState,
    ShopState,
    SourceRef,
    Unit,
)
from ro_agent.rules import refining
from ro_agent.rules.refining_table import EXCHANGES, Dealer

ERRAND, LABEL = REFINE, "精煉裝備"
BARTER = "barter"
MAX_REFUSALS, MAX_VISITS = 3, 4
# The smith was not there: not again for so long.
SHUT_MS = 60 * 60_000
# After a try the window tells anew what the next one takes; so long is that waited for.
NEXT_MS = 3_000
CHANGING = (*WORK, ActionKind.EQUIP, ActionKind.UNEQUIP, ActionKind.REFINE_CLOSE, ActionKind.SHOP_BUY)


def due(s: Situation, trip: Trip) -> bool:
    return trip.now == ERRAND or forge.due(s)


def step(s: Situation, trip: Trip) -> Outcome:
    """None: done, and all is on again. Never a reason to stop: we have hunted without it so far."""
    anvil, window = s.memory.town.anvil, s.frame.refine
    if s.waiting(*CHANGING):
        return Hold(f"{LABEL}：等待結果")
    if ERRAND not in anvil.over and (why := ledger.unsettled(s)) is not None:
        # Nothing more is paid. The window is closed and all goes on again: nobody stands about undressed for that.
        anvil.over.add(ERRAND)
        trip.note(why)
    if anvil.purse is None:
        anvil.purse = s.me.zeny or 0, forge.to_spend(s)
    if window is not None and window.open:
        s.memory.town.talk = None
        return _at_the_anvil(s, trip, window)
    if ERRAND not in anvil.over:
        plan = forge.plan(s, ores.to_use(s, ores.in_the_bag(s)), forge.to_spend(s))
        out = _work(s, trip, plan) if plan.blows else None
        if isinstance(out, Halt):
            _give_up(s, trip, out.reason)
        elif out is not None:
            return out
        anvil.over.add(ERRAND)
    return talk.close_windows(s) or dress(s, trip) or _after(s, trip)


def leftover(s: Situation) -> Outcome:
    """The window of the smith, and nobody is at it any more, for example after a pause: with it open we cannot take a
    step."""
    trip, window = s.memory.town.trip, s.frame.refine
    if window is None or not window.open or (trip is not None and trip.now == ERRAND and not trip.leaving):
        return None
    if s.waiting(*CHANGING):
        return Hold("等待精煉視窗關閉")
    return talk.close_windows(s)


def _give_up(s: Situation, trip: Trip, why: str) -> None:
    anvil = s.memory.town.anvil
    s.memory.town.talk = None
    anvil.off_ms, anvil.why = max(anvil.off_ms, s.now + SHUT_MS), why
    trip.note(f"沒有精煉：{why}")


def _after(s: Situation, trip: Trip) -> Outcome:
    broken, trip.trading = s.memory.town.anvil.broken, None
    if broken:
        trip.note(f"精煉失敗，{'、'.join(goods.called(s, item_id) for item_id in broken)}沒了")
        broken.clear()
        # Another one from the shop, before we go.
        trip.done.discard(outfitting.ERRAND)
    return None


# --- the way -------------------------------------------------------------------------------------


def _work(s: Situation, trip: Trip, plan: Plan) -> Outcome:
    if (plan.buy or plan.swap) and not s.memory.town.anvil.off:
        out = _ore(s, trip, plan)
        if isinstance(out, Halt):
            # Some of it may do with what we have.
            s.memory.town.anvil.no_dealer, s.memory.town.talk = True, None
            counter.forget(s)
            return Hold(f"{LABEL}：買不到材料，用手上有的（{out.reason}）")
        return out
    place = parse_place(ores.smith(s) or "")
    if place is None:
        return Halt("bad_place", "城裡沒有精煉師")
    if (closing := talk.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, place, LABEL, _source(s))
    if not isinstance(npc, Unit):
        return npc
    if (out := undress(s, [blow.item for blow in plan.blows], LABEL)) is not None:
        return out
    return _speak(s, npc)


def _speak(s: Situation, npc: Unit) -> Outcome:
    town = s.memory.town
    if town.talk is None or town.talk.about != ERRAND:
        town.anvil.visits += 1
        if town.anvil.visits > MAX_VISITS:
            return Halt("npc_refused", f"和精煉師說了 {MAX_VISITS} 次話還沒辦完")
    if (out := talk.converse(s, npc, ERRAND, talk.nothing, LABEL, _source(s))) is not None:
        return out
    if town.talk is not None and s.now - town.talk.last_ms < talk.ANSWER_MS:
        return Hold(f"{LABEL}：等精煉視窗打開")
    return Halt("window_stuck", "精煉視窗沒有打開")


def undress(s: Situation, items: list[BagItem], label: str) -> Outcome:
    """None: they are off. What does not come off is left as it is."""
    town = s.memory.town
    if town.failed(ActionKind.UNEQUIP) >= MAX_REFUSALS:
        why = town.failures.pop(ActionKind.UNEQUIP)[1]
        return Halt("window_stuck", f"裝備脫不下來：{why}")
    item = next((item for item in items if item.equipped), None)
    if item is None:
        return None
    asked = town.anvil.asked_ms.get(item.index)
    if asked is not None and s.now - asked < SETTLE_MS:
        return Hold(f"{label}：等裝備脫下來")
    what = f"脫下{goods.name_of(s, item)}"
    out = s.intent(ActionKind.UNEQUIP, item.args(), Priority.SUPPORT, what, f"要{label}", _source(s))
    return s.once_sent(out, _comes_back(item, s.now))


def _comes_back(item: BagItem, now: int) -> Callable[[Memory], None]:
    def note(memory: Memory) -> None:
        town, mark = memory.town, (item.item_id, item.refine or 0, item.cards or ())
        town.anvil.off[item.index], town.anvil.asked_ms[item.index] = mark, now
        if mark not in town.undressed:
            town.undressed.append(mark)

    return note


def dress(s: Situation, trip: Trip) -> Outcome:
    """None: all that we took off is on again, or does not go on."""
    town = s.memory.town
    off = town.anvil.off
    item = next((i for i in s.frame.bag if i.index in off and off[i.index][0] == i.item_id and not i.equipped), None)
    if item is not None and town.failed(ActionKind.EQUIP) >= MAX_REFUSALS:
        # It is remembered, and tried again on the way (outfit.put_on).
        trip.note(f"{goods.name_of(s, item)}穿不回去：{town.failures.pop(ActionKind.EQUIP)[1]}")
        item = None
    if item is None:
        town.anvil.all_on()
        return None
    asked = s.memory.last_used.get(f"equip:{item.item_id}")
    if asked is not None and s.now - asked < SETTLE_MS:
        return Hold("等裝備穿回去")
    label = f"穿上{goods.name_of(s, item)}"
    return s.intent(ActionKind.EQUIP, item.args(), Priority.SUPPORT, label, "弄好了，穿回去", _source(s))


# --- the ore -------------------------------------------------------------------------------------


def _ore(s: Situation, trip: Trip, plan: Plan) -> Outcome:
    """For Zeny, or for the stones that it is made of."""
    seller = ores.dealer(s)
    place = None if seller is None else parse_place(seller.place)
    if seller is None or place is None:
        return Halt("bad_place", "城裡沒有賣精煉材料的人")
    if (why := counter.refused(s, MAX_REFUSALS, ActionKind.SHOP_BUY)) is not None:
        return Halt("npc_refused", f"購買精煉材料被拒絕：{why}")
    if plan.buy:
        entry, mode, trade = seller.shop, counter.BUY, _buy
    else:
        item_id = next(iter(plan.swap))
        entry, mode, trade = seller.exchanges[EXCHANGES[item_id][0].name], BARTER, _swap
    label = "買精煉材料" if plan.buy else "換精煉材料"
    window = counter.window(s, mode, label, LABEL, _source(s), ours=trip.trading == ERRAND)
    if isinstance(window, ShopState):
        return trade(s, plan, window, seller)
    if window is not None:
        return window
    npc = travel.to_npc(s, place, label, _source(s))
    if not isinstance(npc, Unit):
        return npc
    return _ask_the_dealer(s, trip, npc, place, label, entry)


def _ask_the_dealer(s: Situation, trip: Trip, npc: Unit, place: Place, label: str, entry: int) -> Outcome:
    town = s.memory.town
    if town.talk is None or town.talk.about != ERRAND:
        town.anvil.visits += 1
        if town.anvil.visits > MAX_VISITS:
            town.anvil.visits = 0
            return Halt("shop_missing", f"商人那邊去了 {MAX_VISITS} 次還沒買成")
    trip.trading = ERRAND
    # The menu counts from 1 in the script.
    return counter.speak(s, npc, place, ERRAND, label, _source(s), entry=entry - 1, patience_ms=talk.ANSWER_MS)


def _buy(s: Situation, plan: Plan, window: ShopState, seller: Dealer) -> Outcome:
    wanted = list[counter.Purchase]()
    for item_id, amount in plan.buy.items():
        row, name = counter.ware(window, item_id), goods.called(s, item_id)
        if row is None or row.price > seller.goods[item_id]:
            return Halt("shop_missing", f"沒有賣{name}，或比 {seller.goods[item_id]:,} Zeny 貴")
        fits = buying.fits(s, item_id, amount)
        if fits == 0:
            return Halt("overweight", f"{name}受負重上限限制")
        wanted.append(counter.Purchase(item_id, amount if fits is None else fits, row.price, row.name or name))
    label = f"購買{'、'.join(f'{p.label} × {p.amount:,}' for p in wanted)}"
    s.memory.town.anvil.visits = 0
    return counter.buy(s, window, wanted, label, _why(s, plan), _source(s))


def _swap(s: Situation, plan: Plan, window: ShopState, seller: Dealer) -> Outcome:
    item_id, amount = next(iter(plan.swap.items()))
    way = EXCHANGES[item_id][0]
    row = next((row for row in window.rows if row.item_id == item_id), None)
    asked = None if row is None else {cost.item_id: cost.amount for cost in row.cost}
    if row is None or asked != dict(way.needs) or row.price > way.zeny:
        return Halt("shop_missing", f"{goods.called(s, item_id)}換不到，或要的東西不一樣")
    lines: list[JsonValue] = [{"row": row.row, "item_id": item_id, "amount": amount}]
    args: dict[str, JsonValue] = {
        "shop_key": window.shop_key,
        "revision": window.revision,
        "rows": lines,
        "max_total": row.price * amount,
    }
    label = f"換{row.name or goods.called(s, item_id)} × {amount:,}"
    s.memory.town.anvil.visits = 0
    return s.intent(ActionKind.BARTER_BUY, args, Priority.SUPPORT, label, _why(s, plan), _source(s))


def _why(s: Situation, plan: Plan) -> str:
    return f"要精煉 {len(plan.blows)} 次，連手續費 {plan.zeny:,} Zeny，可以花 {forge.to_spend(s):,}"


# --- at the anvil --------------------------------------------------------------------------------


def _at_the_anvil(s: Situation, trip: Trip, window: RefineState) -> Outcome:
    anvil = s.memory.town.anvil
    if s.waiting(*TALKING):
        # Seen live: his window was there before the end of the talk was settled, and three things were turned away.
        return Hold(f"{LABEL}：等對話結束")
    blow = None if ERRAND in anvil.over else _next(s)
    if blow is None:
        anvil.over.add(ERRAND)
        return talk.close_windows(s)
    item, name = blow.item, goods.name_of(s, blow.item)
    if anvil.tried_at is not None:
        if window.revision <= anvil.tried_at[0] and s.now - anvil.tried_at[1] < NEXT_MS:
            return Hold(f"{LABEL}：等下一次的材料清單")
        anvil.tried_at = None
    if (window.index, window.item_id) != (item.index, item.item_id):
        return s.intent(ActionKind.REFINE_PUT, item.args(), Priority.SUPPORT, f"把{name}交給精煉師", LABEL, _source(s))
    way = blow.choice.way
    row = next((row for row in window.materials if row.item_id == way.material), None)
    if window.cannot_refine or row is None:
        return _not_this_one(s, trip, item, f"{name}不能用{goods.called(s, way.material)}精煉")
    if blow.choice.is_sure and row.chance < 100:
        # The server knows better than our table.
        return _not_this_one(s, trip, item, f"{name} +{blow.at} 再精煉只有 {row.chance}% 會成功")
    if row.zeny > (left := forge.to_spend(s)):
        return _not_this_one(s, trip, item, f"精煉{name}一次要 {row.zeny:,} Zeny，只能花 {left:,}")
    blessed = blow.choice.blessings > 0
    args = item.args() | {"material": way.material, "blessing": blessed, "max_total": row.zeny}
    label = f"精煉{name} +{blow.at} → +{blow.at + 1}"
    why = f"成功率 {row.chance}%，手續費 {row.zeny:,} Zeny，用{goods.called(s, way.material)}"
    out = s.intent(ActionKind.REFINE_DO, args, Priority.SUPPORT, label, why, _source(s), {"zeny": row.zeny})
    return s.once_sent(out, _tried(window.revision, s.now))


def _tried(revision: int, now: int) -> Callable[[Memory], None]:
    def note(memory: Memory) -> None:
        memory.town.anvil.tried_at = revision, now

    return note


def _next(s: Situation) -> Blow | None:
    """With what is in the bag, and of what is off already: nothing else can be had while the window is open."""
    have = ores.to_use(s, ores.in_the_bag(s))
    for blow in forge.plan(s, have, forge.to_spend(s)).blows:
        item, way = blow.item, blow.choice.way
        if item.equipped or have[way.material] < 1:
            continue
        if have[refining.BLESSING] >= blow.choice.blessings:
            return blow
    return None


def _not_this_one(s: Situation, trip: Trip, item: BagItem, why: str) -> Outcome:
    s.memory.town.anvil.spoiled.add(item.item_id)
    trip.note(f"沒有精煉：{why}")
    return Hold(f"{LABEL}：{why}")


def _source(s: Situation) -> SourceRef | None:
    return s.profile.where("items", "refine")
