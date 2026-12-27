"""Mages with a monster beside them: what a blow would break off, and the Fire Wall."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import STRAFE, Plans, damage, me, monster, profile, skill, skipped
from fight_fakes import args, kind

from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import ActionKind, GameEvent, Hazard, SkillTarget

BOLT, BALL, WALL = STRAFE, 17, 18
FAR = (107, 100)
EXTRA = {
    ("skill", "火球術"): Resolved("resolved", BALL, "火球術"),
    ("skill", "火焰之壁"): Resolved("resolved", WALL, "火焰之壁"),
}

BOLT_RULE, BALL_RULE, WALL_RULE = {"skill": "二連矢"}, {"skill": "火球術"}, {"skill": "火焰之壁"}
SLOW, QUICK = skill(BOLT, cast_ms=1_500), skill(BALL, cast_ms=490)
FLAMES = skill(WALL, SkillTarget.GROUND, cast_ms=590)


def mage(*rules: dict[str, Any], kite: int = 0) -> LoadedProfile:
    combat = {"preferred_distance": 7, "max_distance": 9, "kite_when_closer_than": kite, "basic_attack_fallback": False}
    settings = profile({"combat": combat, "attack_skills": list(rules)})
    names = NameTable({**settings.names.entries, **EXTRA}, "test")
    return LoadedProfile(settings.name, settings.settings, names, settings.sources)


def beaten(*times: int) -> tuple[Any, ...]:
    return tuple(damage("10:1", "self", 60, at_ms=at, seq=at + 1) for at in times)


def flames(*cells: tuple[int, int]) -> tuple[Hazard, ...]:
    return tuple(Hazard(f"{x}:{y}", (x, y), WALL, "self", False) for x, y in cells)


def test_a_cast_longer_than_the_time_between_two_blows_gives_way_to_a_quick_one() -> None:
    """Seen live: 84 of 290 casts of Jupitel Thunder were broken off by the otter beside the wizard."""
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100), attacking_us=True),), "skills": (SLOW, QUICK)}
    out = Plans(mage(BOLT_RULE, BALL_RULE)).see(now_ms=1_200, events=beaten(0, 1_132), **seen)
    assert args(out)["skill_id"] == BALL and "會被打斷" in skipped(out, "二連矢")
    # Nobody strikes: the strong one.
    assert args(Plans(mage(BOLT_RULE, BALL_RULE)).see(now_ms=1_200, **seen))["skill_id"] == BOLT


def test_with_nothing_quicker_the_slow_one_is_tried_all_the_same() -> None:
    near = monster(cell=(101, 100), attacking_us=True)
    out = Plans(mage(BOLT_RULE)).see(now_ms=1_200, events=beaten(0, 1_132), units=(near,), skills=(SLOW,))
    assert args(out)["skill_id"] == BOLT


def test_a_frozen_monster_breaks_nothing_off() -> None:
    ice = monster(cell=(101, 100), attacking_us=True, statuses=(876,))
    plans = Plans(mage(BOLT_RULE, BALL_RULE))
    out = plans.see(now_ms=1_200, events=beaten(0, 1_132), units=(ice,), skills=(SLOW, QUICK))
    assert args(out)["skill_id"] == BOLT


def test_with_the_target_frozen_the_other_one_that_strikes_is_next() -> None:
    """Seen live: seven casts at a frozen otter in a row, each broken off by the second otter beside the wizard."""
    ice, plans = monster(cell=(101, 100)), Plans(mage(BALL_RULE, BOLT_RULE))
    first = plans.see(units=(ice,), skills=(SLOW, QUICK))
    other = monster("10:2", cell=(100, 101), attacking_us=True)
    blows = tuple(damage("10:2", "self", 60, at_ms=at, seq=at + 1) for at in (0, 1_132))
    frozen = replace(ice, statuses=(876,))
    out = plans.see(now_ms=1_200, events=blows, units=(frozen, other), skills=(SLOW, QUICK))
    assert (args(first)["target"], args(out)["target"], args(out)["skill_id"]) == ("10:1", "10:2", BALL)
    still = replace(other, statuses=(876,))
    then = plans.see(now_ms=2_400, units=(frozen, still), skills=(SLOW, QUICK))
    assert args(then)["target"] == "10:1", "both are still, so the first one goes on"


def wall_for(**seen: Any) -> Any:
    return Plans(mage(WALL_RULE, BALL_RULE)).see(skills=(QUICK, FLAMES), **seen)


def test_the_wall_goes_between_us_and_what_comes() -> None:
    out = wall_for(units=(monster(cell=FAR, heading=(101, 100)),))
    assert kind(out) is ActionKind.CAST_GROUND and (args(out)["x"], args(out)["y"]) == (102, 100)
    beside = wall_for(units=(monster(cell=(101, 100), attacking_us=True),))
    assert (args(beside)["skill_id"], args(beside)["x"]) == (WALL, 101)


def test_no_wall_against_what_stays_where_it_is() -> None:
    assert args(wall_for(units=(monster(cell=FAR),)))["skill_id"] == BALL
    assert args(wall_for(units=(monster(cell=FAR, heading=(112, 100)),)))["skill_id"] == BALL


def test_no_second_wall_while_one_burns_between_us() -> None:
    coming = monster(cell=FAR, heading=(101, 100))
    burning = flames((102, 99), (102, 100), (102, 101))
    assert args(wall_for(units=(coming,), hazards=burning))["skill_id"] == BALL
    elsewhere = flames((95, 99), (95, 100), (95, 101))
    assert args(wall_for(units=(coming,), hazards=elsewhere))["skill_id"] == WALL


def test_no_stepping_back_behind_a_wall() -> None:
    near = monster(cell=(102, 100), attacking_us=True)
    seen: dict[str, Any] = {"units": (near,), "skills": (QUICK,), "own": me()}
    assert kind(Plans(mage(BALL_RULE, kite=3)).see(**seen)) is ActionKind.MOVE_TO
    burning = flames((101, 99), (101, 100), (101, 101))
    assert kind(Plans(mage(BALL_RULE, kite=3)).see(**seen, hazards=burning)) is ActionKind.CAST_UNIT


def test_no_more_stepping_back_from_what_keeps_up() -> None:
    """Seen live: an otter goes a cell in 190 ms and is beside the wizard again before the next cast is through."""
    plans = Plans(mage(BALL_RULE, kite=3))
    first = plans.see(now_ms=0, units=(monster(cell=(101, 100), attacking_us=True),), skills=(QUICK,))
    assert kind(first) is ActionKind.MOVE_TO
    at = (args(first)["x"], args(first)["y"])
    seen: dict[str, Any] = {
        "own": me(cell=at),
        "units": (monster(cell=(at[0] + 1, at[1]), attacking_us=True),),
        "skills": (QUICK,),
    }
    plans.see(now_ms=1_000, **seen)
    again = plans.see(now_ms=5_000, **seen)
    assert kind(again) is ActionKind.CAST_UNIT and "跟得上" in skipped(again, "拉開距離")


def spell_hit(key: str, seq: int, skill_id: int = BALL) -> GameEvent:
    return GameEvent(
        seq, "DamageObserved", 0, None, {"source": "self", "target": key, "amount": 900, "skill_id": skill_id}
    )


@pytest.mark.parametrize(("spells", "walled"), [(1, False), (2, True)])
def test_no_wall_against_what_one_spell_fells(spells: int, walled: bool) -> None:
    """Seen live: a wall for each zombie of Payon cave, though the first Fire Ball burnt it."""
    plans = Plans(mage(WALL_RULE, BALL_RULE))
    seen: dict[str, Any] = {"skills": (QUICK, FLAMES)}
    first = monster("9:1", FAR)
    # What the wall burns does not count.
    hits = (*(spell_hit("9:1", seq) for seq in range(spells)), spell_hit("9:1", 8, WALL))
    plans.see(now_ms=0, units=(first,), events=hits, **seen)
    plans.see(now_ms=100, events=(GameEvent(9, "Death", 100, "9:1", {"by": "self"}),), **seen)
    out = plans.see(now_ms=2_000, units=(monster(cell=FAR, heading=(101, 100)),), **seen)
    assert args(out)["skill_id"] == (WALL if walled else BALL)
