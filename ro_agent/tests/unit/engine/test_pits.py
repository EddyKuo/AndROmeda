"""The wells in the old shrine of Ayothaya: nothing tells of them, and one step in is death (rules.pits)."""

from __future__ import annotations

import pytest
from engine_fakes import Plans, me, monster, profile
from fight_fakes import reasons, situation

from ro_agent.behavior import movement
from ro_agent.engine.types import Cell
from ro_agent.rules import pits

SHRINE = "ayo_dun01"


@pytest.mark.parametrize(
    ("at", "goal", "crosses"),
    [
        # Where the free warper sets us down, to the first point of the round: through the gate with the hole.
        ((24, 279), (20, 260), True),
        ((24, 279), (24, 268), True),
        ((24, 279), (100, 260), False),
        ((12, 279), (12, 262), False),
        # The two others, and the same corner of a hall without one.
        *(((276, 280), (268, 262), True), ((24, 33), (20, 19), True), ((24, 179), (20, 160), False)),
        # In the gate, before the wall: away from the hole, past it, over it, to the far side; and beside it.
        *(((24, 275), (24, 280), False), ((24, 275), (37, 279), False), ((24, 275), (31, 274), True)),
        *(((22, 275), (22, 268), True), ((24, 272), (24, 277), False), ((24, 272), (30, 272), True)),
    ],
)
def test_nobody_walks_into_a_hole_in_the_floor(at: Cell, goal: Cell, crosses: bool) -> None:
    """Seen live three times: a full bar of HP, no blow, and dead, a few steps from where the free warper puts us."""
    s = situation(profile({"lock_map": {"map": SHRINE}}), own=me(map=SHRINE, cell=at))
    assert movement.crosses_avoid_zone(s, goal) is crosses


def test_the_round_begins_with_a_point_that_no_hole_lies_before() -> None:
    settings = profile({"lock_map": {"map": SHRINE, "waypoints": [[20, 260], [100, 260]]}})
    out = Plans(settings).see(own=me(map=SHRINE, cell=(24, 279)))
    assert out.intent is not None and "(100, 260)" in out.intent.label, reasons(out)


def test_what_stands_beside_the_hole_is_left_alone() -> None:
    settings = profile({"lock_map": {"map": SHRINE, "waypoints": [[100, 260]]}})
    beside, free = monster("10:1", (27, 275)), monster("10:2", (16, 281))
    alone = Plans(settings).see(own=me(map=SHRINE, cell=(24, 279)), units=(beside,))
    assert alone.intent is not None and "(100, 260)" in alone.intent.label, reasons(alone)
    both = Plans(settings).see(own=me(map=SHRINE, cell=(24, 279)), units=(beside, free))
    assert both.intent is not None and "巡邏" not in both.intent.label, reasons(both)


def test_the_client_is_not_asked_for_a_way_past_a_hole() -> None:
    """It goes round corners by itself and knows the walls only."""
    assert pits.is_between(SHRINE, (24, 279), (20, 260)) and not pits.is_between(SHRINE, (100, 260), (140, 180))
    assert not pits.is_between("prt_fild08", (24, 279), (20, 260))


def test_on_any_other_map_the_same_step_is_free() -> None:
    s = situation(profile({"lock_map": {"map": "prt_fild08"}}), own=me(map="prt_fild08", cell=(24, 279)))
    assert not movement.crosses_avoid_zone(s, (20, 260))
