"""The numbers that came out of the program into the settings in the second round (265 §5.24): without a word of the
player everything is as it was, and another number does something."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from pydantic import BaseModel, ValidationError
from test_carry import SHOP, me, measured, on_ground, profile, situation

from ro_agent.behavior import company, loot, one_blow
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.town import catalysts, outfitting, potions
from ro_agent.config import models
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile
from ro_agent.sources.mock_town import JELLOPY, demo_profile, new_item

PRESETS = Path(__file__).parents[3] / "presets"
ARROWS, WIND_ARROWS, WINGS = 1750, 1755, 601

# What each of them was in the program.
BEFORE: dict[type[BaseModel], dict[str, Any]] = {
    models.AutoPotions: {
        "first_trip_hp_times": 12,
        "carry_hp_times": [6, 60],
        "spare_hp_times": 2.5,
        "room_pct": [50, 25],
        "saving_zeny": 10000,
        "cheap_first_above_pct": 35,
        "eat_below_pct": 88,
        "eat_sp_below_pct": [50, 30],
        "food_weight_pct": 10,
        "food_counts_pct": 50,
        "small_change_zeny": 500,
        "worth_hp_pct": 50,
    },
    models.CardCare: {"wait_levels": 10},
    models.Cart: {"shop_hp_times": 6},
    models.Combat: {
        "ammo_least": 30,
        "steal_tries": 3,
        "sp_saving_times": 1.5,
        "sp_wait_sec": 10,
        "sp_drink_at_most_pct": 35,
    },
    models.Craft: {"brew_per_trip": 200, "brew_least_gain_zeny": 30, "brew_tools": [100, 300]},
    models.CraftArrows: {"below": 100, "keep_ahead": 3000, "levels_ahead": 25, "least_gain_zeny": 30},
    models.EdenQuests: {"again_after_levels": 3, "worth_pct": 2},
    models.ExpQuests: {"hard_blow_pct": 50, "again_after_levels": 3},
    models.FarArrows: {"enabled": True, "below": 500, "buy": [1000, 6000], "money_part": 3},
    models.GearCare: {
        "least_attack": 10,
        "least_defence": 4,
        "other_town_pct": 150,
        "other_town_attack": 30,
        "rich_times": 3,
        "rich_pct": 120,
        "rich_attack": 20,
        "fetch_weapon_attack": 40,
        "strong_weapon_times": 2,
        "saving_pays_back_times": 4,
        "saving_listed_pct": 20,
        "saving_bare_pct": 3,
        "trial_pct": 130,
        "trial_points": 20,
        "stopgap_pct": 25,
        "keep_stronger_pct": 150,
        "novice_weapon_pct": 5,
        "goal_max_deaths": 3,
        "goal_again_levels": 5,
        "goal_again_min": 60,
        "goal_long_hours": 4,
        "goal_quicker_times": 2,
    },
    models.ItemsFile: {
        "clear_storage_zeny": 1000,
        "clear_storage_kinds": 10,
        "leftover_pct": 10,
        "ammo_from_storage": 500,
        "quiver_below": 100,
    },
    models.JobQuests: {
        "boss_ready_pct": 65,
        "boss_zeny_pct": 70,
        "boss_syrups": 15,
        "boss_keep_wings": 25,
        "boss_hostiles": 6,
        "boss_crowd": 8,
        "boss_lost_hp_times": 2.5,
        "boss_wings_zeny": 35000,
        "search_wings": 60,
        "way_wings": 60,
        "wild_wings": 40,
        "search_threat": 6,
        "skill_max_min": 120,
        "skill_max_deaths": 3,
        "skill_until_level": 85,
    },
    models.LeaveMap: {"money_map_min": 15, "early_loss_zeny": 3000, "early_loss_min": 20, "in_use_times": 1.5},
    models.Party: {
        "share_levels": 15,
        "near_levels": 12,
        "raise_cells": 18,
        "errand_sec": 20,
        "fight_cells": 5,
        "tag_hp_pct": 70,
    },
    models.Pickup: {
        "go_home_for_zeny": 3000,
        "go_home_for_min": 5,
        "nearly_full_pct": 75,
        "roomy_slots": 50,
        "purse_part": 20000,
    },
    models.RefineCare: {"least_points": 2, "spare_ore": 5, "wait_trips": 4, "wait_hours": 3},
    models.RouteSupplies: {
        "arrows": 1500,
        "arrows_of_two": 1000,
        "arrows_left": 150,
        "fly_wings": 60,
        "fly_wings_on_foot": 5,
        "healer_gemstones": 10,
    },
    models.Safety: {"most_falls_in_5_min": 5},
    models.SkillItems: {"buff_casts": 30},
    models.TeleportSearch: {"unsold_wings": 25},
    models.TownService: {"things_worth_a_trip": 5, "least_loot_pct": 5, "light_below_pct": 50},
    models.WhenPoor: {"deaths_an_hour": 0.5, "good_map_from_level": 100, "novice_until_level": 40, "as_good_pct": 75},
}
# These cannot be made without a word of the player.
NEEDED: dict[type[BaseModel], dict[str, Any]] = {models.Party: {"name": "小隊", "leader": "甲", "members": ["乙"]}}


@pytest.mark.parametrize("kind", BEFORE, ids=lambda kind: kind.__name__)
def test_without_a_word_everything_is_as_it_was(kind: type[BaseModel]) -> None:
    made = kind(**NEEDED.get(kind, {}))
    assert {name: getattr(made, name) for name in BEFORE[kind]} == BEFORE[kind]


@pytest.mark.parametrize("pair", [{"carry_hp_times": [9, 3]}, {"carry_hp_times": [3]}, {"room_pct": [50]}])
def test_the_most_is_no_less_than_the_least(pair: dict[str, list[int]]) -> None:
    with pytest.raises(ValidationError):
        models.AutoPotions(**pair)


# --- what is set out with ------------------------------------------------------------------------


def hp_times(memory: Memory | None = None, **rule: Any) -> float:
    s = situation(profile({"potions": {"enabled": True, **rule}}), memory=memory)
    who = potions.drinker(s)
    assert who is not None
    return potions.enough(s, who) / who.max_hp


def test_how_many_potions() -> None:
    assert hp_times() == 12 and hp_times(first_trip_hp_times=20) == 20
    hardly = measured(10, 60, i11623=0.01)
    assert hp_times(hardly) == 6 and hp_times(hardly, carry_hp_times=[9, 60]) == 9
    much = measured(10, 60, i11623=60.0)
    assert hp_times(much) == 60 and hp_times(much, carry_hp_times=[6, 30]) == 30


def test_potions_beyond_the_pace() -> None:
    known = measured(10, 60, i11623=1.0)
    assert hp_times(known, spare_hp_times=5) - hp_times(known) == pytest.approx(2.5)


def plan(folder: Path, text: str) -> LoadedProfile:
    """Of a hunter of 45, on the usual route."""
    book = folder / "設定.yaml"
    book.write_text(f"plans:\n  甲:\n    route: 自動\n    build: 弓箭\n    {text}\n", encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), book_file=book)
    way = loader.load("甲").training
    assert way is not None
    return loader.load(f"甲＠{next(stage.name for stage in way.of_job(11) if stage.low <= 45 < stage.high)}")


def test_what_a_route_has_carried(tmp_path: Path) -> None:
    def each(text: str) -> dict[int, int | None]:
        found = plan(tmp_path, text)
        return {found.names.id("item", ref) or 0: s.buy_to for ref, s in found.settings.items.supplies.items()}

    usual, own = each("mode: active"), each("items: { route_supplies: { fly_wings: 33, arrows_of_two: 700 } }")
    assert usual[WINGS] == 60 and own[WINGS] == 33
    assert usual[ARROWS] == usual[WIND_ARROWS] == 1_000 and own[ARROWS] == own[WIND_ARROWS] == 700
    # What the player says of the thing itself goes before both.
    both = "items: { route_supplies: { fly_wings: 33 }, each: { 蒼蠅翅膀: { min: 0, buy_to: 80 } } }"
    assert each(both)[WINGS] == 80


def test_only_so_much_for_a_buff(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(catalysts, "used_up", lambda s: {717: (1, True)})
    monkeypatch.setattr(catalysts, "price_of", lambda s, item_id: 1)

    def many(**rule: Any) -> int:
        s = situation(profile({"skill_items": {"enabled": True, **rule}}))
        return next(amount for _, _, amount in catalysts.to_carry(s, 1_000_000))

    assert many() == 30 and many(buff_casts=80) == 80


# --- what is picked up, and gear -----------------------------------------------------------------


def test_a_bag_with_many_things_in_it() -> None:
    many = tuple(replace(new_item(i, JELLOPY, 1), item_id=20_000 + i) for i in range(60))
    dear = on_ground(JELLOPY, 1, amount=20)

    def leaves(**pickup: Any) -> bool:
        settings = profile({"pickup": {"by_worth": True, **pickup}})
        return loot._not_worth_it(situation(settings, me(), bag=many), dear) is not None

    assert leaves() and not leaves(roomy_slots=70)


def test_the_part_of_the_purse() -> None:
    cheap = on_ground(JELLOPY, 1)

    def leaves(**pickup: Any) -> bool:
        settings = profile({"pickup": {"by_worth": True, "leave_below_zeny": 500, **pickup}})
        return loot._not_worth_it(situation(settings, me(zeny=1_000_000)), cheap) is not None

    assert leaves() and not leaves(purse_part=1_000_000)


def test_a_few_points_are_not_worth_buying() -> None:
    def clear(now: int, then: int, weapon: bool = True, **rule: Any) -> bool:
        return outfitting._is_clear(outfitting.Offer(1201, SHOP, 100, now, then, weapon), models.GearCare(**rule))

    assert not clear(20, 29) and clear(20, 30) and clear(20, 29, least_attack=9) and not clear(20, 30, least_attack=11)
    assert not clear(8, 11, False) and clear(8, 11, False, least_defence=3)


# --- the party -----------------------------------------------------------------------------------


def test_how_far_apart_a_party_may_be() -> None:
    levels = {"甲": 60, "乙": 40}
    assert company.in_range(levels, "甲") == {"甲"} and company.in_range(levels, "甲", 25) == {"甲", "乙"}


def test_how_well_a_healer_has_to_be_to_strike() -> None:
    assert not one_blow._is_well(60, 100, 70) and one_blow._is_well(60, 100, 50)


def test_the_number_of_the_player_is_what_is_told() -> None:
    party = {"name": "小隊", "leader": "甲", "members": ["乙"], "share_levels": 30}
    settings = demo_profile(party=party).settings.config.party
    assert settings is not None and settings.share_levels == 30 and settings.near_levels == 12
