"""presets/builds.json and the setting ``build`` that reads it."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent.behavior.growth import BASIC
from ro_agent.config import builds
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.home import styles

PRESETS = Path(__file__).parents[3] / "presets"
JOBS = builds.read(PRESETS)
BY_ID = {job_id: job for job in JOBS for job_id in job.ids}
TRAITS = ("pow", "sta", "wis", "spl", "con", "crt")
FIRST, SECOND, REBORN, THIRD = range(1, 7), (7, 8, 9, 10, 11, 12, 14, 15, 16, 17, 18, 19, 20), 4012, 4056


def load(tmp_path: Path, build: str) -> LoadedProfile:
    file = tmp_path / "設定.yaml"
    file.write_text(f"plans:\n  我的:\n    build: {build}\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), tmp_path / "方案", file).load("我的")


def test_every_job_has_a_build() -> None:
    assert {0, *FIRST, *SECOND, REBORN, THIRD, 23, 24, 25} <= BY_ID.keys()
    assert len(BY_ID) == sum(len(job.ids) for job in JOBS)


@pytest.mark.parametrize("job", JOBS, ids=lambda job: job.name)
def test_a_build_only_goes_up(job: builds.Job) -> None:
    assert len({style.name for style in job.styles}) == len(job.styles)
    for style in job.styles:
        have: dict[object, int] = {}
        rows: list[tuple[object, int]] = [
            *style.build.stats,
            *((skill, level) for skill, level, _ in style.build.skills),
        ]
        for what, value in rows:
            assert value > have.get(what, 0), (style.name, what)
            have[what] = value
        assert {stat for stat, _ in style.build.stats} <= {*BASIC, *TRAITS}
        assert style.use and style.build.skills


def test_the_setting_picks_a_style(tmp_path: Path) -> None:
    assert not load(tmp_path, '""').builds
    auto = load(tmp_path, "自動").builds
    assert auto[11] == BY_ID[11].styles[0].build and auto.keys() == BY_ID.keys()
    other = BY_ID[11].styles[1]
    named = load(tmp_path, other.name).builds
    assert named[11] == other.build
    with pytest.raises(ConfigError, match="沒有「打醬油」這個流派"):
        load(tmp_path, "打醬油")


def test_a_recording_keeps_the_builds(tmp_path: Path) -> None:
    loaded = load(tmp_path, "自動")
    assert LoadedProfile.from_snapshot(loaded.to_snapshot()).builds == loaded.builds


def test_the_list_for_the_player_names_every_style() -> None:
    text = styles(JOBS)
    assert all(f"  {style.name}：" in text for job in JOBS for style in job.styles)


def test_an_acolyte_who_is_left_to_us_swings_the_mace(tmp_path: Path) -> None:
    """Alone the mace is three to five times as fast as the holy magic, Turn Undead does the rest, and what would hit us
    meanwhile hits the Safety Wall (124 §3)."""
    safety_wall, turn_undead = 12, 77
    for job_id in (4, 8, 4009, 4057, 4063, 4256):
        assert BY_ID[job_id].styles[0].name == "戰牧"
        if job_id == 4:
            continue
        rows = [row[:2] for row in BY_ID[job_id].styles[0].build.skills]
        assert (safety_wall, 10) in rows and (turn_undead, 7 if job_id == 8 else 10) in rows


def test_a_sura_learns_the_cheap_blow_first() -> None:
    """Dragon Combo at level 10: 1,000 % for 12 SP and no delay. At level 3 a Sura 130 needed 47 s for one ghost."""
    dragon_combo = 2326
    for job_id in (4070, 4077, 4262):
        [combo] = [style for style in BY_ID[job_id].styles if style.name == "連技"]
        third = [row[:2] for row in combo.build.skills if row[0] > 2000]
        assert third[0] == (dragon_combo, 10)
