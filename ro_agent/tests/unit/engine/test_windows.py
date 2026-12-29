"""A storage that the server closed with the change of map, as in the recording of a wizard (2026-12-29, 48:29)."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from engine_fakes import Plans, item, me, profile, ticket

from ro_agent.engine.types import ActionKind, Epochs, StorageState, TicketState

TOWN = {"enabled": True, "storage_npc": "prontera 151 29", "auto_storage": True}
SETTINGS = {"town_service": TOWN, "lock_map": {"map": "mosk_dun01", "waypoints": [[204, 36], [180, 40]]}}
OPEN = StorageState(True, "personal", 10, 600, (item(4545, 2),))
STORES = {"storage": OPEN, "blocking_window": "storage"}
IN_TOWN = {"own": me(map="prontera", cell=(156, 26)), "epochs": Epochs(session=2, map=92, control=50)}
OUTSIDE = {"own": me(map="prt_fild08", cell=(170, 375)), "epochs": Epochs(session=2, map=93, control=50)}


def _through_the_portal(**after: Any) -> Plans:
    plans = Plans(profile(config=SETTINGS))
    plans.see(now_ms=2_907_372, **IN_TOWN, **STORES)
    out = plans.see(now_ms=2_909_091, **OUTSIDE, **after)
    assert out.intent is None or out.intent.kind is not ActionKind.STORAGE_CLOSE
    return plans


def test_a_storage_does_not_come_through_the_portal() -> None:
    town = _through_the_portal(**STORES).planner._memory.town
    assert town.left_open == {"storage"}


def test_it_is_closed_for_good_once_the_game_shows_it() -> None:
    plans = _through_the_portal(**STORES)
    plans.see(now_ms=2_909_200, **OUTSIDE)
    assert not plans.planner._memory.town.left_open
    # The next one is a new one, and is closed as always.
    out = plans.see(now_ms=2_920_000, **OUTSIDE, **STORES)
    assert out.intent is not None and out.intent.kind in (ActionKind.STORAGE_CLOSE, ActionKind.STORAGE_PUT)


def test_whoever_gets_no_answer_does_not_ask_for_ever() -> None:
    plans = Plans(profile(config=SETTINGS))
    plans.see(now_ms=3_031_000, **OUTSIDE)
    first = plans.see(now_ms=3_031_700, **OUTSIDE, **STORES)
    assert first.intent is not None and first.intent.kind is ActionKind.STORAGE_CLOSE
    lost = tuple(
        ticket(ActionKind.STORAGE_CLOSE, TicketState.TIMED_OUT, f"c{at}", at, at + 5_000)
        for at in (3_031_716, 3_036_841)
    )
    again = plans.see(now_ms=3_036_820, open_tickets=lost[:1], **OUTSIDE, **STORES)
    assert again.intent is not None and again.intent.kind is ActionKind.STORAGE_CLOSE
    out = plans.see(now_ms=3_041_900, open_tickets=lost, **OUTSIDE, **STORES)
    assert out.intent is None or out.intent.kind is not ActionKind.STORAGE_CLOSE


def test_a_game_that_takes_it_for_open_is_told_to_the_player() -> None:
    plans = _through_the_portal(**STORES)
    way = ticket(ActionKind.NAVIGATE, TicketState.REJECTED, "n1", 2_909_200, map="mosk_dun01", x=204, y=36)
    refused = replace(way, reason="Busy: a dialog is open")
    out = plans.see(now_ms=2_909_400, tickets=(refused,), **OUTSIDE, **STORES)
    assert out.halt == "window_stuck" or "登出再登入" in out.reason
