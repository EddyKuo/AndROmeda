"""What is stored and what is sold, group by group (rules/keep_table.py, docs/1-guide/12-agent-leveling/12d)."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent import home
from ro_agent.rules.keep_table import ABOUT, GROUPS, SELL, STORE
from ro_agent.rules.worth_table import PAYS

PRESETS = Path(__file__).parents[3] / "presets"
# 黃金: three of them for a headgear.
GOLD = 969
GROUP_OF = {item: name for name, items in GROUPS.items() for item in items}


def test_every_group_is_either_stored_or_sold_and_says_why() -> None:
    assert sorted((*STORE, *SELL)) == sorted(GROUPS)
    assert set(ABOUT) == set(GROUPS)
    assert all(ABOUT.values())
    assert all(GROUPS.values())


def test_no_item_is_in_two_groups() -> None:
    assert len(GROUP_OF) == sum(map(len, GROUPS.values()))


def test_no_cards_and_no_senseless_amounts() -> None:
    # Cards are 4001 to 4999, and later ones from 27001.
    assert not [item for item in GROUP_OF if 4001 <= item <= 4999 or 27001 <= item <= 27999]
    assert all(0 <= most <= 30000 for items in GROUPS.values() for most in items.values())


@pytest.mark.parametrize(
    ("item", "group"),
    [
        (984, "精煉材料"),  # 神之金屬
        (985, "精煉材料"),  # 鋁
        (757, "精煉材料"),  # 鋁原石
        (994, "屬性石"),  # 火靈原石
        (1000, "製作材料"),  # 星星的角
        (7035, "製箭材料"),  # 火柴
        (714, "任務材料"),  # 華麗金屬
        (2404, "好裝備"),  # 長靴 [1]
        (2504, "好裝備"),  # 披肩 [1]
        (2607, "飾品"),  # 髮夾 [1]
        (2254, "頭飾"),  # 天使髮圈
        (603, "箱子"),  # 神秘箱子
        (607, "好補品"),  # 天地樹果實
    ],
)
def test_what_is_useful_is_stored(item: int, group: str) -> None:
    assert GROUP_OF[item] == group
    assert group in STORE


@pytest.mark.parametrize(
    ("item", "group"),
    [
        (512, "食物"),  # 蘋果
        (518, "食物"),  # 蜂蜜
        (507, "藥草"),  # 紅色藥草
        (510, "藥草"),  # 藍色藥草
        (501, "回復藥水"),  # 紅色藥水
        (730, "寶石"),  # 1克拉鑽石
        (691, "卷軸"),  # 火箭術等級5
        (7444, "高價雜物"),  # 老舊寶箱, 150,000 Zeny
        (914, "頭飾材料"),  # 毛
    ],
)
def test_what_is_useless_is_sold(item: int, group: str) -> None:
    assert GROUP_OF[item] == group
    assert group in SELL


def test_what_shops_pay_much_for_is_not_piled_up() -> None:
    """A full stock of one thing ties up no more than this. Seen before: 200 of a stone at 1,500 Zeny each."""
    for name in STORE:
        for item, most in GROUPS[name].items():
            assert item == GOLD or not most or most * PAYS.get(item, 0) <= 75_000, (name, item)
            assert most or PAYS.get(item, 0) <= 5_000, (name, item)


def test_the_settings_say_the_same_as_the_table() -> None:
    text = (PRESETS / "player.yaml").read_text(encoding="utf-8")
    for name, about in ABOUT.items():
        row = next(row for row in text.splitlines() if row.lstrip().startswith(f'"@{name}":'))
        assert row.split("# ")[1] == about
        assert row.split(":")[1].split()[0] == ("store" if name in STORE else "sell")


def test_plain_gear_of_the_shops_is_not_stored() -> None:
    # 棉襯衫, 冒險衣, 鋼鐵鎧甲, 戰士長靴, 斗篷, 鐵盾, 圓月刀: without slots, and a shop has them.
    assert not {2301, 2305, 2316, 2405, 2505, 2101, 1104} & GROUP_OF.keys()


def test_players_get_the_list_with_every_group(tmp_path: Path) -> None:
    folder = home.Home(tmp_path)
    home.prepare(folder, PRESETS, renew=True)
    text = (folder.templates / home.LOOT).read_text(encoding="utf-8")
    assert all(f"【@{name}】" in text for name in GROUPS)
    assert "神之金屬　550 z" in text
