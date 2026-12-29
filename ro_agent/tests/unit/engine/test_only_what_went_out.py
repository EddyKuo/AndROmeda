"""What is remembered of an operation is remembered once it is out (behavior.memory.Asked). Who only watches, or whose
operation has to wait for another one, has done nothing yet."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass
from typing import Any

import pytest
from engine_fakes import NAMES, Plans, item, me, monster, profile, skill, ticket
from fight_fakes import args, kind

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import FIST
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Decision, SkillTarget, TicketState

SPEED, STAB, BOLT = 645, 212, 19
HANDS = {"preferred_distance": 1, "max_distance": 1}
SHY = {"preferred_distance": 7, "max_distance": 9, "kite_when_closer_than": 3, "basic_attack_fallback": False}


@dataclass(frozen=True)
class Case:
    kind: ActionKind
    settings: Callable[[], LoadedProfile]
    seen: dict[str, Any]
    kept: Callable[[Memory], object]


CASES = {
    "a step back": Case(
        ActionKind.MOVE_TO,
        lambda: profile({"combat": SHY, "attack_skills": [{"skill": BOLT}]}),
        {"units": (monster(cell=(101, 100), attacking_us=True),), "skills": (skill(BOLT, cast_ms=490),)},
        lambda memory: (memory.stepped_from, memory.retreat),
    ),
    "a step up to a monster": Case(
        ActionKind.MOVE_TO,
        lambda: profile({"combat": HANDS}),
        {"units": (monster(cell=(106, 100)),)},
        lambda memory: memory.walks_up,
    ),
    "a stab in the back": Case(
        ActionKind.CAST_UNIT,
        lambda: profile({"attack_skills": [{"skill": STAB, "use_learned_max": True}]}),
        {"units": (monster(cell=(101, 100)),), "skills": (skill(STAB, SkillTarget.ENEMY, range_cells=1),)},
        lambda memory: memory.behind,
    ),
    "a potion of speed": Case(
        ActionKind.USE_ITEM,
        lambda: profile({}, items={"boosts": {"enabled": True, "speed": [SPEED]}}),
        {"units": (monster(cell=(101, 100)),), "own": me(job_id=7, base_level=90), "bag": (item(SPEED, 5),)},
        lambda memory: memory.boosts_unseen,
    ),
    "a fist in the bolt": Case(
        ActionKind.CAST_UNIT,
        lambda: profile({"attack_skills": [{"skill": "魔力拳", "use_learned_max": True}]}),
        {
            "units": (monster(cell=(106, 100)),),
            "own": me(casting=True, cast_skill=BOLT, cast_ends_at_ms=9_000),
            "skills": (skill(FIST, SkillTarget.SELF, level=10, sp_cost=76, range_cells=1), skill(BOLT, level=10)),
        },
        lambda memory: memory.fist,
    ),
}


@pytest.fixture(autouse=True)
def _names(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setitem(NAMES, ("skill", "魔力拳"), FIST)


def _ask(case: Case, plans: Plans, now_ms: int, **more: Any) -> Decision:
    return plans.see(now_ms=now_ms, **case.seen, **more)


@pytest.mark.parametrize("case", CASES.values(), ids=CASES)
def test_what_was_never_sent_leaves_no_trace(case: Case) -> None:
    plans = Plans(case.settings())
    memory = plans.planner._memory
    before = str(case.kept(memory))
    first = _ask(case, plans, 1_000)
    assert kind(first) is case.kind, first.reason
    for now in range(1_100, 3_000, 100):
        again = _ask(case, plans, now)
        assert (kind(again), args(again)) == (case.kind, args(first)), (now, again.reason)
    assert str(case.kept(memory)) == before


@pytest.mark.parametrize("case", CASES.values(), ids=CASES)
@pytest.mark.parametrize("running", [True, False])
def test_what_was_sent_is_remembered(case: Case, running: bool) -> None:
    plans = Plans(case.settings())
    memory = plans.planner._memory
    before = str(case.kept(memory))
    first = _ask(case, plans, 1_000)
    sent = ticket(case.kind, TicketState.SENT, "t-1", 1_000, **args(first))
    if running:
        _ask(case, plans, 1_100, open_tickets=(sent,))
    else:
        # Paused in the same moment.
        plans.planner.see((sent,), 1_100)
    assert str(case.kept(memory)) != before


def test_an_older_operation_of_the_same_kind_is_not_the_answer() -> None:
    case = CASES["a step up to a monster"]
    plans = Plans(case.settings())
    old = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, "t-0", 500, x=105, y=100, max_steps=28)
    out = _ask(case, plans, 1_000, tickets=(old,))
    assert args(out) == old.args
    _ask(case, plans, 1_100, tickets=(old,))
    assert plans.planner._memory.walks_up is False
