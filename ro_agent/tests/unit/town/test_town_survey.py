"""What the console is told of the round: it follows the trips, and the trips do not notice."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine.play import Fate, Play, Stage, Survey
from ro_agent.engine.types import RunState
from ro_agent.sources.mock_town import ARROW, FIELD, JELLOPY, SPARE_BOW, WHITE_POTION, TownWorld, demo_profile, new_item

ITEMS = {"supplies": {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}}, "sell_whitelist": ["傑勒比結晶"]}


def play(town: Town) -> Play:
    found = town.controller.view().play
    assert found is not None
    return found


def full_bag(world: TownWorld) -> None:
    world.bag.append(new_item(100, SPARE_BOW, 1, identified=False))
    world.give(JELLOPY, max(0, 279 - world.has(JELLOPY)))
    world._remove(world.bag, next(i.index for i in world.bag if i.item_id == WHITE_POTION), 8)
    world.me = replace(world.me, weight=6_100)


async def test_the_stages_of_a_round_and_what_it_brought() -> None:
    town = await Town(profile=demo_profile(ITEMS)).begin()
    seen: list[Stage | None] = []

    def round_done() -> bool:
        stage = play(town).survey.stage
        if not seen or seen[-1] is not stage:
            seen.append(stage)
        return play(town).rounds >= 1

    await town.until(lambda: town.controller.view().stats.kills >= 2)
    assert play(town).survey.stage is Stage.HUNT and play(town).rounds == 0
    full_bag(town.world)
    await town.until(round_done, 6_000)
    order = [stage for stage in seen if stage in (Stage.HUNT, Stage.RETURN, Stage.STORE, Stage.SELL, Stage.TRAVEL)]
    first = [order.index(stage) for stage in (Stage.HUNT, Stage.RETURN, Stage.STORE, Stage.SELL, Stage.TRAVEL)]
    assert first == sorted(first), seen
    assert seen[-1] is Stage.HUNT
    ways = {(moved.item_id, moved.how) for moved in play(town).moved}
    assert (JELLOPY, "sold") in ways and (SPARE_BOW, "stored") in ways
    assert play(town).zeny_change not in (None, 0)
    kills = town.controller.view().stats.kills
    assert sum(minute.kills for minute in play(town).minutes) == kills


async def test_what_happens_to_each_thing() -> None:
    town = await Town(profile=demo_profile(ITEMS)).begin()
    full_bag(town.world)
    await town.until(lambda: town.controller.view().play is not None)
    survey = play(town).survey
    assert survey.bag is not None
    frame = town.tape.frames[-1]
    assert [thing.index for thing in survey.bag] and len(survey.bag) == len(frame.bag)
    ids = {item.index: item.item_id for item in frame.bag}
    fates = {ids[thing.index]: thing for thing in survey.bag}
    assert fates[JELLOPY].fate is Fate.SELL and fates[SPARE_BOW].fate is Fate.STORE
    assert fates[ARROW].fate in (Fate.WORN, Fate.KEEP)
    assert all(thing.why for thing in survey.bag)
    arrows = next(stock for stock in survey.stocks if stock.item_id == ARROW)
    assert (arrows.least, arrows.wanted) == (100, 900) and arrows.have > 0


class Unwatched(RulePlanner):
    survey: Any = None


async def test_looking_changes_nothing() -> None:
    told = []
    for planner in (RulePlanner(), Unwatched()):
        town = Town(profile=demo_profile(ITEMS))
        town.controller._planner = planner
        await town.begin()
        full_bag(town.world)
        await town.until(lambda town=town: len(town.tape.sent) >= 60, 6_000)
        told.append([(name, intent.label) for name, intent in town.tape.sent[:60]])
    assert told[0] == told[1]


async def test_a_mistake_in_it_is_told_once_and_stops_nothing(monkeypatch: pytest.MonkeyPatch) -> None:
    def broken(*_: Any) -> Survey:
        raise KeyError("x")

    monkeypatch.setattr(RulePlanner, "survey", broken)
    town = await Town().begin()
    await town.until(lambda: town.controller.view().stats.kills >= 1)
    assert town.state is RunState.RUNNING
    assert play(town).survey == Survey()
    assert sum("算不出來" in entry.text for entry in town.controller.view().log) <= 1
    assert town.world.me.map == FIELD
