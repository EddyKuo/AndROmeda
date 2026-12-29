"""At the counter of a shop, whoever comes there: for the supplies, for gear, for the wing home, for the lesson of a
novice. All of them pay, so the same is asked of all."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from typing import Any

import pytest
from test_academy import HELPER_TEXTS, novice, with_helper
from test_outfit import KNIFE, RICH, STILETTO, gear, world_with
from test_outfit import known as known
from test_outfit import profile as gear_plan
from test_wing_shops import far_off
from town_fakes import Town

from ro_agent.behavior.town import counter
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Intent, RunState, ShopRow, ShopState, TicketState
from ro_agent.sources import mock_town
from ro_agent.sources.mock_town import (
    FIELD,
    INDOORS,
    RED_POTION,
    TOWN,
    WHITE_POTION,
    WING,
    Npc,
    TownWorld,
    demo_profile,
)
from ro_agent.sources.mock_world import Extra, MockWorld

BUY, SELL, OPEN = ActionKind.SHOP_BUY, ActionKind.SHOP_SELL, ActionKind.SHOP_OPEN


@dataclass(frozen=True)
class Desk:
    """Who comes for ``item``, and where the way leads once that is over."""

    item: int
    change: Callable[[TownWorld], None]
    plan: Callable[..., LoadedProfile]
    ends: str = FIELD
    # As often as this the same is tried.
    tries: int = 3


def _dry(world: TownWorld) -> None:
    world_with(gear(60, KNIFE, on=True), sold={STILETTO: 19_500}, zeny=RICH)(world)
    world.bag = [item for item in world.bag if item.category != "healing"]


def _novice(world: TownWorld) -> None:
    with_helper(novice())(world)
    world.me = replace(world.me, zeny=100, map="izlude", cell=(120, 200), max_weight=30_000)


def _short(world: TownWorld) -> None:
    world.bag = [replace(item, amount=2) if item.item_id == WHITE_POTION else item for item in world.bag]
    world.me = replace(world.me, weight=3_000)


def _wing_plan(**more: Any) -> LoadedProfile:
    supplies = {"白色藥水": {"min": 0, "keep": 1, "buy_to": 1}, "蝴蝶翅膀": {"min": 1, "keep": 1, "buy_to": 1}}
    town, features = {"save_map": TOWN}, {"tw_warper": True}
    return demo_profile({"supplies": supplies}, town_service=town, server_features=features, **more)


DESKS = {
    "supplies": Desk(WHITE_POTION, _short, demo_profile),
    "gear": Desk(STILETTO, _dry, lambda **more: gear_plan(sold={STILETTO: 19_500}, **more), tries=2),
    "wing": Desk(WING, far_off(2_300, 0), _wing_plan, ends=TOWN, tries=2),
    "lesson": Desk(RED_POTION, _novice, lambda **more: demo_profile(server_features={"novice_academy": True}, **more)),
}
every_desk = pytest.mark.parametrize("name", DESKS)


@pytest.fixture(autouse=True)
def wares(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in HELPER_TEXTS.items():
        monkeypatch.setitem(mock_town.NAMES, item_id, name)
        monkeypatch.setitem(mock_town.WEIGHTS, item_id, 0)


class Refuses(Extra):
    """The first ``times`` orders of this kind for this thing."""

    def __init__(self, kind: ActionKind, times: int, item_id: int | None = None) -> None:
        self.kind, self.left, self.item_id = kind, times, item_id
        self.asked = 0

    def refuse(self, world: MockWorld, intent: Intent) -> str | None:
        if intent.kind is not self.kind or (self.item_id is not None and self.item_id not in _items(intent)):
            return None
        self.asked += 1
        self.left -= 1
        return "ServerRefused: no" if self.left >= 0 else None


def _items(intent: Intent) -> list[int]:
    return [row["item_id"] for row in intent.args.get("items", ())]  # type: ignore[union-attr, call-overload, index]


def bought(town: Town, item_id: int) -> int:
    rows = [row for args in town.did(BUY) for row in args["items"]]
    return sum(row["amount"] for row in rows if row["item_id"] == item_id)


def asked_for(town: Town, item_id: int) -> int:
    return sum(item_id in _items(intent) for intent in town.sent(BUY))


def is_over(town: Town, desk: Desk) -> Callable[[], bool]:
    """Back where we go on from, after we have been elsewhere."""
    away = [False]

    def over() -> bool:
        here = town.world.me.map
        away[0] = away[0] or here != desk.ends
        return away[0] and here == desk.ends and town.world._goal is None

    return over


@every_desk
async def test_what_it_came_for_is_bought_once(name: str) -> None:
    desk = DESKS[name]
    town = await Town(desk.change, profile=desk.plan()).begin()
    await town.until(is_over(town, desk), 20_000)
    assert town.state is RunState.RUNNING, town.why
    assert asked_for(town, desk.item) == 1 and bought(town, desk.item) > 0


@every_desk
@pytest.mark.parametrize("when", ["before", "after"])
@pytest.mark.parametrize("keep_going", [False, True])
async def test_a_payment_without_an_answer_is_never_sent_again(name: str, when: str, keep_going: bool) -> None:
    """Whether it went through or not, and whether the run goes on beside it or waits for the player."""
    desk = DESKS[name]
    town = Town(desk.change, profile=desk.plan(safety={"keep_going": keep_going}))
    lost: list[int] = []

    def breaks(world: TownWorld) -> None:
        world.breaks_at = (BUY, when)

    town.world.on_order[BUY] = breaks
    await town.begin()
    for _ in range(5):
        for _ in range(1_500):
            assert await town.controller.step()
            if not town.world.connected:
                lost.append(town.world.now_ms)
                town.world.reconnect()
            if town.state is not RunState.RUNNING:
                break
        if town.state is not RunState.RUNNING:
            # Nor does the player open the way to a second one by pressing start.
            town.go_on()
            await town.controller.step()
    assert len(lost) == 1 and len(town.sent(BUY)) == 1, town.why
    town.world.reconcile(BUY, TicketState.REJECTED if when == "before" else TicketState.CONFIRMED)


@every_desk
async def test_after_a_few_refusals_it_goes_on_without(name: str) -> None:
    desk = DESKS[name]
    no = Refuses(BUY, 99, desk.item)

    def change(world: TownWorld) -> None:
        desk.change(world)
        world.extras.append(no)

    town = await Town(change, profile=desk.plan()).begin()
    await town.until(is_over(town, desk), 20_000)
    assert town.state is RunState.RUNNING, town.why
    assert no.asked == desk.tries and not bought(town, desk.item)


@every_desk
async def test_a_dealer_who_does_not_open_is_left_alone(name: str) -> None:
    """The novice asked for the window of the shop for good."""
    desk = DESKS[name]

    def change(world: TownWorld) -> None:
        desk.change(world)
        world.extras.append(Refuses(OPEN, 10_000))

    town = await Town(change, profile=desk.plan()).begin()
    await town.until(is_over(town, desk), 20_000)
    assert town.state is RunState.RUNNING, town.why
    # One who sells and buys comes to the other shops of the town too.
    assert len(town.sent(OPEN)) <= 3 * desk.tries and not town.did(BUY)


@every_desk
async def test_what_has_gone_up_in_price_meanwhile_is_not_paid_blindly(name: str) -> None:
    """The window says one price and the dealer another one: he does not sell, and the new one is looked at again."""
    desk = DESKS[name]

    def dearer(world: TownWorld) -> None:
        world.prices[desk.item] *= 1_000

    town = Town(desk.change, profile=desk.plan())
    town.world.on_order[BUY] = dearer
    await town.begin()
    await town.until(is_over(town, desk), 20_000)
    assert town.state is RunState.RUNNING, town.why
    assert not bought(town, desk.item) and all(i.args["max_total"] <= RICH for i in town.sent(BUY))


@pytest.mark.parametrize("kind", [BUY, OPEN])
async def test_the_next_dealer_is_asked_what_the_first_has_refused(kind: ActionKind) -> None:
    """Three refusals of the one stood against the other one too, and against the gear."""
    other, first = f"{INDOORS} 118 70", Refuses(kind, 3)

    def change(world: TownWorld) -> None:
        _short(world)
        world.npcs.append(Npc(591, "道具商人", INDOORS, (118, 70), shop=True))
        world.extras.append(first)

    town = await Town(change, profile=demo_profile(town_service={"more_shops": [other]})).begin()
    await town.until(is_over(town, DESKS["supplies"]), 20_000)
    assert first.asked > 3 and bought(town, WHITE_POTION) > 0, town.why


def test_nobody_asks_for_what_is_sold_out() -> None:
    def ware(**row: int) -> ShopRow | None:
        return counter.ware(ShopState(open=True, mode="buy", rows=(ShopRow(item_id=WING, **row),)), WING)

    assert ware(price=1_000) is not None and ware(price=1_000, stock=1) is not None
    assert ware(price=1_000, stock=0) is None and ware(price=0) is None


async def test_the_novice_leaves_a_potion_that_is_too_dear() -> None:
    """What it costs is known from the last time. Asked for all the same, it was refused three times."""

    def dearer(world: TownWorld) -> None:
        _novice(world)
        world.prices[RED_POTION] = 150

    town = Town(dearer, profile=DESKS["lesson"].plan())
    town.controller._planner._memory.town.prices[RED_POTION] = 10
    await town.begin()
    await town.until(is_over(town, DESKS["lesson"]), 20_000)
    assert town.state is RunState.RUNNING and not town.sent(BUY), town.why
