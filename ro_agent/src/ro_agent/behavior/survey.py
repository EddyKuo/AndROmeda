"""Where in the round we are and what the next trip does with the bag, in words for the console.

It asks the same rules as the trip itself (behavior.town.goods), so the console never tells another story than the run.
It changes nothing: a replay without a console has to come to the same decisions.
"""

from __future__ import annotations

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import areas, goods
from ro_agent.behavior.town.state import Trip, count
from ro_agent.engine.play import Fate, Planned, Stage, Stock, Survey
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import BagItem

_ERRANDS = {
    "repair": (Stage.REPAIR, "修理裝備"),
    "wear": (Stage.REPAIR, "穿回裝備"),
    "storage": (Stage.STORE, "存取倉庫"),
    "gear": (Stage.SUPPLY, "買裝備"),
    "job": (Stage.ERRAND, "轉職"),
    "quest": (Stage.ERRAND, "回報任務"),
    "back": (Stage.TRAVEL, "準備出發"),
}
_ORDER = (Fate.SELL, Fate.STORE, Fate.KEEP, Fate.WORN)


def look(context: PlanContext, memory: Memory, running: bool) -> Survey:
    s = Situation(context, memory, (), None, True)
    # What the trip has worked out for its frame stays as it was.
    kept = memory.town.reckoned
    try:
        stage, doing = _stage(s) if running else (None, "")
        read = "bag" not in s.frame.unread
        town = s.config.town_service
        return Survey(
            stage=stage,
            doing=doing,
            stocks=_stocks(s) if read else (),
            bag=_bag(s) if read else None,
            home_weight_pct=town.return_weight_pct if town.enabled else None,
        )
    finally:
        memory.town.reckoned = kept


def _stage(s: Situation) -> tuple[Stage | None, str]:
    town = s.memory.town
    trip = town.trip
    if s.me.map is None:
        return None, ""
    if s.me.alive is False:
        return Stage.RETURN, "倒地了，回存檔點"
    if trip is None:
        if areas.on_ground(s) or areas.follows(s):
            return Stage.HUNT, ""
        wanted = s.config.lock_map.map
        return Stage.TRAVEL, "" if wanted is None else f"前往 {s.label('map', wanted)}"
    if town.resting:
        return Stage.REST, trip.reason
    stage, part = _errand(s, trip)
    return stage, f"{trip.reason}｜{part}"


def _errand(s: Situation, trip: Trip) -> tuple[Stage, str]:
    if trip.leaving:
        return Stage.RETURN, "準備離開"
    name = (trip.now or "").partition(":")[0]
    if name != "back" and areas.in_field(s):
        return Stage.RETURN, "回城"
    if name == "shop":
        return (Stage.SELL, "賣東西") if goods.to_sell(s) else (Stage.SUPPLY, "買補給")
    return _ERRANDS.get(name, (Stage.RETURN, "回城"))


def _stocks(s: Situation) -> tuple[Stock, ...]:
    found = [
        Stock(item_id, label, count(s.frame.bag, item_id), supply.min, goods.carried(supply))
        for item_id, label, supply in goods.supplies(s)
        if goods.carried(supply)
    ]
    on = s.me.ammo_item_id
    if on and all(entry.item_id != on for entry in found):
        name = next((goods.name_of(s, item) for item in s.frame.bag if item.item_id == on), s.label("item", on))
        found.insert(0, Stock(on, name, count(s.frame.bag, on)))
    return tuple(found)


def _bag(s: Situation) -> tuple[Planned, ...]:
    town = s.config.town_service
    sold = {move.item.index: move.amount for move in goods.to_sell(s)} if town.enabled else {}
    stores = town.enabled and town.auto_storage and bool(town.storage_npc)
    wanted = {move.item.index: move.amount for move in goods.to_store(s)}
    rules = {item_id: goods.carried(supply) for item_id, _, supply in goods.supplies(s)}
    used = goods.in_use(s)
    found = []
    for item in s.frame.bag:
        name = goods.name_of(s, item)
        if item.equipped:
            found.append(Planned(item.index, name, item.amount, Fate.WORN, 0, "正在用"))
        elif item.index in sold:
            found.append(Planned(item.index, name, item.amount, Fate.SELL, sold[item.index], "設定為可以賣"))
        elif item.index in wanted and stores:
            why = _why_store(s, item, rules)
            found.append(Planned(item.index, name, item.amount, Fate.STORE, wanted[item.index], why))
        else:
            why = "要存倉，但沒有開自動存倉" if item.index in wanted else _why_keep(s, item, rules, used)
            found.append(Planned(item.index, name, item.amount, Fate.KEEP, 0, why))
    return tuple(sorted(found, key=lambda thing: (_ORDER.index(thing.fate), thing.index)))


def _why_store(s: Situation, item: BagItem, rules: dict[int, int]) -> str:
    if item.item_id in rules:
        return f"超過要帶的 {rules[item.item_id]:,} 個"
    if item.fingerprint in s.memory.town.unsold:
        return "商店不收"
    return goods.why_not_sold(s, item) or "沒有開自動賣東西"


def _why_keep(s: Situation, item: BagItem, rules: dict[int, int], used: set[int]) -> str:
    trip = s.memory.town.trip
    if item.favorite:
        return "你鎖定的東西"
    if item.damaged:
        return "壞了，等修理"
    if item.item_id in rules:
        return f"補給，要帶 {rules[item.item_id]:,} 個"
    if item.item_id in used:
        return "設定裡會用到"
    if trip is not None and item.item_id in trip.refused:
        return f"這趟被拒絕：{trip.refused[item.item_id]}"
    if item.bound:
        return "綁定的東西，留在身上"
    return "設定為留在身上"
