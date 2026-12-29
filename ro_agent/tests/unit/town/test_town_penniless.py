"""Without the money for what is missing a run once stood for good, or gave its last Zeny for something else. Each of
these was seen in a long run."""

from __future__ import annotations

from dataclasses import replace

import pytest
from long_runs import ARROWS, SELLS, SHOP, endless, light, play
from town_fakes import Town

from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import Supply
from ro_agent.engine.types import ActionKind, RunState
from ro_agent.rules.gear_table import GEAR
from ro_agent.sources.mock_town import (
    ARROW,
    BOW,
    CATEGORIES,
    FIELD,
    GLASS,
    JELLOPY,
    NAMES,
    RED_POTION,
    SPARE_BOW,
    TOWN,
    WEIGHTS,
    WHITE_POTION,
    TownWorld,
    new_item,
)

# Without this the storage stays closed too.
STORAGE_FEE = 60


async def test_the_money_for_the_weapon_is_not_spent_on_the_storage() -> None:
    """Nobody was there to repair it, and each try cost the fee until there was too little for the repair."""

    def armed(world: TownWorld) -> None:
        light(world)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.me = replace(world.me, zeny=5_010)
        world.bag.append(new_item(60, SPARE_BOW, 1, refine=5))

    town = await Town(armed, profile=endless()).begin()
    for _ in range(3):
        await town.controller.step()
    smith = [npc for npc in town.world.npcs if npc.cell == (63, 54)]
    assert smith
    town.world.npcs = [npc for npc in town.world.npcs if npc not in smith]
    town.world.break_weapon()
    await play(town, 4)
    assert town.world.me.weapon_broken and (town.world.me.zeny or 0) >= 5_000
    town.world.npcs += smith
    assert await play(town, 8) > 20, town.why


async def test_an_empty_storage_is_not_paid_for_again_and_again() -> None:
    def armed(world: TownWorld) -> None:
        light(world)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.me = replace(world.me, zeny=2_000)

    town = await Town(armed, profile=endless()).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await play(town, 15)
    assert town.state is RunState.RUNNING and "給角色一些 Zeny" in town.last.reason
    assert (town.world.me.zeny or 0) > 1_900


async def test_the_weapon_comes_before_magnifiers() -> None:
    def armed(world: TownWorld) -> None:
        world._take(ARROW, 700)
        world.me = replace(world.me, zeny=2_000, weight=3_000)
        world.prices[GLASS] = 40
        world.bag += [new_item(60 + n, SPARE_BOW, 1, identified=False) for n in range(3)]

    goods = {SHOP: {RED_POTION: 10, WHITE_POTION: 1200, ARROW: 1, GLASS: 40}}
    items = {"supplies": ARROWS, "potions": {"enabled": True}, "sell_whitelist": SELLS, "identify": {"enabled": True}}
    town = await Town(armed, profile=endless(items, town_service={"goods": goods})).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await play(town, 2)
    kinds = [kind for kind, _ in town.world.done]
    assert kinds.index(ActionKind.REPAIR) < kinds.index(ActionKind.SHOP_BUY)
    # Nor does anybody walk to the shop for something that the money is not meant for.
    before = town.world.done[: kinds.index(ActionKind.REPAIR)]
    assert not [args for kind, args in before if kind is ActionKind.SHOP_OPEN and args["mode"] == "buy"]
    # No Zeny is left for the fee, so nobody asks for the storage after that.
    last = len(kinds) - 1 - kinds[::-1].index(ActionKind.SHOP_BUY)
    assert ActionKind.DIALOG_CHOOSE not in kinds[last:]


@pytest.mark.parametrize("slots", [None, 34])
async def test_a_weapon_that_was_broken_from_the_start_is_put_on_again(slots: int | None) -> None:
    """Nobody had seen it worn, so once repaired it was taken for spare gear and stored."""

    def armed(world: TownWorld) -> None:
        light(world)
        world.me = replace(world.me, zeny=5_010)
        world.bag = [replace(i, fits_in=slots) if i.item_id == BOW else i for i in world.bag]

    town = await Town(armed, profile=endless()).begin()
    town.world.break_weapon()
    assert await play(town, 4) > 20, town.why
    assert any(item.item_id == BOW and item.equipped for item in town.world.bag)


async def test_too_heavy_and_without_the_fee_it_sells_potions_for_it() -> None:
    def loaded(world: TownWorld) -> None:
        light(world)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.give(RED_POTION, 100)
        # Not for sale, but the storage takes them.
        for index in range(60, 76):
            world.bag.append(new_item(index, SPARE_BOW, 1, refine=5))
        weight = sum(item.amount * (item.unit_weight or 0) for item in world.bag)
        world.me = replace(world.me, zeny=0, weight=weight, max_weight=weight * 100 // 92)

    town = await Town(loaded, profile=endless()).begin()
    assert await play(town, 4) > 20, town.why
    assert town.world.has(RED_POTION) == 50 and town.world.has(SPARE_BOW) + town.world.has_stored(SPARE_BOW) == 16


@pytest.mark.parametrize("loot", [40, 0])
async def test_without_the_fee_nobody_asks_for_the_storage(loot: int) -> None:
    """Seen live: at Job 10 with nothing in the purse the Kafra was asked before the sale, and once more after it with
    23 Zeny left, for which it walked back through half the city."""

    def broke(world: TownWorld) -> None:
        light(world)
        world._take(JELLOPY, world.has(JELLOPY))
        world._take(ARROW, 900)
        if loot:
            world.give(JELLOPY, loot)
        # Only the storage takes it.
        world.bag.append(new_item(60, SPARE_BOW, 1, refine=5))
        world.me = replace(world.me, zeny=0)
        world.enter(TOWN, (156, 180), expected=True)

    town = await Town(broke, profile=endless()).begin()
    planner = town.controller._planner
    assert isinstance(planner, RulePlanner)
    # As it is right after the save: the last talk with her was about something else.
    planner._memory.town.trip = Trip(code="no_supply", reason="補給不足", since_ms=0)
    await play(town, 1)
    refused = [r for d in town.tape.decisions if (r := d.reason) and "NPC 不接受" in r]
    assert not refused, refused
    kinds = [kind for kind, _ in town.world.done]
    talks = [i for i, kind in enumerate(kinds) if kind is ActionKind.DIALOG_CHOOSE]
    assert not talks or kinds.index(ActionKind.SHOP_SELL) < talks[0]


async def test_what_the_sale_brings_is_kept_for_the_weapon() -> None:
    """Too little for the repair, so it went into potions and arrows, and the bow stayed broken for good."""

    def loaded(world: TownWorld) -> None:
        world._take(ARROW, 700)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.me = replace(world.me, zeny=3_500)

    town = await Town(loaded, profile=endless()).begin()
    for _ in range(3):
        await town.controller.step()
    town.world.break_weapon()
    await play(town, 2)
    assert town.did(ActionKind.SHOP_SELL) and not town.did(ActionKind.SHOP_BUY)
    # With what somebody gives it, it goes on.
    town.world.me = replace(town.world.me, zeny=(town.world.me.zeny or 0) + 2_000)
    assert await play(town, 8) > 20, town.why
    assert town.did(ActionKind.REPAIR)


def penniless(world: TownWorld) -> None:
    light(world)
    world._take(ARROW, 900)
    world._take(WHITE_POTION, world.has(WHITE_POTION))
    world.me = replace(world.me, zeny=0, ammo_item_id=0)


async def test_the_gear_in_the_storage_is_not_sold_for_arrows(monkeypatch: pytest.MonkeyPatch) -> None:
    """Decided by the player, 2026-12-28: the storage is that of the account, and the armour in it may be for another
    character. Other things that the settings let us sell still go."""
    mail, blade = 2314, 1107
    for item_id, name in {mail: "鎖子甲", blade: "刀刃"}.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, GEAR[item_id].weight)
        monkeypatch.setitem(CATEGORIES, item_id, "equipment")

    def stored(world: TownWorld) -> None:
        penniless(world)
        world.me = replace(world.me, zeny=60)
        world.stored = [
            *(replace(new_item(20 + i, i, 1), fits_in=GEAR[i].slots, worn_in=0) for i in (mail, blade)),
            new_item(9, JELLOPY, 300),
        ]
        world.pays |= {mail: 5_000, blade: 5_000}

    wanted = {"supplies": ARROWS, "potions": {"enabled": True}, "sell_whitelist": SELLS, "equipment": "sell"}
    town = await Town(stored, profile=endless(wanted)).begin()
    assert await play(town, 3) > 10, town.why
    assert town.world.has_stored(mail) == town.world.has_stored(blade) == 1
    assert {row["item_id"] for args in town.did(ActionKind.SHOP_SELL) for row in args["items"]} == {JELLOPY}


async def test_without_an_arrow_or_a_zeny_arrows_come_from_the_storage() -> None:
    def stored(world: TownWorld) -> None:
        penniless(world)
        world.me = replace(world.me, zeny=STORAGE_FEE)
        world.stored.append(new_item(9, ARROW, 400))

    town = await Town(stored, profile=endless()).begin()
    assert await play(town, 3) > 20, town.why
    assert town.did(ActionKind.STORAGE_TAKE) and not town.did(ActionKind.SHOP_SELL)


async def test_without_an_arrow_or_a_zeny_what_is_stored_and_for_sale_is_sold() -> None:
    def stored(world: TownWorld) -> None:
        penniless(world)
        world.me = replace(world.me, zeny=STORAGE_FEE)
        world.stored += [new_item(9, JELLOPY, 300), new_item(10, SPARE_BOW, 1, refine=7)]

    town = await Town(stored, profile=endless()).begin()
    assert await play(town, 4) > 20, town.why
    assert town.did(ActionKind.SHOP_SELL) and town.did(ActionKind.SHOP_BUY)
    assert town.world.has_stored(SPARE_BOW) == 1, "the settings do not let that go"


async def test_without_an_arrow_or_a_zeny_half_of_the_potions_go() -> None:
    def drinks(world: TownWorld) -> None:
        penniless(world)
        world.give(RED_POTION, 200)

    town = await Town(drinks, profile=endless()).begin()
    assert await play(town, 4) > 20, town.why
    sold = [item["amount"] for args in town.did(ActionKind.SHOP_SELL) for item in args["items"]]
    assert sold and sold[0] == 100


async def test_without_anything_it_says_what_would_help_and_goes_on_with_it() -> None:
    town = await Town(penniless, profile=endless()).begin()
    assert await play(town, 4) == 0
    assert town.state is RunState.RUNNING and town.world.me.map != FIELD
    assert "給角色一些彈藥或 Zeny" in town.last.reason
    town.world.give(ARROW, 500)
    assert await play(town, 7) > 20, town.why


async def test_arrows_that_nobody_wrote_down_are_not_a_question_of_money() -> None:
    items = {"supplies": {"蝴蝶翅膀": {"min": 0, "keep": 5, "buy_to": 5}}, "sell_whitelist": SELLS}
    settings = endless(items)
    settings.settings.items.supplies["蝴蝶翅膀"] = Supply(keep=5)
    town = await Town(penniless, profile=settings).begin()
    await play(town, 2)
    assert "Zeny 不夠" not in town.last.reason and "彈藥用完" in town.last.reason
