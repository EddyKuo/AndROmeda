"""A weapon in the bag and none in the hand: seen live with a ninja, who sold the dagger from the change of job."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.engine.types import ActionKind, BagItem
from ro_agent.rules.weapon_table import HOLDERS, WEAPONS
from ro_agent.sources.mock_town import FALCHION, FIELD, NAMES, WEIGHTS, TownWorld, demo_profile, new_item

KNIFE, ASURA, RIFLE, CLAYMORE = 1201, 13010, 13180, 1163
NINJA, GUNSLINGER, KNIGHT, TAEKWON = 25, 24, 7, 4046
SHIELD = 2101
SELLS: dict[str, Any] = {"supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}}, "equipment": "sell"}


def weapon(index: int, item_id: int, **more: Any) -> BagItem:
    slots = 34 if WEAPONS[item_id].both_hands else 2
    return replace(
        new_item(index, FALCHION, 1, **more), item_id=item_id, fingerprint=f"{item_id}-{index}", wear_slots=slots
    )


def world_with(*found: BagItem, job: int = NINJA, level: int = 60, heavy: bool = False) -> Any:
    def change(world: TownWorld) -> None:
        world.bag = [*(item for item in world.bag if not (item.equipped and (item.wear_slots or 0) & 2)), *found]
        world.me = replace(world.me, job_id=job, base_level=level)
        world.pays |= {item.item_id: 500 for item in found}
        if heavy:
            world.me = replace(world.me, weight=6_100)

    return change


async def held(*found: BagItem, **more: Any) -> list[int]:
    town = await Town(world_with(*found, **more)).begin()
    for _ in range(40):
        await town.controller.step()
    return [item.item_id for item in town.world.bag if item.equipped and item.item_id in WEAPONS]


async def test_an_empty_hand_takes_the_best_the_job_can_hold() -> None:
    found = (weapon(60, KNIFE), weapon(61, ASURA), weapon(62, RIFLE))
    assert await held(*found) == [ASURA]
    assert await held(*found, level=5) == [KNIFE], "too young for the other"
    assert await held(*found, job=GUNSLINGER) == [RIFLE]


async def test_who_fights_with_the_feet_holds_none() -> None:
    assert await held(weapon(60, KNIFE), job=TAEKWON) == []


async def test_a_full_hand_stays_as_it_is() -> None:
    mine = replace(weapon(60, KNIFE), equipped=True, equip_slots=2)
    assert await held(mine, weapon(61, ASURA)) == [KNIFE]


async def test_the_shield_stays_on() -> None:
    shield = replace(new_item(63, FALCHION, 1), item_id=SHIELD, equipped=True, equip_slots=32, wear_slots=32)
    assert await held(weapon(60, KNIFE), weapon(61, CLAYMORE), job=KNIGHT) == [CLAYMORE]
    assert await held(weapon(60, KNIFE), weapon(61, CLAYMORE), shield, job=KNIGHT) == [KNIFE]


async def test_nothing_is_done_on_a_guess() -> None:
    """Something is worn, and the game does not say where."""
    worn = replace(new_item(63, FALCHION, 1), equipped=True, equip_slots=None, wear_slots=None)
    assert await held(weapon(61, ASURA), worn) == [FALCHION]


@pytest.mark.parametrize("change", [{"identified": False}, {"damaged": True}])
async def test_what_cannot_be_held_stays_in_the_bag(change: dict[str, Any]) -> None:
    assert await held(weapon(61, ASURA, **change)) == []


async def test_the_only_weapon_is_not_sold(monkeypatch: pytest.MonkeyPatch) -> None:
    """Too young for it, so that it cannot go on. What the job can never hold is sold as before."""
    monkeypatch.setitem(WEIGHTS, ASURA, 40)
    monkeypatch.setitem(NAMES, ASURA, "阿修羅")
    found = (new_item(60, FALCHION, 1, identified=False), weapon(61, ASURA))
    town = await Town(world_with(*found, level=5, heavy=True), profile=demo_profile(SELLS)).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)) and town.world.me.map == FIELD)
    sold = [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]]
    assert FALCHION in sold and ASURA not in sold


def test_what_the_table_knows() -> None:
    assert (WEAPONS[ASURA].level, WEAPONS[RIFLE].both_hands) == (12, True)
    assert WEAPONS[ASURA].holders >> HOLDERS[NINJA] & 1 and not WEAPONS[RIFLE].holders >> HOLDERS[NINJA] & 1
    assert TAEKWON not in HOLDERS and 3 not in HOLDERS, "feet, and bows"
