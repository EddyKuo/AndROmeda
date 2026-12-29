"""Situations a review found the planner to handle wrongly."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from engine_fakes import (
    ARROW,
    HORNET,
    PORING,
    SHOWER,
    WHITE,
    Plans,
    damage,
    drop,
    item,
    me,
    monster,
    plan_once,
    profile,
    skill,
    skipped,
    ticket,
)
from fight_fakes import args, kind

from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import ActionKind, SkillTarget, TicketState

TIERS = [{"item": "白色藥水", "hp_below": "45%"}, {"item": "紅色藥水", "hp_below": "65%"}]


def test_one_kind_of_potion_running_out_does_not_end_the_fight() -> None:
    settings = profile({"recovery_items": TIERS})
    on = plan_once(settings, own=me(hp=640), bag=(item(WHITE, 50), item(ARROW, 100)), units=(monster(),))
    assert on.halt is None and on.intent is not None and on.intent.kind is ActionKind.ATTACK
    # Nothing left at all: now it does.
    out = plan_once(settings, own=me(hp=640), bag=(item(ARROW, 100),), units=(monster(),))
    assert out.halt == "no_supply"


def test_a_beginner_without_potions_rests_and_goes_on() -> None:
    """Seen live: a new character owns no potion, and the run paused at the first scratch."""
    sitting = {"enabled": True, "hp_enter": "70%", "hp_exit": "90%", "instead_of_items": True}
    settings = profile({"recovery_items": TIERS, "sit_auto": sitting, "lock_map": {"retreat_point": [110, 100]}})
    own, bag = me(hp=640), (item(ARROW, 100),)
    fighting = plan_once(settings, own=own, bag=bag, units=(monster(cell=(101, 100), attacking_us=True),))
    assert fighting.intent is not None and fighting.intent.kind is ActionKind.ATTACK
    resting = plan_once(settings, own=own, bag=bag, units=())
    assert resting.intent is not None and resting.intent.kind is ActionKind.SET_SITTING
    # Nearly dead is another matter.
    away = plan_once(settings, own=me(hp=200), bag=bag, units=(monster(attacking_us=True),))
    assert away.intent is not None and "撤退" in away.intent.label


def test_a_run_that_goes_on_fights_without_potions_until_it_has_to_sit() -> None:
    """No Zeny for potions and HP between the two values: it stood among the monsters for good."""
    sitting = {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "only_when_needed": True}
    config = {"recovery_items": TIERS, "sit_auto": sitting}
    settings = profile({**config, "safety": {"keep_going": True}})
    bag, near = (item(ARROW, 100),), monster(cell=(105, 100))
    assert kind(plan_once(settings, own=me(hp=600), bag=bag, units=(near,))) is ActionKind.ATTACK
    # Below that it sits down as soon as nothing is at it, and nearly dead it gets away.
    assert kind(plan_once(settings, own=me(hp=440), bag=bag, units=())) is ActionKind.SET_SITTING
    biter = monster(cell=(101, 100), attacking_us=True)
    away = profile({**config, "safety": {"keep_going": True}, "lock_map": {"retreat_point": [110, 100]}})
    out = plan_once(away, own=me(hp=100), bag=bag, units=(biter,))
    assert out.intent is not None and "撤退" in out.intent.label
    # Whoever wants to be asked is asked, as before.
    assert plan_once(profile(config), own=me(hp=600), bag=bag, units=(near,)).halt == "no_supply"


def test_a_healer_heals_beside_a_monster_that_does_not_strike() -> None:
    """It was "under attack" from the mere sight of one to be cleared first, and waited up to five minutes."""
    config = {
        "lock_map": {"map": "prt_fild08"},
        "teleport_auto": {"enabled": True, "hp_below": "20%"},
        "buffs": [{"skill": 28, "hp_below": "60%"}],
    }
    settings = profile(config, monsters={"rules": {"蜂兵": {"policy": "aggressive_first"}}})
    heal = skill(28, SkillTarget.FRIEND, sp_cost=13)
    seen: dict[str, Any] = {"units": (monster("8:1", (102, 100), HORNET),), "own": me(hp=150, sp=300)}
    out = plan_once(settings, **seen, skills=(heal,), bag=())
    assert kind(out) is ActionKind.CAST_UNIT and args(out)["skill_id"] == 28
    # Who cannot heal gets away from it, and does not say that it strikes.
    out = plan_once(settings, **seen, bag=(item(601, 2),))
    assert args(out)["item_id"] == 601 and "正被攻擊" not in out.reason
    out = plan_once(settings, **seen, bag=())
    assert out.halt == "danger" and "正被攻擊" not in out.reason


def test_nobody_is_left_standing_in_a_fight_without_potions() -> None:
    """Seen live: at the retreat point it paused while a Poring went on beating it to death."""
    settings = profile({"recovery_items": TIERS, "lock_map": {"retreat_point": [100, 100]}})
    own, bag = me(hp=640), (item(ARROW, 100),)
    fighting = plan_once(settings, own=own, bag=bag, units=(monster(cell=(101, 100), attacking_us=True),))
    assert fighting.halt is None and fighting.intent is not None and fighting.intent.kind is ActionKind.ATTACK
    assert plan_once(settings, own=own, bag=bag, units=()).halt == "no_supply"


def test_an_answer_that_does_not_come_does_not_keep_us_in_a_deadly_place() -> None:
    settings = profile(
        {
            "lock_map": {"retreat_point": [50, 50]},
            "recovery_items": TIERS[:1],
            "teleport_auto": {"enabled": True, "on_deadly_blow": True},
        }
    )
    plans, open_use = Plans(settings), ticket()
    biter = monster(cell=(101, 100), attacking_us=True)

    def at(now: int, hp: int) -> ActionKind | None:
        hit = replace(damage("10:1", "self", 300), at_ms=now, seq=now + 1)
        made = plans.see(now_ms=now, own=me(hp=hp), units=(biter,), events=(hit,), open_tickets=(open_use,))
        return made.intent and made.intent.kind

    assert at(100, 250) is None  # an answer usually comes within this time
    assert at(1500, 250) is ActionKind.MOVE_TO


def test_an_attack_on_its_way_is_called_off_when_the_monster_becomes_someone_elses() -> None:
    plans = Plans(profile({}))
    plans.see(units=(monster(cell=(108, 100)),))
    walking = ticket(ActionKind.ATTACK, TicketState.APPROACHING, "a", 0, target="10:1")
    taken = monster(cell=(108, 100), engaged_by_others=True)
    made = plans.see(units=(taken,), open_tickets=(walking,))
    assert made.intent is not None and made.intent.kind is ActionKind.STOP_ATTACK


def test_resting_ends_when_a_monster_to_be_cleared_first_comes_in_sight() -> None:
    settings = profile(
        {"sit_auto": {"enabled": True, "hp_enter": "45%", "hp_exit": "85%"}},
        monsters={"rules": {"蜂兵": {"policy": "aggressive_first"}}},
    )
    made = plan_once(settings, own=me(hp=400, sitting=True), units=(monster(class_id=HORNET, cell=(105, 100)),))
    assert made.intent is not None and made.intent.args == {"sitting": False}


ZONE = {"lock_map": {"avoid_zones": [{"center": [104, 100], "radius": 1}]}}


def test_neither_an_attack_nor_loot_leads_through_an_avoid_zone() -> None:
    settings = profile(ZONE)
    plans = Plans(settings)
    behind, free = monster(cell=(107, 100)), monster("11:1", (100, 109))
    assert "禁入區" in skipped(plans.see(units=(behind, free)), "波利")
    # The one that can be reached gets its turn.
    second = plans.see(units=(behind, free)).intent
    assert second is not None and second.args == {"target": "11:1"}

    assert plan_once(settings, ground_items=(drop(cell=(104, 100)),)).intent is None
    assert plan_once(settings, ground_items=(drop(cell=(106, 100)),)).intent is None
    assert plan_once(settings, ground_items=(drop(cell=(100, 102)),)).intent is not None


def test_an_area_skill_does_not_wake_what_we_are_not_ready_for() -> None:
    settings = profile(
        {"attack_skills": [{"skill": "箭雨", "min_safe_hits": 2}]},
        monsters={"rules": {"蜂兵": {"policy": "attack", "min_base_level": 80}}},
    )
    shower = (skill(SHOWER, SkillTarget.GROUND, splash_cells=2),)
    hornet = monster("11:1", (104, 100), HORNET)
    made = plan_once(settings, skills=shower, units=(monster(), hornet))
    assert made.intent is None or made.intent.kind is ActionKind.ATTACK
    # Once it hits us it is fair game.
    made = plan_once(settings, skills=shower, units=(monster(), replace(hornet, attacking_us=True)))
    assert made.intent is not None and made.intent.kind is ActionKind.CAST_GROUND


def test_what_was_used_counts_even_if_nobody_planned_when_the_answer_came() -> None:
    settings = profile({"recovery_items": [{"item": "白色藥水", "hp_below": "90%", "cooldown_sec": 5}]})
    plans = Plans(settings)
    assert plans.see(own=me(hp=400)).intent is not None
    plans.planner.reset("manual")
    plans.planner.see((ticket(state=TicketState.CONFIRMED),), 100)
    assert "間隔" in skipped(plans.see(own=me(hp=700)), "白色藥水")


def test_cornered_we_fight_instead_of_waiting_to_get_away() -> None:
    settings = profile({"combat": {"preferred_distance": 6, "max_distance": 9, "kite_when_closer_than": 3}})
    plans, biter = Plans(settings), monster(cell=(101, 100), attacking_us=True)
    first = plans.see(now_ms=0, units=(biter,)).intent
    assert first is not None and first.kind is ActionKind.MOVE_TO
    going = ticket(ActionKind.MOVE_TO, TicketState.SENT, "a", 0, **first.args)
    kinds = []
    for now in range(100, 3_100, 100):
        made = plans.see(now_ms=now, units=(biter,), open_tickets=(going,)).intent
        kinds.append(made.kind if made else None)
    # Not one step was made in move_unstuck_sec (1.5 s).
    assert kinds[:13] == [None] * 13 and ActionKind.ATTACK in kinds[:17]


def test_a_shared_name_is_all_of_them_and_one_number_goes_first() -> None:
    settings = profile(
        {"goal": {"kill_counts": {"波利": 3}}},
        monsters={"rules": {"波利": {"policy": "attack"}, 1725: {"policy": "ignore"}}},
    )
    both = Resolved("resolved", name="波利", ids=(PORING, 1725, 2401))
    names = NameTable({**settings.names.entries, ("monster", "波利"): both}, "test")
    settings = LoadedProfile.from_snapshot(replace(settings, names=names).to_snapshot())
    made = plan_once(settings, units=(monster(class_id=1725), monster("11:1", (105, 100), 2401)))
    assert made.intent is not None and made.intent.args == {"target": "11:1"}
    # Kills of every one of them count.
    assert Plans(settings, {"kills:1002": 1, "kills:2401": 1}).see().halt is None
    assert Plans(settings, {"kills:1002": 1, "kills:2401": 2}).see().halt == "goal_reached"
