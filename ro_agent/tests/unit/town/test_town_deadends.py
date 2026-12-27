"""What once left a run standing for good, or going round in circles. Each of these was seen in a long run."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from itertools import pairwise
from typing import Any

import pytest
from test_town_jobs import novice, refuses
from test_town_trip import QUEST, finished_quest, renamed_kafra
from town_fakes import Town

from ro_agent.behavior.town.state import Trip
from ro_agent.config.models import Supply
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Intent, RunState
from ro_agent.sources.mock_town import (
    ARROW,
    BOW,
    FIELD,
    GLASS,
    INDOORS,
    JELLOPY,
    RED_POTION,
    SPARE,
    SPARE_BOW,
    TOWN,
    WARPER,
    WHITE_POTION,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
    warper,
)

SHOP = f"{INDOORS} 126 76"
ARROWS = {"箭矢": {"min": 150, "keep": 1500, "buy_to": 1500}}
SELLS = ["傑勒比結晶"]


def endless(items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    town = {
        "goods": {SHOP: {RED_POTION: 10, WHITE_POTION: 1200, ARROW: 1}},
        "min_zeny_reserve": 0,
        **config.pop("town_service", {}),
    }
    wanted = items or {"supplies": ARROWS, "potions": {"enabled": True}, "sell_whitelist": SELLS}
    drinks = [{"item": "白色藥水", "hp_below": "55%"}, {"item": "紅色藥水", "hp_below": "70%"}]
    sits = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "only_when_needed": True}
    safety = {"keep_going": True, "on_death": "respawn"}
    return demo_profile(
        wanted, town_service=town, recovery_items=drinks, sit_auto=sits, safety=safety, mode="active", **config
    )


def light(world: TownWorld) -> None:
    world._take(JELLOPY, 279)
    world.me = replace(world.me, weight=2_000)


async def play(town: Town, minutes: float, tick: Callable[[int], None] | None = None) -> int:
    """So long, whatever happens. How many monsters fell in the last half of it."""
    start, kills = None, []
    while start is None or town.tape.frames[-1].now_ms - start < minutes * 60_000:
        # The mock stands still while the run is paused; a game does not.
        town.source.set_running(True)
        await town.controller.step()
        if not town.tape.frames:
            continue
        start = town.tape.frames[-1].now_ms if start is None else start
        kills.append(town.controller.view().stats.kills)
        if tick is not None:
            tick(town.tape.frames[-1].now_ms - start)
    return kills[-1] - kills[len(kills) // 2]


def trips(town: Town) -> int:
    maps = [frame.self.map for frame in town.tape.frames]
    return sum(1 for before, after in pairwise(maps) if before == FIELD != after)


async def test_a_warper_who_was_not_there_is_looked_for_again() -> None:
    """He was out of sight once, and nothing else leads to that map: the run stood in town for good."""

    def in_town(world: TownWorld) -> None:
        light(world)
        world.links[FIELD].pop(SPARE)
        world.enter(TOWN, (156, 180), expected=True)
        world.npcs = [npc for npc in world.npcs if npc.unit_id != WARPER]

    area = {"map": SPARE, "waypoints": [[200, 200], [210, 200]]}
    settings = endless(lock_map=area, server_features={"tw_warper": True}, town_service={"save_map": TOWN})
    town = await Town(in_town, profile=settings).begin()
    came: list[int] = []

    def comes(now: int) -> None:
        if now > 30_000 and not came:
            came.append(now)
            town.world.npcs.append(Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper))

    await play(town, 3, comes)
    assert town.world.me.map == SPARE and town.controller.view().stats.kills > 0, town.why


@pytest.mark.parametrize("on_foot", [True, False])
async def test_saved_where_no_kafra_changes_it_there_still_is_a_way_home(on_foot: bool) -> None:
    """The wing led to another town, the Kafra did not save, and from the field there was no way on foot."""

    def no_saving(world: TownWorld) -> Script:
        yield Page("menu", "需要什麼服務呢？", ("使用倉庫", "取消"))
        world.open_storage()

    def saved_elsewhere(world: TownWorld) -> None:
        light(world)
        world.links = {
            FIELD: {TOWN: (156, 30)} if on_foot else {},
            SPARE: {TOWN: (156, 30)},
            TOWN: {FIELD: (170, 375), INDOORS: (126, 60)},
            INDOORS: {TOWN: (150, 60)},
        }
        world.monsters_of.pop(SPARE, None)
        world.save_point, world.npcs[0].talk = (SPARE, (200, 200)), no_saving
        world.give(WING, 5)
        world.prices[WING] = 300
        world.me = replace(world.me, zeny=500_000)
        world._take(ARROW, 780)

    supplies = {
        "箭矢": {"min": 50, "keep": 150, "buy_to": 150},
        "蝴蝶翅膀": {"min": 1, "keep": 5, "buy_to": 5},
    }
    items = {"supplies": supplies, "potions": {"enabled": True}, "sell_whitelist": SELLS}
    goods = {SHOP: {RED_POTION: 10, WHITE_POTION: 1200, ARROW: 1, WING: 300}}
    town = await Town(saved_elsewhere, profile=endless(items, town_service={"save_map": TOWN, "goods": goods})).begin()
    assert await play(town, 12) > 100, town.why
    assert trips(town) >= 2


async def test_broken_armour_without_the_money_does_not_end_the_hunt() -> None:
    def torn(world: TownWorld) -> None:
        light(world)
        world.bag.append(new_item(50, SPARE_BOW, 1, damaged=True, wear_slots=16, equip_slots=0))
        world.me = replace(world.me, zeny=3_000)

    town = await Town(torn, profile=endless()).begin()
    assert await play(town, 6) > 40, town.why
    assert not town.sent(ActionKind.REPAIR) and trips(town) <= 2
    # The weapon is another matter: nothing can be shot without it.
    town.world.break_weapon()
    town.world.me = replace(town.world.me, zeny=12_000)
    await town.until(lambda: bool(town.did(ActionKind.REPAIR)), 9_000)


def heavy(arrows: bool) -> Callable[[TownWorld], None]:
    """Half of the weight is there to stay: refined bows, and no place in the storage."""

    def change(world: TownWorld) -> None:
        world._take(JELLOPY, 279)
        if not arrows:
            world._take(ARROW, 900)
        world.stored, world.storage_max = [new_item(9, BOW, 1)], 1
        world.bag += [new_item(60 + i, SPARE_BOW, 1, refine=5) for i in range(8)]
        weight, ammo = (3_990, world.me.ammo_item_id) if arrows else (4_000, 0)
        world.me = replace(world.me, weight=weight, ammo_item_id=ammo, zeny=100_000)

    return change


# Without this the storage stays closed too.
STORAGE_FEE = 60
HALF_FULL = {"return_weight_pct": 50, "resume_weight_pct": 45}


async def test_weight_that_stays_is_no_reason_to_buy_no_arrows() -> None:
    town = await Town(heavy(arrows=False), profile=endless(town_service=HALF_FULL)).begin()
    assert await play(town, 5) > 40, town.why
    # Never so heavy that HP does not come back any more.
    assert max(frame.self.weight or 0 for frame in town.tape.frames) * 100 < 70 * (town.world.me.max_weight or 0)
    bought = [item["amount"] for args in town.did(ActionKind.SHOP_BUY) for item in args["items"]]
    assert sum(bought) >= 150


async def test_weight_that_stays_does_not_bring_us_home_over_and_over() -> None:
    town = await Town(heavy(arrows=True), profile=endless(town_service=HALF_FULL)).begin()
    assert await play(town, 10) > 100, town.why
    assert trips(town) <= 3


def refusing(town: Town, kind: ActionKind, times: int) -> None:
    old, left = town.world._why_refused, [times]

    def why(intent: Intent) -> str | None:
        if intent.kind is kind and left[0]:
            left[0] -= 1
            return "Busy: moment"
        return old(intent)

    town.world._why_refused = why  # type: ignore[method-assign]


async def test_arrows_that_could_not_be_put_on_once_are_put_on_the_next_time() -> None:
    """The bag was full of them, and it flew home because there were none."""

    def bare_bow(world: TownWorld) -> None:
        light(world)
        world.give(WING, 3)
        world.me = replace(world.me, ammo_item_id=0)

    town = Town(bare_bow, profile=endless(town_service={"save_map": TOWN}))
    refusing(town, ActionKind.EQUIP_AMMO, 1)
    await town.begin()
    assert await play(town, 1) > 5, town.why
    assert not trips(town) and town.world.has(WING) == 3


async def test_a_talk_that_is_begun_is_ended() -> None:
    """The fee of the Kafra left no money for potions, so nothing was to be taken out any more, and her window stood in
    the way of every step that followed."""

    def poor(world: TownWorld) -> None:
        light(world)
        world._take(WHITE_POTION, world.has(WHITE_POTION))
        world.stored.append(new_item(9, WHITE_POTION, 5))
        world.me = replace(world.me, zeny=100)

    supplies = {"箭矢": {"min": 150, "keep": 900, "buy_to": 900}, "白色藥水": {"min": 1, "keep": 5, "buy_to": 5}}
    town = await Town(poor, profile=endless({"supplies": supplies, "sell_whitelist": SELLS})).begin()
    await town.until(lambda: any(f.dialog is not None and f.dialog.open for f in town.tape.frames[-1:]))
    # Nothing is to be put in or taken out any more, in the middle of the talk.
    town.world.give(WHITE_POTION, 5)
    assert await play(town, 3) > 20, town.why
    assert not any("WindowOpen" in d.reason or "視窗開著" in d.reason for d in town.tape.decisions)


def thirsty(world: TownWorld) -> None:
    """A bag so full of arrows that there was no room for a single potion."""
    world._take(JELLOPY, 279)
    world._take(WHITE_POTION, world.has(WHITE_POTION))
    world._take(ARROW, 350)
    world.give(WING, 3)
    world.me = replace(world.me, weight=2_780, hp=440, zeny=45_000)


def wants_wings() -> dict[str, Any]:
    supplies = {
        "箭矢": {"min": 150, "keep": 1000, "buy_to": 1000},
        "蝴蝶翅膀": {"min": 1, "keep": 3, "buy_to": 3},
    }
    return {"supplies": supplies, "potions": {"enabled": True}, "sell_whitelist": SELLS}


async def test_potions_have_a_place_beside_the_arrows() -> None:
    """With 45,000 Zeny it flew home every ten seconds for potions, and bought two arrows each time."""
    town = await Town(thirsty, profile=endless(wants_wings(), town_service=HALF_FULL | {"save_map": TOWN})).begin()
    assert await play(town, 6) > 30, town.why
    bought = {item["item_id"] for args in town.did(ActionKind.SHOP_BUY) for item in args["items"]}
    assert bought & {RED_POTION, WHITE_POTION} and trips(town) <= 4


async def test_who_is_badly_hurt_and_has_no_money_rests_in_town() -> None:
    """Seen live: a ninja with 3 Zeny went out among the hunter flies with 14 % of its HP and sat down between them."""

    def poor(world: TownWorld) -> None:
        world._take(JELLOPY, 279)
        world.me = replace(world.me, hp=round((world.me.max_hp or 0) * 0.14), zeny=3, weight=2_000)
        world.bag = [item for item in world.bag if item.item_id not in (WHITE_POTION, RED_POTION)]
        world.stored = []
        world.enter(TOWN, (155, 60), expected=True)

    town = await Town(poor, profile=endless()).begin()
    town.controller._planner._memory.town.trip = Trip("no_supply", "", 0)  # type: ignore[attr-defined]
    await town.until(lambda: bool(town.world.me.sitting) or town.world.me.map == FIELD)
    assert town.world.me.map != FIELD


async def test_when_no_potion_is_to_be_had_it_sits_down_instead_of_going_again() -> None:
    def sold_out(world: TownWorld) -> None:
        thirsty(world)
        for item_id in (RED_POTION, WHITE_POTION):
            world.prices.pop(item_id, None)

    town = await Town(sold_out, profile=endless(wants_wings(), town_service=HALF_FULL | {"save_map": TOWN})).begin()
    assert await play(town, 8) > 20, town.why
    assert trips(town) <= 2 and town.sent(ActionKind.SET_SITTING)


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
        world.bag = [replace(i, wear_slots=slots) if i.item_id == BOW else i for i in world.bag]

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


NOVICE = {"job_change": [{"to": "劍士"}]}


@pytest.mark.parametrize(
    ("change", "more"),
    [
        (lambda world: setattr(world.npcs[0], "talk", renamed_kafra), {}),
        (finished_quest, {"quest_goals": [QUEST]}),
        (finished_quest, {"quest_goals": [{**QUEST, "npc": ""}]}),
        (novice(talk=refuses), NOVICE),
        (novice(), {"job_change": [{"to": "劍士", "options": ["我要當劍士"]}]}),
        (novice(basic=5), NOVICE),
        (novice(), {"job_change": [{"to": "劍士", "then": "沒有這個"}]}),
    ],
    ids=["storage menu", "reward to choose", "no npc", "guild says no", "guild menu", "basic skill", "no such plan"],
)
async def test_what_is_for_the_player_does_not_keep_us_in_town(change: Any, more: dict[str, Any]) -> None:
    """With ``keep_going`` each of these was asked again every five minutes, and nothing else was done."""
    settings = demo_profile(mode="active", safety={"keep_going": True, "on_death": "respawn"}, **more)
    town = await Town(change, profile=settings).begin()
    assert await play(town, 25) > 20, town.why
