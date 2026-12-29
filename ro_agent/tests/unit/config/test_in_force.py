"""The rules in force are shown as they would be written: what is copied back does the same."""

from __future__ import annotations

import itertools
from pathlib import Path
from typing import Any

import pytest
from settings_folders import PRESETS

from ro_agent import home
from ro_agent.config import auto_use, book, in_force
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.listing import setting_rows
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile

JOBS = sorted(path.stem for path in (PRESETS / "jobs").glob("*.yaml"))


def load(folder: Path, text: str) -> LoadedProfile:
    file = folder / book.NAME
    file.write_text(f"character: {{ name: 小艾 }}\n{text}", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load(None)


def rules(profile: LoadedProfile) -> dict[str, Any]:
    config = profile.settings.config
    # The highest level that is learnt is what is cast anyway; cures are cast right after the buffs.
    silent = {"use_learned_max"}
    return {
        # The potions of speed have no rule in the lists until a line is written for them.
        "items": [r.model_dump(exclude={"mine"}) for r in config.recovery_items if not r.when_status_missing],
        "skills": [r.model_dump(exclude=silent) for r in (*config.buffs, *config.status_cure_skills)],
        "friends": [r.model_dump(exclude=silent) for r in config.party_skills],
        "sit": (config.sit_auto.hp_enter, config.sit_auto.hp_exit, config.sit_auto.sp_enter, config.sit_auto.sp_exit),
        "fly": (config.teleport_auto.hp_below, config.lock_map.max_hostiles),
    }


@pytest.mark.parametrize("job", JOBS)
def test_copied_back_it_does_the_same(tmp_path: Path, job: str) -> None:
    head = f"includes: [jobs/{job}.yaml]\n"
    first = load(tmp_path, head)
    shown = in_force.lines(first)
    copied = "".join(f"  - {line.text}\n" for line in shown)
    again = load(tmp_path, f"{head}auto_use_defaults: false\nauto_use:\n{copied}")
    assert rules(again) == rules(first), copied


def test_a_line_comes_back_as_it_was_written(tmp_path: Path) -> None:
    written = [
        '{ hp_below: 80%, use: "@食物" }',
        "{ hp_below: 75%, cast: 治癒術 }",
        "{ hp_below: 60%, keep_at_least: 3, use: [紅色藥水, 黃色藥水] }",
        "{ missing: 加速藥水, only_when_fighting: true, use: 加速藥水 }",
        "{ friend_hp_below: 65%, sp_above: 15%, cast: 治癒術 }",
        "{ hp_below: 40%, until: 90%, do: 坐下 }",
    ]
    text = "includes: [jobs/acolyte_support.yaml]\nauto_use:\n" + "".join(f"  - {line}\n" for line in written)
    shown = in_force.lines(load(tmp_path, text))
    own = [line for line in shown if line.source is not None and line.source.file == book.NAME]
    assert [line.text for line in own] == written
    assert {line.place for line in own} == {f"{book.NAME} 第 {n} 行" for n in range(4, 10)}
    assert any(line.place == "內建" and "白色藥水" in line.text for line in shown)


def test_the_check_and_the_console_show_them(tmp_path: Path) -> None:
    profile = load(tmp_path, "auto_use:\n  - { hp_below: 80%, use: 紅色藥水 }\n")
    assert f"- {{ hp_below: 80%, use: 紅色藥水 }}　# {book.NAME} 第 3 行" in in_force.report(profile)
    first = setting_rows(profile)[0]
    assert first.path[0] == "自動使用" and all(row.path for row in setting_rows(profile))
    shown = [row for row in setting_rows(profile) if row.path[0] == "自動使用"]
    assert any("用紅色藥水" in row.value and "use: 紅色藥水" in row.about and row.source is not None for row in shown)


def test_the_list_for_the_players_folder_is_up_to_date() -> None:
    made = in_force.render(PRESETS)
    told = "python -m ro_agent.config.in_force"
    assert (PRESETS / in_force.NAME).read_text(encoding="utf-8") == made, told
    assert "內建那一行就不用了" in made and "加速藥水" in made


def test_the_kinds_are_the_ones_that_can_be_switched_off(tmp_path: Path) -> None:
    assert {line.kind for line in in_force.lines(load(tmp_path, ""))} <= set(auto_use.KINDS)


def commented(text: str) -> str:
    """The example of the chapter that stands in the file as a comment."""
    rows = text[text.index("# auto_use:") :].splitlines()
    return "".join(row[2:] + "\n" for row in itertools.takewhile(lambda row: row.startswith("# "), rows))


def told(profile: LoadedProfile) -> list[str]:
    """But for the names that the few items of the demo do not have."""
    return [str(row) for row in profile.warnings if "待查" not in str(row)]


@pytest.mark.parametrize("job", ["swordman_melee", "bow_ranged", "mage_bolter", "acolyte_support"])
def test_the_example_in_a_template_works(tmp_path: Path, job: str) -> None:
    example = commented((PRESETS / "jobs" / f"{job}.yaml").read_text(encoding="utf-8"))
    profile = load(tmp_path, f"includes: [jobs/{job}.yaml]\n{example}")
    own = [line for line in in_force.lines(profile) if line.place != "內建"]
    assert len(own) == example.count("  - {") and not told(profile), told(profile)


def test_the_example_in_the_settings_works(tmp_path: Path) -> None:
    home.prepare(home.Home(tmp_path / "home"), PRESETS, renew=True)
    example = commented((tmp_path / "home" / home.SETTINGS).read_text(encoding="utf-8"))
    assert "never_use" in example and not told(load(tmp_path, example))
    assert (tmp_path / "home" / home.TEMPLATES / home.RULES).is_file()
