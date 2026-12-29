"""Where in the round we are and what the next trip does with the bag, in words for the console.

It asks the same rules as the trip itself (behavior.town.goods), so the console never tells another story than the run.
It changes nothing: a replay without a console has to come to the same decisions.
"""

from __future__ import annotations

from ro_agent.behavior import aims
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import areas, departure, errands, forge, goods, storing
from ro_agent.behavior.town.state import Trip, count, kind_of
from ro_agent.engine.play import Fate, Planned, Stage, Stock, Survey
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import BagItem
from ro_agent.rules import map_names

_ORDER = (Fate.SELL, Fate.STORE, Fate.KEEP, Fate.WORN)


def look(context: PlanContext, memory: Memory, running: bool) -> Survey:
    s = Situation(context, memory, (), None, True)
    # The one of the last look. Before the first the bag is shown for the quest that will come first all the same.
    s.quest = memory.chosen or progress.for_a_job(s)
    # What the trip has not settled yet stays open.
    town, trip = memory.town, memory.town.trip
    ripe_ms = town.ripe_ms
    short = (trip.short, trip.poor) if trip is not None else None
    try:
        stage, doing = _stage(s) if running else (None, "")
        read = "bag" not in s.frame.unread
        return Survey(
            stage=stage,
            doing=doing,
            stocks=_stocks(s) if read else (),
            bag=_bag(s) if read else None,
            home_weight_pct=s.config.town_service.return_weight_pct if departure.helps(s, "overweight") else None,
            home_for_stock=departure.helps(s, "no_supply"),
            aims=aims.ahead(s),
        )
    finally:
        town.ripe_ms = ripe_ms
        if trip is not None and short is not None:
            trip.short, trip.poor = short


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
        return Stage.TRAVEL, "" if wanted is None else f"前往{map_names.told(s.label('map', wanted))}"
    if town.resting:
        return Stage.REST, trip.reason
    stage, part = _errand(s, trip)
    return stage, f"{trip.reason}｜{part}"


def _errand(s: Situation, trip: Trip) -> tuple[Stage, str]:
    stage, part = errands.at_work(trip)
    if not trip.leaving and trip.now != "back" and areas.in_field(s):
        return Stage.RETURN, "回城"
    if not trip.leaving and kind_of(trip.now or "") == "shop":
        return (Stage.SELL, "賣東西") if goods.to_sell(s) else (Stage.SUPPLY, "買補給")
    return stage, part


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
    """By the same verdict that the trip acts on, with its reason."""
    town = s.config.town_service
    stores = town.auto_storage and bool(town.storage_npc)
    found = []
    for one in storing.verdicts(s):
        fate, moves, why = Fate.KEEP, 0, one.why
        if one.item.equipped:
            fate, why = Fate.WORN, _worn(s, one.item, why)
        elif (one.sell or one.store) and not town.enabled:
            why = "沒有開自動回城，留在身上"
        elif one.sell:
            fate, moves = Fate.SELL, one.sell
        elif one.store and stores:
            fate, moves = Fate.STORE, one.store
        elif one.store:
            why = "要存倉，但沒有開自動存倉"
        found.append(Planned(one.item.index, _as_in_the_game(s, one.item), one.item.amount, fate, moves, why))
    return tuple(sorted(found, key=lambda thing: (_ORDER.index(thing.fate), thing.index)))


def _as_in_the_game(s: Situation, item: BagItem) -> str:
    """「+4 獵弓」."""
    name = goods.name_of(s, item)
    return f"+{item.refine} {name}" if item.refine and not name.startswith("+") else name


def _worn(s: Situation, item: BagItem, why: str) -> str:
    """With what it holds, and what is still to be done with it."""
    parts = [why]
    if item.has_cards:
        parts.append(f"插著{'、'.join(goods.called(s, card) for card in item.cards or () if card)}")
    if goal := forge.still_to(s, item):
        parts.append(f"還要精煉到 +{goal}")
    return "；".join(parts)
