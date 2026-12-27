"""Far from home without a wing: it is bought in the town where we are, when there is money for it."""

from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path

import pytest
from town_fakes import Town

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import wing_shops
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode
from ro_agent.sources.mock_town import INDOORS, TOWN, WING, Npc, TownWorld, demo_profile

FAR, JELLOPY = "payon", 909
PRESETS = Path(__file__).parents[3] / "presets"


def _profile(buy_to: int) -> LoadedProfile:
    wings = {"min": 1, "keep": buy_to, "buy_to": buy_to} if buy_to else {}
    supplies = {"白色藥水": {"min": 0, "keep": 1, "buy_to": 1}} | ({"蝴蝶翅膀": wings} if wings else {})
    return demo_profile(
        {"supplies": supplies, "sell_whitelist": ["傑勒比結晶"]},
        town_service={"save_map": TOWN},
        server_features={"tw_warper": True},
    )


@pytest.mark.parametrize(
    ("zeny", "buy_to", "loot", "bought"),
    # 1,000 stay with us in this plan.
    [(2_300, 1, 0, 1), (1_500, 1, 0, 0), (1_100, 1, 600, 1), (50_000, 0, 0, 0)],
)
async def test_the_wing_is_bought_before_the_long_way_home(zeny: int, buy_to: int, loot: int, bought: int) -> None:
    def far_off(world: TownWorld) -> None:
        place = wing_shops.SHOPS[FAR]
        world.npcs.append(Npc(900, "道具商人", place.map, place.cell, shop=True))
        world.links[FAR] = {TOWN: (20, 20)}
        world.links[TOWN] = {**world.links[TOWN], FAR: (300, 300)}
        weight = (world.me.max_weight or 0) * 8 // 10
        world.me = replace(world.me, map=FAR, cell=(180, 230), zeny=zeny, weight=weight)
        world.bag = [item for item in world.bag if item.item_id not in (WING, JELLOPY)]
        world.units = {}
        world.prices[WING] = 1_000
        if loot:
            world.give(JELLOPY, loot)
            world.pays[JELLOPY] = 3

    town = await Town(far_off, profile=_profile(buy_to)).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    rows = [row for sent in town.sent(ActionKind.SHOP_BUY) for row in sent.args["items"]]
    assert sum(row["amount"] for row in rows if row["item_id"] == WING) == bought
    assert bool(town.sent(ActionKind.USE_ITEM)) == bool(bought)


def test_the_dealers_are_where_the_server_has_them() -> None:
    known = json.loads((PRESETS / "towns.json").read_text(encoding="utf-8"))
    sold = {place for town in known.values() for place, goods in town["shops"].items() if str(WING) in goods}
    places = {f"{place.map} {place.cell[0]} {place.cell[1]}" for place in wing_shops.SHOPS.values()}
    # Towns that no plan has for a home, so they are not in that file.
    near = {f"{place.map} {place.cell[0]} {place.cell[1]}" for name, place in wing_shops.SHOPS.items() if name in known}
    assert near <= sold
    # Towns that no plan has for a home, so they are not in that file.
    assert {place.split()[0] for place in places - sold} == {
        "hu_in01",
        "ra_in01",
        "ve_in",
        "mosk_in",
        "har_in01",
        "tur_dun01",
    }


@pytest.mark.parametrize(("here", "storage"), [(INDOORS, False), (TOWN, True)])
def test_beside_the_dealer_the_storage_is_left_out(here: str, storage: bool) -> None:
    """Seen live: ten cells from him a merchant went to the storage at the gate first, and back again, 80 seconds."""

    def there(world: TownWorld) -> None:
        world.enter(here, (120, 60), expected=True)

    plan = _profile(1)
    frame = Town(there, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), Memory(), (), None, True)
    way.fetch_wings(s, "先補蝴蝶翅膀")
    assert s.memory.town.trip is not None and ("storage" not in s.memory.town.trip.done) is storage
