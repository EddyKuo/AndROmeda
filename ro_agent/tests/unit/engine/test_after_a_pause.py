"""The clock runs on while the run stands still. What was waited for or was being fought does not (behavior.until)."""

from __future__ import annotations

from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import Plans, damage, frame, me, monster, profile, skill, skipped, ticket
from fight_fakes import args, kind, member, myself
from test_fight_care import PLAN, STRAFE
from test_party_part import seen, settings

from ro_agent.behavior import company, regroup
from ro_agent.behavior.job_quest import beset
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.monsters import assess
from ro_agent.behavior.situation import Hold, Situation
from ro_agent.behavior.town.places import Place
from ro_agent.config.models import Party
from ro_agent.config.routes import FIGHT, LEAD
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, SkillTarget, TicketState

MINUTE = 60_000
RULE = Party(name="小隊", leader="自己", members=["小華"], wait_min=5, alone_min=10, no_kill_sec=75)


class Party5:
    """The part of a situation that the party looks at, with somebody who is late."""

    def __init__(self, monkeypatch: pytest.MonkeyPatch, part: str) -> None:
        self.memory = Memory()
        self.memory.company.part = part
        spot = Place("prontera", (150, 150))
        late = SimpleNamespace(name="小華", map="prontera")
        for name, answer in {
            "part_in_use": part,
            "_others": [late],
            "_leader": late,
            "_meeting_place": spot,
            "_to_the_place": None,
            "_is_here": False,
            "_is_strange": False,
            "_in_town": True,
            "_cannot_follow": "落後太遠",
            "own_story": None,
        }.items():
            monkeypatch.setattr(company, name, lambda *_, answer=answer, **__: answer)
        monkeypatch.setattr(company.growth, "grow", lambda s: None)
        monkeypatch.setattr(company.areas, "on_ground", lambda s: True)

    def at(self, now: int, **more: Any) -> Any:
        values = {"attackers": (), "target": None, "here": "", **more}
        own = SimpleNamespace(map="prontera", cell=(150, 150), base_exp=1_000, job_exp=500)
        return SimpleNamespace(now=now, me=own, memory=self.memory, config=SimpleNamespace(party=RULE), **values)


def test_the_leader_waits_as_long_as_ever_for_who_is_late(monkeypatch: pytest.MonkeyPatch) -> None:
    party = Party5(monkeypatch, LEAD)
    assert "已等 0 秒" in str(company.meet(party.at(0)))
    party.memory.forget("pause")
    assert "已等 0 秒" in str(company.meet(party.at(20 * MINUTE)))
    assert not party.memory.company.alone_until_ms


def test_the_others_give_the_leader_the_same_time_in_town(monkeypatch: pytest.MonkeyPatch) -> None:
    party = Party5(monkeypatch, FIGHT)
    party.memory.company.met = True
    assert "等隊長小華出發" in str(company._comes_home(party.at(0), party.memory.company))
    party.memory.forget("pause")
    assert "等隊長小華出發" in str(company._comes_home(party.at(20 * MINUTE), party.memory.company))


def test_who_fell_behind_before_it_is_waited_for_after_it(monkeypatch: pytest.MonkeyPatch) -> None:
    party = Party5(monkeypatch, LEAD)
    party.memory.company.away = True
    assert isinstance(company.wait_for_them(party.at(0)), Hold)
    party.memory.forget("pause")
    assert isinstance(company.wait_for_them(party.at(20 * MINUTE)), Hold)


def test_the_fight_before_it_does_not_send_the_party_home(monkeypatch: pytest.MonkeyPatch) -> None:
    party = Party5(monkeypatch, LEAD)
    assert not company._wins_nothing(party.at(0, attackers=(1,)), party.memory.company)
    party.memory.forget("pause")
    assert not company._wins_nothing(party.at(20 * MINUTE, attackers=(1,)), party.memory.company)


def test_who_has_just_come_still_waits_to_be_met(monkeypatch: pytest.MonkeyPatch) -> None:
    plans = Plans(profile(settings("小華")))
    far = seen() | {
        "party": (myself(), member("小華", 1, level=50, cell=(100, 150), job_id=3, leader=True)),
        "units": (),
    }
    monkeypatch.setattr(regroup, "leader_of", lambda frame, profile: frame.party[1])
    plans.see(**far, now_ms=0)
    assert "等小華來接" in plans.see(**far, now_ms=500).reason
    plans.planner.reset("pause")
    plans.see(**far, now_ms=20 * MINUTE)
    assert "等小華來接" in plans.see(**far, now_ms=20 * MINUTE + 500).reason


SWORD = {"combat": {"preferred_distance": 1, "max_distance": 1}}


def test_the_monster_that_was_being_fought_is_not_given_up(monkeypatch: pytest.MonkeyPatch) -> None:
    """Its blows before the pause are forgotten with it, so that nothing seemed to have come of the attack."""
    plans, poring = Plans(profile(SWORD)), {"units": (monster(cell=(101, 100)),)}
    begun = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, "m-1", 100, target="10:1")
    assert kind(plans.see(**poring, now_ms=0)) is ActionKind.ATTACK
    plans.see(**poring, now_ms=200, tickets=(begun,))
    plans.see(**poring, now_ms=1_000, events=(damage("self", "10:1"),))
    plans.planner.reset("pause")
    assert kind(plans.see(**poring, now_ms=60_000)) is ActionKind.ATTACK
    again = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, "m-2", 60_100, target="10:1")
    out = plans.see(**poring, now_ms=60_200, tickets=(again,))
    assert "沒有理會" not in skipped(out, "波利") and out.target_key == "10:1"


def test_nor_is_its_kind_too_hard_for_us() -> None:
    plan = profile({"attack_skills": [{"skill": 212}], "teleport_auto": {"enabled": True, "prefer_skill": True}})
    foe = monster(cell=(101, 100), attacking_us=True, hp=100, max_hp=100)
    known = (skill(212, SkillTarget.ENEMY, range_cells=1), skill(26, SkillTarget.SELF))
    memory = Memory()
    for now in (0, 60_000):
        context = PlanContext(frame(units=(foe,), skills=known, now_ms=now), plan, (), Mode.ACTIVE)
        s = Situation(context, memory, assess(context.frame, plan, {}), None, True)
        s.on_us = frozenset({foe.key})
        beset.fight_back(s, "路上")
        assert not memory.too_hard.of
        memory.forget("pause")


def test_the_points_of_the_last_level_are_still_spent() -> None:
    plans = Plans(profile({**PLAN, "goal": {"job_level": 10}}))
    up = me(stats={"dex": (30, 0, 3), "agi": (20, 0, 2)}, status_points=0, job_level=10, skill_points=1)
    book = (skill(STRAFE, level=4, upgradable=True),)
    assert args(plans.see(own=up, skills=book, now_ms=0)) == {"skill_id": STRAFE}
    plans.planner.reset("pause")
    assert args(plans.see(own=up, skills=book, now_ms=MINUTE)) == {"skill_id": STRAFE}
