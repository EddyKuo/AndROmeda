"""Unidentified gear is made out before it is sold or put away, and what lies in the storage as well."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, ItemPick, RunState, SkillState, SkillTarget
from ro_agent.sources.mock_town import (
    FIELD,
    GLASS,
    IDENTIFY,
    INDOORS,
    JELLOPY,
    SPARE_BOW,
    WHITE_POTION,
    TownWorld,
    demo_profile,
    new_item,
)

SHOP = f"{INDOORS} 126 76"
SUPPLIES = {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}}


def looks(identify: dict[str, Any] | None = None, equipment: str = "store", **config: Any) -> LoadedProfile:
    items = {
        "supplies": SUPPLIES,
        "sell_whitelist": ["傑勒比結晶"],
        "equipment": equipment,
        "identify": {"enabled": True, **(identify or {})},
    }
    return demo_profile(items, **{"safety": {"retry_times": 20}, **config})


def bow(index: int, **more: Any) -> Any:
    return new_item(index, SPARE_BOW, 1, identified=False, **more)


def found(bows: int = 2, glasses: int = 0, stored: int = 0) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.prices[GLASS] = 40
        world.pays[SPARE_BOW] = 100
        world.bag += [bow(100 + n) for n in range(bows)]
        if glasses:
            world.bag.append(new_item(50, GLASS, glasses))
        world.stored += [bow(100 + n) for n in range(stored)]
        if stored:
            # Room for them, and a reason to go to town.
            world.me = replace(world.me, max_weight=30_000)
            world._take(WHITE_POTION, 9)
        else:
            world.me = replace(world.me, weight=6_100)

    return change


def dusty(items: list[Any]) -> int:
    return sum(item.identified is False for item in items)


async def round_trip(town: Town) -> None:
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None, 12_000)
    assert town.state is RunState.RUNNING, town.why


def order(town: Town, *kinds: ActionKind) -> list[ActionKind]:
    seen: list[ActionKind] = []
    for kind, _ in town.world.done:
        if kind in kinds and kind not in seen:
            seen.append(kind)
    return seen


async def test_with_magnifiers_in_the_bag_it_is_known_before_it_is_stored() -> None:
    town = await Town(found(glasses=5), profile=looks()).begin()
    await round_trip(town)
    assert len(town.did(ActionKind.IDENTIFY)) == 2
    assert town.world.has_stored(SPARE_BOW) == 2 and dusty(town.world.stored) == 0
    assert order(town, ActionKind.IDENTIFY, ActionKind.STORAGE_PUT)[0] is ActionKind.IDENTIFY
    # One for each, and in a safe place.
    assert town.world.has(GLASS) >= 3
    used = [f.self.map for f in town.tape.frames if f.item_pick is not None]
    assert used and FIELD not in used


async def test_without_a_magnifier_some_are_bought_first() -> None:
    town = await Town(found(), profile=looks()).begin()
    await round_trip(town)
    bought = town.did(ActionKind.SHOP_BUY)
    assert [row["item_id"] for row in bought[0]["items"]] == [GLASS] and bought[0]["items"][0]["amount"] == 10
    assert dusty(town.world.stored) == dusty(town.world.bag) == 0 and town.world.has_stored(SPARE_BOW) == 2
    assert town.world.has(GLASS) == 8, "the rest is carried for the next round"


async def test_plain_gear_is_sold_once_it_is_known() -> None:
    town = await Town(found(glasses=5), profile=looks(equipment="sell")).begin()
    await round_trip(town)
    assert order(town, ActionKind.IDENTIFY, ActionKind.SHOP_SELL) == [ActionKind.IDENTIFY, ActionKind.SHOP_SELL]
    sold = [row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]]
    assert sold.count(SPARE_BOW) == 2 and town.world.has_stored(SPARE_BOW) == 0


async def test_magnifiers_are_bought_once_before_the_sale() -> None:
    """With 360 Zeny it bought two, one, one, one and one, and was told that the shop had been opened too often."""

    def change(world: TownWorld) -> None:
        found(bows=8, glasses=0)(world)
        world.me = replace(world.me, zeny=360)

    town = await Town(change, profile=looks(equipment="sell")).begin()
    await town.until(lambda: len(town.did(ActionKind.SHOP_SELL)) > 0)
    assert len(town.did(ActionKind.SHOP_BUY)) <= 1


async def test_what_lies_in_the_storage_is_made_out_too() -> None:
    town = await Town(found(bows=1, stored=12), profile=looks()).begin()
    await round_trip(town)
    assert dusty(town.world.stored) == dusty(town.world.bag) == 0
    assert town.world.has_stored(SPARE_BOW) == 13
    assert len(town.did(ActionKind.IDENTIFY)) == 13


async def test_a_bag_as_full_as_we_set_out_leaves_room_for_them() -> None:
    def change(world: TownWorld) -> None:
        found(bows=0, glasses=10, stored=3)(world)
        # Two bows more and we could not set out.
        world.me = replace(world.me, max_weight=10_000, weight=5_400)

    town = await Town(change, profile=looks()).begin()
    await round_trip(town)
    assert dusty(town.world.stored) == 0 and town.world.has_stored(SPARE_BOW) == 3


async def test_what_was_taken_out_in_vain_goes_back() -> None:
    def change(world: TownWorld) -> None:
        found(bows=0, glasses=10, stored=3)(world)
        world.blind = True

    town = await Town(change, profile=looks()).begin()
    await round_trip(town)
    assert dusty(town.world.stored) == 3 and town.world.has(SPARE_BOW) == 0


async def test_not_more_than_the_settings_say_on_one_trip() -> None:
    town = await Town(found(bows=0, glasses=10, stored=9), profile=looks({"per_trip": 4})).begin()
    await round_trip(town)
    assert len(town.did(ActionKind.IDENTIFY)) == 4 and dusty(town.world.stored) == 5
    town.world._take(WHITE_POTION, town.world.has(WHITE_POTION) - 3)
    await round_trip(town)
    assert dusty(town.world.stored) == 1


async def test_a_refusal_is_not_asked_again_and_the_others_go_on() -> None:
    def change(world: TownWorld) -> None:
        found(bows=3, glasses=10)(world)
        world.puzzling = {100}

    town = await Town(change, profile=looks()).begin()
    await round_trip(town)
    assert [i.args["index"] for i in town.sent(ActionKind.IDENTIFY)].count(100) == 1
    assert town.world.has_stored(SPARE_BOW) == 3 and dusty(town.world.stored) == 1


@pytest.mark.parametrize("equipment", ["store", "sell"])
async def test_a_magnifier_that_opens_nothing_is_given_up(equipment: str) -> None:
    def change(world: TownWorld) -> None:
        found(glasses=5)(world)
        world.blind = True

    town = await Town(change, profile=looks(equipment=equipment)).begin()
    await round_trip(town)
    tried = [i for i in town.sent(ActionKind.USE_ITEM) if i.args["item_id"] == GLASS]
    assert len(tried) == 3 and not town.sent(ActionKind.IDENTIFY)
    # As before there were magnifiers.
    assert town.world.has(SPARE_BOW) == 0


@pytest.mark.parametrize("on", [True, False])
async def test_without_money_for_one_it_goes_on_as_before(on: bool) -> None:
    def change(world: TownWorld) -> None:
        found()(world)
        # The fee of the storage makes us poor in the middle of the talk with her.
        world.me = replace(world.me, zeny=1_100)

    town = await Town(change, profile=looks(identify={"enabled": on})).begin()
    await round_trip(town)
    first = next(kind for kind, _ in town.world.done if kind in (ActionKind.SHOP_BUY, ActionKind.STORAGE_PUT))
    assert first is ActionKind.STORAGE_PUT and town.world.has(SPARE_BOW) == 0


async def test_a_quarter_of_the_money_at_most() -> None:
    def change(world: TownWorld) -> None:
        found()(world)
        world.me = replace(world.me, zeny=1_000 + 800)

    town = await Town(change, profile=looks()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    assert town.did(ActionKind.SHOP_BUY)[0]["items"][0] == {"item_id": GLASS, "amount": 5, "unit_price": 40}


async def test_a_shop_without_magnifiers_is_asked_once() -> None:
    def change(world: TownWorld) -> None:
        found()(world)
        del world.prices[GLASS]

    town = await Town(change, profile=looks()).begin()
    await round_trip(town)
    assert town.world.has_stored(SPARE_BOW) == 2
    world = town.world
    world.bag.append(bow(100))
    world.give(JELLOPY, 279)
    world.me = replace(world.me, weight=6_100)
    done = len(world.done)
    await round_trip(town)
    first = next(kind for kind, _ in world.done[done:] if kind in (ActionKind.SHOP_OPEN, ActionKind.STORAGE_PUT))
    assert first is ActionKind.STORAGE_PUT


async def test_a_shop_known_not_to_have_them_is_not_asked() -> None:
    town = await Town(found(), profile=looks(town_service={"goods": {SHOP: {WHITE_POTION: 1_200}}})).begin()
    await round_trip(town)
    assert order(town, ActionKind.SHOP_OPEN, ActionKind.STORAGE_PUT)[0] is ActionKind.STORAGE_PUT


async def test_a_merchant_uses_the_skill() -> None:
    def change(world: TownWorld) -> None:
        found(stored=3)(world)
        world.skills.append(SkillState(IDENTIFY, 1, SkillTarget.SELF, "鑑定", 10, 0, 0, cast_ms=0, ready_at_ms=0))

    town = await Town(change, profile=looks()).begin()
    await round_trip(town)
    assert dusty(town.world.stored) == 0 and town.world.has_stored(SPARE_BOW) == 5
    bought = [row["item_id"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert GLASS not in bought


async def test_a_list_that_was_left_open_is_closed() -> None:
    def change(world: TownWorld) -> None:
        world.pick = ItemPick("identify", (3,))

    town = await Town(change, profile=looks()).begin()
    await town.until(lambda: town.world.pick is None)
    assert town.did(ActionKind.PICK_CANCEL) and town.state is RunState.RUNNING


async def test_off_nothing_is_made_out() -> None:
    town = await Town(found(glasses=5), profile=looks({"enabled": False})).begin()
    await round_trip(town)
    assert not town.sent(ActionKind.IDENTIFY) and dusty(town.world.stored) == 2


STORAGE_LADY, DEALER = "501", "502"


def stops(town: Town) -> list[str]:
    """Who was talked to, one after the other."""
    talks = [args["target"].partition(":")[0] for args in town.did(ActionKind.DIALOG_TALK)]
    return [who for i, who in enumerate(talks) if i == 0 or talks[i - 1] != who]


async def test_what_lies_in_the_storage_is_made_out_on_the_same_visit() -> None:
    """With magnifiers on us we walked to the shop first, and came back for it."""
    town = await Town(found(bows=0, glasses=10, stored=4), profile=looks(equipment="sell")).begin()
    await round_trip(town)
    assert len(town.did(ActionKind.IDENTIFY)) == 4 and dusty(town.world.stored) == 0
    assert town.world.has(SPARE_BOW) == 0
    assert stops(town) == [STORAGE_LADY, DEALER]


async def test_nobody_walks_to_the_shop_for_what_there_is_no_room_for() -> None:
    def heavy(world: TownWorld) -> None:
        world.me = replace(world.me, weight=9_100)

    items = {"supplies": SUPPLIES, "default_excess": "store"}
    town = await Town(heavy, profile=demo_profile(items, safety={"retry_times": 20})).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    for _ in range(600):
        await town.controller.step()
    assert stops(town) == [STORAGE_LADY]


async def test_magnifiers_are_carried_also_when_the_bag_is_rather_heavy() -> None:
    def heavy(world: TownWorld) -> None:
        found(bows=0)(world)
        world.me = replace(world.me, weight=8_900)

    town = await Town(heavy, profile=looks()).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: bool(town.world.has(GLASS)))
    assert town.world.has(GLASS) == 10


async def test_one_thing_that_the_shop_does_not_want_waits_for_the_next_trip() -> None:
    """The shop buys no gear at 0 Zeny. For that one bow we walked to the storage and back to the shop."""

    def worthless(world: TownWorld) -> None:
        found(bows=1, glasses=10)(world)
        world.pays[SPARE_BOW] = 0
        world.stored.append(new_item(90, WHITE_POTION, 1))
        world._take(WHITE_POTION, 1)

    town = await Town(worthless, profile=looks(equipment="sell")).begin()
    await round_trip(town)
    assert stops(town) == [STORAGE_LADY, DEALER]
    assert town.world.has(SPARE_BOW) == 1


async def test_much_that_the_shop_does_not_want_is_stored_at_once() -> None:
    def worthless(world: TownWorld) -> None:
        found(bows=3, glasses=10)(world)
        world.pays[SPARE_BOW] = 0

    town = await Town(worthless, profile=looks(equipment="sell")).begin()
    await round_trip(town)
    assert stops(town)[:3] == [STORAGE_LADY, DEALER, STORAGE_LADY]
    assert town.world.has(SPARE_BOW) == 0
