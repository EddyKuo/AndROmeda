"""The refining window, cards and barter shops of the made-up town."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest

from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority, ShopCost, ShopRow, Ticket, TicketState
from ro_agent.sources.mock_smith import BLESSING, ELUNIUM, ELUNIUM_STONE, HYDRA_CARD, SHIRT
from ro_agent.sources.mock_town import FALCHION, TOWN, Npc, TownWorld, new_item, refiner
from ro_agent.sources.mock_world import ANSWER_POLLS

SMITH = Npc(700, "精煉師", TOWN, (150, 182), refiner)
ORES = ShopRow(ELUNIUM, 0, "鋁", unit_weight=200, row=1, refine=0, cost=(ShopCost(ELUNIUM_STONE, 5, "鋁原石"),))
SWAPS = Npc(701, "礦石商人", TOWN, (150, 184), barter=(ORES,))


def town(*bag: BagItem, zeny: int = 10_000) -> TownWorld:
    world = TownWorld(now_ms=1_000, seed=1, npcs=[SMITH, SWAPS])
    world.enter(TOWN, (150, 180), expected=True)
    world.bag = list(bag)
    world.me = replace(world.me, alive=True, hp=500, max_hp=500, zeny=zeny, weight=0, max_weight=50_000)
    return world


class Asks:
    def __init__(self, world: TownWorld) -> None:
        self.world, self.count = world, 0

    def __call__(self, kind: ActionKind, **args: Any) -> Ticket:
        self.count += 1
        intent = Intent(kind, args, Priority.SUPPORT, "試", "試", self.world.epochs)
        ticket = self.world.submit(f"o{self.count}", intent)
        for _ in range(ANSWER_POLLS + 1):
            self.world.advance(200)
            self.world.deliver()
        return self.world._orders[ticket.operation_id].ticket

    def to_the_smith(self) -> None:
        self(ActionKind.DIALOG_TALK, target=SMITH.key)
        self(ActionKind.DIALOG_CLOSE, step=self.world.frame(1).dialog.step)  # type: ignore[union-attr]


def shirt(refine: int = 0, **more: Any) -> BagItem:
    return new_item(5, SHIRT, 1, refine=refine, **more)


def metal(amount: int = 5) -> BagItem:
    return new_item(6, ELUNIUM, amount)


def test_a_try_is_paid_and_told() -> None:
    world = town(shirt(), metal(2))
    ask = Asks(world)
    assert ask(ActionKind.REFINE_PUT, **shirt().args()).reason == "NotReady: no refining window is open"
    ask.to_the_smith()
    seen = world.frame(2)
    assert seen.blocking_window == "refine" and seen.refine is not None and seen.refine.index is None
    assert ask(ActionKind.MOVE_TO, x=151, y=180).state is TicketState.REJECTED
    assert ask(ActionKind.REFINE_PUT, **shirt().args()).state is TicketState.CONFIRMED
    window = world.frame(3).refine
    assert window is not None and (window.index, window.item_id, window.materials[0].chance) == (5, SHIRT, 100)
    tried = ask(ActionKind.REFINE_DO, **shirt().args(), material=ELUNIUM, max_total=2_000)
    assert tried.state is TicketState.CONFIRMED
    assert tried.result == {"result": "success", "refine": 1, "spent": 2_000}
    after = world.frame(4)
    assert after.refine is not None and after.refine.revision > window.revision
    assert after.self.zeny == 8_000 and world.has(ELUNIUM) == 1 and after.bag[0].refine == 1
    # Of the thing as it was before nobody may order a second try.
    again = ask(ActionKind.REFINE_DO, **shirt().args(), material=ELUNIUM, max_total=2_000)
    assert again.reason == "StaleFingerprint" and world.has(ELUNIUM) == 1
    ask(ActionKind.REFINE_CLOSE)
    assert world.frame(5).blocking_window is None


@pytest.mark.parametrize(
    ("end", "level", "left"), [("downgraded", 6, True), ("failed", 7, True), ("broken", None, False)]
)
def test_how_a_try_ends(end: str, level: int | None, left: bool) -> None:
    world = town(shirt(7), metal(), new_item(7, BLESSING, 3))
    ask = Asks(world)
    ask.to_the_smith()
    ask(ActionKind.REFINE_PUT, **shirt(7).args())
    world.smith.ends = [end]
    tried = ask(ActionKind.REFINE_DO, **shirt(7).args(), material=ELUNIUM, blessing=end == "failed", max_total=2_000)
    assert tried.state is TicketState.CONFIRMED and tried.result["result"] == end and tried.result["refine"] == level
    window = world.frame(9).refine
    assert window is not None and window.open and (window.index == 5) is left
    assert any(item.item_id == SHIRT for item in world.bag) is left
    assert world.has(BLESSING) == (2 if end == "failed" else 3)


@pytest.mark.parametrize(
    ("change", "args", "why"),
    [
        (lambda w: w._pay(9_000), {}, "NotEnoughZeny"),
        (lambda w: None, {"max_total": 1_999}, "BudgetExceeded: 2000"),
        (lambda w: setattr(w, "max_per_purchase", 100), {}, "BudgetExceeded: over the player's limit for one payment"),
        (lambda w: w._take(ELUNIUM, 5), {}, f"MissingItem: item {ELUNIUM}"),
        (lambda w: None, {"blessing": True}, "InvalidTarget: no blessing helps at this level"),
        (lambda w: None, {"material": 984}, "StaleStep: not one of the materials"),
    ],
)
def test_no_try_without_its_price(change: Callable[[TownWorld], None], args: dict[str, Any], why: str) -> None:
    world = town(shirt(), metal())
    ask = Asks(world)
    ask.to_the_smith()
    ask(ActionKind.REFINE_PUT, **shirt().args())
    change(world)
    zeny = world.me.zeny
    order = shirt().args() | {"material": ELUNIUM, "max_total": 2_000} | args
    assert ask(ActionKind.REFINE_DO, **order).reason == why and world.me.zeny == zeny


def test_a_lost_answer_is_settled_by_the_bag() -> None:
    world = town(shirt(), metal())
    ask = Asks(world)
    ask.to_the_smith()
    ask(ActionKind.REFINE_PUT, **shirt().args())
    world.loses = [(ActionKind.REFINE_DO, "after")]
    lost = ask(ActionKind.REFINE_DO, **shirt().args(), material=ELUNIUM, max_total=2_000)
    assert lost.state is TicketState.UNKNOWN and world.has(ELUNIUM) == 4


def test_a_card_goes_in_for_good() -> None:
    sword = new_item(5, FALCHION, 1, slots=1, fits_in=2)
    card = new_item(6, HYDRA_CARD, 2, fits_in=2)
    world = town(sword, card)
    ask = Asks(world)
    order = sword.args() | {"card_index": 6, "card_item_id": HYDRA_CARD}
    assert ask(ActionKind.CARD_INSERT, **order).state is TicketState.CONFIRMED
    assert world.bag[0].cards == (HYDRA_CARD,) and world.has(HYDRA_CARD) == 1
    full = world.bag[0].args() | {"card_index": 6, "card_item_id": HYDRA_CARD}
    assert ask(ActionKind.CARD_INSERT, **full).reason == "InvalidTarget: no free slot"
    world.bag[0] = new_item(5, SHIRT, 1, slots=1, fits_in=16)
    wrong = world.bag[0].args() | {"card_index": 6, "card_item_id": HYDRA_CARD}
    assert ask(ActionKind.CARD_INSERT, **wrong).reason == "InvalidTarget: the card does not go there"


@pytest.mark.parametrize("marked", [0, 1])
def test_a_favourite_neither_gets_a_card_nor_is_one_that_goes_in(marked: int) -> None:
    world = town(new_item(5, FALCHION, 1, slots=1, fits_in=2), new_item(6, HYDRA_CARD, 1, fits_in=2))
    world.bag[marked] = replace(world.bag[marked], favorite=True)
    order = world.bag[0].args() | {"card_index": 6, "card_item_id": HYDRA_CARD}
    assert Asks(world)(ActionKind.CARD_INSERT, **order).reason == "ProtectedItem: a favourite"


@pytest.mark.parametrize(
    ("marked", "reason"),
    [(0, "a favourite"), (1, "it might take slot 6"), (2, "it might take slot 7")],
)
def test_nothing_locked_is_refined_or_used_up_for_it(marked: int, reason: str) -> None:
    world = town(shirt(7), metal(), new_item(7, BLESSING, 9))
    ask = Asks(world)
    ask.to_the_smith()
    ask(ActionKind.REFINE_PUT, **shirt(7).args())
    world.bag[marked] = replace(world.bag[marked], favorite=True)
    order = shirt(7).args() | {"material": ELUNIUM, "max_total": 10_000, "blessing": True}
    assert ask(ActionKind.REFINE_DO, **order).reason == f"ProtectedItem: {reason}"


def test_nothing_locked_is_put_into_the_window() -> None:
    world = town(replace(shirt(), favorite=True))
    ask = Asks(world)
    ask.to_the_smith()
    assert ask(ActionKind.REFINE_PUT, **shirt().args()).reason == "ProtectedItem: a favourite"


def test_a_barter_shop_takes_things() -> None:
    world = town(new_item(6, ELUNIUM_STONE, 12))
    ask = Asks(world)
    ask(ActionKind.DIALOG_TALK, target=SWAPS.key)
    shop = world.frame(1).shop
    assert shop is not None and (shop.mode, shop.rows) == ("barter", (ORES,))
    key = {"shop_key": shop.shop_key, "revision": shop.revision, "max_total": 0}
    line = {"row": 1, "item_id": ELUNIUM}
    assert ask(ActionKind.BARTER_BUY, **key, rows=[line | {"amount": 3}]).reason == f"MissingItem: item {ELUNIUM_STONE}"
    world.bag[0] = replace(world.bag[0], favorite=True)
    kept = ask(ActionKind.BARTER_BUY, **key, rows=[line | {"amount": 2}])
    assert kept.reason == "ProtectedItem: it might take slot 6"
    world.bag[0] = replace(world.bag[0], favorite=False)
    assert ask(ActionKind.BARTER_BUY, **key, rows=[line | {"amount": 2}]).result == {"spent": 0}
    assert world.has(ELUNIUM) == 2 and world.has(ELUNIUM_STONE) == 2
    # The server leaves its window open, but the client closes it with the answer (ro_client windows/shops_inv_data.cpp,
    # purchase_result, and its test shops_inv_test.cpp).
    assert world.frame(2).shop is not None and not world.frame(2).shop.open  # type: ignore[union-attr]
    assert ask(ActionKind.SHOP_CLOSE).state is TicketState.NO_OP


def test_what_lies_in_the_window_already_is_not_put_in_again() -> None:
    world = town(shirt(), metal())
    ask = Asks(world)
    ask.to_the_smith()
    ask(ActionKind.REFINE_PUT, **shirt().args())
    lists = world.smith.revision
    again = ask(ActionKind.REFINE_PUT, **shirt().args())
    assert again.state is TicketState.NO_OP and world.smith.revision == lists
    ask(ActionKind.REFINE_CLOSE)
    assert ask(ActionKind.REFINE_CLOSE).state is TicketState.NO_OP


def test_a_thing_without_materials_does_not_lie_in_the_window() -> None:
    """The server's list is empty then and names no thing (ro_client windows/mail_refine_data.cpp)."""
    world = town(shirt(20), metal())
    ask = Asks(world)
    ask.to_the_smith()
    for lists in (1, 2):
        assert (
            ask(ActionKind.REFINE_PUT, **shirt(20).args()).reason == "InvalidTarget: it cannot be refined any further"
        )
        seen = world.frame(lists).refine
        assert seen is not None and (seen.index, seen.item_id, seen.cannot_refine) == (None, None, True)
        assert seen.revision == lists + 1


@pytest.mark.parametrize("kind", [ActionKind.REFINE_PUT, ActionKind.REFINE_DO, ActionKind.CARD_INSERT])
def test_the_dead_do_nothing_at_the_smith(kind: ActionKind) -> None:
    world = town(shirt(), metal())
    ask = Asks(world)
    ask.to_the_smith()
    world.me = replace(world.me, alive=False)
    assert ask(kind, **shirt().args()).reason == "Dead"


TWICE = "InvalidParams: a row or an item is listed twice"
RISKY = "ProtectedItem: it might take slot 6"


@pytest.mark.parametrize(
    ("change", "lines", "why"),
    [
        # cost_refusal and plan_barter of ro_client game_api/action_plans.cpp, in their order.
        ({}, [(1, SHIRT, 1), (1, SHIRT, 1)], TWICE),
        ({}, [(1, SHIRT, 1), (2, SHIRT, 1)], TWICE),
        ({}, [(1, SHIRT, 4)], "MissingItem: only 3 in stock"),
        ({"cards": (HYDRA_CARD,)}, [(1, SHIRT, 1)], RISKY),
        ({"grade": 1}, [(1, SHIRT, 1)], RISKY),
        ({"options": 2}, [(1, SHIRT, 1)], RISKY),
        ({"refine": 4}, [(1, SHIRT, 1)], RISKY),
        ({"favorite": True}, [(1, SHIRT, 1)], RISKY),
        # The server passes over what is worn, whatever is in it.
        ({"equipped": True, "cards": (HYDRA_CARD,)}, [(1, SHIRT, 1)], f"MissingItem: item {FALCHION}"),
        # Where a level is asked for, only that one counts.
        ({"refine": 4}, [(3, ELUNIUM, 1)], f"MissingItem: item {FALCHION}"),
        ({"refine": 7}, [(3, ELUNIUM, 1)], None),
        ({}, [(1, SHIRT, 1)], None),
    ],
)
def test_what_a_barter_shop_would_take(
    change: dict[str, Any], lines: list[tuple[int, int, int]], why: str | None
) -> None:
    blade, seven = (ShopCost(FALCHION, 1),), (ShopCost(FALCHION, 1, refine=7),)
    rows = (
        ShopRow(SHIRT, 0, stock=3, row=1, cost=blade),
        ShopRow(SHIRT, 0, row=2, cost=blade),
        ShopRow(ELUNIUM, 0, row=3, cost=seven),
    )
    world = town(replace(new_item(6, FALCHION, 1), **change))
    asked = swap(world, rows, lines)
    assert (asked.state, asked.reason) == (
        (TicketState.CONFIRMED, None) if why is None else (TicketState.REJECTED, why)
    )
    assert world.has(FALCHION) == (why is not None)


def swap(world: TownWorld, rows: tuple[ShopRow, ...], lines: list[tuple[int, int, int]]) -> Ticket:
    world.npcs = [replace(SWAPS, barter=rows)]
    ask = Asks(world)
    ask(ActionKind.DIALOG_TALK, target=SWAPS.key)
    shop = world.frame(1).shop
    assert shop is not None and shop.mode == "barter"
    wanted = [{"row": row, "item_id": item, "amount": amount} for row, item, amount in lines]
    return ask(ActionKind.BARTER_BUY, shop_key=shop.shop_key, revision=shop.revision, max_total=0, rows=wanted)


def test_what_a_quest_needs_is_not_given_away() -> None:
    world = town(new_item(6, ELUNIUM_STONE, 12))
    world.protected = {ELUNIUM_STONE}
    assert swap(world, (ORES,), [(1, ELUNIUM, 1)]).reason == f"ProtectedItem: a quest needs item {ELUNIUM_STONE}"


@pytest.mark.parametrize(("room", "fits"), [(-800, True), (-801, False)])
def test_a_barter_may_be_too_heavy(room: int, fits: bool) -> None:
    """What is given away makes room for it: here five stones of 20 for one of 20."""
    world = town(new_item(6, ELUNIUM_STONE, 5))
    world.me = replace(world.me, weight=1_000, max_weight=1_000 + room)
    asked = swap(world, (ORES,), [(1, ELUNIUM, 1)])
    assert asked.reason == (None if fits else "Overweight") and world.has(ELUNIUM) == fits


def test_what_is_worn_is_not_given_for_another() -> None:
    worn, spare = new_item(5, FALCHION, 1, equipped=True), new_item(6, FALCHION, 1)
    world = town(worn, spare)
    assert swap(world, (ShopRow(SHIRT, 0, row=1, cost=(ShopCost(FALCHION, 1),)),), [(1, SHIRT, 1)]).reason is None
    assert worn in world.bag and spare not in world.bag
