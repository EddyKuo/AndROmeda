"""Far from home without a wing: it is bought in the town where we are, when there is money for it."""

from __future__ import annotations

import json
from collections.abc import Callable
from dataclasses import replace
from pathlib import Path

import pytest
from town_fakes import Town

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import wing_shops
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, Priority, ShopState, Ticket, TicketState
from ro_agent.sources.mock_town import INDOORS, TOWN, WING, Npc, TownWorld, demo_profile
from ro_agent.sources.mock_world import _Order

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
    town = await Town(far_off(zeny, loot), profile=_profile(buy_to)).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    rows = [row for sent in town.sent(ActionKind.SHOP_BUY) for row in sent.args["items"]]
    assert sum(row["amount"] for row in rows if row["item_id"] == WING) == bought
    assert bool(town.sent(ActionKind.USE_ITEM)) == bool(bought)


async def test_beside_a_payment_without_an_answer_no_wing_is_bought() -> None:
    """Seen live after a deposit: the purchase was held back, the shop closed and opened again, five times a second."""

    def owing(world: TownWorld) -> None:
        far_off(5_000, 0)(world)
        intent = Intent(ActionKind.BANK_DEPOSIT, {"zeny": 500}, Priority.SUPPORT, "存錢", "", world.epochs)
        ticket = Ticket("lost", "lost", ActionKind.BANK_DEPOSIT, TicketState.UNKNOWN, dict(intent.args))
        world._orders["lost"] = _Order(ticket, intent)
        world._changed["lost"] = ticket

    town = await Town(owing, profile=_profile(1)).begin()
    await town.until(lambda: town.world.me.map == TOWN)
    assert not town.sent(ActionKind.SHOP_BUY) and not town.sent(ActionKind.SHOP_OPEN)


def test_the_next_shop_is_not_taken_for_the_dealer_in_wings() -> None:
    """Seen live: by wing and warper from Payon to Prontera in nineteen seconds, and each shop was closed again."""

    def at_the_shop(world: TownWorld) -> None:
        far_off(5_000, 0)(world)
        world.give(WING, 1)

    plan, memory = _profile(1), Memory()
    frame = Town(at_the_shop, profile=plan).world.frame(1)
    shop = ShopState(open=True, shop_key="1", mode="choose")

    def seen(where: str, ms: int) -> Situation:
        now = replace(frame, now_ms=frame.now_ms + ms, self=replace(frame.self, map=where), shop=shop)
        context = PlanContext(now, plan, (), Mode.ACTIVE)
        memory.town.observe(context)
        return Situation(context, memory, (), None, True)

    s = seen(FAR, 0)
    memory.town.wing_deal_ms = s.now
    bought = wing_shops.at_the_counter(seen(FAR, 1_000))
    assert isinstance(bought, Intent) and bought.kind is ActionKind.SHOP_CLOSE, "we have what we came for"
    assert wing_shops.at_the_counter(seen(INDOORS, 19_000)) is None, "this one is for the potions"


@pytest.mark.parametrize(
    ("cost", "wings", "zeny", "goes"),
    [(1_200, 0, 9_000, True), (1_200, 2, 9_000, False), (0, 0, 9_000, False), (1_200, 0, 1_500, False)],
)
def test_a_fare_is_paid_with_a_wing_in_the_bag(cost: int, wings: int, zeny: int, goes: bool) -> None:
    """Seen live: a ranger went aboard the airship at Izlude five times, and the fifth time no wing brought her back:
    nobody finds a way off it on foot, and the story was put off with her in the hold."""

    def there(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=zeny)
        world.bag = [item for item in world.bag if item.item_id != WING]
        world.enter("prontera", (120, 60), expected=True)
        if wings:
            world.give(WING, wings)

    plan, memory = _profile(3), Memory()
    frame = Town(there, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    step = QuestStep(when=When(), do="talk", npcs=(("izlude", 202, 75),), town="izlude", near=("izlude",), cost=cost)
    assert (way.wing_for_the_fare(s, step, "劇情任務") is not None) is goes
    assert (memory.town.trip is not None) is goes
    memory.town.trip, memory.town.last_trip = None, (s.now, "job")
    assert way.wing_for_the_fare(s, step, "劇情任務") is None, "the trip brought none, and another one would not either"


def far_off(zeny: int, loot: int) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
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

    return change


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
