"""Maps one gate behind those of the free warper (rules/gates.py)."""

from __future__ import annotations

from dataclasses import replace

import pytest
from town_fakes import Town

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Halt, Situation
from ro_agent.behavior.town import travel
from ro_agent.behavior.town.places import Place
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Intent, Mode, RunState
from ro_agent.rules import gates
from ro_agent.sources import mock_town
from ro_agent.sources.mock_town import SPARE, TOWN, WING, Npc, Page, Script, TownWorld, demo_profile
from ro_agent.sources.mock_world import Monster

FLY_WING = 601
DOOR, FRIEND = (150, 100), (170, 100)


@pytest.mark.parametrize(
    ("here", "goal", "gate"),
    [
        ("prontera", "pay_d03_i", None),
        ("prontera", "tur_d04_i", "tur_d03_i"),
        ("tur_d03_i", "tur_d04_i", "tur_d04_i"),
        # Further in than the ground: the way out is one that the client knows.
        ("tur_d04_i", "tur_d03_i", None),
        ("TUR_D04_I", "tur_d04_i", None),
        (None, "ice_d03_i", "ice_d03_i"),
        ("prontera", "gef_d01_i", "gef_d01_i"),
        # One behind the other: the village of the grey wolves, their wood, the lower maze.
        ("prontera", "oz_dun02", "gw_fild01"),
        ("gw_fild01", "oz_dun02", "oz_dun01"),
        ("gw_fild01", "gw_fild02", "gw_fild02"),
    ],
)
def test_the_next_gate(here: str | None, goal: str, gate: str | None) -> None:
    assert gates.on_the_way(here, goal) == (gates.GATES[gate] if gate else None)


def through(world: TownWorld) -> None:
    world.enter(SPARE, (200, 200), expected=False)


async def town_with(world_of: list[Npc]) -> Town:
    def build(world: TownWorld) -> None:
        world.enter(TOWN, (160, 100), expected=True)
        world.npcs.extend(world_of)

    return await Town(build, profile=demo_profile(lock_map={"map": SPARE, "waypoints": [[210, 205]]})).begin()


# Mirko at the third, Father Grimm in Geffen Dungeon at the fifth.
@pytest.mark.parametrize("at", [3, 5])
async def test_who_lets_one_in_only_after_some_talks(monkeypatch: pytest.MonkeyPatch, at: int) -> None:
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 1))
    talks: list[int] = []

    def guard(world: TownWorld) -> Script:
        talks.append(1)
        yield Page("next", "...")
        if len(talks) < at:
            yield Page("close", "Call me back when you're ready")
            return
        if (yield Page("menu", "Are you ready?", ("Okay", "Later"))) == 0:
            through(world)

    town = await town_with([Npc(91, "Mirko", TOWN, DOOR, guard)])
    await town.until(lambda: town.world.me.map == SPARE)
    await town.until(lambda: bool(town.sent(ActionKind.ATTACK)))
    assert town.state is RunState.RUNNING and len(talks) == at, town.why


@pytest.mark.parametrize("mute", [False, True])
async def test_his_friend_is_to_be_talked_to_first(monkeypatch: pytest.MonkeyPatch, mute: bool) -> None:
    gate = gates.Gate(TOWN, DOOR, (200, 200), 1, first=((TOWN, FRIEND),))
    monkeypatch.setitem(gates.GATES, SPARE, gate)
    told: list[int] = []
    # Seen live: a minute on the way to his friend, and the wing took us back to the free warper.
    asked: list[int] = []
    monkeypatch.setattr(travel, "_long_on_foot", lambda s, going, place: asked.append(s.memory.town.gate_stop))

    def friend(world: TownWorld) -> Script:
        for page in range(56):
            yield Page("next", f"It was three months ago ({page})")
        told.append((yield Page("menu", "Could you ask him?", ("Okay", "I'm a bit busy"))) or 0)
        yield Page("close", "...")

    def guard(world: TownWorld) -> Script:
        if told:
            yield Page("next", "...")
            through(world)
        elif not mute:
            yield Page("next", "...")

    town = await town_with([Npc(91, "Jerrymon", TOWN, DOOR, guard), Npc(92, "Gein", TOWN, FRIEND, friend)])
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.state is RunState.RUNNING and told == [0], town.why
    assert set(asked) == {0}


async def test_no_wing_home_from_the_friend_who_lives_far_away(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: out of the library, three steps from the man, for the gate was a long way from there."""
    away, at = "moc_ruins", (120, 100)
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 1, first=((away, at),)))
    told: list[int] = []

    def friend(world: TownWorld) -> Script:
        told.append(1)
        yield Page("close", "Tell him that I sent you")

    def guard(world: TownWorld) -> Script:
        yield Page("next", "...")
        if told:
            through(world)

    def build(world: TownWorld) -> None:
        world.enter(TOWN, (160, 100), expected=True)
        world.npcs.extend([Npc(91, "Gein", TOWN, DOOR, guard), Npc(92, "Jerrymon", away, at, friend)])
        world.links[TOWN] = {**world.links.get(TOWN, {}), away: (20, 100)}
        world.links[away] = {TOWN: (160, 100)}
        world.give(WING, 1)

    settings = demo_profile(
        lock_map={"map": SPARE, "waypoints": [[210, 205]]},
        server_features={"tw_warper": True},
        town_service={"storage_npc": "", "shop_npc": "", "repair_npc": "", "save_map": TOWN, "wing_if_walk_sec": 0.5},
    )
    town = await Town(build, profile=settings).begin()
    await town.until(lambda: bool(told) or bool(town.sent(ActionKind.USE_ITEM)))
    assert told and not town.sent(ActionKind.USE_ITEM), town.why


async def test_a_gate_that_stays_shut_ends_the_way(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 150))

    def guard(world: TownWorld) -> Script:
        yield Page("close", "== This is a level 150 or higher quest ==")

    town = await town_with([Npc(91, "Aylvar", TOWN, DOOR, guard)])
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.state is not RunState.RUNNING and "Base 150" in town.why
    assert len(town.did(ActionKind.DIALOG_TALK)) == gates.MOST_TALKS


@pytest.mark.parametrize("opens", [True, False])
async def test_a_portal(monkeypatch: pytest.MonkeyPatch, opens: bool) -> None:
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 120, talks=False))
    town = await town_with([])
    await town.until(lambda: town.world.me.cell == DOOR)
    if opens:
        through(town.world)
    await town.until(lambda: town.world.me.map == SPARE)
    assert (town.state is RunState.RUNNING) is opens, town.why


async def test_who_stands_in_the_portal_without_a_new_map_steps_out_and_in(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in a mob: the client had us in the hole in the ice, the server three cells before it."""
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 120, talks=False))
    town = await town_with([])
    await town.until(lambda: town.world.me.cell == DOOR)
    await town.until(lambda: bool(town.sent(ActionKind.MOVE_TO)))
    through(town.world)
    await town.until(lambda: town.world.me.map == SPARE)
    assert town.state is RunState.RUNNING, town.why


def test_the_last_steps_to_a_gate_are_walked_when_the_navigation_stops_short() -> None:
    """Seen live: two cells before the gate of the ice cave, and home by wing from there."""

    def short_of_it(world: TownWorld) -> None:
        world.enter(TOWN, (150, 102), expected=True)

    memory, plan, door = Memory(), demo_profile(), Place(TOWN, DOOR)
    frame = Town(short_of_it, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    memory.town.arrived, memory.town.moved_ms = door, s.now - 5_000
    for _ in range(travel.MOST_SHORT):
        step = travel.go(s, door, 0, "gate", "", None)
        assert isinstance(step, Intent) and step.kind is ActionKind.MOVE_TO and dict(step.args) == {"x": 150, "y": 100}
    assert isinstance(travel.go(s, door, 0, "gate", "", None), Halt)


def test_whoever_was_there_and_was_led_away_by_a_fight_goes_there_again() -> None:
    """Seen live: at a machine in the bunker of Verus a mob came, 16 cells back we were done with it, and the piece of
    the story was put off, for the navigation had said that we were there."""

    def back_in_the_room(world: TownWorld) -> None:
        world.enter(TOWN, (150, 118), expected=True)

    memory, plan, door = Memory(), demo_profile(), Place(TOWN, DOOR)
    frame = Town(back_in_the_room, profile=plan).world.frame(1)
    s = Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)
    town = memory.town
    town.arrived, town.where, town.moved_ms = door, (TOWN, (150, 118)), s.now - 5_000
    town.ended = (150, 118)
    assert isinstance(travel.go(s, door, 0, "gate", "", None), Halt), "the navigation ended far from it"
    town.ended = (151, 101)
    again = travel.go(s, door, 0, "gate", "", None)
    assert isinstance(again, Intent) and again.kind is ActionKind.NAVIGATE


@pytest.mark.parametrize(("why", "tries"), [("走不到：找不到路線", 3), ("卡住了，走不過去：卡住走不動", 10)])
def test_whoever_is_held_on_the_way_tries_longer_than_where_there_is_none(why: str, tries: int) -> None:
    """Seen live: two people met in a corridor of the palace, and for 75 seconds nobody could take a step."""
    memory, plan = Memory(), demo_profile()
    s = Situation(PlanContext(Town(profile=plan).world.frame(1), plan, (), Mode.ACTIVE), memory, (), None, True)
    for tried in range(tries):
        memory.town.failures[ActionKind.NAVIGATE] = tried, why
        assert isinstance(travel.go(s, Place(TOWN, DOOR), 0, "gate", "", None), Intent)
    memory.town.failures[ActionKind.NAVIGATE] = tries, why
    assert isinstance(travel.go(s, Place(TOWN, DOOR), 0, "gate", "", None), Halt)


@pytest.mark.parametrize(("met_at", "flies"), [(165, False), (205, True)])
async def test_beside_the_portal_nobody_flies_from_a_mob(
    monkeypatch: pytest.MonkeyPatch, met_at: int, flies: bool
) -> None:
    """Seen live: thirteen cells from the hole in the ice, and the wing took us back to the start of the cave."""
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, DOOR, (200, 200), 120, talks=False))
    monkeypatch.setitem(mock_town.NAMES, FLY_WING, "蒼蠅翅膀")
    monkeypatch.setitem(mock_town.WEIGHTS, FLY_WING, 5)

    def build(world: TownWorld) -> None:
        world.enter(TOWN, (met_at, 100), expected=True)
        world.give(FLY_WING, 5)

    settings = demo_profile(
        lock_map={"map": SPARE, "waypoints": [[210, 205]]},
        teleport_auto={"enabled": True, "min_threat_weight": 2.0},
        town_service={"storage_npc": "", "shop_npc": "", "repair_npc": ""},
    )
    town = await Town(build, profile=settings).begin()
    await town.until(lambda: bool(town.sent(ActionKind.NAVIGATE)))
    for i in range(4):
        poring = Monster(70 + i, 1002, "Poring", (met_at, 99 + i % 2), hp=50, bite=(40, 40), angry=True)
        town.world.hurt(40, town.world.add(poring))

    def flown() -> bool:
        return any(intent.args["item_id"] == FLY_WING for intent in town.sent(ActionKind.USE_ITEM))

    await town.until(lambda: town.world.me.cell == DOOR or flown())
    assert flown() is flies, town.why
    # Those that would hold us there with their blows are dead first.
    assert flies or not [m for m in town.world.monsters if m.angry], town.why


def test_a_fight_before_the_portal_that_nobody_wins_ends() -> None:
    """Seen live: an arch bishop healed for two minutes what they did to him, and the others were inside."""
    memory, plan = Memory(), demo_profile()
    frame = Town(profile=plan).world.frame(1)

    def stands(after_ms: int, on_us: frozenset[str] = frozenset({"1:1"})) -> bool:
        later = replace(frame, now_ms=frame.now_ms + after_ms)
        s = Situation(PlanContext(later, plan, (), Mode.ACTIVE), memory, (), None, True, on_us=on_us)
        return travel._stands(s)

    most = 20_000
    assert stands(0) and stands(most - 1) and not stands(most) and not stands(2 * most - 1), "run for it"
    assert stands(2 * most) and not stands(3 * most), "once more"
    memory.last_kill_ms = frame.now_ms + 3 * most
    assert stands(3 * most + 1), "it is of use after all"
    assert not stands(4 * most) and stands(4 * most + 1, frozenset()) and stands(4 * most + 2), "others"
