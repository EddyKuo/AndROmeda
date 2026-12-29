"""How much may be spent, and on what."""

from __future__ import annotations

from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import setbacks
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import BOW_ZENY, Situation
from ro_agent.behavior.town import goods, next_job
from ro_agent.behavior.town.money import For
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Mode
from ro_agent.sources.mock_town import demo_profile

ALL = {what: 10_000 for what in For}


def left(
    monkeypatch: pytest.MonkeyPatch,
    *,
    zeny: int | None = 10_000,
    game: tuple[int | None, int | None] = (None, None),
    aside: int = 0,
    no_bow: bool = False,
    allowance: int | None = None,
    spent: int = 0,
    **config: Any,
) -> dict[For, int]:
    """``game``: what it lets us spend at once, and in all."""
    config = {"town_service": {"min_zeny_reserve": 0}, **config}
    plan, memory = demo_profile(**config), Memory()
    town = Town(lambda world: setattr(world, "me", replace(world.me, zeny=zeny)), profile=plan)
    frame = replace(town.world.frame(1), pay_once=game[0], pay_left=game[1])
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE, counters={"zeny_spent": spent}), memory, (), None, True)
    memory.town.allowance = allowance
    monkeypatch.setattr(progress, "set_aside", lambda s: aside)
    monkeypatch.setattr(Situation, "no_bow", property(lambda s: no_bow))
    assert goods.budget(s) == goods.budget(s, For.TRIP)
    return {what: goods.budget(s, what) for what in For}


def test_what_is_put_by_is_touched_only_by_what_it_is_for(monkeypatch: pytest.MonkeyPatch) -> None:
    assert left(monkeypatch) == ALL
    usual = {For.TRIP: 7_000, For.PURCHASE: 7_000}
    reserve = {"town_service": {"min_zeny_reserve": 3_000}}
    assert left(monkeypatch, **reserve) == ALL | usual | {For.BOW: 7_000}
    assert left(monkeypatch, aside=3_000) == ALL | usual
    held = 10_000 - BOW_ZENY
    assert left(monkeypatch, no_bow=True) == ALL | {For.TRIP: held, For.PURCHASE: held}
    saved = {"goal": {"zeny": 9_900}}
    assert left(monkeypatch, **saved) == ALL | {For.TRIP: 100, For.PURCHASE: 100, For.BOW: BOW_ZENY}


@pytest.mark.parametrize(
    ("job", "base", "kept"),
    [(50, 99, 100_000), (50, 150, 100_000), (25, 99, 50_000), (50, 66, 29_629), (50, 33, 3_703), (1, 98, 2_000)],
)
def test_the_money_for_the_next_job_is_put_by_as_its_levels_come(
    monkeypatch: pytest.MonkeyPatch, job: int, base: int, kept: int
) -> None:
    plan = demo_profile(job_change=[{"to": "神工匠"}])
    town = Town(lambda world: setattr(world, "me", replace(world.me, job_level=job, base_level=base)), profile=plan)
    s = Situation(PlanContext(town.world.frame(1), plan, (), Mode.ACTIVE), Memory(), (), None, True)
    monkeypatch.setattr(next_job, "following", lambda s: 0)
    monkeypatch.setattr(next_job, "quest_for", lambda s, entry: SimpleNamespace(zeny=100_000))
    monkeypatch.setattr(next_job, "level_of", lambda s, entry: 50)
    monkeypatch.setattr(next_job, "base_level_of", lambda s, entry: 99)
    assert progress.put_by(s) == kept


@pytest.mark.parametrize("zeny", [None, 0])
def test_nothing_comes_of_nothing(monkeypatch: pytest.MonkeyPatch, zeny: int | None) -> None:
    assert set(left(monkeypatch, zeny=zeny).values()) == {0}


def test_the_limits_of_the_player_hold_whatever_it_is_for(monkeypatch: pytest.MonkeyPatch) -> None:
    in_a_talk = {For.FARE: 900, For.FEE: 900}
    # What is paid in a talk is no purchase: only what is left in all counts there.
    assert left(monkeypatch, game=(500, 900)) == dict.fromkeys(For, 500) | in_a_talk
    assert left(monkeypatch, game=(0, 0)) == dict.fromkeys(For, 0)
    goal = {"goal": {"max_zeny_spent": 2_000}}
    assert left(monkeypatch, spent=1_800, **goal) == dict.fromkeys(For, 200) | {For.FEE: 10_000}
    assert left(monkeypatch, spent=2_500, **goal) == dict.fromkeys(For, 0) | {For.FEE: 10_000}


def test_after_a_purchase_over_the_limit_one_costs_no_more_than_half_of_it(monkeypatch: pytest.MonkeyPatch) -> None:
    assert left(monkeypatch, allowance=400) == ALL | {For.PURCHASE: 400, For.BOW: 400}


def test_after_a_sale_the_old_limits_do_not_count(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live with the CPU full: 340 Zeny from a sale, told 2.3 s later that it may be spent, and the lesson that
    brings the wings of a novice was given up for want of 10 Zeny."""
    memory, plan, town = Memory(), demo_profile(), Town()

    def old(at: int, zeny: int, may: int) -> bool:
        frame = replace(town.world.frame(1), now_ms=at, pay_once=may, pay_left=may)
        context = PlanContext(replace(frame, self=replace(frame.self, zeny=zeny)), plan, (), Mode.ACTIVE)
        setbacks._see_the_sale(context, memory.town)
        return setbacks.limits_are_old(Situation(context, memory, (), None, True))

    assert not old(1_000, 0, 0)
    assert old(2_000, 340, 0)
    assert old(5_000, 340, 0)
    assert not old(5_300, 340, 340)
    assert old(6_000, 680, 340)
    assert not old(20_000, 680, 340), "the player allows no more"
