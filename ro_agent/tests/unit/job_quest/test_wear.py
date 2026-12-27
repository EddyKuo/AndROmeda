"""Before somebody of a quest talks to us: off the mount, whichever it is."""

from __future__ import annotations

from dataclasses import replace

import pytest

from ro_agent.behavior.job_quest import wear
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.config.job_quests import QuestStep, When
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode
from ro_agent.sources.mock_town import TownWorld, demo_profile


@pytest.mark.parametrize(
    ("mounts", "gets_off"), [((), False), (("騎乘",), True), (("魔導機甲",), True), (("騎狼",), False)]
)
def test_the_master_talks_to_nobody_in_a_madogear(mounts: tuple[str, ...], gets_off: bool) -> None:
    """Seen live: a mechanic asked the master of the fourth jobs again and again, who only said: get off first."""
    frame = TownWorld(1_000, 1).frame(1)
    frame = replace(frame, self=replace(frame.self, mounts=mounts))
    s = Situation(PlanContext(frame, demo_profile(), (), Mode.ACTIVE), Memory(), (), None, True)
    out = wear.first(s, QuestMemory(), QuestStep(When(), "talk", on_foot=True), "轉職")
    assert (isinstance(out, Intent) and out.kind is ActionKind.DISMOUNT) is gets_off
