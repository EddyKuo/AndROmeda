"""What the part in the party of the settings changes in a fight and after a death (behavior.company)."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import Plans, damage, frame, item, me, monster, profile, ticket
from fight_fakes import PRIEST, args, kind, member, myself, player, spell

from ro_agent.behavior import company, follow, regroup
from ro_agent.behavior.memory import Company, Memory
from ro_agent.behavior.situation import Situation
from ro_agent.config.models import Party, PartyFollow
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, PartyInfo, SkillTarget, TicketState

SWORDMAN, ACOLYTE = 1, 4


def settings(leader: str, **party: Any) -> dict[str, Any]:
    others = [name for name in ("自己", "小華", "小補") if name != leader]
    return {
        "party": {"name": "小隊", "leader": leader, "members": others, **party},
        "safety": {"on_death": "respawn", "keep_going": True},
        "lock_map": {"map": "prt_fild08", "waypoints": [[150, 150]]},
    }


def seen(healer: int = PRIEST, *, beside: bool = True, level: int = 50, **own: Any) -> dict[str, Any]:
    """Ourselves with one who fights and one who heals."""
    cell = (100, 103) if beside else (100, 140)
    return {
        "own": me(name="自己", job_id=SWORDMAN, base_level=level, **own),
        "party_info": PartyInfo("小隊", "even"),
        "party": (
            myself(),
            member("小華", 1, level=50, cell=(103, 100), job_id=3, leader=True),
            member("小補", 2, level=50, cell=cell, job_id=healer),
        ),
        "units": (
            player(1, (103, 100), name="小華"),
            player(2, cell, name="小補"),
            monster("10:1"),
            monster("20:1", (101, 104)),
        ),
    }


@pytest.mark.parametrize(("leader", "bitten", "goes"), [
    ("自己", "92:1", "20:1"),
    ("自己", "91:1", "20:1"),
    ("小華", "92:1", "20:1"),
    ("小華", "91:1", "10:1"),
])  # fmt: skip
def test_the_tank_helps_everybody_and_the_others_the_healer(leader: str, bitten: str, goes: str) -> None:
    plans = Plans(profile(settings(leader)))
    plans.see(**seen())
    assert plans.see(**seen(), events=(damage("20:1", bitten),)).target_key == goes


def test_the_dead_wait_for_a_priest_beside_them() -> None:
    plans = Plans(profile(settings("小華")))
    plans.see(**seen(), now_ms=0)
    out = plans.see(**seen(hp=0, alive=False), now_ms=1_000)
    assert kind(out) is None and "等小補用復活術" in out.reason
    assert kind(plans.see(**seen(hp=0, alive=False), now_ms=27_000)) is ActionKind.RESPAWN


@pytest.mark.parametrize("sight", [{"healer": ACOLYTE}, {"beside": False}])
def test_nobody_who_could_raise_them(sight: dict[str, Any]) -> None:
    plans = Plans(profile(settings("小華")))
    plans.see(**seen(**sight), now_ms=0)
    assert kind(plans.see(**seen(**sight, hp=0, alive=False), now_ms=1_000)) is ActionKind.RESPAWN


def healing(**more: Any) -> dict[str, Any]:
    """We are the acolyte, and the leader is at a monster."""
    found = seen(**more)
    party = (myself(), member("劍客", 1, level=50, cell=(103, 100), job_id=SWORDMAN, leader=True))
    own = me(name="小補", job_id=ACOLYTE, base_level=50)
    units = (player(1, (103, 100), name="劍客"), monster("10:1"), monster("20:1", (104, 100)))
    return found | {"own": own, "party": party, "units": units, "skills": (spell(77, SkillTarget.ENEMY),)}


def test_the_healer_hits_what_the_party_fights_once() -> None:
    plans = Plans(profile({**settings("劍客"), **CAREFUL}))
    plans.see(**healing())
    out = plans.see(**healing(), events=(damage("91:1", "20:1"),))
    assert kind(out) is ActionKind.ATTACK and args(out) == {"target": "20:1"} and "一下" in out.intent.label
    sent = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="20:1")
    out = plans.see(**healing(), open_tickets=(sent,), events=(damage("91:1", "20:1"), damage("self", "20:1", seq=2)))
    assert kind(out) is ActionKind.STOP_ATTACK
    hurt = healing()
    hurt["party"] = (myself(), member("劍客", 1, level=50, cell=(103, 100), job_id=SWORDMAN, leader=True, hp=500))
    plans = Plans(profile({**settings("劍客"), **CAREFUL}))
    plans.see(**hurt)
    assert kind(plans.see(**hurt, events=(damage("91:1", "20:1"),))) is not ActionKind.ATTACK


CAREFUL: dict[str, Any] = {
    "party": {"name": "小隊", "leader": "劍客", "members": ["小補"]},
    "party_follow": {"enabled": True, "leader_name": "劍客"},
    "attack_skills": [{"skill": 77, "sp_above": "99%"}],
    "combat": {"basic_attack_fallback": False, "preferred_distance": 6},
}


def test_the_priest_stays_with_the_dead_and_not_with_the_leader() -> None:
    more = {"party_skills": [{"skill": 54, "target_dead": True}], "attack_skills": []}
    plans = Plans(profile({**settings("劍客"), **CAREFUL, **more}))
    cells = {"劍客": (120, 100), "小華": (106, 100)}
    sight: dict[str, Any] = {
        "own": me(name="小補", job_id=PRIEST, base_level=50),
        "bag": (item(717),),
        "party_info": PartyInfo("小隊", "even"),
        "party": (
            myself(),
            member("劍客", 1, level=50, cell=cells["劍客"], job_id=SWORDMAN, leader=True),
            member("小華", 2, level=50, cell=cells["小華"], job_id=3, hp=0, alive=False),
        ),
        "units": (player(1, cells["劍客"], name="劍客"), player(2, cells["小華"], name="小華", hp=0, alive=False)),
    }
    out = plans.see(**sight, skills=(spell(54, ready_at_ms=9_000),), now_ms=0)
    assert kind(out) is ActionKind.MOVE_TO and "走到小華旁邊" in out.intent.label
    assert kind(plans.see(**sight, skills=(spell(54),), now_ms=500)) is ActionKind.CAST_UNIT
    # Not for ever.
    out = plans.see(**sight, skills=(spell(54, ready_at_ms=99_000),), now_ms=26_000)
    assert "跟隨劍客" in out.reason or (out.intent is not None and "跟隨劍客" in out.intent.label)


def test_the_leader_sees_that_nothing_dies(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(company.areas, "on_ground", lambda s: True)
    us, rule = Company(), Party(name="小隊", leader="自己", members=["小華"])

    def nothing(now: int, exp: int = 1_000, *, bitten: bool = True, job: int = 500, killed: int | None = None) -> bool:
        s: Any = SimpleNamespace(now=now, attackers=bitten, config=SimpleNamespace(party=rule))
        s.me, s.memory = SimpleNamespace(base_exp=exp, job_exp=job), SimpleNamespace(last_kill_ms=killed)
        return company._wins_nothing(s, us)

    assert not any(nothing(now) for now in range(0, 75_000, 1_000)) and nothing(75_000)
    rule = Party(name="小隊", leader="自己", members=["小華"], no_kill_sec=100)
    assert not nothing(75_000) and nothing(100_000)
    rule = Party(name="小隊", leader="自己", members=["小華"])
    assert not nothing(76_000, exp=1_050) and not nothing(150_000, exp=1_050)
    # A quiet minute, and another fight.
    assert not nothing(170_000, exp=1_050, bitten=False) and not nothing(200_000, exp=1_050)
    # At the last level nothing is added to the experience any more, and what falls still shows.
    us.struggle = None
    assert not any(nothing(500_000 + at, killed=at // 5_000) for at in range(0, 200_000, 1_000))
    assert not any(nothing(700_000 + at, job=at // 5_000) for at in range(0, 200_000, 1_000))
    assert not nothing(910_000) and not any(nothing(910_000 + at) for at in range(0, 75_000, 1_000))
    assert nothing(985_000)


def test_on_the_road_nobody_waits_to_be_met(monkeypatch: pytest.MonkeyPatch) -> None:
    plans = Plans(profile(settings("小華")))
    far = seen() | {
        "party": (myself(), member("小華", 1, level=50, cell=(100, 150), job_id=3, leader=True)),
        "units": (),
    }
    monkeypatch.setattr(regroup, "leader_of", lambda frame, profile: frame.party[1])
    plans.see(**far, now_ms=0)
    assert "等小華來接" in plans.see(**far, now_ms=500).reason
    monkeypatch.setattr(company, "hunts_there", lambda s, m: False)
    assert "來接" not in plans.see(**far, now_ms=1_000).reason


def test_what_does_not_fall_is_left_behind_on_the_way(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a cardinal ran circles round a trilobite for four minutes, and the party fought behind the door."""
    monkeypatch.setattr(follow, "leader_of", lambda frame, profile: SimpleNamespace(name="小華", map="beach_dun3"))
    monkeypatch.setattr(follow, "is_elsewhere", lambda leader, frame: True)
    monkeypatch.setattr(company, "own_story", lambda s, leader: None)
    monkeypatch.setattr(company, "follow_over", lambda s, leader: "gone over")
    memory = SimpleNamespace(town=SimpleNamespace(stand_ms=None), company=Company(part="隊員"), last_kill_ms=None)
    config = profile({"party_follow": {"enabled": True}}).settings.config

    def goes(now: int, *, bitten: bool = True) -> bool:
        context = SimpleNamespace(open_tickets=())
        s: Any = SimpleNamespace(now=now, memory=memory, config=config, context=context, attackers=bitten)
        s.frame = s.profile = None
        return follow.to_the_leaders_map(s) == "gone over"

    assert goes(0, bitten=False), "nothing in the way"
    assert not goes(1_000) and not goes(1_000 + 20_000 - 1), "first what is at us"
    assert goes(1_000 + 20_000) and goes(1_000 + 2 * 20_000 - 1), "it does not fall"
    assert not goes(1_000 + 2 * 20_000), "once more"
    memory.last_kill_ms = 60_000
    assert not goes(60_000 + 20_000 - 1), "it is of use after all"


# --- the numbers in the settings -----------------------------------------------------------------


def test_the_numbers_of_the_party_by_themselves() -> None:
    party = Party(name="小隊", leader="自己", members=["小華"])
    assert (party.home_together, party.wait_for_member_sec, party.hurt_pct, party.behind_cells) == (True, 45, 35, 15)
    assert (party.alone_min, party.wait_for_healer_sec, party.no_kill_sec) == (10, 25, 75)
    assert PartyFollow().boss_cells == 6


@pytest.mark.parametrize(("sec", "at_ms", "waits"), [(25, 25_000, True), (5, 5_000, True), (5, 7_000, False)])
def test_how_long_the_dead_wait_for_the_healer(sec: int, at_ms: int, waits: bool) -> None:
    plans = Plans(profile(settings("小華", wait_for_healer_sec=sec)))
    plans.see(**seen(), now_ms=0)
    plans.see(**seen(hp=0, alive=False), now_ms=1_000)
    assert (kind(plans.see(**seen(hp=0, alive=False), now_ms=at_ms)) is None) is waits


def leading(
    hp: int = 100, cell: tuple[int, int] = (103, 100), where: str = "prt_fild08", **party: Any
) -> tuple[Situation, Company]:
    """In the field for a while, with one of us beside."""
    plan = profile(settings("自己", **party) | {"town_service": {"enabled": True, "save_map": "prontera"}})
    other = member("小華", 1, level=50, cell=cell, job_id=3, hp=hp, max_hp=100, map=where)
    own = replace(me(name="自己", job_id=SWORDMAN, base_level=50), map="prt_fild08", cell=(100, 100))
    memory = Memory()
    us = memory.company
    us.part, us.away, us.away_ms, us.beside, us.met = company.LEAD, True, 0, {"小華"}, True
    now = frame(1, 600_000, own=own, party=(myself(), other), party_info=PartyInfo("小隊", "even"))
    return Situation(PlanContext(now, plan, (), Mode.ACTIVE), memory, (), None, True), us


@pytest.mark.parametrize(
    ("hp", "cell", "party", "why"),
    [
        (34, (103, 100), {}, "受了重傷"),
        (35, (103, 100), {}, None),
        (35, (103, 100), {"hurt_pct": 50}, "受了重傷"),
        (1, (103, 100), {"hurt_pct": 0}, None),
        (100, (115, 100), {}, None),
        (100, (116, 100), {}, "落後太遠"),
        (100, (116, 100), {"behind_cells": 20}, None),
    ],
)
def test_whom_the_leader_waits_for(hp: int, cell: tuple[int, int], party: dict[str, Any], why: str | None) -> None:
    s, us = leading(hp, cell, **party)
    assert company._cannot_follow(s, us, s.frame.party[1]) == why


@pytest.mark.parametrize(("party", "seconds"), [({}, 45), ({"wait_for_member_sec": 10}, 10)])
def test_how_long_the_leader_waits(party: dict[str, Any], seconds: int) -> None:
    def waits(ago: int, *, on_the_way: bool = False) -> bool:
        s, us = leading(20, **party)
        us.slow["小華"] = s.now - ago
        if on_the_way:
            us.expected = {"小華"}
        return company.wait_for_them(s) is not None

    assert waits(seconds * 1_000 - 1) and not waits(seconds * 1_000)
    assert waits(seconds * 2_000 - 1, on_the_way=True) and not waits(seconds * 2_000, on_the_way=True)


@pytest.mark.parametrize("together", [True, False])
def test_whether_all_go_home_with_one(together: bool) -> None:
    s, us = leading(where="prontera", home_together=together)
    company._leads_home(s, us)
    assert (s.memory.town.trip is not None) is together and ("小華" in us.beside) is together


@pytest.mark.parametrize(("party", "minutes"), [({}, 10), ({"alone_min": 3}, 3)])
def test_how_long_we_train_alone_when_the_leader_stays_in_town(party: dict[str, Any], minutes: int) -> None:
    s, us = leading(where="prontera", **party)
    follows = profile(settings("小華", **party) | {"town_service": {"enabled": True, "save_map": "prontera"}})
    s = replace(s, context=replace(s.context, profile=follows))
    us.part = company.FIGHT
    us.waiting_ms = s.now - (5 + minutes) * 60_000
    company._comes_home(s, us)
    assert us.alone_until_ms == s.now + minutes * 60_000


@pytest.mark.parametrize(("cells", "goes"), [(6, True), (4, False), (0, False)])
def test_how_far_from_a_boss_that_is_not_ours(monkeypatch: pytest.MonkeyPatch, cells: int, goes: bool) -> None:
    s, _ = leading()
    plan = profile(settings("自己") | {"party_follow": {"enabled": True, "leader_name": "小華", "boss_cells": cells}})
    own = replace(s.context.frame.self, casting=False)
    s = replace(s, context=replace(s.context, profile=plan, frame=replace(s.context.frame, self=own)))
    monkeypatch.setattr(follow, "_boss_near", lambda s: (104, 100))
    assert (follow.clear_of_the_boss(s) is not None) is goes
