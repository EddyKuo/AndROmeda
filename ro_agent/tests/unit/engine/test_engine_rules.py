from __future__ import annotations

from itertools import pairwise
from typing import Any

import pytest
from engine_fakes import (
    ARROW,
    FOCUS,
    PORING,
    WHITE,
    frame,
    item,
    me,
    monster,
    profile,
    skill,
    ticket,
)

from ro_agent.config.models import Conditions, RecoveryItem
from ro_agent.engine.types import ActionKind, Frame, TicketState
from ro_agent.rules.conditions import Facts, Hits, Verdict, check_conditions, check_recovery, check_skill, judge
from ro_agent.rules.geometry import in_polygon, line, skill_distance, square_distance, towards
from ro_agent.rules.logic import all_of, any_of, negate
from ro_agent.rules.resources import Reservations

NAMES = profile().names


def ask(rule: dict[str, Any], **facts: Any) -> Verdict:
    settings = profile({"attack_skills": [{"skill": "二連矢", **rule}]})
    facts.setdefault("frame", frame())
    checks = check_conditions(Conditions.model_validate(rule), Facts(names=settings.names, **facts))
    return judge(checks, settings, "config", "attack_skills", 0)


def test_three_values() -> None:
    assert negate(None) is None and negate(True) is False
    assert all_of([True, None]) is None
    assert all_of([None, False]) is False
    assert any_of([None, True]) is True
    assert any_of([False, None]) is None
    assert all_of([]) is True and any_of([]) is False


# Each condition: what makes it true, what makes it false, what leaves it open.
OWN: list[tuple[dict[str, Any], dict[str, Any], dict[str, Any], dict[str, Any]]] = [
    ({"hp_below": "45%"}, {"hp": 420}, {"hp": 450}, {"hp": None}),
    ({"hp_below": "45%"}, {"hp": 420}, {"hp": 450}, {"max_hp": None}),
    ({"hp_above": 300}, {"hp": 301}, {"hp": 300}, {"hp": None}),
    ({"sp_below": "20%"}, {"sp": 199}, {"sp": 200}, {"max_sp": 0}),
    ({"sp_above": "20%"}, {"sp": 201}, {"sp": 200}, {"sp": None}),
    ({"ap_above": 20}, {"ap": 21}, {"ap": 20}, {"ap": None}),
    ({"min_hp_after": 900}, {"hp": 900}, {"hp": 899}, {"hp": None}),
    ({"min_sp_after": "20%"}, {"sp": 200}, {"sp": 199}, {"max_sp": None}),
    ({"min_ap_after": 5}, {"ap": 5}, {"ap": 4}, {"ap": None}),
    ({"spirits_at_least": 1}, {"spirits": 1}, {"spirits": 0}, {"spirits": None}),
    ({"spirits_below": 5}, {"spirits": 4}, {"spirits": 5}, {"spirits": None}),
    ({"when_status_active": ["中毒", "沉默"]}, {"statuses": (885,)}, {"statuses": ()}, {"statuses": None}),
    ({"when_status_missing": ["心神凝聚"]}, {"statuses": ()}, {"statuses": (3,)}, {"statuses": None}),
    ({"forbid_mount": ["騎狼"]}, {"mounts": ()}, {"mounts": ("騎狼",)}, {"mounts": None}),
    ({"require_mount": ["騎狼"]}, {"mounts": ("騎狼",)}, {"mounts": ()}, {"mounts": None}),
]


@pytest.mark.parametrize(("rule", "yes", "no", "open_"), OWN, ids=lambda v: next(iter(v), ""))
def test_own_conditions(rule: dict[str, Any], yes: dict[str, Any], no: dict[str, Any], open_: dict[str, Any]) -> None:
    assert ask(rule, frame=frame(own=me(**yes))).value is True
    refused = ask(rule, frame=frame(own=me(**no)))
    unsure = ask(rule, frame=frame(own=me(**open_)))
    assert refused.value is False and unsure.value is None
    for verdict in (refused, unsure):
        assert not verdict.fires
        assert verdict.reason
        assert verdict.source is not None and verdict.source.file == "control/config.yaml"


TARGET: list[tuple[dict[str, Any], dict[str, Any], dict[str, Any], dict[str, Any] | None]] = [
    ({"monsters": ["波利"]}, {}, {"class_id": 1063}, {"class_id": None}),
    ({"not_monsters": ["瘋兔"]}, {}, {"class_id": 1063}, {"class_id": None}),
    ({"monsters": ["1000..1010"]}, {}, {"class_id": 1063}, {"class_id": None}),
    ({"target_elements": ["地", "不死"]}, {"element": "地"}, {"element": "火"}, {"element": None}),
    ({"target_races": ["植物"]}, {"race": "植物"}, {"race": "龍族"}, {"race": None}),
    ({"target_sizes": ["中型"]}, {"size": "中型"}, {"size": "大型"}, {"size": None}),
    ({"target_hp_above": "50%"}, {"hp": 51, "max_hp": 100}, {"hp": 50, "max_hp": 100}, {"hp": None}),
    ({"target_hp_below": "50%"}, {"hp": 49, "max_hp": 100}, {"hp": 50, "max_hp": 100}, {"hp": 3}),
    ({"target_dead": True}, {"alive": False}, {"alive": True}, None),
    ({"target_status_missing": ["中毒"]}, {"statuses": ()}, {"statuses": (883,)}, {"statuses": None}),
    ({"dist_range": [2, 4]}, {"cell": (104, 100)}, {"cell": (105, 100)}, None),
]


@pytest.mark.parametrize(("rule", "yes", "no", "open_"), TARGET, ids=lambda v: next(iter(v or {}), ""))
def test_target_conditions(
    rule: dict[str, Any], yes: dict[str, Any], no: dict[str, Any], open_: dict[str, Any] | None
) -> None:
    assert ask(rule, target=monster(**yes)).value is True
    assert ask(rule, target=monster(**no)).value is False
    if open_ is not None:
        assert ask(rule, target=monster(**open_)).value is None
    nobody = ask(rule)
    assert nobody.value is False and nobody.reason == "沒有目標"


def test_conditions_on_the_surroundings() -> None:
    assert ask({"only_when_safe": True}, safe=True).fires
    assert ask({"only_when_safe": True}, safe=False).value is False
    assert ask({"only_when_safe": True}).value is None
    assert ask({"min_aggressives": 2}, aggressives=2).fires
    assert ask({"min_aggressives": 2}, aggressives=1).value is False
    assert ask({"min_safe_hits": 3}, hits=Hits(3)).fires
    assert "少於 3" in ask({"min_safe_hits": 3}, hits=Hits(2)).reason
    assert ask({"min_safe_hits": 3}).value is None
    # However many safe hits there are, one that may not be hit spoils it.
    assert "會波及" in ask({"min_safe_hits": 3}, hits=Hits(5, "綠草")).reason
    assert ask({"dist_range": [1, 4]}, frame=frame(own=me(cell=None)), target=monster()).value is None
    assert ask({"target_roles": ["healer"]}, target=monster()).value is None


def test_time_conditions() -> None:
    late = frame(5, 1_000)
    assert ask({"cooldown_sec": 0.5}, frame=late).fires
    assert ask({"cooldown_sec": 0.5}, frame=late, last_used_ms=500).fires
    waiting = ask({"cooldown_sec": 0.5}, frame=late, last_used_ms=600)
    assert waiting.value is False and "0.1 秒" in waiting.reason
    assert ask({"max_cast_sec": 1}, skill=skill(cast_ms=1000)).fires
    assert ask({"max_cast_sec": 1}, skill=skill(cast_ms=1001)).value is False
    # It is known once the skill has been used: not to try would be never to know.
    assert ask({"max_cast_sec": 1}, skill=skill(cast_ms=None)).fires


def test_false_is_named_before_unknown_and_all_must_hold() -> None:
    verdict = ask({"hp_above": 1, "sp_above": 900}, frame=frame(own=me(hp=None, sp=10)))
    assert verdict.value is False and verdict.reason.startswith("SP")


def test_a_name_that_was_not_found_is_unknown_not_false() -> None:
    assert ask({"when_status_missing": ["沒這種狀態"]}).value is None
    assert ask({"monsters": ["沒這種怪"]}, target=monster()).value is None
    # A number needs no lookup.
    assert ask({"monsters": [PORING]}, target=monster()).fires


# --- 265 §4.2: before and after ------------------------------------------------------------------


def after(sp: int | None, limit: object, cost: int | None = 12, **more: Any) -> Verdict:
    named = skill(name="二連矢")
    seen = more.pop("seen", frame(own=me(sp=sp)))
    return ask({"min_sp_after": limit}, frame=seen, skill=named, cost={"sp": cost}, **more)


def test_the_example_of_the_spec() -> None:
    verdict = after(210, "20%")
    assert verdict.value is False
    assert "二連矢後僅剩 198 SP" in verdict.reason
    assert after(212, "20%").fires
    # Above and below look at the value before, strictly.
    assert ask({"sp_above": "20%"}, frame=frame(own=me(sp=210))).fires


def test_a_percentage_to_keep_is_rounded_up() -> None:
    seen = frame(own=me(sp=212, max_sp=1001))
    assert after(None, "20%", seen=seen).value is False
    assert after(None, "20%", seen=frame(own=me(sp=213, max_sp=1001))).fires


def test_the_larger_of_rule_and_rescue_is_kept() -> None:
    assert after(300, 100, rescue={"sp": 288}).fires
    assert after(300, 100, rescue={"sp": 289}).value is False
    assert after(300, 289).value is False


def test_unknown_cost_or_amount_does_not_fire() -> None:
    assert after(500, "20%", cost=None).value is None
    assert after(None, "20%").value is None


def reservations(*tickets: Any, seen: Frame) -> Reservations:
    held = Reservations()
    held.observe(seen, tickets)
    return held


def test_open_tickets_are_held_back_once() -> None:
    own = me(sp=224)
    seen = frame(own=own, skills=(skill(),))
    casting = ticket(ActionKind.CAST_UNIT, skill_id=46)
    held = reservations(casting, casting, seen=seen)
    assert held.reserved("sp") == 12
    # 224 - 12 held back - 12 = 200.
    assert after(None, "20%", seen=seen, reservations=held).fires
    assert after(None, 201, seen=seen, reservations=held).value is False


def test_a_cost_already_seen_is_not_taken_off_again() -> None:
    casting = ticket(ActionKind.CAST_UNIT, skill_id=46)
    held = reservations(casting, seen=frame(0, own=me(sp=224), skills=(skill(),)))
    assert held.available(frame(0, own=me(sp=224)), "sp") == 212
    dropped = frame(1, own=me(sp=212), skills=(skill(),))
    held.observe(dropped, [casting])
    assert held.available(dropped, "sp") == 212


def test_a_quick_server_is_noticed_on_the_first_frame() -> None:
    held = Reservations()
    held.observe(frame(0, bag=(item(WHITE, 12),)), ())
    seen = frame(1, bag=(item(WHITE, 11),))
    held.observe(seen, [ticket()])
    assert held.available(seen, "item:504") == 11


def test_one_drop_settles_only_as_many_tickets_as_it_covers() -> None:
    held = Reservations()
    both = [ticket(operation_id="a"), ticket(operation_id="b")]
    held.observe(frame(0, bag=(item(WHITE, 12),)), both)
    held.observe(frame(1, bag=(item(WHITE, 11),)), both)
    assert held.reserved("item:504") == 1
    held.observe(frame(2, bag=(item(WHITE, 10),)), ())
    assert held.reserved("item:504") == 0


def test_a_ticket_of_unknown_cost_makes_the_rest_unknown() -> None:
    seen = frame(own=me(), skills=(skill(sp_cost=None),))
    held = reservations(ticket(ActionKind.CAST_UNIT, state=TicketState.UNKNOWN, skill_id=46), seen=seen)
    assert held.available(seen, "sp") is None


# --- skills and items ----------------------------------------------------------------------------


def ask_skill(rule: dict[str, Any], known: Any, cost: dict[str, int | None] | None = None) -> Verdict:
    settings = profile({"attack_skills": [{"skill": "二連矢", **rule}]})
    facts = Facts(frame(10, 1_000), settings.names, skill=known, cost=cost or {})
    return judge(check_skill(settings.settings.config.attack_skills[0], facts), settings, "config", "attack_skills", 0)


def test_what_every_skill_needs() -> None:
    assert ask_skill({}, skill()).fires
    assert ask_skill({}, None).reason == "未學"
    assert "只學到 5 級" in ask_skill({"level": 6}, skill()).reason
    assert ask_skill({"level": 6, "use_learned_max": True}, skill()).fires
    # Seen live: a new shadow chaser gave up Back Stab for Fatal Menace of level 1, that missed six times in ten.
    young = {"use_learned_max": True, "learned_at_least": 6}
    assert "學到 6 級才用，現在 5 級" in ask_skill(young, skill()).reason
    assert ask_skill(young, skill(level=6)).fires
    # Per SP Fatal Menace does more than Back Stab from Base 143 on, for it grows with the level.
    level = me().base_level
    assert ask_skill({"base_level_at_least": level}, skill()).fires
    assert f"Base {level + 1} 級以後才用" in ask_skill({"base_level_at_least": level + 1}, skill()).reason
    assert "還要 0.5 秒" in ask_skill({}, skill(ready_at_ms=1_500)).reason
    # An unknown cooldown is not taken for ready (263 §4).
    assert ask_skill({}, skill(ready_at_ms=None)).value is None
    assert ask_skill({}, skill(), {"hp": None}).value is None


def test_a_recovery_item_without_a_condition_is_never_wanted() -> None:
    settings = profile({"recovery_items": [{"item": "白色藥水"}]})
    facts = Facts(frame(), settings.names)
    rule = RecoveryItem(item="白色藥水")
    assert judge(check_recovery(rule, facts), settings, "config", "recovery_items", 0).value is False


# --- the grid ------------------------------------------------------------------------------------


def test_reach_is_measured_like_the_server_does() -> None:
    # Reach 0: the own cell and the four beside it, not the diagonals (263 §10).
    assert skill_distance((5, 5), (5, 6)) == 0
    assert skill_distance((5, 5), (6, 6)) == 1
    for dx in range(0, 15):
        for dy in range(0, 15):
            assert skill_distance((0, 0), (dx, dy)) == max(0, int((dx * dx + dy * dy) ** 0.5 - 0.1))


def test_lines_and_areas() -> None:
    assert list(line((0, 0), (3, 1)))[-1] == (3, 1)
    assert all(square_distance(a, b) == 1 for a, b in pairwise([(0, 0), *line((0, 0), (9, 4))]))
    assert towards((0, 0), (20, 0), 14) == (14, 0)
    assert towards((0, 0), (3, 0), 14) == (3, 0)
    square = [(0, 0), (10, 0), (10, 10), (0, 10)]
    assert in_polygon((5, 5), square) and in_polygon((10, 5), square) and in_polygon((0, 0), square)
    assert not in_polygon((11, 5), square) and not in_polygon((-1, 0), square)
    assert not in_polygon((5, 5), [(0, 0), (10, 0), (10, 4)])


def test_the_bag_total_counts_every_stack() -> None:
    seen = frame(bag=(item(ARROW, 5, 1), item(ARROW, 6, 2)))
    assert Reservations().available(seen, f"item:{ARROW}") == 11
    assert Reservations().available(seen, f"item:{FOCUS}") == 0
