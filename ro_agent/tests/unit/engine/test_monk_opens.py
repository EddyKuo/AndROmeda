"""The combo monk of the shipped settings throws a spirit sphere before the monster is there."""

from __future__ import annotations

from pathlib import Path
from typing import Any

import pytest
from engine_fakes import Plans, me, monster
from fight_fakes import args, spell

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import ActionKind, SkillTarget

PRESETS = Path(__file__).parents[3] / "presets"
THROW, BLOW, HEAL = 267, None, 28
CHAMPION = 4016
SKILLS = {"彈指神通": THROW, "治癒術": HEAL}


@pytest.fixture(scope="module")
def combo() -> LoadedProfile:
    shipped = FileProfileLoader(PRESETS, None, JsonCatalog.demo()).load("monk_combo")
    ours = {("skill", name): Resolved("resolved", number, name) for name, number in SKILLS.items()}
    names = NameTable({**shipped.names.entries, **ours}, "test")
    return LoadedProfile(shipped.name, shipped.settings, names, shipped.sources)


def first(combo: LoadedProfile, cells: int, hp: int | None = None, **own: Any) -> int | None:
    """The skill that goes out against a monster ``cells`` away, None: another thing."""
    there = monster("10:1", (160 + cells, 185), attacking_us=True, hp=hp, max_hp=None if hp is None else 10_244)
    mine = {"hp": 950, "max_hp": 1_000, "sp": 500, "max_sp": 600, "spirits": 5, **own}
    who = me(job_id=CHAMPION, map="prt_fild08", cell=(160, 185), **mine)
    out = Plans(combo).see(own=who, units=(there,), skills=(spell(THROW, SkillTarget.ENEMY),))
    return args(out)["skill_id"] if out.intent is not None and out.intent.kind is ActionKind.CAST_UNIT else BLOW


def first_when_hurt(combo: LoadedProfile, sp: int) -> int | None:
    there = monster("10:1", (161, 185), attacking_us=True, hp=1_500, max_hp=10_244)
    who = me(job_id=CHAMPION, map="prt_fild08", cell=(160, 185), hp=550, max_hp=1_000, sp=sp, max_sp=600)
    out = Plans(combo).see(own=who, units=(there,), skills=(spell(HEAL),))
    return args(out)["skill_id"] if out.intent is not None and out.intent.kind is ActionKind.CAST_UNIT else BLOW


def test_it_is_thrown_at_what_is_still_coming(combo: LoadedProfile) -> None:
    """Seen live: ten seconds of blows for each desert wolf of the Sura quest, four of them in nine minutes and two
    deaths. With the sphere first, eleven kills in the first two minutes and none."""
    assert first(combo, 8) == THROW


def test_the_strong_one_beside_us_gets_it_too_and_the_weak_one_does_not(combo: LoadedProfile) -> None:
    assert first(combo, 1, hp=9_000) == THROW
    assert first(combo, 1, hp=1_500) is BLOW


@pytest.mark.parametrize("lacks", [{"spirits": 0}, {"sp": 150}])
def test_without_a_sphere_or_with_little_sp_it_is_kept(combo: LoadedProfile, lacks: dict[str, int]) -> None:
    assert first(combo, 8, **lacks) is BLOW


def test_the_sp_is_for_the_blows_and_not_for_the_healing(combo: LoadedProfile) -> None:
    """Seen live: 11 to 51 SP all through the hunt for the wolves, 40 for each heal. Of 27 openings two were used."""
    assert first_when_hurt(combo, 200) is BLOW
    assert first_when_hurt(combo, 500) == HEAL
