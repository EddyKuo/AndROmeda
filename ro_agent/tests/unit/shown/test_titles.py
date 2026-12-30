"""Every key of the settings has a short Chinese name, and the console shows it with the key."""

from __future__ import annotations

import pytest
from pydantic import BaseModel
from speech import CJK, faults

from ro_agent.config import models, titles
from ro_agent.config.models import Settings

KINDS = {name: kind for name, kind in vars(models).items() if isinstance(kind, type) and issubclass(kind, BaseModel)}


def test_every_key_has_a_name_and_no_name_is_left_over() -> None:
    keys = {key for kind in KINDS.values() for key in kind.model_fields}
    named = titles._titles()
    assert not (keys - {name.rpartition(".")[2] for name in named}), "titles.py needs a name for these"
    own = {f"{kind}.{key}" for kind in KINDS for key in KINDS[kind].model_fields}
    assert not {name for name in named if name not in keys | own}, "no setting is called so any more"


def test_a_name_is_chinese_and_short() -> None:
    for key, title in titles._titles().items():
        assert CJK.search(title), key
        assert len(title) <= 14, key
        assert not faults(title), key


def test_a_way_to_a_value_is_told_in_words() -> None:
    assert titles.path_text(Settings, ("config", "town_service", "return_weight_pct")) == (
        "回城整補（town_service） › 回城的負重（return_weight_pct）"
    )
    # A name of the player's own stays what it is, and a rule of a list has its place.
    assert titles.path_text(Settings, ("config", "items", "supplies", "箭矢", "min")).endswith(
        "箭矢 › 少於幾個就補（min）"
    )
    assert "第 2 條" in titles.path_text(Settings, ("config", "attack_skills", 1, "skill"))


@pytest.mark.parametrize(
    ("value", "about", "told"),
    [
        ("true", "true＝自動買。", "true（開）"),
        ("false", "", "false（關）"),
        ("active", "observe＝只預覽不操作，active＝正式操作。", "active（正式操作）"),
        ("pay_dun02", "", "pay_dun02（斐揚洞穴 3樓）"),
        # Nothing is said of it, or it is no word of the settings.
        ("active", "", "active"),
        ("白色藥水", "x＝y", "白色藥水"),
        ("66", "", "66"),
    ],
)
def test_a_value_is_told_with_what_it_means(value: str, about: str, told: str) -> None:
    assert titles.meaning(value, about) == told


def test_a_row_of_gear_has_names_of_its_own() -> None:
    """``level`` is that of a skill elsewhere, and ``until`` how far a quest is done."""
    names = [titles.title(key, "GearRow") for key in ("level", "until", "item")]
    assert names == ["幾級起要", "用到幾級", "哪一件"]
