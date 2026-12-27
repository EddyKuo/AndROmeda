"""Off the island of the Doram: 200 Zeny for the ship, earned beside the place where one begins."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from test_town_routes import ENDLESS, PRESETS, STAGES, Shelf, plan
from town_fakes import Town

from ro_agent.behavior.town.errands import SAVE_OPTIONS
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import STRANDED, Stage, read, step_of, training
from ro_agent.engine.types import ActionKind, RunState
from ro_agent.rules import far_star
from ro_agent.sources.mock_town import FIELD, NAMES, TOWN, WEIGHTS, Npc, Page, Script, TownWorld

MEADOW, JELLOPY, KEPT = "lasa_fild01", 909, 910


def sailor(world: TownWorld) -> Script:
    yield Page("next", "你要上船嗎？")
    entries = ("搭船", "前往依斯魯得島 - 200z", "前往綿綿島 - 200z", "取消")
    if (yield Page("menu", "要去哪裡？", entries)) == 1 and (world.me.zeny or 0) >= 200:
        world.enter(TOWN, (160, 100), expected=False)


def dealer(world: TownWorld) -> Script:
    yield Page("next", "歡迎光臨。")
    if (yield Page("menu", "要什麼？", ("購買物品。", "賣掉身上的東西。"))) == 1:
        yield Page("close", "好主意！")
        world._shop_mode, world._shop_no = "sell", world._shop_no + 1


async def test_a_new_doram_earns_the_fare_and_sails(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(far_star, "FARE", far_star.FARE_DORAM)
    monkeypatch.setitem(NAMES, KEPT, "格蘭培")
    monkeypatch.setitem(WEIGHTS, KEPT, 1)
    name = f"弓箭{STRANDED}"
    stages = (*STAGES, Stage(0, 0, name, "羅札納外", MEADOW))

    def of(current: str, where: str, **town: Any) -> LoadedProfile:
        found = plan(current, where, **{**ENDLESS, "town_service": {"save_map": TOWN, **town}})
        assert found.training is not None
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    usual, poor = of("弓箭1", FIELD), of(name, MEADOW)

    def born(world: TownWorld) -> None:
        world.links[MEADOW] = {far_star.TOWN: (150, 60)}
        world.links[far_star.TOWN] = {MEADOW: (131, 378)}
        world.npcs += [
            Npc(700, "艾格葛凌", far_star.TOWN, far_star.SAILOR, sailor),
            Npc(701, "道具商人", far_star.TOWN, far_star.DEALER, dealer),
        ]
        world.pays |= {JELLOPY: 6, KEPT: 6}
        world.me = replace(world.me, map=MEADOW, cell=(48, 297), base_level=20, zeny=0, weight=300)
        world.bag = [i for i in world.bag if i.equipped]
        world.units = {}

    town = await Town(born, profile=usual, loader=Shelf(**{usual.name: usual, poor.name: poor})).begin()
    await town.until(lambda: town.controller.view().profile_name == poor.name)
    for _ in range(200):
        await town.controller.step()
    assert town.world.me.map == MEADOW and town.state is RunState.RUNNING, town.why
    town.world.give(JELLOPY, 45)
    # Something that the game keeps: the rest is sold without it.
    town.world.give(KEPT, 5)
    town.world.protected = {KEPT}
    await town.until(lambda: town.world.me.map == TOWN)
    assert [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]] == [JELLOPY], town.why
    await town.until(lambda: town.controller.view().profile_name == usual.name)
    assert town.state is RunState.RUNNING, town.why
    # Who dies wakes up on the island, until the first Kafra has saved us.
    assert any(args.get("text") in SAVE_OPTIONS for args in town.did(ActionKind.DIALOG_CHOOSE)), town.why


def test_the_doram_have_a_ground_of_their_own_to_earn_it() -> None:
    known = read(PRESETS)
    way = next(r for r in known if r.key == "summoner_magic")
    stages = training("甲", None, {4218: (way,)}, known).of_job(4218)
    ship = next(stage for stage in stages if stage.name.endswith(STRANDED))
    found = step_of(known, ship.name)
    assert found is not None and (ship.map, found[1].map) == (MEADOW, MEADOW)
