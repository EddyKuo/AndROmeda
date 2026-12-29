"""Whoever has no SP left for his skill flies or runs back to the one who sent him, and does not strike his way."""

from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import me, monster, profile, skill
from fight_fakes import situation

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import beset
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.monsters import assess
from ro_agent.engine.types import SkillTarget


@pytest.mark.parametrize(
    ("sp", "x", "flights", "flies", "runs"),
    [
        (600, 60, 0, False, False),
        (40, 60, 0, True, False),
        (40, 60, 90, True, False),
        (600, 100, 90, False, False),
        (40, 20, 0, False, True),
        (600, 20, 0, False, False),
    ],
)
def test_without_sp_it_flies_or_runs_instead_of_fighting_its_way(
    monkeypatch: pytest.MonkeyPatch, sp: int, x: int, flights: int, flies: bool, runs: bool
) -> None:
    """Seen live: after the shadow a stalker struck eight snowmen by hand, and drank 30 of the best potions for it."""
    asked: list[str] = []
    monkeypatch.setattr(beset.escape, "wing_on", lambda s, why, keep: asked.append(why))
    foe = monster(cell=(100 + x, 101), attacking_us=True)
    known = (skill(50, SkillTarget.ENEMY, sp_cost=10), skill(212, SkillTarget.ENEMY, sp_cost=16, range_cells=1))
    plan = profile({"attack_skills": [{"skill": 50}, {"skill": 212}]})
    own = me(cell=(100 + x, 100), sp=sp, max_sp=640)
    s = situation(plan, own=own, units=(foe,), skills=known, now_ms=100_000)
    s.monsters, s.on_us = assess(s.frame, plan, {}), frozenset({foe.key})
    step: Any = SimpleNamespace(npcs=[("ice_dun02", 100, 100)], fight_back=True, wait_ms=0)
    beset.fly_nearer(s, QuestMemory(flights=flights), step, "")
    assert bool(asked) is flies
    assert beset.beside(s, QuestMemory(), step) is runs


@pytest.mark.parametrize(
    ("level", "learned", "spent"), [(150, 10, True), (120, 10, False), (150, 9, False), (None, 10, False)]
)
def test_the_skill_that_does_the_work_is_the_one_that_may_be_used_yet(
    level: int | None, learned: int, spent: bool
) -> None:
    """With 100 SP four blows of Fatal Menace (46) cannot be struck, four of Back Stab (16) can. A character whose level
    is not known keeps the skills that ask for none."""
    later = {"skill": 2284, "use_learned_max": True, "learned_at_least": 10, "base_level_at_least": 143}
    plan = profile({"attack_skills": [later, {"skill": 212, "use_learned_max": True}]})
    known = (
        skill(2284, SkillTarget.ENEMY, sp_cost=46, level=learned),
        skill(212, SkillTarget.ENEMY, sp_cost=16, level=10),
    )
    s = situation(plan, own=me(sp=100, max_sp=640, base_level=level), units=(), skills=known, now_ms=1_000)
    assert combat.is_spent(s) is spent
    s = situation(plan, own=me(sp=30, max_sp=640, base_level=level), units=(), skills=known, now_ms=1_000)
    assert combat.is_spent(s)
