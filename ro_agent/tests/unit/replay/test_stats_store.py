from __future__ import annotations

import sqlite3
import threading
from dataclasses import replace
from pathlib import Path

import pytest
from replay_fakes import OWN

from ro_agent.engine.types import Epochs, GameEvent, Mode, SourceKind
from ro_agent.engine.view import RunStats
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.stats_store import (
    FILE_NAME,
    SCHEMA_VERSION,
    Count,
    NullStats,
    RunStart,
    StatsError,
    StatsStore,
    _connect,
    event_key,
    open_stats,
)

RUN = RunStart("run-1", "本機", OWN, f"{OWN}練功", "d" * 64, "cat-1", SourceKind.MOCK, Mode.ACTIVE, 5000)
STATS = RunStats(60_000, 3, 1, 900, None, None, 50, {504: 2, 1750: 40})


def contents(folder: Path) -> dict[str, bytes]:
    return {p.name: p.read_bytes() for p in folder.iterdir()}


async def test_a_run_is_kept_and_found_again(tmp_path: Path) -> None:
    store = open_stats(tmp_path / "state")
    await store.start()
    store.begin_run(RUN)
    store.update("run-1", RunStats(active_ms=1, items_used={501: 1}))
    store.add_recording("run-1", RecordingStatus(tmp_path / "state" / "replays" / "run-1.jsonl", True, 0, 12))
    store.finish_run("run-1", 9000, "goal_reached", STATS)
    await store.close()

    again = open_stats(tmp_path / "state")
    (row,) = await again.runs("本機", OWN)
    assert row.stats == STATS
    assert (row.started_at_ms, row.ended_at_ms, row.outcome, row.lost) == (5000, 9000, "goal_reached", 0)
    assert (row.recording, row.recording_complete) == ("replays/run-1.jsonl", True)
    assert again.status.problem is None
    await again.close()


async def test_servers_and_characters_are_kept_apart_without_their_names(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    for number, (server, name) in enumerate([("a", OWN), ("a", "別人"), ("b", OWN), ("a", None), ("a", OWN)]):
        store.begin_run(
            replace(
                RUN,
                run_id=f"run-{number}",
                server=server,
                character=name,
                profile=f"{name}練功",
                started_at_ms=number,
            )
        )
    mine = await store.runs("a", OWN)
    assert [r.run_id for r in mine] == ["run-4", "run-0"]
    aliases = {(await store.runs(s, c))[0].character for s, c in [("a", OWN), ("a", "別人"), ("b", OWN), ("a", None)]}
    assert len(aliases) == 4
    assert [r.run_id for r in await store.runs("a", OWN, limit=1)] == ["run-4"]
    # Look while the write-ahead log is still there, and after.
    files = [*contents(tmp_path).values()]
    await store.close()
    files += contents(tmp_path).values()
    assert not any(OWN.encode() in data or "別人".encode() in data for data in files)


async def test_an_event_counts_once(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    store.begin_run(RUN)
    kill = event_key(Epochs(map=1), GameEvent(7, "Death", 100, "50:79"))
    for _ in range(3):
        store.count("run-1", kill, "kill", "1002")
    # After a map change the numbers start over: another event, not the same one again.
    store.count("run-1", event_key(Epochs(map=2), GameEvent(7, "Death", 900, "50:79")), "kill", "1002")
    store.count("run-1", "x1", "loot", "909", 5)
    store.count("run-1", "x2", "loot", "909", 2, attributed=False)
    (row,) = await store.runs("本機", OWN)
    assert row.counts == (
        Count("kill", "1002", True, 2, 2),
        Count("loot", "909", True, 1, 5),
        Count("loot", "909", False, 1, 2),
    )
    await store.close()


async def test_a_newer_file_is_refused_and_left_alone(tmp_path: Path) -> None:
    path = tmp_path / FILE_NAME
    with sqlite3.connect(path) as db:
        db.execute("CREATE TABLE runs (other TEXT)")
        db.execute(f"PRAGMA user_version = {SCHEMA_VERSION + 1}")
    db.close()
    before = contents(tmp_path)
    store = open_stats(tmp_path)
    with pytest.raises(StatsError, match="較新"):
        await store.start()
    store.begin_run(RUN)
    with pytest.raises(StatsError, match="較新"):
        await store.runs("本機", OWN)
    await store.close()
    assert store.status.lost == 1
    assert "較新" in (store.status.problem or "")
    assert contents(tmp_path) == before


@pytest.mark.parametrize("make", ["other database", "not a database"])
async def test_a_file_that_is_not_ours_is_refused(tmp_path: Path, make: str) -> None:
    path = tmp_path / FILE_NAME
    if make == "other database":
        db = sqlite3.connect(path)
        db.execute("CREATE TABLE theirs (x)")
        db.commit()
        db.close()
    else:
        path.write_text("這不是資料庫" * 100, encoding="utf-8")
    before = path.read_bytes()
    store = open_stats(tmp_path)
    with pytest.raises(StatsError):
        await store.start()
    await store.close()
    assert path.read_bytes() == before


async def test_read_only_storage_makes_no_file(tmp_path: Path) -> None:
    state_dir = tmp_path / "state"
    store = open_stats(state_dir, read_only=True)
    assert isinstance(store, NullStats)
    await store.start()
    store.begin_run(RUN)
    store.count("run-1", "k", "kill")
    store.finish_run("run-1", 1, "stop", STATS)
    assert await store.runs("本機", OWN) == ()
    await store.close()
    assert not state_dir.exists()


async def test_one_bad_update_does_not_undo_the_others(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    store.begin_run(RUN)
    store.begin_run(RUN)  # the same run twice
    store.update("no such run", STATS)
    store.count("no such run", "k", "kill")
    store.update("run-1", replace(STATS, kills=2**70))
    store.update("run-1", STATS)
    await store.start()
    (row,) = await store.runs("本機", OWN)
    assert row.stats == STATS
    assert store.status.lost == 4
    assert store.status.problem
    await store.close()


async def test_a_slow_disk_never_holds_the_caller_and_the_loss_is_written_down(tmp_path: Path) -> None:
    reached, go = threading.Event(), threading.Event()

    def slow(path: Path) -> sqlite3.Connection:
        reached.set()
        assert go.wait(10)
        return _connect(path)

    store = StatsStore(tmp_path / FILE_NAME, capacity=3, connect=slow)
    store.begin_run(RUN)
    assert reached.wait(5)
    for number in range(5):
        store.count("run-1", f"k{number}", "kill")
    assert store.status.lost == 2
    go.set()
    await store.close()
    await store.close()
    again = open_stats(tmp_path)
    (row,) = await again.runs("本機", OWN)
    assert row.counts[0].times == 3
    assert row.lost == 2
    await again.close()


async def test_close_gives_up_after_its_limit(tmp_path: Path) -> None:
    reached, go = threading.Event(), threading.Event()

    def stuck(path: Path) -> sqlite3.Connection:
        reached.set()
        assert go.wait(10)
        raise sqlite3.OperationalError("disk I/O error")

    store = StatsStore(tmp_path / FILE_NAME, close_limit_s=0.01, connect=stuck)
    store.begin_run(RUN)
    assert reached.wait(5)
    await store.close()
    assert "時限" in (store.status.problem or "")
    with pytest.raises(StatsError, match="關閉"):
        await store.runs("本機", OWN)
    go.set()
    store._writer._done.wait(5)
