"""Statistics that outlive a run, in stateDir/stats.sqlite3 (267 §6). One thread owns the connection.

Kept apart by server and character. The character's name is not stored: an alias is, made with a random key that
belongs to this file.
"""

from __future__ import annotations

import asyncio
import contextlib
import hashlib
import hmac
import secrets
import sqlite3
import threading
from collections.abc import Callable
from concurrent.futures import Future, InvalidStateError
from dataclasses import dataclass, field
from pathlib import Path
from typing import TYPE_CHECKING, Any, Protocol

from ro_agent import __version__
from ro_agent.engine.types import Epochs, GameEvent, Mode, SourceKind
from ro_agent.engine.view import RunStats
from ro_agent.telemetry.format import FORMAT_VERSION
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.writer import BackgroundWriter

SCHEMA_VERSION = 1
FILE_NAME = "stats.sqlite3"

_SCHEMA = """
CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL) STRICT;
CREATE TABLE runs (
  run_id TEXT PRIMARY KEY,
  server TEXT NOT NULL,
  character TEXT NOT NULL,
  agent_version TEXT NOT NULL,
  profile TEXT NOT NULL,
  profile_digest TEXT NOT NULL,
  catalog_version TEXT NOT NULL,
  source TEXT NOT NULL,
  mode TEXT NOT NULL,
  started_at_ms INTEGER NOT NULL,
  ended_at_ms INTEGER,
  outcome TEXT,
  active_ms INTEGER NOT NULL DEFAULT 0,
  kills INTEGER NOT NULL DEFAULT 0,
  deaths INTEGER NOT NULL DEFAULT 0,
  base_exp_gained INTEGER,
  job_exp_gained INTEGER,
  base_exp_per_hour INTEGER,
  zeny_spent INTEGER NOT NULL DEFAULT 0,
  lost INTEGER NOT NULL DEFAULT 0
) STRICT;
CREATE INDEX runs_by_character ON runs (server, character, started_at_ms);
CREATE TABLE run_items (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE,
  item_id INTEGER NOT NULL,
  amount INTEGER NOT NULL,
  PRIMARY KEY (run_id, item_id)
) STRICT;
CREATE TABLE run_events (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE,
  key TEXT NOT NULL,
  PRIMARY KEY (run_id, key)
) STRICT, WITHOUT ROWID;
CREATE TABLE run_counts (
  run_id TEXT NOT NULL REFERENCES runs ON DELETE CASCADE,
  kind TEXT NOT NULL,
  subject TEXT NOT NULL,
  attributed INTEGER NOT NULL,
  times INTEGER NOT NULL,
  amount INTEGER NOT NULL,
  PRIMARY KEY (run_id, kind, subject, attributed)
) STRICT;
CREATE TABLE recordings (
  run_id TEXT PRIMARY KEY REFERENCES runs ON DELETE CASCADE,
  path TEXT NOT NULL,
  format INTEGER NOT NULL,
  complete INTEGER NOT NULL,
  lost INTEGER NOT NULL,
  frames INTEGER NOT NULL
) STRICT;
"""


class StatsError(Exception):
    """The file cannot be used. It was not changed."""


@dataclass(frozen=True, slots=True)
class RunStart:
    run_id: str
    server: str
    # The real name; only its alias is stored. None: not known.
    character: str | None
    profile: str
    profile_digest: str
    catalog_version: str
    source: SourceKind
    mode: Mode
    # Unix time.
    started_at_ms: int


@dataclass(frozen=True, slots=True)
class Count:
    """How often something was seen in a run, and how much of it. ``subject`` is an id, never a player's name."""

    kind: str
    subject: str
    # False: not known whose it was. Listed apart (267 §6).
    attributed: bool
    times: int
    amount: int


@dataclass(frozen=True, slots=True)
class RunRow:
    run_id: str
    server: str
    character: str
    profile: str
    source: SourceKind
    mode: Mode
    started_at_ms: int
    ended_at_ms: int | None
    outcome: str | None
    stats: RunStats
    counts: tuple[Count, ...] = ()
    recording: str | None = None
    recording_complete: bool = False
    # Updates that never reached the file. Not 0: the numbers are too low.
    lost: int = 0


@dataclass(frozen=True, slots=True)
class StatsStatus:
    path: Path | None
    lost: int = 0
    # The first thing that went wrong, for people.
    problem: str | None = None


class Stats(Protocol):
    """All but start, runs and close only queue, so they can be called from the event loop."""

    @property
    def status(self) -> StatsStatus: ...

    async def start(self) -> None: ...
    def begin_run(self, start: RunStart) -> None: ...
    def count(
        self, run_id: str, key: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True
    ) -> None: ...
    def update(self, run_id: str, stats: RunStats) -> None: ...
    def add_recording(self, run_id: str, recording: RecordingStatus) -> None: ...
    def finish_run(self, run_id: str, ended_at_ms: int, outcome: str, stats: RunStats) -> None: ...
    async def runs(self, server: str, character: str | None, limit: int = 20) -> tuple[RunRow, ...]: ...
    async def close(self) -> None: ...


def event_key(epochs: Epochs, event: GameEvent) -> str:
    """The same event handed over again has the same key. Sequence numbers start over with a new stream (266 §4)."""
    stream = f"{epochs.generation}.{epochs.session}.{epochs.map}.{epochs.access}"
    return f"{stream}/{event.seq}/{event.type}/{event.key or ''}"


class NullStats:
    """Read-only storage: nothing is kept and no file is made."""

    @property
    def status(self) -> StatsStatus:
        return StatsStatus(None)

    async def start(self) -> None: ...
    def begin_run(self, start: RunStart) -> None: ...
    def count(
        self, run_id: str, key: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True
    ) -> None: ...
    def update(self, run_id: str, stats: RunStats) -> None: ...
    def add_recording(self, run_id: str, recording: RecordingStatus) -> None: ...
    def finish_run(self, run_id: str, ended_at_ms: int, outcome: str, stats: RunStats) -> None: ...
    async def runs(self, server: str, character: str | None, limit: int = 20) -> tuple[RunRow, ...]:
        return ()

    async def close(self) -> None: ...


@dataclass(frozen=True, slots=True)
class _Job:
    run: Callable[[sqlite3.Connection], Any]
    run_id: str | None = None
    # Set for a question: somebody waits for the answer.
    answer: Future[Any] | None = field(default=None, compare=False)


class StatsStore:
    def __init__(
        self,
        path: Path,
        *,
        capacity: int = 4096,
        close_limit_s: float = 5.0,
        connect: Callable[[Path], sqlite3.Connection] | None = None,
    ) -> None:
        self._path = path
        self._close_limit_s = close_limit_s
        self._connect = connect or _connect
        self._lock = threading.Lock()
        self._lost = 0
        # Lost updates that the file does not say yet.
        self._untold: dict[str, int] = {}
        self._problem: str | None = None
        self._questions: set[Future[Any]] = set()
        self._db: sqlite3.Connection | None = None
        self._refused: StatsError | None = None
        self._writer: BackgroundWriter[_Job] = BackgroundWriter(
            "ro-agent-stats", self._work, self._finish, capacity=capacity
        )

    @property
    def status(self) -> StatsStatus:
        return StatsStatus(self._path, self._lost, self._problem)

    async def start(self) -> None:
        """Opens the file, or raises StatsError. Without it the file is opened by the first thing queued."""
        await self._ask(lambda db: None)

    def begin_run(self, start: RunStart) -> None:
        def write(db: sqlite3.Connection) -> None:
            db.execute(
                "INSERT INTO runs (run_id, server, character, agent_version, profile, profile_digest,"
                " catalog_version, source, mode, started_at_ms) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                (
                    start.run_id,
                    start.server,
                    _alias(db, start.server, start.character),
                    __version__,
                    # The player's own words: the name can be in them.
                    start.profile.replace(start.character, "〔角色〕") if start.character else start.profile,
                    start.profile_digest,
                    start.catalog_version,
                    start.source.value,
                    start.mode.value,
                    start.started_at_ms,
                ),
            )

        self._put(start.run_id, write)

    def count(
        self, run_id: str, key: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True
    ) -> None:
        """Add one event to the run. An event with a key the run has already had changes nothing."""

        def write(db: sqlite3.Connection) -> None:
            new = db.execute(
                "INSERT INTO run_events (run_id, key) VALUES (?, ?) ON CONFLICT DO NOTHING", (run_id, key)
            ).rowcount
            if new == 1:
                db.execute(
                    "INSERT INTO run_counts (run_id, kind, subject, attributed, times, amount)"
                    " VALUES (?, ?, ?, ?, 1, ?) ON CONFLICT DO UPDATE"
                    " SET times = times + 1, amount = amount + excluded.amount",
                    (run_id, kind, subject, int(attributed), amount),
                )

        self._put(run_id, write)

    def update(self, run_id: str, stats: RunStats) -> None:
        """The run's totals so far. They replace the ones before."""
        self._put(run_id, lambda db: _write_stats(db, run_id, stats))

    def add_recording(self, run_id: str, recording: RecordingStatus) -> None:
        """Call it after the recorder is closed. Does nothing when nothing was recorded."""
        path = recording.path
        if path is None:
            return
        root = self._path.parent
        name = path.relative_to(root).as_posix() if path.is_relative_to(root) else path.name
        self._put(
            run_id,
            lambda db: db.execute(
                "INSERT OR REPLACE INTO recordings (run_id, path, format, complete, lost, frames)"
                " VALUES (?, ?, ?, ?, ?, ?)",
                (run_id, name, FORMAT_VERSION, int(recording.complete), recording.lost, recording.frames),
            ),
        )

    def finish_run(self, run_id: str, ended_at_ms: int, outcome: str, stats: RunStats) -> None:
        def write(db: sqlite3.Connection) -> None:
            _write_stats(db, run_id, stats)
            db.execute("UPDATE runs SET ended_at_ms = ?, outcome = ? WHERE run_id = ?", (ended_at_ms, outcome, run_id))

        self._put(run_id, write)

    async def runs(self, server: str, character: str | None, limit: int = 20) -> tuple[RunRow, ...]:
        """The latest runs of one character, newest first. Raises StatsError when the file cannot be read."""
        rows: tuple[RunRow, ...] = await self._ask(lambda db: _read_runs(db, server, character, limit))
        return rows

    async def close(self) -> None:
        if not await self._writer.close(self._close_limit_s):
            error = self._writer.error
            self._note(f"統計寫入失敗：{error}" if error else "關閉時限內沒有寫完統計")
        self._fail_questions("統計資料庫已經關閉")

    # --- queue ---------------------------------------------------------------------------------

    def _put(self, run_id: str, run: Callable[[sqlite3.Connection], Any]) -> None:
        if not self._writer.put(_Job(run, run_id)):
            self._lose(run_id, "統計資料庫已經關閉" if self._writer.closing else "寫入跟不上，遺失部分統計")

    async def _ask(self, run: Callable[[sqlite3.Connection], Any]) -> Any:
        answer: Future[Any] = Future()
        with self._lock:
            self._questions.add(answer)
        try:
            if not self._writer.put(_Job(run, answer=answer)):
                raise StatsError("統計資料庫已經關閉或忙碌中")
            return await asyncio.wrap_future(answer)
        finally:
            with self._lock:
                self._questions.discard(answer)

    def _fail_questions(self, why: str) -> None:
        with self._lock:
            waiting = list(self._questions)
        for answer in waiting:
            _settle(answer, error=StatsError(why))

    def _lose(self, run_id: str | None, problem: str) -> None:
        with self._lock:
            self._lost += 1
            if run_id is not None:
                self._untold[run_id] = self._untold.get(run_id, 0) + 1
        self._note(problem)

    def _note(self, problem: str) -> None:
        self._problem = self._problem or problem

    # --- writer thread -------------------------------------------------------------------------

    def _work(self, batch: list[_Job]) -> None:
        if self._db is None and self._refused is None:
            try:
                self._db = self._connect(self._path)
            except StatsError as error:
                self._refused = error
            except (sqlite3.Error, OSError) as error:
                self._refused = StatsError(f"無法開啟統計資料庫 {self._path.name}：{error}")
            if self._refused is not None:
                self._note(str(self._refused))
        db = self._db
        if db is None:
            for job in batch:
                self._fail(job, self._refused or StatsError("統計資料庫沒有開啟"))
            return
        done: list[tuple[_Job, Any, Exception | None]] = []
        try:
            db.execute("BEGIN IMMEDIATE")
            told = self._tell_losses(db)
            for job in batch:
                db.execute("SAVEPOINT job")
                try:
                    done.append((job, job.run(db), None))
                except Exception as error:
                    # One bad update must not undo the others.
                    db.execute("ROLLBACK TO job")
                    done.append((job, None, error))
                db.execute("RELEASE job")
            db.execute("COMMIT")
        except sqlite3.Error as error:
            with contextlib.suppress(sqlite3.Error):
                db.execute("ROLLBACK")
            for job in batch:
                self._fail(job, error)
            return
        self._forget_losses(told)
        for job, result, failure in done:
            if failure is not None:
                self._fail(job, failure)
            elif job.answer is not None:
                _settle(job.answer, result)

    def _fail(self, job: _Job, error: Exception) -> None:
        shown = error if isinstance(error, StatsError) else StatsError(f"統計資料庫錯誤：{error}")
        if job.answer is not None:
            _settle(job.answer, error=shown)
        else:
            self._lose(job.run_id, str(shown))

    def _tell_losses(self, db: sqlite3.Connection) -> dict[str, int]:
        with self._lock:
            untold = dict(self._untold)
        return {
            run_id: lost
            for run_id, lost in untold.items()
            if db.execute("UPDATE runs SET lost = lost + ? WHERE run_id = ?", (lost, run_id)).rowcount == 1
        }

    def _forget_losses(self, told: dict[str, int]) -> None:
        with self._lock:
            for run_id, lost in told.items():
                self._untold[run_id] -= lost
                if not self._untold[run_id]:
                    del self._untold[run_id]

    def _finish(self, drained: bool) -> None:
        if self._db is None:
            return
        try:
            if self._untold:
                self._tell_losses(self._db)
        except sqlite3.Error as error:
            self._note(f"統計資料庫錯誤：{error}")
        finally:
            self._db.close()


def _settle(answer: Future[Any], result: Any = None, *, error: Exception | None = None) -> None:
    # The one who asked may have been cancelled, or told that the store is closed, meanwhile.
    with contextlib.suppress(InvalidStateError):
        if not answer.done() and answer.set_running_or_notify_cancel():
            if error is None:
                answer.set_result(result)
            else:
                answer.set_exception(error)


def _connect(path: Path) -> sqlite3.Connection:
    path.parent.mkdir(parents=True, exist_ok=True)
    db = sqlite3.connect(path, isolation_level=None, timeout=2.0)
    try:
        # Before anything is written: a file that is not ours to change stays as it is.
        _check_schema(db, path)
        db.execute("PRAGMA journal_mode = WAL")
        db.execute("PRAGMA synchronous = NORMAL")
        db.execute("PRAGMA foreign_keys = ON")
        if _version(db) == 0:
            key = f"INSERT INTO meta (key, value) VALUES ('alias_key', '{secrets.token_hex(32)}');"
            db.executescript(f"BEGIN IMMEDIATE;{_SCHEMA}{key}PRAGMA user_version = {SCHEMA_VERSION};COMMIT;")
    except BaseException:
        db.close()
        raise
    return db


def _version(db: sqlite3.Connection) -> int:
    return int(db.execute("PRAGMA user_version").fetchone()[0])


def _check_schema(db: sqlite3.Connection, path: Path) -> None:
    version = _version(db)
    if version > SCHEMA_VERSION:
        raise StatsError(
            f"{path.name} 是較新的 RO Agent 建立的（資料版本 {version}，這個程式支援到 {SCHEMA_VERSION}），"
            "請更新程式或改用另一個 stateDir"
        )
    if version == 0 and db.execute("SELECT count(*) FROM sqlite_master").fetchone()[0]:
        raise StatsError(f"{path.name} 不是 RO Agent 的統計資料庫")


def _alias(db: sqlite3.Connection, server: str, character: str | None) -> str:
    if character is None:
        return "unknown"
    key = db.execute("SELECT value FROM meta WHERE key = 'alias_key'").fetchone()[0]
    return hmac.new(bytes.fromhex(key), f"{server}\0{character}".encode(), hashlib.sha256).hexdigest()[:16]


def _write_stats(db: sqlite3.Connection, run_id: str, stats: RunStats) -> None:
    changed = db.execute(
        "UPDATE runs SET active_ms = ?, kills = ?, deaths = ?, base_exp_gained = ?, job_exp_gained = ?,"
        " base_exp_per_hour = ?, zeny_spent = ? WHERE run_id = ?",
        (
            stats.active_ms,
            stats.kills,
            stats.deaths,
            stats.base_exp_gained,
            stats.job_exp_gained,
            stats.base_exp_per_hour,
            stats.zeny_spent,
            run_id,
        ),
    ).rowcount
    if changed != 1:
        raise StatsError(f"沒有這一趟的紀錄：{run_id}")
    db.execute("DELETE FROM run_items WHERE run_id = ?", (run_id,))
    db.executemany(
        "INSERT INTO run_items (run_id, item_id, amount) VALUES (?, ?, ?)",
        [(run_id, item_id, amount) for item_id, amount in stats.items_used.items()],
    )


def _read_runs(db: sqlite3.Connection, server: str, character: str | None, limit: int) -> tuple[RunRow, ...]:
    rows = db.execute(
        "SELECT r.run_id, r.server, r.character, r.profile, r.source, r.mode, r.started_at_ms, r.ended_at_ms,"
        " r.outcome, r.lost, c.path, c.complete, r.active_ms, r.kills, r.deaths, r.base_exp_gained,"
        " r.job_exp_gained, r.base_exp_per_hour, r.zeny_spent"
        " FROM runs r LEFT JOIN recordings c USING (run_id)"
        " WHERE r.server = ? AND r.character = ? ORDER BY r.started_at_ms DESC, r.rowid DESC LIMIT ?",
        (server, _alias(db, server, character), limit),
    ).fetchall()
    found = []
    for row in rows:
        run_id = row[0]
        items = db.execute("SELECT item_id, amount FROM run_items WHERE run_id = ? ORDER BY item_id", (run_id,))
        counts = db.execute(
            "SELECT kind, subject, attributed, times, amount FROM run_counts WHERE run_id = ?"
            " ORDER BY kind, attributed DESC, subject",
            (run_id,),
        )
        found.append(
            RunRow(
                run_id=run_id,
                server=row[1],
                character=row[2],
                profile=row[3],
                source=SourceKind(row[4]),
                mode=Mode(row[5]),
                started_at_ms=row[6],
                ended_at_ms=row[7],
                outcome=row[8],
                lost=row[9],
                recording=row[10],
                recording_complete=bool(row[11]),
                stats=RunStats(
                    active_ms=row[12],
                    kills=row[13],
                    deaths=row[14],
                    base_exp_gained=row[15],
                    job_exp_gained=row[16],
                    base_exp_per_hour=row[17],
                    zeny_spent=row[18],
                    items_used=dict(items.fetchall()),
                ),
                counts=tuple(Count(kind, subject, bool(own), times, n) for kind, subject, own, times, n in counts),
            )
        )
    return tuple(found)


def open_stats(state_dir: Path | None, *, read_only: bool = False, close_limit_s: float = 5.0) -> Stats:
    """With read-only storage nothing is written at all, not even an empty file (262, --no-prefs)."""
    if read_only or state_dir is None:
        return NullStats()
    return StatsStore(state_dir / FILE_NAME, close_limit_s=close_limit_s)


if TYPE_CHECKING:
    _stats: tuple[type[Stats], ...] = (StatsStore, NullStats)
