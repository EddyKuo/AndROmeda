"""The shipped fight of the fire wizards: which spell comes when (presets/jobs/mage_fire.yaml)."""

from __future__ import annotations

import functools
from pathlib import Path
from typing import Any

import pytest
from engine_fakes import Plans, item, me, monster, skill
from fight_fakes import args

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import Hazard, SkillTarget

PRESETS = Path(__file__).parents[3] / "presets"
WALL, METEOR, VULCAN = 12, 83, 400
NAGA, PINGUICULA = 2047, 1995
HERE, NEAR = (160, 185), (163, 185)  # inside the area of the demo settings
SPELLS = (
    skill(WALL, SkillTarget.GROUND, cast_ms=170, sp_cost=40, level=7),
    skill(METEOR, SkillTarget.GROUND, cast_ms=2_000, sp_cost=64, level=10),
    skill(VULCAN, cast_ms=400, sp_cost=70),
)


@functools.cache
def fire() -> LoadedProfile:
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo()).load("mage_fire")


def cast(foe: int, *, sheltered: bool = False, sp: int = 500) -> int:
    near = monster(cell=NEAR, class_id=foe, attacking_us=True)
    walls = (Hazard("1", HERE, WALL, "self", False),) if sheltered else ()
    seen: dict[str, Any] = {"units": (near,), "skills": SPELLS, "own": me(cell=HERE, sp=sp), "bag": (item(717, 20),)}
    return int(args(Plans(fire()).see(hazards=walls, **seen))["skill_id"])


@pytest.mark.parametrize(
    ("foe", "more", "spell"),
    [
        # Seen live: a blow every 400 ms, and it walks as fast as we do.
        (NAGA, {}, WALL),
        # No Meteor Storm for one: 51 casts of 3.3 s gave 60 hits, Vulcan does nearly the same every second.
        (NAGA, {"sheltered": True}, VULCAN),
        # A gemstone is 475 Zeny: not for each of the many weak ones.
        (PINGUICULA, {}, VULCAN),
        # Vulcan's limit is low. It was 30 %, and with little SP slower spells had its turn.
        (PINGUICULA, {"sp": 150}, VULCAN),
    ],
)
def test_the_spell_for_the_moment(foe: int, more: dict[str, Any], spell: int) -> None:
    assert cast(foe, **more) == spell
