"""What the planner picks, in which order, and what it says about the rest. 263 §15 where it fits one map."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import (
    ARROW,
    BAPHOMET,
    BLUE,
    COMBO_A,
    COMBO_B,
    FOCUS,
    HORNET,
    LUNATIC,
    PLANT,
    PORING,
    RED,
    SHOWER,
    SILVER,
    STRAFE,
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

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.config.routes import EARNING, Training
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    GameEvent,
    Priority,
    Quest,
    SkillTarget,
    StorageState,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.rules.bag import FLY_WING
from ro_agent.rules.boost_table import SYRUP

WHITE_PLANT, MAN_IN_ICE = 1082, 3798
POTIONS = [
    {"item": "白色藥水", "hp_below": "40%"},
    {"item": "紅色藥水", "hp_below": "65%"},
    {"item": "藍色藥水", "sp_below": "20%", "cooldown_sec": 1.0},
]
STRAFE_RULE = {"skill": "二連矢", "use_learned_max": True, "sp_above": "20%", "min_sp_after": "20%"}
CRYSTAL = 6152
BAG = (item(WHITE, 5), item(RED, 5), item(BLUE, 5), item(ARROW, 100))


def kind(decision: Decision) -> ActionKind | None:
    return decision.intent.kind if decision.intent else None


def args(decision: Decision) -> dict[str, Any]:
    assert decision.intent is not None, decision.reason
    return decision.intent.args


# --- recovery ------------------------------------------------------------------------------------


def test_deadly_hp_comes_before_loot_and_attack() -> None:
    """263 §15: HP at 24 % with something to pick up and something to hit in the same frame."""
    plans = Plans(profile({"recovery_items": POTIONS, "attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {
        "own": me(hp=240),
        "bag": BAG,
        "units": (monster(),),
        "ground_items": (drop(),),
        "skills": (skill(),),
    }
    first = plans.see(**seen)
    assert kind(first) is ActionKind.USE_ITEM and args(first)["item_id"] == WHITE
    assert first.intent is not None and first.intent.priority is Priority.CRITICAL
    assert first.reason == "24% < 40%，剩 5 瓶"
    # The answer is late: nothing is drunk twice.
    for _ in range(3):
        waiting = plans.see(**seen, open_tickets=(ticket(),))
        assert waiting.intent is None and "不重複用藥" in waiting.reason
    # Refused: another item is taken instead of the same again.
    refused = plans.see(**seen, tickets=(ticket(state=TicketState.REJECTED),))
    assert args(refused)["item_id"] == RED
    assert "剛被拒絕" in skipped(refused, "白色藥水")


def test_the_first_item_that_fits_is_used() -> None:
    settings = profile({"recovery_items": POTIONS})
    assert args(plan_once(settings, own=me(hp=500), bag=BAG))["item_id"] == RED
    low_sp = plan_once(settings, own=me(sp=100), bag=BAG)
    assert args(low_sp)["item_id"] == BLUE
    assert "沒有低於 40%" in skipped(low_sp, "白色藥水")
    assert str(low_sp.skipped[0].source) == "control/config.yaml:5"


def test_items_are_kept_back_and_wait_for_their_delay() -> None:
    settings = profile({"recovery_items": [{"item": "紅色藥水", "hp_below": "65%", "keep_at_least": 2}]})
    assert kind(plan_once(settings, own=me(hp=600), bag=(item(RED, 3),))) is ActionKind.USE_ITEM
    kept = plan_once(settings, own=me(hp=600), bag=(item(RED, 2),))
    assert kept.intent is None and "要保留 2" in skipped(kept, "紅色藥水")
    delayed = plan_once(settings, own=me(hp=600), bag=(item(RED, 5, ready_at_ms=400),))
    assert "還要 0.4 秒" in skipped(delayed, "紅色藥水")


def test_the_cooldown_counts_from_the_last_use() -> None:
    plans = Plans(profile({"recovery_items": POTIONS}))
    plans.see(own=me(hp=300), bag=BAG, open_tickets=(ticket(created_ms=0),))
    done = ticket(state=TicketState.CONFIRMED, created_ms=0, updated_ms=200)
    soon = plans.see(now_ms=200, own=me(hp=300), bag=BAG, tickets=(done,))
    assert "間隔未到" in skipped(soon, "白色藥水")
    # The other potion has a delay of its own.
    assert args(soon)["item_id"] == RED
    assert args(plans.see(now_ms=500, own=me(hp=300), bag=BAG))["item_id"] == WHITE


def test_a_potion_whose_fate_is_unknown_locks_the_kind_but_not_the_rest() -> None:
    lost = ticket(state=TicketState.UNKNOWN)
    settings = profile({"recovery_items": POTIONS})
    seen: dict[str, Any] = {"bag": BAG, "units": (monster(),), "open_tickets": (lost,)}
    fighting = plan_once(settings, own=me(hp=600), **seen)
    assert "結果不明" in skipped(fighting, "紅色藥水")
    assert kind(fighting) is ActionKind.ATTACK
    # With HP this low there is nothing left to do but hand over.
    assert plan_once(settings, own=me(hp=200), **seen).halt == "danger"


def test_unknown_hp_stops_the_fight_and_is_not_zero() -> None:
    for own in (me(hp=None), me(max_hp=None), me(max_hp=0)):
        seen = plan_once(profile({"recovery_items": POTIONS}), own=own, bag=BAG, units=(monster(),))
        assert seen.intent is None and seen.halt is None
        assert "未知" in seen.reason


def test_no_potions_left_ends_the_run_with_a_reason() -> None:
    settings = profile({"recovery_items": POTIONS[:2]})
    out = plan_once(settings, own=me(hp=300), bag=(item(ARROW),))
    assert out.halt == "no_supply" and "白色藥水" in out.reason
    # Another item only waiting for its delay is still help.
    plans = Plans(settings)
    used = ticket(state=TicketState.CONFIRMED, item_id=RED, amount=1)
    assert plans.see(own=me(hp=300), bag=(item(RED, 3),), tickets=(used,)).halt is None


# --- danger: no teleport, so walk away or hand over ------------------------------------------------


def test_a_monster_to_fly_from_leads_to_the_retreat_point_and_out_of_its_sight() -> None:
    config = {"lock_map": {"retreat_point": [120, 100]}}
    boss = {"monsters": {"rules": {"巴風特": {"policy": "ignore", "teleport": "on_sight"}}}}
    seen = {"units": (monster("9:1", (95, 100), BAPHOMET),)}
    plans = Plans(profile(config, **boss))
    first = plans.see(**seen)
    assert kind(first) is ActionKind.MOVE_TO and first.intent is not None
    assert first.intent.priority is Priority.DANGER and args(first) == {"x": 114, "y": 100}
    assert "沒有學" in skipped(first, "瞬間移動") and "背包沒有" in skipped(first, "蒼蠅翅膀")
    walking = ticket(ActionKind.MOVE_TO, x=114, y=100)
    assert plans.see(**seen, open_tickets=(walking,)).intent is None
    # There it does not stay in the sight of the monster, nor without such a point: it walks on.
    there = {"units": (monster("9:1", (110, 100), BAPHOMET),), "own": me(cell=(119, 100))}
    for on in (plans.see(**there), plan_once(profile(**boss), **seen)):
        assert kind(on) is ActionKind.MOVE_TO and on.intent is not None and "走出" in on.intent.label
    # Once that is out of sight there is nothing to fly from.
    assert plans.see(own=me(cell=(126, 100))).halt is None


@pytest.mark.parametrize(
    ("auto", "units", "events"),
    [
        ({"min_threat_weight": 2.0}, 2, ()),
        ({"single_hit_damage": 100}, 1, (damage("10:1", "self", 101),)),
        ({"on_deadly_blow": True}, 1, (damage("10:1", "self", 1000),)),
    ],
)
def test_teleport_settings_are_honoured_by_other_means(auto: dict[str, Any], units: int, events: Any) -> None:
    around = tuple(monster(f"{10 + i}:1", (101 + i, 100), attacking_us=True) for i in range(units))
    on = profile({"teleport_auto": {"enabled": True, **auto}})
    out = plan_once(on, units=around, events=events)
    # Nowhere to go: it hits back, and does not stop to be beaten.
    assert kind(out) is ActionKind.ATTACK and skipped(out, "瞬間移動") and "先還手" in skipped(out, "暫停")
    off = profile({"teleport_auto": auto})
    assert plan_once(off, units=around, events=events).halt is None


def test_too_many_at_once() -> None:
    around = tuple(monster(f"{10 + i}:1", (101, 100), attacking_us=True) for i in range(4))
    assert plan_once(profile(), units=around[:3]).halt is None
    out = plan_once(profile(), units=around)
    assert out.halt is None and kind(out) is ActionKind.ATTACK and "4 隻" in skipped(out, "暫停")


def test_a_potion_is_drunk_while_walking_away() -> None:
    settings = profile({"recovery_items": POTIONS, "lock_map": {"retreat_point": [130, 100]}})
    around = tuple(monster(f"{10 + i}:1", (99, 100), attacking_us=True) for i in range(4))
    walking = ticket(ActionKind.MOVE_TO, x=114, y=100)
    out = plan_once(settings, own=me(hp=300), bag=BAG, units=around, open_tickets=(walking,))
    assert kind(out) is ActionKind.USE_ITEM


# --- sitting -------------------------------------------------------------------------------------

SIT = {"sit_auto": {"enabled": True, "hp_enter": "45%", "hp_exit": "85%", "sp_enter": "20%", "sp_exit": "60%"}}


def test_who_has_no_money_for_potions_does_not_sit_longer_than_it_must(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: five minutes in town, to go to a ground where the first kill brings all of the HP."""
    monkeypatch.setattr(Situation, "broke", True)
    plans = Plans(profile(SIT))
    assert args(plans.see(own=me(hp=400))) == {"sitting": True}
    assert "休息到 55%" in plans.see(own=me(hp=500, sitting=True)).reason
    assert args(plans.see(own=me(hp=560, sitting=True))) == {"sitting": False}


def test_for_the_ground_of_the_earner_a_little_is_enough(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: four minutes in town from 5 % to 55 %, for monsters that take a hundredth of the HP."""
    monkeypatch.setattr(Situation, "broke", True)
    plans = Plans(replace(profile(SIT), training=Training("甲", f"弓箭{EARNING}")))
    assert kind(plans.see(own=me(hp=300))) is not ActionKind.SET_SITTING
    assert args(plans.see(own=me(hp=150))) == {"sitting": True}
    assert "休息到 28%" in plans.see(own=me(hp=200, sitting=True)).reason
    assert args(plans.see(own=me(hp=290, sitting=True))) == {"sitting": False}


def test_sitting_from_enter_to_exit() -> None:
    plans = Plans(profile(SIT))
    assert args(plans.see(own=me(hp=400))) == {"sitting": True}
    assert "休息到 85%" in plans.see(own=me(hp=500, sitting=True)).reason
    assert plans.see(own=me(hp=849, sitting=True)).intent is None
    assert args(plans.see(own=me(hp=850, sitting=True))) == {"sitting": False}
    # Between the two values it does not start again.
    assert kind(plans.see(own=me(hp=600))) is not ActionKind.SET_SITTING


def test_who_can_heal_does_not_sit_down_for_hp() -> None:
    heals = {"buffs": [{"skill": 28, "use_learned_max": True, "hp_below": "60%"}]}
    settings = profile({"sit_auto": {"enabled": True, "hp_enter": "45%", "hp_exit": "85%"}, **heals})
    heal = skill(28, SkillTarget.FRIEND)
    assert args(plan_once(settings, own=me(hp=350), skills=(heal,)))["skill_id"] == 28
    assert args(plan_once(settings, own=me(hp=350, sitting=True), skills=(heal,))) == {"sitting": False}
    # Not enough SP for it: sitting it is.
    assert args(plan_once(settings, own=me(hp=350, sp=0), skills=(heal,))) == {"sitting": True}


def test_nobody_heals_while_resting_for_sp() -> None:
    """Seen live: a Spirit Handler sat for SP with 30% of it, and the server refused its healing 14 times."""
    heal = skill(28, SkillTarget.FRIEND)
    config = {
        "buffs": [{"skill": 28, "use_learned_max": True, "hp_below": "80%"}],
        "sit_auto": {"enabled": True, "sp_enter": "30%", "sp_exit": "60%"},
        "teleport_auto": {"enabled": True, "hp_below": "50%"},
    }
    out = plan_once(profile(config), own=me(hp=400, sp=30, sitting=True), skills=(heal,))
    assert args(out) == {"sitting": False}


def test_resting_ends_when_something_attacks() -> None:
    plans = Plans(profile(SIT))
    plans.see(own=me(hp=400))
    hit = plans.see(own=me(hp=400, sitting=True), units=(monster(attacking_us=True),))
    assert args(hit) == {"sitting": False} and "附近有危險" in skipped(hit, "坐下休息")


def test_too_heavy_to_recover_by_sitting() -> None:
    """263 §15: already past the weight at which nothing comes back."""
    out = plan_once(profile(SIT), own=me(hp=400, weight=7000), bag=())
    assert kind(out) is not ActionKind.SET_SITTING
    assert "不會自然回復" in skipped(out, "坐下休息")
    assert kind(plan_once(profile(SIT), own=me(hp=400, weight=6999), bag=())) is ActionKind.SET_SITTING
    assert plan_once(profile(SIT), own=me(hp=400, weight=None)).intent is None


# --- skills --------------------------------------------------------------------------------------


def test_the_skill_that_would_eat_the_reserve_gives_way_to_the_basic_attack() -> None:
    settings = profile({"attack_skills": [STRAFE_RULE]})
    short = plan_once(settings, own=me(sp=210), units=(monster(),), skills=(skill(),))
    assert kind(short) is ActionKind.ATTACK and args(short) == {"target": "10:1"}
    assert "二連矢後僅剩 198 SP" in skipped(short, "二連矢")
    enough = plan_once(settings, own=me(sp=212), units=(monster(),), skills=(skill(),))
    assert args(enough) == {"skill_id": STRAFE, "level": 5, "target": "10:1"}
    assert enough.intent is not None and enough.intent.cost == {"sp": 12}
    assert "SP 212 → 200" in enough.reason


@pytest.mark.parametrize("what", [WHITE_PLANT, MAN_IN_ICE])
def test_no_skill_is_wasted_on_an_herb(what: int) -> None:
    """Seen live: 24 arrows took 29 of 100 HP of a man in ice, then came Double Strafe, which does nothing to him at
    all, and after eight of them he was given up."""
    settings = profile({"attack_skills": [STRAFE_RULE]})
    herb = monster(class_id=what)
    out = plan_once(settings, own=me(sp=400), units=(herb,), skills=(skill(),))
    assert kind(out) is ActionKind.ATTACK, out.reason


def test_for_a_foe_of_a_quest_all_of_the_sp_is_spent() -> None:
    plans = Plans(profile({"attack_skills": [{"skill": "箭雨"}, STRAFE_RULE]}))
    plans.planner._memory.quest.foe = PORING
    seen: dict[str, Any] = {"own": me(sp=20), "units": (monster(class_id=PORING),), "skills": (skill(),)}
    assert args(plans.see(**seen))["skill_id"] == STRAFE
    plans.planner._memory.quest.foe = HORNET
    assert kind(plans.see(**seen)) is ActionKind.ATTACK


def test_the_sp_for_a_foe_goes_into_the_first_blow_that_fits() -> None:
    """Not into the theft before it, nor into the blow for a crowd: with those in front Back Stab kept its 30 %."""
    backstab, menace, stealing = 212, 2284, 50
    rules = [
        {"skill": menace, "sp_above": "60%", "min_safe_hits": 2},
        {"skill": stealing, "sp_above": "10%"},
        {"skill": backstab, "sp_above": "30%"},
        {"skill": STRAFE, "sp_above": "30%"},
    ]
    plans = Plans(profile({"attack_skills": rules, "lock_map": {"max_hostiles": 9}}))
    plans.planner._memory.quest.foe = BAPHOMET
    skills = tuple(replace(skill(n), sp_cost=16) for n in (menace, stealing, backstab, STRAFE))
    foe = monster("1:1", (101, 100), class_id=BAPHOMET, attacking_us=True)
    out = plans.see(units=(foe,), skills=skills, own=me(sp=100, max_sp=640))
    assert args(out)["skill_id"] == backstab, out.reason
    # While that cools down the next one does not take the SP for it.
    cooling = (*skills[:2], replace(skills[2], ready_at_ms=99_000), skills[3])
    out = plans.see(units=(foe,), skills=cooling, own=me(sp=100, max_sp=640), now_ms=2_000)
    assert kind(out) is ActionKind.ATTACK, out.reason


def test_after_a_cast_that_nobody_answered_comes_a_plain_blow() -> None:
    """A request from close by is kept by the server until our next step. When we had been stopped none ever came: five
    casts in ten seconds at the snowman beside a stalker, and 6,000 of its HP gone."""
    backstab, envenom = (replace(skill(n, SkillTarget.ENEMY, range_cells=2), sp_cost=16) for n in (212, 52))
    plans = Plans(profile({"attack_skills": [{"skill": 212}, {"skill": 52}]}))
    foe = monster("1:1", (101, 100), attacking_us=True)
    seen: dict[str, Any] = {"units": (foe,), "skills": (backstab, envenom)}
    first = plans.see(**seen, now_ms=1_000)
    assert args(first)["skill_id"] == 212
    lost = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, "c1", 1_000, **args(first))
    lost = replace(lost, updated_ms=3_100, reason="Timeout: the server did not cast it")
    assert kind(plans.see(**seen, tickets=(lost,), now_ms=3_100)) is ActionKind.ATTACK
    # A blow has landed: it hears us again.
    hit = damage("self", "1:1", 90, at_ms=3_600)
    assert kind(plans.see(**seen, tickets=(lost,), events=(hit,), now_ms=3_700)) is ActionKind.CAST_UNIT


def test_syrups_are_not_drunk_while_the_money_for_the_foe_is_earned() -> None:
    plans = Plans(profile({"recovery_items": [{"item": SYRUP, "sp_below": "20%", "cooldown_sec": 1}]}))
    seen: dict[str, Any] = {"own": me(sp=50, max_sp=640), "bag": (item(SYRUP, 11),)}
    assert args(plans.see(**seen))["item_id"] == SYRUP
    plans = Plans(profile({"recovery_items": [{"item": SYRUP, "sp_below": "20%", "cooldown_sec": 1}]}))
    plans.planner._memory.quest.saves_for = BAPHOMET
    assert kind(plans.see(**seen)) is not ActionKind.USE_ITEM


def test_syrups_are_kept_for_the_foe_and_drunk_early_there() -> None:
    plans = Plans(profile({"recovery_items": [{"item": SYRUP, "sp_below": "20%", "cooldown_sec": 1}]}))
    plans.planner._memory.quest.foe = BAPHOMET
    most = me().max_sp or 0
    seen: dict[str, Any] = {"own": me(sp=most // 10), "bag": (item(SYRUP, 5),)}
    assert kind(plans.see(units=(monster(),), **seen)) is not ActionKind.USE_ITEM
    here = monster("1:1", (101, 100), class_id=BAPHOMET, attacking_us=True)
    out = plans.see(units=(here,), **(seen | {"own": me(sp=most // 2)}))
    assert kind(out) is ActionKind.USE_ITEM and args(out)["item_id"] == SYRUP


@pytest.mark.parametrize(
    ("left", "rule", "drinks"), [(70, {}, True), (80, {}, False), (70, {"boss_drink_below": 0}, False)]
)
def test_around_the_boss_of_a_quest_hp_are_kept_above_what_a_blow_takes(
    left: int, rule: dict[str, int], drinks: bool
) -> None:
    """A Sonic Blow took 60 % of the HP from somebody who waited for 50 % before drinking."""
    wants = {"recovery_items": [{"item": WHITE, "hp_below": "50%", "cooldown_sec": 1}], "job_quests": rule}
    plans, own = Plans(profile(wants)), me(hp=20 * left, max_hp=2_000)
    bag = (item(WHITE, 5),)
    assert kind(plans.see(own=own, bag=bag)) is not ActionKind.USE_ITEM
    plans.planner._memory.quest.foe = BAPHOMET
    assert (kind(plans.see(own=own, bag=bag)) is ActionKind.USE_ITEM) == drinks


def test_on_the_way_to_a_foe_nobody_else_is_fought() -> None:
    settings = profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5}})
    plans = Plans(settings)
    plans.planner._memory.quest.foe = BAPHOMET
    biting, bag = monster("2:1", (99, 100), attacking_us=True), (item(601, 20),)
    out = plans.see(units=(biting,), bag=bag)
    assert kind(out) is ActionKind.USE_ITEM and args(out)["item_id"] == 601, out.reason
    here = plans.see(units=(biting, monster("1:1", (105, 100), class_id=BAPHOMET)), bag=bag)
    assert kind(here) is ActionKind.ATTACK
    assert kind(Plans(settings).see(units=(biting,), bag=bag)) is ActionKind.ATTACK


@pytest.mark.parametrize(("spots", "flies"), [([[150, 42]], False), ([[150, 42], [60, 60]], True)])
def test_what_comes_out_on_one_spot_is_not_looked_for_elsewhere(spots: list[list[int]], flies: bool) -> None:
    """Seen live: four came upon us beside a man in ice, and after the wing we looked for him all over the map."""
    wings = {"enabled": True, "use_wings": True, "keep_wings": 5, "after_sec": 1}
    plans = Plans(profile({"teleport_search": wings, "lock_map": {"waypoints": spots}}))
    plans.planner._memory.quest.sought = frozenset({MAN_IN_ICE})
    bag, biting = (item(601, 20),), monster("2:1", (99, 100), attacking_us=True)
    assert (kind(plans.see(units=(biting,), bag=bag)) is ActionKind.USE_ITEM) is flies
    alone = [plans.see(bag=bag, now_ms=now_ms) for now_ms in range(10_000, 14_000, 500)]
    assert any(kind(out) is ActionKind.USE_ITEM for out in alone) is flies, [out.reason for out in alone]


def test_nobody_flies_on_from_a_foe_that_has_just_come_into_sight() -> None:
    plans = Plans(profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5, "after_sec": 1}}))
    plans.planner._memory.quest.foe = BAPHOMET
    bag, unsure = (item(601, 20),), {"engaged_by_others": None}
    seen: list[Decision] = []
    for now_ms in range(1_000, 5_000, 200):
        units = (monster("1:1", (110, 100), class_id=BAPHOMET, **unsure),) if now_ms >= 1_800 else ()
        seen.append(plans.see(units=units, bag=bag, now_ms=now_ms))
    assert not any(kind(out) is ActionKind.USE_ITEM for out in seen), [out.reason for out in seen]


def test_nor_beside_the_last_few_of_a_kind() -> None:
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5}
    plans = Plans(profile({"teleport_search": flies}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    enough, bag = monster("2:1", (99, 100), class_id=PORING, attacking_us=True), (item(601, 20),)
    out = plans.see(units=(enough,), bag=bag)
    assert kind(out) is ActionKind.USE_ITEM and "別的怪不理" in out.reason
    assert kind(plans.see(units=(enough, monster("1:1", (105, 100), class_id=HORNET)), bag=bag)) is ActionKind.ATTACK
    # Without wings to spare they are struck back at.
    assert kind(plans.see(units=(enough,), bag=(item(601, 5),))) is ActionKind.ATTACK


@pytest.mark.parametrize("healed", [True, False])
def test_who_is_healed_faster_than_we_strike_is_left(healed: bool) -> None:
    """Seen live: a box of 30 HP beside a monster that heals its friends, struck for two and a half minutes."""
    plans = Plans(profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5}}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    box = monster("1:1", (101, 100), class_id=HORNET, attacking_us=True, max_hp=30)
    seen = []
    for blow in range(1, 40):
        now, hp = 1_000 + 500 * blow, 29 - blow % 3 if healed else 30 - blow // 2
        struck = damage("self", "1:1", 1, now, blow)
        seen.append(plans.see(units=(replace(box, hp=hp),), bag=(item(601, 20),), now_ms=now, events=(struck,)))
    assert (ActionKind.USE_ITEM in {kind(out) for out in seen}) is healed, [out.reason for out in seen]


def test_what_the_sought_ones_leave_is_taken_before_we_fly_on(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: four nagas left the crystal, one of 70 in 10,000, and each time a plant struck and it was left."""
    monkeypatch.setattr(progress, "materials", lambda s: frozenset({CRYSTAL}))
    plans = Plans(profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5}}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    striking, bag = monster("2:1", (99, 100), class_id=PORING, attacking_us=True), (item(601, 20),)
    lies = drop("9:1", (102, 100), CRYSTAL)
    out = plans.see(units=(striking,), bag=bag, ground_items=(lies,))
    assert kind(out) is ActionKind.PICK_UP and args(out)["key"] == "9:1", out.reason
    # What belongs to somebody else, and what the quest does not ask for, does not keep us.
    for other in (replace(lies, ours=False), replace(lies, item_id=RED)):
        assert kind(plans.see(units=(striking,), bag=bag, ground_items=(other,))) is ActionKind.USE_ITEM


def test_and_a_moment_is_waited_for_it(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(progress, "materials", lambda s: frozenset({CRYSTAL}))
    plans = Plans(profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5}}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    striking, bag = monster("2:1", (99, 100), class_id=PORING, attacking_us=True), (item(601, 20),)
    sought = monster("1:1", (102, 100), class_id=HORNET)
    assert kind(plans.see(units=(striking, sought), bag=bag, now_ms=1_000)) is ActionKind.ATTACK
    plans.planner._memory.attacking = "1:1"
    plans.see(units=(striking, sought), bag=bag, now_ms=1_200)
    out = plans.see(units=(striking,), bag=bag, now_ms=1_400)
    assert out.intent is None and "掉轉職要的東西" in out.reason, out.reason
    assert kind(plans.see(units=(striking,), bag=bag, now_ms=2_200)) is ActionKind.USE_ITEM


def test_nobody_flies_on_from_a_sought_one_far_off() -> None:
    """Seen live: 14 cells away the line to a naga is not known yet, so it was no target, and the wizard flew on."""
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5, "after_sec": 1}
    plans = Plans(profile({"teleport_search": flies, "combat": {"preferred_distance": 7}}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    far = monster("1:1", (114, 100), class_id=HORNET, in_sight_line=None)
    seen = [plans.see(units=(far,), bag=(item(601, 20),), now_ms=now) for now in range(1_000, 4_000, 200)]
    kinds = {kind(out) for out in seen}
    assert ActionKind.USE_ITEM not in kinds and ActionKind.MOVE_TO in kinds, [out.reason for out in seen]
    # But it is not waited for without end.
    later = [plans.see(units=(far,), bag=(item(601, 20),), now_ms=now) for now in range(4_000, 14_000, 200)]
    assert ActionKind.USE_ITEM in {kind(out) for out in later}


def test_a_hurt_one_that_nobody_is_at_is_ours() -> None:
    """Seen live: a Sonia of 15 HP of 20, left behind by a wing of our own, eight seconds beside it, and flew on."""
    settings = profile({"teleport_search": {"enabled": True, "use_wings": True, "keep_wings": 5, "after_sec": 10}})
    hurt = monster("1:1", (102, 100), class_id=HORNET, engaged_by_others=None, hp=15, max_hp=20)
    stranger = Unit("60:80", UnitKind.PLAYER, (108, 100), party_member=False)
    for others, wanted in (((), {HORNET}), ((stranger,), {HORNET}), ((), {PORING})):
        plans = Plans(settings)
        plans.planner._memory.quest.sought = frozenset(wanted)
        units = (hurt, *others)
        seen = {kind(plans.see(units=units, bag=(item(601, 20),), now_ms=now)) for now in range(1_000, 8_000, 200)}
        assert (ActionKind.ATTACK in seen) is (not others and HORNET in wanted), (others, wanted, seen)


def test_no_long_buffs_where_none_of_the_sought_is() -> None:
    """Seen live: at each place a wizard cast two buffs, two seconds long, and lost 1,900 of 6,400 HP there."""
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5}
    rule = {"skill": "心神凝聚", "use_learned_max": True, "when_status_missing": ["心神凝聚"]}
    plans = Plans(profile({"teleport_search": flies, "buffs": [rule]}))
    seen: dict[str, Any] = {"skills": (skill(FOCUS, SkillTarget.SELF),), "bag": (item(601, 20),)}
    plans.planner._memory.quest.sought = frozenset({HORNET})
    assert kind(plans.see(**seen)) is not ActionKind.CAST_UNIT
    here = plans.see(units=(monster("1:1", (110, 100), class_id=HORNET),), **seen)
    assert args(here)["skill_id"] == FOCUS, here.reason


@pytest.mark.parametrize("wings", [0, 5])
def test_without_a_wing_to_fly_on_a_healer_heals(wings: int) -> None:
    """The walk goes on, and with it the blows: 300 strikes in a row at 15 % HP with all the SP."""
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5}
    rule = {"skill": "心神凝聚", "use_learned_max": True, "when_status_missing": ["心神凝聚"]}
    plans = Plans(profile({"teleport_search": flies, "buffs": [rule]}))
    plans.planner._memory.quest.sought = frozenset({HORNET})
    out = plans.see(skills=(skill(FOCUS, SkillTarget.SELF),), bag=(item(601, wings),) if wings else ())
    assert args(out)["skill_id"] == FOCUS, out.reason


def test_the_crowd_around_a_foe_goes_first() -> None:
    plans = Plans(profile({"lock_map": {"max_hostiles": 5}}))
    plans.planner._memory.quest.foe = BAPHOMET
    foe = monster("1:1", (101, 100), class_id=BAPHOMET, attacking_us=True)
    others = [monster(f"{n}:1", (99, 98 + n), class_id=PORING, attacking_us=True) for n in (2, 3)]
    assert plans.see(units=(foe, others[0])).target_key == "1:1"
    assert plans.see(units=(foe, *others)).target_key in ("2:1", "3:1")
    assert plans.see(units=(foe, others[1])).target_key in ("1:1", "3:1")


def test_from_a_crowd_around_the_foe_we_fly_and_look_for_it_alone() -> None:
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5}
    plans = Plans(profile({"lock_map": {"max_hostiles": 5}, "teleport_search": flies}))
    plans.planner._memory.quest.foe = BAPHOMET
    foe = monster("1:1", (101, 100), class_id=BAPHOMET, attacking_us=True, hp=50_000, max_hp=200_000)
    others = [monster(f"{n}:1", (99, 97 + n), class_id=PORING, attacking_us=True) for n in (2, 3, 4)]
    bag = (item(601, 20),)
    # With wings to get away the foe is struck first, and the others are left.
    assert plans.see(units=(foe, *others[:2]), bag=bag, now_ms=1_000).target_key == "1:1"
    assert plans.see(units=(foe, *others), bag=bag, now_ms=20_000).target_key == "1:1"
    plans.planner._memory.hits = [(20_000, 100_000)]
    late = plans.see(units=(foe, *others), bag=bag, now_ms=20_500)
    assert kind(late) is ActionKind.USE_ITEM and "先飛走" in late.reason
    # Some are kept for the way back to whoever sent us, unless there is no money for more anyway.
    kept = Plans(profile({"teleport_search": flies | {"keep_wings": 25}, "lock_map": {"max_hostiles": 5}}))
    kept.planner._memory.quest.foe = BAPHOMET
    seen: dict[str, Any] = {"units": (foe, *others), "bag": bag}
    kept.see(**seen, own=me(zeny=100_000), now_ms=1_000)
    assert "先飛走" not in kept.see(**seen, own=me(zeny=100_000), now_ms=122_000).reason
    kept.see(**seen, own=me(zeny=1_000), now_ms=123_000)
    assert "先飛走" in kept.see(**seen, own=me(zeny=1_000), now_ms=246_000).reason
    # Nearly dead it is ended where it stands.
    end = replace(foe, hp=9_000)
    assert "先飛走" not in plans.see(units=(end, *others), bag=bag, now_ms=250_000).reason


@pytest.mark.parametrize(("own", "goes"), [({}, False), ({"hp": 200}, True)])
def test_beside_the_foe_six_others_are_no_reason_to_go(own: dict[str, int], goes: bool) -> None:
    """Flown from with 91 % of the HP and 63 of the best potions, and not found again with the wings that were left."""
    flies = {"enabled": True, "use_wings": True, "keep_wings": 5}
    rules = {"lock_map": {"max_hostiles": 6}, "teleport_search": flies, "recovery_items": POTIONS}
    plans = Plans(profile(rules | {"teleport_auto": {"enabled": True, "min_threat_weight": 6}}))
    plans.planner._memory.quest.foe = BAPHOMET
    foe = monster("1:1", (101, 100), class_id=BAPHOMET, attacking_us=True, hp=50_000, max_hp=200_000)
    others = tuple(monster(f"{n}:1", (99, 95 + n), class_id=PORING, attacking_us=True) for n in range(2, 9))
    bag, worst = (item(601, 20), item(WHITE, 60)), (damage("2:1", "self", 100),)
    out = plans.see(own=me(**own), units=(foe, *others), bag=bag, events=worst)
    assert (kind(out) is ActionKind.USE_ITEM and args(out)["item_id"] == 601) is goes, out.reason
    # The same mob alone is flown from.
    plans.planner._memory.quest.foe = HORNET
    out = plans.see(own=me(**own), units=others, bag=bag, events=worst, now_ms=30_000)
    assert args(out)["item_id"] == 601, out.reason


def test_skills_not_learned_are_passed_over_in_order() -> None:
    rules = [{"skill": "箭雨", "min_safe_hits": 3}, STRAFE_RULE]
    out = plan_once(profile({"attack_skills": rules}), units=(monster(),), skills=(skill(),))
    assert args(out)["skill_id"] == STRAFE
    assert skipped(out, "箭雨") == "未學"


def shower_plan(*others: Any, need: int = 3) -> Decision:
    settings = profile(
        {"attack_skills": [{"skill": "箭雨", "min_safe_hits": need}]}, monsters={"ignore_list": ["綠草"]}
    )
    shower = skill(SHOWER, SkillTarget.GROUND, splash_cells=2)
    return plan_once(settings, units=(monster(), *others), skills=(shower,))


def test_an_area_skill_counts_only_safe_hits() -> None:
    near, far = monster("11:1", (104, 101)), monster("12:1", (104, 99))
    good = shower_plan(near, far)
    assert kind(good) is ActionKind.CAST_GROUND and "可命中 3 隻" in good.reason
    assert "少於 3" in skipped(shower_plan(near), "箭雨")


@pytest.mark.parametrize(
    "wrong",
    [
        {"class_id": PLANT},
        {"class_id": None, "name": "?"},
        {"engaged_by_others": True},
        {"engaged_by_others": None},
    ],
)
def test_an_area_skill_is_refused_when_it_would_hit_something_forbidden(wrong: dict[str, Any]) -> None:
    others = [monster(f"{11 + i}:1", (103 + i % 2, 100 + i // 2)) for i in range(4)]
    out = shower_plan(*others, monster("99:1", (103, 101), **wrong), need=1)
    assert kind(out) is ActionKind.ATTACK
    assert "會波及" in skipped(out, "箭雨")


def test_an_area_skill_may_be_placed_so_that_the_forbidden_one_is_spared() -> None:
    out = shower_plan(monster("11:1", (101, 100)), monster("99:1", (105, 100), PLANT), need=2)
    assert kind(out) is ActionKind.CAST_GROUND and args(out)["x"] == 101


def test_range_and_line_of_sight() -> None:
    settings = profile({"attack_skills": [STRAFE_RULE], "combat": {"preferred_distance": 6, "max_distance": 9}})
    far = plan_once(settings, units=(monster(cell=(112, 100)),), skills=(skill(),))
    assert "超過射程" in skipped(far, "二連矢")
    assert args(far) == {"x": 106, "y": 100, "max_steps": 28}
    for seen, why in ((False, "被擋住"), (None, "射線未知")):
        blocked = plan_once(settings, units=(monster(in_sight_line=seen),), skills=(skill(),))
        assert blocked.target_key is None and why in skipped(blocked, "波利")


def test_unknown_cooldown_or_cost_is_not_cast() -> None:
    settings = profile({"attack_skills": [STRAFE_RULE]})
    for broken, why in ((skill(ready_at_ms=None), "冷卻狀態未知"), (skill(sp_cost=None), "消耗")):
        out = plan_once(settings, units=(monster(),), skills=(broken,))
        assert kind(out) is ActionKind.ATTACK and why in skipped(out, "二連矢")


def test_buffs_only_when_missing() -> None:
    rule = {"skill": "心神凝聚", "use_learned_max": True, "sp_above": "25%", "when_status_missing": ["心神凝聚"]}
    settings = profile({"buffs": [rule]})
    focus = skill(FOCUS, SkillTarget.SELF)
    cast = plan_once(settings, skills=(focus,), units=(monster(),))
    assert args(cast) == {"skill_id": FOCUS, "level": 5, "target": "self"}
    assert cast.intent is not None and cast.intent.priority is Priority.BUFF
    assert "已有" in skipped(plan_once(settings, skills=(focus,), own=me(statuses=(3,))), "心神凝聚")
    assert "無法確認" in skipped(plan_once(settings, skills=(focus,), own=me(statuses=None)), "心神凝聚")
    # Nothing says when it would be due again: cast without end is worse than not at all.
    endless = plan_once(profile({"buffs": [{"skill": "心神凝聚"}]}), skills=(focus,))
    assert "不知道什麼時候該放" in skipped(endless, "心神凝聚")


def test_a_step_nearer_when_only_the_slant_keeps_the_skill_from_the_target() -> None:
    """Seen live: nine cells off both ways a skill that reaches nine does not reach. A summoner with 6,475 SP beat a
    monster of 545,000 HP with the staff for a minute."""
    settings = profile({"attack_skills": [STRAFE_RULE], "combat": {"preferred_distance": 9, "max_distance": 9}})
    learned = (skill(range_cells=9),)
    out = plan_once(settings, units=(monster(cell=(109, 109)),), skills=learned, own=me(attack_range=9))
    assert kind(out) is ActionKind.MOVE_TO and "超過射程" in skipped(out, "二連矢")
    near = plan_once(settings, units=(monster(cell=(109, 100)),), skills=learned, own=me(attack_range=9))
    assert args(near)["skill_id"] == STRAFE
    # Without the SP for it nothing is won by going there.
    spent = plan_once(settings, units=(monster(cell=(109, 109)),), skills=learned, own=me(attack_range=9, sp=0))
    assert kind(spent) is ActionKind.ATTACK


def test_a_skill_that_heals_is_due_when_hp_is_low() -> None:
    settings = profile({"buffs": [{"skill": 28, "use_learned_max": True, "hp_below": "60%"}]})
    heal = skill(28, SkillTarget.FRIEND)
    assert args(plan_once(settings, skills=(heal,), own=me(hp=500)))["skill_id"] == 28
    assert "沒有低於" in skipped(plan_once(settings, skills=(heal,), own=me(hp=700)), "28")
    # Low HP says nothing about a skill that does not give it back.
    other = profile({"buffs": [{"skill": "心神凝聚", "hp_below": "60%"}]})
    endless = plan_once(other, skills=(skill(FOCUS, SkillTarget.SELF),), own=me(hp=500))
    assert "不知道什麼時候該放" in skipped(endless, "心神凝聚")


def test_no_backstab_from_the_cell_of_the_monster() -> None:
    settings = profile({"attack_skills": [{"skill": 212, "use_learned_max": True}]})
    learned = (skill(212, SkillTarget.ENEMY, range_cells=1),)
    beside = plan_once(settings, units=(monster(cell=(101, 100)),), skills=learned)
    assert args(beside)["skill_id"] == 212
    on_it = plan_once(settings, units=(monster(cell=(100, 100)),), skills=learned)
    assert kind(on_it) is ActionKind.MOVE_TO and "同一格" in skipped(on_it, "212")
    assert max(abs(args(on_it)["x"] - 100), abs(args(on_it)["y"] - 100)) == 1
    # Without the SP for it there is nothing to step aside for.
    dry = plan_once(settings, units=(monster(cell=(100, 100)),), skills=learned, own=me(sp=0))
    assert kind(dry) is ActionKind.ATTACK
    # And it comes before another skill that would do from here.
    both = profile({"attack_skills": [{"skill": 212, "use_learned_max": True}, {"skill": "施毒"}]})
    known = (*learned, skill(52, SkillTarget.ENEMY, range_cells=2))
    assert kind(plan_once(both, units=(monster(cell=(100, 100)),), skills=known)) is ActionKind.MOVE_TO


def test_with_a_wall_behind_the_monster_it_is_stabbed_from_another_side() -> None:
    """Seen live: three refusals, then three minutes of plain blows beside a shadow of 230,000 HP."""
    plans = Plans(profile({"attack_skills": [{"skill": 212, "use_learned_max": True}, {"skill": "施毒"}]}))
    known = (skill(212, SkillTarget.ENEMY, range_cells=1), skill(52, SkillTarget.ENEMY, range_cells=2))
    seen: dict[str, Any] = {"units": (monster(cell=(101, 100)),), "skills": known}
    stab = args(plans.see(**seen, now_ms=1_000))
    assert stab["skill_id"] == 212
    no = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, "c-1", 1_000, **stab)
    no = replace(no, reason="ServerRefused: cause 0")
    out = plans.see(**seen, now_ms=1_500, tickets=(no,))
    assert kind(out) is ActionKind.MOVE_TO and "背後沒有空位" in out.reason
    x, y = args(out)["x"], args(out)["y"]
    assert (x, y) not in {(100, 100), (102, 100)}
    # From there at once, although the old answer is still listed.
    there = plans.see(**seen, own=me(cell=(x, y)), now_ms=2_500, tickets=(no,))
    assert args(there)["skill_id"] == 212


def test_a_combo_step_cast_on_ourselves_hits_the_target() -> None:
    settings = profile({"attack_skills": [{"skill": "連環全身掌", "use_learned_max": True}]})
    step = (skill(COMBO_B, SkillTarget.SELF, range_cells=2),)
    monk = me(spirits=5)
    out = plan_once(settings, own=monk, units=(monster(cell=(101, 100)),), skills=step)
    assert args(out) == {"skill_id": COMBO_B, "level": 5, "target": "self"}
    far = plan_once(settings, own=monk, units=(monster(cell=(104, 100)),), skills=step)
    assert "超過射程" in skipped(far, "連環全身掌")
    # Neither a reach nor a range: nothing says that it hits anybody.
    still = (skill(COMBO_B, SkillTarget.SELF, range_cells=0),)
    none = plan_once(settings, own=monk, units=(monster(cell=(101, 100)),), skills=still)
    assert "打不到目標" in skipped(none, "連環全身掌")


def test_a_combo_goes_on_only_after_the_step_before_succeeded() -> None:
    settings = profile({"combo_skills": [{"skill": "連環全身掌", "after_skill": "六合拳"}]})
    seen: dict[str, Any] = {"own": me(spirits=5), "units": (monster(),), "skills": (skill(COMBO_B),)}
    plans = Plans(settings)
    assert "還沒看到六合拳成功" in skipped(plans.see(**seen), "連環全身掌")
    done = ticket(
        ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=100, updated_ms=200, skill_id=COMBO_A, level=5
    )
    assert args(plans.see(now_ms=200, **seen, tickets=(done,)))["skill_id"] == COMBO_B
    late = plans.see(now_ms=1_800, **seen)
    assert "時間已過" in skipped(late, "連環全身掌")


def test_nothing_is_sent_while_casting_except_a_potion() -> None:
    settings = profile({"recovery_items": POTIONS})
    assert plan_once(settings, own=me(casting=True), units=(monster(),)).reason == "詠唱中"
    assert plan_once(settings, own=me(casting=None), units=(monster(),)).intent is None
    assert kind(plan_once(settings, own=me(casting=True, hp=300), bag=BAG)) is ActionKind.USE_ITEM


def test_silenced_it_goes_on_with_its_weapon() -> None:
    settings = profile({"attack_skills": [STRAFE_RULE]})
    out = plan_once(settings, own=me(statuses=(885,)), units=(monster(),), skills=(skill(),))
    assert kind(out) is ActionKind.ATTACK and "沉默中" in skipped(out, "二連矢")


def test_one_action_at_a_time() -> None:
    approaching = ticket(ActionKind.CAST_UNIT, TicketState.APPROACHING, skill_id=STRAFE, level=5, target="10:1")
    out = plan_once(profile(), units=(monster(),), skills=(skill(),), open_tickets=(approaching,))
    assert out.intent is None and "等待施法" in out.reason


# --- targets -------------------------------------------------------------------------------------


def test_who_is_left_alone_and_why() -> None:
    rules = {
        "rules": {"瘋兔": {"policy": "retaliate"}, "蜂兵": {"policy": "aggressive_first", "min_base_level": 60}},
        "ignore_list": ["綠草"],
    }
    out = plan_once(
        profile(monsters=rules),
        units=(
            monster("1:1", class_id=PLANT, attacking_us=True),
            monster("2:1", class_id=LUNATIC),
            monster("3:1", class_id=HORNET),
            monster("4:1", engaged_by_others=True),
            monster("5:1", engaged_by_others=None),
            monster("6:1", class_id=None, name="怪東西"),
            monster("7:1", (130, 100)),
            monster("8:1", alive=False),
            monster("9:1", (103, 100), path_cells=999),
        ),
    )
    assert out.target_key is None
    assert "沒有路可以走到牠那裡" in skipped(out, "波利")
    assert skipped(out, "綠草") == "在禁打名單內"
    assert "還沒攻擊" in skipped(out, "瘋兔")
    assert "60" in skipped(out, "蜂兵")
    porings = skipped(out, "波利")
    assert "別人正在打" in porings and "無法確認是不是別人的怪" in porings and "追擊上限" in porings
    assert skipped(out, "怪東西")


def test_hitting_back() -> None:
    rules = {"rules": {"瘋兔": {"policy": "retaliate"}}}
    fought = monster(class_id=LUNATIC, attacking_us=True)
    assert plan_once(profile(monsters=rules), units=(fought,)).target_key == "10:1"
    only_back = profile({"lock_map": {"attack_mode": "retaliate"}})
    assert plan_once(only_back, units=(monster(attacking_us=True),)).target_key == "10:1"
    assert plan_once(only_back, units=(monster(),)).target_key is None
    peace = profile({"lock_map": {"attack_mode": "none"}})
    assert plan_once(peace, units=(monster(attacking_us=True),)).target_key is None


@pytest.mark.parametrize(
    "settings",
    [
        {"config": {"lock_map": {"attack_mode": "retaliate"}}},
        {"monsters": {"rules": {"波利": {"policy": "retaliate"}}}},
    ],
    ids=["the whole plan", "a rule for the kind"],
)
def test_a_fight_that_it_began_is_ended_though_it_cannot_strike(settings: dict[str, Any]) -> None:
    """Frozen or behind a wall of fire it does not strike for ten seconds, and then the game says it is not at us."""
    plans = Plans(profile(settings.get("config"), **{key: value for key, value in settings.items() if key != "config"}))
    at_us = monster(attacking_us=True, hp=100, max_hp=100)
    blow = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, "blow", target="10:1")
    assert kind(plans.see(now_ms=0, units=(at_us,))) is ActionKind.ATTACK
    plans.see(now_ms=100, units=(at_us,), tickets=(blow,), events=(damage("self", "10:1", 90, 100),))
    still = monster(attacking_us=False, engaged_by_others=False, hp=10, max_hp=100)
    out = plans.see(now_ms=10_100, units=(still, monster("20:1", (98, 100))))
    assert out.target_key == "10:1" and kind(out) is ActionKind.ATTACK, out


@pytest.mark.parametrize("others", [True, None], ids=["being fought", "wounded, by whom nobody saw"])
def test_others_may_be_joined_when_allowed(others: bool | None) -> None:
    hurt = monster(engaged_by_others=others, hp=2, max_hp=48)
    free = profile({"lock_map": {"respect_other_parties": False}})
    assert plan_once(free, units=(hurt,)).target_key == "10:1"
    assert plan_once(profile(), units=(hurt,)).target_key is None


def test_an_unresolved_name_on_the_forbidden_list_protects_everything() -> None:
    out = plan_once(profile(monsters={"ignore_list": ["查不到的怪"]}), units=(monster(),))
    assert out.target_key is None and "查不到的怪" in skipped(out, "波利")


def test_two_targets_taking_the_lead_in_turn_do_not_cause_switching() -> None:
    """263 §15. The path counts 25 points over 14 cells: some cells more or less stay below 15."""
    plans = Plans(profile())
    a, b = monster("1:1", (103, 100)), monster("2:1", (97, 100))
    assert plans.see(units=(a, b)).target_key == "1:1"
    for step in range(6):
        closer = monster("2:1", (99 if step % 2 else 93, 100))
        assert plans.see(units=(a, closer)).target_key == "1:1"


def test_a_much_better_target_needs_two_frames_in_a_row() -> None:
    settings = profile({"lock_map": {"max_hostiles": 5}})
    quiet = monster("1:1", (103, 100))
    attacker = monster("2:1", (97, 100), attacking_us=True)
    calm = monster("2:1", (97, 100))
    plans = Plans(settings)
    assert plans.see(units=(quiet, calm)).target_key == "1:1"
    assert plans.see(units=(quiet, attacker)).target_key == "1:1"
    # The lead broke off, so the count starts again.
    assert plans.see(units=(quiet, calm)).target_key == "1:1"
    assert plans.see(units=(quiet, attacker)).target_key == "1:1"
    assert plans.see(units=(quiet, attacker)).target_key == "2:1"
    fixed = Plans(profile({"lock_map": {"allow_target_switch": False}}))
    fixed.see(units=(quiet, calm))
    assert [fixed.see(units=(quiet, attacker)).target_key for _ in range(3)] == ["1:1"] * 3


def test_a_dead_or_vanished_target_is_replaced_at_once() -> None:
    plans = Plans(profile())
    a, b = monster("1:1"), monster("2:1", (96, 100))
    plans.see(units=(a, b))
    assert plans.see(units=(b,)).target_key == "2:1"


def test_ties_go_to_the_lower_key_whatever_the_order() -> None:
    a, b = monster("9:1", (103, 100)), monster("10:1", (97, 100))
    assert plan_once(profile(), units=(a, b)).target_key == "9:1"
    assert plan_once(profile(), units=(b, a)).target_key == "9:1"


def test_the_order_of_the_settings_decides_between_equals() -> None:
    order = {"priority_order": ["蜂兵", "@others", "波利"]}
    units = (monster("1:1"), monster("2:1", (97, 100), HORNET), monster("3:1", (100, 103), LUNATIC))
    assert plan_once(profile(monsters=order), units=units).target_key == "2:1"
    assert plan_once(profile(monsters=order), units=(units[0], units[2])).target_key == "3:1"


def test_the_same_key_on_another_map_is_another_monster() -> None:
    """263 §15: after a map change unit ids come again and the bag is in another order."""
    settings = profile({"recovery_items": POTIONS})
    plans = Plans(settings)
    weak = monster("1:1", (110, 100))
    plans.see(units=(weak, monster("2:1", (111, 100))))
    plans.see(units=(weak,), events=tuple(damage("self", "1:1", 0, seq=i, miss=True) for i in range(7)))
    new = Epochs(session=1, map=2, control=1)
    # Seven misses before the change and one after do not add up to eight.
    out = plans.see(units=(monster("2:1"), weak), epochs=new, events=(damage("self", "1:1", 0, seq=9, miss=True),))
    assert out.target_key == "2:1"
    assert skipped(out, "波利") == ""
    moved = plans.see(own=me(hp=300), epochs=new, bag=(item(RED, 5, 1), item(WHITE, 5, 9)))
    assert args(moved)["index"] == 9


def test_a_caster_too_loaded_to_get_sp_back_does_not_walk_on() -> None:
    """A wizard with 100 white potions: SP never comes back, and the round only finds more monsters to be beaten by."""
    sit = {"sit_auto": {"enabled": True, "sp_enter": "20%", "sp_exit": "60%"}, "lock_map": {"waypoints": [[110, 100]]}}
    heavy = me(sp=50, max_sp=1_000, weight=7_100)
    caster = {**sit, "combat": {"basic_attack_fallback": False}}
    out = plan_once(profile(caster), own=heavy)
    assert out.halt == "overweight" and "71%" in out.reason
    # With a weapon to fight on with, or something to drink, there is no reason to stop.
    assert plan_once(profile(sit), own=heavy).halt is None
    drink = {**caster, "recovery_items": [{"item": "紅色藥水", "sp_below": "1%"}]}
    assert plan_once(profile(drink), own=heavy, bag=(item(RED, 5, 1),)).halt is None


def test_a_target_that_no_cast_ever_reaches_is_given_up() -> None:
    """A flying kick across a gap: cast, confirmed, and no blow at all. It went on until the potions ran out."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {"units": (monster(cell=(105, 100), attacking_us=True),), "skills": (skill(),)}

    def cast(number: int, *events: Any) -> Any:
        done = ticket(
            ActionKind.CAST_UNIT, TicketState.CONFIRMED, f"c-{number}", number * 1_000, target="10:1", skill_id=46
        )
        return plans.see(**seen, now_ms=number * 1_000 + 500, tickets=(done,), events=events)

    for number in range(1, 8):
        assert cast(number).target_key == "10:1"
    # One that lands starts the count again, whether it is told before the ticket or with it.
    assert cast(8, damage("self", "10:1", 50)).target_key == "10:1"
    for number in range(9, 16):
        assert cast(number).target_key == "10:1"
    out = cast(16)
    assert out.target_key is None and "8 次沒有命中" in skipped(out, "波利")


def test_a_target_the_server_answers_no_cast_at_is_given_up_sooner() -> None:
    """The server had it behind a tree, the client one cell beside: eleven casts and half a minute for nothing."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {"units": (monster(cell=(105, 100)),), "skills": (skill(),)}
    for number in range(1, 4):
        lost = ticket(
            ActionKind.CAST_UNIT, TicketState.REJECTED, f"c-{number}", number * 9_000, target="10:1", skill_id=46
        )
        lost = replace(lost, reason="Timeout: the server did not cast it")
        out = plans.see(**seen, now_ms=number * 9_000 + 2_000, tickets=(lost,))
        assert (out.target_key == "10:1") is (number < 3)
    assert "沒有命中" in skipped(out, "波利")


def test_a_target_that_is_never_hit_is_given_up() -> None:
    plans = Plans(profile())
    unit = monster()
    plans.see(units=(unit,))
    misses = tuple(damage("self", "10:1", 0, seq=i, miss=True) for i in range(8))
    out = plans.see(units=(unit,), events=misses)
    assert out.target_key is None and "8 次沒有命中" in skipped(out, "波利")
    # It stands beside us and beats us: hitting back is better than standing still.
    at_us = monster(cell=(101, 100), attacking_us=True)
    assert plans.see(units=(at_us,)).target_key == "10:1"
    # But anybody else goes first.
    assert plans.see(units=(at_us, monster("11:1", (103, 100)))).target_key == "11:1"


def test_an_attack_is_not_asked_for_again_while_it_goes_on() -> None:
    plans = Plans(profile())
    unit = monster()
    assert kind(plans.see(units=(unit,))) is ActionKind.ATTACK
    started = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1", updated_ms=100)
    on = plans.see(units=(unit,), tickets=(started,), events=(damage("self", "10:1"),))
    assert on.intent is None and "持續攻擊" in on.reason
    assert plans.see(now_ms=2_000, units=(unit,), events=(damage("self", "10:1", at_ms=2_000),)).intent is None
    # No blow for a while: it must have stopped.
    assert kind(plans.see(now_ms=5_100, units=(unit,))) is ActionKind.ATTACK


def test_an_attack_on_something_now_forbidden_is_stopped() -> None:
    plans = Plans(profile())
    started = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    plans.see(units=(monster(),), tickets=(started,))
    out = plans.see(units=(monster(engaged_by_others=True),))
    assert kind(out) is ActionKind.STOP_ATTACK and "別人正在打" in out.reason


# --- ammunition, loot, weight --------------------------------------------------------------------

BOW = {"combat": {"preferred_distance": 6, "auto_ammo": ["銀箭", "箭矢"]}}


def test_ammunition_runs_out() -> None:
    settings = profile(BOW)
    empty = me(ammo_item_id=0)
    change = plan_once(settings, own=empty, bag=(item(ARROW, 7),), units=(monster(),))
    assert kind(change) is ActionKind.EQUIP_AMMO and args(change)["item_id"] == ARROW
    assert skipped(change, "銀箭") == "背包沒有"
    assert plan_once(settings, own=empty, bag=(), units=(monster(),)).halt == "no_supply"
    unknown = plan_once(settings, own=me(ammo_item_id=None), units=(monster(),))
    assert unknown.intent is None and unknown.halt is None
    assert args(plan_once(settings, own=empty, bag=(item(ARROW), item(SILVER))))["item_id"] == SILVER


@pytest.mark.parametrize("point", [None, [120, 100]])
def test_an_empty_bow_does_not_hit_back(point: list[int] | None) -> None:
    """The server lets nobody shoot with no arrow on: it stood there and drew an empty bow until it was dead."""
    beaten: dict[str, Any] = {
        "own": me(ammo_item_id=0),
        "bag": (item(FLY_WING, 3),),
        "units": (monster(cell=(101, 100), attacking_us=True),),
    }
    away = {"lock_map": {"retreat_point": point}} if point else {}
    left = plan_once(profile(BOW | away), **beaten)
    if point:
        assert kind(left) is ActionKind.MOVE_TO
        # Once there it is the player's.
        beaten["own"] = me(cell=(120, 100), ammo_item_id=0)
        left = plan_once(profile(BOW | away), **beaten)
    assert left.halt == "no_supply" and "彈藥用完" in left.reason
    flown = plan_once(profile(BOW | away | {"teleport_auto": {"enabled": True}}), **beaten)
    assert kind(flown) is ActionKind.USE_ITEM and args(flown)["item_id"] == FLY_WING


def test_the_first_kind_of_ammunition_we_have_is_used() -> None:
    """The order of the list is what the player likes best. Before, it was only looked at with nothing on."""
    settings, on = profile(BOW), {"units": (monster(),)}
    both = (item(ARROW, 300, 1), item(SILVER, 300, 2))
    change = plan_once(settings, own=me(ammo_item_id=ARROW), bag=both, **on)
    assert kind(change) is ActionKind.EQUIP_AMMO and args(change)["item_id"] == SILVER
    assert kind(plan_once(settings, own=me(ammo_item_id=SILVER), bag=both, **on)) is ActionKind.ATTACK
    assert kind(plan_once(settings, own=me(ammo_item_id=ARROW), bag=both[:1], **on)) is ActionKind.ATTACK
    # Something else is on that the list does not name: what it names is preferred, but nothing is better than nothing.
    fire = item(1752, 300, 3)
    assert args(plan_once(settings, own=me(ammo_item_id=1752), bag=(*both, fire), **on))["item_id"] == SILVER
    assert kind(plan_once(settings, own=me(ammo_item_id=1752), bag=(fire,), **on)) is ActionKind.ATTACK


def test_no_changing_of_ammunition_back_and_forth() -> None:
    settings, on = profile(BOW), {"units": (monster(),)}
    picked_up = (item(ARROW, 300, 1), item(SILVER, 3, 2))
    # A few that a monster dropped are shot when the others are gone; what is on already is shot to the last one.
    assert kind(plan_once(settings, own=me(ammo_item_id=ARROW), bag=picked_up, **on)) is ActionKind.ATTACK
    assert kind(plan_once(settings, own=me(ammo_item_id=SILVER), bag=picked_up, **on)) is ActionKind.ATTACK
    assert args(plan_once(settings, own=me(ammo_item_id=0), bag=picked_up, **on))["item_id"] == SILVER
    # Refused: on with the kind that is on.
    plans, both = Plans(settings), (item(ARROW, 300, 1), item(SILVER, 300, 2))
    no = ticket(ActionKind.EQUIP_AMMO, TicketState.REJECTED, item_id=SILVER)
    assert kind(plans.see(own=me(ammo_item_id=ARROW), bag=both, tickets=(no,), **on)) is ActionKind.ATTACK


def test_ammunition_only_some_skills_need() -> None:
    settings = profile({"combat": {**BOW["combat"], "ammo_optional": True}})
    empty = me(ammo_item_id=0)
    out = plan_once(settings, own=empty, bag=(), units=(monster(),))
    assert kind(out) is ActionKind.ATTACK and skipped(out, "箭矢") == "背包沒有"
    assert kind(plan_once(settings, own=empty, bag=(item(ARROW, 7),), units=(monster(),))) is ActionKind.EQUIP_AMMO


def test_ammunition_that_cannot_be_put_on_is_not_called_used_up() -> None:
    plans = Plans(profile(BOW))
    refused = ticket(ActionKind.EQUIP_AMMO, TicketState.REJECTED, item_id=ARROW)
    empty = me(ammo_item_id=0)
    out = plans.see(own=empty, bag=(item(ARROW, 7),), units=(monster(),), tickets=(refused,))
    assert out.halt == "no_supply" and "背包有箭矢，但裝不上" in out.reason


def test_a_skill_that_needs_another_weapon_waits_for_that_weapon() -> None:
    """Pierce with a two-handed sword: the server refused it again and again for a whole boss fight."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    archer = me(ammo_item_id=1750)
    seen: dict[str, Any] = {"own": archer, "units": (monster(cell=(105, 100)),), "skills": (skill(),)}
    sword, spear = item(990001, 1, index=3), item(990002, 1, index=4)  # not in our tables
    in_hand = {"equipped": True, "worn_in": 34}
    refused = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, "c-1", 1_000, target="10:1", skill_id=46)
    refused = replace(refused, reason="ServerRefused: cause 6")
    arrows = item(1750, 100)
    with_sword = (replace(sword, **in_hand), spear, arrows)
    for now in (1_500, 30_000, 300_000):
        out = plans.see(**seen, bag=with_sword, now_ms=now, tickets=(refused,) if now < 60_000 else ())
        assert out.intent is None or out.intent.kind is not ActionKind.CAST_UNIT
        assert "換武器" in skipped(out, "二連矢")
    # The old answer is still listed when the spear is in our hands.
    out = plans.see(**seen, bag=(sword, replace(spear, **in_hand), arrows), now_ms=301_000, tickets=(refused,))
    assert out.intent is not None and out.intent.kind is ActionKind.CAST_UNIT


def test_a_blow_that_is_never_answered_does_not_hold_back_the_skills() -> None:
    """Asked for in the delay after a skill, it stayed without an answer: 15 seconds of only drinking potions."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {"units": (monster(cell=(105, 100)),), "skills": (skill(),)}
    sent = replace(ticket(ActionKind.ATTACK, TicketState.SENT, "a-1", 1_000, target="10:1"), updated_ms=1_100)
    waiting = plans.see(**seen, now_ms=2_000, open_tickets=(sent,))
    assert waiting.intent is None and "攻擊的結果" in waiting.reason
    out = plans.see(**seen, now_ms=4_200, open_tickets=(sent,))
    assert kind(out) is ActionKind.CAST_UNIT
    # On the way to the monster it takes as long as it takes.
    walking = replace(sent, state=TicketState.APPROACHING)
    assert plans.see(**seen, now_ms=8_000, open_tickets=(walking,)).intent is None


def test_ammunition_refused_again_and_again_is_asked_for_less_and_less() -> None:
    plans = Plans(profile({"combat": {**BOW["combat"], "ammo_optional": True}}))
    asked = []
    for now in range(0, 120_000, 1_000):
        old = [t for t in asked if t.created_ms == now - 1_000]
        out = plans.see(now_ms=now, own=me(ammo_item_id=0), bag=(item(ARROW, 7),), tickets=tuple(old))
        if kind(out) is ActionKind.EQUIP_AMMO:
            asked.append(ticket(ActionKind.EQUIP_AMMO, TicketState.REJECTED, f"t-{now}", now, item_id=ARROW))
    assert 3 <= len(asked) <= 8


def test_the_weapon_comes_before_its_ammunition() -> None:
    bow = {**BOW, "equip_rules": [{"name": "弓", "right_hand": 1704}]}
    out = plan_once(profile(bow), own=me(ammo_item_id=0), bag=(item(ARROW, 7), item(1704, 1, 9)), units=(monster(),))
    assert kind(out) is ActionKind.EQUIP


def test_without_a_target_only_what_does_not_depend_on_one_is_put_on() -> None:
    usual, for_fire = {"name": "弓", "right_hand": 1704}, {"name": "火", "right_hand": 1705, "target_elements": ["火"]}
    bag = (item(1704, 1, 9), item(1705, 1, 10))
    assert args(plan_once(profile({"equip_rules": [usual, for_fire]}), bag=bag))["item_id"] == 1704
    assert kind(plan_once(profile({"equip_rules": [for_fire, usual]}), bag=bag)) is not ActionKind.EQUIP


def test_loot_after_the_fight_not_during_it() -> None:
    plans = Plans(profile())
    unit = monster()
    plans.see(units=(unit,))
    started = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    during = plans.see(units=(unit,), ground_items=(drop(),), tickets=(started,))
    assert during.intent is None and "打完再撿" in skipped(during, "撿物")
    after = plans.see(units=(monster("11:1"),), ground_items=(drop(),))
    assert args(after) == {"key": "d:1", "item_id": 909, "amount": 1}


def test_loot_where_an_arrow_killed_comes_before_the_next_fight() -> None:
    """What a bow kills falls as far away as the bow shoots, and further when we stepped back meanwhile."""
    plans = Plans(profile({"combat": {"preferred_distance": 6}}))
    out = plans.see(units=(monster("11:1", cell=(103, 100)),), ground_items=(drop(cell=(110, 100)),))
    assert kind(out) is ActionKind.PICK_UP


def test_a_short_wait_for_the_drop() -> None:
    plans = Plans(profile())
    plans.see(units=(monster(), monster("11:1")))
    died = GameEvent(1, "Death", 100, "10:1", {"by": "self"})
    assert "等掉落物" in plans.see(units=(monster("11:1"),), events=(died,)).reason
    assert kind(plans.see(now_ms=400, units=(monster("11:1"),))) is ActionKind.ATTACK


def test_no_new_fight_between_the_fall_and_the_news_of_it() -> None:
    """The unit is gone a fifth of a second before its death is told: long enough to shoot at the next one."""
    plans = Plans(profile())
    other = monster("11:1", cell=(103, 100))
    fighting = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    plans.see(units=(monster(), other), tickets=(fighting,), events=(damage("self", "10:1"),))
    gone = plans.see(now_ms=100, own=me(cell=(101, 100)), units=(other,))
    assert gone.intent is None and "倒下" in gone.reason
    died = GameEvent(1, "Death", 300, "10:1", {})
    assert "等掉落物" in plans.see(now_ms=300, own=me(cell=(101, 100)), units=(other,), events=(died,)).reason
    # Only walked out of sight: no news, and on with the next one.
    away = Plans(profile())
    away.see(units=(monster(), other), tickets=(fighting,), events=(damage("self", "10:1"),))
    away.see(now_ms=100, units=(other,))
    assert args(away.see(now_ms=600, units=(other,))) == {"target": "11:1"}


def test_what_a_kill_left_comes_before_the_one_that_hits_us() -> None:
    """The user's archer went for the next monster while the last one's drops lay there, for as long as any hit it."""
    plans = Plans(profile())
    biter = monster("11:1", cell=(101, 100), attacking_us=True)
    fighting = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    plans.see(units=(monster(cell=(106, 100)), biter), tickets=(fighting,), events=(damage("self", "10:1"),))
    died = GameEvent(1, "Death", 100, "10:1", {})
    waits = plans.see(now_ms=100, units=(biter,), events=(died,))
    assert waits.intent is None and "等掉落物" in waits.reason
    old = drop("d:9", (100, 95))
    out = plans.see(now_ms=200, units=(biter,), ground_items=(old, drop(cell=(107, 101))))
    assert args(out)["key"] == "d:1" and "只撿剛打倒的" in skipped(out, "撿物")
    # Nothing of that kill is left: now the one at us.
    assert args(plans.see(now_ms=600, units=(biter,), ground_items=(old,))) == {"target": "11:1"}


def test_a_drop_that_is_not_wanted_does_not_cut_the_wait_short() -> None:
    plans = Plans(profile())
    plans.see(units=(monster(), monster("11:1")))
    died = GameEvent(1, "Death", 100, "10:1", {})
    out = plans.see(now_ms=100, units=(monster("11:1"),), events=(died,), ground_items=(drop("d:8", ours=False),))
    assert "等掉落物" in out.reason


def test_an_archer_walks_to_the_kill_while_waiting_for_the_drop() -> None:
    plans = Plans(profile({"combat": {"preferred_distance": 9}}))
    fighting = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    plans.see(units=(monster(cell=(108, 100)),), tickets=(fighting,), events=(damage("self", "10:1"),))
    gone = plans.see(now_ms=100)
    assert args(gone) == {"x": 108, "y": 100} and "倒下" in gone.reason
    going = ticket(ActionKind.MOVE_TO, **args(gone))
    died = GameEvent(1, "Death", 300, "10:1", {})
    under_way = plans.see(now_ms=300, own=me(cell=(102, 100)), open_tickets=(going,), events=(died,))
    assert under_way.intent is None and "走向掉落的地方" in under_way.reason
    seen = plans.see(now_ms=400, own=me(cell=(103, 100)), open_tickets=(going,), ground_items=(drop(cell=(108, 101)),))
    assert kind(seen) is ActionKind.PICK_UP
    # Not with something at us.
    held = Plans(profile({"combat": {"preferred_distance": 9}}))
    biter = monster("11:1", (101, 100), attacking_us=True)
    held.see(units=(monster(cell=(108, 100)), biter), tickets=(fighting,), events=(damage("self", "10:1"),))
    assert held.see(now_ms=100, units=(biter,)).intent is None


def test_whose_the_drop_is_may_be_told_after_it_lies_there() -> None:
    plans = Plans(profile())
    other = monster("11:1")
    plans.see(units=(monster(), other))
    died = GameEvent(1, "Death", 100, "10:1", {"by": "self"})
    unknown = drop(ours=None)
    plans.see(now_ms=100, units=(other,), events=(died,), ground_items=(unknown,))
    later = plans.see(now_ms=550, units=(other,), ground_items=(unknown,))
    assert later.intent is None and "是誰的" in later.reason
    assert kind(plans.see(now_ms=600, units=(other,), ground_items=(drop(),))) is ActionKind.PICK_UP
    assert kind(plans.see(now_ms=750, units=(other,), ground_items=(unknown,))) is ActionKind.ATTACK


def test_a_fight_begun_is_ended_before_a_better_one() -> None:
    plans = Plans(profile())
    first = monster(cell=(108, 100))
    begun = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target="10:1")
    plans.see(units=(first,), tickets=(begun,), events=(damage("self", "10:1"),))
    for index in range(4):
        seen = plans.see(now_ms=200 + 100 * index, units=(first, monster("11:1", (101, 100), HORNET)))
        assert seen.target_key == "10:1"
    # The first leaves us alone, the other one does not.
    biter = monster("11:1", (101, 100), HORNET, attacking_us=True)
    keys = [plans.see(now_ms=700 + 100 * n, units=(first, biter)).target_key for n in range(3)]
    assert keys[-1] == "11:1"


@pytest.mark.parametrize(
    ("found", "own", "why"),
    [
        (drop(ours=False), me(), "別人的"),
        (drop(ours=None), me(), "無法確認"),
        (drop(cell=(113, 100)), me(), "超過 12 格"),
        (drop(unit_weight=None), me(), "重量未知"),
        (drop(unit_weight=1700), me(weight=7400), "74% → 91%"),
        (drop(item_id=RED), me(), "不撿清單"),
    ],
)
def test_what_is_left_lying(found: Any, own: Any, why: str) -> None:
    settings = profile(items={"pickup": {"skip_items": ["紅色藥水"]}})
    out = plan_once(settings, own=own, ground_items=(found,), bag=())
    assert kind(out) is not ActionKind.PICK_UP
    assert why in skipped(out, "傑勒比結晶")


def test_full_bag_and_giving_up_on_a_drop() -> None:
    full = tuple(item(5000 + i, 1, i + 1) for i in range(97))
    assert "只剩 3 格" in skipped(plan_once(profile(), ground_items=(drop(),), bag=full), "傑勒比結晶")
    stacked = plan_once(profile(), ground_items=(drop(),), bag=(*full[:-1], item(909, 1, 97)))
    assert kind(stacked) is ActionKind.PICK_UP
    plans = Plans(profile())
    tried = ticket(ActionKind.PICK_UP, TicketState.CANCELLED, key="d:1", item_id=909)
    assert kind(plans.see(ground_items=(drop(),), tickets=(tried,))) is ActionKind.PICK_UP
    assert "3 秒還拿不到" in skipped(plans.see(now_ms=3_000, ground_items=(drop(),)), "傑勒比結晶")


def test_cards_first() -> None:
    settings = profile(items={"pickup": {"priority_categories": ["card"]}})
    card = drop("d:9", (104, 100), 4001, category="card", name="波利卡片")
    assert args(plan_once(settings, ground_items=(drop(), card)))["key"] == "d:9"


def test_overweight_ends_the_run() -> None:
    assert plan_once(profile(), own=me(weight=9000), units=(monster(),)).halt == "overweight"
    town = profile({"town_service": {"enabled": True, "return_weight_pct": 65}})
    assert plan_once(town, own=me(weight=6500)).halt == "overweight"
    supplies = profile({"town_service": {"enabled": True}}, items={"supplies": {"紅色藥水": {"min": 15}}})
    assert plan_once(supplies, bag=(item(RED, 14),)).halt == "no_supply"


# --- walking -------------------------------------------------------------------------------------

ROUND = {"lock_map": {"waypoints": [[110, 100], [110, 110]]}}


def test_the_round_goes_from_point_to_point() -> None:
    plans = Plans(profile(ROUND))
    first = plans.see()
    assert args(first) == {"x": 110, "y": 100, "max_steps": 60} and "第 1／2" in first.reason
    walking = ticket(ActionKind.MOVE_TO, x=110, y=100)
    assert plans.see(own=me(cell=(101, 100)), open_tickets=(walking,)).intent is None
    assert args(plans.see(own=me(cell=(109, 100)))) == {"x": 110, "y": 110, "max_steps": 60}
    # Back at the first after the last.
    assert args(plans.see(own=me(cell=(110, 109)))) == {"x": 110, "y": 100, "max_steps": 60}


def test_points_outside_the_area_are_left_out() -> None:
    area = {"center": [100, 100], "radius": [12, 12], "waypoints": [[140, 100], [110, 110], [100, 60]]}
    plans = Plans(profile({"lock_map": area}))
    for _ in range(3):
        out = plans.see()
        assert args(out) == {"x": 110, "y": 110, "max_steps": 60}
    assert "活動範圍外" in skipped(plans.see(own=me(cell=(110, 110))), "路點 3")


def test_the_next_step_is_asked_for_before_the_last_one_ends() -> None:
    plans = Plans(profile({"lock_map": {"waypoints": [[190, 100]]}}))
    first = plans.see()
    going = ticket(ActionKind.MOVE_TO, **args(first))
    assert plans.see(now_ms=300, own=me(cell=(120, 100)), open_tickets=(going,)).intent is None
    assert args(plans.see(now_ms=600, own=me(cell=(137, 100)), open_tickets=(going,)))["x"] == 177


def test_long_steps_only_where_there_is_nothing_to_keep_out_of() -> None:
    portal = Unit("7:1", UnitKind.WARP, (120, 118))
    out = plan_once(profile({"lock_map": {"waypoints": [[140, 100]]}}), units=(portal,))
    assert args(out) == {"x": 114, "y": 100}
    zone = {"waypoints": [[140, 100]], "avoid_zones": [{"center": [120, 130], "radius": 5}]}
    assert args(plan_once(profile({"lock_map": zone}))) == {"x": 114, "y": 100}


def test_the_round_begins_with_the_nearest_point() -> None:
    points = {"map": "prt_fild08", "waypoints": [[200, 200], [110, 110], [50, 50]]}
    plans = Plans(profile({"lock_map": points}))
    assert args(plans.see())["x"] == 110
    # Flown elsewhere on the same map.
    far = plans.see(now_ms=2_000, own=me(cell=(60, 60)), epochs=Epochs(session=1, map=2, control=1))
    assert args(far)["x"] == 50


def test_with_only_a_map_it_goes_all_over_it() -> None:
    plans, cell, been = Plans(profile({"lock_map": {"map": "prt_fild08"}})), (100, 100), {(100, 100)}
    wall, refused, now = 160, 0, 0
    old: tuple[Ticket, ...] = ()
    for step in range(60):
        out = plans.see(now_ms=now, own=me(cell=cell), tickets=old)
        assert kind(out) is ActionKind.MOVE_TO, out.reason
        goal = args(out)["x"], args(out)["y"]
        if not (40 <= goal[0] <= wall and 40 <= goal[1] <= wall):
            refused, now = refused + 1, now + 50
            no = ticket(ActionKind.MOVE_TO, TicketState.REJECTED, f"m-{step}", now - 50, **args(out))
            old = (replace(no, reason="NoPath"),)
            continue
        old, cell, now = (), goal, now + 4_000
        been.add(cell)
    assert refused < 30, refused
    for corner in ((50, 50), (150, 50), (50, 150), (150, 150)):
        assert any(max(abs(x - corner[0]), abs(y - corner[1])) <= 30 for x, y in been), (corner, been)


def test_nowhere_to_go_with_only_a_map() -> None:
    plans, out, old = Plans(profile({"lock_map": {"map": "prt_fild08"}})), None, ()
    for step in range(100):
        out = plans.see(now_ms=step * 50, tickets=old)
        if out.halt:
            break
        no = ticket(ActionKind.MOVE_TO, TicketState.REJECTED, f"m-{step}", step * 50, **args(out))
        old = (replace(no, reason="NoPath"),)
    assert out is not None and out.halt == "stuck"


def test_long_ways_are_cut_and_shortened_when_refused() -> None:
    plans = Plans(profile({"lock_map": {"waypoints": [[150, 100]]}}))
    assert args(plans.see()) == {"x": 140, "y": 100, "max_steps": 60}
    # The client cannot lead there either.
    no = ticket(ActionKind.NAVIGATE, TicketState.REJECTED, "n", map="prt_fild08", x=150, y=100, max_zeny=0)
    plans.see(tickets=(replace(no, reason="NoPath"),))
    for number, x in enumerate((107, 103, 101)):
        refused = ticket(
            ActionKind.MOVE_TO, TicketState.REJECTED, f"m-{number}", created_ms=number * 100, x=0, y=number
        )
        assert args(plans.see(tickets=(refused,))) == {"x": x, "y": 100}


def test_no_way_on_ends_after_a_few_tries() -> None:
    """263 §15: nowhere to walk has a clear reason and a limited number of tries."""
    plans = Plans(profile(ROUND))
    halted, out = None, plans.see()
    for number in range(1, 30):
        assert out.intent is not None
        refused = ticket(
            out.intent.kind, TicketState.REJECTED, f"m-{number}", created_ms=number * 100, **out.intent.args
        )
        out = plans.see(tickets=(refused,), now_ms=number * 100)
        if out.halt:
            halted = number
            break
    assert halted is not None and halted <= 16
    assert out.halt == "stuck"


def test_the_client_leads_where_a_straight_line_ends_at_a_wall() -> None:
    plans = Plans(profile({"lock_map": {"map": "prt_fild08", "waypoints": [[140, 100], [100, 140]]}}))
    for number in range(2):
        no = ticket(ActionKind.MOVE_TO, TicketState.REJECTED, f"m-{number}", created_ms=number * 100, x=0, y=number)
        out = plans.see(tickets=(no,), now_ms=number * 100)
    # To the same point, without creeping up to the wall a cell at a time.
    assert out.intent is not None and out.intent.kind is ActionKind.NAVIGATE
    assert args(out) == {"map": "prt_fild08", "x": 140, "y": 100, "max_zeny": 0}
    going = ticket(ActionKind.NAVIGATE, created_ms=400, **args(out))
    led = plans.see(now_ms=500, open_tickets=(going,))
    assert led.intent is None and "由導航帶路" in led.reason
    # A monster on the way ends the journey first.
    met = plans.see(now_ms=600, open_tickets=(going,), units=(monster(cell=(101, 100)),))
    assert met.intent is not None and met.intent.kind is ActionKind.CANCEL_NAVIGATION
    assert plans.see(now_ms=700, units=(monster(cell=(101, 100)),)).target_key is not None


def test_no_progress_counts_like_a_refusal() -> None:
    plans = Plans(profile({"lock_map": {"waypoints": [[140, 100]]}}))
    walking = ticket(ActionKind.MOVE_TO, x=114, y=100)
    assert plans.see(now_ms=1_400, open_tickets=(walking,)).intent is None
    # The first frame set the last movement to 1400.
    out = plans.see(now_ms=2_900, open_tickets=(walking,))
    assert kind(out) is ActionKind.NAVIGATE and args(out)["x"] == 140


def test_places_to_keep_out_of() -> None:
    zone = {"avoid_zones": [{"center": [105, 100], "radius": 1}], **ROUND["lock_map"]}
    out = plan_once(profile({"lock_map": zone}))
    assert args(out) == {"x": 110, "y": 110} and "禁入區" in skipped(out, "路點 1")
    inside = plan_once(profile({"lock_map": zone}), units=(monster(cell=(105, 101)),))
    assert inside.target_key is None and "禁入區" in skipped(inside, "波利")
    small = profile({"lock_map": {"center": [100, 100], "radius": [2, 2]}})
    assert "活動範圍外" in skipped(plan_once(small, units=(monster(),)), "波利")


def test_stepping_back_from_what_is_too_close() -> None:
    settings = profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}})
    plans = Plans(settings)
    close = monster(cell=(101, 100), attacking_us=True)
    back = plans.see(units=(close,))
    assert kind(back) is ActionKind.MOVE_TO and args(back)["x"] == 95
    walking = ticket(ActionKind.MOVE_TO, **args(back))
    assert plans.see(units=(close,), open_tickets=(walking,)).intent is None
    # Then there is time for a shot, even when it has caught up.
    arrived = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, **args(back))
    shot = plans.see(own=me(cell=(95, 100)), units=(monster(cell=(96, 100), attacking_us=True),), tickets=(arrived,))
    assert kind(shot) is ActionKind.ATTACK


@pytest.mark.parametrize("known", [True, False])
def test_no_stepping_back_from_what_has_had_enough(known: bool) -> None:
    """Seen live 80 times of 97: the monster had its last blow, and the archer still ran from it and back again."""
    plans = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    if not known:
        # What one of its kind can take was seen at another one.
        plans.see(units=(monster("9:1", (120, 100), hp=60, max_hp=60),))
    close = monster(cell=(101, 100), attacking_us=True, max_hp=60 if known else None)
    blows = (damage("self", "10:1", 35), damage("self", "10:1", 30, seq=2))
    out = plans.see(units=(close,), events=blows)
    assert kind(out) is not ActionKind.MOVE_TO
    alive = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    assert kind(alive.see(units=(replace(close, max_hp=66),), events=blows)) is ActionKind.MOVE_TO


@pytest.mark.parametrize(
    ("what", "beside_it", "goes_on"), [(MAN_IN_ICE, False, True), (MAN_IN_ICE, True, False), (HORNET, False, False)]
)
def test_a_block_that_was_begun_with_is_nobodys_when_nobody_is_here(what: int, beside_it: bool, goes_on: bool) -> None:
    """Seen live: he had 71 of 100 HP left, nobody could say who had taken the others, and he was not touched again."""
    hurt = monster(class_id=what, hp=71, max_hp=100, engaged_by_others=None)
    other = Unit("77:1", UnitKind.PLAYER, (104, 100))
    out = plan_once(profile(), units=(hurt, other) if beside_it else (hurt,))
    assert (kind(out) is ActionKind.ATTACK) is goes_on, out.reason


def test_no_stepping_back_from_a_herb() -> None:
    """Seen live: a blow, ten cells away from it, a blow. It does nothing to anybody."""
    plans = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    out = plans.see(units=(monster(cell=(101, 100), class_id=WHITE_PLANT),))
    assert kind(out) is ActionKind.ATTACK, out.reason


def test_what_was_healed_has_not_had_enough() -> None:
    """The blows add up to more than all of its HP, and it stands there and bites."""
    plans = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    close = monster(cell=(101, 100), attacking_us=True, hp=200, max_hp=1_000)
    plans.see(now_ms=0, units=(close,), events=(damage("self", "10:1", 800),))
    healed = replace(close, hp=900)
    plans.see(now_ms=5_000, units=(healed,))
    hurt = plans.see(now_ms=10_000, units=(healed,), events=(damage("self", "10:1", 300, 10_000, 2),))
    assert kind(hurt) is ActionKind.MOVE_TO, hurt


def test_what_comes_into_sight_is_walked_up_to_until_it_is_known_to_be_free() -> None:
    plans = Plans(profile({"combat": {"preferred_distance": 6}, "lock_map": {"waypoints": [[60, 100]]}}))
    unsure = monster(cell=(112, 100), engaged_by_others=None)
    first = plans.see(units=(unsure,))
    assert args(first)["x"] == 106 and "剛出現" in first.reason
    beside = plans.see(now_ms=1_000, own=me(cell=(106, 100)), units=(unsure,))
    assert beside.intent is None and "剛出現" in beside.reason
    # Not for ever, and not for one that somebody else has or that is not wanted.
    assert args(plans.see(now_ms=2_100, own=me(cell=(106, 100)), units=(unsure,)))["x"] < 106
    taken = Plans(profile(ROUND))
    assert "巡邏" in str(taken.see(units=(replace(unsure, engaged_by_others=True),)).intent)


def test_stepping_back_goes_all_the_way() -> None:
    """The first cell out of the monster's reach is not far enough: seen live, an archer shot from 3 cells each time."""
    plans = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    back = plans.see(units=(monster(cell=(101, 100), attacking_us=True),))
    walking = ticket(ActionKind.MOVE_TO, **args(back))
    after_us = monster(cell=(101, 100), attacking_us=True)
    under_way = plans.see(now_ms=300, own=me(cell=(98, 100)), units=(after_us,), open_tickets=(walking,))
    assert under_way.intent is None and "拉開距離" in under_way.reason
    arrived = ticket(ActionKind.MOVE_TO, TicketState.CONFIRMED, **args(back))
    shot = plans.see(now_ms=800, own=me(cell=(95, 100)), units=(after_us,), tickets=(arrived,))
    assert kind(shot) is ActionKind.ATTACK
    # A walk for something else is no retreat: with nothing near there is no reason to wait for its end.
    other = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    patrol = ticket(ActionKind.MOVE_TO, x=90, y=100)
    assert kind(other.see(units=(monster(cell=(104, 100)),), open_tickets=(patrol,))) is ActionKind.ATTACK


def test_stepping_back_tries_other_cells_when_one_cannot_be_reached() -> None:
    plans = Plans(profile({"combat": {"preferred_distance": 6, "kite_when_closer_than": 3}}))
    close = (monster(cell=(101, 100), attacking_us=True),)
    asked: list[tuple[int, int]] = []
    out = plans.see(units=close)
    for step in range(3):
        assert kind(out) is ActionKind.MOVE_TO
        asked.append((args(out)["x"], args(out)["y"]))
        when = 100 * step
        refused = ticket(
            ActionKind.MOVE_TO,
            TicketState.REJECTED,
            operation_id=f"way-{step}",
            created_ms=when,
            updated_ms=when,
            **args(out),
        )
        refused = replace(refused, reason="NoPath")
        out = plans.see(now_ms=when + 50, units=close, tickets=(refused,))
    assert len(set(asked)) == 3 and all(max(abs(x - 101), abs(y - 100)) >= 3 for x, y in asked)


def test_a_cast_that_a_blow_broke_off_is_tried_again_at_once() -> None:
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {"units": (monster(),), "skills": (skill(),)}
    for step in range(2):
        when = 1_000 * step
        broken = broken_off(step, when)
        assert "被打斷" in skipped(plans.see(now_ms=when + 100, **seen, tickets=(broken,)), "二連矢")
        again = plans.see(now_ms=when + 400, **seen, tickets=(broken,))
        assert kind(again) is ActionKind.CAST_UNIT, again


def broken_off(number: int, when: int) -> Ticket:
    """A cast that a blow broke off."""
    out = ticket(
        ActionKind.CAST_UNIT,
        TicketState.REJECTED,
        operation_id=f"cast-{number}",
        created_ms=when,
        updated_ms=when,
        skill_id=STRAFE,
        level=5,
    )
    return replace(out, reason="Interrupted")


def test_a_cast_that_never_gets_through_makes_room_for_something_else() -> None:
    """Under fire a long cast was started 56 times in a row, until the mage was dead."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    seen: dict[str, Any] = {"units": (monster(),), "skills": (skill(),)}
    for step in range(3):
        plans.see(now_ms=1_000 * step + 100, **seen, tickets=(broken_off(step, 1_000 * step),))
    third = (broken_off(2, 2_000),)
    assert "被打斷" in skipped(plans.see(now_ms=3_900, **seen, tickets=third), "二連矢")
    assert kind(plans.see(now_ms=4_100, **seen, tickets=third)) is ActionKind.CAST_UNIT
    # Again: longer this time.
    fourth = (broken_off(3, 5_000),)
    plans.see(now_ms=5_100, **seen, tickets=fourth)
    assert "被打斷" in skipped(plans.see(now_ms=8_900, **seen, tickets=fourth), "二連矢")
    assert kind(plans.see(now_ms=9_100, **seen, tickets=fourth)) is ActionKind.CAST_UNIT
    # One that gets through starts the count anew.
    done = replace(broken_off(9, 10_000), state=TicketState.CONFIRMED, reason=None)
    plans.see(now_ms=10_100, **seen, tickets=(done,))
    after = (broken_off(4, 12_000),)
    plans.see(now_ms=12_100, **seen, tickets=after)
    assert kind(plans.see(now_ms=12_400, **seen, tickets=after)) is ActionKind.CAST_UNIT


def test_a_buff_that_was_broken_off_waits_until_nobody_strikes() -> None:
    plans = Plans(profile({"buffs": [{"skill": STRAFE, "use_learned_max": True, "when_status_missing": [10]}]}))
    seen: dict[str, Any] = {"skills": (skill(target=SkillTarget.SELF),)}
    beaten: dict[str, Any] = {**seen, "units": (monster(attacking_us=True),)}
    assert kind(plans.see(now_ms=0, **beaten)) is ActionKind.CAST_UNIT
    plans.see(now_ms=1_000, **beaten, tickets=(broken_off(0, 900),))
    for when in (2_000, 12_000, 60_000):
        assert "等沒有怪在打" in skipped(plans.see(now_ms=when, **beaten), "二連矢")
    assert kind(plans.see(now_ms=61_000, **seen)) is ActionKind.CAST_UNIT


@pytest.mark.parametrize(("state", "casts"), [(875, False), (878, False), (880, False), (881, True), (883, True)])
def test_no_skill_while_the_server_takes_none(state: int, casts: bool) -> None:
    """Petrified, asleep or turning to stone; not on fire or poisoned."""
    plans = Plans(profile({"attack_skills": [STRAFE_RULE]}))
    out = plans.see(own=me(statuses=(state,)), units=(monster(),), skills=(skill(),))
    assert (kind(out) is ActionKind.CAST_UNIT) is casts
    assert ("現在不能施法" in skipped(out, "二連矢")) is not casts


def test_nothing_found_for_too_long() -> None:
    plans = Plans(
        profile({**ROUND, "fallback_areas": [{"map": "pay_fild01", "search_timeout_sec": 5, "center": [50, 50]}]})
    )
    plans.see()
    assert "巡邏" in plans.see(now_ms=4_900).reason or plans.see(now_ms=4_900).intent is not None
    assert "備用練功區斐揚森林（pay_fild01）" in plans.see(now_ms=5_000).reason


def test_the_last_kill_is_still_counted() -> None:
    """The experience for a kill arrives before the news of the death."""
    plans = Plans(profile({"goal": {"base_level": 51}}))
    target = monster(cell=(101, 100))
    own = me(base_level=50)
    assert kind(plans.see(own=own, units=(target,), now_ms=0)) is ActionKind.ATTACK
    hit = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target=target.key)
    plans.see(own=own, units=(target,), now_ms=100, tickets=(hit,))
    up = me(base_level=51)
    waiting = plans.see(own=up, units=(target,), now_ms=200)
    assert waiting.halt is None and waiting.intent is None and "最後一擊" in waiting.reason
    assert plans.see(own=up, units=(), now_ms=300).halt == "goal_reached"
    plans = Plans(profile({"goal": {"base_level": 51}}))
    plans.see(own=own, units=(target,), now_ms=0)
    plans.see(own=own, units=(target,), now_ms=100, tickets=(hit,))
    plans.see(own=up, units=(target,), now_ms=200)
    assert plans.see(own=up, units=(target,), now_ms=800).halt == "goal_reached"


def test_the_kill_that_finishes_a_quest_is_still_counted() -> None:
    plans = Plans(profile({"quest_goals": [{"quest": 7, "auto_turn_in": True}]}))
    target, open_, done = monster(cell=(101, 100)), (Quest(7, "送貨", False),), (Quest(7, "送貨", True),)
    assert kind(plans.see(units=(target,), quests=open_, now_ms=0)) is ActionKind.ATTACK
    hit = ticket(ActionKind.ATTACK, TicketState.CONFIRMED, target=target.key)
    plans.see(units=(target,), quests=open_, now_ms=100, tickets=(hit,))
    assert plans.see(units=(target,), quests=done, now_ms=200).halt is None
    assert plans.see(units=(), quests=done, now_ms=300).halt == "quest_complete"


# --- the end of a run ------------------------------------------------------------------------------


def test_a_novice_who_is_done_is_told_what_comes_next() -> None:
    ready = Plans(profile({"goal": {"job_level": 10}})).see(own=me(job_id=0, job_level=10))
    assert ready.halt == "goal_reached" and "job_change" in ready.reason and "/navi" in ready.reason
    for own in (me(job_id=1, job_level=10), me(job_id=0, job_level=9)):
        out = Plans(profile({"goal": {"job_level": own.job_level}})).see(own=own)
        assert out.halt == "goal_reached" and "轉職" not in out.reason


@pytest.mark.parametrize(
    ("goal", "more", "own"),
    [
        ({"base_level": 50}, {}, me()),
        ({"job_level": 30}, {}, me()),
        ({"max_minutes": 10}, {"active_ms": 600_000}, me()),
        ({"max_deaths": 1}, {"counters": {"deaths": 1}}, me()),
        ({"max_zeny_spent": 100}, {"counters": {"zeny_spent": 100}}, me()),
        ({"kill_counts": {"波利": 3}}, {"counters": {f"kills:{PORING}": 3}}, me()),
        ({"collect_items": {"傑勒比結晶": 2}}, {"counters": {"collected:909": 2}}, me()),
        ({"zeny": 500}, {}, me(zeny=500)),
        ({"zeny": 500}, {}, me(zeny=100, bank=400)),
    ],
)
def test_goals(goal: dict[str, Any], more: dict[str, Any], own: Any) -> None:
    out = Plans(profile({"goal": goal}), **more).see(own=own, units=(monster(),))
    assert out.halt == "goal_reached"
    name, value = next(iter(goal.items()))
    higher = {k: v + 1 for k, v in value.items()} if isinstance(value, dict) else value + 1
    assert Plans(profile({"goal": {name: higher}}), **more).see(own=own, units=(monster(),)).halt is None


def test_how_much_is_owned_is_a_goal() -> None:
    """The bag, the cart and what lay in the storage when it was last open; not only what this run has found."""
    plans = Plans(profile({"goal": {"stock": {"傑勒比結晶": 30}}}))
    mine = {"units": (monster(),), "bag": (item(909, 10),), "cart": (item(909, 5),)}
    assert plans.see(now_ms=0, **mine).halt is None
    assert plans.planner.errand == "傑勒比結晶 15／30"
    guild = StorageState(True, "guild", 1, 100, (item(909, 90),))
    assert plans.see(now_ms=100, storage=guild, **mine).halt is None, "that belongs to all of them"
    plans.see(now_ms=200, storage=StorageState(True, "personal", 1, 600, (item(909, 15),)), **mine)
    out = plans.see(now_ms=300, **mine)
    assert out.halt == "goal_reached" and "持有 傑勒比結晶 30" in out.reason


def test_how_far_the_money_is() -> None:
    plans = Plans(profile({"goal": {"zeny": 1_000_000}}))
    plans.see(own=me(zeny=23_000), units=(monster(),))
    assert plans.planner.errand == "Zeny 23,000／1,000,000"


def test_what_is_to_be_owned_is_always_picked_up() -> None:
    near, far = drop("d:1", (102, 100), 909), drop("d:2", (101, 100), 512, name="蘋果")
    pick = {"pickup": {"default": "skip", "skip_items": ["傑勒比結晶"]}}
    assert plan_once(profile(items=pick), ground_items=(near, far)).intent is None
    out = plan_once(profile({"goal": {"stock": {"傑勒比結晶": 30}}}, items=pick), ground_items=(near, far))
    assert out.intent is not None and out.intent.args["key"] == "d:1"


@pytest.mark.parametrize(
    ("more", "halt"),
    [
        ({"own": me(alive=False)}, "death"),
        ({"connected": False}, "disconnected"),
        ({"events": (GameEvent(1, "ManualTakeover", 0),)}, "manual_takeover"),
        ({"events": (GameEvent(1, "DialogOpened", 0),)}, "unknown_dialog"),
        ({"own": me(mounts=("商城坐騎",))}, "mounted"),
        ({"own": me(weapon_broken=True)}, "weapon_broken"),
    ],
)
def test_what_hands_over_to_the_player(more: dict[str, Any], halt: str) -> None:
    out = plan_once(profile({"lock_map": {"map": "prt_fild08"}}), units=(monster(),), **more)
    assert out.halt == halt and out.intent is None and out.reason


def test_a_map_without_a_place_is_enough_to_go_and_hunt() -> None:
    plans = Plans(profile({"lock_map": {"map": "prt_fild08"}}))
    away = plans.see(own=me(map="prontera"), now_ms=0)
    assert away.intent is not None and away.intent.kind is ActionKind.NAVIGATE
    assert away.intent.args == {"map": "prt_fild08", "x": 0, "y": 0, "max_zeny": 0}
    # There: a round about where we came in. Without any map the character stays where the player put it.
    here = plans.see(now_ms=1_000)
    assert here.intent is not None and here.intent.kind is ActionKind.MOVE_TO
    assert plan_once(profile()).intent is None


def test_a_polygon_without_waypoints_is_walked_inside() -> None:
    corners = [[100, 100], [160, 100], [160, 160]]
    out = plan_once(profile({"lock_map": {"map": "prt_fild08", "polygon": corners}}))
    assert out.intent is not None and "(120, 110)" in out.intent.label


def test_incomplete_or_old_data_is_not_acted_on() -> None:
    seen: dict[str, Any] = {"units": (monster(),)}
    assert plan_once(profile(), complete=False, **seen).intent is None
    old = plan_once(profile(), now_ms=5_000, observed_ms=2_999, **seen)
    assert old.intent is None and "等待更新" in old.reason
    assert plan_once(profile(), own=me(alive=None), **seen).intent is None
    assert plan_once(profile(), own=me(cell=None), **seen).intent is None


def test_the_same_frames_give_the_same_decisions() -> None:
    def run() -> list[Decision]:
        plans = Plans(profile({"recovery_items": POTIONS, "attack_skills": [STRAFE_RULE], **ROUND}))
        return [
            plans.see(own=me(hp=1000 - 60 * i, sp=400 - 20 * i), bag=BAG, units=(monster(),), skills=(skill(),))
            for i in range(15)
        ]

    assert run() == run()


def test_nobody_who_can_hit_without_skills_sits_down_for_sp() -> None:
    """The player: "do not sit, that is not efficient". An archer without SP sat for a minute with arrows in the bag."""
    empty: dict[str, Any] = {"own": me(sp=2, max_sp=270)}

    def acts(**more: Any) -> ActionKind | None:
        sit = {**SIT["sit_auto"], "only_when_needed": more.pop("only_when_needed", True)}
        return kind(Plans(profile({"sit_auto": sit, **more})).see(**empty))

    assert acts() is not ActionKind.SET_SITTING
    assert acts(only_when_needed=False) is ActionKind.SET_SITTING
    assert acts(combat={"basic_attack_fallback": False}) is ActionKind.SET_SITTING, "a mage"
    healer = [{"skill": 28, "hp_below": "50%"}]
    assert acts(buffs=healer) is ActionKind.SET_SITTING, "who heals with it"


def test_who_has_learned_its_spell_sits_down_for_sp_and_still_hits_what_is_at_it() -> None:
    """A summoner has 700 SP and one meteor takes 80; between them the staff does next to nothing."""
    sit = {**SIT["sit_auto"], "sp_enter": "20%", "sp_exit": "60%", "only_when_needed": True}
    plan = {"sit_auto": sit, "combat": {"sit_for_skills": ["二連矢"]}, "attack_skills": [STRAFE_RULE]}
    tired = me(sp=2, max_sp=270, attack_range=1)
    assert kind(Plans(profile(plan)).see(own=tired, skills=())) is not ActionKind.SET_SITTING, "not learned yet"
    assert kind(Plans(profile(plan)).see(own=tired, skills=(skill(sp_cost=12),))) is ActionKind.SET_SITTING
    at_it = monster(cell=(101, 100), attacking_us=True)
    beset = Plans(profile(plan)).see(own=tired, skills=(skill(sp_cost=12),), units=(at_it,))
    assert kind(beset) is ActionKind.ATTACK, beset


MAGE: dict[str, Any] = {
    "combat": {"basic_attack_fallback": False, "preferred_distance": 7, "max_distance": 9, "kite_when_closer_than": 3},
    "attack_skills": [STRAFE_RULE],
}


@pytest.mark.parametrize("cell", [(101, 100), (105, 100)])
def test_a_mage_without_a_bolt_hits_by_hand(cell: tuple[int, int]) -> None:
    """At Job 1 there is no point for the first one yet: LoopMage stood before the Porings for twenty minutes."""
    plans = Plans(profile(MAGE))
    assert kind(plans.see(own=me(attack_range=1), units=(monster(cell=cell),), skills=())) is ActionKind.ATTACK


def test_a_mage_with_a_bolt_that_costs_too_much_sits_down() -> None:
    sit = {**SIT["sit_auto"], "sp_enter": "20%", "sp_exit": "60%", "only_when_needed": True}
    dear = (skill(sp_cost=30),)
    assert kind(Plans(profile({**MAGE, "sit_auto": sit})).see(own=me(sp=25, max_sp=89), skills=dear)) is (
        ActionKind.SET_SITTING
    )
    able = Plans(profile({**MAGE, "sit_auto": sit})).see(own=me(sp=31, max_sp=89), skills=dear)
    assert kind(able) is not ActionKind.SET_SITTING


def test_a_mage_whose_only_spell_is_more_than_all_of_its_sp_hits_by_hand() -> None:
    """It sat at SP 100% for good: no rest makes more of it. With some more levels it can be paid."""
    sit = {**SIT["sit_auto"], "sp_enter": "20%", "sp_exit": "60%", "only_when_needed": True}
    plans, dear = Plans(profile({**MAGE, "sit_auto": sit})), (skill(sp_cost=78),)
    out = plans.see(own=me(sp=70, max_sp=70, attack_range=1), units=(monster(),), skills=dear)
    assert kind(out) is ActionKind.ATTACK, out
    assert "上限" in skipped(out, "二連矢")
    assert kind(plans.see(own=me(sp=70, max_sp=70, attack_range=1), skills=dear)) is not ActionKind.SET_SITTING


@pytest.mark.parametrize(("bottles", "sits"), [(5, False), (0, True)])
def test_a_monk_with_potions_hits_by_hand_until_the_sp_is_back(bottles: int, sits: bool) -> None:
    """Seen live: forty seconds of hunting, three minutes on the ground."""
    sit = {**SIT["sit_auto"], "sp_enter": "20%", "sp_exit": "60%", "only_when_needed": True}
    monk = {
        "sit_auto": sit,
        "buffs": [{"skill": "治癒術", "hp_below": "60%"}],
        "recovery_items": [{"item": "紅色藥水", "hp_below": "50%"}],
    }
    bag = (item(RED, bottles),) if bottles else ()
    seen = Plans(profile(monk)).see(own=me(sp=10, max_sp=100), bag=bag)
    assert (kind(seen) is ActionKind.SET_SITTING) is sits


# As in presets/jobs/hyper_novice_magic.yaml: it hits by hand when no spell can be cast.
NOVICE_MAGE: dict[str, Any] = {**MAGE, "combat": {**MAGE["combat"], "basic_attack_fallback": True}}


@pytest.mark.parametrize(
    ("skills", "sp", "weapon", "backs_off"),
    [
        pytest.param((), 50, 1, False, id="nothing learned, a knife"),
        pytest.param((skill(sp_cost=30),), 10, 1, False, id="no SP for the spell, a knife"),
        pytest.param((skill(sp_cost=30),), 50, 1, True, id="a spell to cast"),
        pytest.param((), 50, 9, True, id="a bow or a gun"),
        pytest.param((), 50, None, True, id="reach not known"),
    ],
)
def test_who_can_only_strike_from_close_by_does_not_back_off(
    skills: tuple[Any, ...], sp: int, weapon: int | None, backs_off: bool
) -> None:
    """A super novice at Job 1 ran from a sea anemone with a knife in the hand and hit it once in ten seconds."""
    near = monster(cell=(101, 100))
    plans = Plans(profile(NOVICE_MAGE))
    seen = plans.see(own=me(attack_range=weapon, sp=sp, max_sp=89), units=(near,), skills=skills)
    assert kind(seen) is (ActionKind.MOVE_TO if backs_off else ActionKind.ATTACK)


def test_a_thrower_with_nothing_to_throw_does_not_back_off() -> None:
    """Seen live: a ninja stabbed an orc zombie, stepped back, stabbed again, and died of it."""
    combat = {**NOVICE_MAGE["combat"], "auto_ammo": ["紅色藥水"], "ammo_optional": True}
    plans = Plans(profile({**NOVICE_MAGE, "combat": combat}))
    seen = plans.see(own=me(attack_range=1, sp=50, max_sp=89), units=(monster(cell=(101, 100)),), skills=(skill(),))
    assert kind(seen) is not ActionKind.MOVE_TO
