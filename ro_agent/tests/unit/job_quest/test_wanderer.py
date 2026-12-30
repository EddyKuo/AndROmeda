"""Ten minutes for fifty of them: nobody goes shopping while the clock runs."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from course_world import Run
from quest_world import PRESETS

from ro_agent.behavior.job_quest import gather, run, way
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.town.places import Place
from ro_agent.config.job_quests import read
from ro_agent.engine.types import Unit, UnitKind

POTIONS = {501, 502, 503, 504, 505, 506, 507, 508, 509}


async def test_no_way_home_once_the_clock_runs(tmp_path: Path) -> None:
    course = Run(tmp_path, "wanderer")
    world, maps = course.world, set()

    def begun() -> bool:
        return any(quest.quest_id == 2221 for quest in world.quests)

    def done() -> bool:
        maps.add(world.me.map)
        return any(quest.quest_id == 2222 for quest in world.quests)

    await course.until(begun)
    # Enough for one fright, and not for a day's hunting.
    world.bag = [replace(item, amount=3) if item.item_id in POTIONS else item for item in world.bag]
    await course.until(done)
    assert maps == {"hu_fild05"}


@pytest.mark.parametrize(("zeny", "leads"), [(72, False), (80_000, True)])
def test_who_earns_the_gear_for_the_hunt_is_not_led_by_the_quest(
    monkeypatch: pytest.MonkeyPatch, zeny: int, leads: bool
) -> None:
    """Else each trip ends in town, with the next one: 200 rounds at the storage, seen live."""
    quest = read(PRESETS)["浪姬舞者"]
    begins = next((n, step) for n, step in enumerate(quest.steps) if step.gear_up)
    assert begins[1].gear_up and begins[1].stock_up
    monkeypatch.setattr(run.progress, "unread", lambda s: False)
    monkeypatch.setattr(run.progress, "next_step", lambda s, quest: begins)
    monkeypatch.setattr(run, "_has_a_ground", lambda s: True)
    memory = SimpleNamespace(quest=QuestMemory(), town=SimpleNamespace(trial_zeny=67_350))
    assert run.leads(cast(Any, SimpleNamespace(quest=quest, memory=memory, me=SimpleNamespace(zeny=zeny)))) is leads


@pytest.mark.parametrize(("zeny", "leads"), [(57_141, False), (102_558, True)])
def test_who_earns_the_potions_for_a_foe_is_not_led_by_the_quest(
    monkeypatch: pytest.MonkeyPatch, zeny: int, leads: bool
) -> None:
    """Seen live: a stalker risen beside the shadow paid for the storage 700 times, 40 Zeny each."""
    quest = read(PRESETS)["魅影追蹤者"]
    at = next(n for n, step in enumerate(quest.steps) if gather.foe_ahead(quest, step) is not None)
    monkeypatch.setattr(run.progress, "unread", lambda s: False)
    monkeypatch.setattr(run.progress, "next_step", lambda s, quest: (at, quest.steps[at]))
    monkeypatch.setattr(run, "_has_a_ground", lambda s: True)
    memory = SimpleNamespace(quest=QuestMemory(earning=102_558), town=SimpleNamespace(trial_zeny=0))
    assert run.leads(cast(Any, SimpleNamespace(quest=quest, memory=memory, me=SimpleNamespace(zeny=zeny)))) is leads


def test_the_clown_beside_her_place_is_not_dancer_kim() -> None:
    """She comes out only once somebody walks up. Seen live: the clown one cell away was asked for five minutes."""
    step = next(step for step in read(PRESETS)["浪姬舞者"].steps if step.comes_out)
    clown = Unit("1", UnitKind.NPC, (146, 136), 715, "耶誕小丑")
    kim = Unit("2", UnitKind.NPC, (147, 135), 485, "金舞孃")
    place = Place(*step.npcs[0][:1], step.npcs[0][1:])
    assert step.comes_out == (148, 131)
    for units, out in (((clown,), False), ((clown, kim), True)):
        s = SimpleNamespace(frame=SimpleNamespace(units=units), memory=Memory())
        assert way._is_out(cast(Any, s), place) is out
