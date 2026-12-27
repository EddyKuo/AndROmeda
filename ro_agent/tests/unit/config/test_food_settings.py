"""``items.potions.eat_found`` and ``never_eat``, from what the player writes to what is eaten (265 §5.22)."""

from __future__ import annotations

from pathlib import Path

import pytest
from test_maps import load

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import food
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Epochs, Frame, Mode, SelfState

APPLE, STRAWBERRY = 512, 578


def is_food(profile: LoadedProfile, item: int) -> bool:
    self = SelfState(hp=300, max_hp=600, base_level=20, sp=50, max_sp=100, zeny=5_000, weight=0, max_weight=20_000)
    frame = Frame(index=1, now_ms=1_000, self=self, epochs=Epochs(1, 1, 1), observed_ms=1_000)
    return food.is_ours(Situation(PlanContext(frame, profile, (), Mode.ACTIVE, 0, {}), Memory(), (), None, True), item)


@pytest.mark.parametrize("plan", ["route: 自動", "home: payon", "route: pay_fild02"])
def test_the_plans_of_the_player_eat_what_they_find(tmp_path: Path, plan: str) -> None:
    profile = load(tmp_path, plan)
    assert profile.settings.items.potions.eat_found and is_food(profile, APPLE)


def test_who_writes_how_many_potions_to_buy_still_eats(tmp_path: Path) -> None:
    profile = load(tmp_path, "home: payon\n    items: { each: { 紅色藥水: { buy_to: 50 } } }")
    assert not profile.settings.items.potions.enabled and is_food(profile, APPLE)


@pytest.mark.parametrize(
    "items",
    [
        "potions: { eat_found: false }",
        "potions: { never_eat: [512] }",
        "each: { 512: sell }",
        "each: { 512: store }",
        "each: { 512: keep }",
        "each: { 512: skip }",
    ],
)
def test_the_word_of_the_player_goes_before_eating(tmp_path: Path, items: str) -> None:
    assert not is_food(load(tmp_path, f"route: 自動\n    items: {{ {items} }}"), APPLE)
