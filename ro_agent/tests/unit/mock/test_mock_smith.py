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
    assert world.frame(2).shop is not None and not world.frame(2).shop.open  # type: ignore[union-attr]
