"""An archer without a bow: seen live after a change of job. It held a knife, got a bow, and sold it."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import bows, weapons
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.config.job_quests import read
from ro_agent.config.models import JobChange
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, BagItem, Intent, Mode, RunState, SelfState
from ro_agent.rules.bow_table import ARCHERS, BOWS
from ro_agent.sources.mock_town import FALCHION, FIELD, NAMES, WEIGHTS, TownWorld, demo_profile, new_item

KNIFE, COMPOSITE, CROSSBOW, HUNTERS, RANGERS = 1201, 1704, 1710, 1718, 1737
ARCHER, HUNTER, KNIGHT = 3, 11, 7
PRESETS = Path(__file__).parents[3] / "presets"
SELLS: dict[str, Any] = {"supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}}, "equipment": "sell"}


def bow(index: int, item_id: int, **more: Any) -> BagItem:
    return replace(new_item(index, COMPOSITE, 1, **more), item_id=item_id, fingerprint=f"{item_id}-{index}")


def world_with(*bows: BagItem, job: int = ARCHER, level: int = 60, heavy: bool = False) -> Any:
    def change(world: TownWorld) -> None:
        knife = replace(new_item(2, FALCHION, 1), item_id=KNIFE, equipped=True, worn_in=2, fits_in=2)
        world.bag = [knife, *(item for item in world.bag if item.index != 2), *bows]
        world.me = replace(world.me, job_id=job, base_level=level)
        for item in bows:
            world.pays[item.item_id] = 500
        if heavy:
            world.me = replace(world.me, weight=6_100)

    return change


async def held(*bows: BagItem, **more: Any) -> list[int]:
    town = await Town(world_with(*bows, **more)).begin()
    for _ in range(40):
        await town.controller.step()
    return [item.item_id for item in town.world.bag if item.equipped and item.item_id in (KNIFE, *BOWS)]


async def test_the_best_bow_that_can_be_held_goes_on() -> None:
    found = (bow(60, COMPOSITE), bow(61, CROSSBOW), bow(62, HUNTERS))
    assert await held(*found) == [CROSSBOW], "the last one is for hunters"
    assert await held(*found, job=HUNTER) == [HUNTERS]
    assert await held(*found, level=10) == [COMPOSITE], "too young for the others"


@pytest.mark.parametrize("change", [{"identified": False}, {"damaged": True}])
async def test_a_bow_that_cannot_be_held_stays_in_the_bag(change: dict[str, Any]) -> None:
    assert await held(bow(61, CROSSBOW, **change)) == [KNIFE]


async def test_no_bow_without_arrows() -> None:
    def unarmed(world: TownWorld) -> None:
        world_with(bow(61, CROSSBOW))(world)
        world.me = replace(world.me, ammo_item_id=None)

    profile = demo_profile()
    config = profile.settings.config
    bare = config.model_copy(update={"combat": config.combat.model_copy(update={"auto_ammo": []})})
    settings = profile.settings.model_copy(update={"config": bare})
    town = await Town(unarmed, profile=replace(profile, settings=settings)).begin()
    for _ in range(40):
        await town.controller.step()
    assert not town.did(ActionKind.EQUIP)


def test_a_bow_that_a_monster_took_off_is_not_asked_for_until_it_can_be_held() -> None:
    """Each refusal makes the next try later, and long after the hand was free again the archer still had none."""

    def stands(*statuses: int) -> Situation:
        world = Town(world_with(bow(61, CROSSBOW))).world
        world.me = replace(world.me, statuses=statuses)
        return Situation(PlanContext(world.frame(1), demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)

    stripped = stands(50)
    assert weapons.hold_one(stripped) is None
    assert any("卸下" in skipped.reason for skipped in stripped.skipped)
    assert isinstance(weapons.hold_one(stands()), Intent)


async def test_only_archers() -> None:
    assert await held(bow(61, CROSSBOW), job=KNIGHT) == [KNIFE]


async def test_a_better_bow_is_not_sold(monkeypatch: pytest.MonkeyPatch) -> None:
    """The one in hand is the measure: a worse one is what nobody needs any more."""

    monkeypatch.setitem(WEIGHTS, CROSSBOW, 900)
    monkeypatch.setitem(NAMES, CROSSBOW, "弩")

    def found(world: TownWorld) -> None:
        world.bag += [bow(60, COMPOSITE), bow(61, CROSSBOW, identified=False)]
        world.pays |= {COMPOSITE: 500, CROSSBOW: 500}
        world.me = replace(world.me, weight=6_100)

    town = await Town(found, profile=demo_profile(SELLS)).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    sold = [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]]
    assert COMPOSITE in sold and CROSSBOW not in sold


@pytest.mark.parametrize(
    ("job", "changes", "kept"),
    [
        (ARCHER, [], {CROSSBOW}),
        (ARCHER, [{"to": "獵人"}], {CROSSBOW, HUNTERS}),
        (0, [{"to": "弓箭手"}, {"to": "獵人"}], {CROSSBOW, HUNTERS}),
        (0, [], set()),
        (KNIGHT, [], set()),
    ],
)
def test_nor_one_for_the_job_that_comes_next(job: int, changes: list[dict[str, Any]], kept: set[int]) -> None:
    profile = demo_profile(SELLS)
    s: Any = SimpleNamespace(
        me=SelfState(job_id=job, base_level=50),
        frame=SimpleNamespace(bag=[]),
        config=SimpleNamespace(job_change=[JobChange.model_validate(change) for change in changes]),
        profile=SimpleNamespace(job_quests=read(PRESETS), names=profile.names),
    )
    assert {item for item in (CROSSBOW, HUNTERS, RANGERS) if bows.is_better(s, bow(60, item))} == kept


def test_what_the_table_knows() -> None:
    assert (BOWS[CROSSBOW].attack, BOWS[CROSSBOW].level, BOWS[CROSSBOW].rank) == (65, 18, 0)
    assert (ARCHERS[ARCHER], ARCHERS[HUNTER], BOWS[HUNTERS].rank) == (0, 1, 1)
