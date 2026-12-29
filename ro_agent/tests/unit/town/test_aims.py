"""What the character is on the way to: the next job, the next map, the goal of the player. The console tells it."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from smithy import BOOTS, SCIMITAR, make_known, plan, smithy, worn
from town_fakes import Town

from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import Stage, Training
from ro_agent.engine.play import Aim, Fate
from ro_agent.sources.mock_town import FIELD, WHITE_POTION, TownWorld, demo_profile

ARCHER = 3
HUNTER = {"to": "獵人", "at_job_level": 40, "npc": f"{FIELD} 160 180"}
STAGES = (
    Stage(1, 40, "弓1", "普隆德拉原野（prt_fild05）", FIELD),
    Stage(40, 99, "弓2", "斐揚森林（pay_fild01）", "pay_fild01"),
)


def _archer(base: int, job: int) -> Any:
    def change(world: TownWorld) -> None:
        world.me = replace(world.me, job_id=ARCHER, job_name="弓箭手", base_level=base, job_level=job)

    return change


async def _aims(profile: LoadedProfile, base: int = 32, job: int = 20) -> tuple[Aim, ...]:
    town = await Town(_archer(base, job), profile=profile).begin()
    assert await town.controller.step()
    found = town.controller.view().play
    assert found is not None
    return found.survey.aims


async def test_the_next_job_with_the_levels_that_are_missing_and_the_last_one() -> None:
    profile = demo_profile(job_change=[HUNTER, {"to": "神射手"}])
    assert await _aims(profile) == (Aim("轉職", "轉職成獵人，最後到神射手", 20, 40, "Job"),)


async def test_a_level_that_is_there_is_told_too() -> None:
    first, *_ = await _aims(demo_profile(job_change=[HUNTER]), job=45)
    assert first == Aim("轉職", "轉職成獵人，等級到了")


async def test_the_next_map_of_the_route() -> None:
    plan = replace(demo_profile(), training=Training("自動", "弓1", {ARCHER: "bow"}, {"bow": STAGES}))
    assert await _aims(plan) == (Aim("下張地圖", "斐揚森林（pay_fild01）", 32, 40, "Base"),)
    # Nothing comes after the last one, nor where the player has named the maps.
    assert await _aims(plan, base=60) == ()
    assert plan.training is not None
    assert await _aims(replace(plan, training=replace(plan.training, named=True))) == ()


async def test_what_the_player_wants_to_have() -> None:
    goal = {"zeny": 50_000, "stock": {"傑勒比結晶": 100}, "base_level": 40}
    level, zeny, things = await _aims(demo_profile(goal=goal))
    assert level == Aim("目標", "練到這個等級就停", 32, 40, "Base")
    assert (zeny.text, zeny.top, zeny.unit) == ("存到這麼多就停", 50_000, "Zeny")
    assert (things.text, things.top, things.unit) == ("備齊傑勒比結晶", 100, "個")


@pytest.mark.parametrize(("sword", "boots", "text"), [(2, 0, "彎刀 +2 → +6"), (6, 2, "長靴 +2 → +4"), (6, 4, None)])
async def test_what_the_smith_is_to_do_next(
    sword: int, boots: int, text: str | None, monkeypatch: pytest.MonkeyPatch
) -> None:
    make_known(monkeypatch)
    town = await Town(smithy(worn(70, SCIMITAR, sword), worn(72, BOOTS, boots)), profile=plan()).begin()
    assert await town.controller.step()
    found = town.controller.view().play
    assert found is not None
    assert [aim.text for aim in found.survey.aims if aim.name == "精煉"] == ([text] if text else [])


async def test_what_is_worn_tells_what_it_holds_and_what_is_still_to_be_done(monkeypatch: pytest.MonkeyPatch) -> None:
    make_known(monkeypatch)
    sword, boots = worn(70, SCIMITAR, 2), replace(worn(72, BOOTS, 4), cards=(WHITE_POTION, 0))
    town = await Town(smithy(sword, boots), profile=plan()).begin()
    assert await town.controller.step()
    found = town.controller.view().play
    assert found is not None and found.survey.bag is not None
    told = {thing.name: thing.why for thing in found.survey.bag if thing.fate is Fate.WORN}
    assert told == {"+2 彎刀": "正在用；還要精煉到 +6", "+4 長靴": "正在用；插著白色藥水"}
