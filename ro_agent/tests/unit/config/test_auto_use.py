"""``auto_use``: "when this, use that", one line each, written out into the lists that the program goes by."""

from __future__ import annotations

from pathlib import Path
from typing import Any

import pytest
from settings_folders import PRESETS

from ro_agent.config import auto_use, book
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import ACTIONS, AutoUse, ConfigFile
from ro_agent.config.profile import ConfigError, LoadedProfile

HEAD = "character: { name: 小艾 }\nincludes: [jobs/acolyte_support.yaml]\n"
# What the few names of the practice catalogue do not have.
MORE = {
    "item": [[517, "Meat", "肉", 0], [512, "Apple", "蘋果", 0], [533, "Grape_Juice", "葡萄汁", 0]],
    "status": [],
}


def _catalog() -> JsonCatalog:
    import json

    from ro_agent.config import catalog

    data: dict[str, Any] = json.loads((Path(catalog.__file__).parent / "demo_catalog.json").read_text(encoding="utf-8"))
    for domain, rows in MORE.items():
        known = {row[0] for row in data["domains"][domain]["rows"]}
        data["domains"][domain]["rows"] += [row for row in rows if row[0] not in known]
    return JsonCatalog(data)


class Desk:
    def __init__(self, root: Path) -> None:
        self.file = root / book.NAME

    def load(self, rules: str = "", more: str = "", head: str = HEAD) -> LoadedProfile:
        """``rules``: the lines of auto_use."""
        lines = "".join(f"  - {line.strip()}\n" for line in rules.strip().splitlines())
        self.file.write_text(head + more + (f"auto_use:\n{lines}" if lines else ""), encoding="utf-8")
        return FileProfileLoader(PRESETS, None, _catalog(), None, self.file).load(None)

    def config(self, rules: str = "", more: str = "") -> ConfigFile:
        return self.load(rules, more).settings.config

    def wrong(self, rules: str, more: str = "") -> str:
        with pytest.raises(ConfigError) as caught:
            self.load(rules, more)
        return "\n".join(str(problem) for problem in caught.value.problems)


@pytest.fixture
def desk(tmp_path: Path) -> Desk:
    return Desk(tmp_path)


def test_a_line_for_an_item_goes_first_and_takes_the_place_of_the_one_for_the_same_thing(desk: Desk) -> None:
    before = desk.config().recovery_items
    after = desk.config("{ hp_below: 40%, use: 紅色藥水, keep_at_least: 3 }").recovery_items
    assert [str(rule.hp_below) for rule in after if rule.item == "紅色藥水"] == ["40%"]
    assert after[0].item == "紅色藥水" and after[0].keep_at_least == 3
    assert [rule for rule in after if rule.item != "紅色藥水"] == [rule for rule in before if rule.item != "紅色藥水"]


def test_several_things_in_one_line(desk: Desk) -> None:
    profile = desk.load("{ hp_below: 80%, use: [肉, 蘋果, 紅色藥水], cooldown_sec: 1 }")
    rules = profile.settings.config.recovery_items[:3]
    assert [(rule.item, rule.or_else, rule.cooldown_sec) for rule in rules] == [
        ("肉", False, 1),
        ("蘋果", True, 1),
        ("紅色藥水", True, 1),
    ]
    at = profile.where("config", "recovery_items", 1)
    assert at is not None and (at.file, at.line) == (book.NAME, 4), "every one leads to the line it comes from"


def test_the_same_thing_for_something_else_stays(desk: Desk) -> None:
    rules = desk.config("{ sp_below: 30%, use: 白色藥水 }").recovery_items
    assert [bool(rule.hp_below) for rule in rules if rule.item == "白色藥水"] == [False, True]


def test_a_status_with_an_item(desk: Desk) -> None:
    rules = desk.config("{ status: 中毒, use: 綠色藥水 }").recovery_items
    cures = [rule.when_status_active for rule in rules if rule.item == "綠色藥水"]
    assert cures == [["中毒"], ["沉默", "黑暗"]], "the others are cured as before"


def test_a_missing_status_with_a_skill(desk: Desk) -> None:
    before = desk.config().buffs
    after = desk.config("{ missing: 加速術, cast: 加速術, level: 3 }").buffs
    assert (after[0].skill, after[0].level, after[0].when_status_missing) == ("加速術", 3, ["加速術"])
    assert after[1:] == [rule for rule in before if rule.skill != "加速術"]


def test_an_item_for_a_status_by_the_name_of_what_gives_it(desk: Desk) -> None:
    profile = desk.load("{ missing: 覺醒藥水, use: '覺醒藥水 #656', only_when_fighting: true }")
    rule = profile.settings.config.recovery_items[0]
    assert rule.only_when_fighting and profile.names.ids("status", "覺醒藥水") == (38, 39, 40)
    assert profile.settings.items.boosts.speed == ["覺醒藥水 #656"], "and that is what is bought"


def test_a_name_that_several_items_have_means_all_of_them(desk: Desk) -> None:
    """The one of the shop and the one from an event are both called so. Elsewhere the number has to be written."""
    items = [rule.item for rule in desk.config("{ hp_below: 50%, use: 覺醒藥水 }").recovery_items[:2]]
    assert items == [656, 22544]


def test_the_word_for_all_potions_of_speed(desk: Desk) -> None:
    profile = desk.load("{ missing: 加速藥水, use: 加速藥水 }")
    assert [rule.item for rule in profile.settings.config.recovery_items[:3]] == [657, 656, 645]
    assert profile.names.ids("status", "加速藥水") == (37, 38, 39, 40)


def test_a_group_is_what_heals_that(desk: Desk) -> None:
    hp = [rule.item for rule in desk.config('{ hp_below: 80%, use: "@食物" }').recovery_items if rule.or_else]
    sp = [rule.item for rule in desk.config('{ sp_below: 50%, use: "@食物" }').recovery_items if rule.or_else]
    assert 517 in hp and 533 not in hp and 533 in sp and 517 not in sp


def test_friends(desk: Desk) -> None:
    config = desk.config("{ friend_hp_below: 70%, cast: 治癒術, sp_above: 10% }")
    first = config.party_skills[0]
    assert (first.skill, str(first.target_hp_below), str(first.sp_above)) == ("治癒術", "70%", "10%")
    assert sum(rule.skill == "治癒術" for rule in config.party_skills) == 1


def test_healing_above_a_potion_is_tried_first(desk: Desk) -> None:
    rules = "{ hp_below: 60%, use: 紅色藥水 }\n{ hp_below: 60%, cast: 治癒術 }\n{ hp_below: 60%, use: 黃色藥水 }"
    items = {rule.item: rule.after_skills for rule in desk.config(rules).recovery_items}
    assert (items["紅色藥水"], items["黃色藥水"], items["白色藥水"]) == (0, 1, 0)


def test_flying_and_sitting(desk: Desk) -> None:
    config = desk.config(
        "{ hp_below: 30%, do: 瞬移 }\n{ min_aggressives: 3, do: 瞬移 }\n{ hp_below: 50%, until: 95%, do: 坐下 }"
    )
    assert str(config.teleport_auto.hp_below) == "30%" and config.lock_map.max_hostiles == 2
    sit = config.sit_auto
    assert (str(sit.hp_enter), str(sit.hp_exit), sit.always, str(sit.sp_enter)) == ("50%", "95%", ["hp"], "20%")


def test_rest_until_more_than_the_start(desk: Desk) -> None:
    assert str(desk.config("{ hp_below: 50%, do: 坐下 }").sit_auto.hp_exit) == "85%"
    assert str(desk.config("{ sp_below: 70%, do: 坐下 }").sit_auto.sp_exit) == "100%"


def test_what_the_program_brings_can_be_switched_off_one_by_one(desk: Desk) -> None:
    config = desk.config("{ never_use: [白色藥水, 657] }\n{ never_cast: 加速術 }\n{ never_do: 坐下 }")
    assert all(rule.item != "白色藥水" for rule in config.recovery_items)
    assert all(rule.skill != "加速術" for rule in config.buffs) and not config.sit_auto.enabled
    assert config.teleport_auto.enabled
    profile = desk.load("{ never_use: 657 }")
    assert profile.settings.items.boosts.speed == ["覺醒藥水 #656", "集中藥水 #645"]


def test_food_that_is_found_is_left_alone_too(desk: Desk) -> None:
    """It is eaten without a rule (265 §5.25), so the word for it goes where that is asked."""
    potions = desk.load("{ never_use: 512 }").settings.items.potions
    assert potions.never_eat == [512] and potions.eat_found
    assert not desk.load("", "auto_use_defaults: false\n").settings.items.potions.eat_found


def test_a_line_that_takes_nothing_out_is_told(desk: Desk) -> None:
    assert "沒有作用" in "\n".join(map(str, desk.load("{ never_use: '蒼蠅翅膀 #601' }").warnings))


def test_only_what_the_player_wrote(desk: Desk) -> None:
    profile = desk.load("{ hp_below: 50%, use: 紅色藥水 }", "auto_use_defaults: false\n")
    config, boosts = profile.settings.config, profile.settings.items.boosts
    assert [rule.item for rule in config.recovery_items] == ["紅色藥水"]
    assert not config.buffs and not config.status_cure_skills and not config.party_skills
    assert not config.sit_auto.enabled and not config.teleport_auto.enabled and not config.lock_map.max_hostiles
    assert boosts.speed == [] and boosts.syrups == 0
    assert config.attack_skills == desk.config().attack_skills
    alone = desk.config("{ hp_below: 25%, do: 瞬移 }", "auto_use_defaults: false\n").teleport_auto
    assert alone.enabled and not alone.on_deadly_blow and alone.min_threat_weight is None


def test_some_kinds_of_what_the_program_brings(desk: Desk) -> None:
    config, usual = desk.config("", "auto_use_defaults: [道具, 坐下]\n"), desk.config()
    assert config.recovery_items == usual.recovery_items and config.sit_auto == usual.sit_auto
    assert not config.buffs and not config.teleport_auto.enabled


def test_the_players_own_lists_stay(desk: Desk) -> None:
    more = "recovery_items: [{ item: 紅色藥水, hp_below: 30% }]\nauto_use_defaults: false\n"
    items = desk.config("{ hp_below: 50%, use: 紅色藥水 }", more).recovery_items
    assert [str(rule.hp_below) for rule in items] == ["50%", "30%"]


def test_a_line_that_is_off_does_nothing(desk: Desk) -> None:
    usual = desk.config()
    assert desk.config("{ hp_below: 40%, use: 紅色藥水, off: true }") == usual
    assert not hasattr(usual, "auto_use") or usual.auto_use == []


@pytest.mark.parametrize(
    ("line", "told"),
    [
        ("{ hp_below: 40% }", "少了要做什麼"),
        ("{ hp_below: 40%, use: 肉, cast: 治癒術 }", "只能寫一種動作"),
        ("{ use: 肉 }", "沒有寫什麼時候用"),
        ("{ cast: 加速術 }", "cooldown_sec（隔幾秒放一次）"),
        ("{ hp_below: 40%, cast: 加速術 }", "「加速術」不會補 HP 或 SP"),
        ("{ hp_below: 40%, use: 肉, level: 3 }", "level 不能和 use 一起寫"),
        ("{ hp_below: 40%, use: 肉, monsters: [波利] }", "monsters 不能和 use 一起寫"),
        ("{ hp_below: 40%, wenn: 3, use: 肉 }", "可以寫的有：off、hp_below"),
        ("{ hp_belw: 40%, use: 肉 }", "你是不是指「hp_below」"),
        ("{ hp_below: 40%, do: 跑 }", "只能寫 瞬移、坐下"),
        ("{ missing: 中毒, do: 坐下 }", "只能配 hp_below、sp_below、until"),
        ("{ never_use: 肉, hp_below: 3% }", "不能再寫條件：hp_below"),
        ('{ hp_below: 40%, use: "@頭飾" }', '可以寫的分類有 "@食物"'),
        ('{ missing: 加速術, use: "@食物" }', "要配 hp_below 或 sp_below"),
        ("{ hp_below: 40, do: 坐下 }", "要用 until"),
    ],
)
def test_mistakes_are_told_with_their_line(desk: Desk, line: str, told: str) -> None:
    text = desk.wrong(line)
    assert told in text and f"{book.NAME} 第 4 行" in text, text


def test_a_wrong_word_for_the_defaults(desk: Desk) -> None:
    assert "[道具、技能、坐下、瞬移]" in desk.wrong("", "auto_use_defaults: 藥水\n")
    assert "[道具、技能、坐下、瞬移]" in desk.wrong("", "auto_use_defaults: [藥水]\n")


def test_every_word_is_in_the_module() -> None:
    assert set(auto_use.CALLED) | set(ACTIONS) <= set(AutoUse.model_fields)
