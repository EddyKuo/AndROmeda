"""Between two casts of a skill that reaches the monster from here nobody walks up to it for one blow, and nobody
changes the ammunition for the skill below it."""

from __future__ import annotations

from typing import Any

import pytest
from engine_fakes import Plans, item, me, monster, profile, skill, ticket
from fight_fakes import args, kind, reasons

from ro_agent.engine.types import ActionKind, Decision, TicketState

SHURIKEN_SKILL, KUNAI_SKILL = 523, 524
SHURIKEN, KUNAI = 13250, 13258
NINJA = 25
RULES: dict[str, Any] = {
    "attack_skills": [{"skill": KUNAI_SKILL}, {"skill": SHURIKEN_SKILL}],
    "combat": {
        "auto_ammo": [KUNAI, SHURIKEN],
        "preferred_distance": 7,
        "max_distance": 9,
        "kite_when_closer_than": 3,
        "basic_attack_fallback": True,
    },
}
BOTH = (item(KUNAI, 200, 1), item(SHURIKEN, 200, 2))


def look(ready_ms: int, *, now: int = 1_000, arm: int = 1, bag: Any = BOTH, **own: Any) -> Decision:
    """The kunai was thrown 100 ms ago at a monster seven cells away, and can be thrown again at ``ready_ms``."""
    plans = Plans(profile(RULES))
    seen: dict[str, Any] = {
        "units": (monster(cell=(107, 100)),),
        "own": me(job_id=NINJA, ammo_item_id=KUNAI, attack_range=arm, sp=500, max_sp=500, **own),
        "bag": bag,
    }
    cast = (skill(KUNAI_SKILL, range_cells=9), skill(SHURIKEN_SKILL, range_cells=9))
    assert args(plans.see(now_ms=now - 100, skills=cast, **seen))["skill_id"] == KUNAI_SKILL
    done = ticket(
        ActionKind.CAST_UNIT, TicketState.CONFIRMED, created_ms=now - 100, skill_id=KUNAI_SKILL, target="10:1"
    )
    plans.see(now_ms=now, skills=cast, tickets=(done,), **seen)
    later = (skill(KUNAI_SKILL, range_cells=9, ready_at_ms=ready_ms), skill(SHURIKEN_SKILL, range_cells=9))
    return plans.see(now_ms=now + 350, skills=later, **seen)


def test_the_kunai_stays_loaded_while_the_skill_cools_down() -> None:
    out = look(ready_ms=1_800)
    assert out.intent is None and "可以再用" in reasons(out)


def test_what_cools_down_for_long_gives_way_to_the_shuriken() -> None:
    out = look(ready_ms=5_000)
    assert kind(out) is ActionKind.EQUIP_AMMO and args(out)["item_id"] == SHURIKEN


def test_a_weapon_that_reaches_does_not_strike_in_between_either() -> None:
    out = look(ready_ms=1_800, arm=9)
    assert out.intent is None and "可以再用" in reasons(out)


def test_a_weapon_that_reaches_strikes_when_the_skill_takes_longer() -> None:
    assert kind(look(ready_ms=5_000, arm=9, bag=(item(KUNAI, 200, 1),))) is ActionKind.ATTACK


@pytest.mark.parametrize("sp", [0, 9])
def test_without_the_sp_for_it_nobody_waits(sp: int) -> None:
    plans = Plans(profile({**RULES, "attack_skills": [{"skill": KUNAI_SKILL}]}))
    dry = (skill(KUNAI_SKILL, range_cells=9, sp_cost=10, ready_at_ms=1_500),)
    own = me(job_id=NINJA, ammo_item_id=KUNAI, attack_range=1, sp=sp)
    out = plans.see(now_ms=1_000, units=(monster(cell=(107, 100)),), own=own, bag=BOTH, skills=dry)
    assert kind(out) in {ActionKind.ATTACK, ActionKind.MOVE_TO}
