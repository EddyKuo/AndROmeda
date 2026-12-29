"""Nobody flies off a few steps before the person he goes to; but who has been sent away for a while does."""

from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior.job_quest import beset
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.engine.types import NavState


@pytest.mark.parametrize(
    ("cell", "told_ms", "behind_us", "stays"),
    [
        ((330, 380), None, 0, True),
        ((330, 380), 95_000, 0, False),
        ((330, 380), 20_000, 0, True),
        ((330, 380), None, 9, True),
        ((330, 354), None, 3, True),
        ((330, 354), None, 9, False),
        ((100, 100), None, 0, False),
    ],
)
def test_who_is_sent_away_for_a_while_may_fly_off(
    monkeypatch: pytest.MonkeyPatch, cell: tuple[int, int], told_ms: int | None, behind_us: int, stays: bool
) -> None:
    monkeypatch.setattr(beset.recovery, "is_critical", lambda s: False)
    monkeypatch.setattr(beset.combat, "is_spent", lambda s: False)
    q = QuestMemory(told_ms=told_ms, tries=1)
    s: Any = SimpleNamespace(now=100_000, me=SimpleNamespace(cell=cell), on_us=range(behind_us))
    step: Any = SimpleNamespace(npcs=[("ve_fild02", 330, 384)], fight_back=False, wait_ms=30_000)
    assert beset.beside(s, q, step) is stays
    assert (q.beside_ms is not None) is stays


@pytest.mark.parametrize(("on_foot", "flew_ms", "flies"), [(290, None, True), (90, None, False), (290, 99_500, False)])
def test_behind_a_wall_is_far_even_when_it_is_near(
    monkeypatch: pytest.MonkeyPatch, on_foot: int, flew_ms: int | None, flies: bool
) -> None:
    """Seen live: 60 cells to the flame and 290 on foot, which a stalker fought its way through for four minutes."""
    asked: list[str] = []
    monkeypatch.setattr(beset.escape, "wing_on", lambda s, why, keep: asked.append(why))
    nav = NavState(True, leg_cells=on_foot, cells=on_foot)
    s: Any = SimpleNamespace(
        now=100_000,
        me=SimpleNamespace(cell=(90, 180), casting=False),
        frame=SimpleNamespace(nav=nav),
        memory=SimpleNamespace(flew_ms=flew_ms),
        on_us=(),
    )
    step: Any = SimpleNamespace(npcs=[("tur_dun03", 38, 209)])
    beset.fly_nearer(s, QuestMemory(), step, "")
    assert bool(asked) is flies
