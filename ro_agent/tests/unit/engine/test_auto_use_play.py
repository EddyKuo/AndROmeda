"""What the lines of ``auto_use`` do once they are written out: several things in one line, statuses kept up by items,
healing before potions, and the numbers that were in the code."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import BLUE, RED, WHITE, Plans, damage, item, me, monster, profile, skipped, ticket
from fight_fakes import HEAL, args, kind, reasons, spell

from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.types import ActionKind, Decision, SkillTarget, TicketState

FAST = (37, 38, 39, 40)
FOOD, CONVERTER = 12041, 12114
NEAR = (monster("10:1", (101, 100)),)
HURT = me(hp=500)


def with_words(settings: LoadedProfile) -> LoadedProfile:
    more = {("status", "加速藥水"): Resolved("resolved", name="加速藥水", ids=FAST)}
    return replace(settings, names=NameTable({**settings.names.entries, **more}, "test"))


def items(*rules: dict[str, Any], **config: Any) -> LoadedProfile:
    return with_words(profile({"recovery_items": list(rules), **config}))


def drunk(out: Decision) -> int | None:
    return args(out)["item_id"] if kind(out) is ActionKind.USE_ITEM else None


# --- several things in one line --------------------------------------------------------------------

LINE = (
    {"item": RED, "hp_below": "80%", "cooldown_sec": 1},
    {"item": WHITE, "hp_below": "80%", "cooldown_sec": 1, "or_else": True},
)


def test_the_first_that_is_in_the_bag() -> None:
    both, one = (item(RED, 3), item(WHITE, 3)), (item(WHITE, 3),)
    assert drunk(Plans(items(*LINE)).see(own=HURT, bag=both)) == RED
    out = Plans(items(*LINE)).see(own=HURT, bag=one)
    assert drunk(out) == WHITE
    assert out.intent is not None and "沒有紅色藥水" in out.intent.reason, out.intent.reason


def test_the_second_is_not_for_the_delay_of_the_first() -> None:
    plans, both = Plans(items(*LINE)), (item(RED, 3), item(WHITE, 3))
    assert drunk(plans.see(own=HURT, bag=both, now_ms=0)) == RED
    done = ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, item_id=RED)
    assert drunk(plans.see(own=HURT, bag=both, now_ms=600, tickets=(done,))) is None, "one delay for the whole line"
    assert drunk(plans.see(own=HURT, bag=both, now_ms=1_100)) == RED


def test_a_line_that_kept_some_goes_on_with_the_next() -> None:
    keeps = ({**LINE[0], "keep_at_least": 3}, {**LINE[1], "keep_at_least": 3})
    assert drunk(Plans(items(*keeps)).see(own=HURT, bag=(item(RED, 3), item(WHITE, 4)))) == WHITE


def test_a_long_line_that_is_not_there_is_told_once() -> None:
    many = [{"item": 20_000 + n, "hp_below": "80%", "or_else": n > 0} for n in range(12)]
    out = Plans(items(*many)).see(own=HURT, bag=())
    told = [s for s in out.skipped if s.label.startswith("2000")]
    assert len(told) == 1 and "等 12 種" in told[0].label, reasons(out)


def test_the_reason_names_only_the_status_that_is_there() -> None:
    settings = items({"item": WHITE, "when_status_active": [883, 887]})
    out = Plans(settings).see(own=me(statuses=(883,)), bag=(item(WHITE, 5),))
    assert out.intent is not None and out.intent.reason == "有中毒狀態，剩 5 瓶"


# --- a status that an item keeps up -----------------------------------------------------------------


def keeps_up(item_id: int = FOOD, status: Any = 241, **more: Any) -> dict[str, Any]:
    return {"item": item_id, "when_status_missing": [status], **more}


def test_an_item_for_a_missing_status() -> None:
    settings, bag = items(keeps_up()), (item(FOOD, 5),)
    out = Plans(settings).see(own=me(), bag=bag)
    assert drunk(out) == FOOD and out.intent is not None and "沒有 241 狀態" in out.intent.reason
    assert out.intent.source == settings.where("config", "recovery_items", 0)
    assert drunk(Plans(settings).see(own=me(statuses=(241,)), bag=bag)) is None
    assert drunk(Plans(settings).see(own=me(statuses=None), bag=bag)) is None, "not known is not missing"


def test_it_waits_for_what_is_more_urgent() -> None:
    settings = items(keeps_up(), {"item": WHITE, "hp_below": "60%"})
    assert drunk(Plans(settings).see(own=HURT, bag=(item(FOOD, 5), item(WHITE, 5)))) == WHITE


def test_only_for_the_fight() -> None:
    settings, bag = items(keeps_up(only_when_fighting=True)), (item(FOOD, 5),)
    idle = Plans(settings).see(own=me(), bag=bag)
    assert drunk(idle) is None and "沒有要打的怪" in reasons(idle)
    assert drunk(Plans(settings).see(own=me(), bag=bag, units=NEAR)) == FOOD


def test_what_shows_no_effect_is_not_taken_again_and_again() -> None:
    plans, bag = Plans(items(keeps_up())), (item(FOOD, 9),)
    taken: list[int] = []
    for now in range(0, 120_000, 1_000):
        done = [ticket(ActionKind.USE_ITEM, TicketState.CONFIRMED, str(at), at, item_id=FOOD) for at in taken[-1:]]
        if drunk(plans.see(own=me(), bag=bag, now_ms=now, tickets=tuple(done))) == FOOD:
            taken.append(now)
    assert taken == [0, 10_000]


def test_the_players_own_line_for_speed_goes_before_the_usual() -> None:
    """Without one the best is drunk; with one it is the one of the line, and only when the line says so."""
    bag, knight = (item(645, 3), item(657, 3)), me(job_id=7, base_level=90)
    usual = {"boosts": {"enabled": True}}
    assert drunk(Plans(profile({}, items=usual)).see(own=knight, bag=bag, units=NEAR)) == 657
    rule = keeps_up(645, "加速藥水", min_aggressives=2)
    own = with_words(profile({"recovery_items": [rule]}, items={"boosts": {"enabled": True, "speed": [645]}}))
    assert drunk(Plans(own).see(own=knight, bag=bag, units=NEAR)) is None
    crowd = tuple(monster(f"{n}:1", (101, 100), attacking_us=True) for n in (10, 11))
    assert drunk(Plans(own).see(own=knight, bag=bag, units=crowd)) == 645
    assert drunk(Plans(own).see(own=replace(knight, statuses=(39,)), bag=bag, units=crowd)) is None


def test_which_potions_of_speed_may_be_drunk() -> None:
    bag, knight = (item(645, 3), item(657, 3)), me(job_id=7, base_level=90)
    for speed, wanted in (([645, 657], 645), ([656], None), ([], None)):
        settings = profile({}, items={"boosts": {"enabled": True, "speed": speed}})
        assert drunk(Plans(settings).see(own=knight, bag=bag, units=NEAR)) == wanted


# --- healing before a potion ------------------------------------------------------------------------


def test_healing_that_stands_above_the_potion() -> None:
    heal = {"skill": HEAL, "level": 5, "hp_below": "60%"}
    potion = {"item": WHITE, "hp_below": "60%"}
    skills, bag = (spell(target=SkillTarget.SELF),), (item(WHITE, 5),)
    first = profile({"buffs": [heal], "recovery_items": [{**potion, "after_skills": 1}]})
    out = Plans(first).see(own=HURT, skills=skills, bag=bag)
    assert args(out).get("skill_id") == HEAL, reasons(out)
    assert out.intent is not None and "HP 50% < 60%" in out.intent.reason, out.intent.reason
    assert drunk(Plans(first).see(own=replace(HURT, sp=0), skills=skills, bag=bag)) == WHITE, "no SP for it"
    below = profile({"buffs": [heal], "recovery_items": [potion]})
    assert drunk(Plans(below).see(own=HURT, skills=skills, bag=bag)) == WHITE


def test_spheres_are_gathered_as_many_as_the_level_gives() -> None:
    settings = profile({"buffs": [{"skill": 261, "spirits_below": 5}]})
    skills = (spell(261, target=SkillTarget.SELF, level=3),)
    for spirits, casts in ((2, True), (3, False), (None, False)):
        out = Plans(settings).see(own=replace(me(), spirits=spirits), skills=skills)
        assert (out.intent is not None and args(out).get("skill_id") == 261) is casts, reasons(out)


# --- sitting, flying ----------------------------------------------------------------------------------


@pytest.mark.parametrize(("always", "sits"), [([], False), (["hp"], True)])
def test_a_line_for_sitting_holds_though_there_are_potions(always: list[str], sits: bool) -> None:
    sit = {"enabled": True, "hp_enter": "60%", "hp_exit": "90%", "only_when_needed": True, "always": always}
    settings = profile({"sit_auto": sit, "recovery_items": [{"item": WHITE, "hp_below": "30%"}]})
    out = Plans(settings).see(own=HURT, bag=(item(WHITE, 5),))
    assert (kind(out) is ActionKind.SET_SITTING) is sits, reasons(out)


@pytest.mark.parametrize(("pct", "flies"), [(3, False), (0, True)])
def test_how_little_is_no_reason_to_fly(pct: int, flies: bool) -> None:
    auto = {"enabled": True, "scratch_pct": pct}
    settings = profile({"teleport_auto": auto, "lock_map": {"max_hostiles": 2}})
    crowd = tuple(monster(f"{n}:1", (101, 100), attacking_us=True) for n in (10, 11, 12))
    out = Plans(settings).see(own=me(), units=crowd, bag=(item(601, 5),), events=(damage("10:1", "self", 5),))
    assert (drunk(out) == 601) is flies, (kind(out), reasons(out))


def test_the_share_of_hp_that_counts_as_nearly_dead() -> None:
    for limit, leaves in (("25%", False), ("60%", True)):
        settings = profile({"teleport_auto": {"enabled": True, "critical_below": limit}, "recovery_items": []})
        out = Plans(settings).see(own=HURT, bag=(item(601, 5),), units=(monster(attacking_us=True),))
        assert (drunk(out) == 601) is leaves, reasons(out)


def test_a_syrup_for_the_foe_of_a_quest_is_the_players_to_choose() -> None:
    boosts = profile({}, items={"boosts": {"foe_sp_below": "30%", "foe_syrups": 4}}).settings.items.boosts
    assert (str(boosts.foe_sp_below), boosts.foe_syrups) == ("30%", 4)
    assert skipped(Plans(items({"item": BLUE, "sp_below": "20%"})).see(own=me()), "藍色藥水")
