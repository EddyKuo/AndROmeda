"""Friends: reviving, healing, support, and going with the leader."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import Plans, damage, item, me, monster, profile, ticket
from fight_fakes import (
    BLESSING,
    HEAL,
    PRIEST,
    REVIVE,
    args,
    kind,
    member,
    myself,
    player,
    puddle,
    reasons,
    rejected,
    spell,
)

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Epochs, Frame, Mode, SkillTarget, TicketState

HELP: dict[str, Any] = {
    "party_skills": [
        {"skill": REVIVE, "target_dead": True, "only_when_safe": True},
        {"skill": HEAL, "target_hp_below": "65%", "sp_above": "15%"},
        {"skill": BLESSING, "target_status_missing": [10], "sp_above": "30%"},
    ]
}
BOOK = (spell(REVIVE), spell(HEAL), spell(BLESSING))
BLESSED = (10,)


def see(plans: Plans, *friends: Any, units: Any = None, **more: Any) -> Any:
    in_sight = units if units is not None else tuple(player(int(f.key), statuses=BLESSED) for f in friends)
    return plans.see(**{"party": (myself(), *friends), "units": in_sight, "skills": BOOK, "bag": (item(717),), **more})


def test_the_order_of_the_list_then_the_need() -> None:
    dead, low, lower = member("甲", 1, alive=False, hp=0), member("乙", 2, hp=600), member("丙", 3, hp=300)
    out = see(Plans(profile(HELP)), low, lower, dead)
    assert args(out) == {"skill_id": REVIVE, "level": 5, "target": "91:1"}
    out = see(Plans(profile(HELP)), low, lower)
    assert args(out)["target"] == "93:1" and out.intent is not None and "丙 HP 30% < 65%" in out.intent.reason
    healthy = member("甲", 1)
    out = see(Plans(profile(HELP)), healthy, units=(player(1),))
    assert args(out) == {"skill_id": BLESSING, "level": 5, "target": "91:1"}
    assert kind(see(Plans(profile(HELP)), healthy)) is None


def test_who_does_not_fight_sets_out_under_attack() -> None:
    area: dict[str, Any] = {"party_follow": {"enabled": True, "leader_name": "甲"}}
    seen: dict[str, Any] = {"party": (myself(), member("甲", 1, map="prontera"))}
    seen.update(units=(monster(attacking_us=True),), events=(damage("10:1", "self"),))
    assert kind(Plans(profile(area)).see(**seen)) is ActionKind.ATTACK
    healer = {**area, "lock_map": {"attack_mode": "none"}}
    assert kind(Plans(profile(healer)).see(**seen)) is ActionKind.NAVIGATE


def test_our_own_healing_goes_before_a_blessing_for_a_friend() -> None:
    plans = profile({**HELP, "buffs": [{"skill": HEAL, "hp_below": "75%"}]})
    hurt = me(hp=700)
    friend = member("甲", 1)
    out = see(Plans(plans), friend, units=(player(1),), own=hurt)
    assert args(out)["skill_id"] == HEAL and args(out).get("target") != "91:1"
    # A friend who needs the healing more still gets it first.
    out = see(Plans(plans), member("甲", 1, hp=300), units=(player(1),), own=hurt)
    assert args(out)["skill_id"] == HEAL and args(out)["target"] == "91:1"


@pytest.mark.parametrize(
    ("friend", "units", "own"),
    [
        (member(hp=300), (), {}),
        (member(hp=300, map="prontera"), None, {}),
        (member(hp=300, online=False), None, {}),
        (member(hp=300, alive=False), (player(alive=False),), {"sp": 10}),
        (member(hp=None, max_hp=None), None, {}),
        (member(hp=300), None, {"sp": 100}),
        (member(hp=300), None, {"casting": True}),
    ],
)
def test_who_cannot_be_helped(friend: Any, units: Any, own: dict[str, Any]) -> None:
    out = see(Plans(profile(HELP)), friend, units=units, own=me(**own))
    assert kind(out) is None


def test_two_skills_are_not_sent_in_one_breath() -> None:
    plans, friend = Plans(profile(HELP)), member("乙", 2, hp=600)
    assert args(see(plans, friend, now_ms=1_000))["skill_id"] == HEAL
    done = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=1_000, skill_id=HEAL, target="92:1")
    soon = see(plans, friend, now_ms=1_100, tickets=(done,))
    assert soon.intent is None and "剛放完上一招" in reasons(soon)
    assert args(see(plans, friend, now_ms=1_400, tickets=(done,)))["skill_id"] == HEAL


def test_no_heal_for_the_dead_and_no_reviving_in_a_brawl() -> None:
    dead = member(hp=0, alive=False)
    heal_only = profile({"party_skills": [HELP["party_skills"][1]]})
    out = see(Plans(heal_only), dead, units=(player(alive=False),))
    assert kind(out) is None and "已倒下" in reasons(out)
    fight = (player(alive=False), monster(attacking_us=True, cell=(101, 100)))
    brawl = see(Plans(profile(HELP)), dead, units=fight, events=(damage("10:1", "self"),))
    assert kind(brawl) is ActionKind.ATTACK
    # A monster that is at a friend is not at us.
    assert args(see(Plans(profile(HELP)), dead, units=fight, events=(damage("10:1", "92:1"),)))["skill_id"] == REVIVE


def test_walking_up_to_a_friend_but_not_through_a_pool() -> None:
    hurt, far_off = member(hp=300), (player(cell=(114, 100), statuses=BLESSED),)
    out = see(Plans(profile(HELP)), hurt, units=far_off)
    assert args(out) == {"x": 107, "y": 100}
    pool = tuple(puddle((103, y)) for y in range(90, 111))
    blocked = see(Plans(profile(HELP)), hurt, units=far_off, hazards=pool)
    assert kind(blocked) is None and "危險區" in reasons(blocked)


def test_who_sits_gets_up_first() -> None:
    out = see(Plans(profile(HELP)), member(hp=300), own=me(sitting=True))
    assert args(out) == {"sitting": False}


def test_roles() -> None:
    rule = {"party_skills": [{"skill": HEAL, "target_hp_below": "65%", "target_roles": ["補師"]}]}
    knight, priest = member("甲", 1, hp=100), member("乙", 2, hp=500, job_id=PRIEST)
    assert args(see(Plans(profile(rule)), knight, priest))["target"] == "92:1"
    unknown = see(Plans(profile(rule)), member("甲", 1, hp=100, job_id=None))
    assert kind(unknown) is None and "職責未知" in reasons(unknown)


def test_a_blessing_that_cannot_be_seen_is_not_given_without_end() -> None:
    plans, count, news = Plans(profile(HELP)), 0, ()
    for now in range(0, 300_000, 500):
        out = see(plans, member(), units=(player(),), now_ms=now, tickets=news)
        news = ()
        if kind(out) is ActionKind.CAST_UNIT:
            count += 1
            news = (ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, f"t{now}", now, **args(out)),)
    # At 0, 60 and 180 seconds.
    assert count == 3


def test_a_blessing_that_can_be_seen_is_renewed_when_it_ends() -> None:
    plans = Plans(profile(HELP))
    given = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, skill_id=BLESSING, target="91:1", level=5)
    see(plans, member(), units=(player(),), now_ms=100, tickets=(given,))
    see(plans, member(), units=(player(statuses=BLESSED),), now_ms=200)
    assert kind(see(plans, member(), units=(player(),), now_ms=5_000)) is ActionKind.CAST_UNIT


def test_other_kinds_of_aim() -> None:
    rule = {"party_skills": [{"skill": HEAL, "target_hp_below": "65%"}]}
    hurt = member(hp=300)

    def cast(target: SkillTarget, **more: Any) -> Any:
        return see(Plans(profile(rule)), hurt, skills=(spell(HEAL, target, **more),))

    assert args(cast(SkillTarget.GROUND)) == {"skill_id": HEAL, "level": 5, "x": 102, "y": 100}
    assert args(cast(SkillTarget.SELF))["target"] == "self"
    assert kind(cast(SkillTarget.SELF, splash_cells=1)) is ActionKind.MOVE_TO
    assert "不能對隊友放" in reasons(cast(SkillTarget.ENEMY))
    assert "射程未知" in reasons(cast(SkillTarget.FRIEND, range_cells=None))


def test_without_the_party_list_nothing_is_guessed() -> None:
    out = see(Plans(profile(HELP)), party=None, units=(player(),))
    assert kind(out) is None and "讀不到隊伍資料" in reasons(out)


# --- the leader ------------------------------------------------------------------------------------

FOLLOW: dict[str, Any] = {
    "party_follow": {"enabled": True, "leader_name": "隊長", "protect_members": ["小補"]},
    "lock_map": {"map": "prt_fild08", "waypoints": [[150, 150]]},
}


def leader(**more: Any) -> Any:
    return member("隊長", 1, leader=True, **more)


def at(x: int, **more: Any) -> dict[str, Any]:
    return {"units": (player(1, (x, 100)),), "party": (myself(), leader()), **more}


def test_start_beyond_the_range_and_stop_at_its_near_end() -> None:
    plans = Plans(profile(FOLLOW))
    assert kind(plans.see(**at(106))) is None
    out = plans.see(**at(107))
    assert args(out) == {"x": 104, "y": 100}
    assert args(plans.see(**at(107), own=me(cell=(102, 100)))) == {"x": 104, "y": 100}
    here = plans.see(**at(107), own=me(cell=(104, 100)))
    assert here.intent is None and "跟著隊長" in here.reason
    # Too near is no reason to move, nor is anything inside the range.
    for x in (105, 106, 110):
        assert plans.see(**at(x), own=me(cell=(104, 100))).intent is None


def test_the_minimap_is_enough_to_find_the_leader() -> None:
    party = (myself(), leader(unit_key=None, cell=(120, 100)))
    assert kind(Plans(profile(FOLLOW)).see(party=party)) is ActionKind.MOVE_TO


def test_the_host_finds_the_way_to_a_leader_far_off_or_behind_a_wall() -> None:
    plans = Plans(profile(FOLLOW))
    out = plans.see(**at(140), now_ms=0)
    assert kind(out) is ActionKind.NAVIGATE
    assert args(out) == {"map": "prt_fild08", "x": 140, "y": 100, "max_zeny": 0}
    trip = ticket(ActionKind.NAVIGATE, **args(out))
    walking = plans.see(**at(144), now_ms=500, open_tickets=(trip,))
    assert walking.intent is None and "走向" in walking.reason
    assert kind(plans.see(**at(170), now_ms=600, open_tickets=(trip,))) is ActionKind.CANCEL_NAVIGATION
    assert kind(plans.see(**at(104), now_ms=700, open_tickets=(trip,))) is ActionKind.CANCEL_NAVIGATION
    # Near, but the straight line ends at a wall.
    wall = Plans(profile(FOLLOW))
    assert kind(wall.see(**at(112), now_ms=0)) is ActionKind.MOVE_TO
    no = rejected(ActionKind.MOVE_TO, "m1", 0, "Unreachable")
    assert kind(wall.see(**at(112), now_ms=100, tickets=(no,))) is ActionKind.NAVIGATE


def test_a_journey_is_ended_before_what_it_does_not_allow() -> None:
    healing = {
        **FOLLOW,
        "buffs": [{"skill": HEAL, "hp_below": "60%"}],
        "recovery_items": [{"item": 501, "hp_below": "70%"}],
    }
    plans = Plans(profile(healing))
    trip = ticket(ActionKind.NAVIGATE, map="prt_fild07", x=0, y=0, max_zeny=0)
    seen = {**ELSEWHERE, "skills": (spell(HEAL),), "open_tickets": (trip,)}
    # No potion is left, but the skill is there: on we go.
    fine = plans.see(**seen, own=me(hp=650), now_ms=0)
    assert fine.intent is None and fine.halt is None and "前往隊長" in fine.reason
    stop = plans.see(**seen, own=me(hp=500), now_ms=100)
    assert kind(stop) is ActionKind.CANCEL_NAVIGATION and stop.intent is not None and "Lv" in stop.intent.reason
    cast = plans.see(**{**seen, "open_tickets": ()}, own=me(hp=500), now_ms=200)
    assert kind(cast) is ActionKind.CAST_UNIT and args(cast)["target"] == "self"


def test_who_is_stuck_and_attacked_fights() -> None:
    plans, out = Plans(profile({"lock_map": {"map": "prt_fild08", "waypoints": [[140, 100]]}})), None
    for i in range(12):
        no = rejected(ActionKind.MOVE_TO, f"m{i}", i * 100, "Unreachable")
        out = plans.see(now_ms=i * 100, tickets=(no,), units=(monster(attacking_us=True),))
        assert out.halt is None
    assert out is not None and kind(out) is ActionKind.ATTACK


def test_fighting_what_the_leader_fights_near_the_leader() -> None:
    plans = Plans(profile(FOLLOW))
    ours, theirs, far_off = monster("10:1", (101, 100)), monster("20:1", (104, 100)), monster("30:1", (92, 100))
    seen = {"party": (myself(), leader()), "units": (player(1, (103, 100)), ours, theirs, far_off)}
    assert plans.see(**seen).target_key == "10:1"
    out = plans.see(**seen, events=(damage("91:1", "20:1"),))
    assert out.target_key == "20:1" and "會離隊長超過 6 格" in reasons(out)
    no_help = {**FOLLOW, "party_follow": {**FOLLOW["party_follow"], "assist_leader": False}}
    assert Plans(profile(no_help)).see(**seen, events=(damage("91:1", "20:1"),)).target_key == "10:1"


def test_a_protected_friend_goes_before_the_leaders_target() -> None:
    seen = {
        "party": (myself(), leader(), member("小補", 2, job_id=PRIEST)),
        "units": (player(1, (103, 100)), player(2, (100, 103)), monster("10:1"), monster("20:1", (101, 103))),
    }
    events = (damage("91:1", "10:1"), damage("20:1", "92:1"))
    assert Plans(profile(FOLLOW)).see(**seen, events=events).target_key == "20:1"


@pytest.mark.parametrize(("here", "goes"), [("prt_fild08", (80, 100)), ("prontera", None)])
def test_the_rally_point_is_a_cell_of_the_bosss_map(here: str, goes: tuple[int, int] | None) -> None:
    boss = {"allow_maps": ["prt_fild08"], "rally_point": [80, 100]}
    plans = Plans(profile({**FOLLOW, "encounter": boss}))
    out = plans.see(own=me(map=here), party=(replace(myself(), map=here),), now_ms=0)
    out = plans.see(own=me(map=here), party=(replace(myself(), map=here),), now_ms=100)
    if goes is None:
        assert out.intent is None and "等隊長回來" in out.reason
    else:
        assert args(out)["x"] < 100


def test_a_lost_leader_is_waited_for_and_then_reported() -> None:
    plans = Plans(profile(FOLLOW))
    plans.see(**at(106), now_ms=0)
    gone = {"party": (myself(), leader(unit_key=None))}
    out = plans.see(**gone, now_ms=100)
    assert args(out) == {"x": 105, "y": 100} or args(out)["x"] > 100
    there = me(cell=(106, 100))
    assert "等隊長回來" in plans.see(**gone, now_ms=1_000, own=there).reason
    # Whoever attacks us meanwhile is fought.
    assert (
        kind(
            plans.see(
                **gone, now_ms=2_000, own=there, units=(monster(attacking_us=True),), events=(damage("10:1", "self"),)
            )
        )
        is ActionKind.ATTACK
    )
    assert plans.see(**gone, now_ms=15_900, own=there).halt is None
    lost = plans.see(**gone, now_ms=16_100, own=there)
    assert lost.halt == "leader_lost" and "隊長" in lost.reason


def test_a_leader_who_comes_back_ends_the_waiting() -> None:
    plans = Plans(profile(FOLLOW))
    plans.see(party=(myself(),), now_ms=0)
    plans.see(**at(104), now_ms=14_000)
    assert plans.see(party=(myself(),), now_ms=16_000).halt is None


ELSEWHERE = {"party": (myself(), leader(map="prt_fild07", unit_key=None))}


def expects(planner: RulePlanner, settings: Any, tickets: Any) -> bool:
    seen = Frame(1, 0, Epochs(session=1, map=2, control=1), me(map="prt_gate"))
    return planner.expects("map_changed", PlanContext(seen, settings, tickets, Mode.ACTIVE))


def test_after_the_leader_to_another_map() -> None:
    settings = profile(FOLLOW)
    plans = Plans(settings)
    out = plans.see(**ELSEWHERE, now_ms=0)
    assert kind(out) is ActionKind.NAVIGATE
    assert args(out) == {"map": "prt_fild07", "x": 0, "y": 0, "max_zeny": 0}
    trip = ticket(ActionKind.NAVIGATE, **args(out))
    assert expects(plans.planner, settings, (trip,)) and not expects(plans.planner, settings, ())
    on_the_road = plans.see(**ELSEWHERE, own=me(map="prt_gate"), now_ms=9_000, open_tickets=(trip,))
    assert on_the_road.intent is None and on_the_road.halt is None
    # There: the hunting map of the settings does not matter to someone who follows.
    party = (myself(), leader(map="prt_fild07"))
    there = {"party": party, "units": (player(1, (103, 100)), monster()), "own": me(map="prt_fild07")}
    assert kind(plans.see(**there, now_ms=10_000)) is ActionKind.ATTACK
    back = plans.see(**at(103), now_ms=11_000, open_tickets=(trip,))
    assert kind(back) is ActionKind.CANCEL_NAVIGATION


def test_through_the_portal_at_the_heels_of_the_leader() -> None:
    seen = Frame(1, 0, Epochs(session=1, map=2, control=1), me(map="prt_fild07"), party=ELSEWHERE["party"])
    plans, settings = Plans(profile(FOLLOW)), profile(FOLLOW)
    assert plans.planner.expects("map_changed", PlanContext(seen, settings, (), Mode.ACTIVE))


def test_a_way_that_cannot_be_found_is_not_asked_for_for_ever() -> None:
    plans, count, news, now = Plans(profile(FOLLOW)), 0, (), 0
    while (out := plans.see(**ELSEWHERE, now_ms=now, tickets=news)).halt is None:
        news = ()
        if out.intent is not None:
            count += 1
            news = (rejected(ActionKind.NAVIGATE, f"t{now}", now, "ServerRefused", **args(out)),)
        now += 1_000
        assert now < 100_000
    assert out.halt == "leader_lost" and count == 3


def test_the_fight_at_hand_comes_before_the_journey() -> None:
    out = Plans(profile(FOLLOW)).see(**ELSEWHERE, units=(monster(attacking_us=True),), events=(damage("10:1", "self"),))
    assert kind(out) is ActionKind.ATTACK
