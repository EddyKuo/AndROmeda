"""Quivers are ammunition: opened when it runs low, taken out of the storage, and neither sold nor put away."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

from town_fakes import Town

from ro_agent.config.models import ItemsFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, RunState, TicketState
from ro_agent.sources.mock_town import (
    ARROW,
    FIELD,
    JELLOPY,
    QUIVER,
    TownWorld,
    demo_profile,
    new_item,
)

ARROWS = {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}}

# The settings say when the next one is opened.
LOW = ItemsFile().quiver_below


def archer(supplies: dict[str, Any] | None = None, items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    found = {"supplies": ARROWS if supplies is None else supplies, "sell_whitelist": ["傑勒比結晶"], **(items or {})}
    return demo_profile(found, **{"safety": {"retry_times": 20}, **config})


def shot(arrows: int, quivers: int = 0, stored: int = 0, jellopies: int = 10) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.bag = [i for i in world.bag if i.item_id not in (ARROW, JELLOPY)]
        world.bag.append(new_item(5, JELLOPY, jellopies))
        if arrows:
            world.bag.append(new_item(3, ARROW, arrows, equipped=True))
        else:
            world.me = replace(world.me, ammo_item_id=0)
        if quivers:
            world.bag.append(new_item(20, QUIVER, quivers))
        if stored:
            world.stored.append(new_item(20, QUIVER, stored))
        world.me = replace(world.me, weight=sum(i.amount * (i.unit_weight or 0) for i in world.bag))

    return change


def opened(town: Town) -> list[Any]:
    return [args for args in town.did(ActionKind.USE_ITEM) if args["item_id"] == QUIVER]


async def test_the_next_quiver_is_opened_before_the_last_arrow_is_gone() -> None:
    town = await Town(shot(LOW - 1, quivers=2), profile=archer()).begin()
    await town.until(lambda: bool(opened(town)))
    assert town.world.me.map == FIELD
    kills = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills >= kills + 3)
    assert town.state is RunState.RUNNING and town.world.has(QUIVER) == 1 and len(opened(town)) == 1
    # It counts as ammunition: no way home for it, and nothing bought.
    assert not town.sent(ActionKind.NAVIGATE) and not town.sent(ActionKind.SHOP_BUY)
    assert f"collected:{ARROW}" not in town.controller._stats.counters()


async def test_with_no_arrow_left_it_is_opened_and_put_on() -> None:
    town = await Town(shot(0, quivers=1), profile=archer()).begin()
    await town.until(lambda: bool(town.did(ActionKind.EQUIP_AMMO)) or town.world.me.ammo_item_id == ARROW)
    assert len(opened(town)) == 1 and town.world.has(ARROW) == 500 and town.world.me.map == FIELD


async def test_with_plenty_none_is_opened() -> None:
    town = await Town(shot(LOW + 400, quivers=1), profile=archer()).begin()
    await town.until(lambda: town.controller.view().stats.kills >= 3)
    assert not opened(town)


async def test_quivers_come_out_of_the_storage_and_nothing_is_bought() -> None:
    town = await Town(shot(50, stored=5, jellopies=300), profile=archer()).begin()
    await town.until(lambda: bool(town.did(ActionKind.STORAGE_TAKE)))
    assert town.did(ActionKind.STORAGE_TAKE)[0]["item_id"] == QUIVER
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    bought = [row["item_id"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert ARROW not in bought and town.world.has(QUIVER) == 2
    assert town.state is RunState.RUNNING, town.why


async def test_those_in_use_stay_and_the_others_go_to_the_storage() -> None:
    town = await Town(shot(900, quivers=2, jellopies=400), profile=archer(items={"sell_others": True})).begin()
    town.world.me = replace(town.world.me, weight=6_100)
    await town.until(lambda: bool(town.did(ActionKind.SHOP_SELL)))
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    assert town.world.has(QUIVER) == 2 and town.world.has_stored(QUIVER) == 0

    sword = archer({}, {"sell_others": True}, combat={"preferred_distance": 6, "max_distance": 9})
    town = await Town(shot(900, quivers=2, jellopies=400), profile=sword).begin()
    town.world.bag = [i for i in town.world.bag if i.item_id != ARROW]
    town.world.me = replace(town.world.me, ammo_item_id=0, weight=6_100)
    await town.until(lambda: town.world.has_stored(QUIVER) == 2)
    sold = [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]]
    assert QUIVER not in sold


async def test_one_that_stays_shut_does_not_count() -> None:
    town = await Town(shot(0, quivers=1), profile=archer()).begin()
    world, answer = town.world, town.world._answer

    def shut(order: Any) -> None:
        if order.intent.kind is ActionKind.USE_ITEM and order.intent.args["item_id"] == QUIVER:
            world._set(order, TicketState.REJECTED, "ServerRefused")
        else:
            answer(order)

    world._answer = shut  # type: ignore[method-assign]
    await town.until(lambda: any(r["item_id"] == ARROW for a in town.did(ActionKind.SHOP_BUY) for r in a["items"]))
    tries = [i for i in town.sent(ActionKind.USE_ITEM) if i.args["item_id"] == QUIVER]
    assert len(tries) == 3 and town.state is RunState.RUNNING


async def test_too_heavy_to_open() -> None:
    town = await Town(shot(LOW - 1, quivers=1), profile=archer(town_service={"enabled": False})).begin()
    town.world.me = replace(town.world.me, weight=6_990)
    await town.until(lambda: town.controller.view().stats.kills >= 2)
    assert not opened(town)
