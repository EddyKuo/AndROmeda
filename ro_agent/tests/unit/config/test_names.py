from __future__ import annotations

from collections.abc import Sequence
from pathlib import Path
from typing import Any

import pytest
from settings_folders import Folders

from ro_agent.config.catalog import JsonCatalog, NoCatalog
from ro_agent.config.loader import SHOT
from ro_agent.config.profile import NameTable, Resolved
from ro_agent.config.resolver import MAX_BATCH, CatalogChanged, look_up
from ro_agent.config.spoken import ITEMS
from ro_agent.config.values import Ref

SMALL: dict[str, Any] = {
    "version": "small",
    "domains": {
        "monster": {
            "complete": True,
            "rows": [
                [1002, "PORING", "波利", 0],
                [1725, "E_PORING", "波利", 0],
                [1063, "LUNATIC", "瘋兔", 0],
            ],
        },
        "item": {
            "complete": True,
            "rows": [
                [501, "Red_Potion", "紅色藥水", 0],
                [2301, "Cotton_Shirt", "棉襯衫", 0],
                [2302, "Cotton_Shirt_", "棉襯衫", 1],
            ],
        },
        "skill": {"complete": False, "rows": [[46, "AC_DOUBLE", "二連矢", 0]]},
    },
}


@pytest.fixture
def small() -> JsonCatalog:
    return JsonCatalog(SMALL)


def one(catalog: JsonCatalog, domain: str, ref: Ref) -> Resolved:
    table, _ = look_up(catalog, [(domain, ref)])
    return table[(domain, ref)]


@pytest.mark.parametrize(
    "ref", [501, "501", "紅色藥水", "Red_Potion", "red_potion", " 紅色 藥水 ", "紅色藥水 #501", "RED_POTION#501"]
)
def test_every_way_to_write_one_item(small: JsonCatalog, ref: Ref) -> None:
    entry = one(small, "item", ref)
    assert (entry.status, entry.id) == ("resolved", 501)


def test_slots_tell_two_items_apart(small: JsonCatalog) -> None:
    assert one(small, "item", "棉襯衫 [1]").id == 2302
    assert one(small, "item", "棉襯衫 [1] #2302").id == 2302
    assert one(small, "item", "棉襯衫 #2301").id == 2301
    assert one(small, "item", "棉襯衫 #2302").name == "棉襯衫 [1]"


def test_a_monsters_name_means_all_of_that_name(small: JsonCatalog) -> None:
    table, version = look_up(small, [("monster", "波利"), ("monster", "波利 #1725")])
    names = NameTable(table, version)
    assert names.ids("monster", "波利") == (1002, 1725) and names.label("monster", "波利") == "波利"
    assert [names.matches("monster", "波利", id_) for id_ in (1002, 1725, 1063, None)] == [True, True, False, None]
    assert names.narrowest("monster", ["波利", "1000..2000", "波利 #1725"], 1725) == 2
    assert names.narrowest("monster", ["1000..2000", "波利", "波利 #1725"], 1002) == 1
    assert names.narrowest("monster", ["波利"], 1063) is None


def test_an_ambiguous_name_lists_what_to_write_instead(small: JsonCatalog) -> None:
    entry = one(small, "item", "棉襯衫")
    assert entry.status == "ambiguous"
    assert entry.candidates == ('"棉襯衫 #2301"（Cotton_Shirt）', '"棉襯衫 [1] #2302"（Cotton_Shirt_）')


def test_a_number_that_is_something_else(small: JsonCatalog) -> None:
    assert one(small, "item", "紅色藥水 #2301").status == "mismatch"
    assert one(small, "item", "紅色藥水 #999").status == "not_found"


def test_a_partial_table_cannot_say_that_a_name_is_wrong(small: JsonCatalog) -> None:
    entry = one(small, "skill", "二連失")
    assert entry.status == "unsupported" and entry.candidates == ('"二連矢 #46"（AC_DOUBLE）',)
    assert one(small, "status", "加速術").status == "unsupported"


class Counting:
    def __init__(self, changes_after: int = 10**9) -> None:
        self.sizes: list[int] = []
        self.changes_after = changes_after

    @property
    def version(self) -> str:
        return "new" if len(self.sizes) >= self.changes_after else "old"

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        self.sizes.append(len(refs))
        return [Resolved("resolved", int(ref), str(ref)) for ref in refs]


def test_look_ups_go_in_batches_without_repeats() -> None:
    catalog = Counting()
    refs: list[tuple[str, Ref]] = [("item", n) for n in range(1, 301)]
    table, version = look_up(catalog, refs * 2)
    assert catalog.sizes == [MAX_BATCH, MAX_BATCH, 300 - 2 * MAX_BATCH]
    assert len(table) == 300 and version == "old"


def test_two_versions_are_never_mixed() -> None:
    refs: list[tuple[str, Ref]] = [("item", n) for n in range(1, 301)]
    catalog = Counting(changes_after=2)
    assert look_up(catalog, refs)[1] == "new"
    assert len(catalog.sizes) == 5

    class Restless(Counting):
        @property
        def version(self) -> str:
            return str(len(self.sizes))

    with pytest.raises(CatalogChanged):
        look_up(Restless(), refs)


# --- through the loader ---


def test_a_misspelt_name_is_refused_with_suggestions(folders: Folders) -> None:
    folders.write({"control/config.yaml": "attack_skills:\n  - skill: 箭雨風爆\n    level: 5\n"})
    (problem,) = folders.problems()
    assert str(problem.source) == "control/config.yaml:2" and problem.path == "config.attack_skills.0.skill"
    assert (
        "找不到技能「箭雨風爆」，你是不是指" in problem.message
        and '"箭雨風暴 #2233"（RA_ARROWSTORM）' in problem.message
    )


@pytest.mark.parametrize(
    ("files", "candidates"),
    [
        ({"control/config.yaml": "buffs: [{ skill: 手推車加速 }]\n"}, ["#387", "#2478"]),
        ({"control/items.yaml": "sell_whitelist: [棉襯衫]\n"}, ["#2301", "#2302"]),
    ],
)
def test_an_ambiguous_name_is_refused_with_the_candidates(
    folders: Folders, files: dict[str, str], candidates: list[str]
) -> None:
    folders.write(files)
    (problem,) = folders.problems()
    assert "有好幾個" in problem.message and all(c in problem.message for c in candidates)


@pytest.mark.parametrize(
    ("text", "part"),
    [
        ('ignore_list: ["@others"]\n', "priority_order"),
        ('priority_order: ["@other"]\n', "不認得"),
        ('ignore_list: ["6046..6001"]\n', "小於"),
        ('ignore_list: ["6001..x"]\n', "範圍"),
        ('ignore_list: ["波利 #1063"]\n', "編號和名稱不合"),
    ],
)
def test_names_that_are_not_names(folders: Folders, text: str, part: str) -> None:
    folders.write({"control/monsters.yaml": text})
    (problem,) = folders.problems()
    assert part in problem.message


def test_others_and_ranges_need_no_look_up(folders: Folders) -> None:
    folders.write({"control/monsters.yaml": 'priority_order: [瘋兔, "@others"]\nignore_list: ["6001..6046"]\n'})
    profile = folders.loader().load(None)
    ours = {*SHOT, *(("item", item_id) for item_id in ITEMS)}
    assert set(profile.names.entries) - ours == {("monster", "瘋兔")} and not profile.warnings


def test_without_a_catalog_names_wait_and_do_not_fail(folders: Folders) -> None:
    folders.write({"control/config.yaml": "attack_skills:\n  - skill: 箭雨風爆\n  - skill: 二連矢\n"})
    profile = folders.loader(NoCatalog()).load(None)
    (warning,) = profile.warnings
    assert warning.message.startswith("待查：2 個技能名稱")
    assert str(warning.source) == "control/config.yaml:2"
    assert profile.names.catalog_version == "none" and profile.names.id("skill", "二連矢") is None


def test_the_table_of_the_game_knows_every_name(tmp_path: Path) -> None:
    rows = (
        "# made by a tool",
        "version\t514147a91264",
        "item\t601\tWing_Of_Fly\t蒼蠅翅膀\tusable\t50\t0\t250",
        "item\t2302\tCotton_Shirt_\t棉襯衫\tequipment\t100\t1\t10",
        "mob\t1002\tPORING\t波利\t1\t3\t1\t1\t1\t0",
        "map\talb_ship\t艾爾貝塔 船舶內",
        "unit\t1\tELSE",
    )
    file = tmp_path / "agent_catalog.tsv"
    file.write_text("\n".join(rows), encoding="utf-8")
    table = JsonCatalog.of_the_game(file)
    assert (one(table, "item", "蒼蠅翅膀").id, one(table, "item", "棉襯衫 [1]").id) == (601, 2302)
    assert one(table, "monster", "波利").id == 1002 and one(table, "map", "alb_ship").status == "resolved"
    # A slip is a mistake here, and no name to be looked up later.
    wrong = one(table, "item", "蒼蠅翅榜")
    assert wrong.status == "not_found" and "蒼蠅翅膀 #601" in wrong.candidates[0]


def test_arrows_that_no_settings_name_are_called_by_their_names(folders: Folders) -> None:
    """Seen live: 「買1774」 and 「排在1754前面」. They are chosen by what they do with the bow."""
    rows = [[1754, "Crystal_Arrow", "水靈箭矢", 0], [1774, "Hunting_Arrow", "終極獵殺箭矢", 0]]
    catalog = JsonCatalog({"version": "arrows", "domains": {"item": {"complete": True, "rows": rows}}})
    folders.write({"control/config.yaml": "combat: {}\n"})
    names = folders.loader(catalog).load(None).names
    assert [names.label("item", id_) for id_ in (1754, 1774)] == ["水靈箭矢", "終極獵殺箭矢"]
