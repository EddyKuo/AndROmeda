"""Options that are no more, and those that stand for what used to be fixed in the program."""

from __future__ import annotations

from collections.abc import Callable
from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent.config import book, reference
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.telemetry.format import ProfileRecord

Load = Callable[[str], LoadedProfile]


@pytest.fixture
def load(tmp_path: Path) -> Load:
    file = tmp_path / book.NAME

    def loaded(text: str) -> LoadedProfile:
        file.write_text(text, encoding="utf-8")
        return FileProfileLoader(PRESETS, tmp_path / "own", JsonCatalog.demo(), None, file).load(None)

    return loaded


GONE = """mode: active
server_features: { preset: ro_server, boss_radar: true, tw_warper: true }
safety: { manual_takeover: pause, on_unknown_dialog: pause, on_unexpected_warp: pause, keep_going: false }
routing:
  weights: { portal_step_cost: 7 }
  avoid_maps: { prt_maze01: 10000 }
timeouts: { move_retry_sec: 1, move_unstuck_sec: 2 }
"""


def test_an_option_that_is_no_more_is_left_out_with_a_word(load: Load) -> None:
    found = load(GONE)
    told = {w.message.split("」")[0].removeprefix("「"): w for w in found.warnings if "已經沒有這個選項" in w.message}
    assert set(told) == {
        "server_features.preset",
        "server_features.boss_radar",
        "safety.manual_takeover",
        "safety.on_unknown_dialog",
        "safety.on_unexpected_warp",
        "routing",
        "move_retry_sec",
    }
    at = told["routing"].source
    assert at is not None and (at.file, at.line) == (book.NAME, 4)
    # What stands beside it holds.
    assert found.settings.config.server_features.tw_warper and not found.settings.config.safety.keep_going
    assert found.settings.timeouts.move_unstuck_sec == 2


def test_nothing_of_the_presets_is_one_of_them(load: Load) -> None:
    assert not [w for w in load("mode: active\n").warnings if "已經沒有這個選項" in w.message]


def test_so_is_a_file_of_the_control_folder(load: Load, tmp_path: Path) -> None:
    (tmp_path / "own/control").mkdir(parents=True)
    (tmp_path / "own/control/routing.yaml").write_text("avoid_maps: { prt_maze01: 1 }\n", encoding="utf-8")
    assert [w for w in load("mode: active\n").warnings if "routing.yaml" in w.message and "刪掉" in w.message]


def test_a_recording_of_before_can_be_played(load: Load) -> None:
    data = load("mode: active\n").to_snapshot()
    data["settings"]["routing"] = {"weights": {"portal_step_cost": 7}, "avoid_maps": {}}
    data["settings"]["timeouts"]["move_retry_sec"] = 0.4
    data["settings"]["config"]["safety"]["on_unexpected_warp"] = "pause"
    assert ProfileRecord.of(data, 1).load().settings == load("mode: active\n").settings.model_copy(
        update={"config": ProfileRecord.of(data, 1).load().settings.config}
    )


def test_the_old_words_stand_in_the_last_chapter_and_nowhere_else() -> None:
    before, _, last = reference.render(PRESETS).partition(" 舊寫法 ---")
    assert reference.OLD not in before.partition("# ====")[2].partition("# ====")[2]
    for name in ("max_zeny_spent", "min_zeny_reserve", "supplies", "sell_others", "skip_items"):
        assert f"{name}:" in last and f" {name}:" not in before
    assert all(row.startswith("#") for row in last.splitlines()[1:] if row)


def test_it_cannot_be_well_off_and_poor_at_once(load: Load) -> None:
    with pytest.raises(ConfigError, match="until_zeny 不能比 below_zeny"):
        load("mode: active\nwhen_poor: { below_zeny: 5000, until_zeny: 4000 }\n")
