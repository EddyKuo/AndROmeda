"""Somebody who walks about in a room is not on the cell where the script has put him."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest

from ro_agent.behavior.job_quest import way
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Cell, Mode, SelfState, Unit, UnitKind
from ro_agent.sources.mock_town import FIELD, TownWorld, demo_profile

ROBOT, HOME, FAR = 20640, (100, 103), 11


def asks(units: dict[str, tuple[int, Cell]], roams: tuple[int, int] | None) -> Any:
    me = SelfState(map=FIELD, cell=(100, 100), hp=1_000, max_hp=1_000, alive=True, casting=False, sitting=False)
    people = tuple(
        Unit(key=key, kind=UnitKind.NPC, name="掃地機器人", class_id=look, cell=cell)
        for key, (look, cell) in units.items()
    )
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, units=people, dialog=None)
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    step = QuestStep(when=When(), do="talk", npcs=((FIELD, *HOME),), near=(FIELD,), roams=roams)
    return way.to(s, step, "掃地")


@pytest.mark.parametrize("cell", [(108, 92), (92, 114), (100, 103)])
def test_he_is_spoken_to_wherever_he_is_in_his_room(cell: Cell) -> None:
    """Seen live in Varmundt's mansion: the robot with the best paid daily was never found."""
    out = asks({"robot": (ROBOT, cell), "tap": (844, (101, 101))}, (ROBOT, FAR))
    assert isinstance(out, Unit) and out.key == "robot"


def test_another_robot_down_the_hall_is_not_he() -> None:
    out = asks({"other": (ROBOT, (100, 115))}, (ROBOT, FAR))
    assert isinstance(out, Hold)


def test_whoever_does_not_roam_is_looked_for_in_his_place() -> None:
    assert isinstance(asks({"robot": (ROBOT, (108, 92))}, None), Hold)
