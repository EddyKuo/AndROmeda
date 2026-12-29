"""An attack that the server ignored may be asked for again; nothing that uses something up ever is."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from engine_fakes import ticket

from ro_agent.engine.reasons import FORGOTTEN, GAME_GONE
from ro_agent.engine.ticket_book import ATTACK_QUIET_MS, TicketBook
from ro_agent.engine.types import ActionKind, Epochs, Intent, Priority, Ticket, TicketState


def again(old: Ticket) -> Intent:
    return Intent(old.kind, old.args, Priority.COMBAT, "", "", Epochs())


def test_the_same_attack_again_takes_the_place_of_the_ignored_one() -> None:
    book = TicketBook()
    old = ticket(ActionKind.ATTACK, TicketState.SENT, "a-1", 1_000, target="10:1")
    book.apply([old])
    book.expire(1_000 + ATTACK_QUIET_MS - 1)
    assert book.blocked(again(old)) is not None
    book.expire(1_000 + ATTACK_QUIET_MS)
    assert book.blocked(again(old)) is None
    new = replace(old, operation_id="a-2", created_ms=3_700, updated_ms=3_700)
    changes = book.apply([new])
    assert [(c.ticket.operation_id, c.ticket.state) for c in changes] == [
        ("a-1", TicketState.CANCELLED),
        ("a-2", TicketState.SENT),
    ]
    # Late news of the first one says nothing about the second.
    assert book.apply([replace(old, state=TicketState.REJECTED, updated_ms=3_800)]) == []
    assert [t.operation_id for t in book.open] == ["a-2"] and book.blocked(again(old)) is not None


def test_a_walk_up_to_it_and_what_is_used_up_are_never_asked_for_twice() -> None:
    book = TicketBook()
    walking = ticket(ActionKind.ATTACK, TicketState.APPROACHING, "a-1", target="10:1")
    drink = ticket(operation_id="i-1")
    book.apply([walking, drink])
    book.expire(5_000)
    assert book.blocked(again(walking)) is not None and book.blocked(again(drink)) is not None


def test_only_an_order_without_an_answer_is_closed_from_what_the_game_shows() -> None:
    book = TicketBook()
    paid = ticket(ActionKind.BANK_DEPOSIT, TicketState.SENT, "b-1", zeny=500)
    book.apply([paid])
    # It may still be answered.
    assert book.close("b-1", True) == [] and book.blocked(again(paid)) is not None
    book.apply([replace(paid, state=TicketState.UNKNOWN, updated_ms=100)])
    (change,) = book.close("b-1", True)
    assert (change.old, change.ticket.state) == (TicketState.UNKNOWN, TicketState.CONFIRMED)
    assert book.blocked(again(paid)) is None and book.close("b-1", False) == []
    # The client goes on telling of it.
    assert book.apply([replace(paid, state=TicketState.UNKNOWN, updated_ms=200)]) == [] and not book.open


def test_what_nobody_will_ever_answer_for_keeps_back_only_what_it_may_have_paid_for() -> None:
    def rows(*item_ids: int) -> dict[str, Any]:
        return {"items": [{"item_id": item_id, "amount": 1} for item_id in item_ids]}

    def free(lost: Ticket, reason: str, *wanted: tuple[ActionKind, dict[str, Any]]) -> list[bool]:
        book = TicketBook()
        book.apply([replace(lost, state=TicketState.UNKNOWN, reason=reason)])
        return [book.blocked(Intent(kind, args, Priority.COMBAT, "", "", Epochs())) is None for kind, args in wanted]

    bought = ticket(ActionKind.SHOP_BUY, operation_id="b-1", **rows(501, 502))
    wanted = (
        (ActionKind.SHOP_BUY, rows(502, 1750)),
        (ActionKind.SHOP_BUY, rows(1750)),
        (ActionKind.SHOP_SELL, rows(502)),
        (ActionKind.REPAIR, {"target": "1", "max_total": 500}),
    )
    for reason in (GAME_GONE, FORGOTTEN):
        assert free(bought, reason, *wanted) == [False, True, True, True]
    # The game may still find out, and takes no other trade until then.
    assert free(bought, "SessionLost", *wanted) == [False] * 4
    way = {"map": "geffen", "x": 1, "y": 1, "max_zeny": 1_200}
    paid = ticket(ActionKind.NAVIGATE, operation_id="n-1", **way)
    ways = [{**way, "x": 9}, {**way, "map": "payon"}, {**way, "max_zeny": 0}]
    assert free(paid, GAME_GONE, *((ActionKind.NAVIGATE, args) for args in ways)) == [False, True, True]
    # What has been moved is not there to be moved again.
    moved = ticket(ActionKind.CART_TO_STORAGE, operation_id="c-1", item_id=909, amount=10)
    assert free(moved, GAME_GONE, (moved.kind, moved.args), (ActionKind.STORAGE_PUT, moved.args)) == [True, True]
    drunk = ticket(ActionKind.USE_ITEM, operation_id="i-1", item_id=501)
    assert free(drunk, GAME_GONE, (ActionKind.USE_ITEM, {"item_id": 502})) == [False]
