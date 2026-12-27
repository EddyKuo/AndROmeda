"""The ninja's slash hides it, and hidden nobody walks: seen live, 150 seconds on one cell."""

from __future__ import annotations

from typing import Any

from engine_fakes import Plans, me, profile
from fight_fakes import args, kind

from ro_agent.behavior.hiding import HIDDEN, LEAP, STRIKE
from ro_agent.engine.types import ActionKind, SkillState, SkillTarget

FIELD: dict[str, Any] = {"lock_map": {"map": "prt_fild08", "center": [100, 100], "radius": [20, 20]}}


def _skill(skill_id: int, level: int, target: SkillTarget = SkillTarget.GROUND) -> SkillState:
    return SkillState(skill_id, level, target, str(skill_id), 10, 9, 0)


def test_with_nobody_near_it_leaps_out_where_it_stands() -> None:
    skills = (_skill(LEAP, 5), _skill(STRIKE, 3, SkillTarget.ENEMY))
    out = Plans(profile(FIELD)).see(own=me(statuses=(HIDDEN,)), now_ms=0, skills=skills)
    assert kind(out) is ActionKind.CAST_GROUND, out.reason
    cell = me().cell
    assert cell is not None and args(out) == {"skill_id": LEAP, "level": 1, "x": cell[0], "y": cell[1]}


def test_not_when_nothing_hides_it_and_not_without_the_leap() -> None:
    seen = Plans(profile(FIELD)).see(own=me(statuses=()), now_ms=0, skills=(_skill(LEAP, 5),))
    assert kind(seen) is not ActionKind.CAST_GROUND
    without = Plans(profile(FIELD)).see(own=me(statuses=(HIDDEN,)), now_ms=0)
    assert kind(without) is not ActionKind.CAST_GROUND
