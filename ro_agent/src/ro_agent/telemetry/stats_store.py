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
import time
from collections.abc import Callable
from concurrent.futures import Future, InvalidStateError
from dataclasses import dataclass, field
from pathlib import Path
from typing import TYPE_CHECKING, Any, Protocol

from ro_agent import __version__
from ro_agent.engine.types import Mode, SourceKind
from ro_agent.engine.view import RunStats
from ro_agent.rules.error_words import error_text
from ro_agent.telemetry.format import FORMAT_VERSION
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.writer import BackgroundWriter

SCHEMA_VERSION = 2
FILE_NAME = "stats.sqlite3"
# Playing begins without the file after this long; what is to be written waits for it.
START_SEC = 5.0
# A file that another program has locked: how long each try waits for it, and how soon the next one comes.
BUSY_SEC, AGAIN_SEC = 2.0, 0.25
LOCKED = "統計檔被別的程式鎖住，放開後會補上"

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
    # Without the name of the character (redact.py).
    profile: str
    profile_digest: str
    catalog_version: str
    source: SourceKind
    mode: Mode
    # Unix time.
    started_at_ms: int


@dataclass(frozen=True, slots=True)
class StatsStatus:
    path: Path | None
    lost: int = 0
    # The first thing that went wrong, for people.
    problem: str | None = None


class Stats(Protocol):
    """All but start and close only queue, so they can be called from the event loop. Nothing here reads the numbers
    again: the file is for whoever looks at it with SQLite."""

    @property
    def status(self) -> StatsStatus: ...

    async def start(self) -> None: ...
    def begin_run(self, start: RunStart) -> None: ...
    def count(self, run_id: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True) -> None: ...
    def update(self, run_id: str, stats: RunStats) -> None: ...
    def add_recording(self, run_id: str, recording: RecordingStatus) -> None: ...
    def finish_run(self, run_id: str, ended_at_ms: int, outcome: str, stats: RunStats) -> None: ...
    async def close(self) -> None: ...


class NullStats:
    """Read-only storage: nothing is kept and no file is made."""

    @property
    def status(self) -> StatsStatus:
        return StatsStatus(None)

    async def start(self) -> None: ...
    def begin_run(self, start: RunStart) -> None: ...
    def count(self, run_id: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True) -> None: ...
    def update(self, run_id: str, stats: RunStats) -> None: ...
    def add_recording(self, run_id: str, recording: RecordingStatus) -> None: ...
    def finish_run(self, run_id: str, ended_at_ms: int, outcome: str, stats: RunStats) -> None: ...
    async def close(self) -> None: ...


@dataclass(frozen=True, slots=True)
class _Job:
    run: Callable[[sqlite3.Connection], Any]
    run_id: str | None = None
    # Somebody waits until it is done.
    answer: Future[None] | None = field(default=None, compare=False)
    # The run itself: without it nothing that comes later has a place in the file.
    begins: bool = False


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
        # While the file is locked, for people. It passes, and nothing is lost by it.
        self._waiting: str | None = None
        self._questions: set[Future[None]] = set()
        # Runs that are not in the file yet, because the batch with their beginning could not be written.
        self._late: list[_Job] = []
        self._db: sqlite3.Connection | None = None
        self._refused: StatsError | None = None
        self._writer: BackgroundWriter[_Job] = BackgroundWriter(
            "ro-agent-stats", self._work, self._finish, capacity=capacity
        )

    @property
    def status(self) -> StatsStatus:
        return StatsStatus(self._path, self._lost, self._problem or self._waiting)

    async def start(self) -> None:
        """Opens the file, or raises StatsError. Without it the file is opened by the first thing queued. One that is
        locked is waited for in the background: ``status`` tells of it."""
        opened: Future[None] = Future()
        with self._lock:
            self._questions.add(opened)
        try:
            if not self._writer.put(_Job(lambda db: None, answer=opened)):
                raise StatsError("統計資料庫已經關閉或忙碌中")
            with contextlib.suppress(TimeoutError):
                async with asyncio.timeout(START_SEC):
                    await asyncio.wrap_future(opened)
        finally:
            with self._lock:
                self._questions.discard(opened)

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
                    start.profile,
                    start.profile_digest,
                    start.catalog_version,
                    start.source.value,
                    start.mode.value,
                    start.started_at_ms,
                ),
            )

        self._put(start.run_id, write, begins=True)

    def count(self, run_id: str, kind: str, subject: str = "", amount: int = 1, *, attributed: bool = True) -> None:
        """Add one event to the run. Each frame, and with it each event, comes here once."""
        self._put(
            run_id,
            lambda db: db.execute(
                "INSERT INTO run_counts (run_id, kind, subject, attributed, times, amount)"
                " VALUES (?, ?, ?, ?, 1, ?) ON CONFLICT DO UPDATE"
                " SET times = times + 1, amount = amount + excluded.amount",
                (run_id, kind, subject, int(attributed), amount),
            ),
        )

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

    async def close(self) -> None:
        if not await self._writer.close(self._close_limit_s):
            error = self._writer.error
            self._note(f"統計寫入失敗：{error_text(error)}" if error else "關閉時限內沒有寫完統計")
        self._fail_questions("統計資料庫已經關閉")

    # --- queue ---------------------------------------------------------------------------------

    def _put(self, run_id: str, run: Callable[[sqlite3.Connection], Any], *, begins: bool = False) -> None:
        if not self._writer.put(_Job(run, run_id, begins=begins)):
            self._lose(run_id, "統計資料庫已經關閉" if self._writer.closing else "寫入跟不上，遺失部分統計")

    def _fail_questions(self, why: str) -> None:
        with self._lock:
            waiting = list(self._questions)
        for answer in waiting:
            _settle(answer, StatsError(why))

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
        batch, self._late = [*self._late, *batch], []
        while True:
            try:
                self._write(self._open(), batch)
            except (StatsError, sqlite3.Error) as error:
                if _is_locked(error) and not self._writer.abandoned:
                    # Another program is writing. None of the batch is in the file, so all of it is tried again.
                    self._waiting = LOCKED
                    time.sleep(AGAIN_SEC)
                    continue
                for job in batch:
                    if job.begins and self._db is not None:
                        self._late.append(job)
                        self._note(f"統計資料庫出錯：{error_text(error)}")
                    else:
                        self._fail(job, error)
            self._waiting = None
            return

    def _open(self) -> sqlite3.Connection:
        if self._db is not None:
            return self._db
        if self._refused is None:
            try:
                self._db = self._connect(self._path)
                return self._db
            except StatsError as error:
                self._refused = error
            except (sqlite3.Error, OSError) as error:
                if _is_locked(error):
                    raise
                self._refused = StatsError(f"無法開啟統計資料庫 {self._path.name}：{error_text(error)}")
            self._note(str(self._refused))
        raise self._refused

    def _write(self, db: sqlite3.Connection, batch: list[_Job]) -> None:
        """All of it or, when this raises, nothing."""
        done: list[tuple[_Job, Exception | None]] = []
        try:
            db.execute("BEGIN IMMEDIATE")
            for job in batch:
                db.execute("SAVEPOINT job")
                try:
                    job.run(db)
                    done.append((job, None))
                except Exception as error:
                    # One bad update must not undo the others.
                    db.execute("ROLLBACK TO job")
                    done.append((job, error))
                db.execute("RELEASE job")
            told = self._tell_losses(db)
            db.execute("COMMIT")
        except sqlite3.Error:
            with contextlib.suppress(sqlite3.Error):
                db.execute("ROLLBACK")
            raise
        self._forget_losses(told)
        for job, failure in done:
            if failure is not None:
                self._fail(job, failure)
            elif job.answer is not None:
                _settle(job.answer)

    def _fail(self, job: _Job, error: Exception) -> None:
        shown = error if isinstance(error, StatsError) else StatsError(f"統計資料庫出錯：{error_text(error)}")
        if job.answer is not None:
            _settle(job.answer, shown)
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
            if self._late or self._untold:
                self._write(self._db, self._late)
        except sqlite3.Error as error:
            for job in self._late:
                self._fail(job, error)
            self._note(f"統計資料庫出錯：{error_text(error)}")
        finally:
            self._db.close()


def _is_locked(error: Exception) -> bool:
    """By another program, for as long as that writes."""
    # The low byte: there are finer codes above it.
    code = getattr(error, "sqlite_errorcode", 0) & 0xFF
    return code in (sqlite3.SQLITE_BUSY, sqlite3.SQLITE_LOCKED)


def _settle(answer: Future[None], error: Exception | None = None) -> None:
    # The one who asked may have been cancelled, or told that the store is closed, meanwhile.
    with contextlib.suppress(InvalidStateError):
        if not answer.done() and answer.set_running_or_notify_cancel():
            if error is None:
                answer.set_result(None)
            else:
                answer.set_exception(error)


def _connect(path: Path) -> sqlite3.Connection:
    path.parent.mkdir(parents=True, exist_ok=True)
    db = sqlite3.connect(path, isolation_level=None, timeout=BUSY_SEC)
    try:
        # Before anything is written: a file that is not ours to change stays as it is.
        db.execute("BEGIN")
        _check_schema(db, path)
        db.execute("COMMIT")
        db.execute("PRAGMA journal_mode = WAL")
        db.execute("PRAGMA synchronous = NORMAL")
        db.execute("PRAGMA foreign_keys = ON")
        if _version(db) != SCHEMA_VERSION:
            _bring_up_to_date(db, path)
    except BaseException:
        db.close()
        raise
    return db


def _bring_up_to_date(db: sqlite3.Connection, path: Path) -> None:
    """A new file, or one of an older version, which keeps all its numbers. In one piece: whatever breaks it off
    leaves the file as it was."""
    db.execute("BEGIN IMMEDIATE")
    # Looked at again: of several agents that start together, another one may have done it by now.
    _check_schema(db, path)
    version = _version(db)
    if version == 0:
        # One by one: executescript would commit what has been begun.
        for statement in _SCHEMA.split(";"):
            db.execute(statement)
        db.execute("INSERT INTO meta (key, value) VALUES ('alias_key', ?)", (secrets.token_hex(32),))
    if version == 1:
        # One row for each blow, to know again what was counted, which never came twice. No number is in it, and it
        # made the file grow by megabytes a day. Its room in the file is used for what comes next.
        db.execute("DROP TABLE run_events")
    db.execute(f"PRAGMA user_version = {SCHEMA_VERSION}")
    db.execute("COMMIT")


def _version(db: sqlite3.Connection) -> int:
    return int(db.execute("PRAGMA user_version").fetchone()[0])


def _check_schema(db: sqlite3.Connection, path: Path) -> None:
    """Within a transaction, so that both looks see the same file."""
    version = _version(db)
    if version > SCHEMA_VERSION:
        raise StatsError(
            f"{path.name} 是較新的 RO Agent 建立的（資料版本 {version}，這個程式支援到 {SCHEMA_VERSION}），請更新程式"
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


def open_stats(state_dir: Path | None, *, read_only: bool = False, close_limit_s: float = 5.0) -> Stats:
    """With read-only storage nothing is written at all, not even an empty file (262, --no-prefs)."""
    if read_only or state_dir is None:
        return NullStats()
    return StatsStore(state_dir / FILE_NAME, close_limit_s=close_limit_s)


if TYPE_CHECKING:
    _stats: tuple[type[Stats], ...] = (StatsStore, NullStats)
