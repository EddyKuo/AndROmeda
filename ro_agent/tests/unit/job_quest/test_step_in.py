"""The way on foot into a portal or up to somebody who speaks up himself: the last bit of many a quest."""

from __future__ import annotations

from dataclasses import replace

import pytest

from ro_agent.behavior.job_quest import run
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, SelfState, Ticket, TicketState
from ro_agent.sources.mock_town import FIELD, WHITE_POTION, TownWorld, demo_profile, new_item


@pytest.mark.parametrize("do", ["warp", "talk"])
@pytest.mark.parametrize("percent", [30, 100])
def test_a_potion_does_not_wait_for_the_end_of_the_way(do: str, percent: int) -> None:
    me = SelfState(map=FIELD, cell=(100, 100), hp=10 * percent, max_hp=1_000, alive=True, casting=False, sitting=False)
    frame = replace(TownWorld(1_000, 1).frame(1), self=me, bag=(new_item(1, WHITE_POTION, 20),))
    walk = Ticket("n-1", "", ActionKind.NAVIGATE, TicketState.SENT, {"map": FIELD, "x": 140, "y": 100})
    s = Situation(PlanContext(frame, demo_profile(), (walk,), Mode.ACTIVE), Memory(), (), None, True)
    out = run._step_in(s, QuestMemory(), QuestStep(when=When(), do=do, npcs=((FIELD, 140, 100),)), "轉職")
    if percent == 100:
        assert isinstance(out, Hold) and "走向" in out.reason
    else:
        assert isinstance(out, Intent) and out.kind is ActionKind.USE_ITEM
