"""Which quest it is, is said once in each look, and everybody speaks of the same one."""

from __future__ import annotations

from collections import Counter
from collections.abc import Callable
from copy import deepcopy
from dataclasses import replace
from pathlib import Path

import pytest
from test_exp_quests import Run

from ro_agent.behavior import planner
from ro_agent.behavior.job_quest import choice
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Mode

Step = Callable[[Situation], Outcome]


async def test_it_is_the_same_for_all_steps_of_a_look(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    looks: list[tuple[int, list[str]]] = []
    dropped: list[int] = []

    def told(step: Step) -> Step:
        def noted(s: Situation) -> Outcome:
            if step is choice.choose:
                looks.append((s.now, []))
            out = step(s)
            if looks and looks[-1][0] == s.now and s.now not in dropped:
                looks[-1][1].append("" if s.quest is None else s.quest.name)
            return out

        return noted

    def drop(s: Situation) -> None:
        dropped.append(s.now)
        choice_drop(s)

    choice_drop = choice.drop
    monkeypatch.setattr(choice, "drop", drop)
    monkeypatch.setattr(planner, "STEPS", tuple(told(step) for step in planner.STEPS))
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    assert max(Counter(now for now, _ in looks).values()) == 1
    assert all(len(set(names)) == 1 for _, names in looks if names)
    named = [names[0] for _, names in looks if names]
    assert "" in named and len(set(named)) > 1, "at our own ground first, then at one of them"


async def test_the_screen_changes_nothing_of_it(tmp_path: Path) -> None:
    """While the program is paused the clock of the quest stands still, however often the screen is drawn."""
    run = Run(tmp_path)
    await run.go(600)
    memory = run.planner._memory
    before = deepcopy((memory.chains, memory.lesson, memory.offers))
    frame = replace(run.world.frame(1), now_ms=run.world.now_ms + 3_000)
    run.planner.survey(PlanContext(frame, run.source.profile, (), Mode.ACTIVE), False)
    assert (memory.chains, memory.lesson, memory.offers) == before
