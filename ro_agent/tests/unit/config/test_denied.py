"""``deny`` of 設定.yaml: functions that a plan can do without are off, the others keep it from starting."""

from __future__ import annotations

from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent.config import book
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.denied import not_granted
from ro_agent.config.gear_goals import GearGoals
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.needs import permissions_for
from ro_agent.config.validate import ValidationReport, validate_profile
from ro_agent.rules.permissions import LABELS

AUTO = "mode: active, route: 自動, build: 自動"


def report(folder: Path, text: str, name: str = "甲", **asked: bool) -> ValidationReport:
    (folder / book.NAME).write_text(text, encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, folder / book.NAME)
    return validate_profile(loader, name, **asked)


def needs(found: ValidationReport) -> set[str]:
    assert found.profile is not None, found.problems
    return {LABELS[need.name] for need in permissions_for(found.profile)}


# The examples of 265 §2.2 and 12f §3 are the first two.
@pytest.mark.parametrize(
    "words",
    [
        ["賣東西給 NPC"],
        ["分配素質點數", "分配技能點數"],
        ["建立角色", "分配素質點數"],
        ["修理裝備"],
        ["存入倉庫"],
        ["act.companion"],
    ],
)
@pytest.mark.parametrize("step", ["", "＠弓箭單人練功1"])
def test_a_plan_does_without_what_is_denied(tmp_path: Path, words: list[str], step: str) -> None:
    more = "character: { name: 小艾, create_if_missing: true }, companions: { pet: { auto_feed: true } }"
    text = f"plans:\n  甲: {{ {AUTO}, {more} }}\n"
    labels = {LABELS.get(word, word) for word in words}
    assert labels <= needs(report(tmp_path, text, f"甲{step}"))
    found = report(tmp_path, f"deny: {words}\n{text}", f"甲{step}")
    assert found.ok and not labels & needs(found)
    told = " ".join(str(problem) for problem in found.warnings)
    assert all(f"：deny 有「{label}」，所以不" in told for label in labels) and "設定.yaml 第 1 行" in told


@pytest.mark.parametrize("eden", ["false", "true", "{ enabled: true, gear: false }"])
def test_without_loot_the_list_of_gear_and_its_quests_are_not_there(tmp_path: Path, eden: str) -> None:
    """As if the plan itself had said that nothing goes by the list: what the player wants done there stays."""
    text = f"plans:\n  甲: {{ {AUTO}, eden_quests: {eden} }}\n"
    listed = report(tmp_path, text).profile
    assert listed is not None and listed.gear_goals.careers and listed.eden_quests
    denied = report(tmp_path, f"deny: [撿物品]\n{text}").profile
    off = report(tmp_path, text.replace(" }\n", ", items: { gear: { goals: false } } }\n")).profile
    assert denied is not None and off is not None and not denied.settings.items.gear.goals
    assert denied.gear_goals == off.gear_goals == GearGoals()
    assert denied.eden_quests == off.eden_quests and len(off.eden_quests) < len(listed.eden_quests)
    assert bool(off.eden_quests) is (eden != "false")
    # And what the game does not permit is the same.
    lacks = not_granted(listed, set(LABELS) - {"act.pickup"})
    assert (lacks.gear_goals, lacks.eden_quests) == (off.gear_goals, off.eden_quests)


def test_both_places_count(tmp_path: Path) -> None:
    text = f"deny: [賣東西給 NPC]\nplans:\n  甲: {{ {AUTO}, deny: [修理裝備] }}\n  乙: {{ {AUTO} }}\n"
    assert not needs(report(tmp_path, text)) & {"賣東西給 NPC", "修理裝備"}
    other = needs(report(tmp_path, text, "乙"))
    assert "修理裝備" in other and "賣東西給 NPC" not in other


def test_what_a_plan_cannot_do_without_is_told_before_the_game_opens(tmp_path: Path) -> None:
    text = f"plans:\n  甲:\n    {{ {AUTO} }}\n".replace("{ mode", "{ deny: [賣東西給 NPC, 攻擊], mode")
    found = report(tmp_path, text)
    assert not found.ok and len(found.problems) == 1
    assert "第 3 行" in str(found.problems[0]) and "deny 有「攻擊」，可是這個方案要用到" in str(found.problems[0])
    # To look on needs none of it.
    assert report(tmp_path, text, observe=True).ok
    assert report(tmp_path, text.replace("mode: active", "mode: observe")).ok


@pytest.mark.parametrize("word", ["撿東西", "讀取技能"])
def test_a_word_that_cannot_be_denied_is_found_by_the_check(tmp_path: Path, word: str) -> None:
    found = report(tmp_path, f"plans:\n  甲: {{ {AUTO}, deny: [賣東西給 NPC, {word}] }}\n")
    assert not found.ok and word in str(found.problems[0]) and "第 2 行" in str(found.problems[0])


def test_the_name_of_a_plan_has_no_mark_of_a_step(tmp_path: Path) -> None:
    found = report(tmp_path, f"plans:\n  甲＠乙: {{ {AUTO} }}\n", "甲＠乙")
    assert not found.ok and "方案名稱不能有" in str(found.problems[0])
