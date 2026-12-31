"""What there is to do in town. Each errand answers with its next step, or None once it is finished.

All about one of them stands in its row of ``ERRANDS`` at the end of this file. When it is due stands in ``queue``."""

from __future__ import annotations

from collections.abc import Callable, Iterable, Sequence
from dataclasses import dataclass

from ro_agent.behavior import outfit, setbacks
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import (
    academy,
    across,
    barrow,
    brewing,
    buying,
    cards,
    counter,
    far_arrows,
    fletching,
    forge,
    goals,
    goods,
    identify,
    jobs,
    ledger,
    lessons,
    magnify,
    ores,
    outfitting,
    pharmacist,
    pushcart,
    quivers,
    refine,
    steeds,
    storing,
    talk,
    travel,
    warper,
)
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.places import Place, menu_entry, parse_place, same_map
from ro_agent.behavior.town.state import SILENT, TALKING, TRADES, Trip, count, damaged, kind_of, number_of
from ro_agent.config.models import QuestGoal
from ro_agent.engine.play import Stage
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
from ro_agent.rules.bag import BAG_SLOTS, FREE_BUTTERFLY_WING
from ro_agent.rules.card_table import PLACES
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
MAX_VISITS = 6
MAX_REFUSALS = 3
# A purchase over the player's limit is tried again with half: down to a thirty-second.
MAX_HALVINGS = 6
# After the talk the quest is gone from the list within this time.
QUEST_MS = 5_000


@dataclass(frozen=True, slots=True)
class Errand:
    # What it is and where in the round, for people.
    label: str
    stage: Stage
    # With the whole name: "shop:1" is the second of the other shops, "quest:7" the quest 7.
    step: Callable[[Situation, Trip, str], Outcome]
    # It costs something: not while nobody knows whether the last payment went through.
    pays: bool = False
    # Once done it stays done, also when the next map brings other settings.
    lasts: bool = False


def errand(name: str) -> Errand:
    """Whoever adds an errand and forgets its row hears of it at once."""
    return ERRANDS[kind_of(name)]


def at_work(trip: Trip) -> tuple[Stage, str]:
    """What the trip is doing, for people."""
    if trip.leaving:
        return Stage.RETURN, "準備離開"
    if trip.now is None:
        return Stage.RETURN, "回城"
    if trip.now == "back":
        return Stage.TRAVEL, "準備出發"
    return errand(trip.now).stage, errand(trip.now).label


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
        return _to_do(trip, wanted)
    if far_arrows.is_away(trip) and far_arrows.ERRAND not in trip.done:
        return [far_arrows.ERRAND]
    if brewing.is_away(trip) and brewing.TOOLS not in trip.done:
        return [brewing.TOOLS]
    if pharmacist.is_away(trip) and pharmacist.ERRAND not in trip.done:
        return [pharmacist.ERRAND]
    if outfitting.is_away(s, trip) and outfitting.ERRAND not in trip.done:
        # Everything else is at home.
        return [outfitting.ERRAND]
    if s.memory.town.undressing and trip.now is not None and trip.now not in trip.done:
        # Half dressed, whatever else is wanted seems to be so for that.
        return [trip.now]
    trip.had |= {i for i, amount in (trip.potions or {}).items() if goods.have(s, i) >= amount}
    identify.sort_out(s, trip)
    if trip.for_the_smith is None:
        trip.for_the_smith = _for_our_gear(s)
    if storing.leftover_is_heavy(s):
        trip.leftover.clear()
        trip.done.discard("storage")
    if brewing.goes_back(s, trip):
        brewing.go_back(trip)
    town = s.config.town_service
    repair = town.auto_repair and bool(town.repair_npc) and damaged(s.frame) > 0
    going_on = s.memory.town.talk.about if s.memory.town.talk else None
    # Her fee alone may change what is wanted. A talk that is begun is ended, or its window stands in every way.
    broke = (s.me.zeny or 0) < goods.least_fee(s)
    talking = going_on == "storage" or (going_on == "save" and not broke)
    # Her fee alone may make us poor: what is begun at the storage is ended before we go and sell.
    at_storage = talking or (s.frame.storage is not None and s.frame.storage.open)
    # Else the way there would be for nothing: the NPC sends such a novice away.
    opens = s.knows_basics(STORAGE_LEVEL)
    storage = town.auto_storage and bool(town.storage_npc)
    storage = storage and (
        talking or (opens and not trip.only_buys and goods.fee_is_worth_it(s) and _uses_storage(s, trip))
    )
    shop = bool(town.shop_npc or town.more_shops) and bool(
        goods.sale_pays(s) or (not goods.penniless(s) and buying.takes_any(s))
    )
    # Seen live: what was made out on the way to be sold led a merchant from Prontera to the arrows of Lighthalzen, ten
    # minutes on foot.
    shop = shop and not trip.no_shop
    light = (s.me.weight or 0) * 100 < town.light_below_pct * (s.me.max_weight or 0)
    if light and not at_storage and broke and ("shop" in trip.done or not (shop and goods.sale_pays(s))):
        # Seen live: with 8 Zeny left from the shop an archer went to the storage all the same. A swordman with 23 did
        # too, 49 seconds on foot: it had bought all it could, so the shop was no errand any more, and never "done".
        storage = False
    first = shop and bool(town.shop_npc) and bool(goods.to_sell(s) or buying.sold_at(s, town.shop_npc))
    poor = goods.budget(s) < goods.FEE_ZENY
    if poor and s.config.goal.max_zeny_spent and s.config.safety.retry_times and not (shop and goods.to_sell(s)):
        # Its fee counts too. Without that limit the NPC says whether it is enough.
        storage = storage and (s.me.zeny or 0) < goods.FEE_ZENY
    # Not worth a try when we cannot pay the fee.
    fetch = magnify.to_fetch(s, trip) and (at_storage or (opens and not poor))
    # While we stand there, unless it takes the sale to have room for them.
    at_once = fetch and (s.me.weight or 0) * 100 < FETCH_FIRST_PCT * (s.me.max_weight or 0)
    # What the storage has for it comes first.
    crafts, brews = fletching.due(s), brewing.due(s)
    # Too little Zeny for the repair: see what the sale brings.
    late = repair and goods.budget(s) < damaged(s.frame) * s.config.town_service.repair_zeny
    service = [
        # On the way in from the field; then a wing brings us home from everywhere.
        (SAVE, _saves_first(s)),
        # Before anything else: a restart forgets that it was worn.
        ("wear", bool(_to_wear(s))),
        ("repair", repair and not late),
        # Before anything is put away or sold: what it is decides on that.
        ("glass", not trip.no_shop and magnify.to_order(s, trip, goods.for_glasses(s))),
        ("identify", magnify.due(s, trip)),
        # As often as it takes: out of the cart, over the counter.
        (f"{barrow.UNLOAD}:{trip.loads}", (not storage or "storage" in trip.done) and barrow.to_unload(s)),
        # What was found is put away before anything is sold or bought. Arrows are made before others are bought.
        *(
            ((fletching.ERRAND, crafts), (brewing.ERRAND, brews), ("shop", first), ("storage", storage))
            if poor and goods.to_sell(s) and not at_storage
            else (
                ("storage", storage),
                ("fetch", at_once),
                (fletching.ERRAND, crafts),
                (brewing.ERRAND, brews),
                ("shop", first),
            )
        ),
        ("fetch", fetch and not at_once),
        # For what the first shop has not.
        *(
            (f"shop:{i}", _not_offered(s, trip) and buying.sold_at(s, place))
            for i, place in enumerate(town.more_shops)
            if shop
        ),
        (f"{barrow.FILL}:{trip.fills}", barrow.to_fill(s, trip)),
        ("repair", late),
        # After the potions and before the better armour.
        (steeds.ERRAND, steeds.due(s)),
        # Before the dear things: what he makes is sold when we are back.
        (pharmacist.ERRAND, pharmacist.due(s, trip)),
        # With what is left when all of that is done.
        (outfitting.ERRAND, outfitting.due(s, trip)),
        (far_arrows.ERRAND, far_arrows.due(s, trip)),
        (brewing.TOOLS, brewing.is_short(s, trip)),
        # And what we wear then is made better.
        (cards.ERRAND, cards.due(s, trip)),
        (refine.ERRAND, refine.due(s, trip)),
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
    names = _to_do(trip, wanted)
    if not {"storage", "shop"} & set(names) and pharmacist.goes_back(s, trip):
        return queue(s, trip)
    return names


def _to_do(trip: Trip, wanted: Iterable[tuple[str, bool]]) -> list[str]:
    # Looked up also when it is not due, so that a missing row shows on the first trip of any test.
    return list(dict.fromkeys(name for name, on in wanted if errand(name) and on and name not in trip.done))


def _uses_storage(s: Situation, trip: Trip) -> bool:
    if (
        any(outfit.fits_now(s, kept[0]) for kept in s.memory.town.undressed)
        or storing.to_store(s)
        or barrow.to_put_away(s)
        or goods.stranded(s)
        or (storing.to_take(s) and not goods.penniless(s))
        or _to_clear(s, trip)
        or (not trip.stored and _to_fetch(s, trip))
    ):
        return True
    return outfitting.look_first(s, trip) or brewing.look_first(s, trip)


def _for_our_gear(s: Situation) -> dict[int, int]:
    """Ore, cards and herbs that this trip is to have with it, out of the bag and the storage."""
    return {**forge.from_storage(s), **cards.from_storage(s), **pharmacist.from_storage(s)}


def _to_fetch(s: Situation, trip: Trip) -> dict[int, int]:
    """Of that, what lies in the storage."""
    have, refused, known = ores.in_the_bag(s), trip.refused.get(ActionKind.STORAGE_TAKE, {}), s.memory.town.stored
    return {
        item_id: min(amount - have[item_id], known[item_id])
        for item_id, amount in (trip.for_the_smith or {}).items()
        if have[item_id] < amount and known.get(item_id) and item_id not in refused
    }


def _to_clear(s: Situation, trip: Trip) -> bool:
    """While it is open, something in the storage is still to come out and be sold on this trip."""
    store = s.frame.storage
    if not s.profile.settings.items.clear_storage or store is None or not store.open or "shop" in trip.done:
        return False
    return (found := storing.for_sale_in(s, store.items)) is not None and storing.fits_to_sell(s, found) > 0


def run(s: Situation, trip: Trip, name: str) -> Outcome:
    if s.config.safety.keep_going and errand(name).pays:
        if (why := ledger.unsettled(s)) is not None:
            return Halt("unsettled", why)
    stores = s.config.safety.keep_going and name in ("storage", "fetch")
    if stores and (lost := s.locked(*barrow.MOVES)) is not None:
        # Nothing could be put in or taken out, and the Kafra wants her fee all the same.
        if ledger.late(s, lost):
            return Hold("等待手推車搬動的結果")
        return Halt("unsettled", "手推車上一次搬動的結果不明，對帳前不再存取倉庫")
    out = errand(name).step(s, trip, name)
    if isinstance(out, Intent) and out.kind in TRADES and (lost := s.locked(*TRADES)) is not None:
        # The bag shows it, but the client has not settled it: no second trade beside it (266 §7.4).
        what = goods.names_of(s, lost) or "修理"
        if ledger.late(s, lost):
            return Hold(f"等待上一筆交易（{what}）對帳")
        return Halt("unknown_result", f"上一筆交易（{what}）還沒對帳完成，不再送出新的交易")
    return out


# --- repair --------------------------------------------------------------------------------------


def _repair(s: Situation, trip: Trip) -> Outcome:
    town, label = s.memory.town, "修理裝備"
    need, left = damaged(s.frame) * s.config.town_service.repair_zeny, goods.budget(s)
    if left < need:
        trip.note(f"修理要 {need:,} Zeny，可用的只有 {left:,}")
        return None
    if town.failed(ActionKind.REPAIR) >= MAX_REFUSALS:
        asked = max(need, town.repair_asked)
        trip.note(f"修理 {damaged(s.frame)} 件要 {asked:,} Zeny，被拒絕：{town.failures[ActionKind.REPAIR][1]}")
        return None
    place, source = npc_place(s, "repair_npc")
    if place is None:
        return Halt("bad_place", "修裝 NPC 的位置要寫成「地圖 X Y」")
    if (closing := talk.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, place, label, source)
    if not isinstance(npc, Unit):
        return npc
    # The game sets all of it aside from the player's limits, so the usual price, and more only when the NPC has named
    # a higher one. A price far off the usual one is for the player to look at.
    most = min(left, max(need, min(town.repair_asked, 2 * need)))
    args = {"target": npc.key, "max_total": most}
    reason = f"有 {damaged(s.frame)} 件損壞，最多花 {most:,} Zeny"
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
    args = item.args()
    label = f"穿上{goods.name_of(s, item)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "修好了", s.where("town_service", "auto_repair"))


# --- storage -------------------------------------------------------------------------------------


def _storage(s: Situation, trip: Trip) -> Outcome:
    store = opened(s, trip)
    if not isinstance(store, StorageState):
        return store
    trip.stored = True
    if trip.silent >= SILENT:
        why = f"連續 {SILENT} 次都沒有存進去或領出來，這趟先不用倉庫"
        trip.note(f"倉庫沒有回應，{why}")
        s.skip("倉庫沒有回應", why, loud=True)
        return None
    if not trip.smith_asked:
        # Now we know what lies there.
        trip.smith_asked = True
        trip.for_the_smith = _for_our_gear(s)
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
    left_there = {*s.memory.town.refused(ActionKind.STORAGE_TAKE), *trip.looks.odd}
    dusty = [i for i in store.items if i.identified is False and i.amount > 0 and i.item_id not in left_there]
    free = BAG_SLOTS - len(s.frame.bag) - s.config.loot.min_free_slots
    item = next((i for i in dusty if free > 0 and magnify.liftable(s, i)), None)
    if item is None or not magnify.room(s, trip):
        trip.looks.full = item is None
        return None
    label, source = f"領倉：{goods.name_of(s, item)} × 1", s.profile.where("items", "identify")
    why = f"倉庫裡還有 {len(dusty)} 件沒鑑定"
    return s.intent(ActionKind.STORAGE_TAKE, item.args(1), Priority.SUPPORT, label, why, source)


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
        return talk.close_windows(s)
    left = goods.budget(s, For.FEE)
    if s.memory.town.talk is None and left < min(goods.FEE_ZENY, s.me.zeny or 0):
        # With no more Zeny than that there is nothing to go over the limit with, and the NPC says whether it is enough.
        trip.note(f"設定.yaml 的花費上限只剩 {left:,} Zeny 可以花，不夠付倉庫的手續費，沒有存倉")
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
    if (closing := talk.close_windows(s)) is not None:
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
    return s.here in warper.NEAR and npc_place(s, "storage_npc")[0] is not None


def _guild_first(s: Situation) -> bool:
    """With a wing in the bag nothing from the shops is needed for that way, and the new job wants other things."""
    return s.me.job_id in NOVICES and count(s.frame.bag, FREE_BUTTERFLY_WING) > 0 and jobs.due(s) is not None


def _save(s: Situation, trip: Trip) -> Outcome:
    if (closing := talk.close_windows(s)) is not None:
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
    for move in storing.to_store(s):
        # A thing that stacks needs no new place.
        if full and (move.item.item_id not in kept or move.item.category in ("equipment", "card")):
            if s.config.safety.on_storage_full == "pause":
                why = f"倉庫滿了（{store.used}/{store.max}），{move.label}放不進去。清出空位後按開始"
                return Halt(setbacks.STORAGE_FULL, why)
            trip.refuse(ActionKind.STORAGE_PUT, move.item.item_id, "倉庫滿了")
            trip.note(f"倉庫滿了（{store.used}/{store.max}），{move.label}放不進去")
            continue
        args = move.item.args(move.amount)
        source = s.profile.where("items", "supplies") if move.amount < move.item.amount else None
        source = source or s.where("town_service", "auto_storage")
        label = f"存倉：{move.label} × {move.amount:,}"
        why = ores.why_put_by(s, move.item) or "超過要帶的數量"
        return s.intent(ActionKind.STORAGE_PUT, args, Priority.SUPPORT, label, why, source)
    return None


def _take_gear(s: Situation, trip: Trip, store: StorageState) -> Outcome:
    refused = s.memory.town.refused(ActionKind.STORAGE_TAKE)
    if (
        worn := next(
            (
                item
                for item in store.items
                if outfit.was_worn(s, item) and outfit.fits_now(s, item.item_id) and item.item_id not in refused
            ),
            None,
        )
    ) is not None:
        label = f"領倉：{goods.name_of(s, worn)}"
        args = worn.args(1)
        return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, "任務前脫下來的", None)
    if (better := outfitting.from_storage(s, store.items, lambda it: bool(buying.fits(s, it, 1)))) is not None:
        trip.fetched.add(better.item_id)
        label, source = f"領倉：{goods.name_of(s, better)}", s.profile.where("items", "gear")
        return s.intent(ActionKind.STORAGE_TAKE, better.args(1), Priority.SUPPORT, label, "比身上的好", source)
    return None


def _take(s: Situation, trip: Trip, store: StorageState) -> Outcome:
    # What we wear first: arrows and potions fill the bag up to its limit, and then no armour finds room.
    if (gear := _take_gear(s, trip, store)) is not None:
        return gear
    # Taken along when the storage has them, and nothing to tell the player about when it has not: silver arrows.
    needed = {item_id for item_id, _, supply in goods.supplies(s) if goods.have(s, item_id) < supply.min}
    for item_id, missing, name in storing.to_take(s):
        stacks = [item for item in store.items if item.item_id == item_id and item.amount > 0]
        if (quiver := quivers.to_take(s, store, item_id, missing, loose=bool(stacks), fits=buying.fits)) is not None:
            return quiver
        if not stacks:
            if item_id in needed:
                trip.note(f"倉庫沒有{name}")
            continue
        stack = min(stacks, key=lambda item: item.index)
        amount = buying.fits(s, item_id, min(missing, stack.amount))
        if not amount:
            trip.note(f"{name}{'的重量未知' if amount is None else '受負重上限限制'}，沒有領")
            continue
        args = stack.args(amount)
        source = s.profile.where("items", "supplies")
        label = f"領倉：{name} × {amount:,}"
        return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, f"還差 {missing:,} 個", source)
    for item_id, amount in _to_fetch(s, trip).items():
        alike = [item for item in store.items if item.item_id == item_id and item.amount > 0]
        found = max(alike, key=lambda item: item.refine or 0, default=None)
        if found is not None and (fits := buying.fits(s, item_id, min(amount, found.amount))):
            what, why = ("cards", "插卡片要用") if item_id in PLACES else ("refine", "精煉裝備要用")
            if item_id in pharmacist.FOR_HIM:
                what, why = "craft", "要換成藥水"
            label, source = f"領倉：{goods.name_of(s, found)} × {fits:,}", s.profile.where("items", what)
            return s.intent(ActionKind.STORAGE_TAKE, found.args(fits), Priority.SUPPORT, label, why, source)
    if (found := storing.for_sale_in(s, store.items)) is not None and (amount := storing.fits_to_sell(s, found)):
        label = f"領倉：{goods.name_of(s, found)} × {amount:,}"
        why = "沒有錢買彈藥或修武器" if goods.stranded(s) else "沒有錢買補給" if s.broke else "存轉職的錢"
        why = "設定為可以賣，留在倉庫沒有用" if s.profile.settings.items.clear_storage else why
        source = s.where("town_service", "auto_sell_whitelist")
        trip.cleared.add(found.item_id)
        return s.intent(
            ActionKind.STORAGE_TAKE,
            found.args(amount),
            Priority.SUPPORT,
            label,
            f"{why}，拿出來賣",
            source,
        )
    return None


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
    town, label = s.memory.town, "和商人交易"
    entry = None if name == "shop" else menu_entry(s.config.town_service.more_shops[number_of(name)])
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
    most = MAX_REFUSALS if town.allowance is None else MAX_HALVINGS
    for kind, what in ((ActionKind.SHOP_BUY, f"購買{wares}"), (ActionKind.SHOP_OPEN, "開啟商店")):
        if (refusal := counter.refused(s, most, kind)) is not None:
            trip.note(f"{what}被拒絕：{refusal}")
            if town.allowance is None:
                # What this one keeps for himself the next one may have.
                trip.offered -= {item_id for item_id, *_ in goods.to_buy(s)}
            return None
    mode, why = (counter.SELL, "先賣後買") if selling else (counter.BUY, "買補給")
    # One that was open before we came is as good as the usual one.
    ours = trip.trading == name or (name == "shop" and not trip.trading)
    shop = counter.window(s, mode, label, why, s.where("town_service", "shop_npc"), ours=ours)
    if isinstance(shop, ShopState):
        return _sell(s, trip, shop) if selling else _buy(s, trip, shop, name)
    if shop is not None:
        return shop
    if name == "shop":
        place, source = npc_place(s, "shop_npc")
    else:
        index = number_of(name)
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
    patience = 0 if entry is None else talk.ANSWER_MS
    out = counter.speak(s, npc, place, name, label, source, entry=entry, patience_ms=patience)
    if isinstance(out, Halt) and out.code == "shop_missing":
        return Halt(out.code, f"{out.reason}，請檢查設定的位置")
    return out


def _sell(s: Situation, trip: Trip, shop: ShopState) -> Outcome:
    prices, moves = counter.offers(shop), list[counter.Move]()
    for move in goods.to_sell(s):
        price = prices.get(move.item.index)
        # For nothing only what we are to be rid of.
        if price is None or (not price and not goods.goes_for_nothing(s, move.item.item_id)):
            s.memory.town.not_sold(move.item.fingerprint)
            trip.note(f"商店不收{move.label}")
            continue
        moves.append(move)
        trip.pawned.add(move.item.item_id)
        if len(moves) == trip.batch:
            break
    if not moves:
        return Hold("商店沒有要收的東西，重新核對")
    texts = [f"{move.label} × {move.amount:,}" for move in moves]
    more = f"等 {len(texts)} 種" if len(texts) > 3 else ""
    label = f"賣出{'、'.join(texts[:3])}{more}"
    return counter.sell(s, shop, moves, label, "設定為可以賣", s.profile.where("items", "sell_whitelist"))


def _buy(s: Situation, trip: Trip, shop: ShopState, name: str) -> Outcome:
    trip.offered |= {row.item_id for row in shop.rows}
    if (seller := magnify.seller(s)) is not None and seller.errand == trip.trading:
        magnify.see_shop(s, seller.place, shop.rows)
    if trip.potions is None and not trip.looks.buying:
        # All is sold by now. From here on the money goes down, and what is wanted stays.
        s.memory.town.potions = trip.potions = goods.reckon(s)
        trip.had |= {i for i, amount in trip.potions.items() if goods.have(s, i) >= amount}
    wanted, notes = buying.purchases(s, shop.rows)
    last = trip.now == f"shop:{len(s.config.town_service.more_shops) - 1}" or not s.config.town_service.more_shops
    for text in notes:
        # What this shop has not, the next one may have.
        if last or not text.startswith(buying.NOT_SOLD):
            trip.note(text)
    if not wanted:
        wares = "、".join(ware[2] for ware in goods.to_buy(s))
        if ActionKind.SHOP_BUY in s.memory.town.failures:
            trip.note(f"購買{wares}被拒絕：{s.memory.town.failures[ActionKind.SHOP_BUY][1]}")
        elif wares and s.memory.town.allowance is not None:
            trip.note(f"設定.yaml 的花費上限不夠，{wares}沒有買齊")
        town = s.config.town_service
        at = town.shop_npc if name == "shop" else town.more_shops[number_of(name)]
        if at:
            trip.passed[" ".join(at.split())] = {item_id for item_id, *_ in goods.to_buy(s)}
        return None
    total = sum(p.amount * p.price for p in wanted)
    label = f"購買{'、'.join(f'{p.label} × {p.amount:,}' for p in wanted)}"
    fewer = "；設定.yaml 的花費上限不夠，先少買一些" if s.memory.town.allowance is not None else ""
    reason = f"共 {total:,} Zeny，可用 {goods.budget(s):,}{fewer}"
    return counter.buy(s, shop, wanted, label, reason, s.profile.where("items", "supplies"))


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
    if (closing := talk.close_windows(s)) is not None:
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


# --- all of them ---------------------------------------------------------------------------------


def _change_job(s: Situation, trip: Trip) -> Outcome:
    """And back to the storage when that has something which only the new job can use."""
    before = trip.new_job
    out = jobs.change(s, trip)
    if trip.new_job and not before and _has_for_the_new_job(s):
        # Seen live: a high novice went to the storage and then to the guild, and that was it for the trip. The bow lay
        # there, so none was bought either, and with 8.8 million Zeny the archer kept a dagger from level 10 to 59.
        trip.stored = False
        trip.done -= {"storage", "fetch"}
    return out


def _has_for_the_new_job(s: Situation) -> bool:
    town = s.memory.town
    if any(outfit.fits_now(s, item_id) for item_id, *_ in town.undressed):
        return True
    return outfitting.from_storage(s, town.wardrobe or ()) is not None


def _one(step: Callable[[Situation, Trip], Outcome]) -> Callable[[Situation, Trip, str], Outcome]:
    """For an errand of which there is only one."""
    return lambda s, trip, _: step(s, trip)


ERRANDS: dict[str, Errand] = {
    academy.ERRAND: Errand("到學院註冊", Stage.ERRAND, _one(academy.register)),
    lessons.ERRAND: Errand("領新手翅膀", Stage.ERRAND, _one(lessons.attend)),
    SAVE: Errand("在卡普拉存檔", Stage.ERRAND, _one(_save)),
    "wear": Errand("穿回裝備", Stage.REPAIR, _one(_wear), lasts=True),
    "repair": Errand("修理裝備", Stage.REPAIR, _one(_repair), pays=True, lasts=True),
    "glass": Errand("買放大鏡", Stage.SUPPLY, _one(_glass), pays=True, lasts=True),
    "identify": Errand("鑑定裝備", Stage.REPAIR, _one(identify.step), lasts=True),
    fletching.ERRAND: Errand("用材料做箭", Stage.SUPPLY, _one(fletching.step)),
    brewing.ERRAND: Errand("用藥草做藥水", Stage.SUPPLY, _one(brewing.step)),
    brewing.TOOLS: Errand("買做藥水的材料", Stage.SUPPLY, _one(brewing.shop), pays=True),
    "storage": Errand("存取倉庫", Stage.STORE, _one(_storage), pays=True, lasts=True),
    "fetch": Errand("取出沒鑑定的裝備", Stage.STORE, _one(_fetch), pays=True, lasts=True),
    pushcart.ERRAND: Errand("租手推車", Stage.SUPPLY, _one(_pushcart)),
    # ":n" for the n-th time.
    barrow.UNLOAD: Errand("拿手推車裡的東西去賣", Stage.SELL, _one(barrow.unload)),
    barrow.FILL: Errand("把藥水放進手推車", Stage.SUPPLY, _one(barrow.fill)),
    "shop": Errand("買賣補給", Stage.SUPPLY, _shop, pays=True),
    steeds.ERRAND: Errand("租坐騎", Stage.SUPPLY, _one(steeds.fetch)),
    pharmacist.ERRAND: Errand(pharmacist.LABEL, Stage.SUPPLY, _one(pharmacist.step), pays=True),
    outfitting.ERRAND: Errand("買裝備", Stage.SUPPLY, _one(outfitting.shop), pays=True),
    far_arrows.ERRAND: Errand(far_arrows.LABEL, Stage.SUPPLY, _one(far_arrows.fetch), pays=True),
    # They look themselves whether anything may be paid with: something of ours may be off.
    cards.ERRAND: Errand(cards.LABEL, Stage.REPAIR, _one(cards.step)),
    refine.ERRAND: Errand(refine.LABEL, Stage.REPAIR, _one(refine.step)),
    "quest": Errand("回報任務", Stage.ERRAND, lambda s, _, name: _quest(s, int(name.removeprefix("quest:")))),
    "job": Errand("轉職", Stage.ERRAND, _one(_change_job)),
}
LASTING = frozenset(name for name, errand_ in ERRANDS.items() if errand_.lasts)
