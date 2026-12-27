"""Ground that hurts, casts to step away from, and a boss with its helpers."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import PORING, Plans, damage, me, monster, profile, ticket
from fight_fakes import (
    KNIGHT,
    LOKI,
    PRIEST,
    QUAKE,
    TELEPORT,
    args,
    caster,
    kind,
    member,
    myself,
    player,
    puddle,
    reasons,
    rejected,
    spell,
)

from ro_agent.engine.types import ActionKind, GameEvent, Priority, SkillTarget, TicketState

ROUND = {"lock_map": {"map": "prt_fild08", "waypoints": [[110, 100], [100, 110]]}}
STORM = 89
KYRIE = 73


def far(cell: tuple[int, int], from_: tuple[int, int]) -> int:
    return max(abs(cell[0] - from_[0]), abs(cell[1] - from_[1]))


def going(out: Any) -> tuple[int, int]:
    assert kind(out) is ActionKind.MOVE_TO, out.reason
    return args(out)["x"], args(out)["y"]


# --- ground skills ---------------------------------------------------------------------------------


def test_step_out_of_what_hurts_and_of_nothing_else() -> None:
    pool = tuple(puddle((x, y)) for x in range(98, 103) for y in range(99, 102))
    out = Plans(profile()).see(hazards=pool)
    assert going(out) not in {h.cell for h in pool} and out.intent is not None
    assert out.intent.priority is Priority.DANGER and far(going(out), (100, 100)) == 2
    for harmless in (None, (puddle((100, 100), False),), (puddle((100, 100), None),)):
        assert kind(Plans(profile()).see(hazards=harmless)) is None
    assert kind(Plans(profile()).see(hazards=pool, own=me(casting=True))) is None


def test_a_cell_that_cannot_be_reached_gives_way_to_the_next() -> None:
    plans = Plans(profile())
    seen: dict[str, Any] = {"hazards": (puddle((100, 100)),)}
    first = going(plans.see(**seen, now_ms=0))
    no = rejected(ActionKind.MOVE_TO, "a", 0, "NoPath", x=first[0], y=first[1])
    assert going(plans.see(**seen, now_ms=100, tickets=(no,))) != first


def test_no_walking_into_a_pool_whoever_it_belongs_to() -> None:
    wall = tuple(puddle((104, y), None) for y in range(90, 111))
    out = Plans(profile(ROUND)).see(hazards=wall)
    assert going(out) == (100, 110) and "地面危險區" in reasons(out)
    melee = profile({**ROUND, "combat": {"preferred_distance": 1, "max_distance": 2}})
    behind = Plans(melee).see(hazards=wall, units=(monster(cell=(107, 100)),))
    assert going(behind) == (100, 110) and "地面危險區" in reasons(behind)
    mine = tuple(puddle((104, y), False) for y in range(90, 111))
    assert going(Plans(profile(ROUND)).see(hazards=mine))[0] > 100


# --- casts -----------------------------------------------------------------------------------------


def danger(response: str, *skills: int, defend: tuple[int, ...] = (KYRIE,)) -> dict[str, Any]:
    rule = {"skills": list(skills or (STORM,)), "response": response, "defend_skills": list(defend)}
    return {"danger_casts": [rule], "lock_map": {"retreat_point": [130, 100]}}


SHIELD = spell(KYRIE, SkillTarget.FRIEND)


def storm(ends: int | None = 5_000, **more: Any) -> Any:
    return caster(skill_id=STORM, cast_cell=(101, 100), cast_ends_at_ms=ends, **more)


def test_walk_out_while_there_is_time_else_defend() -> None:
    settings = profile(danger("evade_or_defend"))
    out = Plans(settings).see(units=(storm(),), skills=(SHIELD,))
    # Storm Gust reaches 5 cells.
    assert far(going(out), (101, 100)) == 6 and "剩 5.0 秒" in (out.intent.reason if out.intent else "")
    late = Plans(settings).see(units=(storm(600),), skills=(SHIELD,))
    assert kind(late) is ActionKind.CAST_UNIT and args(late) == {"skill_id": KYRIE, "level": 5, "target": "self"}
    unknown = Plans(settings).see(units=(storm(None),), skills=(SHIELD,))
    assert kind(unknown) is ActionKind.CAST_UNIT
    # Nothing to defend with: running is better than standing there.
    assert kind(Plans(settings).see(units=(storm(600),))) is ActionKind.MOVE_TO
    assert "未學" in reasons(Plans(settings).see(units=(storm(600),)))


def test_one_defence_for_one_cast() -> None:
    plans = Plans(profile(danger("defend")))
    seen: dict[str, Any] = {"units": (storm(),), "skills": (SHIELD,)}
    assert kind(plans.see(**seen, now_ms=0)) is ActionKind.CAST_UNIT
    done = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=0, skill_id=KYRIE, target="self", level=5)
    assert kind(plans.see(**seen, now_ms=500, tickets=(done,))) is ActionKind.ATTACK
    plans.see(units=(monster("50:1", (102, 100)),), skills=(SHIELD,), now_ms=6_000)
    assert args(plans.see(**seen, now_ms=7_000))["skill_id"] == KYRIE


def test_a_cast_on_us_cannot_be_walked_away_from() -> None:
    aimed = storm(cast_target="self")
    assert kind(Plans(profile(danger("evade_or_defend"))).see(units=(aimed,), skills=(SHIELD,))) is ActionKind.CAST_UNIT
    only = Plans(profile(danger("evade", defend=()))).see(units=(aimed,))
    assert "鎖定自己" in reasons(only)


def test_whoever_stands_outside_stays_outside() -> None:
    far_off = profile({**danger("evade"), "combat": {"preferred_distance": 1, "max_distance": 2}})
    boss = caster(cell=(110, 100), skill_id=STORM, cast_ends_at_ms=3_000)
    out = Plans(far_off).see(units=(boss,))
    assert kind(out) is None and "落點" in reasons(out)
    # Once it is over the way is free again.
    plans = Plans(far_off)
    plans.see(units=(boss,), now_ms=0)
    assert kind(plans.see(units=(monster("50:1", (110, 100)),), now_ms=600)) is ActionKind.MOVE_TO


def test_who_got_away_does_not_walk_back_while_the_cast_goes_on() -> None:
    # Hell's Judgement reaches as far as we see: outside it the boss is gone from the frame.
    settings = profile({**danger("evade", 662), "encounter": {"boss": "巴風特"}, **ROUND})
    boss = replace(BOSS, casting=True, cast_skill=662, cast_target="50:1", cast_ends_at_ms=7_000)
    plans, away = Plans(settings), me(cell=(88, 100))
    assert kind(plans.see(units=(boss,), own=me(cell=(95, 100)), now_ms=0)) is ActionKind.MOVE_TO
    lost = (GameEvent(1, "UnitLost", 2_000, "50:1", {"reason": "outOfSight"}),)
    waits = plans.see(own=away, now_ms=2_000, events=lost)
    assert waits.intent is None or far(going(waits), (103, 100)) > 14
    # Then it goes and looks for it.
    assert "找王" in str(plans.see(own=away, now_ms=7_000).intent)
    # What is dead does not cast on.
    plans = Plans(settings)
    plans.see(units=(boss,), own=me(cell=(95, 100)), now_ms=0)
    plans.see(own=away, now_ms=2_000, events=(GameEvent(1, "Death", 2_000, "50:1", {"by": "91:1"}),))
    dead = plans.see(own=away, now_ms=4_000)
    assert "巡邏" in str(dead.intent)


def test_the_retreat_and_other_spells() -> None:
    out = Plans(profile(danger("retreat"))).see(units=(storm(),))
    assert going(out)[0] > 100 and out.intent is not None and "撤退" in out.intent.label
    fly = profile({**danger("retreat"), "teleport_auto": {"enabled": True}})
    hop = spell(TELEPORT, SkillTarget.SELF)
    assert kind(Plans(fly).see(units=(storm(),), skills=(hop,))) is ActionKind.TELEPORT
    other = caster(skill_id=19, cast_ends_at_ms=5_000)
    assert kind(Plans(profile(danger("evade"))).see(units=(other,))) is ActionKind.ATTACK
    assert kind(Plans(profile(danger("evade"))).see(units=(storm(),), own=me(casting=True))) is None


def test_at_the_rally_point_it_hits_back_and_a_cast_is_waited_for() -> None:
    settings = profile({**danger("retreat"), "encounter": {"rally_point": [80, 100]}})
    plans, there = Plans(settings), me(cell=(80, 100))
    # The boss comes along. To pause here is to be beaten to death.
    boss = storm(attacking_us=True)
    assert kind(plans.see(units=(boss,), own=me(cell=(100, 100)), now_ms=0)) is ActionKind.MOVE_TO
    near_by = caster(cell=(81, 100), skill_id=STORM, cast_cell=(81, 100), cast_ends_at_ms=5_000, attacking_us=True)
    hit = plans.see(units=(near_by,), own=there, now_ms=1_000)
    assert hit.halt is None and kind(hit) is ActionKind.ATTACK
    # Every cast passes: however many there are, the run goes on.
    for turn in range(6):
        at = 20_000 + turn * 20_000
        quake = replace(near_by, cell=(85, 100), cast_ends_at_ms=at + 5_000)
        out = plans.see(units=(quake,), own=there, now_ms=at)
        assert out.halt is None and "重整" in out.reason


def test_the_first_to_land_goes_first() -> None:
    settings = profile(danger("evade", STORM, QUAKE))
    quake = caster("51:1", (100, 103), QUAKE, cast_ends_at_ms=9_000)
    out = Plans(settings).see(units=(quake, storm(4_000)))
    assert "剩 4.0 秒" in (out.intent.reason if out.intent else "")


# --- the fight as a whole --------------------------------------------------------------------------

FIGHT: dict[str, Any] = {
    "encounter": {"boss": "巴風特", "allow_maps": ["prt_fild08"], "rally_point": [80, 100]},
    "summon_rules": [{"monsters": [LOKI], "when_threatening_support": True, "override_priority": "highest"}],
    **ROUND,
}
HEALER = member("小補", 1, job_id=PRIEST)
FALLEN = member("小補", 1, job_id=PRIEST, alive=False, hp=0)
BOSS = monster("50:1", (103, 100), 1039)


def test_a_fallen_healer_means_the_rally_point() -> None:
    seen: dict[str, Any] = {"units": (BOSS,), "party": (myself(), FALLEN, member("坦", 2, job_id=KNIGHT))}
    plans = Plans(profile(FIGHT))
    out = plans.see(**seen, now_ms=0)
    assert going(out)[0] < 100 and out.intent is not None and "補師小補倒下" in out.intent.reason
    there = me(cell=(80, 100))
    waiting = plans.see(**seen, now_ms=1_000, own=there)
    assert waiting.intent is None and waiting.halt is None and "重整" in waiting.reason
    halts = [plans.see(**seen, now_ms=now, own=there).halt for now in range(2_000, 62_000, 1_000)]
    assert halts == [None] * 59 + ["healer_dead"]


@pytest.mark.parametrize(
    "party",
    [
        None,
        (myself(), HEALER),
        (myself(), FALLEN, member("二補", 2, job_id=PRIEST)),
        (myself(), member("坦", 2, job_id=KNIGHT, alive=False)),
        (myself(), member("小補", 1, job_id=PRIEST, alive=False, map="prontera")),
    ],
)
def test_no_retreat_while_somebody_can_heal(party: Any) -> None:
    assert kind(Plans(profile(FIGHT)).see(units=(BOSS,), party=party)) is ActionKind.ATTACK


def test_a_healer_does_not_retreat_from_the_other_ones_fall() -> None:
    out = Plans(profile(FIGHT)).see(units=(BOSS,), party=(myself(), FALLEN), own=me(job_id=PRIEST))
    assert "補師" not in reasons(out) and kind(out) is not ActionKind.MOVE_TO


def test_a_healer_who_got_up_at_the_save_point_is_waited_for() -> None:
    plans, there = Plans(profile(FIGHT)), me(cell=(80, 100))
    coming = member("小補", 1, job_id=PRIEST, map="prontera")
    assert kind(plans.see(units=(BOSS,), party=(myself(), HEALER), now_ms=0)) is ActionKind.ATTACK
    plans.see(units=(BOSS,), party=(myself(), FALLEN), now_ms=1_000)
    # The party hears of the new HP before it hears of the new map.
    plans.see(units=(BOSS,), party=(myself(), member("小補", 1, job_id=PRIEST, hp=2, unit_key=None)), now_ms=1_200)
    out = plans.see(units=(BOSS,), party=(myself(), coming), now_ms=2_000)
    assert going(out)[0] < 100 and out.intent is not None and "還沒走回來" in out.intent.reason
    # The boss stayed behind. Some maps take longer than the minute a rally lasts otherwise.
    for now in range(3_000, 400_000, 1_000):
        waiting = plans.see(party=(myself(), coming), own=there, now_ms=now)
        assert waiting.intent is None and waiting.halt is None, (now, waiting.reason)
    back = plans.see(units=(BOSS,), party=(myself(), HEALER), own=there, now_ms=401_000)
    assert kind(back) in (ActionKind.ATTACK, ActionKind.MOVE_TO) and "補師" not in reasons(back)


def test_who_only_heals_keeps_away_from_the_boss() -> None:
    follower = {
        **FIGHT,
        "lock_map": {"attack_mode": "none"},
        "party_follow": {"enabled": True, "leader_name": "坦", "distance_range": [4, 7]},
    }
    tank = member("坦", 2, job_id=KNIGHT)
    seen: dict[str, Any] = {"units": (BOSS, player(2, (102, 100))), "party": (myself(), tank)}
    out = Plans(profile(follower)).see(**seen)
    assert far(going(out), BOSS.cell) >= 6 and far(going(out), (102, 100)) <= 7
    # Far enough, and near enough to the leader: no step closer.
    assert kind(Plans(profile(follower)).see(**seen, own=me(cell=(96, 100)))) is None
    # Who fights stands where the weapon asks for it.
    fighter = {**follower, "lock_map": {}}
    assert kind(Plans(profile(fighter)).see(**seen)) is ActionKind.ATTACK


def test_nobody_sits_down_beside_the_boss() -> None:
    tired = {**FIGHT, "sit_auto": {"enabled": True, "sp_enter": "30%", "sp_exit": "60%"}}
    own = me(sp=10)
    assert kind(Plans(profile(tired)).see(units=(monster(cell=(112, 100)),), own=own)) is ActionKind.SET_SITTING
    assert kind(Plans(profile(tired)).see(units=(BOSS,), own=own)) is not ActionKind.SET_SITTING


def test_the_rules_of_the_fight_need_the_boss_and_the_map() -> None:
    party = (myself(), FALLEN)
    assert kind(Plans(profile(FIGHT)).see(units=(monster(),), party=party)) is ActionKind.ATTACK
    elsewhere = {**FIGHT, "encounter": {**FIGHT["encounter"], "allow_maps": ["prt_maze03"]}}
    assert kind(Plans(profile(elsewhere)).see(units=(BOSS,), party=party)) is ActionKind.ATTACK


def test_only_so_many_tries() -> None:
    plans, now = Plans(profile(FIGHT)), 0
    halts = []
    for _ in range(4):
        for cell in ((90, 100), (80, 100)):
            now += 1_000
            seen = plans.see(units=(BOSS,), party=(myself(), FALLEN), own=me(cell=cell), now_ms=now)
            halts.append(seen.halt)
    assert halts == [None] * 7 + ["healer_dead"]


def test_a_boss_out_of_sight_is_looked_for_once() -> None:
    plans = Plans(profile(FIGHT))
    away = monster("50:1", (120, 120), 1039, in_sight_line=True)
    plans.see(units=(away,), now_ms=0)
    lost = plans.see(now_ms=100, events=(GameEvent(1, "UnitLost", 100, "50:1", {"reason": "outOfSight"}),))
    assert kind(lost) is ActionKind.MOVE_TO and "找王 (120, 120)" in (lost.intent.label if lost.intent else "")
    assert "巡邏" in str(plans.see(now_ms=5_000, own=me(cell=(118, 118))).intent)
    # Seen dead there is nothing to look for.
    plans = Plans(profile(FIGHT))
    plans.see(units=(away,), now_ms=0)
    dead = plans.see(now_ms=100, events=(GameEvent(1, "Death", 100, "50:1", {"by": "self"}),))
    assert "巡邏" in str(dead.intent)
    # And not for ever.
    plans = Plans(profile(FIGHT))
    plans.see(units=(away,), now_ms=0)
    plans.see(now_ms=100)
    assert "巡邏" in str(plans.see(now_ms=31_000).intent)


def test_small_ones_that_threaten_the_healer_go_first() -> None:
    settings = profile(FIGHT)
    loki = monster("60:1", (108, 100), LOKI)
    healer = player(1, (100, 104))
    party = (myself(), HEALER)
    calm = Plans(settings).see(units=(BOSS, loki, healer), party=party)
    assert calm.target_key == "50:1"
    plans = Plans(settings)
    plans.see(units=(BOSS, loki, healer), party=party, now_ms=0)
    hit = plans.see(units=(BOSS, loki, healer), party=party, now_ms=100, events=(damage("60:1", "91:1"),))
    # At once: this is no matter of a few points.
    assert hit.target_key == "60:1"
    beside = monster("60:1", (100, 106), LOKI)
    assert Plans(settings).see(units=(BOSS, beside, healer), party=party).target_key == "60:1"


def test_a_cast_to_interrupt_and_looters() -> None:
    rules = {"monsters": {"rules": {"巴風特": {"interrupt_cast": True}}}}
    near_one, far_one = monster("10:1", (101, 100)), caster("50:1", (108, 100), 19)
    plans = Plans(profile(**rules))
    assert plans.see(units=(near_one, monster("50:1", (108, 100), 1039))).target_key == "10:1"
    assert plans.see(units=(near_one, far_one)).target_key == "50:1"
    still = profile({"lock_map": {"allow_target_switch": False}}, **rules)
    fixed = Plans(still)
    fixed.see(units=(near_one,))
    assert fixed.see(units=(near_one, far_one)).target_key == "10:1"

    looter = monster("20:1", (103, 100), PORING)
    other = monster("10:1", (102, 100), 1063)
    assert Plans(profile()).see(units=(other, looter)).target_key == "10:1"
    assert Plans(profile(monsters={"attack_looters": True})).see(units=(other, looter)).target_key == "20:1"
