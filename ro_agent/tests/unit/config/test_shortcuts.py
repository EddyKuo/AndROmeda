"""What saves the player from writing much: a town by its name, items in one table, and what 設定.yaml begins with."""

from __future__ import annotations

import json
from pathlib import Path

import pytest
from settings_folders import PRESETS

from ro_agent.config import book
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import ItemsFile, Supply
from ro_agent.config.needs import permissions_for
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.towns import Towns
from ro_agent.rules.gear_styles import FIRST
from ro_agent.rules.gear_table import GEAR, LINES

PARTS = ("shield", "head", "body", "garment", "shoes")


class Desk:
    def __init__(self, root: Path) -> None:
        self.file, self.plans = root / book.NAME, root / "方案"

    def load(self, text: str, name: str | None = None) -> LoadedProfile:
        self.file.write_text(text, encoding="utf-8")
        return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), self.plans, self.file).load(name)

    def items(self, text: str, name: str | None = None) -> ItemsFile:
        return self.load(text, name).settings.items

    def wrong(self, text: str, name: str | None = None) -> str:
        with pytest.raises(ConfigError) as caught:
            self.load(text, name)
        return "\n".join(str(problem) for problem in caught.value.problems)


@pytest.fixture
def desk(tmp_path: Path) -> Desk:
    return Desk(tmp_path)


# --- what 設定.yaml begins with ----------------------------------------------------------------------


def test_a_plan_of_the_book_plays_without_an_end(desk: Desk) -> None:
    config = desk.load("character: { name: 小艾 }\n").settings.config
    assert config.mode == "active" and config.safety.on_death == "respawn"
    assert (config.town_service.return_weight_pct, config.town_service.resume_weight_pct) == (69, 60)
    assert (config.goal.max_minutes, config.goal.max_zeny_spent, config.goal.max_deaths) == (0, 0, 0)
    assert config.town_service.min_zeny_reserve == 0


def test_what_the_player_writes_goes_before_it(desk: Desk) -> None:
    text = "town_service: { return_weight_pct: 60 }\nplans:\n  甲:\n    mode: observe\n    goal: { max_minutes: 5 }\n"
    config = desk.load(text, "甲").settings.config
    assert config.mode == "observe" and config.goal.max_minutes == 5 and config.town_service.return_weight_pct == 60
    assert config.town_service.resume_weight_pct == 54, "the presets' own 60 would be no less than that"


def test_other_files_begin_as_before(desk: Desk) -> None:
    desk.plans.mkdir()
    (desk.plans / "舊.yaml").write_text("character: { name: 小艾 }\n", encoding="utf-8")
    config = desk.load("server: a:1\n", "舊").settings.config
    assert config.mode == "observe" and config.goal.max_minutes == 60 and config.safety.on_death == "pause"


# --- home ------------------------------------------------------------------------------------------


@pytest.mark.parametrize("name", ["payon", "PAYON", "山岳之都 斐揚", "斐揚"])
def test_a_town_fills_in_its_people(desk: Desk, name: str) -> None:
    profile = desk.load(f"character: {{ name: 小艾 }}\nhome: {name}\n")
    town = profile.settings.config.town_service
    assert town.enabled and town.save_map == "payon"
    # The dealer who has the most of what may be bought: every potion that is chosen by itself is among that.
    assert (town.storage_npc, town.shop_npc, town.repair_npc) == ("payon 181 104", "payon_in01 5 49", "payon 143 165")
    assert "payon 159 96" in town.more_shops
    assert town.auto_storage and town.auto_sell_whitelist and town.auto_repair
    at = profile.where("config", "town_service", "shop_npc")
    assert at is not None and (at.file, at.line) == (book.NAME, 2)


def test_a_town_leaves_what_the_player_wrote(desk: Desk) -> None:
    text = 'home: payon\ntown_service: { shop_npc: "payon 1 2", auto_storage: false }\nplans:\n  甲: { goal: {} }\n'
    text += '  乙: { home: "" }\n  丙: { home: izlude }\n'
    town = desk.load(text, "甲").settings.config.town_service
    assert (town.shop_npc, town.auto_storage, town.storage_npc) == ("payon 1 2", False, "payon 181 104")
    assert not desk.load(text, "乙").settings.config.town_service.enabled
    assert desk.load(text, "丙").settings.config.town_service.storage_npc == "izlude 128 148"


def test_an_unknown_town_is_told_with_the_known_ones(desk: Desk) -> None:
    wrong = desk.wrong("mode: active\nhome: payonn\n")
    assert f"{book.NAME} 第 2 行" in wrong and "payonn" in wrong and "斐揚（payon）" in wrong


def test_what_nobody_sells_there_is_told(desk: Desk) -> None:
    profile = desk.load("home: payon\nitems: { each: { 傑勒比結晶: { buy_to: 100 } } }\n")
    told = [str(w) for w in profile.warnings if "傑勒比結晶" in str(w) and "沒有賣" in str(w)]
    assert told and "第 2 行" in told[0]


def test_what_the_first_shop_has_not_is_bought_in_another(desk: Desk) -> None:
    each = '箭矢: { buy_to: 100 }, 紅色藥水: { buy_to: 10 }, "蒼蠅翅膀 #601": { buy_to: 10 }'
    profile = desk.load(f"home: prontera\nitems: {{ each: {{ {each} }} }}\n")
    town = profile.settings.config.town_service
    shops = Towns.read(PRESETS).known["prontera"].shops
    sold = [set(shops[place]) for place in (town.shop_npc, *town.more_shops)]
    assert {1750, 501, 601} <= sold[0] | sold[1]
    # The third one is for the syrup of who fights with magic; the potions of speed are in the first two.
    assert len(sold) == 3 and 11624 in sold[2] and {645, 656, 657} <= sold[0] | sold[1]
    assert not [w for w in profile.warnings if "沒有賣" in str(w)]


@pytest.mark.parametrize("word", ["store", "keep", "{ keep: 30 }"])
def test_what_the_player_says_of_a_potion_stays_while_the_others_are_chosen(desk: Desk, word: str) -> None:
    items = desk.load(f"home: prontera\nitems: {{ each: {{ 白色藥水: {word} }} }}\n").settings.items
    assert items.potions.enabled and "白色藥水" in items.supplies and not items.supplies["白色藥水"].buy_to
    assert "白色藥水" not in desk.load("home: prontera\n").settings.items.supplies, "a row of ours leaves the choice"


def test_magnifiers_add_a_shop_and_choose_none(desk: Desk) -> None:
    plain = "home: payon\nitems: { potions: { enabled: false } }\n"
    town = desk.load(plain).settings.config.town_service
    assert town.shop_npc == "payon 159 96" and "payon_in01 5 49" in town.more_shops
    assert town.goods["payon_in01 5 49"][611] == 40
    off = desk.load(plain.replace(" } }", " }, identify: { enabled: false } }")).settings
    assert off.config.town_service.shop_npc == "payon 159 96" and not off.items.identify.enabled
    assert not any(611 in goods for goods in off.config.town_service.goods.values())


def test_gear_shops_are_known_and_choose_none(desk: Desk) -> None:
    plain = desk.load("home: prontera\n").settings
    town, off = plain.config.town_service, "home: prontera\nitems: { gear: { enabled: false } }\n"
    assert plain.items.gear.enabled, "on for whoever writes a plan"
    assert "alberta_in 188 21" in town.far_armouries["alberta"], "two-handed axes"
    assert town.far_armouries["comodo"] == ["cmd_in01 128 165"], "instruments and whips"
    assert town.goods["alberta_in 188 21"][1360] == 55_000 and "prontera" not in town.far_armouries
    assert "prt_in 172 130" in town.gear_shops and town.goods["prt_in 172 130"][1207] == 2_400
    quiet = desk.load(off).settings.config.town_service
    assert not quiet.gear_shops and not quiet.far_armouries and "prt_in 172 130" not in quiet.goods
    assert (quiet.shop_npc, quiet.more_shops) == (town.shop_npc, town.more_shops), "supplies are bought as before"
    # Only what is found is put on: nothing is bought, so nobody has to know the shops.
    found = desk.load(off.replace("enabled: false", "zeny_pct: 0")).settings
    assert found.items.gear.enabled and not found.config.town_service.gear_shops


def test_the_gear_of_the_shops_is_what_the_towns_sell() -> None:
    made, towns = json.loads((PRESETS / "gear.json").read_text(encoding="utf-8")), Towns.read(PRESETS)
    assert towns.gear == {int(item) for item in made["items"]} <= GEAR.keys()
    for item, row in made["items"].items():
        places = [(town, place) for town, shops in row["shops"].items() for place in shops]
        prices = [towns.known[town].shops[place][int(item)] for town, place in places]
        assert places and min(prices) == row["price"] and row["level"] == GEAR[int(item)].level
    lines = {label: line for line, label in FIRST.items()}
    assert made["jobs"].keys() == lines.keys()
    for label, plan in made["jobs"].items():
        ids = [i for style in plan["weapons"].values() for i in style] + [i for p in PARTS for i in plan[p]]
        bit = LINES.index(lines[label])
        assert ids and all(GEAR[i].wearers >> bit & 1 for i in ids)
    dagger = made["jobs"]["盜賊"]["weapons"]["短劍"]
    assert [i for i in dagger if i in (1207, 1216, 1219)] == [1207, 1216, 1219], "by level"


def test_every_town_of_the_table_has_what_is_needed() -> None:
    towns = Towns.read(PRESETS)
    assert {"prontera", "payon", "izlude", "geffen", "alberta"} <= set(towns.known)
    for town in towns.known.values():
        assert town.storage and town.shops, town.map
        assert all(price > 0 for shop in town.shops.values() for price in shop.values())


# --- items.each --------------------------------------------------------------------------------------

EACH = """home: payon
items:
  each:
    箭矢: { min: 150, buy_to: 1500 }
    紅色藥水: { buy_to: 30, keep: 40, max_price: 60 }
    樹根: sell
    三葉幸運草: { do: sell, keep: 5 }
    空瓶: skip
    傑勒比結晶: store
    毛: keep
"""


def test_one_table_becomes_the_lists(desk: Desk) -> None:
    profile = desk.load(EACH)
    items = profile.settings.items
    # keep is as many as are bought, and the price that of the dealer and a fifth, rounded up.
    assert items.supplies["箭矢"] == Supply(min=150, keep=1500, buy_to=1500, max_price=2)
    assert items.supplies["紅色藥水"] == Supply(keep=40, buy_to=30, max_price=60)
    assert items.supplies["三葉幸運草"] == Supply(keep=5)
    assert "空瓶" in items.pickup.skip_items and items.supplies["毛"].excess == "keep"
    assert {"樹根", "三葉幸運草"} <= set(items.sell_whitelist)
    assert not {"傑勒比結晶", "毛"} & set(items.sell_whitelist)
    # The lists of before that say nothing about these stay.
    assert "昆蟲外殼" in items.sell_whitelist and "白色藥水" in items.supplies
    assert not items.each and not items.sell_others
    at = profile.where("items", "supplies", "箭矢", "min")
    assert at is not None and at.line == 4


OUR_LIST = {"傑勒比結晶", "毛", "三葉幸運草", "樹根", "昆蟲外殼"}


@pytest.mark.parametrize(
    ("each", "gone"),
    [
        ('"@頭飾材料": store', {"傑勒比結晶", "毛"}),
        ('"@頭飾材料": keep', {"傑勒比結晶", "毛"}),
        ('"@頭飾材料": sell', set()),
        ('"@others": keep', OUR_LIST),
        # What this word leaves to us is told in 265 §5.23.
        ('"@others": store', set()),
    ],
)
def test_our_own_list_does_not_go_before_the_word_for_a_group(desk: Desk, each: str, gone: set[str]) -> None:
    """All of it was sold, though the player had said that it is to be stored."""
    assert OUR_LIST & set(desk.items(f"items: {{ each: {{ {each} }} }}\n").sell_whitelist) == OUR_LIST - gone
    # The player's own word for one thing goes before both.
    own = desk.items(f"items: {{ each: {{ {each}, 毛: sell }} }}\n").sell_whitelist
    assert OUR_LIST & set(own) == (OUR_LIST - gone) | {"毛"}


def test_how_much_dearer_a_thing_may_be(desk: Desk) -> None:
    plans = "plans:\n  甲: { items: { max_price_pct: 500 } }\n"
    text = EACH.replace("items:\n", "items:\n  max_price_pct: 300\n") + plans
    assert desk.items(text).supplies["箭矢"].max_price == 3 and desk.items(text, "甲").supplies["箭矢"].max_price == 5
    assert desk.items(text).supplies["紅色藥水"].max_price == 60, "a number of its own"


def test_a_plan_changes_one_thing_of_an_item(desk: Desk) -> None:
    text = (
        EACH + "plans:\n  甲:\n    items: { each: { 箭矢: { buy_to: 2000 }, 三葉幸運草: store, Red_Potion: sell } }\n"
    )
    items = desk.items(text, "甲")
    assert items.supplies["箭矢"] == Supply(min=150, keep=2000, buy_to=2000, max_price=2)
    assert "三葉幸運草" not in items.sell_whitelist and items.supplies["三葉幸運草"].keep == 5
    assert "紅色藥水" in items.sell_whitelist


def test_only_sell_takes_the_supply_of_before_away(desk: Desk) -> None:
    items = desk.items("items: { each: { 白色藥水: sell } }\n")
    assert "白色藥水" not in items.supplies and "白色藥水" in items.sell_whitelist


def test_the_table_goes_before_the_lists_of_the_player(desk: Desk) -> None:
    text = "items:\n  sell_whitelist: [樹根, 毛]\n  supplies: { 箭矢: { min: 5, keep: 9 } }\n"
    profile = desk.load(text + "  each: { 樹根: store, 箭矢: { min: 7, buy_to: 8 } }\n")
    items = profile.settings.items
    assert items.sell_whitelist == ["毛"] and items.supplies["箭矢"] == Supply(min=7, keep=8, buy_to=8)
    told = [str(w) for w in profile.warnings if "each" in str(w)]
    assert any("樹根" in row and "第 2 行" in row for row in told), told
    assert any("箭矢" in row and "第 3 行" in row for row in told), told


@pytest.mark.parametrize(
    ("word", "sells", "excess"), [("sell", True, "store"), ("store", False, "store"), ("keep", False, "keep")]
)
def test_all_others(desk: Desk, word: str, sells: bool, excess: str) -> None:
    each = f'{{ "@equipment": store, "@others": {word} }}'
    profile = desk.load(f"home: payon\nitems:\n  sell_whitelist: []\n  each: {each}\n")
    items = profile.settings.items
    assert (items.sell_others, items.default_excess) == (sells, excess)
    # Of the groups some are sold in any case.
    assert "act.shop.sell" in {need.name for need in permissions_for(profile)}


@pytest.mark.parametrize("word", ["sell", "store", "keep"])
def test_gear_in_one_row(desk: Desk, word: str) -> None:
    items = desk.load(f'home: payon\nitems: {{ each: {{ "@equipment": {word}, "@others": store }} }}\n').settings.items
    assert (items.equipment, items.sell_others, items.default_excess) == (word, False, "store")


@pytest.mark.parametrize(
    ("row", "words"),
    [
        ("箭矢: { min: a }", "整數"),
        ("箭矢: { mim: 1 }", "min"),
        ("箭矢: sel", "sell"),
        ("箭矢: { min: 9, keep: 5 }", "會馬上回城"),
        ('"@others": skip', "@others"),
        ('"@others": { do: sell, keep: 5 }', "@others"),
        ('"@other": sell', "@others"),
        ('"@equipment": skip', "@equipment"),
        ("不存在的東西: { buy_to: 5, do: skip }", "skip"),
    ],
)
def test_a_mistake_in_the_table_is_told_at_its_line(desk: Desk, row: str, words: str) -> None:
    wrong = desk.wrong(f"items:\n  each:\n    樹根: sell\n    {row}\n")
    assert f"{book.NAME} 第 4 行" in wrong and words in wrong, wrong


# --- kill_steal --------------------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("top", "plan", "steals", "line"),
    [
        ("", "", False, None),
        ("kill_steal: true\n", "", True, 1),
        ("kill_steal: false\n", "", False, 1),
        ("", "    kill_steal: true\n", True, 3),
        ("kill_steal: true\n", "    kill_steal: false\n", False, 4),
        ("kill_steal: true\n", "    lock_map: { max_hostiles: 5 }\n", True, 1),
        ("lock_map: { respect_other_parties: false }\n", "", True, 1),
        ("lock_map: { respect_other_parties: false }\n", "    kill_steal: false\n", False, 4),
        ("kill_steal: true\nlock_map: { respect_other_parties: true }\n", "", True, 1),
    ],
)
def test_one_word_says_whether_the_monsters_of_others_are_fought(
    desk: Desk, top: str, plan: str, steals: bool, line: int | None
) -> None:
    profile = desk.load(f"{top}plans:\n  甲:\n{plan}    character: {{ name: 小艾 }}\n", "甲")

    assert profile.settings.config.lock_map.respect_other_parties is not steals
    at = profile.where("config", "lock_map", "respect_other_parties")
    assert at is not None and (at.file, at.line) == (book.NAME, line) if line else at is None or at.file != book.NAME


def test_it_holds_for_a_plan_in_a_file_of_its_own_and_with_a_route(desk: Desk) -> None:
    desk.plans.mkdir()
    (desk.plans / "舊.yaml").write_text("route: pay_fild02\ncharacter: { name: 小艾 }\n", encoding="utf-8")

    assert not desk.load("kill_steal: true\n", "舊").settings.config.lock_map.respect_other_parties


def test_it_is_either_yes_or_no(desk: Desk) -> None:
    wrong = desk.wrong("mode: active\nkill_steal: 搶\n")

    assert f"{book.NAME} 第 2 行" in wrong and "只能寫 true 或 false" in wrong, wrong


# --- off ---------------------------------------------------------------------------------------------


def test_a_rule_that_is_off_is_as_if_not_written(desk: Desk) -> None:
    text = (
        "attack_skills:\n  - { skill: 二連矢, off: true }\n  - { skill: 箭雨, level: 1 }\n"
        "recovery_items:\n  - { item: 白色藥水, hp_below: 40%, off: true }\n"
        "  - { item: 紅色藥水, hp_below: 50%, off: false }\n"
        "job_change: [{ to: 弓箭手, off: true }]\nbreak_schedule: [{ start: '23:30', end: '07:00', off: true }]\n"
    )
    profile = desk.load(text)
    config = profile.settings.config
    assert [rule.skill for rule in config.attack_skills] == ["箭雨"] and not config.job_change
    assert [rule.item for rule in config.recovery_items] == ["紅色藥水"] and not config.break_schedule
    # The place of the rule that is left is its own.
    at = profile.where("config", "recovery_items", 0, "hp_below")
    assert at is not None and at.line == 6


def test_an_item_may_ask_for_more_than_low_hp(desk: Desk) -> None:
    row = "recovery_items:\n  - { item: 白色藥水, hp_below: 40%, only_when_safe: true, sp_above: 10% }\n"
    rule = desk.load(row).settings.config.recovery_items[0]
    assert rule.only_when_safe and str(rule.sp_above) == "10%" and rule.cooldown_sec == 0.5
    assert "什麼時候用" in desk.wrong("recovery_items: [{ item: 白色藥水, only_when_safe: true }]\n")
    # What is about a target makes no sense for a potion.
    assert "不認得的欄位" in desk.wrong("recovery_items: [{ item: 白色藥水, hp_below: 9%, target_dead: true }]\n")
