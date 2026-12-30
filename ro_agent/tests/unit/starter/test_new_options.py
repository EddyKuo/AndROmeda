"""An update brings options, and the settings of the player stay as they are: they are told once what is new (265
§5.38)."""

from __future__ import annotations

import json
from pathlib import Path

from test_home import Computer, computer
from test_starter import PROJECT

from ro_agent.config import new_options, reference
from ro_agent.home import default_settings

__all__ = ["computer"]
PRESETS = PROJECT / "presets"
# The menu is left at once.
LEAVE = ("0",)
MARK = "個可以寫的選項"


def test_a_new_player_is_told_of_nothing(computer: Computer) -> None:
    assert MARK not in computer.start(*LEAVE).text
    assert json.loads((computer.home.records / new_options.SEEN).read_text(encoding="utf-8"))
    assert MARK not in computer.start(*LEAVE).text


def test_nor_is_who_begins_with_the_settings_of_the_zip(computer: Computer) -> None:
    """The zip has 設定.yaml in it, and no records (tests/release)."""
    computer.home.settings.write_text(default_settings(), encoding="utf-8")
    assert MARK not in computer.start(*LEAVE).text
    assert (computer.home.records / new_options.SEEN).is_file()


def test_who_has_settings_from_before_is_told_once(computer: Computer) -> None:
    computer.home.work.mkdir(parents=True)
    computer.home.settings.write_text("route: 自動\n", encoding="utf-8")
    text = computer.start(*LEAVE).text
    assert MARK in text and reference.NAME in text and "範本" in text
    assert "物品（items） › 裝備（gear）" in text and "（least_attack）" in text
    assert "各流派的內容（styles）" in text, "a chapter that is new as a whole has only its own name"
    assert "maps" not in text and "（light_bag）" in text and "own_arrows" not in text
    assert computer.home.settings.read_text(encoding="utf-8") == "route: 自動\n"
    assert MARK not in computer.start(*LEAVE).text


def test_the_next_update_tells_only_of_its_own(tmp_path: Path) -> None:
    seen = [path for path in new_options.every() if path != "items.gear.least_attack"]
    (tmp_path / new_options.SEEN).write_text(json.dumps(seen), encoding="utf-8")
    first, chapter, *_ = new_options.tell(tmp_path, PRESETS, first_time=False).splitlines()
    assert "多了 1 個" in first and chapter.endswith("：武器至少多幾點（least_attack）")
    assert new_options.tell(tmp_path, PRESETS, first_time=False) == ""


def test_a_file_that_cannot_be_read_is_no_reason_to_stop(tmp_path: Path) -> None:
    (tmp_path / new_options.SEEN).write_text("{", encoding="utf-8")
    assert MARK in new_options.tell(tmp_path, PRESETS, first_time=False)
    assert new_options.tell(tmp_path / "new", tmp_path, first_time=False) == "", "without the list of before"


def test_the_list_of_before_stays_as_it_was() -> None:
    """It says what there was before anybody was told: an option that is added later must not get into it."""
    before = set(json.loads((PRESETS / new_options.BEFORE).read_text(encoding="utf-8")))
    assert len(before) == 664 and "items.gear.least_attack" not in before and "styles" not in before
    assert "town_service.return_weight_pct" in before


def test_what_is_told_of_is_explained() -> None:
    text = reference.render(PRESETS)
    names = {path.rpartition(".")[2] for path in new_options.every()}
    assert [name for name in sorted(names) if name not in text] == []
