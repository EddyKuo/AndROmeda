"""The made-up world as a real server is on a bad day: answers come late or not at all, a cast takes its time, and what
lies on the ground does not wait."""

from __future__ import annotations

from collections import Counter
from dataclasses import replace
from typing import Any

import pytest
from test_mock import Game

from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, GroundItem, Intent, Mode, Priority, RunState, TicketState
from ro_agent.sources.mock import BY_NAME, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import TownWorld, demo_profile, standard
from ro_agent.sources.mock_world import COUNTED, DOUBLE_STRAFE, JELLOPY, WHITE_POTION, MockWorld

KIND = ActionKind
MINUTE = 60_000
# So long each scenario is played. There the easy world has shown all it has to show.
MINUTES = 3


def _strict(world: MockWorld) -> None:
    world.unheard, world.answer_polls, world.one_at_a_time = 20, (1, 10), True
    world.skills = [replace(skill, cast_ms=500) for skill in world.skills]


# --- what it does ---------------------------------------------------------------------------------------------------


class Order:
    """One order to a world, and what the client says of it as time goes by."""

    def __init__(self, world: MockWorld, kind: ActionKind, **args: Any) -> None:
        self.world = world
        self.name = f"{len(world._orders)}"
        world.submit(self.name, Intent(kind, args, Priority.COMBAT, "", "", world.epochs))

    @property
    def said(self) -> tuple[TicketState, str | None]:
        ticket = self.world._orders[self.name].ticket
        return ticket.state, ticket.reason

    def after(self, ms: int) -> tuple[TicketState, str | None]:
        for _ in range(ms // 100):
            self.world.advance(100)
            self.world.deliver()
        return self.said


def _world(**options: Any) -> TownWorld:
    """In the field, alone. ``unheard=1``: nothing is answered at all."""
    source = MockSource(Scenario("town", "", standard, demo_profile(), TownWorld))
    world = source.world
    assert isinstance(world, TownWorld)
    world.monsters.clear()
    for name, value in options.items():
        setattr(world, name, value)
    return world


def _potion(world: MockWorld) -> dict[str, Any]:
    item = next(item for item in world.bag if item.item_id == WHITE_POTION)
    return {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}


def test_what_lies_on_the_ground_is_gone_after_a_minute() -> None:
    world = _world()
    world.ground.append(GroundItem("drop:9", JELLOPY, (160, 186)))
    for _ in range(599):
        world.advance(100)
    assert world.ground
    for _ in range(2):
        world.advance(100)
    assert not world.ground
    assert Order(world, KIND.PICK_UP, key="drop:9").said == (TicketState.REJECTED, "TargetLost")


def test_a_potion_without_an_answer_is_gone_and_the_bag_tells() -> None:
    world = _world(unheard=1)
    before = sum(item.amount for item in world.bag if item.item_id == WHITE_POTION)
    order = Order(world, KIND.USE_ITEM, **_potion(world))
    assert sum(item.amount for item in world.bag if item.item_id == WHITE_POTION) == before - 1
    assert order.said == (TicketState.SENT, None)
    assert order.after(4_900)[0] is TicketState.SENT
    assert order.after(100) == (TicketState.TIMED_OUT, "Timeout")
    assert order.after(1_000) == (TicketState.UNKNOWN, "Timeout")
    assert order.after(5_000) == (TicketState.CONFIRMED, "Reconciled")


def test_what_uses_nothing_up_and_has_no_answer_has_not_been_done() -> None:
    world = _world(unheard=1)
    order = Order(world, KIND.SET_SITTING, sitting=True)
    assert order.after(6_000) == (TicketState.UNKNOWN, "Timeout")
    assert order.after(5_000) == (TicketState.REJECTED, "NoEvidence") and world.me.sitting is not True


def test_a_step_that_the_server_drops_is_given_up_by_the_client() -> None:
    world = _world(unheard=1)
    x, y = world.me.cell or (0, 0)
    order = Order(world, KIND.MOVE_TO, x=x + 3, y=y)
    assert order.after(3_500)[0] is TicketState.SENT and world.me.cell == (x, y)
    assert order.after(100) == (TicketState.REJECTED, "NoPath: the server does not walk there")


def test_a_cast_takes_its_time_and_nothing_goes_beside_it() -> None:
    world = _world(one_at_a_time=True)
    world.respawn = False
    source = MockSource("low-hp")
    world.monsters = source.world.monsters[:1]
    world.monsters[0].cell = world.me.cell or (0, 0)
    world.skills = [replace(skill, cast_ms=500) for skill in world.skills]
    cast = Order(world, KIND.CAST_UNIT, skill_id=DOUBLE_STRAFE, level=5, target=world.monsters[0].key)
    assert world.me.casting
    assert Order(world, KIND.MOVE_TO, x=1, y=1).said == (TicketState.REJECTED, "Casting")
    assert cast.after(400)[0] is TicketState.SENT and world.me.casting
    assert cast.after(400)[0] is TicketState.CONFIRMED and not world.me.casting


def test_on_the_way_to_a_thing_nothing_else_is_taken() -> None:
    world = _world(one_at_a_time=True)
    x, y = world.me.cell or (0, 0)
    world.ground.append(GroundItem("drop:9", JELLOPY, (x + 8, y)))
    fetch = Order(world, KIND.PICK_UP, key="drop:9")
    assert Order(world, KIND.MOVE_TO, x=x, y=y + 3).said == (TicketState.REJECTED, "Busy: approaching")
    assert fetch.after(4_000)[0] is TicketState.CONFIRMED


def test_a_bow_without_arrows_shoots_nothing_and_nobody_says_so() -> None:
    """The client only tells the player (_no_ammunition is heard for casts alone)."""
    world = _world()
    source = MockSource("low-hp")
    world.monsters = source.world.monsters[:1]
    world.monsters[0].cell = world.me.cell or (0, 0)
    world.me = replace(world.me, ammo_item_id=0)
    blow = Order(world, KIND.ATTACK, target=world.monsters[0].key)
    assert blow.after(14_000)[0] is TicketState.APPROACHING
    assert blow.after(3_000) == (TicketState.UNKNOWN, "Timeout")


# --- and the program in it ------------------------------------------------------------------------------------------

# Monsters come again and again there: some fall in each of these minutes.
ENDLESS = ("low-hp", "upkeep", "town", "death-refit", "spare-weapon", "broken-weapon")
# So many there are to kill, or so many arrows, or the others are faster.
SOME = {"no-arrows": 3, "surrounded": 4, "party": 1, "boss": 2, "boss-vanishes": 1, "skills": 11, "leader-town": 4}
# There the run ends, or there is nothing to kill.
NONE = {
    "no-target": RunState.RUNNING,
    "death": RunState.RUNNING,
    "healer-down": RunState.RUNNING,
    "manual-takeover": RunState.PAUSED,
    "leader-gone": RunState.PAUSED,
}


def test_each_scenario_is_in_one_of_these_lists() -> None:
    assert sorted((*ENDLESS, *SOME, *NONE)) == sorted(BY_NAME)


async def _play(name: str) -> tuple[RunState, list[int]]:
    """What has fallen by our hand in each minute. What costs is never asked for again before its answer is there."""
    profile = BY_NAME[name].profile
    settings, config = profile.settings, profile.settings.config
    config = config.model_copy(update={"safety": config.safety.model_copy(update={"keep_going": True})})
    profile = replace(profile, settings=settings.model_copy(update={"config": config}))
    game = Game(name, Mode.ACTIVE, profile=profile)
    world = game.source.world
    _strict(world)
    await game.begin()
    begun, kills = world.now_ms, [0] * MINUTES
    for _ in range(MINUTES * MINUTE // 100):
        await game.play(1)
        waiting = Counter(order.ticket.kind for order in world._orders.values() if order.ticket.open)
        assert not [kind for kind, times in waiting.items() if kind in COUNTED and times > 1]
        if world.now_ms - begun < MINUTES * MINUTE:
            fallen = [e for e in game.tape.frames[-1].events if e.type == events.DEATH]
            kills[(world.now_ms - begun) // MINUTE] += sum(e.data.get("by") == events.SELF for e in fallen)
    return game.controller.view().run_state, kills


@pytest.mark.parametrize("name", ENDLESS)
async def test_it_goes_on_fighting_when_one_answer_in_twenty_is_missing(name: str) -> None:
    state, kills = await _play(name)
    assert state is RunState.RUNNING and all(kills), kills


@pytest.mark.parametrize("name", [*SOME, *NONE])
async def test_it_does_there_what_there_is_to_do(name: str) -> None:
    state, kills = await _play(name)
    assert state is NONE.get(name, RunState.RUNNING) and sum(kills) >= SOME.get(name, 0), kills
