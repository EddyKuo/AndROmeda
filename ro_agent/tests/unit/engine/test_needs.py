"""What the server would refuse is not asked for (behavior.needs), and what it goes on refusing is left alone."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import Plans, item, me, monster, profile, skill, ticket
from fight_fakes import args, kind, reasons

from ro_agent.engine.types import ActionKind, SkillTarget, TicketState

GUARD, WARM = 249, 429
SWORD, BIG_SWORD, SHIELD = 1101, 1151, 2101


def on(item_id: int, slots: int) -> Any:
    return replace(item(item_id, 1), equipped=True, worn_in=slots, category="equipment")


def buff(skill_id: int, **more: Any) -> dict[str, Any]:
    return {"buffs": [{"skill": skill_id, "cooldown_sec": 1, **more}]}


def test_auto_guard_waits_for_a_shield() -> None:
    settings, own = profile(buff(GUARD)), (skill(GUARD, SkillTarget.SELF),)
    bare = Plans(settings).see(skills=own, bag=(on(SWORD, 2),))
    assert kind(bare) is not ActionKind.CAST_UNIT and "盾牌" in reasons(bare)
    # A weapon for both hands fills the place of the shield and is none.
    assert "盾牌" in reasons(Plans(settings).see(skills=own, bag=(on(BIG_SWORD, 34),)))
    assert args(Plans(settings).see(skills=own, bag=(on(SWORD, 2), on(SHIELD, 32))))["skill_id"] == GUARD


@pytest.mark.parametrize(
    ("skill_id", "own", "bag", "why"),
    [
        (2253, {}, (), "要用掉7940"),
        (523, {}, (), "飛鏢"),
        (2256, {"mounts": ()}, (), "魔導機甲"),
        (46, {"mounts": ("魔導機甲",), "ammo_item_id": 1750}, (item(1750, 100),), "開著魔導機甲"),
        (129, {"falcon": False}, (), "獵鷹"),
        (5466, {"statuses": ()}, (), "要先有"),
        (267, {"spirits": 0}, (), "現在 0 個"),
        (46, {"ammo_item_id": 1750}, (on(SWORD, 2), item(1750, 100)), "要拿弓"),
        (69, {}, (), "兩個服事系"),
    ],
)
def test_what_is_wanting_is_told(skill_id: int, own: dict[str, Any], bag: Any, why: str) -> None:
    settings = profile({"attack_skills": [{"skill": skill_id}]})
    out = Plans(settings).see(units=(monster(),), skills=(skill(skill_id),), own=me(**own), bag=bag)
    assert kind(out) is not ActionKind.CAST_UNIT and why in reasons(out)


def test_the_ammunition_that_a_skill_takes_goes_on_first() -> None:
    settings = profile({"attack_skills": [{"skill": 523}], "combat": {"auto_ammo": [13255, 13250]}})
    seen: dict[str, Any] = {"units": (monster(),), "skills": (skill(523),)}
    bag = (item(13255, 200), item(13250, 200))
    plans = Plans(settings)
    out = plans.see(**seen, own=me(ammo_item_id=13255), bag=bag)
    assert kind(out) is ActionKind.EQUIP_AMMO and args(out)["item_id"] == 13250
    # And stays on, though the other one is first in the list.
    assert args(plans.see(**seen, own=me(ammo_item_id=13250), bag=bag, now_ms=1_000))["skill_id"] == 523


def test_the_third_refusal_in_a_row_is_the_last_for_long() -> None:
    settings, own = profile(buff(142)), (skill(142, SkillTarget.SELF),)
    plans = Plans(settings)
    now, asked = 0, 0
    for turn in range(3):
        out = plans.see(skills=own, now_ms=now)
        assert kind(out) is ActionKind.CAST_UNIT
        asked += 1
        no = ticket(ActionKind.CAST_UNIT, TicketState.REJECTED, f"c-{turn}", now, skill_id=142, target="self")
        out = plans.see(skills=own, now_ms=now + 100, tickets=(replace(no, reason="ServerRefused: cause 110"),))
        now += 100_000
    assert "連續 3 次" in reasons(plans.see(skills=own, now_ms=now)) and asked == 3
    # On another map it may be otherwise.
    assert kind(plans.see(skills=own, now_ms=now + 1_000, own=me(map="pay_fild01"))) is ActionKind.CAST_UNIT


def test_a_spirit_is_told_once_what_to_do() -> None:
    summon, control, wind = 2459, 2456, 992
    rules = [{"skill": summon, "level": 1, "cooldown_sec": 600}, {"skill": control, "level": 1, "cooldown_sec": 5}]
    own = (skill(summon, SkillTarget.SELF, level=3), skill(control, SkillTarget.SELF))
    plans = Plans(profile({"buffs": rules}))
    assert "沒有剛召喚來的精靈" in reasons(plans.see(skills=own, bag=()))

    asked, done = [], ()
    for now in range(0, 60_000, 10_000):
        out = plans.see(skills=own, bag=(item(wind, 3),), now_ms=now, tickets=done)
        if kind(out) is ActionKind.CAST_UNIT:
            asked.append(args(out)["skill_id"])
            done = (ticket(ActionKind.CAST_UNIT, TicketState.CONFIRMED, f"c-{now}", now, **args(out)),)
    assert asked == [summon, control]
