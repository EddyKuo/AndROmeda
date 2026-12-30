"""The arrow that belongs to the bow: shot before what the settings name, and fetched from the one dealer who has it."""

from __future__ import annotations

import importlib
import pkgutil
from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import shafts
from ro_agent.behavior import town as town_steps
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.behavior.town import errands, far_arrows, goods
from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import FarArrows, LightBag
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, SourceRef
from ro_agent.rules.arrow_table import FAR, GHOSTS, PAIRS
from ro_agent.sources.mock_town import (
    BOW,
    FIRE_ARROW,
    RED_BLOOD,
    TOWN,
    WARPER,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
)
from ro_agent.sources.mock_world import ARROW

HUNTER_BOW, HUNTING_ARROW = 1718, 1774
PRICE = 5
DEALER = "mora 106 117 2"


@pytest.fixture(autouse=True)
def _a_pair(monkeypatch: pytest.MonkeyPatch) -> None:
    """The bow of the mock world and its fire arrow stand for the two."""
    monkeypatch.setitem(PAIRS, BOW, (FIRE_ARROW, 50))
    monkeypatch.setitem(FAR, FIRE_ARROW, (DEALER, PRICE, 1))


def archer(**more: Any) -> LoadedProfile:
    service = {"gear_shops": [f"{TOWN} 1 1"], "save_map": TOWN, **more.pop("town_service", {})}
    supplies = {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}, "蝴蝶翅膀": {"min": 1, "buy_to": 1, "max_price": 500}}
    items = {"supplies": supplies, "sell_whitelist": ["傑勒比結晶"], "gear": {"enabled": True}}
    return demo_profile(items, **{"server_features": {"tw_warper": True}, "town_service": service, **more})


def by_the_warper(world: TownWorld) -> Script:
    where = yield Page("menu", "要去哪裡呢？", (f"普隆德拉（{TOWN}）", "妖精村 茉拉（mora）", "離開"))
    if where == 0:
        world.enter(TOWN, (156, 180), expected=False)
    elif where == 1:
        world.enter("mora", (56, 25), expected=False)


def rich(zeny: int = 300_000, bow: int = 0) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=zeny)
        world.npcs = [npc for npc in world.npcs if npc.unit_id != WARPER]
        world.npcs.append(Npc(WARPER, "免費傳送師", "prt_fild08", (166, 372), by_the_warper))
        world.npcs.append(Npc(702, "箭筒製作師", "mora", (106, 117), sells=frozenset({FIRE_ARROW}), entry=1))
        world.links["mora"] = {}
        world.prices |= {FIRE_ARROW: PRICE, WING: 300}
        world.bag.append(new_item(40, WING, 1))

    return change


def at(town: Town, plan: LoadedProfile, memory: Memory | None = None) -> Situation:
    return Situation(PlanContext(town.world.frame(1), plan, (), Mode.ACTIVE), memory or Memory(), (), None, True)


def test_what_belongs_together() -> None:
    assert PAIRS[HUNTER_BOW] == (HUNTING_ARROW, 50) and FAR[HUNTING_ARROW][0] == DEALER


def test_the_pair_comes_first_but_not_among_ghosts() -> None:
    plan = archer()
    s = at(Town(rich(), profile=plan), plan)
    assert list(shafts.refs(s)) == [FIRE_ARROW, "箭矢"] and goods.ammo(s) == {FIRE_ARROW, ARROW}
    for ghosts in sorted(GHOSTS)[:2]:
        frame = replace(s.frame, self=replace(s.me, map=ghosts))
        there = replace(s, context=replace(s.context, frame=frame))
        assert list(shafts.refs(there)) == ["箭矢", FIRE_ARROW]


def test_what_the_player_has_written_stays() -> None:
    plan = archer()
    for file, ours in (("presets/jobs/bow_ranged.yaml", True), ("設定.yaml", False)):
        told = replace(plan, sources={plan.path_of("config", "combat", "auto_ammo"): SourceRef(file, 1, 1)})
        assert (shafts.belongs(at(Town(rich(), profile=told), told)) is not None) is ours


@pytest.mark.parametrize(
    ("zeny", "stored", "level", "goes"),
    [(300_000, 0, 78, True), (10_000, 0, 78, False), (300_000, 700, 78, False), (300_000, 0, 20, False)],
)
def test_when_it_is_worth_the_way(zeny: int, stored: int, level: int, goes: bool) -> None:
    plan = archer()
    town = Town(rich(zeny), profile=plan)
    town.world.me = replace(town.world.me, map="prontera", weight=2_000, base_level=level)
    s = at(town, plan)
    trip = s.memory.town.trip = Trip("no_supply", "", 0)
    assert not far_arrows.due(s, trip), "nobody has looked into the storage yet"
    s.memory.town.wardrobe, s.memory.town.stored = (), {FIRE_ARROW: stored}
    assert far_arrows.due(s, trip) is goes


async def test_they_are_fetched_put_on_and_kept() -> None:
    town = await Town(rich(), profile=archer()).begin()
    await town.until(lambda: any(i["item_id"] == FIRE_ARROW for b in town.did(ActionKind.SHOP_BUY) for i in b["items"]))
    assert town.world.me.map == "mora", town.why
    await town.until(lambda: town.world.me.ammo_item_id == FIRE_ARROW)
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    bought = [i for b in town.did(ActionKind.SHOP_BUY) for i in b["items"] if i["item_id"] == FIRE_ARROW]
    assert len(bought) == 1 and bought[0]["amount"] >= FarArrows().buy[0], "once, and enough"
    assert town.world.me.map != "mora" and town.world.me.ammo_item_id == FIRE_ARROW, town.why
    carried = sum(item.amount for item in town.world.bag if item.item_id == FIRE_ARROW)
    assert carried <= LightBag().own_arrows_first, "the rest lies in the storage, and is not dragged along"


def test_the_wing_that_brought_them_back_is_bought_again() -> None:
    """It was meant for the next way home, and the shop had been closed before they left for Mora."""
    plan = archer()
    town = Town(rich(), profile=plan)
    town.world.me = replace(town.world.me, map="prontera", weight=2_000)
    town.world.bag = [item for item in town.world.bag if item.item_id != WING]
    s = at(town, plan)
    trip = s.memory.town.trip = Trip("no_supply", "", 0)
    trip.shafts, trip.bought, trip.done = FIRE_ARROW, {FIRE_ARROW, WING}, {"storage", "shop"}
    s.memory.town.wardrobe = ()
    assert isinstance(far_arrows.fetch(s, trip), Hold) and not far_arrows.is_away(trip)
    trip.done.add("storage")
    assert "shop" in errands.queue(s, trip)


async def test_without_the_dealer_the_trip_goes_on() -> None:
    def change(world: TownWorld) -> None:
        rich()(world)
        world.npcs = [npc for npc in world.npcs if npc.map != "mora"]

    town = await Town(change, profile=archer()).begin()
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.world.me.map == "mora")
    await town.until(lambda: town.controller.view().stats.kills > kills + 2)
    assert town.world.me.ammo_item_id == ARROW, town.why


@pytest.mark.parametrize("only_buys", [False, True])
def test_before_the_dealer_of_a_quest_the_storage_waits(only_buys: bool) -> None:
    """Seen live: in Comodo three things were made out, one of them for the storage, and the way led to Prontera and
    back before the boots of the quest were bought."""
    plan = archer()
    town = Town(rich(), profile=plan)
    town.world.bag.append(new_item(41, RED_BLOOD, 3))
    s = at(town, plan)
    trip = s.memory.town.trip = Trip("job", "", 0, only_buys=only_buys)
    assert ("storage" in errands.queue(s, trip)) is not only_buys


def test_each_errand_has_a_name_of_its_own() -> None:
    """Seen live: this one was called as that of the arrows we make, so whoever had wood for arrows went to the dealer
    in Mora for nothing, and no arrows were made any more."""
    paths = [f"{town_steps.__name__}.{module.name}" for module in pkgutil.iter_modules(town_steps.__path__)]
    found = [importlib.import_module(path) for path in paths]
    names = [module.ERRAND for module in found if hasattr(module, "ERRAND")]
    assert len(names) > 5 and len(names) == len(set(names)), sorted(names)
