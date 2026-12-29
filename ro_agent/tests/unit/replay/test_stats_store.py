from __future__ import annotations

import asyncio
import contextlib
import sqlite3
import threading
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from kept_runs import Count, kept, kept_runs
from replay_fakes import OWN

from ro_agent.engine.types import Mode, SourceKind
from ro_agent.engine.view import RunStats
from ro_agent.telemetry import stats_store
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.stats_store import (
    FILE_NAME,
    SCHEMA_VERSION,
    NullStats,
    RunStart,
    StatsError,
    StatsStore,
    _connect,
    open_stats,
)

RUN = RunStart("run-1", "本機", OWN, "練功", "d" * 64, "cat-1", SourceKind.MOCK, Mode.ACTIVE, 5000)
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

    (row,) = kept_runs(tmp_path / "state")
    assert row.stats == STATS
    assert (row.started_at_ms, row.ended_at_ms, row.outcome, row.lost) == (5000, 9000, "goal_reached", 0)
    assert (row.recording, row.recording_complete) == ("replays/run-1.jsonl", True)
    assert store.status.problem is None


async def test_servers_and_characters_are_kept_apart_without_their_names(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    for number, (server, name) in enumerate([("a", OWN), ("a", "別人"), ("b", OWN), ("a", None), ("a", OWN)]):
        store.begin_run(
            replace(
                RUN,
                run_id=f"run-{number}",
                server=server,
                character=name,
                started_at_ms=number,
            )
        )
    await store.start()
    aliases = [row.character for row in kept_runs(tmp_path)]
    assert aliases[4] == aliases[0] and len(set(aliases)) == 4
    # Look while the write-ahead log is still there, and after.
    files = [*contents(tmp_path).values()]
    await store.close()
    files += contents(tmp_path).values()
    assert not any(OWN.encode() in data or "別人".encode() in data for data in files)


async def test_events_are_added_up(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    store.begin_run(RUN)
    for _ in range(2):
        store.count("run-1", "kill", "1002")
    store.count("run-1", "loot", "909", 5)
    store.count("run-1", "loot", "909", 2, attributed=False)
    await store.close()
    (row,) = kept_runs(tmp_path)
    assert row.counts == (
        Count("kill", "1002", True, 2, 2),
        Count("loot", "909", True, 1, 5),
        Count("loot", "909", False, 1, 2),
    )


async def test_the_file_does_not_grow_with_every_blow(tmp_path: Path) -> None:
    """Some twenty megabytes a day it was, for as long as the character fought."""
    sizes = []
    for number, times in enumerate((100, 4000)):
        store = open_stats(tmp_path / str(number))
        store.begin_run(RUN)
        for _ in range(times):
            store.count("run-1", "damage_dealt", "1002", 30)
        await store.close()
        assert store.status.lost == 0
        assert kept(tmp_path / str(number), "run_counts")[0]["times"] == times
        sizes.append((tmp_path / str(number) / FILE_NAME).stat().st_size)
    assert sizes[0] == sizes[1]


# As the first version made it.
FIRST = """
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL) STRICT;
CREATE TABLE runs (
  run_id TEXT PRIMARY KEY, server TEXT NOT NULL, character TEXT NOT NULL, agent_version TEXT NOT NULL,
  profile TEXT NOT NULL, profile_digest TEXT NOT NULL, catalog_version TEXT NOT NULL, source TEXT NOT NULL,
  mode TEXT NOT NULL, started_at_ms INTEGER NOT NULL, ended_at_ms INTEGER, outcome TEXT,
  active_ms INTEGER NOT NULL DEFAULT 0, kills INTEGER NOT NULL DEFAULT 0, deaths INTEGER NOT NULL DEFAULT 0,
  base_exp_gained INTEGER, job_exp_gained INTEGER, base_exp_per_hour INTEGER,
  zeny_spent INTEGER NOT NULL DEFAULT 0, lost INTEGER NOT NULL DEFAULT 0
) STRICT;
CREATE INDEX runs_by_character ON runs (server, character, started_at_ms);
CREATE TABLE run_items (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE, item_id INTEGER NOT NULL, amount INTEGER NOT NULL,
  PRIMARY KEY (run_id, item_id)
) STRICT;
CREATE TABLE run_events (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE, key TEXT NOT NULL, PRIMARY KEY (run_id, key)
) STRICT, WITHOUT ROWID;
CREATE TABLE run_counts (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE, kind TEXT NOT NULL, subject TEXT NOT NULL,
  attributed INTEGER NOT NULL, times INTEGER NOT NULL, amount INTEGER NOT NULL,
  PRIMARY KEY (run_id, kind, subject, attributed)
) STRICT;
CREATE TABLE recordings (
  run_id TEXT PRIMARY KEY REFERENCES runs ON DELETE CASCADE, path TEXT NOT NULL, format INTEGER NOT NULL,
  complete INTEGER NOT NULL, lost INTEGER NOT NULL, frames INTEGER NOT NULL
) STRICT;
INSERT INTO meta VALUES ('alias_key', '00112233445566778899aabbccddeeff');
INSERT INTO runs VALUES ('old', '本機', 'a1b2', '1.0.0', 'p', 'd', 'c', 'live', 'active', 1, 2, 'stopped', 60000,
  7, 1, 900, 80, 5000, 50, 3);
INSERT INTO runs (run_id, server, character, agent_version, profile, profile_digest, catalog_version, source, mode,
  started_at_ms, kills) VALUES ('killed', '本機', 'a1b2', '1.0.0', 'p', 'd', 'c', 'live', 'active', 3, 2);
INSERT INTO run_items VALUES ('old', 501, 12), ('old', 1750, 300);
INSERT INTO run_events VALUES ('old', '1.1.1.0/7/Death/50:79'), ('killed', '1.1.1.0/8/Death/50:80');
INSERT INTO run_counts VALUES ('old', 'kill', '1002', 1, 7, 7), ('killed', 'loot', '909', 0, 1, 4);
INSERT INTO recordings VALUES ('old', 'replays/old.jsonl', 1, 1, 0, 9);
PRAGMA user_version = 1;
"""
TABLES = ("meta", "runs", "run_items", "run_counts", "recordings")


def first_version(folder: Path) -> dict[str, list[dict[str, Any]]]:
    folder.mkdir(exist_ok=True)
    with contextlib.closing(sqlite3.connect(folder / FILE_NAME)) as db:
        db.executescript(f"PRAGMA journal_mode = WAL;{FIRST}")
    return {table: kept(folder, table) for table in TABLES}


async def test_the_numbers_of_an_older_file_are_kept(tmp_path: Path) -> None:
    before = first_version(tmp_path)
    # Several agents at once: one of them brings it up to date.
    stores = [open_stats(tmp_path) for _ in range(6)]
    await asyncio.gather(*(store.start() for store in stores))
    assert {table: kept(tmp_path, table) for table in TABLES} == before
    for number, store in enumerate(stores):
        store.begin_run(replace(RUN, run_id=f"new-{number}"))
        store.count(f"new-{number}", "kill", "1002")
    # Runs that an agent of before had begun can still be ended.
    stores[0].finish_run("killed", 9000, "stopped", STATS)
    for store in stores:
        await store.close()
        assert (store.status.lost, store.status.problem) == (0, None)
    assert len(kept(tmp_path, "runs")) == 8
    with contextlib.closing(sqlite3.connect(tmp_path / FILE_NAME)) as db:
        names = {name for (name,) in db.execute("SELECT name FROM sqlite_master WHERE type = 'table'")}
        assert names == set(TABLES)
        assert db.execute("PRAGMA user_version").fetchone() == (SCHEMA_VERSION,)


async def test_an_update_of_the_file_that_breaks_off_changes_nothing(tmp_path: Path) -> None:
    before = first_version(tmp_path)

    class Breaks(sqlite3.Connection):
        def execute(self, sql: str, *more: Any) -> sqlite3.Cursor:
            if sql.startswith("PRAGMA user_version ="):
                raise sqlite3.OperationalError("database or disk is full")
            return super().execute(sql, *more)

    db = sqlite3.connect(tmp_path / FILE_NAME, isolation_level=None, factory=Breaks)
    with pytest.raises(sqlite3.OperationalError), contextlib.closing(db):
        stats_store._bring_up_to_date(db, tmp_path / FILE_NAME)
    assert {table: kept(tmp_path, table) for table in TABLES} == before
    assert len(kept(tmp_path, "run_events")) == 2
    store = open_stats(tmp_path)
    await store.start()
    await store.close()
    assert {table: kept(tmp_path, table) for table in TABLES} == before and store.status.problem is None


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
    store.count("run-1", "kill")
    store.finish_run("run-1", 1, "stop", STATS)
    await store.close()
    assert not state_dir.exists()


async def test_one_bad_update_does_not_undo_the_others(tmp_path: Path) -> None:
    store = open_stats(tmp_path)
    store.begin_run(RUN)
    store.begin_run(RUN)  # the same run twice
    store.update("no such run", STATS)
    store.count("no such run", "kill")
    store.update("run-1", replace(STATS, kills=2**70))
    store.update("run-1", STATS)
    await store.close()
    (row,) = kept_runs(tmp_path)
    assert row.stats == STATS
    assert store.status.lost == 4
    assert store.status.problem


async def test_a_slow_disk_never_holds_the_caller_and_the_loss_is_written_down(tmp_path: Path) -> None:
    reached, go = threading.Event(), threading.Event()

    def slow(path: Path) -> sqlite3.Connection:
        reached.set()
        assert go.wait(10)
        return _connect(path)

    store = StatsStore(tmp_path / FILE_NAME, capacity=3, connect=slow)
    store.begin_run(RUN)
    assert reached.wait(5)
    for _ in range(5):
        store.count("run-1", "kill")
    assert store.status.lost == 2
    go.set()
    await store.close()
    await store.close()
    (row,) = kept_runs(tmp_path)
    assert row.counts[0].times == 3
    assert row.lost == 2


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
        await store.start()
    go.set()
    store._writer._done.wait(5)


async def test_agents_that_start_together_all_get_their_statistics(tmp_path: Path) -> None:
    """Six games are started at once, and the file is not there yet. Some said it was not a file of RO Agent."""
    for turn in range(15):
        stores = [open_stats(tmp_path / str(turn)) for _ in range(6)]
        for number, store in enumerate(stores):
            store.begin_run(replace(RUN, run_id=f"run-{number}"))
        for store in stores:
            await store.close()
        assert [store.status.problem for store in stores] == [None] * 6
        assert len(kept(tmp_path / str(turn), "runs")) == 6


async def test_a_file_that_is_locked_for_a_while_loses_nothing(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """The run was begun just then: it was not in the file, and nothing that came after it either."""
    monkeypatch.setattr(stats_store, "BUSY_SEC", 0.1)
    store = open_stats(tmp_path)
    await store.start()
    other = sqlite3.connect(tmp_path / FILE_NAME, isolation_level=None)
    other.execute("BEGIN IMMEDIATE")
    store.begin_run(RUN)
    await asyncio.sleep(0.6)
    assert "鎖住" in (store.status.problem or "")
    other.execute("COMMIT")
    other.close()
    store.finish_run("run-1", 9000, "stopped", STATS)
    await store.start()
    assert (store.status.lost, store.status.problem) == (0, None)
    assert [row["outcome"] for row in kept(tmp_path, "runs")] == ["stopped"]
    await store.close()


async def test_a_file_that_stays_locked_holds_nobody_up(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(stats_store, "START_SEC", 0.5)
    monkeypatch.setattr(stats_store, "BUSY_SEC", 0.1)
    await (made := open_stats(tmp_path)).start()
    await made.close()
    other = sqlite3.connect(tmp_path / FILE_NAME, isolation_level=None)
    other.execute("BEGIN EXCLUSIVE")
    store = StatsStore(tmp_path / FILE_NAME, close_limit_s=0.3)
    store.begin_run(RUN)
    async with asyncio.timeout(5):
        await store.start()
        assert "鎖住" in (store.status.problem or "")
        await store.close()
    assert "時限" in (store.status.problem or "")
    other.close()
    assert store._writer._done.wait(5)


async def test_a_run_whose_beginning_could_not_be_written_begins_later(tmp_path: Path) -> None:
    failed = threading.Event()

    class Full(sqlite3.Connection):
        def execute(self, sql: str, *more: Any) -> sqlite3.Cursor:
            if sql == "COMMIT" and not failed.is_set():
                failed.set()
                raise sqlite3.OperationalError("database or disk is full")
            return super().execute(sql, *more)

    def connect(path: Path) -> sqlite3.Connection:
        _connect(path).close()
        return sqlite3.connect(path, isolation_level=None, factory=Full)

    store = StatsStore(tmp_path / FILE_NAME, connect=connect)
    store.begin_run(RUN)
    assert await asyncio.to_thread(failed.wait, 5)
    store.finish_run("run-1", 9000, "stopped", STATS)
    await store.close()
    assert "磁碟空間不足" in (store.status.problem or "")
    assert [row["outcome"] for row in kept(tmp_path, "runs")] == ["stopped"]
