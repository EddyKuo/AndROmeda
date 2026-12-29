"""What is reckoned once in a look, and what makes it be reckoned again (behavior/once.py)."""

from __future__ import annotations

from dataclasses import replace

import facts_guard
import pytest
from test_town_potions import SHOP, auto, bare
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import departure, goods
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode
from ro_agent.sources.mock_town import ARROW, FIELD, RED_POTION, WHITE_POTION, demo_profile


def look(town: Town, memory: Memory | None = None) -> Situation:
    context = PlanContext(town.world.frame(1), town.source.profile, (), Mode.ACTIVE)
    return Situation(context, memory or Memory(), (), None, True)


def test_the_first_one_who_asks_has_the_work() -> None:
    asked: list[int | None] = []

    @once_a_look(lambda s: (s.quest, s.memory.town.trip))
    def level(s: Situation) -> int | None:
        asked.append(s.me.base_level)
        return s.me.base_level

    s = look(Town())
    assert level(s) == level(s) == s.me.base_level and len(asked) == 1
    # Another frame, also in the middle of a look: nothing of the old one is left.
    grown = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, base_level=7))))
    assert (level(grown), level(s), len(asked)) == (7, s.me.base_level, 2)


def test_a_trip_that_begins_within_a_look_changes_what_is_wanted() -> None:
    """One step begins it and the next ones ask. In the field the bag is to hold what was planned for the hunt; on a
    trip what fits beside all else that is bought. A list from before the trip would send us back for more."""
    drinks = [{"item": "白色藥水", "hp_below": "50%"}, {"item": "紅色藥水", "hp_below": "70%"}]
    plan = demo_profile(
        {"potions": {"enabled": True}, "supplies": {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}}},
        town_service={"goods": {SHOP: {RED_POTION: 10, WHITE_POTION: 1_200}}},
        recovery_items=drinks,
    )
    memory = Memory()
    memory.town.weights[ARROW] = 10
    s = look(Town(profile=plan), memory)
    before = goods.supplies(s)
    assert goods.supplies(s) is before
    departure.start(s, "no_supply", "藥水用完了")
    on_trip = goods.supplies(s)
    assert on_trip != before and on_trip == goods.supplies(look(Town(profile=plan), memory))
    # The errand settles what is bought: from then on it is that, whatever is in the bag.
    assert memory.town.trip is not None
    memory.town.trip.potions = {RED_POTION: 3}
    assert [supply.buy_to for item_id, _, supply in goods.supplies(s) if item_id == RED_POTION] == [3]
    memory.town.trip = None
    assert goods.supplies(s) == before


async def test_nothing_that_is_kept_is_out_of_date(monkeypatch: pytest.MonkeyPatch) -> None:
    """All the way: off to town, to the shop, and back to the hunt."""
    wrong = facts_guard.watch(monkeypatch)
    town = await Town(lambda world: bare(world, 9_000), profile=auto()).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)))
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)) and town.world.me.map == FIELD)
    assert not wrong, wrong[0]
