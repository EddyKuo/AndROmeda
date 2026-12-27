"""An attack through a wall: the server wants a free line and says nothing when there is none."""

from __future__ import annotations

from typing import Any

from engine_fakes import Plans, me, monster, profile, ticket
from fight_fakes import args, kind

from ro_agent.engine.types import ActionKind, TicketState

FIELD: dict[str, Any] = {
    "lock_map": {"map": "prt_fild08", "center": [100, 100], "radius": [20, 20]},
    "combat": {"preferred_distance": 1, "basic_attack_fallback": True},
}
CELL = me().cell or (0, 0)
BESIDE = CELL[0] + 3, CELL[1] - 2


def test_behind_a_wall_it_goes_there_and_asks_for_no_blow() -> None:
    plans = Plans(profile(FIELD))
    out = plans.see(own=me(attack_range=1), now_ms=0, units=(monster("50:1", BESIDE, in_sight_line=False),))
    assert kind(out) is ActionKind.MOVE_TO, out.reason
    assert (args(out)["x"], args(out)["y"]) == BESIDE


def test_with_a_free_line_it_strikes() -> None:
    plans = Plans(profile(FIELD))
    out = plans.see(own=me(attack_range=1), now_ms=0, units=(monster("50:1", BESIDE, in_sight_line=True),))
    assert kind(out) is ActionKind.ATTACK, out.reason


def test_a_blow_that_nobody_answers_is_not_asked_for_for_ever() -> None:
    plans, seen, now = Plans(profile(FIELD)), (monster("50:1", BESIDE, in_sight_line=True),), 0
    asked = 0
    for now in range(0, 30_000, 3_100):
        sent = (ticket(ActionKind.ATTACK, TicketState.SENT, f"t-{now}", now - 3_100, target="50:1"),) if asked else ()
        out = plans.see(own=me(attack_range=1), now_ms=now, units=seen, open_tickets=sent)
        asked += kind(out) is ActionKind.ATTACK
    assert asked < 6
