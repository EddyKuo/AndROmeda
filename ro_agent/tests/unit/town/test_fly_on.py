"""A long way over one map is flown, a short one walked; a client that does not tell the length changes nothing."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior import escape
from ro_agent.behavior.town import fly_on, travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import TownMemory
from ro_agent.config.models import TownService
from ro_agent.engine.types import ActionKind, Epochs, Intent, NavState, Priority, SelfState, Ticket, TicketState
from ro_agent.ipc.convert import _nav

FREE, BOUGHT = 12323, 601
GOAL = Place("prt_fild08", (166, 372))


def walking(nav: NavState | None, **bag: int) -> Any:
    memory = SimpleNamespace(town=TownMemory(), flew_ms=None, no_flights=lambda: False, no_flights_on=None, map="m")
    items = [SimpleNamespace(item_id=int(key[1:]), amount=amount) for key, amount in bag.items()]
    me = SelfState(map="mjolnir_01", cell=(100, 100), hp=100, max_hp=100)
    return SimpleNamespace(memory=memory, me=me, here=me.map, now=100_000, frame=SimpleNamespace(nav=nav, bag=items))


@pytest.fixture(autouse=True)
def _wing(monkeypatch: pytest.MonkeyPatch) -> None:
    def wing_on(s: Any, why: str, keep: int) -> Intent | None:
        if sum(b.amount for b in s.frame.bag) <= keep:
            return None
        return Intent(ActionKind.USE_ITEM, {}, Priority.MOVE, "蒼蠅翅膀 × 1", why, Epochs())

    monkeypatch.setattr(escape, "wing_on", wing_on)
    monkeypatch.setattr(fly_on.recovery, "is_critical", lambda s: False)


@pytest.mark.parametrize(
    ("leg", "bag", "flies"),
    [
        (230, {"i12323": 1}, True),
        (200, {"i12323": 50}, False),
        # Bought ones for longer ways only, and some stay for getting away.
        (240, {"i601": 20}, False),
        (300, {"i601": 20}, True),
        (300, {"i601": 6}, False),
        (300, {}, False),
        (None, {"i12323": 50}, False),
    ],
)
def test_only_where_it_saves_time(leg: int | None, bag: dict[str, int], flies: bool) -> None:
    s = walking(NavState(True, leg_cells=leg, cells=leg), **bag)
    assert (fly_on.on_the_way(s, GOAL, "x") is not None) is flies


def test_not_for_ever_on_one_map_and_never_before_the_way_is_measured_anew() -> None:
    s = walking(NavState(True, leg_cells=900, cells=900), i12323=50)
    flown = 0
    for _ in range(20):
        flown += fly_on.on_the_way(s, GOAL, "x") is not None
        s.now += 5_000
    assert flown == fly_on.MOST_FLIGHTS
    s.me = SelfState(map="mjolnir_02", cell=(50, 50), hp=100, max_hp=100)
    s.memory.flew_ms = s.now - 500
    assert fly_on.on_the_way(s, GOAL, "x") is None
    s.memory.flew_ms = s.now - 5_000
    assert fly_on.on_the_way(s, GOAL, "x") is not None


@pytest.mark.parametrize(
    ("cell", "leg", "after", "flies", "barred"),
    [
        # Still there: the map lets nobody fly.
        ((104, 100), 900, 1_500, False, True),
        # Elsewhere, but the client has not measured the way again, then it has, or took too long.
        ((300, 40), 899, 1_500, False, False),
        ((300, 40), 700, 1_500, True, False),
        ((300, 40), 899, 3_100, True, False),
    ],
)
def test_what_the_last_flight_was_good_for(
    cell: tuple[int, int], leg: int, after: int, flies: bool, barred: bool
) -> None:
    s = walking(NavState(True, leg_cells=900, cells=900), i12323=50)
    assert fly_on.on_the_way(s, GOAL, "x") is not None
    s.memory.flew_ms, s.now = s.now, s.now + after
    s.me, s.frame.nav = replace(s.me, cell=cell), NavState(True, leg_cells=leg, cells=leg)
    assert (fly_on.on_the_way(s, GOAL, "x") is not None) is flies
    assert (s.memory.no_flights_on is not None) is barred


def test_the_flight_before_says_nothing_about_the_one_that_has_just_begun() -> None:
    s = walking(NavState(True, leg_cells=756, cells=756), i601=39)
    assert fly_on.on_the_way(s, GOAL, "x") is not None
    s.memory.flew_ms, s.now = s.now + 300, s.now + 1_600
    s.me, s.frame.nav = replace(s.me, cell=(278, 98)), NavState(True, leg_cells=461, cells=461)
    assert fly_on.on_the_way(s, GOAL, "x") is not None
    # Queued still, then never sent at all.
    s.now, s.me = s.now + 400, replace(s.me, cell=(278, 100))
    assert fly_on.on_the_way(s, GOAL, "x") is None and s.memory.no_flights_on is None
    s.now += 3_000
    assert fly_on.on_the_way(s, GOAL, "x") is not None and s.memory.no_flights_on is None


def test_what_the_client_says_and_what_an_old_one_does_not() -> None:
    told = _nav({"active": True, "phase": "Walk", "cells": 812, "legCells": 160}, lambda ms: ms)
    assert (told.cells, told.leg_cells) == (812, 160)
    old = _nav({"active": True, "phase": "Walk"}, lambda ms: ms)
    assert (old.cells, old.leg_cells) == (None, None)


@pytest.mark.parametrize(("cells", "wing"), [(900, True), (200, False), (None, False)])
def test_a_long_way_is_not_walked_for_a_minute_first(cells: int | None, wing: bool) -> None:
    s = walking(NavState(True, cells=cells, leg_cells=50))
    s.attackers = ()
    s.label = lambda kind, name: name
    s.profile = SimpleNamespace(names=SimpleNamespace(label=lambda kind, name: name))
    s.config = SimpleNamespace(
        town_service=TownService(save_map="prontera"), server_features=SimpleNamespace(tw_warper=True)
    )
    args: dict[str, Any] = {"map": GOAL.map, "x": GOAL.cell[0], "y": GOAL.cell[1]}
    going = Ticket("o", "t", ActionKind.NAVIGATE, TicketState.SENT, args, created_ms=s.now - 1_000)
    assert travel._long_on_foot(s, going, GOAL) is wing


@pytest.mark.parametrize(("home", "wing"), [(GOAL.map, True), ("comodo", False)])
def test_the_wing_leads_home_wherever_that_is(home: str, wing: bool) -> None:
    s = walking(NavState(True, cells=900, leg_cells=50))
    s.attackers = ()
    s.me, s.here = replace(s.me, map="gef_fild00"), "gef_fild00"
    s.label = lambda kind, name: name
    s.profile = SimpleNamespace(names=SimpleNamespace(label=lambda kind, name: name))
    s.config = SimpleNamespace(
        town_service=TownService(save_map=home), server_features=SimpleNamespace(tw_warper=False)
    )
    args: dict[str, Any] = {"map": GOAL.map, "x": GOAL.cell[0], "y": GOAL.cell[1]}
    going = Ticket("o", "t", ActionKind.NAVIGATE, TicketState.SENT, args, created_ms=s.now - 1_000)
    assert travel._long_on_foot(s, going, GOAL) is wing
