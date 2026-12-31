"""Orders that nobody will ever answer for: the game was started anew, or has let go of them."""

from __future__ import annotations

from dataclasses import replace
from typing import Any
from unittest.mock import ANY

import pytest
import smithy
from smithy import EMVERETARCON, SCIMITAR, on_us, worn
from town_fakes import Town

from ro_agent.behavior import orphans
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner, _not_beside_a_lost_one
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town.bank import Transfer
from ro_agent.behavior.town.state import SILENT, Snapshot
from ro_agent.engine.ports import PlanContext, SourceKind
from ro_agent.engine.reasons import FORGOTTEN, GAME_GONE
from ro_agent.engine.types import (
    ActionKind,
    Intent,
    Mode,
    Priority,
    RunState,
    ShopCost,
    ShopRow,
    ShopState,
    StorageState,
    Ticket,
    TicketState,
)
from ro_agent.sources.mock import MockSource
from ro_agent.sources.mock_smith import ELUNIUM, ORIDECON, SHIRT
from ro_agent.sources.mock_town import (
    ACTS,
    ARROW,
    BOW,
    BURNT_TREE,
    FIELD,
    JELLOPY,
    RED_POTION,
    TRUNK,
    WHITE_POTION,
    Act,
    TownWorld,
    demo_profile,
    new_item,
    standard,
)

ROWS = {"items": [{"item_id": WHITE_POTION, "amount": 10, "unit_price": 1_200}], "max_total": 12_000}
BOTH = {"items": [*ROWS["items"], {"item_id": RED_POTION, "amount": 20, "unit_price": 50}], "max_total": 13_000}
SOLD = {"items": [{"index": 5, "item_id": JELLOPY, "amount": 100}]}
GOES_ON = {"keep_going": True}
FARE = {"map": "geffen", "x": 1, "y": 1, "max_zeny": 5_000}
REFINE = {"index": 2, "item_id": BOW, "material": ORIDECON, "max_total": 2_000}
MEND = {"target": "104", "max_total": 5_000}
FREE = {"rows": [{"row": 1, "item_id": RED_POTION, "amount": 5}], "max_total": 0}
DEAR = {**FREE, "max_total": 500}
# He pays 3 for a jellopy, and gives a red potion for two of them.
OFFERS = ShopState(True, "103", 1, "sell", sell_rows=(ShopRow(JELLOPY, 3, index=5),))
SWAPS = ShopState(True, "103", 1, "barter", (ShopRow(RED_POTION, 0, row=1, cost=(ShopCost(JELLOPY, 2),)),))


def seen(kind: ActionKind, args: dict[str, Any], more: dict[int, int], zeny: int, reason: str, **late: Any) -> Any:
    """What is held to have become of the order, when the bag and the purse have changed by so much since."""
    world, memory = TownWorld(now_ms=100_000, seed=1), Memory()
    standard(world)
    world.me = replace(world.me, zeny=50_000)
    world.give(ORIDECON, 3)
    world.bag[0] = replace(world.bag[0], damaged=late.get("broke", False))
    shop = late.get("shop", {ActionKind.SHOP_SELL: OFFERS, ActionKind.BARTER_BUY: SWAPS}.get(kind))
    before = Snapshot.of(replace(world.frame(0), shop=shop))
    world.bag[0] = replace(world.bag[0], damaged=late.get("broken", False))
    ticket = Ticket("a", "", kind, TicketState.UNKNOWN, args, 0, late.get("updated_ms", 0), None, reason)
    if late.get("known", True):
        memory.town.had["a"] = before
    for item_id, amount in more.items():
        (world.give if amount > 0 else world._take)(item_id, abs(amount))
    world.me = replace(world.me, zeny=50_000 + zeny)
    context = PlanContext(world.frame(0), demo_profile(safety=GOES_ON), (ticket,), Mode.ACTIVE, 0, {})
    memory.town.session_ms = late.get("session_ms", 0)
    assert orphans.settle(Situation(context, memory, [], None, True)) is None
    return dict(memory.town.bank.proven()).get("a")


@pytest.mark.parametrize("reason", [GAME_GONE, FORGOTTEN])
@pytest.mark.parametrize(
    ("kind", "args", "more", "zeny", "done"),
    [
        (ActionKind.USE_ITEM, {"item_id": WHITE_POTION}, {WHITE_POTION: -1}, 0, True),
        (ActionKind.USE_ITEM, {"item_id": WHITE_POTION}, {}, 0, False),
        # Nothing tells, and nothing is lost by casting it again.
        (ActionKind.CAST_UNIT, {"skill_id": 46, "target": "1"}, {}, 0, False),
        (ActionKind.TELEPORT, {}, {}, -200, False),
        (ActionKind.STORAGE_PUT, {"item_id": JELLOPY, "amount": 100}, {JELLOPY: -100}, 0, True),
        (ActionKind.STORAGE_PUT, {"item_id": JELLOPY, "amount": 100}, {}, 0, False),
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 10}, -12_000, True),
        # One of them has been drunk since.
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 9}, -12_000, True),
        (ActionKind.SHOP_BUY, ROWS, {}, 0, False),
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: -3}, 0, False),
        (ActionKind.SHOP_SELL, SOLD, {JELLOPY: -100}, 300, True),
        (ActionKind.SHOP_SELL, SOLD, {}, 0, False),
        (ActionKind.NAVIGATE, FARE, {}, -1_200, True),
        (ActionKind.NAVIGATE, FARE, {}, 0, False),
        (ActionKind.SHOP_BUY, BOTH, {WHITE_POTION: 10, RED_POTION: 20}, -13_000, True),
        (ActionKind.SHOP_BUY, BOTH, {}, 0, False),
        # Some more was found since.
        (ActionKind.SHOP_SELL, SOLD, {JELLOPY: -60}, 300, True),
        (ActionKind.REFINE_DO, REFINE, {ORIDECON: -1}, -2_000, True),
        (ActionKind.REFINE_DO, REFINE, {}, 0, False),
        (ActionKind.BARTER_BUY, FREE, {RED_POTION: 5, JELLOPY: -10}, 0, True),
        (ActionKind.BARTER_BUY, DEAR, {RED_POTION: 4, JELLOPY: -10}, -500, True),
        (ActionKind.BARTER_BUY, FREE, {}, 0, False),
        # 965 R2-03. As much has come in as was paid.
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 10}, 0, None),
        (ActionKind.SHOP_SELL, SOLD, {JELLOPY: -100}, 0, None),
        (ActionKind.REFINE_DO, REFINE, {ORIDECON: -1}, 0, None),
        # Only one of the two things is there.
        (ActionKind.SHOP_BUY, BOTH, {WHITE_POTION: 10}, -13_000, None),
        (ActionKind.SHOP_BUY, BOTH, {WHITE_POTION: 10}, -12_000, None),
        # The same thing was found, and something else was paid for.
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 3}, -500, None),
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 10}, -12_500, None),
        (ActionKind.SHOP_SELL, SOLD, {JELLOPY: -100}, 500, None),
        (ActionKind.REFINE_DO, REFINE, {}, -2_000, None),
        # For nothing it takes the whole of both sides.
        (ActionKind.BARTER_BUY, FREE, {RED_POTION: 5}, 0, None),
        (ActionKind.BARTER_BUY, FREE, {RED_POTION: 4, JELLOPY: -10}, 0, None),
        (ActionKind.BARTER_BUY, FREE, {JELLOPY: -10}, 0, None),
        # No way costs more than was allowed for it.
        (ActionKind.NAVIGATE, FARE, {}, -5_001, None),
        # Money that this does not explain: it is not paid again.
        (ActionKind.SHOP_BUY, ROWS, {}, -12_000, None),
        (ActionKind.SHOP_BUY, ROWS, {WHITE_POTION: 10}, 500, None),
        (ActionKind.SHOP_SELL, SOLD, {JELLOPY: -100}, -300, None),
        (ActionKind.NAVIGATE, FARE, {}, 700, None),
        # Read off the balance and the stats, by others.
        (ActionKind.BANK_DEPOSIT, {"zeny": 5_000}, {}, -5_000, None),
        (ActionKind.ALLOCATE_STAT, {"stat": "dex"}, {}, 0, None),
        # Holds no lock.
        (ActionKind.MOVE_TO, {"x": 1, "y": 1}, {}, 0, None),
    ],
)
def test_the_character_tells_what_nobody_answers(
    kind: ActionKind, args: dict[str, Any], more: dict[int, int], zeny: int, done: bool | None, reason: str
) -> None:
    assert seen(kind, args, more, zeny, reason) is done


def test_when_it_is_not_to_be_told_yet() -> None:
    drunk: Any = (ActionKind.USE_ITEM, {"item_id": WHITE_POTION}, {}, 0)
    assert seen(*drunk, "SessionLost") is None, "the game still answers for this one"
    assert seen(*drunk, GAME_GONE, session_ms=95_000) is None, "the bag may still be the old one"
    assert seen(*drunk, FORGOTTEN, updated_ms=95_000) is None
    assert seen(*drunk, GAME_GONE, known=False) is False
    assert seen(ActionKind.SHOP_BUY, ROWS, {}, 0, GAME_GONE, known=False) is None, "nothing to compare with"
    assert seen(ActionKind.SHOP_SELL, SOLD, {JELLOPY: -100}, 300, GAME_GONE, shop=None) is None, "at what price?"


@pytest.mark.parametrize(
    ("zeny", "broken", "done"),
    [(-900, False, True), (0, True, False), (-900, True, None), (0, False, None), (-5_001, False, None)],
)
def test_a_repair_shows_in_the_thing_and_in_the_purse(zeny: int, broken: bool, done: bool | None) -> None:
    assert seen(ActionKind.REPAIR, MEND, {}, zeny, GAME_GONE, broke=True, broken=broken) is done


LOAD = {"index": 2, "item_id": JELLOPY, "fingerprint": f"{JELLOPY}-0", "amount": 10}


def carried(kind: ActionKind, cart: int, stored: int, before: Any = None, now: Any = None, other: int = 0) -> Any:
    """What is held to have become of the move between the pushcart (50) and the storage (20), past the bag."""
    memory = Memory()

    def frame(cart: int, stored: int, other: int, more: Any) -> Any:
        world = TownWorld(now_ms=100_000, seed=1)
        standard(world)
        world.has_cart, world._storage_open = True, True
        world.cart = [new_item(2, JELLOPY, 50 + cart)]
        world.stored = [new_item(2, JELLOPY, 20 + stored)]
        if other:
            # The same thing to look at, and another one all the same.
            world.stored.append(replace(new_item(3, JELLOPY, other), fingerprint="another"))
        return replace(world.frame(0), **(more or {}))

    memory.town.had["a"] = Snapshot.of(frame(0, 0, 0, before))
    ticket = Ticket("a", "", kind, TicketState.UNKNOWN, LOAD, 0, 0, None, GAME_GONE)
    context = PlanContext(frame(cart, stored, other, now), demo_profile(safety=GOES_ON), (ticket,), Mode.ACTIVE, 0, {})
    assert orphans.settle(Situation(context, memory, [], None, True)) is None
    return dict(memory.town.bank.proven()).get("a")


@pytest.mark.parametrize(
    ("cart", "stored", "more", "done"),
    [
        (-10, 10, {}, True),
        (0, 0, {}, False),
        # Only one side has changed, or not by that much: somebody else had a hand in it.
        (-10, 0, {}, None),
        (0, 10, {}, None),
        (-10, 9, {}, None),
        (-12, 10, {}, None),
        # What cannot be looked into tells nothing.
        (-10, 10, {"now": {"storage": StorageState()}}, None),
        (0, 0, {"now": {"storage": StorageState()}}, None),
        (0, 0, {"now": {"unread": ("storage",)}}, None),
        (0, 0, {"now": {"cart": None}}, None),
        (0, 0, {"before": {"storage": None}}, None),
        # Nor does the storage of the guild.
        (0, 0, {"now": {"storage": StorageState(True, "guild")}}, None),
        (-10, 0, {"other": 10}, None),
    ],
)
def test_past_the_bag_both_sides_tell(cart: int, stored: int, more: dict[str, Any], done: bool | None) -> None:
    """965 R2-04: nothing changes in the bag, and each such move was held to have come to nothing."""
    assert carried(ActionKind.CART_TO_STORAGE, cart, stored, **more) is done
    # The other way round it is the other way round.
    back = None if (cart, stored) == (-10, 10) and done else done
    assert carried(ActionKind.STORAGE_TO_CART, cart, stored, **more) is back
    if done:
        assert carried(ActionKind.STORAGE_TO_CART, -cart, -stored, **more) is True


async def crash(town: Town, kind: ActionKind, when: str) -> None:
    """In the middle of that order, and the game is started anew."""
    world = town.world
    world.breaks_at = (kind, when)
    await town.until(lambda: not world.connected)
    for _ in range(30):
        await town.controller.step()
    world.connected = world._news = True
    world.reconcile(kind, TicketState.UNKNOWN, GAME_GONE)
    await town.controller.step()
    town.go_on()


@pytest.mark.parametrize("when", ["before", "after"])
@pytest.mark.parametrize("kind", [ActionKind.USE_ITEM, ActionKind.CAST_UNIT])
async def test_what_heals_and_strikes_goes_on_in_the_new_game(kind: ActionKind, when: str) -> None:
    """No potion and no spell for the rest of the night, because of the one that was on its way."""

    def change(world: TownWorld) -> None:
        if kind is ActionKind.USE_ITEM:
            world.me = replace(world.me, hp=400)

    skills = {"attack_skills": [{"skill": 46, "level": 5}]} if kind is ActionKind.CAST_UNIT else {}
    town = await Town(change, profile=demo_profile(safety={"keep_going": True}, **skills)).begin()
    await crash(town, kind, when)
    before = len(town.sent(kind))
    town.world.me = replace(town.world.me, hp=400 if kind is ActionKind.USE_ITEM else 1000)
    await town.until(lambda: len(town.sent(kind)) > before, 400)
    assert town.state is RunState.RUNNING, town.why
    assert not town.controller._book.consumption_unknown


@pytest.mark.parametrize("when", ["before", "after"])
async def test_a_purchase_is_paid_once_in_the_new_game(when: str) -> None:
    town = await Town(profile=demo_profile(safety={"keep_going": True})).begin()
    await crash(town, ActionKind.SHOP_BUY, when)
    # Drunk or not, the purse tells.
    town.world._take(WHITE_POTION, 2)
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)), 3_000)
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 3_000)
    assert town.state is RunState.RUNNING, town.why
    assert len(town.did(ActionKind.SHOP_BUY)) == 1 and not town.controller._book.consumption_unknown


def two_potions(**safety: Any) -> Any:
    supplies = {
        "白色藥水": {"min": 5, "keep": 15, "buy_to": 20},
        "紅色藥水": {"min": 5, "keep": 8, "buy_to": 10},
    }
    return demo_profile({"supplies": supplies, "sell_whitelist": ["傑勒比結晶"]}, safety=safety)


def asked_for(town: Town, item_id: int) -> int:
    """How many orders to the shop had it in them."""
    return sum(any(row["item_id"] == item_id for row in intent.args["items"]) for intent in town.sent(BUY))  # type: ignore[index, union-attr, call-overload]


def told_of(town: Town) -> str:
    """The first purchase, as the player has to look for it."""
    (row,), total = town.sent(BUY)[0].args["items"], town.sent(BUY)[0].args["max_total"]
    return f"白色藥水 × {row['amount']}（{total:,} Zeny）"


BUY, SELL = ActionKind.SHOP_BUY, ActionKind.SHOP_SELL


@pytest.mark.parametrize("when", ["before", "after"])
async def test_a_purchase_in_doubt_holds_up_nothing_but_itself(when: str) -> None:
    """965 R2-03: 500 Zeny went for something else meanwhile, so nobody can say whether the potions were paid for."""
    town = await Town(lambda world: world.give(RED_POTION, 10), profile=two_potions(keep_going=True)).begin()
    await crash(town, BUY, when)
    world = town.world
    world.me = replace(world.me, zeny=(world.me.zeny or 0) - 500)
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 3_000)
    assert town.state is RunState.RUNNING, town.why
    assert town.controller._book.consumption_unknown == 1
    # The next trip sells and buys: all but those potions, though they are what it needs most.
    sold = len(town.sent(SELL))
    world._take(WHITE_POTION, world.has(WHITE_POTION) - 1)
    world._take(RED_POTION, world.has(RED_POTION))
    world.give(JELLOPY, 279 - world.has(JELLOPY))
    await town.until(lambda: asked_for(town, RED_POTION) > 0, 6_000)
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 6_000)
    assert town.state is RunState.RUNNING, town.why
    assert len(town.sent(SELL)) > sold and world.has(RED_POTION) > 0
    assert asked_for(town, WHITE_POTION) == 1
    # Said for as long as it is so, with what to look for.
    told = [skip for skip in town.last.skipped if skip.loud and told_of(town) in skip.reason]
    assert len(told) == 1


BLADE_NO, SHIRT_NO = 70, 71


async def out_again(town: Town, *news: tuple[int, int]) -> None:
    """Another trip for potions, with this in the bag, and back to the hunt. When it stops to ask, it is told to go
    on."""
    world = town.world
    for item_id, amount in news:
        world.give(item_id, amount)
    if world.me.map == FIELD:
        world._take(WHITE_POTION, world.has(WHITE_POTION) - 3)
        await town.until(lambda: world.me.map != FIELD)
    for _ in range(3):
        await town.until(lambda: world.me.map == FIELD and world._goal is None, 12_000)
        if town.state is RunState.RUNNING:
            return
        assert "結果不明" in town.why, town.why
        town.go_on()
    raise AssertionError(town.why)


def struck(town: Town, index: int) -> int:
    """How many tries were asked for, and with that were paid for."""
    return sum(intent.args["index"] == index for intent in town.sent(ActionKind.REFINE_DO))


@pytest.mark.parametrize("when", ["before", "after"])
@pytest.mark.parametrize("keep_going", [True, False])
async def test_a_refining_in_doubt_stays_so_over_the_next_trips(
    keep_going: bool, when: str, monkeypatch: pytest.MonkeyPatch
) -> None:
    """966 R3-04: a trip begins with a clean sheet (Anvil.spoiled), but not with the thing that may have been paid for:
    the order without an answer names it anew on every look."""
    smithy.make_known(monkeypatch)
    bag = (worn(BLADE_NO, SCIMITAR), worn(SHIRT_NO, SHIRT), new_item(80, EMVERETARCON, 6))
    profile = smithy.plan(keep_going=keep_going, default_excess="keep")
    town = await Town(smithy.smithy(*bag), profile=profile).begin()
    await crash(town, ActionKind.REFINE_DO, when)
    # Something else was paid for meanwhile, so the purse does not tell.
    town.world.me = replace(town.world.me, zeny=(town.world.me.zeny or 0) - 500)
    await out_again(town)
    assert town.controller._book.consumption_unknown == 1
    assert (struck(town, BLADE_NO), struck(town, SHIRT_NO)) == (1, 0)
    # Nothing else has to wait for it.
    await out_again(town, (ELUNIUM, 4))
    assert (struck(town, BLADE_NO), struck(town, SHIRT_NO)) == (1, 4) and on_us(town, SHIRT).refine == 4
    # Once it is known how it ended the blade has its turn again.
    town.world.reconcile(ActionKind.REFINE_DO, TicketState.CONFIRMED if when == "after" else TicketState.REJECTED)
    await out_again(town)
    assert on_us(town, SCIMITAR).refine == 6 and struck(town, BLADE_NO) == (6 if when == "after" else 7)


@pytest.mark.parametrize("hidden", [{"unread": ("bag",)}, {"zeny": None}])
async def test_nor_is_it_paid_again_while_the_bag_or_the_purse_cannot_be_read(
    hidden: dict[str, Any], monkeypatch: pytest.MonkeyPatch
) -> None:
    """As long as that lasts nobody names it anew (orphans.settle)."""
    smithy.make_known(monkeypatch)
    bag = (worn(BLADE_NO, SCIMITAR), new_item(80, EMVERETARCON, 6))
    town = await Town(smithy.smithy(*bag), profile=smithy.plan(keep_going=True, default_excess="keep")).begin()
    await crash(town, ActionKind.REFINE_DO, "after")
    town.world.me = replace(town.world.me, zeny=(town.world.me.zeny or 0) - 500)
    await out_again(town)
    seen, blind = TownWorld.frame, 0

    def frame(world: TownWorld, index: int) -> Any:
        nonlocal blind
        whole = seen(world, index)
        # On the whole trip one second out of four.
        if world.me.map == FIELD or world.now_ms % 4_000 >= 1_000:
            return whole
        blind += 1
        return replace(whole, self=replace(whole.self, zeny=None)) if "zeny" in hidden else replace(whole, **hidden)

    monkeypatch.setattr(TownWorld, "frame", frame)
    await out_again(town)
    assert blind > 5 and struck(town, BLADE_NO) == 1


async def test_without_keep_going_the_player_is_asked_once() -> None:
    """965 R2-03: after each start it stood still again."""
    town = await Town(lambda world: world.give(RED_POTION, 10), profile=two_potions()).begin()
    await crash(town, BUY, "before")
    town.world.me = replace(town.world.me, zeny=(town.world.me.zeny or 0) - 500)
    await town.until(lambda: False, 3_000)
    assert town.state is RunState.PAUSED and told_of(town) in town.why
    town.go_on()
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 3_000)
    assert town.state is RunState.RUNNING, town.why
    assert asked_for(town, WHITE_POTION) == 1


async def test_a_storage_that_never_answers_is_left(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the server did not get on with this character, and each thing in the bag was offered to the storage
    for a quarter of a minute, one after the other, for as long as there were any."""

    def change(world: TownWorld) -> None:
        for item_id in (TRUNK, BURNT_TREE, ELUNIUM, ORIDECON, RED_POTION, WHITE_POTION):
            world.give(item_id, 1)

    monkeypatch.setitem(ACTS, ActionKind.STORAGE_PUT, Act(TownWorld._do_store, lambda world, args: "NoEffect"))
    items = {"supplies": {}, "sell_whitelist": ["傑勒比結晶"], "default_excess": "store"}
    town = await Town(change, profile=demo_profile(items, safety={"keep_going": True})).begin()
    await town.until(lambda: len(town.sent(ActionKind.STORAGE_PUT)) >= SILENT, 6_000)
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 6_000)
    assert len(town.sent(ActionKind.STORAGE_PUT)) == SILENT and town.state is RunState.RUNNING
    assert any("倉庫沒有回應" in f"{choice.reason}{choice.skipped}" for choice in town.tape.decisions)


@pytest.mark.parametrize("when", ["before", "after"])
async def test_a_move_past_the_bag_waits_for_the_next_look_into_the_storage(when: str) -> None:
    """965 R2-04: until then nothing is said of it, and nothing waits for it."""

    def change(world: TownWorld) -> None:
        world.has_cart, world.cart = True, [new_item(2, BURNT_TREE, 30)]
        world.give(TRUNK, 5)

    items = {"supplies": {}, "sell_whitelist": ["傑勒比結晶"], "cart": {"enabled": True}, "default_excess": "store"}
    town = await Town(change, profile=demo_profile(items, safety={"keep_going": True})).begin()
    await crash(town, ActionKind.CART_TO_STORAGE, when)
    book, told = town.controller._book, "手推車存倉燃燒一半的木材 × 30 的結果不明"
    await town.until(lambda: any(told in skip.label for skip in town.last.skipped), 200)
    # Something for the next trip.
    town.world.give(TRUNK, 5)
    town.world.give(JELLOPY, 279 - town.world.has(JELLOPY))
    await town.until(lambda: not book.consumption_unknown, 6_000)
    over = next(t for t in book.recent if t.kind is ActionKind.CART_TO_STORAGE)
    assert (over.state, over.reason) == (
        (TicketState.CONFIRMED, "Reconciled") if when == "after" else (TicketState.REJECTED, "NoEffect")
    )
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 6_000)
    assert town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize(
    ("when", "told", "over"),
    [
        ("after", (TicketState.UNKNOWN, GAME_GONE), (TicketState.CONFIRMED, "Reconciled")),
        ("before", (TicketState.UNKNOWN, GAME_GONE), (TicketState.REJECTED, "NoEffect")),
        # The game has told how it ended, while somebody else was there to hear it.
        ("after", (TicketState.CONFIRMED, "Reconciled"), (TicketState.CONFIRMED, "Reconciled")),
        ("before", (TicketState.REJECTED, "ServerRefused"), (TicketState.REJECTED, "ServerRefused")),
    ],
)
async def test_an_order_belongs_to_the_character_that_gave_it(
    when: str, told: Any, over: Any, monkeypatch: pytest.MonkeyPatch
) -> None:
    """965 R2-05: after somebody else had been played, what there was before the order was read off the bag after it."""
    monkeypatch.setattr(MockSource, "kind", property(lambda _: SourceKind.LIVE))
    town = await Town(profile=demo_profile(safety=GOES_ON)).begin()
    world, tape = town.world, town.tape
    world.breaks_at = (BUY, when)
    await town.until(lambda: not world.connected)
    await town.controller.step()
    name = next(name for name, intent in tape.sent if intent.kind is BUY)

    async def play(me: Any, bag: Any, *news: Any) -> list[Ticket]:
        """What is heard of the order from the login of this character until some fights later."""
        first, fights = len(tape.frames), len(town.sent(ActionKind.ATTACK)) + 12
        world.me, world.bag = me, bag
        world.reconnect()
        while "換了角色" not in town.why or town.state is not RunState.READY:
            assert await town.controller.step()
        town.go_on()
        for state, reason in news:
            world.reconcile(BUY, state, reason)
        await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 3_000)
        assert town.state is RunState.RUNNING, town.why
        return [t for frame in tape.frames[first:] for t in frame.tickets if t.operation_id == name]

    mine = world.me, world.bag
    # They have all that they need.
    theirs = [new_item(2, BOW, 1, equipped=True), new_item(3, ARROW, 900), new_item(4, WHITE_POTION, 20)]
    assert await play(replace(world.me, name="別人", zeny=70_000), theirs, told) == []
    last = (await play(*mine))[-1]
    assert (last.state, last.reason) == over
    assert len(town.did(BUY)) == (when == "after") and not town.controller._book.consumption_unknown


def test_without_a_look_before_the_order_nothing_is_made_up() -> None:
    """The bag that is seen later may have all of it already."""
    world, planner = TownWorld(now_ms=100_000, seed=1), RulePlanner()
    standard(world)
    bought = Ticket("a", "", BUY, TicketState.UNKNOWN, ROWS, 99_000, 99_000, None, GAME_GONE)

    def plan() -> Any:
        world.now_ms += 1_000
        profile = demo_profile(safety=GOES_ON)
        return planner.plan(PlanContext(world.frame(0), profile, (bought,), Mode.ACTIVE, 0, {}))

    # First heard of when somebody had come back, before anything was planned.
    planner.see((bought,), 100_000)
    decisions = [plan() for _ in range(30)]
    assert not any(decision.settled for decision in decisions)
    assert any("白色藥水 × 10（12,000 Zeny）" in skip.reason for skip in decisions[-1].skipped if skip.loud)


def in_doubt(kind: ActionKind, args: dict[str, Any], shop: ShopState | None = None) -> Situation:
    """What the steps get to see once that order is known to be in doubt."""
    world, memory = TownWorld(now_ms=100_000, seed=1), Memory()
    standard(world)
    lost = Ticket("a", "", kind, TicketState.UNKNOWN, args, 0, 0, None, GAME_GONE)
    frame = replace(world.frame(0), shop=shop)
    context = PlanContext(frame, demo_profile(safety=GOES_ON), (lost,), Mode.ACTIVE, 0, {})
    assert orphans.settle(Situation(context, memory, [], None, True)) is None
    context = orphans.apart(context, memory.town)
    assert memory.town.doubts == {"a"} and not context.open_tickets
    return Situation(context, memory, [], None, True)


def test_what_may_be_paid_for_already_is_not_on_offer() -> None:
    rows = (ShopRow(WHITE_POTION, 1_200), ShopRow(RED_POTION, 50))
    for kind, args, mode, left in (
        (BUY, ROWS, "buy", [RED_POTION]),
        (ActionKind.BARTER_BUY, FREE, "barter", [WHITE_POTION]),
        # Another dealer, another trade.
        (BUY, ROWS, "barter", [WHITE_POTION, RED_POTION]),
        # What is sold is in the bag to be sold, and what is mended was broken: neither is asked for blindly.
        (SELL, SOLD, "buy", [WHITE_POTION, RED_POTION]),
        (ActionKind.REPAIR, MEND, "buy", [WHITE_POTION, RED_POTION]),
    ):
        shop = in_doubt(kind, args, ShopState(True, "103", 1, mode, rows)).frame.shop
        assert shop is not None and [row.item_id for row in shop.rows] == left
    assert in_doubt(ActionKind.REFINE_DO, REFINE).memory.town.anvil.spoiled == {BOW}


def test_a_way_that_may_be_paid_for_is_walked() -> None:
    s = in_doubt(ActionKind.NAVIGATE, FARE)

    def asked(map_name: str) -> Any:
        way = s.intent(ActionKind.NAVIGATE, {**FARE, "map": map_name}, Priority.SUPPORT, "", "", None)
        out = _not_beside_a_lost_one(s, way, on_trip=False)
        return out.args["max_zeny"] if isinstance(out, Intent) else out

    assert (asked("geffen"), asked("payon")) == (0, 5_000)


async def test_after_a_sale_in_doubt_the_next_loot_is_sold() -> None:
    town = await Town(profile=demo_profile(safety=GOES_ON)).begin()
    await crash(town, SELL, "after")
    town.world.me = replace(town.world.me, zeny=(town.world.me.zeny or 0) - 500)
    fights = len(town.sent(ActionKind.ATTACK)) + 3
    await town.until(lambda: len(town.sent(ActionKind.ATTACK)) > fights, 3_000)
    assert town.controller._book.consumption_unknown == 1
    town.world.give(JELLOPY, 279 - town.world.has(JELLOPY))
    await town.until(lambda: len(town.did(SELL)) > 1, 3_000)
    assert town.state is RunState.RUNNING, town.why


@pytest.mark.parametrize("known", [True, False])
def test_an_order_to_the_bank_that_only_we_remember_ends_no_other_trade(known: bool) -> None:
    """The balance tells of it for as long as the order is noted. After that nobody else looks at it any more."""
    world, memory = TownWorld(now_ms=100_000, seed=1), Memory()
    standard(world)
    if known:
        memory.town.bank.begin(Transfer(5_000, 0), 0)
    put = Ticket("a", "", ActionKind.BANK_DEPOSIT, TicketState.UNKNOWN, {"zeny": 5_000}, 0, 0, None, GAME_GONE)
    context = PlanContext(world.frame(0), demo_profile(safety=GOES_ON), (put,), Mode.ACTIVE, 0, {})
    s = Situation(context, memory, [], None, True)
    assert orphans.settle(s) is None
    assert bool(orphans.apart(context, memory.town).open_tickets) is known
    assert [skip.reason for skip in s.skipped if "5,000 Zeny" in skip.reason and skip.loud] == ([] if known else [ANY])
