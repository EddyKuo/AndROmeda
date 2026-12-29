"""What the maps are called."""

from __future__ import annotations

import pytest

from ro_agent.rules import map_names


@pytest.mark.parametrize(
    ("code", "text"),
    [
        ("prontera", "普隆德拉（prontera）"),
        ("pay_fild01", "斐揚森林（pay_fild01）"),
        # What the client gives has an ending now and then.
        ("pay_fild01.gat", "斐揚森林（pay_fild01.gat）"),
        # An instance has the number of its run before the name.
        ("0011@tower", "魔物終結塔（0011@tower）"),
        ("1@tower", "魔物終結塔（1@tower）"),
        ("nowhere", "沒有名稱的地圖（nowhere）"),
        ("", "未知的地圖"),
        (None, "未知的地圖"),
    ],
)
def test_a_map_has_its_name_before_its_code(code: str | None, text: str) -> None:
    assert map_names.told(code) == text


def test_the_cell_stands_beside_the_code_and_goes_with_it_where_there_is_little_room() -> None:
    text = f"導航到{map_names.told('prontera', (151, 29))}，再走 3 格（約 1 分鐘）"
    assert text == "導航到普隆德拉（prontera 151, 29），再走 3 格（約 1 分鐘）"
    assert map_names.in_short(text) == "導航到普隆德拉，再走 3 格（約 1 分鐘）"


@pytest.mark.parametrize(
    ("said", "text"),
    [
        ("走向 prt_fild08 的出口", "走向 普隆德拉原野（prt_fild08） 的出口"),
        # Beside its name it stands already, and what is no map stays.
        ("到普隆德拉（prontera 151, 29）", "到普隆德拉（prontera 151, 29）"),
        ("搭 kafra 的車，600 Zeny", "搭 kafra 的車，600 Zeny"),
    ],
)
def test_the_codes_in_the_words_of_somebody_else_get_their_names(said: str, text: str) -> None:
    assert map_names.spoken(said) == text
