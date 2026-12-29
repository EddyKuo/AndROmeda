"""Off the island of the Doram: 200 Zeny for the ship, earned beside the place where one begins."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from test_town_routes import ENDLESS, PRESETS, STAGES, Shelf, plan
from town_fakes import Town

from ro_agent.behavior import voyage
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Situation
from ro_agent.behavior.town.errands import SAVE_OPTIONS
from ro_agent.config.models import ItemsFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import STRANDED, Stage, read, step_of, training
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, RunState
from ro_agent.rules import far_star
from ro_agent.sources.mock_town import FIELD, NAMES, TOWN, WEIGHTS, Npc, Page, Script, TownWorld, new_item

MEADOW, JELLOPY, KEPT = "lasa_fild01", 909, 910
# The first is of the group 頭飾材料, as the jellopy is; the second of none.
FLUFF, SHELL = 914, 915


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


@pytest.mark.parametrize(
    ("own", "loot"),
    [
        ({}, JELLOPY),
        # What the player keeps is not sold for the fare either. Of what is not named anywhere it is made.
        ({"supplies": {FLUFF: {"excess": "keep"}}}, SHELL),
        ({"groups": {"頭飾材料": "store"}}, SHELL),
    ],
    ids=["nothing", "one", "group"],
)
async def test_a_new_doram_earns_the_fare_and_sails(
    monkeypatch: pytest.MonkeyPatch, own: dict[str, Any], loot: int
) -> None:
    monkeypatch.setattr(far_star, "FARE", far_star.FARE_DORAM)
    for item_id, called in {KEPT: "加勒結晶", FLUFF: "毛", SHELL: "蛹殼"}.items():
        monkeypatch.setitem(NAMES, item_id, called)
        monkeypatch.setitem(WEIGHTS, item_id, 1)
    name = f"弓箭{STRANDED}"
    stages = (*STAGES, Stage(0, 0, name, "羅札納外", MEADOW))

    def of(current: str, where: str, **town: Any) -> LoadedProfile:
        found = plan(current, where, **{**ENDLESS, "town_service": {"save_map": TOWN, **town}})
        assert found.training is not None
        items = ItemsFile.model_validate(own)
        found = replace(found, settings=found.settings.model_copy(update={"items": items}))
        return replace(found, training=replace(found.training, stages={"bow": stages}))

    usual, poor = of("弓箭1", FIELD), of(name, MEADOW)

    def born(world: TownWorld) -> None:
        world.links[MEADOW] = {far_star.TOWN: (150, 60)}
        world.links[far_star.TOWN] = {MEADOW: (131, 378)}
        world.npcs += [
            Npc(700, "艾格葛凌", far_star.TOWN, far_star.SAILOR, sailor),
            Npc(701, "道具商人", far_star.TOWN, far_star.DEALER, dealer),
        ]
        world.pays |= {JELLOPY: 6, KEPT: 6, FLUFF: 6, SHELL: 6}
        world.me = replace(world.me, map=MEADOW, cell=(48, 297), base_level=20, zeny=0, weight=300)
        world.bag = [i for i in world.bag if i.equipped]
        world.units = {}

    town = await Town(born, profile=usual, loader=Shelf(**{usual.name: usual, poor.name: poor})).begin()
    await town.until(lambda: town.controller.view().profile_name == poor.name)
    for _ in range(200):
        await town.controller.step()
    assert town.world.me.map == MEADOW and town.state is RunState.RUNNING, town.why
    if own:
        town.world.give(FLUFF, 45)
    # Enough for a second way to the dealer: the jellopies of the hunt may go alone the first time.
    town.world.give(loot, 65)
    # Something that the game keeps: the rest is sold without it.
    town.world.give(KEPT, 5)
    town.world.protected = {KEPT}
    await town.until(lambda: town.world.me.map == TOWN)
    sold = [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]]
    assert sold[-1] == loot and set(sold) <= {JELLOPY, loot}, town.why
    assert town.world.has(FLUFF) + town.world.has_stored(FLUFF) == (45 if own else 0)
    await town.until(lambda: town.controller.view().profile_name == usual.name)
    assert town.state is RunState.RUNNING, town.why
    # Who dies wakes up on the island, until the first Kafra has saved us.
    assert any(args.get("text") in SAVE_OPTIONS for args in town.did(ActionKind.DIALOG_CHOOSE)), town.why


KEEPS_ALL = {"default_excess": "keep"}


@pytest.mark.parametrize(
    ("items", "sells", "goods"),
    [
        ({}, True, {JELLOPY, FLUFF, SHELL}),
        ({"groups": {"頭飾材料": "store"}}, True, {SHELL}),
        # What is named goes before the group and before all the rest, as in every other town.
        ({"groups": {"頭飾材料": "store"}, "sell_whitelist": [FLUFF]}, True, {FLUFF, SHELL}),
        ({**KEEPS_ALL, "sell_whitelist": [FLUFF]}, True, {FLUFF}),
        ({"goal": {FLUFF: 100}}, True, {JELLOPY, SHELL}),
        # Nothing may be sold: it would hunt there for good.
        (KEEPS_ALL, True, None),
        ({}, False, None),
    ],
)
def test_the_fare_is_made_of_what_the_player_lets_us_sell(
    monkeypatch: pytest.MonkeyPatch, items: dict[str, Any], sells: bool, goods: set[int] | None
) -> None:
    for item_id, called in {FLUFF: "毛", SHELL: "蛹殼"}.items():
        monkeypatch.setitem(NAMES, item_id, called)
        monkeypatch.setitem(WEIGHTS, item_id, 1)

    def born(world: TownWorld) -> None:
        world.me = replace(world.me, map=MEADOW, cell=(48, 297), job_id=4218, zeny=0)
        world.bag = [new_item(20 + at, item_id, 45) for at, item_id in enumerate((JELLOPY, FLUFF, SHELL))]
        world.units = {}

    own = dict(items)
    goal = {"goal": {"stock": own.pop("goal")}} if "goal" in own else {}
    found = plan(
        "弓箭1", FIELD, **{**ENDLESS, "town_service": {"save_map": TOWN, "auto_sell_whitelist": sells}, **goal}
    )
    found = replace(found, settings=found.settings.model_copy(update={"items": ItemsFile.model_validate(own)}))
    frame = Town(born, profile=found).world.frame(1)
    s = Situation(PlanContext(frame, found, (), Mode.ACTIVE), Memory(), (), None, True)
    out = voyage.step(s)
    if goods is None:
        assert isinstance(out, Halt) and out.code == "no_fare" and "不准賣東西" in out.reason
    else:
        assert not isinstance(out, Halt) and {i.item_id for i in voyage._goods(s)} == goods


def test_the_doram_have_a_ground_of_their_own_to_earn_it() -> None:
    known = read(PRESETS)
    way = next(r for r in known if r.key == "summoner_magic")
    stages = training("甲", None, {4218: (way,)}, known).of_job(4218)
    ship = next(stage for stage in stages if stage.name.endswith(STRANDED))
    found = step_of(known, ship.name)
    assert found is not None and (ship.map, found[1].map) == (MEADOW, MEADOW)
