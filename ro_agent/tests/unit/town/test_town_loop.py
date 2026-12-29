"""A run that is to go on by itself: hunt, pick up, store, sell, buy, hunt again. And what must not end it."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.town import errands
from ro_agent.behavior.town.places import Place
from ro_agent.config.models import Supply
from ro_agent.config.profile import LoadedProfile, NameTable
from ro_agent.engine.types import ActionKind, RunState, TicketState
from ro_agent.sources.mock_town import (
    ARROW,
    DEALER,
    FIELD,
    JELLOPY,
    KAFRA,
    SPARE,
    SPARE_BOW,
    TOWN,
    WHITE_POTION,
    WING,
    Page,
    Script,
    TownWorld,
    demo_profile,
    new_item,
)

ROUND = (ActionKind.STORAGE_PUT, ActionKind.SHOP_SELL, ActionKind.SHOP_BUY)


ARROWS = {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}}


def endless(supplies_of: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    items = None if supplies_of is None else {"supplies": supplies_of}
    return demo_profile(items, safety={"retry_times": 20}, **config)


async def hunt(town: Town, kills: int, steps: int = 6_000) -> None:
    before = town.controller.view().stats.kills
    await town.until(lambda: town.controller.view().stats.kills >= before + kills, steps)
    assert town.state is RunState.RUNNING, town.why


async def gone_and_back(town: Town) -> None:
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    assert town.state is RunState.RUNNING, town.why


async def test_round_after_round() -> None:
    town = await Town(profile=endless()).begin()
    world = town.world
    for number in range(4):
        world.bag.append(new_item(100 + number, SPARE_BOW, 1, identified=False))
        world.give(JELLOPY, max(0, 279 - world.has(JELLOPY)))
        world._remove(world.bag, next(i.index for i in world.bag if i.item_id == WHITE_POTION), 8)
        world.me = replace(world.me, weight=6_100)
        done = len(world.done)
        await gone_and_back(town)
        order = [kind for kind, _ in world.done[done:] if kind in ROUND]
        assert order == list(ROUND), number
        # What it found is in the storage, what it needs in the bag.
        assert (world.has_stored(SPARE_BOW), world.has(SPARE_BOW)) == (number + 1, 0)
        assert world.has(JELLOPY) == 0 and world.has(WHITE_POTION) >= 16  # one or two on the way back
        await hunt(town, 2)


async def test_no_storage_when_its_fee_is_over_the_limit() -> None:
    """The game pauses the plugin once such a fee is paid, so the user's run ended at its first visit."""

    def limited(world: TownWorld) -> None:
        world.max_per_purchase = world.left_in_total = 0
        world.tells_limits = True
        world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))
        world._take(WHITE_POTION, 11)

    town = await Town(limited, profile=endless()).begin()
    await gone_and_back(town)
    assert town.did(ActionKind.SHOP_SELL) and not town.did(ActionKind.STORAGE_PUT)
    assert not town.sent(ActionKind.SHOP_BUY) and town.controller.view().stats.zeny_spent == 0
    said = next(d.reason for d in town.tape.decisions if "先回去練功" in d.reason)
    assert "不夠付倉庫的手續費" in said and "花費上限已用完" in said
    await hunt(town, 3)


async def test_buys_what_the_limit_allows_at_the_first_try() -> None:
    def limited(world: TownWorld) -> None:
        world.max_per_purchase, world.left_in_total = 5 * 1_200, 100_000
        world.tells_limits = True
        world._take(WHITE_POTION, 11)
        world.stored = []

    town = await Town(limited, profile=endless()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    assert [i.args["items"][0]["amount"] for i in town.sent(ActionKind.SHOP_BUY)] == [5]


async def test_after_a_sale_it_waits_for_the_new_limit() -> None:
    """Seen live: the purse was told at once, the limit a moment later, and what had to be bought was left out."""

    def poor(world: TownWorld) -> None:
        world.tells_limits, world.limits_late = True, 6
        world.me = replace(world.me, zeny=0)
        world.pays[JELLOPY] = 1_000
        world.give(JELLOPY, 40)
        world._take(WHITE_POTION, 11)
        world.stored = []

    town = await Town(poor, profile=endless()).begin()
    await gone_and_back(town)
    kinds = [kind for kind, _ in town.world.done]
    assert kinds.count(ActionKind.SHOP_SELL) == 1 and town.world.has(WHITE_POTION) >= 16
    # At the same counter, before the way to the storage.
    assert ActionKind.NAVIGATE not in kinds[kinds.index(ActionKind.SHOP_SELL) : kinds.index(ActionKind.SHOP_BUY)]


async def test_what_cannot_be_bought_does_not_end_the_run() -> None:
    """The limit in the game stands at 0 until the player raises it: the user's run paused in town after each trip."""

    def limited(world: TownWorld) -> None:
        world.max_per_purchase = 0
        world._take(WHITE_POTION, 11)
        world.stored = []

    town = await Town(limited, profile=endless()).begin()
    await gone_and_back(town)
    assert not town.did(ActionKind.SHOP_BUY) and town.did(ActionKind.SHOP_SELL)
    assert any("整補沒有辦齊，先回去練功" in d.reason and "花費上限" in d.reason for d in town.tape.decisions)
    seen = len(town.tape.decisions)
    start = town.tape.frames[-1].now_ms
    await hunt(town, 5)
    # Not back to town for the same thing at once.
    assert not any(d.reason.startswith("準備回城") for d in town.tape.decisions[seen:])
    await town.until(lambda: town.world.me.map != FIELD, 12_000)
    assert town.state is RunState.RUNNING and town.tape.frames[-1].now_ms - start >= 290_000


async def test_too_heavy_with_nothing_to_put_away_hunts_on() -> None:
    def heavy(world: TownWorld) -> None:
        world.bag = [item for item in world.bag if item.item_id != JELLOPY]
        world.me = replace(world.me, weight=6_300)

    town = await Town(heavy, profile=endless()).begin()
    await hunt(town, 1)
    assert town.world.me.map == FIELD


async def test_an_npc_that_is_not_there_is_left_out() -> None:
    def without(npc: int) -> Any:
        def change(world: TownWorld) -> None:
            world.npcs = [one for one in world.npcs if one.unit_id != npc]

        return change

    town = await Town(without(KAFRA), profile=endless()).begin()
    await gone_and_back(town)
    assert town.did(ActionKind.SHOP_SELL) and town.did(ActionKind.SHOP_BUY) and not town.did(ActionKind.STORAGE_TAKE)

    town = await Town(without(DEALER), profile=endless()).begin()
    await gone_and_back(town)
    assert town.did(ActionKind.STORAGE_TAKE) and not town.did(ActionKind.SHOP_SELL)
    await hunt(town, 2)


async def test_who_has_no_zeny_sells_first() -> None:
    def broke(world: TownWorld) -> None:
        world.me = replace(world.me, zeny=10)
        world.bag.append(new_item(100, SPARE_BOW, 1))

    town = await Town(broke, profile=endless()).begin()
    await gone_and_back(town)
    order = [kind for kind, _ in town.world.done if kind in ROUND]
    assert order[:2] == [ActionKind.SHOP_SELL, ActionKind.STORAGE_PUT]
    assert town.world.has_stored(SPARE_BOW) == 1


@pytest.mark.parametrize("kafra_saves", [True, False])
async def test_a_save_point_somewhere_else_is_moved_to_the_town_of_the_plan(kafra_saves: bool) -> None:
    """The user's archer was still saved in Izlude while the plan said Payon: every trip flew the wrong way."""

    def no_saving(world: TownWorld) -> Script:
        yield Page("menu", "需要什麼服務呢？", ("使用倉庫", "取消"))
        world.open_storage()

    def saved_elsewhere(world: TownWorld) -> None:
        world.save_point = (SPARE, (200, 200))
        world.give(WING, 5)
        world.bag.append(new_item(100, SPARE_BOW, 1))
        if not kafra_saves:
            world.npcs[0].talk = no_saving

    profile = endless(town_service={"save_map": TOWN})
    profile.settings.items.supplies["蝴蝶翅膀"] = Supply(keep=5)
    town = await Town(saved_elsewhere, profile=profile).begin()
    wings = []
    for _ in range(3):
        town.world.give(JELLOPY, max(0, 279 - town.world.has(JELLOPY)))
        town.world.me = replace(town.world.me, weight=6_100)
        await gone_and_back(town)
        wings.append(town.world.has(WING))
        await hunt(town, 1)
    assert town.world.save_point[0] == (TOWN if kafra_saves else SPARE)
    # Flown to the wrong town once; after that to the right one, or on foot.
    assert wings == ([4, 3, 2] if kafra_saves else [4, 4, 4])
    assert len([d for d in town.tape.decisions if d.intent and d.intent.label == "在這裡存檔"]) <= 4
    assert town.world.has_stored(SPARE_BOW) == 1


@pytest.mark.parametrize(("job", "saves"), [(1, True), (11, False)])
async def test_a_new_character_is_saved_in_town_before_its_first_wing_leads_elsewhere(job: int, saves: bool) -> None:
    """It begins with its save point in Izlude: two minutes on foot from there, seen live."""

    def begins(world: TownWorld) -> None:
        world.save_point = (SPARE, (200, 200))
        world.me = replace(world.me, job_id=job, weight=6_100)
        world.give(JELLOPY, 279)

    town = await Town(begins, profile=endless(town_service={"save_map": TOWN})).begin()
    await gone_and_back(town)
    assert (town.world.save_point[0] == TOWN) is saves


@pytest.mark.parametrize(
    ("here", "there", "kafra"),
    [
        ("prontera", (156, 26), (151, 29)),
        ("prontera", (133, 220), (151, 29)),
        ("prontera", (156, 326), (152, 326)),
        ("prt_in", (126, 76), (152, 326)),
    ],
)
def test_the_kafra_on_the_way_is_taken(here: str, there: tuple[int, int], kafra: tuple[int, int]) -> None:
    me = SimpleNamespace(map=here, cell=there)
    names = SimpleNamespace(names=NameTable())
    s: Any = SimpleNamespace(me=me, here=here, profile=names, frame=SimpleNamespace(bag=()))
    assert errands.kafra(s, Place("prontera", (152, 326))).cell == kafra
    assert errands.kafra(s, Place("prontera", (100, 100))).cell == (100, 100), "one of the player's own"


async def test_without_an_arrow_it_waits_in_town_and_buys_as_soon_as_it_may() -> None:
    """With 0 arrows and the limits of the game at 0 the archer walked out and stood in the field."""

    def broke(world: TownWorld) -> None:
        world.max_per_purchase = world.left_in_total = 0
        world.tells_limits = True
        world._take(ARROW, 900)

    town = await Town(broke, profile=endless(supplies_of=ARROWS)).begin()
    await town.until(lambda: any("秒後再試" in d.reason for d in town.tape.decisions))
    assert town.world.me.map != FIELD and "箭矢剩 0 個" in town.last.reason and "花費上限" in town.last.reason
    start = town.tape.frames[-1].now_ms
    await town.until(lambda: town.tape.frames[-1].now_ms > start + 400_000, 12_000)
    assert town.state is RunState.RUNNING and town.world.me.map != FIELD
    assert not town.sent(ActionKind.SHOP_BUY) and not town.did(ActionKind.STORAGE_PUT)

    town.world.max_per_purchase, town.world.left_in_total = 20_000, 500_000
    raised = town.tape.frames[-1].now_ms
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    assert town.tape.frames[-1].now_ms - raised < 60_000
    await hunt(town, 2)


async def test_the_storage_is_paid_once_a_try_while_it_waits() -> None:
    def dear(world: TownWorld) -> None:
        world._take(ARROW, 900)
        world.prices[ARROW] = 1_000_000
        world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))

    town = await Town(dear, profile=endless(supplies_of=ARROWS)).begin()
    before = town.world.me.zeny or 0
    await town.until(lambda: any("秒後再試（第 3 次" in d.reason for d in town.tape.decisions), 12_000)
    assert town.world.me.map != FIELD
    paid = before - (town.world.me.zeny or 0)
    assert paid < 3 * 40 + 1 and town.did(ActionKind.STORAGE_PUT)


GOING = {"keep_going": True, "resume_after_sec": 5}


async def cut_at(kind: ActionKind, when: str) -> Town:
    """The line breaks at the first such trade and is there again. Nobody presses anything."""
    settings = demo_profile(safety=GOING)
    town = Town(profile=settings)
    town.world.breaks_at = (kind, when)
    await town.begin()
    await town.until(lambda: town.state is RunState.PAUSED)
    town.world.reconnect()
    for _ in range(200):
        # The mock stands still while the run is paused; a game does not.
        town.controller._source.set_running(True)
        await town.controller.step()
        if town.state is RunState.RUNNING:
            break
    assert town.state is RunState.RUNNING, town.why
    return town


async def test_it_hunts_on_after_a_purchase_that_nobody_knows_the_end_of() -> None:
    town = await cut_at(ActionKind.SHOP_BUY, "before")
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    await hunt(town, 3)
    # Never a second time, whatever happens, until the client has settled the first.
    assert len(town.sent(ActionKind.SHOP_BUY)) == 1 and not town.did(ActionKind.SHOP_BUY)
    assert any("對帳前不再交易" in skip.reason for skip in town.last.skipped)
    # Running low does not send it to town either, until then.
    town.world._take(WHITE_POTION, town.world.has(WHITE_POTION) - 2)
    await hunt(town, 2)
    assert town.world.me.map == FIELD
    town.world.reconcile(ActionKind.SHOP_BUY, TicketState.REJECTED)
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    assert len(town.did(ActionKind.SHOP_BUY)) == 1
    assert town.state is RunState.RUNNING, town.why


async def test_a_purchase_that_went_through_is_not_made_twice() -> None:
    town = await cut_at(ActionKind.SHOP_BUY, "after")
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    await hunt(town, 3)
    assert len(town.sent(ActionKind.SHOP_BUY)) == 1


async def test_a_sale_and_a_storage_visit_that_nobody_knows_the_end_of() -> None:
    town = await cut_at(ActionKind.SHOP_SELL, "after")
    await town.until(lambda: town.world.me.map == FIELD and town.world._goal is None)
    await hunt(town, 3)
    assert len(town.sent(ActionKind.SHOP_SELL)) == 1


@pytest.mark.parametrize(("weight", "first"), [(5_800, True), (3_000, False)])
async def test_a_run_that_begins_in_town_with_a_heavy_bag_empties_it_first(weight: int, first: bool) -> None:
    """It walked to the field at 49.9 %, picked up one thing and came back."""

    def at_home(world: TownWorld) -> None:
        world.enter(TOWN, (150, 60), expected=True)
        world.me = replace(world.me, weight=weight)

    town = await Town(at_home, profile=endless(town_service={"save_map": TOWN})).begin()
    await town.until(lambda: town.world.me.map == FIELD)
    assert bool(town.did(ActionKind.SHOP_SELL)) is first
