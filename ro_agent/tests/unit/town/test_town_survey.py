"""What the console is told of the round: it follows the trips, and the trips do not notice."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import survey
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import errands, state, trip
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.play import Fate, Play, Stage, Survey
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, RunState
from ro_agent.rules.gear_table import GEAR
from ro_agent.sources.mock_town import (
    ARROW,
    CATEGORIES,
    FIELD,
    GLASS,
    JELLOPY,
    SPARE_BOW,
    TOWN,
    WEIGHTS,
    WHITE_POTION,
    TownWorld,
    demo_profile,
    new_item,
)
from ro_agent.sources.mock_town import NAMES as NAMES_OF
from ro_agent.ui.hero import hero
from ro_agent.ui.parts import stocks, vitals

ITEMS = {"supplies": {"箭矢": {"min": 100, "keep": 900, "buy_to": 900}}, "sell_whitelist": ["傑勒比結晶"]}


# Every errand that there is, as the round calls it.
NAMES = (
    *("save", "wear", "repair", "glass", "identify", "unload:1", "arrows", "shop", "shop:1", "storage", "fetch"),
    *("fill:0", "steed", "gear", "cards", "refine", "pushcart", "quest:7", "job", "academy", "lessons", "back"),
    *("far_arrows", "brew", "brew_tools", "old_pharmacist"),
)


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


@pytest.mark.parametrize("name", NAMES)
def test_every_errand_has_its_words(name: str) -> None:
    """To fetch a bird, and to have things identified, was "back to town" for the player."""
    memory = Memory()
    memory.town.trip = Trip("steed", "要辦事", 0, leaving=False, now=name)
    town = Town(lambda world: setattr(world, "me", replace(world.me, map=TOWN)))
    s = Situation(PlanContext(town.world.frame(1), demo_profile(), (), Mode.ACTIVE), memory, (), None, True)
    stage, part = survey._errand(s, memory.town.trip)
    assert stage is not Stage.RETURN and part != "回城"
    # Of the shop this one says which half of it.
    assert trip.progress(memory) == f"要辦事｜{'買賣補給' if name.startswith('shop') else part}"


def test_no_errand_is_forgotten_in_the_table() -> None:
    assert {state.kind_of(name) for name in NAMES} - {"back"} == errands.ERRANDS.keys()
    with pytest.raises(KeyError):
        errands._to_do(Trip("x", "", 0), [("laundry", False)])
    with pytest.raises(KeyError):
        errands.at_work(Trip("x", "", 0, leaving=False, now="laundry"))


async def test_what_happens_to_each_thing() -> None:
    town = await Town(profile=demo_profile(ITEMS)).begin()
    full_bag(town.world)
    await town.until(lambda: town.controller.view().play is not None)
    seen = play(town).survey
    assert seen.bag is not None
    frame = town.tape.frames[-1]
    assert [thing.index for thing in seen.bag] and len(seen.bag) == len(frame.bag)
    ids = {item.index: item.item_id for item in frame.bag}
    fates = {ids[thing.index]: thing for thing in seen.bag}
    assert fates[JELLOPY].fate is Fate.SELL and fates[SPARE_BOW].fate is Fate.STORE
    assert fates[ARROW].fate in (Fate.WORN, Fate.KEEP)
    assert all(thing.why for thing in seen.bag)
    arrows = next(stock for stock in seen.stocks if stock.item_id == ARROW)
    assert (arrows.least, arrows.wanted) == (100, 900) and arrows.have > 0


def _shown(
    change: Callable[[TownWorld], None], items: dict[str, Any], memory: Memory | None = None, **config: Any
) -> dict[int, tuple[Fate, str]]:
    """What is said of each thing in the bag."""
    plan = demo_profile({"sell_whitelist": ["傑勒比結晶"], **items}, **config)
    frame = Town(change, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory or Memory(), (), None, True)
    said = {thing.index: (thing.fate, thing.why) for thing in survey._bag(s)}
    return {item.item_id: said[item.index] for item in frame.bag}


def _told(change: Callable[[TownWorld], None], items: dict[str, Any], memory: Memory | None = None) -> dict[int, str]:
    """Of each thing that stays in the bag."""
    return {item_id: why for item_id, (fate, why) in _shown(change, items, memory).items() if fate is Fate.KEEP}


NOTHING = {"sell_whitelist": [], "default_excess": "store"}
OTHERS = {**NOTHING, "sell_whitelist": ["白色藥水"]}


@pytest.mark.parametrize(
    ("items", "config", "fate", "why"),
    [
        ({}, {}, Fate.SELL, "可以賣"),
        (OTHERS, {}, Fate.STORE, "不在可賣清單"),
        (NOTHING, {}, Fate.STORE, "沒有要賣"),
        ({**OTHERS, "sell_others_below_zeny": 30_000}, {}, Fate.SELL, "錢不夠"),
        ({**OTHERS, "default_excess": "keep"}, {}, Fate.KEEP, "設定為留在身上"),
        ({"supplies": {"傑勒比結晶": {"keep": 20, "excess": "store"}}, "sell_whitelist": []}, {}, Fate.STORE, "20 個"),
        ({"supplies": {"傑勒比結晶": {"keep": 900}}, "sell_whitelist": []}, {}, Fate.KEEP, "要帶 900 個"),
        ({}, {"town_service": {"auto_sell_whitelist": False}}, Fate.STORE, "自動賣東西"),
        (OTHERS, {"town_service": {"auto_storage": False}}, Fate.KEEP, "自動存倉"),
        ({}, {"town_service": {"enabled": False}}, Fate.KEEP, "自動回城"),
        (OTHERS, {"goal": {"stock": {"傑勒比結晶": 500}}}, Fate.STORE, "目標數量（stock）"),
    ],
)
def test_the_reason_is_that_of_the_rule_which_decided(
    items: dict[str, Any], config: dict[str, Any], fate: Fate, why: str
) -> None:
    def change(world: TownWorld) -> None:
        world.give(JELLOPY, 100)
        world.me = replace(world.me, zeny=9_000)

    shown = _shown(change, items, **config)[JELLOPY]
    assert shown[0] is fate and why in shown[1], shown


@pytest.mark.parametrize("kind", [ActionKind.SHOP_SELL, ActionKind.STORAGE_PUT])
def test_what_was_refused_on_this_trip_says_so(kind: ActionKind) -> None:
    memory = Memory()
    trip_ = memory.town.trip = Trip("bag_full", "", 0, leaving=False)
    trip_.refused[kind] = {JELLOPY: "不收"}
    items = {} if kind is ActionKind.SHOP_SELL else OTHERS
    fate, why = _shown(lambda world: world.give(JELLOPY, 100), items, memory)[JELLOPY]
    assert "這趟被拒絕：不收" in why and fate is (Fate.STORE if kind is ActionKind.SHOP_SELL else Fate.KEEP)


def test_gear_that_is_about_to_be_worn_says_so(monkeypatch: pytest.MonkeyPatch) -> None:
    """All of it was "the settings keep it", and there is no such row in the settings."""
    better = 1713
    for table, about in ((NAMES_OF, "亞伯雷弓"), (CATEGORIES, "equipment"), (WEIGHTS, 1_500)):
        monkeypatch.setitem(table, better, about)  # type: ignore[arg-type]

    def change(world: TownWorld) -> None:
        world.me = replace(world.me, base_level=GEAR[better].level)
        world.bag.append(replace(new_item(200, SPARE_BOW, 1), item_id=better, fits_in=GEAR[better].slots))

    assert "要換上" in _told(change, {"gear": {"enabled": True}})[better]


def test_what_waits_for_a_magnifier_says_so() -> None:
    memory = Memory()
    memory.town.trip = Trip("bag_full", "", 0, leaving=False)

    def change(world: TownWorld) -> None:
        world.give(GLASS, 3)
        world.bag.append(new_item(200, SPARE_BOW, 1, identified=False))

    told = _told(change, {"identify": {"enabled": True}}, memory)
    assert "鑑定" in told[SPARE_BOW] and "鑑定" in told[GLASS]


NOTHING_THERE = {"auto_storage": False, "auto_sell_whitelist": False, "shop_npc": ""}


@pytest.mark.parametrize(("town_service", "goes"), [({}, True), ({"enabled": False}, False), (NOTHING_THERE, False)])
async def test_a_trip_that_there_will_not_be_is_not_spoken_of(town_service: dict[str, Any], goes: bool) -> None:
    items = {"supplies": {"箭矢": {"min": 50, "keep": 900, "buy_to": 900}}}
    town = await Town(profile=demo_profile(items, town_service=town_service)).begin()
    await town.until(lambda: town.controller.view().play is not None and play(town).survey.stage is Stage.HUNT)
    view = town.controller.view()
    assert "箭矢" in stocks(view, 60, 6).plain
    assert ("低於 50 回城" in stocks(view, 60, 6).plain) is goes
    assert ("負重到 75%" in hero(view, 120, 9).plain) is goes and ("箭矢低於 50" in hero(view, 120, 9).plain) is goes
    assert ("回城" in vitals(view, 60)[-1].plain) is goes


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


def test_looking_decides_nothing_for_the_trip() -> None:
    """Whether the money is short is settled when the first thing is to be sold, in town and with the fares paid. Seen
    from the console it was settled out in the field already, so with and without one a trip sold other things."""
    plan = demo_profile({**ITEMS, "sell_whitelist": [], "sell_others_below_zeny": 30_000})
    town = Town(profile=plan)
    full_bag(town.world)
    memory = Memory()
    trip = memory.town.trip = Trip("bag", "包包滿了", 0)
    survey.look(PlanContext(town.world.frame(1), plan, (), Mode.ACTIVE), memory, True)
    assert (trip.short, trip.poor) == (None, False)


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
