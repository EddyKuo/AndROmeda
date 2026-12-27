"""What there is to do in town. Each errand answers with its next step, or None once it is finished."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior import outfit, setbacks
from ro_agent.behavior.loot import BAG_SLOTS
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import (
    academy,
    across,
    barrow,
    fletching,
    goals,
    goods,
    identify,
    jobs,
    ledger,
    lessons,
    magnify,
    outfitting,
    pushcart,
    quivers,
    steeds,
    talk,
    travel,
    warper,
)
from ro_agent.behavior.town.places import Place, menu_entry, parse_place, same_map
from ro_agent.behavior.town.state import FREE_WING, TALKING, TRADES, Trip, count, damaged
from ro_agent.config.models import QuestGoal
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Cell,
    Intent,
    Priority,
    Quest,
    ShopState,
    SourceRef,
    StorageState,
    Unit,
)
from ro_agent.rules.first_jobs import FIRST_JOBS, NOVICES, STORAGE_LEVEL
from ro_agent.rules.geometry import square_distance

SAVE = "save"
STORAGE_OPTIONS = ("使用倉庫", "Use Storage")
SAVE_OPTIONS = ("儲存記錄點", "儲存", "Save")
LEAVE_OPTIONS = ("取消", "Cancel")
# The Kafras of a town whose storage is all the same (rathena npc/kafras/kafras.txt), and last the gate to the warper.
KAFRAS: dict[str, tuple[Cell, ...]] = {
    "prontera": ((152, 326), (151, 29), (146, 89), (29, 207), (282, 200), (156, 22)),
}
# Less is not worth another way.
WORTH_IT_CELLS = 40
# After the last page the window follows within this time.
OPEN_MS = 5_000
# With no money left it is not opened again for so long once nothing in it was of any help.
SEARCH_AGAIN_MS = 1_800_000
# With less than this on us unidentified things are taken out before the shop.
FETCH_FIRST_PCT = 70
# Less weight than this keeps nobody from hunting on.
LIGHT_PCT = 50
MAX_VISITS = 6
MAX_REFUSALS = 3
# A purchase over the player's limit is tried again with half: down to a thirty-second.
MAX_HALVINGS = 6
# After the talk the quest is gone from the list within this time.
QUEST_MS = 5_000


def npc_place(s: Situation, name: str) -> tuple[Place | None, SourceRef | None]:
    return parse_place(getattr(s.config.town_service, name)), s.where("town_service", name)


def by_the_gate(place: Place) -> Place:
    """The first one behind the gate that the hunt goes through, whichever the settings name."""
    others = KAFRAS.get(place.map.casefold())
    if others is None or place.cell not in others:
        return place
    return Place(place.map, min(others[:-1], key=lambda cell: square_distance(cell, others[-1])))


def kafra(s: Situation, place: Place) -> Place:
    """The one that costs the fewest steps on the way to the gate where the hunt goes on: each of them has the same
    storage. Seen live: on foot from the south gate to the one in the north, past two others."""
    others, here = KAFRAS.get(place.map.casefold()), s.me.cell
    if across.worth_a_wing(s, by_the_gate(place)):
        return by_the_gate(place)
    if others is None or place.cell not in others or here is None or not same_map(s.profile.names, s.me.map, place.map):
        return place

    def steps(cell: Cell) -> int:
        return square_distance(here, cell) + square_distance(cell, others[-1])

    best = min(others[:-1], key=steps)
    return Place(place.map, best) if steps(place.cell) - steps(best) >= WORTH_IT_CELLS else place


def queue(s: Situation, trip: Trip) -> list[str]:
    """The errands still to do, in order. What an earlier one changes shows in the next frame."""
    if trip.code == academy.ERRAND:
        # Nothing else: the shops are far from there, and with what it gives there is nothing to buy yet.
        wanted = [(academy.ERRAND, trip.registers), (lessons.ERRAND, lessons.due(s) or trip.now == lessons.ERRAND)]
        return [name for name, on in wanted if on and name not in trip.done]
    if outfitting.is_away(s, trip) and outfitting.ERRAND not in trip.done:
        # Everything else is at home.
        return [outfitting.ERRAND]
    identify.sort_out(s, trip)
    if goods.leftover_is_heavy(s):
        trip.leftover.clear()
        trip.done.discard("storage")
    town = s.config.town_service
    repair = town.auto_repair and bool(town.repair_npc) and damaged(s.frame) > 0
    going_on = s.memory.town.talk.about if s.memory.town.talk else None
    # Her fee alone may change what is wanted. A talk that is begun is ended, or its window stands in every way.
    talking = going_on in ("storage", "save")
    # Else the way there would be for nothing: the NPC sends such a novice away.
    opens = s.knows_basics(STORAGE_LEVEL)
    storage = town.auto_storage and bool(town.storage_npc)
    storage = storage and (talking or (opens and goods.fee_is_worth_it(s) and _uses_storage(s, trip)))
    shop = bool(town.shop_npc or town.more_shops) and bool(
        goods.to_sell(s) or (not goods.penniless(s) and goods.takes_any(s))
    )
    light = (s.me.weight or 0) * 100 < LIGHT_PCT * (s.me.max_weight or 0)
    if light and not talking and "shop" in trip.done and (s.me.zeny or 0) < goods.least_fee(s):
        # Seen live: with 8 Zeny left from the shop an archer went to the storage all the same.
        storage = False
    first = shop and bool(town.shop_npc) and bool(goods.to_sell(s) or goods.sold_at(s, town.shop_npc))
    poor = goods.budget(s) < goods.FEE_ZENY
    if poor and s.config.goal.max_zeny_spent and s.config.safety.retry_times and not (shop and goods.to_sell(s)):
        # Its fee counts too. Without that limit the NPC says whether it is enough.
        storage = storage and (s.me.zeny or 0) < goods.FEE_ZENY
    # Her fee alone may make us poor: what is begun at the storage is ended before we go and sell.
    at_storage = talking or (s.frame.storage is not None and s.frame.storage.open)
    # Not worth a try when we cannot pay the fee.
    fetch = magnify.to_fetch(s, trip) and (at_storage or (opens and not poor))
    # While we stand there, unless it takes the sale to have room for them.
    at_once = fetch and (s.me.weight or 0) * 100 < FETCH_FIRST_PCT * (s.me.max_weight or 0)
    # What the storage has for it comes first.
    crafts = fletching.due(s)
    # Too little Zeny for the repair: see what the sale brings.
    late = repair and goods.budget(s) < damaged(s.frame) * s.config.town_service.repair_zeny
    service = [
        # On the way in from the field; then a wing brings us home from everywhere.
        (SAVE, _saves_first(s)),
        # Before anything else: a restart forgets that it was worn.
        ("wear", bool(_to_wear(s))),
        ("repair", repair and not late),
        # Before anything is put away or sold: what it is decides on that.
        ("glass", magnify.to_order(s, trip, goods.for_glasses(s))),
        ("identify", magnify.due(s, trip)),
        # As often as it takes: out of the cart, over the counter.
        (f"{barrow.UNLOAD}:{trip.loads}", (not storage or "storage" in trip.done) and barrow.to_unload(s)),
        # What was found is put away before anything is sold or bought. Arrows are made before others are bought.
        *(
            ((fletching.ERRAND, crafts), ("shop", first), ("storage", storage))
            if poor and goods.to_sell(s) and not at_storage
            else (
                ("storage", storage),
                ("fetch", at_once),
                (fletching.ERRAND, crafts),
                ("shop", first),
            )
        ),
        ("fetch", fetch and not at_once),
        # For what the first shop has not.
        *(
            (f"shop:{i}", _not_offered(s, trip) and goods.sold_at(s, place))
            for i, place in enumerate(town.more_shops)
            if shop
        ),
        (f"{barrow.FILL}:{trip.fills}", barrow.to_fill(s, trip)),
        ("repair", late),
        # After the potions and before the better armour.
        (steeds.ERRAND, steeds.due(s)),
        # With what is left when all of that is done.
        (outfitting.ERRAND, outfitting.due(s, trip)),
    ]
    if town.enabled and town.storage_npc and pushcart.due(s, trip):
        # At the same counter as the storage, before the way to the shops.
        after = next((i for i, (name, on) in enumerate(service) if name == "storage" and on), -1)
        service.insert(after + 1, (pushcart.ERRAND, True))
    # A trip for a quest is no leave to trade when the player has not switched the service on.
    wanted = [
        *(service if town.enabled else ()),
        *((f"quest:{quest.quest_id}", True) for _, _, quest in goals.to_hand_in(s)),
        # Last: it may bring other settings, and what the old ones wanted sold and stored has been seen to by then.
        ("job", jobs.wanted(s)),
    ]
    if (going_on is not None and going_on.startswith("job:")) or _guild_first(s):
        # Its last pages come after the change, and by then the new job wants arrows: nothing goes while they are open.
        wanted.insert(1 if town.enabled else 0, ("job", True))
    if going_on is not None and going_on.startswith("quest:"):
        wanted.append((going_on, True))
    return list(dict.fromkeys(name for name, on in wanted if on and name not in trip.done))


def _uses_storage(s: Situation, trip: Trip) -> bool:
    if (
        any(outfit.fits_now(s, kept[0]) for kept in s.memory.town.undressed)
        or goods.to_store(s)
        or barrow.to_put_away(s)
        or goods.stranded(s)
        or (goods.to_take(s) and not goods.penniless(s))
        or _to_clear(s, trip)
    ):
        return True
    return outfitting.look_first(s, trip)


def _to_clear(s: Situation, trip: Trip) -> bool:
    """While it is open, something in the storage is still to come out and be sold on this trip."""
    store = s.frame.storage
    if not s.profile.settings.items.clear_storage or store is None or not store.open or "shop" in trip.done:
        return False
    return (found := goods.for_sale_in(s, store.items)) is not None and goods.fits_to_sell(s, found) > 0


def run(s: Situation, trip: Trip, name: str) -> Outcome:
    if s.config.safety.keep_going and name.partition(":")[0] in ("repair", "storage", "fetch", "glass", "shop", "gear"):
        if (why := ledger.unsettled(s)) is not None:
            return Halt("unsettled", why)
    out = _step(s, trip, name)
    if isinstance(out, Intent) and out.kind in TRADES and (lost := s.locked(*TRADES)) is not None:
        # The bag shows it, but the client has not settled it: no second trade beside it (266 §7.4).
        what = goods.names_of(s, lost) or "修理"
        if ledger.late(s, lost):
            return Hold(f"等待上一筆交易（{what}）對帳")
        return Halt("unknown_result", f"上一筆交易（{what}）還沒對帳完成，不再送出新的交易")
    return out


def _step(s: Situation, trip: Trip, name: str) -> Outcome:
    if name.startswith("quest:"):
        return _quest(s, int(name.removeprefix("quest:")))
    if name.startswith("shop"):
        return _shop(s, trip, name)
    if name.partition(":")[0] in (barrow.UNLOAD, barrow.FILL):
        return (barrow.unload if name.startswith(barrow.UNLOAD) else barrow.fill)(s, trip)
    steps = {
        academy.ERRAND: academy.register,
        lessons.ERRAND: lessons.attend,
        "repair": _repair,
        "glass": _glass,
        "identify": identify.step,
        fletching.ERRAND: fletching.step,
        "storage": _storage,
        SAVE: _save,
        pushcart.ERRAND: _pushcart,
        steeds.ERRAND: steeds.fetch,
        "fetch": _fetch,
        "wear": _wear,
        outfitting.ERRAND: outfitting.shop,
        "job": jobs.change,
    }
    return steps[name](s, trip)


# --- repair --------------------------------------------------------------------------------------


def _repair(s: Situation, trip: Trip) -> Outcome:
    town, label = s.memory.town, "修理裝備"
    need, money = damaged(s.frame) * s.config.town_service.repair_zeny, goods.budget(s)
    if money < need:
        trip.note(f"修理要 {need} Zeny，可用的只有 {money}")
        return None
    if town.failed(ActionKind.REPAIR) >= MAX_REFUSALS:
        asked = max(need, town.repair_asked)
        trip.note(f"修理 {damaged(s.frame)} 件要 {asked} Zeny，被拒絕：{town.failures[ActionKind.REPAIR][1]}")
        return None
    place, source = npc_place(s, "repair_npc")
    if place is None:
        return Halt("bad_place", "修裝 NPC 的位置要寫成「地圖 X Y」")
    if (closing := travel.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    # The game sets all of it aside from the player's limits, so the usual price, and more only when the NPC has named
    # a higher one. A price far off the usual one is for the player to look at.
    most = min(money, max(need, min(town.repair_asked, 2 * need)))
    args = {"target": npc.key, "max_total": most}
    reason = f"有 {damaged(s.frame)} 件損壞，最多花 {most} Zeny"
    return s.intent(ActionKind.REPAIR, args, Priority.SUPPORT, label, reason, source, {"zeny": need})


def _to_wear(s: Situation) -> list[BagItem]:
    broken = s.memory.town.broken
    items = [i for i in s.frame.bag if broken.get(i.index) == i.item_id and i.damaged is False and not i.equipped]
    # Of a weapon and its spare the usual one first: what is needed by a rule stays in the bag as it is.
    spares = goods.in_use(s)
    return sorted(items, key=lambda i: i.item_id in spares)


def _wear(s: Situation, trip: Trip) -> Outcome:
    if s.waiting(ActionKind.EQUIP):
        return Hold("等待穿上裝備的結果")
    items = _to_wear(s)
    if not items:
        return None
    town, item = s.memory.town, items[0]
    if town.failed(ActionKind.EQUIP) >= MAX_REFUSALS:
        trip.note(f"修好的{goods.name_of(s, item)}穿不回去：{town.failures[ActionKind.EQUIP][1]}")
        return None
    args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}
    label = f"穿上{goods.name_of(s, item)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "修好了", s.where("town_service", "auto_repair"))


# --- storage -------------------------------------------------------------------------------------


def _storage(s: Situation, trip: Trip) -> Outcome:
    store = opened(s, trip)
    if not isinstance(store, StorageState):
        return store
    trip.stored = True
    out = _put(s, trip, store) or barrow.put_away(s, store) or _take(s, trip, store)
    if out is None and goods.stranded(s) and not goods.to_sell(s):
        s.memory.town.searched_ms = s.now + SEARCH_AGAIN_MS
    return out


def _fetch(s: Situation, trip: Trip) -> Outcome:
    """Unidentified things out of the storage, as many as can be made out now."""
    store = opened(s, trip)
    if not isinstance(store, StorageState):
        return store
    trip.looks.rounds.add(trip.looks.used)
    left_there = {*trip.refused, *trip.looks.odd}
    dusty = [i for i in store.items if i.identified is False and i.amount > 0 and i.item_id not in left_there]
    free = BAG_SLOTS - len(s.frame.bag) - s.config.loot.min_free_slots
    item = next((i for i in dusty if free > 0 and magnify.liftable(s, i)), None)
    if item is None or not magnify.room(s, trip):
        trip.looks.full = item is None
        return None
    label, source = f"領倉：{goods.name_of(s, item)} × 1", s.profile.where("items", "identify")
    why = f"倉庫裡還有 {len(dusty)} 件沒鑑定"
    return s.intent(ActionKind.STORAGE_TAKE, {**_key(item), "amount": 1}, Priority.SUPPORT, label, why, source)


def opened(s: Situation, trip: Trip, at: Place | None = None) -> StorageState | Outcome:
    """``at``: not the one of the settings but this one."""
    store, label = s.frame.storage, "使用倉庫"
    place, source = npc_place(s, "storage_npc") if at is None else (at, None)
    if place is None:
        return Halt("bad_place", "倉庫 NPC 的位置要寫成「地圖 X Y」")
    if store is not None and store.open:
        if store.kind != "personal":
            kind = "公會倉庫" if store.kind == "guild" else "不是個人倉庫的視窗"
            return Halt("wrong_storage", f"開到{kind}，不會存取，請關掉後再繼續")
        return store
    if s.frame.shop is not None and s.frame.shop.open:
        return travel.close_windows(s)
    left = s.frame.pay_left
    if s.memory.town.talk is None and left is not None and left < min(goods.FEE_ZENY, s.me.zeny or 0):
        # The game cannot refuse a fee paid in a talk: it pauses the plugin afterwards. With no more Zeny than that
        # there is nothing to go over the limit with, and the NPC says whether it is enough.
        trip.note(f"設定.yaml 的花費上限只剩 {left} Zeny 可以花，不夠付倉庫的手續費，沒有存倉")
        return None
    place = kafra(s, place) if at is None else at
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    if (saving := _save_here(s, trip, npc, place)) is not None:
        return saving
    out = talk.converse(s, npc, "storage", talk.pick(STORAGE_OPTIONS), label, source)
    if out is not None:
        return out
    said = s.memory.town.talk
    if said is not None and s.now - said.last_ms < OPEN_MS:
        return Hold("等待倉庫開啟")
    return Halt("storage_refused", f"倉庫沒有打開，NPC 說：「{talk.plain(said.text) if said else ''}」")


def _pushcart(s: Situation, trip: Trip) -> Outcome:
    if (closing := travel.close_windows(s)) is not None:
        return closing
    place, source = npc_place(s, "storage_npc")
    if place is None:
        return None
    npc = travel.to_npc(s, place, "租手推車", source)
    return pushcart.rent(s, trip, npc) if isinstance(npc, Unit) else npc


def _saves_first(s: Situation) -> bool:
    town = s.memory.town
    if town.talk is not None and town.talk.about == SAVE:
        return True
    if s.me.job_id not in NOVICES or not _is_new(s) or town.save_asked:
        return False
    return (s.me.map or "").casefold() in warper.NEAR and npc_place(s, "storage_npc")[0] is not None


def _guild_first(s: Situation) -> bool:
    """With a wing in the bag nothing from the shops is needed for that way, and the new job wants other things."""
    return s.me.job_id in NOVICES and count(s.frame.bag, FREE_WING) > 0 and jobs.due(s) is not None


def _save(s: Situation, trip: Trip) -> Outcome:
    if (closing := travel.close_windows(s)) is not None:
        return closing
    place, source = npc_place(s, "storage_npc")
    if place is None:
        return None
    place = by_the_gate(place)
    npc = travel.to_npc(s, place, "存檔", source)
    return _save_here(s, trip, npc, place) if isinstance(npc, Unit) else npc


def _save_here(s: Situation, trip: Trip, npc: Unit, place: Place) -> Outcome:
    """Has the save point moved to the town of the plan, once it has turned out to be somewhere else. A new character
    is saved in Izlude, and is not left to find that out by its first wing: two minutes on foot. None: go on."""
    town, save_map = s.memory.town, s.config.town_service.save_map
    asking = town.talk is not None and town.talk.about == "save"
    if not asking and (not (town.saved_elsewhere or _is_new(s)) or town.save_asked or "save" in trip.again):
        return None
    if save_map is None or not same_map(s.profile.names, place.map, save_map):
        return None
    # So often on one trip: the storage waits behind it. On the next one she is asked again if she has not answered.
    trip.again.add("save")

    def choose(options: Sequence[str], menus: int) -> int | None:
        found = talk.pick(SAVE_OPTIONS)(options, menus)
        return talk.pick(LEAVE_OPTIONS)(options, menus) if found is None else found

    out = talk.converse(s, npc, "save", choose, "在這裡存檔", s.where("town_service", "save_map"))
    said = town.talk
    if said is not None and said.asked is not None:
        _, options, index = said.asked
        saves = talk.plain(options[index]) in SAVE_OPTIONS
        if not saves or out is None:
            # One who does not have it on her menu will not have it later either.
            town.saved_elsewhere, town.save_asked = not saves, True
    if out is None or isinstance(out, Halt):
        town.talk = None
    return out


def _is_new(s: Situation) -> bool:
    """Before the second job, with nothing seen yet of where a wing leads."""
    beginner = s.me.job_id in NOVICES or any(s.me.job_id in first.ids for first in FIRST_JOBS)
    return beginner and s.memory.town.save_seen is None


def _put(s: Situation, trip: Trip, store: StorageState) -> Outcome:
    kept = {item.item_id for item in store.items}
    full = store.used is not None and store.max is not None and store.used >= store.max
    for move in goods.to_store(s):
        # A thing that stacks needs no new place.
        if full and (move.item.item_id not in kept or move.item.category in ("equipment", "card")):
            if s.config.safety.on_storage_full == "pause":
                why = f"倉庫滿了（{store.used}/{store.max}），{move.label}放不進去。清出空位後按開始"
                return Halt(setbacks.STORAGE_FULL, why)
            trip.refused[move.item.item_id] = "倉庫滿了"
            trip.note(f"倉庫滿了（{store.used}/{store.max}），{move.label}放不進去")
            continue
        args = {**_key(move.item), "amount": move.amount}
        source = s.profile.where("items", "supplies") if move.amount < move.item.amount else None
        source = source or s.where("town_service", "auto_storage")
        label = f"存倉：{move.label} × {move.amount}"
        return s.intent(ActionKind.STORAGE_PUT, args, Priority.SUPPORT, label, "超過要帶的數量", source)
    return None


def _take(s: Situation, trip: Trip, store: StorageState) -> Outcome:
    # Taken along when the storage has them, and nothing to tell the player about when it has not: silver arrows.
    needed = {item_id for item_id, _, supply in goods.supplies(s) if goods.have(s, item_id) < supply.min}
    for item_id, missing, name in goods.to_take(s):
        stacks = [item for item in store.items if item.item_id == item_id and item.amount > 0]
        if (quiver := quivers.to_take(s, store, item_id, missing, loose=bool(stacks), fits=goods.fits)) is not None:
            return quiver
        if not stacks:
            if item_id in needed:
                trip.note(f"倉庫沒有{name}")
            continue
        stack = min(stacks, key=lambda item: item.index)
        amount = goods.fits(s, item_id, min(missing, stack.amount))
        if not amount:
            trip.note(f"{name}{'的重量未知' if amount is None else '受負重上限限制'}，沒有領")
            continue
        args = {**_key(stack), "amount": amount}
        source = s.profile.where("items", "supplies")
        label = f"領倉：{name} × {amount}"
        return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, f"還差 {missing} 個", source)
    if (
        worn := next(
            (
                item
                for item in store.items
                if outfit.was_worn(s, item) and outfit.fits_now(s, item.item_id) and item.item_id not in trip.refused
            ),
            None,
        )
    ) is not None:
        label = f"領倉：{goods.name_of(s, worn)}"
        args = {**_key(worn), "amount": 1}
        return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, "任務前脫下來的", None)
    if (better := outfitting.from_storage(s, store.items)) is not None and goods.fits(s, better.item_id, 1):
        trip.fetched.add(better.item_id)
        label, source = f"領倉：{goods.name_of(s, better)}", s.profile.where("items", "gear")
        return s.intent(
            ActionKind.STORAGE_TAKE, {**_key(better), "amount": 1}, Priority.SUPPORT, label, "比身上的好", source
        )
    if (found := goods.for_sale_in(s, store.items)) is not None and (amount := goods.fits_to_sell(s, found)):
        label = f"領倉：{goods.name_of(s, found)} × {amount}"
        why = "沒有錢買彈藥或修武器" if goods.stranded(s) else "沒有錢買補給" if s.broke else "存轉職的錢"
        why = "設定為可以賣，留在倉庫沒有用" if s.profile.settings.items.clear_storage else why
        source = s.where("town_service", "auto_sell_whitelist")
        trip.cleared.add(found.item_id)
        return s.intent(
            ActionKind.STORAGE_TAKE,
            {**_key(found), "amount": amount},
            Priority.SUPPORT,
            label,
            f"{why}，拿出來賣",
            source,
        )
    return None


def _key(item: BagItem) -> dict[str, object]:
    return {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}


# --- shop ----------------------------------------------------------------------------------------


def _glass(s: Situation, trip: Trip) -> Outcome:
    """Magnifiers first, and nothing else: what is sold and bought depends on what they show."""
    seller = magnify.seller(s)
    if seller is None:
        return None
    trip.looks.buying = True
    try:
        return _shop(s, trip, seller.errand)
    finally:
        trip.looks.buying = False


def _not_offered(s: Situation, trip: Trip) -> bool:
    return any(item_id not in trip.offered for item_id, *_ in goods.to_buy(s))


def _shop(s: Situation, trip: Trip, name: str) -> Outcome:
    town, shop, label = s.memory.town, s.frame.shop, "和商人交易"
    if shop is not None and shop.open and trip.trading != name and (trip.trading or name != "shop"):
        return travel.close_windows(s)
    entry = None if name == "shop" else menu_entry(s.config.town_service.more_shops[int(name.partition(":")[2])])
    # Such a dealer has another entry for what we would sell.
    selling = goods.to_sell(s) if entry is None else []
    if not selling and not goods.to_buy(s):
        return None
    if not selling and goods.budget(s) == 0:
        capped = s.frame.pay_once == 0 and (s.me.zeny or 0) > 0
        trip.note(f"{'設定.yaml 的花費上限已用完' if capped else '沒有可用的 Zeny'}，不買補給")
        return None
    # By name: the message of the trip begins with what concerns the thing that is short.
    wares = "、".join(wanted[2] for wanted in goods.to_buy(s))
    for kind, what in ((ActionKind.SHOP_BUY, f"購買{wares}"), (ActionKind.SHOP_OPEN, "開啟商店")):
        if town.failed(kind) >= (MAX_REFUSALS if town.allowance is None else MAX_HALVINGS):
            trip.note(f"{what}被拒絕：{town.failures[kind][1]}")
            return None
    if shop is not None and shop.open:
        mode = "sell" if selling else "buy"
        if shop.mode == "choose":
            args = {"shop_key": shop.shop_key, "mode": mode}
            text = "先賣後買" if selling else "買補給"
            source = s.where("town_service", "shop_npc")
            return s.intent(ActionKind.SHOP_OPEN, args, Priority.SUPPORT, "開啟商店", text, source)
        if shop.mode != mode:
            return travel.close_windows(s)
        return _sell(s, trip, shop) if selling else _buy(s, trip, shop, name)
    if s.frame.storage is not None and s.frame.storage.open:
        return travel.close_windows(s)
    if name == "shop":
        place, source = npc_place(s, "shop_npc")
    else:
        index = int(name.partition(":")[2])
        place = parse_place(s.config.town_service.more_shops[index])
        source = s.where("town_service", "more_shops", index)
    if place is None:
        return Halt("bad_place", "商店 NPC 的位置要寫成「地圖 X Y」")
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    if town.talk is None:
        trip.visits += 1
        if trip.visits > MAX_VISITS + len(s.config.town_service.more_shops):
            trip.note(f"開了 {MAX_VISITS} 次商店還沒辦完")
            return None
    trip.trading = name
    out = talk.converse(s, npc, name, talk.nothing if entry is None else talk.entry(entry), label, source)
    if out is not None:
        return out
    if entry is not None and town.talk is not None and s.now - town.talk.last_ms < talk.ANSWER_MS:
        # The script closes the dialog first.
        return Hold(f"{label}：等商店打開")
    return Halt("shop_missing", f"{place} 的 NPC 沒有開商店，請檢查設定的位置")


def _sell(s: Situation, trip: Trip, shop: ShopState) -> Outcome:
    prices = {row.index: row.price for row in shop.sell_rows}
    items: list[dict[str, object]] = []
    texts: list[str] = []
    for move in goods.to_sell(s):
        price = prices.get(move.item.index)
        # For nothing only what we are to be rid of.
        if price is None or (not price and not goods.is_outworn(s, move.item.item_id)):
            s.memory.town.not_sold(move.item.fingerprint)
            trip.note(f"商店不收{move.label}")
            continue
        items.append({**_key(move.item), "amount": move.amount})
        trip.pawned.add(move.item.item_id)
        texts.append(f"{move.label} × {move.amount}")
        if len(items) == trip.batch:
            break
    if not items:
        return Hold("商店沒有要收的東西，重新核對")
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": items}
    source = s.profile.where("items", "sell_whitelist")
    more = f"等 {len(texts)} 種" if len(texts) > 3 else ""
    label = f"賣出{'、'.join(texts[:3])}{more}"
    return s.intent(ActionKind.SHOP_SELL, args, Priority.SUPPORT, label, "設定為可以賣", source)


def _buy(s: Situation, trip: Trip, shop: ShopState, name: str) -> Outcome:
    trip.offered |= {row.item_id for row in shop.rows}
    if (seller := magnify.seller(s)) is not None and seller.errand == trip.trading:
        magnify.see_shop(s, seller.place, shop.rows)
    if trip.potions is None and not trip.looks.buying:
        # All is sold by now. From here on the money goes down, and what is wanted stays.
        s.memory.town.potions = trip.potions = goods.reckon(s)
    wanted, notes = goods.purchases(s, shop.rows)
    last = trip.now == f"shop:{len(s.config.town_service.more_shops) - 1}" or not s.config.town_service.more_shops
    for text in notes:
        # What this shop has not, the next one may have.
        if last or not text.startswith(goods.NOT_SOLD):
            trip.note(text)
    if not wanted:
        wares = "、".join(ware[2] for ware in goods.to_buy(s))
        if ActionKind.SHOP_BUY in s.memory.town.failures:
            trip.note(f"購買{wares}被拒絕：{s.memory.town.failures[ActionKind.SHOP_BUY][1]}")
        elif wares and s.memory.town.allowance is not None:
            trip.note(f"設定.yaml 的花費上限不夠，{wares}沒有買齊")
        town = s.config.town_service
        at = town.shop_npc if name == "shop" else town.more_shops[int(name.partition(":")[2])]
        if at:
            trip.passed[" ".join(at.split())] = {item_id for item_id, *_ in goods.to_buy(s)}
        return None
    total = sum(p.amount * p.price for p in wanted)
    rows = [{"item_id": p.item_id, "amount": p.amount, "unit_price": p.price} for p in wanted]
    args = {"shop_key": shop.shop_key, "revision": shop.revision, "items": rows, "max_total": total}
    source = s.profile.where("items", "supplies")
    label = f"購買{'、'.join(f'{p.label} × {p.amount}' for p in wanted)}"
    fewer = "；設定.yaml 的花費上限不夠，先少買一些" if s.memory.town.allowance is not None else ""
    reason = f"共 {total} Zeny，可用 {goods.budget(s)}{fewer}"
    return s.intent(ActionKind.SHOP_BUY, args, Priority.SUPPORT, label, reason, source, {"zeny": total})


# --- quests --------------------------------------------------------------------------------------


def for_the_player(s: Situation, goal: QuestGoal, quest: Quest) -> Halt:
    """Finished, and nobody told us who takes it. Said once."""
    s.memory.town.handed_in.add(quest.quest_id)
    return Halt("quest_complete", f"任務「{quest.title or goal.quest}」已完成，沒有設定回報的 NPC，請玩家回報")


def _quest(s: Situation, quest_id: int) -> Outcome:
    town = s.memory.town
    found = next((entry for entry in goals.quests(s) if entry[2].quest_id == quest_id), None)
    if found is None or found[2].complete is not True:
        # It has been handed in; what is left to say is heard out.
        npc = next((u for u in s.frame.units if town.talk is not None and u.key == town.talk.npc), None)
        if npc is not None and s.frame.dialog is not None and s.frame.dialog.open:
            return talk.converse(s, npc, f"quest:{quest_id}", talk.nothing, "回報任務", s.where("quest_goals"))
        town.talk = None
        return Hold("等待對話回應") if s.waiting(*TALKING) else None
    index, goal, quest = found
    source, label = s.where("quest_goals", index), f"回報任務「{quest.title or goal.quest}」"
    place = parse_place(goal.npc)
    if place is None:
        return for_the_player(s, goal, quest)
    if (closing := travel.close_windows(s)) is not None:
        return closing
    there = travel.to_npc(s, place, label, source)
    if not isinstance(there, Unit):
        return there

    def choose(options: object, menus: int) -> int | None:
        shown = s.frame.dialog.options if s.frame.dialog else ()
        return talk.pick(goal.options[menus : menus + 1])(shown, menus)

    out = talk.converse(s, there, f"quest:{quest_id}", choose, label, source)
    if out is not None:
        return out
    if town.talk is not None and s.now - town.talk.last_ms < QUEST_MS:
        return Hold("等待任務更新")
    town.talk = None
    return Halt("quest_unconfirmed", f"{label}後任務還在，無法確認是否已領獎勵；不會再回報一次，請玩家確認")
