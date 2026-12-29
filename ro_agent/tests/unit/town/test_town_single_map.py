"""One map, for experience or for money (config.one_map): it is not left, and who cannot stay there is told why."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from test_town_jobs import Shelf
from town_fakes import Town

from ro_agent.behavior import routes
from ro_agent.behavior.job_quest import offers, progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import next_job
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.routes import EARNING, FOR_EXP, FOR_MONEY, STRANDED, Stage, Training
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Mode, RunState
from ro_agent.sources.mock_town import ARROW, FIELD, TOWN, TownWorld, demo_profile

ONE = f"弓箭＋{FIELD}"
ASIDES = (Stage(0, 0, f"弓箭{EARNING}", "斐揚洞穴"), Stage(0, 0, f"弓箭{STRANDED}", "夢羅克"))
OF_THE_PLAYER = (Stage(1, 276, ONE, "玩家的地圖", FIELD), *ASIDES)
FOUND = (Stage(1, 40, "弓箭＋甲", "甲地", "甲"), Stage(40, 276, ONE, "乙地", FIELD), *ASIDES)
ENDLESS: dict[str, Any] = {"safety": {"keep_going": True, "on_death": "respawn"}}


def plan(aim: str, *, named: bool, current: str = ONE, **config: Any) -> LoadedProfile:
    profile = demo_profile(mode="active", lock_map={"map": FIELD, "waypoints": [[155, 190], [175, 180]]}, **config)
    stages = {"bow": OF_THE_PLAYER if named else FOUND}
    training = Training("甲", current, dict.fromkeys(range(30), "bow"), stages, named=named, aim=aim)
    return replace(profile, name=f"甲＠{current}", training=training)


def grown(world: TownWorld) -> None:
    world.me = replace(world.me, base_level=45)


async def look(profile: LoadedProfile) -> Situation:
    town = await Town(grown, profile=profile).begin()
    return Situation(PlanContext(town.world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)


async def test_who_dies_there_again_and_again_is_told_and_may_try_once_more() -> None:
    """Nobody but the player can say where to go instead. It ends in town, on its feet."""
    now = plan(FOR_EXP, named=True, **ENDLESS)
    town = await Town(grown, profile=now, loader=Shelf(**{now.name: now})).begin()

    async def dies() -> None:
        await town.until(lambda: "巡邏" in town.last.reason, 9_000)
        assert town.state is RunState.RUNNING, town.why
        town.world.bag = [replace(i, amount=900) if i.item_id == ARROW else i for i in town.world.bag]
        town.world.hurt_to(0)
        await town.until(lambda: town.world.me.alive is not False)

    for _ in range(3):
        await dies()
    await town.until(lambda: False, 200)
    assert town.last.halt == "cannot_stay" and "倒下 3 次" in town.why and "玩家的地圖" in town.why
    assert town.world.me.alive and town.world.me.map in (TOWN, "prt_in")
    town.go_on()
    await dies()
    await town.until(lambda: "巡邏" in town.last.reason, 9_000)
    assert town.state is RunState.RUNNING, "one death more is the first of the new try"


@pytest.mark.parametrize("why", ["saving", "broke", "loses", "hard"])
@pytest.mark.parametrize("aim", [FOR_EXP, FOR_MONEY, ""])
async def test_nothing_leads_away_from_the_map_of_the_player(
    monkeypatch: pytest.MonkeyPatch, why: str, aim: str
) -> None:
    s = await look(plan(aim, named=True))
    if why == "saving":
        monkeypatch.setattr(progress, "saving", lambda _: True)
    elif why == "broke":
        monkeypatch.setattr(Situation, "broke", property(lambda _: True))
    else:
        s.memory.training.rests.put_off(ONE, until_ms=10**9, level=99)
        s.memory.training.loses = why == "loses"
    best = routes._best(s)
    # Without an aim it goes as it always went: something is earned elsewhere first.
    assert best is not None and best.name == (ONE if aim else f"弓箭{EARNING}")
    assert (routes.outgrown(s) is None) is bool(aim)
    assert any("你指定要待在這裡" in skipped.reason for skipped in s.skipped) is (bool(aim) and why == "loses")


async def test_only_who_cannot_get_home_leaves_it() -> None:
    s = await look(plan(FOR_EXP, named=True))
    s.memory.town.stranded = True
    best = routes._best(s)
    assert best is not None and best.name.endswith(STRANDED)


async def test_the_map_it_has_found_itself_is_left_for_the_one_before() -> None:
    s = await look(plan(FOR_MONEY, named=False))
    best = routes._best(s)
    assert best is not None and best.map == FIELD
    s.memory.training.rests.put_off(ONE, until_ms=10**9, level=48)
    best = routes._best(s)
    assert best is not None and best.map == "甲"


async def test_who_is_poor_does_not_leave_it_before_there_is_nothing_at_all(monkeypatch: pytest.MonkeyPatch) -> None:
    s = await look(plan(FOR_EXP, named=False))
    monkeypatch.setattr(routes, "_is_poor", lambda _: True)
    best = routes._best(s)
    assert best is not None and best.name == ONE
    monkeypatch.setattr(Situation, "broke", property(lambda _: True))
    best = routes._best(s)
    assert best is not None and best.name.endswith(EARNING)


@pytest.mark.parametrize(("aim", "changes"), [(FOR_EXP, True), (FOR_MONEY, False), ("", True)])
async def test_for_money_nobody_changes_the_job_or_goes_for_a_quest(
    monkeypatch: pytest.MonkeyPatch, aim: str, changes: bool
) -> None:
    monkeypatch.setattr(next_job, "is_automatic", lambda *_: True)
    monkeypatch.setattr(offers, "can_leave", lambda _: True)
    s = await look(plan(aim, named=False, job_change=[{"to": "獵人"}]))
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, job_id=3))))
    assert (next_job.following(s) is not None) is changes and offers.is_free(s) is changes
    # What the quest asks for is kept all the same.
    assert next_job.to_come(s)
