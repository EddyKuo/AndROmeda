from __future__ import annotations

from dataclasses import replace
from pathlib import Path

from kept_runs import Count, KeptRun, kept_runs
from replay_fakes import OWN, full_frame, full_intent, make_profile

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    GameEvent,
    Mode,
    RunState,
    SelfState,
    SourceKind,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import RunStats
from ro_agent.telemetry.recorder import RunInfo, open_recorder
from ro_agent.telemetry.stats_store import open_stats
from ro_agent.telemetry.trips import TripRecorder

FOE = Unit("50:79", UnitKind.MONSTER, (8, 4), class_id=1002)
FRIEND = Unit("60:80", UnitKind.PLAYER, (5, 5), name="別人")


class Trip:
    def __init__(self, folder: Path, *, record: bool = False) -> None:
        self.folder, self.stats = folder, open_stats(folder)
        self.totals = RunStats()
        self.wall = 1000
        self.log = open_recorder(folder, RunInfo("run", make_profile(), SourceKind.LIVE, Mode.ACTIVE), enabled=record)
        self.trips = TripRecorder(
            self.log,
            self.stats,
            run_id="run",
            summary=lambda: (Mode.ACTIVE, self.totals),
            wall_ms=lambda: self.wall,
            server=lambda: "本機",
        )
        self.trips.profile(make_profile(), 0)
        self.index = 0
        self.seq = 0

    def frame(
        self, /, *events: tuple[str, str | None, dict[str, object]], after_ms: int = 100, **changes: object
    ) -> None:
        self.index += 1
        told = []
        for kind, key, data in events:
            self.seq += 1
            told.append(GameEvent(self.seq, kind, self.index * 100, key, data))
        now = (self.trips.frame_now.now_ms if self.trips.frame_now else 0) + after_ms
        wanted = {"units": (FOE, FRIEND), "tickets": (), "epochs": Epochs(1, 1, 1), **changes}
        self.trips.frame(replace(full_frame(self.index, now), events=tuple(told), **wanted))  # type: ignore[arg-type]

    def state(self, state: RunState) -> None:
        self.trips.state(state, "", 0)

    async def rows(self) -> list[KeptRun]:
        await self.stats.start()
        return kept_runs(self.folder)


async def test_each_trip_is_a_run_and_a_pause_is_part_of_it(tmp_path: Path) -> None:
    at = Trip(tmp_path, record=True)
    at.frame()
    for state in (RunState.READY, RunState.RUNNING, RunState.PAUSED, RunState.RUNNING):
        at.state(state)
    at.totals, at.wall = RunStats(kills=3), 2000
    at.trips.command(Command(CommandKind.STOP), 1)
    at.state(RunState.STOPPING)
    at.totals = RunStats(kills=99)
    at.state(RunState.READY)
    # The next one reaches its goal, the one after ends with the connection, the last breaks.
    at.state(RunState.RUNNING)
    at.trips.decision(Decision(1, 0, None, "練到 80 級", halt="goal_reached"))
    at.state(RunState.STOPPING)
    at.state(RunState.RUNNING)
    at.state(RunState.STOPPING)
    at.state(RunState.RUNNING)
    at.state(RunState.FAULTED)
    await at.trips.close()
    at.trips.recorded(at.log.status)
    rows = await at.rows()
    assert [(r.run_id, r.outcome) for r in rows] == [
        ("run", "stopped"),
        ("run-2", "goal_reached"),
        ("run-3", "ended"),
        ("run-4", "fault"),
    ]
    assert (rows[0].stats.kills, rows[0].started_at_ms, rows[0].ended_at_ms) == (3, 1000, 2000)
    assert {r.recording for r in rows} == {"replays/run.jsonl"} and all(r.recording_complete for r in rows)
    assert rows[0].source is SourceKind.LIVE
    await at.stats.close()
    assert at.stats.status.problem is None


async def test_what_cannot_be_told_whose_it_is_stands_apart(tmp_path: Path) -> None:
    at = Trip(tmp_path)
    hit = {"source": "self", "target": FOE.key, "amount": 30}
    at.frame(("DamageObserved", None, hit))  # before the start: not part of the trip
    at.state(RunState.RUNNING)
    at.frame(
        ("DamageObserved", None, hit),
        ("DamageObserved", None, {"source": None, "target": FOE.key, "amount": 5}),
        ("DamageObserved", None, {"source": FRIEND.key, "target": FOE.key, "amount": 1000}),
        ("DamageObserved", None, {"source": FOE.key, "target": "self", "amount": 7}),
        ("DamageObserved", None, {"target": "self", "amount": 2}),
        ("DamageObserved", None, {"source": FOE.key, "target": "self", "miss": True}),
    )
    # The unit is gone from the frame that tells of its death.
    at.frame(("Death", FOE.key, {"by": "self"}), units=(FRIEND,))
    at.frame(("Death", "51:1", {}))  # we never touched it
    at.frame(("Death", FRIEND.key, {"by": "self"}))
    at.frame(("Death", "self", {}))
    picked = Ticket("o", "t", ActionKind.PICK_UP, TicketState.CONFIRMED)
    at.frame(("BagChanged", None, {"itemId": 909, "delta": 2}), tickets=(picked,))
    at.frame(("BagChanged", None, {"itemId": 909, "delta": 1}), after_ms=5000)
    at.frame(("BagChanged", None, {"itemId": 504, "delta": 50}), blocking_window="shop")
    at.frame(("BagChanged", None, {"itemId": 504, "delta": -1}))
    # Arrows out of a quiver are no loot. What a monster drops at that moment is.
    opened = Ticket("q", "t", ActionKind.USE_ITEM, TicketState.CONFIRMED, args={"item_id": 12004})
    at.frame(("BagChanged", None, {"itemId": 12004, "delta": -1}), tickets=(opened,), after_ms=5000)
    at.frame(("BagChanged", None, {"itemId": 1750, "delta": 500}), ("BagChanged", None, {"itemId": 910, "delta": 1}))
    # The same goes for what we make and for what comes out of the cart, whenever the answer comes.
    at.frame(after_ms=5000)
    make = replace(full_intent(), kind=ActionKind.MAKE, args={"item": 990})
    at.trips.submitted("m", make, Ticket("m", "t", make.kind, TicketState.SENT, make.args))
    at.frame(("BagChanged", None, {"itemId": 1752, "delta": 60}), ("BagChanged", None, {"itemId": 911, "delta": 1}))
    taken = Ticket("c", "t", ActionKind.CART_TAKE, TicketState.CONFIRMED, args={"item_id": 504, "amount": 9})
    at.frame(("BagChanged", None, {"itemId": 504, "delta": 9}), tickets=(taken,), after_ms=5000)
    (row,) = await at.rows()
    assert set(row.counts) == {
        Count("damage_dealt", "1002", True, 1, 30),
        Count("damage_dealt", "1002", False, 1, 5),
        Count("damage_taken", "1002", True, 1, 7),
        Count("damage_taken", "", False, 1, 2),
        Count("kill", "1002", True, 1, 1),
        Count("loot", "909", True, 1, 2),
        Count("loot", "909", False, 1, 1),
        Count("loot", "910", False, 1, 1),
        Count("loot", "911", False, 1, 1),
    }
    await at.stats.close()


async def test_a_plan_called_after_the_character_is_not_kept_by_that_name(tmp_path: Path) -> None:
    for number, own in enumerate((OWN, None)):
        folder = tmp_path / str(number)
        at = Trip(folder)
        at.trips.profile(make_profile(name=f"{OWN}的練功"), 0)
        # Not known yet who it is: then the settings say it.
        at.frame(self=SelfState(name=own))
        at.state(RunState.RUNNING)
        (row,) = await at.rows()
        assert row.profile == "〔角色〕的練功"
        await at.stats.close()


async def test_a_run_that_is_killed_leaves_its_last_numbers(tmp_path: Path) -> None:
    at = Trip(tmp_path)
    at.frame()
    at.state(RunState.RUNNING)
    at.totals = RunStats(kills=5)
    at.frame(after_ms=11_000)
    (row,) = await at.rows()
    assert (row.stats.kills, row.outcome) == (5, None)
    await at.stats.close()


async def test_everything_is_handed_on(tmp_path: Path) -> None:
    at = Trip(tmp_path, record=True)
    at.frame()
    ticket = Ticket("run-0001", "t", ActionKind.USE_ITEM, TicketState.SENT)
    at.trips.submitted("run-0001", full_intent(), ticket)
    await at.trips.close()
    text = (tmp_path / "replays" / "run.jsonl").read_text(encoding="utf-8")
    assert '"frame"' in text and "run-0001" in text and OWN not in text
    assert at.log.status.complete
    await at.stats.close()
