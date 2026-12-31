"""Herbs come from plants, and which plant has which one is in a table made out of the monsters of the server."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import PORING, Plans, drop, item, monster, plan_once, profile
from fight_fakes import args, kind, reasons

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Decision, SourceRef

RED_HERB, WHITE_HERB, BLUE_HERB = 507, 509, 510
RED_PLANT, BLUE_PLANT, GREEN_PLANT, WHITE_PLANT, SHINING = 1078, 1079, 1080, 1082, 1083


def gathers(stock: dict[int, int], ignored_by: str = "presets/control/monsters.yaml", **monsters: Any) -> LoadedProfile:
    """What the plan says, on top of the usual ban on plants."""
    found = {"default_policy": "retaliate", "ignore_list": [RED_PLANT, GREEN_PLANT, SHINING], **monsters}
    plan = profile({"goal": {"stock": stock}}, monsters=found)
    bans = {name: SourceRef(ignored_by, 1) for name in plan.sources if name.startswith("monsters.ignore_list")}
    return replace(plan, sources={**plan.sources, **bans})


def plant(class_id: int, cell: tuple[int, int] = (103, 100)) -> Any:
    return monster(f"{class_id}:1", cell, class_id, name=f"草{class_id}")


def struck(out: Decision) -> int | None:
    """The kind of the one that is attacked."""
    return int(args(out)["target"].partition(":")[0]) if kind(out) is ActionKind.ATTACK else None


@pytest.mark.parametrize(
    ("herb", "class_id"),
    [(BLUE_HERB, BLUE_PLANT), (WHITE_HERB, WHITE_PLANT), (RED_HERB, RED_PLANT), (BLUE_HERB, SHINING)],
)
def test_a_plant_that_drops_what_is_gathered_is_struck_and_nothing_else(herb: int, class_id: int) -> None:
    plan = gathers({herb: 70})
    beside = monster("1002:1", (101, 100), PORING), plant(GREEN_PLANT, (100, 102))
    assert struck(plan_once(plan, units=(*beside, plant(class_id)))) == class_id
    assert struck(plan_once(plan, units=beside)) is None


@pytest.mark.parametrize("where", ["bag", "cart", "storage"])
def test_a_plant_whose_herb_is_there_already_is_left_alone(where: str) -> None:
    """Ten blows for nothing, while the other herb is still missing."""
    plans = Plans(gathers({BLUE_HERB: 70, WHITE_HERB: 70}))
    held = item(BLUE_HERB, 70)
    if where == "storage":
        plans.planner._memory.town.stored = {BLUE_HERB: 70}
    seen: dict[str, Any] = {} if where == "storage" else {where: (held,)}
    both = plant(BLUE_PLANT, (101, 100)), plant(WHITE_PLANT, (106, 100))
    assert struck(plans.see(units=both, **seen)) == WHITE_PLANT


def test_who_hunts_everything_takes_the_plant_first() -> None:
    near = monster("1002:1", (102, 100), PORING), plant(BLUE_PLANT)
    assert struck(plan_once(gathers({}, default_policy="attack"), units=near)) == PORING
    assert struck(plan_once(gathers({BLUE_HERB: 70}, default_policy="attack"), units=near)) == BLUE_PLANT


def test_what_the_player_bans_himself_stays_banned() -> None:
    out = plan_once(gathers({RED_HERB: 70}, ignored_by="設定.yaml"), units=(plant(RED_PLANT),))
    assert struck(out) is None and "禁打名單" in reasons(out)
    plan = gathers({BLUE_HERB: 70}, rules={BLUE_PLANT: {"policy": "ignore"}})
    assert struck(plan_once(plan, units=(plant(BLUE_PLANT),))) is None


def test_the_herb_is_picked_up_before_the_next_plant() -> None:
    lies = drop("9:1", (101, 101), BLUE_HERB, name="藍色藥草")
    out = plan_once(gathers({BLUE_HERB: 70}), units=(plant(BLUE_PLANT, (106, 100)),), ground_items=(lies,))
    assert kind(out) is ActionKind.PICK_UP and args(out)["key"] == "9:1"


@pytest.mark.parametrize(
    ("class_id", "seen", "does"),
    [
        (BLUE_PLANT, None, ActionKind.MOVE_TO),
        (BLUE_PLANT, False, ActionKind.MOVE_TO),
        (BLUE_PLANT, True, ActionKind.ATTACK),
        # That one comes to meet us, and goes elsewhere.
        (PORING, None, ActionKind.ATTACK),
    ],
)
def test_to_a_plant_that_may_be_behind_a_wall_one_walks(class_id: int, seen: bool | None, does: ActionKind) -> None:
    """Seen live in the wreck: only the nearest eight are measured, and those were pirates. An alchemist asked for a
    blow at a plant behind a pillar four times, stood there for 12 seconds and gave it up."""
    plan = profile({"goal": {"stock": {BLUE_HERB: 70}}, "combat": {"preferred_distance": 1}})
    far = replace(plant(class_id, (109, 100)), in_sight_line=seen)
    assert kind(plan_once(plan, units=(far,))) is does


@pytest.mark.parametrize(
    ("class_id", "steps", "goes"), [(BLUE_PLANT, 18, True), (BLUE_PLANT, 40, False), (PORING, 18, False)]
)
def test_a_plant_round_the_corner_is_walked_to(class_id: int, steps: int, goes: bool) -> None:
    """The limit of 14 steps is there for a chase, and a plant does not run. Seen live: one 17 steps away was begun
    with and let go four times, as the way to it was measured or not yet."""
    plan = profile({"goal": {"stock": {BLUE_HERB: 70}}}, monsters={"default_policy": "attack"})
    behind = replace(plant(class_id, (108, 100)), in_sight_line=False, path_cells=steps)
    out = plan_once(plan, units=(behind,))
    assert (kind(out) is ActionKind.MOVE_TO) is goes, reasons(out)
