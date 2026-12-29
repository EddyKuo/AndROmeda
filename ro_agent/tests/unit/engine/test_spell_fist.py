"""Spell Fist goes into a bolt that is being cast, and then the sorcerer fights by hand (behavior.spell_fist)."""

from __future__ import annotations

from typing import Any

import pytest
from engine_fakes import NAMES, Plans, me, monster, profile, skill, ticket
from fight_fakes import args, kind

from ro_agent.behavior.situation import FIST, FIST_ON
from ro_agent.behavior.spell_fist import COLD, FIRE, LIGHTNING
from ro_agent.engine.ticket_book import TicketBook
from ro_agent.engine.types import ActionKind, SkillTarget, TicketState

SPEAR = 2454
RULES = [
    {"skill": "魔力拳", "use_learned_max": True, "sp_above": "15%"},
    {"skill": "聖槍刺擊", "use_learned_max": True},
    {"skill": "冰箭術", "use_learned_max": True, "sp_above": "90%", "target_elements": ["火"]},
    {"skill": "火箭術", "use_learned_max": True, "sp_above": "90%"},
]
FAR = {"preferred_distance": 6, "max_distance": 9, "kite_when_closer_than": 3}
KNOWN = (
    skill(FIST, SkillTarget.SELF, level=10, sp_cost=76, range_cells=1),
    skill(SPEAR),
    skill(COLD, level=10),
    skill(FIRE, level=10),
)


@pytest.fixture(autouse=True)
def _names(monkeypatch: pytest.MonkeyPatch) -> None:
    for name, id_ in {"魔力拳": FIST, "聖槍刺擊": SPEAR, "冰箭術": COLD, "火箭術": FIRE, "雷擊術": LIGHTNING}.items():
        monkeypatch.setitem(NAMES, ("skill", name), id_)


def _plans() -> Plans:
    return Plans(profile({"attack_skills": RULES, "combat": FAR}))


def _see(plans: Plans, now_ms: int = 0, element: str = "無", cell: tuple[int, int] = (106, 100), **own: Any) -> Any:
    tickets = own.pop("open_tickets", ())
    known = own.pop("skills", KNOWN)
    unit = monster(cell=cell, element=element)
    return plans.see(own=me(**own), units=(unit,), skills=known, now_ms=now_ms, open_tickets=tickets)


def test_a_bolt_is_begun_first_the_one_for_the_target() -> None:
    out = _see(_plans())
    assert kind(out) is ActionKind.CAST_UNIT and args(out)["skill_id"] == FIRE, out.reason
    assert args(_see(_plans(), element="火"))["skill_id"] == COLD


def test_the_fist_goes_into_the_cast() -> None:
    plans = _plans()
    bolt = ticket(ActionKind.CAST_UNIT, skill_id=FIRE, level=10, target="10:1")
    out = _see(plans, 300, casting=True, cast_skill=FIRE, cast_ends_at_ms=1_500, open_tickets=(bolt,))
    assert args(out) == {"skill_id": FIST, "level": 10, "target": "self"}, out.reason
    book = TicketBook()
    book.apply((bolt,))
    assert out.intent is not None and book.blocked(out.intent) is None
    # Once is enough, and nothing goes into another cast.
    asked = ticket(ActionKind.CAST_UNIT, operation_id="t-2", skill_id=FIST, level=10, target="self")
    again = _see(plans, 400, casting=True, cast_skill=FIRE, cast_ends_at_ms=1_500, open_tickets=(bolt, asked))
    assert again.intent is None
    assert _see(_plans(), 300, casting=True, cast_skill=SPEAR, cast_ends_at_ms=1_500).reason == "詠唱中"


def test_not_when_the_bolt_is_as_good_as_cast() -> None:
    assert _see(_plans(), 1_400, casting=True, cast_skill=FIRE, cast_ends_at_ms=1_500).intent is None


def test_with_the_fist_on_it_strikes_and_does_not_step_back() -> None:
    out = _see(_plans(), statuses=(FIST_ON,), cell=(101, 100), attack_range=1)
    assert kind(out) is ActionKind.ATTACK, out.reason


def test_the_bolt_we_ended_ourselves_is_not_left_alone() -> None:
    plans = _plans()
    fist = _see(plans, 300, casting=True, cast_skill=FIRE, cast_ends_at_ms=1_500)
    ended = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, skill_id=FIRE, level=10, target="10:1", updated_ms=400)
    ended = type(ended)(**{**_fields(ended), "reason": "Interrupted"})
    sent = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, "f-1", 300, **args(fist))
    plans.planner.see((ended, sent), 500)
    out = _see(plans, 600)
    assert args(out).get("skill_id") == FIRE, out.reason


def _fields(what: Any) -> dict[str, Any]:
    return {name: getattr(what, name) for name in what.__slots__}


def test_a_target_of_the_same_element_gets_another_bolt() -> None:
    plans = _plans()
    fist = _see(plans, 300, casting=True, cast_skill=FIRE, cast_ends_at_ms=1_500)
    sent = ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, "f-1", 300, **args(fist))
    plans.planner.see((sent,), 400)
    on: dict[str, Any] = {"statuses": (FIST_ON,), "cell": (101, 100), "attack_range": 1}
    assert kind(_see(plans, 3_000, **on)) is ActionKind.ATTACK
    out = _see(plans, 6_000, element="火", **on)
    assert args(out).get("skill_id") == COLD, out.reason


def test_after_a_new_start_nobody_knows_what_is_in_the_hands() -> None:
    """Seen live: 84 blows at a fire fox with a Fire Bolt in the hands, all for nothing."""
    on: dict[str, Any] = {"statuses": (FIST_ON,), "cell": (101, 100), "attack_range": 1}
    out = _see(_plans(), element="火", **on)
    assert args(out).get("skill_id") == COLD, out.reason
    plans = _plans()
    fist = _see(plans, 300, element="火", casting=True, cast_skill=COLD, cast_ends_at_ms=1_500, **on)
    assert args(fist).get("skill_id") == FIST, fist.reason
    # No bolt is of this element: what is in the hands will do.
    assert kind(_see(_plans(), element="無", **on)) is ActionKind.ATTACK


def test_without_the_sp_for_it_the_other_skills_get_their_turn() -> None:
    out = _see(_plans(), sp=100)
    assert args(out)["skill_id"] == SPEAR, out.reason
    unlearned = _see(_plans(), skills=KNOWN[1:])
    assert args(unlearned)["skill_id"] == SPEAR


def test_the_bolt_learned_highest_goes_into_the_hands_unless_the_target_shrugs_it_off() -> None:
    """It stays there for three minutes, whatever comes after this target."""
    known = (KNOWN[0], skill(COLD, level=5), skill(FIRE, level=10))
    wet = [*RULES[:2], {**RULES[2], "target_elements": ["水"]}, RULES[3]]
    plans = Plans(profile({"attack_skills": wet, "combat": FAR}))
    assert args(_see(plans, element="水", skills=known))["skill_id"] == FIRE
    known = (KNOWN[0], skill(COLD, level=10), skill(FIRE, level=5))
    plans = Plans(
        profile({"attack_skills": [*RULES[:2], {**RULES[2], "target_elements": []}, RULES[3]], "combat": FAR})
    )
    assert args(_see(plans, element="水", skills=known))["skill_id"] == FIRE
