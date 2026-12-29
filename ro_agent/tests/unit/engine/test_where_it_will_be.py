"""A skill on the ground goes off where it was aimed, and the monster has walked on while it was cast."""

from __future__ import annotations

from typing import Any

import pytest
from engine_fakes import LUNATIC, Plans, item, me, monster, profile
from fight_fakes import args, kind, spell

from ro_agent.engine.types import ActionKind, Cell, Decision, SkillTarget, Unit
from ro_agent.rules.geometry import square_distance, towards

HEAVENS_DRIVE, CAST_MS, SPLASH = 91, 1_600, 2
ME = (100, 100)


def _cast_at(*units: Unit, cast_ms: int | None = CAST_MS, monsters: dict[str, Any] | None = None) -> Decision:
    combat = {"basic_attack_fallback": False, "preferred_distance": 7, "max_distance": 9}
    plan = profile({"combat": combat, "attack_skills": [{"skill": HEAVENS_DRIVE}]}, monsters=monsters or {})
    skill = spell(HEAVENS_DRIVE, SkillTarget.GROUND, sp_cost=1, splash_cells=SPLASH, cast_ms=cast_ms)
    return Plans(plan).see(
        own=me(cell=ME, job_id=9, max_sp=500, sp=500), units=units, skills=(skill,), bag=(item(601),)
    )


def _cell(out: Decision) -> Cell:
    return args(out)["x"], args(out)["y"]


# Milliseconds for a cell: a quick one, most, a golem, a slow one.
@pytest.mark.parametrize("pace", [150, 200, 300, 400])
@pytest.mark.parametrize(("stands", "heading"), [((105, 100), (101, 100)), ((106, 104), (101, 101))])
def test_who_comes_after_us_is_hit_when_the_cast_is_through(stands: Cell, heading: Cell, pace: int) -> None:
    """Seen live: a wizard stepped back five cells, the golem walked four of them in the 1.6 seconds of Heaven's Drive,
    and that hits two around. Six casts in a row went into the ground behind it."""
    aimed = _cell(_cast_at(monster("10:1", stands, heading=heading, attacking_us=True)))

    assert square_distance(aimed, towards(stands, heading, CAST_MS // pace)) <= SPLASH


@pytest.mark.parametrize(
    ("heading", "cast_ms"), [(None, CAST_MS), ((101, 100), 0), ((101, 100), None)], ids=["stands", "at once", "unknown"]
)
def test_otherwise_it_is_aimed_at_where_the_monster_is(heading: Cell | None, cast_ms: int | None) -> None:
    assert _cell(_cast_at(monster("10:1", (105, 100), heading=heading), cast_ms=cast_ms)) == (105, 100)


@pytest.mark.parametrize(("bystander", "spoiled"), [(None, False), ((101, 101), True), ((105, 104), False)])
def test_whom_we_must_leave_alone_is_looked_for_where_the_skill_goes_off(bystander: Cell | None, spoiled: bool) -> None:
    others = () if bystander is None else (monster("11:1", bystander, class_id=LUNATIC),)
    rules = {"rules": {"瘋兔": {"policy": "ignore"}}}

    out = _cast_at(monster("10:1", (105, 100), heading=(101, 100)), *others, monsters=rules)

    assert (kind(out) is not ActionKind.CAST_GROUND) is spoiled, out.reason
