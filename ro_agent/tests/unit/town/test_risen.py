"""Up again after a death: nobody stands in town until the HP has come back by itself."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town, demo_profile

from ro_agent.behavior.memory import Mend
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town import errands, goods, travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import TownMemory, Trip
from ro_agent.engine.types import SelfState
from ro_agent.sources.mock_town import FIELD, RED_POTION, TOWN, WHITE_POTION, TownWorld


def _fell(world: TownWorld) -> None:
    world.enter(TOWN, (156, 180), expected=True)
    for potion in (WHITE_POTION, RED_POTION):
        world._take(potion, world.has(potion))
    world.me = replace(world.me, hp=5, zeny=490_000)


def _planner(town: Town) -> RulePlanner:
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    return planner


async def test_the_shops_are_asked_once_more_before_any_waiting() -> None:
    """Seen live: a ranger with 490,000 Zeny sat beside the storage for minutes, for all its errands were "done"."""
    town = Town(_fell, profile=demo_profile(sit_auto={"enabled": False}))
    memory = _planner(town)._memory
    memory.refit_since_ms, memory.mend = 0, Mend()
    await town.begin()
    memory.town.trip = Trip(code="no_supply", reason="補給不足", since_ms=0)
    memory.town.trip.done = {"storage", "shop:tool", "shop:arrow", "shop:potion", "shop"}
    await town.until(lambda: town.world.has(WHITE_POTION) > 0 and town.world.me.map == FIELD, 3_000)
    assert not any("等自然回復" in decision.reason for decision in town.tape.decisions[-2_000:] if decision.reason)


async def test_a_death_ends_the_trip_that_was_going_on() -> None:
    town = await Town(profile=demo_profile(safety={"keep_going": True, "on_death": "respawn"})).begin()
    memory = _planner(town)._memory
    await town.until(lambda: memory.town.trip is not None)
    before = memory.town.trip
    town.world.hurt_to(0)
    await town.until(lambda: not town.world.me.alive)
    await town.until(lambda: bool(town.world.me.alive))
    await town.controller.step()
    assert memory.town.trip is not before


@pytest.mark.parametrize("named", [(152, 326), (146, 89), (151, 29)])
def test_a_novice_is_saved_by_the_gate_it_comes_in_by(named: tuple[int, int]) -> None:
    """Seen live: 46 seconds to the Kafra at the north end and 22 back."""
    assert errands.by_the_gate(Place("prontera", named)).cell == (151, 29)
    assert errands.by_the_gate(Place("payon", (181, 104))).cell == (181, 104)


@pytest.mark.parametrize(("cell", "hops"), [((167, 372), False), ((167, 200), True)])
def test_nobody_flies_home_from_beside_the_warper(cell: tuple[int, int], hops: bool, monkeypatch: Any) -> None:
    """Seen live: out of the city to him, for he leads to the shops, and home by wing from there: eight wings."""
    town = TownMemory()
    town.save_asked = True
    s: Any = SimpleNamespace(
        me=SelfState(map="prt_fild08", cell=cell, job_id=2),
        here="prt_fild08",
        memory=SimpleNamespace(town=town),
        config=SimpleNamespace(town_service=SimpleNamespace(save_map="prontera")),
        profile=SimpleNamespace(names=SimpleNamespace(label=lambda kind, name: name)),
        label=lambda kind, name: name,
        where=lambda *_: None,
        waiting=lambda *_: None,
        locked=lambda *_: None,
        now=100_000,
        frame=SimpleNamespace(skills=()),
    )
    monkeypatch.setattr(travel, "is_home", lambda s, name: name != "prt_fild08")
    monkeypatch.setattr(travel.areas, "in_field", lambda s: True)
    monkeypatch.setattr(travel, "wing_home", lambda *_: "a wing")
    assert (travel.hop(s, "prt_in") == "a wing") is hops


@pytest.mark.parametrize(("storage", "fee"), [("prontera 152 326", 40), ("izlude 128 148", 20), ("", 20)])
def test_the_storage_of_the_capital_costs_forty(storage: str, fee: int) -> None:
    """Seen live: a mage with 28 Zeny walked 33 seconds to the storage to be told that it costs 40."""
    s: Any = SimpleNamespace(config=SimpleNamespace(town_service=SimpleNamespace(storage_npc=storage)))
    assert goods.least_fee(s) == fee


@pytest.mark.parametrize(("bag", "pays"), [((2352, 1243), False), ((2352, 909), True), ((), False)])
def test_the_outgrown_gear_of_the_academy_is_no_way_to_the_shop(
    bag: tuple[int, ...], pays: bool, monkeypatch: Any
) -> None:
    """Seen live: 210 seconds from the guild in Izlude to the shop of Prontera, and 0 Zeny for it."""
    moves = [SimpleNamespace(item=SimpleNamespace(item_id=item_id)) for item_id in bag]
    monkeypatch.setattr(goods, "to_sell", lambda s: moves)
    s: Any = SimpleNamespace()
    assert goods.sale_pays(s) is pays
