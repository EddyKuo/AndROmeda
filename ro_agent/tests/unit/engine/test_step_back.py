"""A shooter that steps back: from what is slow, and not from what comes along and strikes all the way."""

from __future__ import annotations

from typing import Any

from engine_fakes import Plans, damage, me, monster, profile, skipped, ticket
from fight_fakes import args, kind

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, TicketState


def archer() -> LoadedProfile:
    return profile({"combat": {"preferred_distance": 6, "max_distance": 9, "kite_when_closer_than": 3}})


def steps(plans: Plans, start: int, struck_after: int | None) -> int:
    """How many of five meetings with one of that kind make it step back. It is beside us again after a second."""
    walked, cell, now = 0, (100, 100), start
    for _ in range(5):
        near: dict[str, Any] = {
            "own": me(cell=cell),
            "units": (monster(cell=(cell[0] + 1, cell[1]), attacking_us=True),),
        }
        out = plans.see(now_ms=now, **near)
        if kind(out) is not ActionKind.MOVE_TO:
            assert "跟得上" in skipped(out, "拉開距離")
            break
        walked, cell = walked + 1, (args(out)["x"], args(out)["y"])
        went = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, f"m-{now}", now, **args(out))
        blow = () if struck_after is None else (damage("10:1", "self", 60, at_ms=now + struck_after, seq=now + 1),)
        beside = monster(cell=(cell[0] + 1, cell[1]), attacking_us=True)
        plans.see(now_ms=now + 1_000, own=me(cell=cell), units=(beside,), tickets=(went,), events=blow)
        now += 4_000
    return walked


def test_from_a_slow_one_it_steps_back_every_time() -> None:
    assert steps(Plans(archer()), 0, None) == 5
    assert steps(Plans(archer()), 0, 100) == 5, "that blow was struck before the first step"


def test_from_one_that_strikes_on_the_way_only_twice() -> None:
    """Seen live: 226 steps back from the yellow novus, 1.1 seconds each, with as many blows as when it stood."""
    plans = Plans(archer())
    assert steps(plans, 0, 700) == 2
    # One of us may have been slowed down: once more after a while.
    assert steps(plans, 1_000_000, None) == 5
