"""A planner may ask to go on through a death or a change of map, and through nothing else."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import FakeSink, FixedPlanner, ScriptSource, command, frame, item, me, monster, profile, ticket

from ro_agent.engine import events
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import CommandKind, PlanContext
from ro_agent.engine.stats import StatsKeeper
from ro_agent.engine.ticket_book import TicketBook
from ro_agent.engine.types import ActionKind, Epochs, Frame, GameEvent, Mode, RunState, TicketState


class Knowing(FixedPlanner):
    def __init__(self, *codes: str) -> None:
        super().__init__()
        self.codes = codes

    def expects(self, code: str, context: PlanContext) -> bool:
        return code in self.codes


async def play(planner: FixedPlanner, *frames: Frame) -> Controller:
    controller = Controller(
        source=ScriptSource([frame(0), *frames], ends=False),
        sink=FakeSink(),
        planner=planner,
        profile=profile(),
        run_id="t",
        mode=Mode.ACTIVE,
    )
    await controller.start()
    controller.post(command(CommandKind.START))
    for _ in range(1 + len(frames)):
        await controller.step()
    return controller


HERE = Epochs(session=1, map=1, control=1)
DEAD = frame(1, own=me(hp=0, alive=False))
MOVED = frame(1, epochs=replace(HERE, map=2))


@pytest.mark.parametrize(("code", "seen"), [("death", DEAD), ("map_changed", MOVED)])
async def test_only_what_is_expected_goes_on(code: str, seen: Frame) -> None:
    assert (await play(FixedPlanner(), seen)).view().run_state is RunState.PAUSED
    assert (await play(Knowing(), seen)).view().run_state is RunState.PAUSED
    planner = Knowing(code)
    assert (await play(planner, seen)).view().run_state is RunState.RUNNING
    assert len(planner.contexts) == 2


async def test_what_comes_with_it_still_ends_the_run() -> None:
    everything = Knowing("death", "map_changed", "manual_takeover", "session_changed", "disconnected")
    for more in (
        {"epochs": replace(HERE, map=2, control=2)},
        {"epochs": replace(HERE, map=2, session=2)},
        {"connected": False},
    ):
        controller = await play(everything, frame(1, own=me(alive=False), **more))
        assert controller.view().run_state is RunState.PAUSED


def test_a_death_that_is_lived_through_counts_once() -> None:
    stats = StatsKeeper()
    for index, alive in enumerate((True, False, False, True, False)):
        stats.see(frame(index, own=me(alive=alive)))
    assert stats.counters()["deaths"] == 2


def test_what_the_server_picks_up_counts_as_collected() -> None:
    stats = StatsKeeper()

    def bag(index: int, *amounts: int, **more: Any) -> int:
        stats.see(frame(index, bag=tuple(item(909, n, i) for i, n in enumerate(amounts)), **more))
        return stats.counters().get("collected:909", 0)

    assert bag(0, 5) == 0
    assert bag(1, 7) == 2
    assert bag(2, 3) == 2
    assert bag(3, 3, 1) == 3
    # Taken out of the store, or handed over in a talk: not found on this run.
    assert bag(4, 20, blocking_window="storage") == 3
    assert bag(5, 30, tickets=(ticket(ActionKind.CART_TAKE, TicketState.CONFIRMED),)) == 3
    # A bag that could not be read is not an empty one.
    assert bag(6, unread=("bag",)) == 3
    assert bag(7, 30) == 3 and bag(8, 31) == 4
    stats.pause()
    stats.resume(900)
    assert bag(9, 50) == 4


def test_a_kill_between_two_slow_frames_keeps_its_kind() -> None:
    stats = StatsKeeper()
    target = monster()
    stats.see(frame(0, units=(target,)))
    blow = GameEvent(1, events.DAMAGE, 100, None, {"source": "self", "target": target.key, "amount": 9, "miss": False})
    stats.see(frame(1, events=(blow, GameEvent(2, events.DEATH, 100, target.key, {"by": "self"}))))
    assert stats.counters()[f"kills:{target.class_id}"] == 1


def test_what_was_spent_is_in_the_summary() -> None:
    stats = StatsKeeper()
    for index, zeny in enumerate((1000, 800, 900, 850)):
        stats.see_money(frame(index, own=me(zeny=zeny)), ())
    assert stats.counters()["zeny_spent"] == stats.summary().zeny_spent == 250


def test_a_long_way_has_more_time_and_what_is_spent_keeps_its_lock() -> None:
    book = TicketBook()
    way = ticket(ActionKind.NAVIGATE, TicketState.SENT, "way", map="prontera", x=1, y=1)
    feed = ticket(ActionKind.PET_FEED, TicketState.SENT, "feed")
    book.apply((way, feed))
    book.expire(20_000)
    assert {t.operation_id: t.state for t in book.open} == {"way": TicketState.SENT, "feed": TicketState.TIMED_OUT}
    book.expire(40_000)
    assert "feed" in {t.operation_id for t in book.open}
