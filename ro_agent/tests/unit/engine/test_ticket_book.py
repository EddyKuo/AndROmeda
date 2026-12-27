"""An attack that the server ignored may be asked for again; nothing that uses something up ever is."""

from __future__ import annotations

from dataclasses import replace

from engine_fakes import ticket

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
