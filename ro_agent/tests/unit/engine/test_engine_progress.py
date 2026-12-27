from __future__ import annotations

from typing import Any

from engine_fakes import frame, me, ticket

from ro_agent.engine.play import Minute, Moved, Play, Stage, Survey
from ro_agent.engine.progress import MINUTE_MS, ProgressKeeper
from ro_agent.engine.types import ActionKind, TicketState
from ro_agent.engine.view import RunStats


def seen(
    keeper: ProgressKeeper, now: int, stage: Stage | None = None, counters: dict[str, int] | None = None, **stats: Any
) -> Play:
    zeny = stats.pop("zeny", 100)
    keeper.see(frame(now_ms=now, own=me(zeny=zeny)), True, RunStats(**stats), counters or {}, Survey(stage))
    assert keeper.play is not None
    return keeper.play


def test_a_round_ends_when_it_hunts_again_after_town() -> None:
    keeper = ProgressKeeper()
    way = (Stage.SUPPLY, Stage.TRAVEL, Stage.HUNT, Stage.TRAVEL, Stage.HUNT, Stage.RETURN, Stage.SELL, Stage.HUNT)
    rounds = [seen(keeper, i * 1_000, stage).rounds for i, stage in enumerate(way)]
    # Thrown out of the field and back is no round; nor is the shopping before the first hunt.
    assert rounds == [0, 0, 0, 0, 0, 0, 0, 1]
    assert seen(keeper, 60_000, Stage.HUNT).stage_ms == 53_000


def test_minutes_hold_what_came_in_them() -> None:
    keeper = ProgressKeeper()
    assert seen(keeper, 0).minutes == ()
    seen(keeper, 1, active_ms=30_000, base_exp_gained=100, kills=1)
    seen(keeper, 2, active_ms=59_000, base_exp_gained=250, job_exp_gained=5, kills=2)
    seen(keeper, 3, active_ms=MINUTE_MS + 1, base_exp_gained=250, job_exp_gained=5, kills=2)
    found = seen(keeper, 4, active_ms=3 * MINUTE_MS + 1, base_exp_gained=300, job_exp_gained=5, kills=3)
    assert found.minutes == (
        Minute(250, 5, 2, 100),
        Minute(zeny=100),
        Minute(zeny=100),
        Minute(50, 0, 1, 100),
    )


def test_a_long_run_keeps_the_last_two_hours() -> None:
    keeper = ProgressKeeper()
    found = seen(keeper, 1, active_ms=10_000 * MINUTE_MS, base_exp_gained=7)
    assert len(found.minutes) == 120 and found.minutes[-1].base_exp == 7


def test_only_what_the_game_confirmed_has_moved() -> None:
    keeper = ProgressKeeper()
    goods = [{"item_id": 909, "amount": 3}, {"item_id": 910, "amount": 1}]
    keeper.ticket(ticket(ActionKind.SHOP_SELL, TicketState.SENT, items=goods))
    keeper.ticket(ticket(ActionKind.SHOP_SELL, TicketState.CONFIRMED, items=goods))
    keeper.ticket(ticket(ActionKind.STORAGE_PUT, TicketState.REJECTED, item_id=909, amount=9))
    keeper.ticket(ticket(ActionKind.STORAGE_PUT, TicketState.CONFIRMED, item_id=911, amount=2))
    found = seen(keeper, 0, counters={"collected:909": 8, "used:501": 4}, zeny=100)
    assert found.moved == (
        Moved(909, "picked", 8),
        Moved(909, "sold", 3),
        Moved(911, "stored", 2),
        Moved(910, "sold", 1),
    )
    assert found.zeny_change == 0
    assert seen(keeper, 1_000, zeny=70).zeny_change == -30


def test_once_a_second_and_at_once_after_the_clock_went_back() -> None:
    keeper = ProgressKeeper()
    assert keeper.due(5_000)
    seen(keeper, 5_000)
    assert not keeper.due(5_900) and keeper.due(6_000) and keeper.due(100)
