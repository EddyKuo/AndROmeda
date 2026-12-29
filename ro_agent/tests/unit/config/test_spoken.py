"""Names for what the settings do not name: 「購買 1754 × 1000」 was read in a live run."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import replace
from typing import Any

import pytest
from settings_folders import PRESETS

from ro_agent.config.gear_goals import GearGoals
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import Resolved
from ro_agent.config.spoken import ITEMS, Spoken
from ro_agent.config.values import Ref
from ro_agent.rules.arrow_table import ARROWS
from ro_agent.sources.mock_town import demo_profile


class Tables:
    """Has a name for every item."""

    version = "1"
    asked = 0

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        self.asked += 1
        return [Resolved("resolved", int(ref), f"第 {ref} 樣") for ref in refs]


def test_an_arrow_that_no_setting_names_has_its_name() -> None:
    names = Spoken(Tables()).names("1")
    assert {("item", arrow) for arrow in ARROWS} <= set(names) and len(names) == len(ITEMS)
    assert names["item", 1754].name == "第 1754 樣"


def test_the_tables_are_asked_once_for_each_edition() -> None:
    tables = Tables()
    spoken = Spoken(tables)
    spoken.names("1")
    first = tables.asked
    spoken.names("1")
    assert tables.asked == first
    # The settings were looked up in another edition: a name less is better than a wrong one.
    assert spoken.names("2") == {}
    tables.version = "2"
    assert spoken.names("2") and tables.asked == 3 * first


def test_a_plan_brings_them_along(demo: object) -> None:
    profile = FileProfileLoader(PRESETS, None, demo).load("bow_ranged")  # type: ignore[arg-type]
    # As far as the tables of the tests go. No setting of this plan speaks of the stone arrow by its number.
    assert profile.names.label("item", 1770) == "鐵箭矢"


@pytest.mark.parametrize(
    ("name", "told"),
    [
        ("全自動＠弓箭單人練功＋轉職獵人4002：瑪哪樹枝1", "全自動｜弓箭單人練功｜轉職成獵人：瑪哪樹枝"),
        ("全自動＠弓箭單人練功＋轉職獵人12b：鐵礦石（買）", "全自動｜弓箭單人練功｜轉職成獵人：鐵礦石"),
        ("全自動＠弓箭單人練功7", "全自動｜弓箭單人練功"),
        (
            "全自動＠連技武僧單人練功・pay_fild02・穩穩存錢",
            "全自動｜連技武僧單人練功・斐揚森林（pay_fild02）・穩穩存錢",
        ),
        # Gear that we make, and gear that is hunted for and called after the place.
        ("全自動＠弓箭單人練功＋任務斧（自己打造）1b：鐵1", "全自動｜弓箭單人練功｜斧（自己打造）：鐵"),
        (
            "全自動＠弓箭單人練功＋任務小精靈弓（地下水道 1樓）1：小精靈弓1",
            "全自動｜弓箭單人練功｜小精靈弓（地下水道 1樓）",
        ),
    ],
)
def test_the_name_of_a_plan_is_told_in_words(name: str, told: str) -> None:
    quest: Any = object()
    gear = GearGoals({}, {"斧（自己打造）": quest, "小精靈弓（地下水道 1樓）": quest})
    assert replace(demo_profile(), job_quests={"獵人": quest}, gear_goals=gear).title_of(name) == told
