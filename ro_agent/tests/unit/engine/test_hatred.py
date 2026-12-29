"""A star gladiator hates what takes most of its time, and another kind on another ground (behavior.hatred)."""

from __future__ import annotations

from typing import Any

import pytest
from engine_fakes import NAMES, Plans, me, monster, profile, skill, ticket
from fight_fakes import args, kind

from ro_agent.behavior.hatred import AGAIN_MS, DOCUMENT, ENOUGH, HATE
from ro_agent.engine.types import ActionKind, SkillTarget, TicketState

SUN_ANGER, MOON_ANGER, STAR_ANGER = 435, 436, 437
RULES = [
    {"skill": "紀錄", "use_learned_max": True},
    {"skill": "憎惡", "use_learned_max": True, "sp_above": "40%", "only_when_safe": True},
]
KNOWN = (
    skill(HATE, level=3, sp_cost=100),
    *(skill(anger, SkillTarget.PASSIVE, level=3) for anger in (SUN_ANGER, MOON_ANGER, STAR_ANGER)),
)
RECORD = skill(DOCUMENT, SkillTarget.SELF, level=3, sp_cost=60)
MUSHROOM, ORC, BUG, GIANT = 1014, 1023, 1035, 1040


@pytest.fixture(autouse=True)
def _names(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setitem(NAMES, ("skill", "憎惡"), HATE)
    monkeypatch.setitem(NAMES, ("skill", "紀錄"), DOCUMENT)


class Fights:
    def __init__(self, *known: Any) -> None:
        self.plans, self.known, self.now, self.unit = Plans(profile({"buffs": RULES})), known or KNOWN, 0, 10

    def meet(self, foe: int, size: str, hp: int, times: int = 1, **own: Any) -> dict[str, Any]:
        """The next monster of that kind, and what we cast; every cast works."""
        done: dict[str, Any] = {}
        for _ in range(times):
            self.unit, self.now = self.unit + 1, self.now + 5_000
            unit = monster(f"{self.unit}:1", class_id=foe, cell=(105, 100), size=size, hp=hp, max_hp=hp)
            out = self.plans.see(own=me(**own), units=(unit,), skills=self.known, now_ms=self.now)
            done = args(out) if kind(out) is ActionKind.CAST_UNIT else {}
            if done:
                self.answer(done, TicketState.CONFIRMED)
        return done

    def answer(self, cast: dict[str, Any], state: TicketState) -> None:
        sent = ticket(ActionKind.CAST_UNIT, state, f"c-{self.now}", self.now, **cast)
        self.plans.planner.see((sent,), self.now + 100)


def test_the_kind_that_lives_here_is_hated_once_and_under_the_star_of_its_size() -> None:
    fights = Fights()
    assert fights.meet(ORC, "中型", 7_000, ENOUGH - 1) == {}
    assert fights.meet(ORC, "中型", 7_000) == {"skill_id": HATE, "level": 2, "target": f"{fights.unit}:1"}
    assert fights.meet(ORC, "中型", 7_000, 3) == {}
    assert fights.meet(MUSHROOM, "小型", 300, ENOUGH)["level"] == 1
    assert fights.meet(GIANT, "大型", 30_000, ENOUGH)["level"] == 3


def test_not_one_that_the_server_would_refuse() -> None:
    assert Fights().meet(ORC, "中型", 5_999, 2 * ENOUGH) == {}
    assert Fights().meet(GIANT, "大型", 19_999, 2 * ENOUGH) == {}
    only_the_sun = (skill(HATE, level=1, sp_cost=100), *KNOWN[1:])
    assert Fights(*only_the_sun).meet(ORC, "中型", 7_000, 2 * ENOUGH) == {}


def test_not_without_anything_that_makes_use_of_it() -> None:
    assert Fights(KNOWN[0]).meet(ORC, "中型", 7_000, 2 * ENOUGH) == {}


def test_of_two_kinds_the_one_that_takes_longer() -> None:
    fights = Fights()
    fights.meet(MUSHROOM, "小型", 300, ENOUGH - 1)
    fights.meet(BUG, "小型", 900, ENOUGH - 1)
    assert fights.meet(BUG, "小型", 900)["level"] == 1
    assert fights.meet(MUSHROOM, "小型", 300, 2) == {}


def test_what_was_broken_off_is_tried_again_and_not_for_ever() -> None:
    fights = Fights()
    fights.meet(ORC, "中型", 7_000, ENOUGH - 1)
    casts = 0
    for _ in range(12):
        fights.unit, fights.now = fights.unit + 1, fights.now + 60_000
        unit = monster(f"{fights.unit}:1", class_id=ORC, cell=(105, 100), size="中型", hp=7_000, max_hp=7_000)
        out = fights.plans.see(own=me(), units=(unit,), skills=KNOWN, now_ms=fights.now)
        if kind(out) is ActionKind.CAST_UNIT:
            casts += 1
            fights.answer(args(out), TicketState.REJECTED)
    assert casts == 3


def test_with_the_record_another_ground_brings_another_hatred() -> None:
    fights = Fights(*KNOWN, RECORD)
    # What is chosen from an earlier login nobody can tell: wiped out first.
    assert fights.meet(ORC, "中型", 7_000, ENOUGH) == {"skill_id": DOCUMENT, "level": 2, "target": "self"}
    assert fights.meet(ORC, "中型", 7_000)["level"] == 2
    assert fights.meet(ORC, "中型", 7_000, 3) == {}
    assert fights.meet(BUG, "中型", 9_000, ENOUGH, map="there") == {}, "not twice in ten minutes"
    fights.now += AGAIN_MS
    assert fights.meet(BUG, "中型", 9_000, map="there")["skill_id"] == DOCUMENT
    assert fights.meet(BUG, "中型", 9_000, map="there") == {"skill_id": HATE, "level": 2, "target": f"{fights.unit}:1"}
    fights.now += AGAIN_MS
    assert fights.meet(BUG, "中型", 9_000, 3, map="there") == {}
