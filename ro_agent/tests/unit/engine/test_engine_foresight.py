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


def test_arrows_that_we_make_are_not_collected() -> None:
    stats = StatsKeeper()
    make = ticket(ActionKind.MAKE, item=990)

    def collected(index: int, arrows: int, jellopy: int, *open_tickets: Any) -> tuple[int, int]:
        bag = (item(1750, arrows, 1), item(1762, arrows, 2), item(909, jellopy, 3))
        stats.see(frame(index, bag=bag), open_tickets)
        found = stats.counters()
        assert found.get("collected:1750", 0) == found.get("collected:1762", 0)
        return found.get("collected:1750", 0), found.get("collected:909", 0)

    assert collected(0, 10, 0) == (0, 0)
    # What is picked up at that moment is.
    assert collected(1, 70, 1, make) == (0, 1)
    assert collected(2, 75, 1) == (5, 1)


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


def test_what_goes_into_the_bank_is_not_spent() -> None:
    stats = StatsKeeper()
    save = ticket(ActionKind.BANK_DEPOSIT, zeny=1000)

    def spent(index: int, zeny: int, *tickets: Any) -> int:
        stats.see_money(frame(index, own=me(zeny=zeny)), tickets)
        return stats.counters()["zeny_spent"]

    assert spent(0, 5000) == 0
    # Something else is paid for while the order is on its way, and the moment that it is carried out.
    assert spent(1, 4900, save) == 100
    assert spent(2, 3800, save) == 200
    # It goes there once, however long the answer takes.
    assert spent(3, 2800, save) == 1200
    assert spent(4, 3800, ticket(ActionKind.BANK_WITHDRAW, zeny=1000)) == 1200


SENT, UNKNOWN, CONFIRMED = TicketState.SENT, TicketState.UNKNOWN, TicketState.CONFIRMED


@pytest.mark.parametrize(
    ("states", "spent"),
    [
        ([CONFIRMED], 200),
        ([SENT, CONFIRMED], 200),
        ([UNKNOWN, CONFIRMED], 200),
        # It never got there, so the 1,200 went for something else.
        ([TicketState.REJECTED], 1200),
        ([TicketState.CANCELLED], 1200),
        ([TicketState.NO_OP], 1200),
        ([SENT, TicketState.REJECTED], 1200),
        ([UNKNOWN, TicketState.CANCELLED], 1200),
        ([SENT, UNKNOWN, UNKNOWN, TicketState.REJECTED], 1200),
    ],
)
def test_only_what_got_into_the_bank_is_not_spent(states: list[TicketState], spent: int) -> None:
    """965 R2-06: with a limit on what may be spent, a deposit that was refused opened the way to 1,000 Zeny more."""
    stats = StatsKeeper()
    stats.see_money(frame(0, own=me(zeny=5000)), ())
    told: list[int] = []
    # The end of it is told again and again, and that changes nothing.
    for index, state in enumerate([*states, states[-1], states[-1]], 1):
        save = ticket(ActionKind.BANK_DEPOSIT, state, zeny=1000)
        open_tickets, news = ((save,), ()) if save.open else ((), (save,))
        stats.see_money(frame(index, own=me(zeny=3800), tickets=news), open_tickets)
        told.append(stats.counters()["zeny_spent"])
    # Until it is known, what may be in the bank is not held against us.
    assert told == [200] * (len(states) - 1) + [spent] * 3


def test_a_deposit_that_failed_makes_nothing_else_free() -> None:
    stats = StatsKeeper()
    save = ticket(ActionKind.BANK_DEPOSIT, TicketState.REJECTED, zeny=1000)

    def spent(index: int, zeny: int | None, *news: Any) -> int:
        stats.see_money(frame(index, own=me(zeny=zeny), tickets=news), ())
        return stats.counters()["zeny_spent"]

    assert [spent(0, 5000), spent(1, 5000, save), spent(2, 3500, save)] == [0, 0, 1500]
    # An answer in a frame that does not tell the purse is an answer all the same.
    late = replace(save, operation_id="late", state=SENT)
    assert [spent(3, 2500, late), spent(4, None, replace(late, state=TicketState.REJECTED))] == [1500, 2500]


def test_what_the_player_spent_while_paused_stays_theirs() -> None:
    stats, save = StatsKeeper(), ticket(ActionKind.BANK_DEPOSIT, UNKNOWN, zeny=1000)
    stats.see_money(frame(0, own=me(zeny=5000)), (save,))
    stats.pause()
    stats.see_money(frame(1, own=me(zeny=3800)), (save,))
    stats.see_money(frame(2, own=me(zeny=3800), tickets=(replace(save, state=TicketState.REJECTED),)), ())
    assert stats.counters()["zeny_spent"] == 0


def test_a_deposit_of_the_run_before_makes_nothing_free_in_this_one() -> None:
    stats, save = StatsKeeper(), ticket(ActionKind.BANK_DEPOSIT, UNKNOWN, zeny=1000)
    for index, zeny in enumerate((5000, 4000)):
        stats.see_money(frame(index, own=me(zeny=zeny)), (save,))
    stats.start(200)
    done = replace(save, state=CONFIRMED)
    for index, zeny, news in ((2, 4000, ()), (3, 2800, ()), (4, 2800, (done,)), (5, 1300, (done,))):
        stats.see_money(frame(index, own=me(zeny=zeny), tickets=news), () if news else (save,))
    assert stats.counters()["zeny_spent"] == 2700


def test_a_long_way_has_more_time_and_what_is_spent_keeps_its_lock() -> None:
    book = TicketBook()
    way = ticket(ActionKind.NAVIGATE, TicketState.SENT, "way", map="prontera", x=1, y=1)
    feed = ticket(ActionKind.PET_FEED, TicketState.SENT, "feed")
    book.apply((way, feed))
    book.expire(20_000)
    assert {t.operation_id: t.state for t in book.open} == {"way": TicketState.SENT, "feed": TicketState.TIMED_OUT}
    book.expire(40_000)
    assert "feed" in {t.operation_id for t in book.open}
