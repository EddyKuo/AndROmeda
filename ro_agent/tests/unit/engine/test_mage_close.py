"""Mages with a monster beside them: what a blow would break off, and the Fire Wall."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import STRAFE, WHITE, Plans, damage, item, me, monster, plan_once, profile, skill, skipped, ticket
from fight_fakes import HEAL, args, kind, rejected, spell

from ro_agent.behavior import close_up
from ro_agent.config.models import RecoveryItem, SkillRule
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import ActionKind, GameEvent, Hazard, SkillTarget, TicketState

BOLT, BALL, WALL = STRAFE, 17, 18
FAR = (107, 100)
EXTRA = {
    ("skill", "火球術"): Resolved("resolved", BALL, "火球術"),
    ("skill", "火焰之壁"): Resolved("resolved", WALL, "火焰之壁"),
    ("skill", "怪物互擊"): Resolved("resolved", 62, "怪物互擊"),
    ("skill", "雷擊術"): Resolved("resolved", 20, "雷擊術"),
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


def test_a_shield_takes_the_damage_but_the_blow_still_breaks_the_cast() -> None:
    """Seen live: behind Tuna Party 12 of 24 Catnip Meteors were broken off, and no damage was seen."""
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100), attacking_us=True),), "skills": (SLOW, QUICK)}
    shielded = me(statuses=(close_up.SHIELD,))
    out = Plans(mage(BOLT_RULE, BALL_RULE)).see(now_ms=1_200, own=shielded, **seen)
    assert args(out)["skill_id"] == BALL and "會被打斷" in skipped(out, "二連矢")


@pytest.mark.parametrize(
    ("worn", "goes_on"),
    [
        (item(2607, 1, 5, equipped=True, category="equipment", cards=(4077, 0, 0, 0)), True),
        (item(2365, 1, 5, equipped=True, category="equipment"), True),
        (item(2607, 1, 5, equipped=False, category="equipment", cards=(4077, 0, 0, 0)), False),
        (item(2607, 1, 5, equipped=True, category="equipment", cards=(4040, 0, 0, 0)), False),
    ],
    ids=["the card of a Phen", "Orleans's Gown", "in the bag", "another card"],
)
def test_who_wears_the_card_of_a_phen_casts_on_under_blows(worn: Any, goes_on: bool) -> None:
    known = skill(20, cast_ms=1_500), QUICK
    near = monster(cell=(101, 100), attacking_us=True)
    out = Plans(mage({"skill": "雷擊術"}, BALL_RULE)).see(
        now_ms=1_200, events=beaten(0, 1_132), bag=(worn,), units=(near,), skills=known
    )
    assert args(out)["skill_id"] == (20 if goes_on else BALL), out.reason


def test_with_nothing_quicker_the_slow_one_is_tried_all_the_same() -> None:
    near = monster(cell=(101, 100), attacking_us=True)
    out = Plans(mage(BOLT_RULE)).see(now_ms=1_200, events=beaten(0, 1_132), units=(near,), skills=(SLOW,))
    assert args(out)["skill_id"] == BOLT


@pytest.mark.parametrize(("number", "name"), [(62, "怪物互擊"), (BALL, "火球術")])
def test_a_cast_that_no_blow_breaks_off_goes_first_in_a_crowd_too(number: int, name: str) -> None:
    """Seen live: struck twice a second a lord knight cast Bash, for Bowling Bash with 0.35 s was held to be broken off.
    The database says ``CastCancel: false`` of it."""
    near = monster(cell=(101, 100), attacking_us=True)
    known = skill(number, cast_ms=350), skill(BOLT, cast_ms=0)
    out = Plans(mage({"skill": name}, BOLT_RULE)).see(
        now_ms=1_200, events=beaten(0, 300, 600, 900), units=(near,), skills=known
    )
    assert args(out)["skill_id"] == (62 if number == 62 else BOLT)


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


SHELTER = skill(12, SkillTarget.GROUND, cast_ms=170, sp_cost=40)
SHELTER_RULE = {"skill": "暗之障壁", "min_aggressives": 1}


def sheltering(**combat: int) -> LoadedProfile:
    plan = {"preferred_distance": 7, "max_distance": 9, "basic_attack_fallback": False, **combat}
    slow = {"skill": "二連矢", "only_when_safe": True}
    settings = profile({"combat": plan, "buffs": [SHELTER_RULE], "attack_skills": [slow, BALL_RULE]})
    entries = {**settings.names.entries, **EXTRA, ("skill", "暗之障壁"): Resolved("resolved", 12, "暗之障壁")}
    return LoadedProfile(settings.name, settings.settings, NameTable(entries, "test"), settings.sources)


def test_a_safety_wall_lets_the_long_cast_through() -> None:
    """Seen live: a high wizard among the nagas began the same cast again for eight minutes, for three monsters."""
    near = monster(cell=(101, 100), attacking_us=True)
    gem = {"bag": (item(717, 20),)}
    seen: dict[str, Any] = {"units": (near,), "skills": (SLOW, QUICK, SHELTER), "own": me()}
    plans = Plans(sheltering(kite_when_closer_than=3))
    out = plans.see(now_ms=1_200, events=beaten(0, 1_132), **seen, **gem)
    assert (args(out)["skill_id"], args(out)["x"], args(out)["y"]) == (12, 100, 100)
    wall = (Hazard("1", (100, 100), 12, "self", False),)
    then = Plans(sheltering(kite_when_closer_than=3))
    out = then.see(now_ms=1_200, events=beaten(0, 1_132), hazards=wall, **seen)
    assert args(out)["skill_id"] == BOLT, "safe there: no step back, and no quick one instead"
    assert "已經站在" in skipped(out, "暗之障壁")
    beside = (Hazard("1", (100, 101), 12, "self", False),)
    out = Plans(sheltering()).see(now_ms=1_200, events=beaten(0, 1_132), hazards=beside, **seen, **gem)
    assert args(out)["skill_id"] == 12, "the wall is where we no longer are"


def test_a_safety_wall_for_a_low_hp_is_no_healing() -> None:
    """Seen live: a priest cast a second one 0.8 s after the first instead of drinking, for the rule stood with those
    that heal her."""
    settings = sheltering()
    wounded = SkillRule.model_validate({**SHELTER_RULE, "hp_below": "70%"})
    drink = RecoveryItem.model_validate({"item": "白色藥水", "hp_below": "60%", "after_skills": 1})
    config = settings.settings.config.model_copy(update={"buffs": [wounded], "recovery_items": [drink]})
    plans = Plans(replace(settings, settings=settings.settings.model_copy(update={"config": config})))
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100), attacking_us=True),), "skills": (QUICK, SHELTER)}
    seen["bag"] = (item(717, 20), item(WHITE, 20))
    assert args(plans.see(now_ms=0, own=me(), **seen))["skill_id"] == BALL
    assert args(plans.see(now_ms=100, own=me(hp=650), **seen))["skill_id"] == 12
    cast = ticket(ActionKind.CAST_GROUND, TicketState.CONFIRMED, created_ms=100, skill_id=12, x=100, y=100)
    plans.planner.see((cast,), 200)
    assert args(plans.see(now_ms=900, own=me(hp=550), **seen))["item_id"] == WHITE


def test_a_wall_written_above_the_healing_goes_first() -> None:
    """Seen live: an arch bishop with two zombies on her healed 66 times in 2.5 minutes, and cast the wall once."""
    settings = sheltering()
    rules = [{**SHELTER_RULE, "hp_below": "70%"}, {"skill": HEAL, "level": 5, "hp_below": "75%"}]
    config = settings.settings.config.model_copy(update={"buffs": [SkillRule.model_validate(rule) for rule in rules]})
    settings = replace(settings, settings=settings.settings.model_copy(update={"config": config}))
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100), attacking_us=True),), "bag": (item(717, 20),)}
    seen["skills"] = (QUICK, SHELTER, spell())
    assert args(plan_once(settings, own=me(hp=740), **seen))["skill_id"] == HEAL, "enough for the healing alone"
    assert args(plan_once(settings, own=me(hp=650), **seen))["skill_id"] == 12
    wall = (Hazard("1", (100, 100), 12, "self", False),)
    assert args(plan_once(settings, own=me(hp=650), hazards=wall, **seen))["skill_id"] == HEAL
    assert args(plan_once(settings, own=me(hp=650), **{**seen, "bag": ()}))["skill_id"] == HEAL, "no gem"
    walks_on = config.model_copy(update={"lock_map": config.lock_map.model_copy(update={"map": "ice_d03_i"})})
    settings = replace(settings, settings=settings.settings.model_copy(update={"config": walks_on}))
    assert args(plan_once(settings, own=me(hp=650), **seen))["skill_id"] == HEAL, "we would walk out of it"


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
    went = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, "m-1", 0, **args(first))
    plans.see(now_ms=1_000, tickets=(went,), **seen)
    again = plans.see(now_ms=5_000, **seen)
    assert kind(again) is ActionKind.CAST_UNIT and "跟得上" in skipped(again, "拉開距離")
    # Once is no proof for the whole session: one of us may have been slowed down or stopped.
    assert kind(plans.see(now_ms=1_000_000, **seen)) is ActionKind.MOVE_TO


@pytest.mark.parametrize("reason", ["NoPath", "Unreachable", "NotReady", "ManualInput"])
def test_a_step_back_that_was_never_made_says_nothing_about_the_monster(reason: str) -> None:
    """One corner, and every monster of that kind "kept up" from there on, on whatever map."""
    plans, told, asked = Plans(mage(BALL_RULE, kite=3)), (), 0
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100), attacking_us=True),), "skills": (QUICK,)}
    for now in range(0, 6_000, 100):
        out = plans.see(now_ms=now, tickets=told, **seen)
        assert "跟得上" not in skipped(out, "拉開距離"), now
        told = ()
        if kind(out) is ActionKind.MOVE_TO:
            asked += 1
            told = (rejected(ActionKind.MOVE_TO, f"m{now}", now, reason, **args(out)),)
    assert asked > 1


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
