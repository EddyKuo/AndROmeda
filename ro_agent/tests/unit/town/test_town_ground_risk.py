"""A ground of the route is left out while it is too dangerous for the character as it is (behavior.ground_risk)."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior import ground_risk, routes
from ro_agent.behavior.memory import TrainingMemory
from ro_agent.behavior.rests import Rest
from ro_agent.behavior.town import gear_goals
from ro_agent.config.gear_goals import Hunt, Prey
from ro_agent.config.models import LeaveMap
from ro_agent.config.routes import Stage, Training
from ro_agent.engine.types import BagItem, SelfState
from ro_agent.rules import grounds

THIEF, DAGGER, COAT = 6, 1201, 2328
STAGES = (Stage(1, 40, "拳刃1", "史萊姆", "prt_fild08"), Stage(40, 90, "拳刃2", "金字塔", "yuno_fild08"))
# Live, 2026-12-29: 64/48, 1,467 HP, dead in the first fight on yuno_fild08.
WEAK = {"str": (40, 4, 2), "agi": (60, 5, 2), "vit": (1, 0, 2), "int": (1, 0, 2), "dex": (20, 3, 2), "luk": (1, 0, 2)}
STRONG = WEAK | {"vit": (90, 9, 2), "agi": (99, 20, 2)}


def someone(hp: int = 1467, *, current: str | None = "拳刃1", named: bool = False, **more: Any) -> Any:
    stats = more.pop("stats", WEAK)
    deaths = more.pop("deaths", 2.0)
    me = SelfState(job_id=THIEF, base_level=64, job_level=48, max_hp=hp, hp=hp, stats=stats, base_exp_next=1000)
    bag = (BagItem(1, DAGGER, 1, "1201-0", equipped=True), BagItem(2, COAT, 1, "2328-0", equipped=True))
    memory = SimpleNamespace(
        training=TrainingMemory(), town=SimpleNamespace(stranded=False), company=SimpleNamespace(part=None, level=None)
    )
    s: Any = SimpleNamespace(
        me=replace(me, **more),
        now=0,
        known={},
        frame=SimpleNamespace(bag=bag, unread=()),
        profile=SimpleNamespace(training=Training("全自動", current, {THIEF: "katar"}, {"katar": STAGES}, named=named)),
        config=SimpleNamespace(leave_map=LeaveMap(most_deaths_an_hour=deaths)),
        memory=memory,
    )
    s.is_too_hard = lambda step, level: level < memory.training.rests.about(step).level
    return s


def hard(s: Any, step: str = "拳刃2") -> bool:
    return routes._too_hard(s, STAGES)(step, 64)


@pytest.mark.parametrize(("place", "why"), [("dic_dun01", "沒有算過"), ("dic_dun02", "會倒下")])
def test_no_hunt_for_gear_where_nobody_knows_how_hard_it_is(place: str, why: str) -> None:
    prey = Prey(mob=2083, level=60, hp=1, attack=1, count=30, chance=1)
    assert why in gear_goals.too_hard(someone(), Hunt(map=place, prey=(prey,), kills_h=100))


def test_it_goes_by_what_is_worn_and_by_the_points() -> None:
    who = ground_risk.fighter(someone())
    assert who is not None
    assert (who.level, who.hp, who.flee) == (64, 1467, 100 + 64 + 65)
    assert who.soft == (64 + 1) // 2 + 65 // 5
    bare = someone()
    bare.frame.bag = ()
    naked = ground_risk.fighter(bare)
    assert naked is not None and naked.defence < who.defence and naked.dps < who.dps


def test_the_weak_one_does_not_go_where_its_level_belongs_and_the_strong_one_does() -> None:
    assert hard(someone())
    assert not hard(someone(), "拳刃1")
    assert not hard(someone(hp=9000, stats=STRONG))


@pytest.mark.parametrize("more", [{"named": True}, {"deaths": 0.0}, {"stats": None}, {"max_hp": None}])
def test_what_the_player_wants_and_what_is_not_known_yet_go_first(more: dict[str, Any]) -> None:
    assert not hard(someone(**more))


def test_in_a_party_others_stand_in_front() -> None:
    s = someone()
    s.memory.company.part = "隊長"
    assert not hard(s)


def test_a_ring_more_or_less_does_not_send_it_back_and_forth(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(grounds, "danger", lambda _place, _who: 2.5)
    assert hard(someone()) and not hard(someone(current="拳刃2"))
    monkeypatch.setattr(grounds, "danger", lambda _place, _who: 3.5)
    assert hard(someone(current="拳刃2"))


def test_real_deaths_count_as_before() -> None:
    s = someone(hp=9000, stats=STRONG)
    s.memory.training.rests.of["拳刃2"] = Rest(until_ms=0, level=66)
    assert hard(s)


def test_why_it_is_somewhere_easier_is_told() -> None:
    s = someone()
    s.strength = 64
    why = routes._too_risky(s, STAGES[0])
    assert "估計一小時會死" in why and "金字塔" in why
    assert routes._too_risky(s, STAGES[1]) == ""
    healthy = someone(hp=9000, stats=STRONG)
    healthy.strength = 64
    assert routes._too_risky(healthy, STAGES[0]) == ""
