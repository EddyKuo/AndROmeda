"""Writes a run to a replay file without ever holding it up. Nothing here makes a recorder unless it is asked for."""

from __future__ import annotations

import re
import secrets
import shutil
from collections.abc import Callable
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from typing import TYPE_CHECKING, Protocol

from ro_agent import __version__
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command, Recorder
from ro_agent.engine.types import Decision, Frame, Intent, Mode, RunState, SourceKind, Ticket
from ro_agent.telemetry.format import (
    CommandRecord,
    DecisionRecord,
    EndRecord,
    FrameEncoder,
    FrameRecord,
    GapRecord,
    Header,
    ProfileRecord,
    Record,
    StateRecord,
    SubmittedRecord,
    TimeBase,
    encode,
)
from ro_agent.telemetry.redact import Redactor
from ro_agent.telemetry.writer import BackgroundWriter

REPLAY_DIR = "replays"
# A run of a day writes more than four gigabytes. With less room than this on the disk the recording ends, not the run.
LEAST_ROOM = 5 * 1024**3
CHECK_EVERY = 16 * 1024**2


@dataclass(frozen=True, slots=True)
class RunInfo:
    """What the header needs to know when a run starts."""

    run_id: str
    profile: LoadedProfile
    source: SourceKind
    mode: Mode
    seed: int = 0
    # source.clock.now_ms() at the start.
    origin_ms: int = 0
    # Names of our character that are not in the settings, such as --character.
    own_names: tuple[str, ...] = ()


@dataclass(frozen=True, slots=True)
class RecordingStatus:
    # None: nothing is being recorded.
    path: Path | None
    complete: bool
    lost: int = 0
    frames: int = 0
    # The first thing that went wrong, for people.
    problem: str | None = None


class RecordingFile(Protocol):
    def write(self, data: bytes, /) -> int | None: ...
    def seek(self, offset: int, /) -> int: ...
    def truncate(self, size: int, /) -> int: ...
    def close(self) -> None: ...


def new_run_id() -> str:
    return f"{datetime.now():%Y%m%d-%H%M%S}-{secrets.token_hex(3)}"


def _create(path: Path) -> RecordingFile:
    path.parent.mkdir(parents=True, exist_ok=True)
    # Unbuffered, so a failed write is known at once. "x": never write over another recording.
    return path.open("xb", buffering=0)


def _room(path: Path) -> int:
    return shutil.disk_usage(path.parent).free


class NullRecorder:
    """Recording is off."""

    @property
    def status(self) -> RecordingStatus:
        return RecordingStatus(None, complete=False)

    def profile(self, profile: LoadedProfile, epoch: int) -> None: ...
    def command(self, command: Command, before_frame: int) -> None: ...
    def frame(self, frame: Frame) -> None: ...
    def decision(self, decision: Decision) -> None: ...
    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None: ...
    def state(self, state: RunState, reason: str, now_ms: int) -> None: ...
    async def close(self) -> None: ...


class JsonlRecorder:
    """Call it from one thread. Names, chat and secrets are taken out before anything reaches the file (redact.py)."""

    def __init__(
        self,
        path: Path,
        info: RunInfo,
        *,
        capacity: int = 4096,
        close_limit_s: float = 3.0,
        create: Callable[[Path], RecordingFile] = _create,
        room: Callable[[Path], int] = _room,
        check_every: int = CHECK_EVERY,
    ) -> None:
        self._path = path
        self._create = create
        self._room = room
        self._check_every = check_every
        self._close_limit_s = close_limit_s
        # Caller's side: records the full queue did not take, and those not yet told about in a gap line.
        self._refused = 0
        self._refused_untold = 0
        self._problem: str | None = None
        self._finished: bool | None = None
        # Made here and not with the first batch: which alias a name gets must not depend on how batches fall.
        self._redactor = Redactor(info.own_names)
        self._header = self._encode_header(info)
        # The rest belongs to the writer thread.
        self._file: RecordingFile | None = None
        self._cannot_open = False
        self._no_room = False
        self._next_check = check_every
        self._good_size = 0
        self._torn = False
        self._lines = 0
        self._failed = 0
        self._failed_untold = 0
        self._fail_reason = ""
        self._last_frame: tuple[int, int] | None = None
        self._encoder = FrameEncoder()
        self._frames = 0
        self._writer: BackgroundWriter[_Pending] = BackgroundWriter(
            "ro-agent-recorder", self._write_batch, self._finish, capacity=capacity
        )

    def _encode_header(self, info: RunInfo) -> bytes:
        first = ProfileRecord.of(self._redactor.profile(info.profile), 0)
        return encode(
            Header(
                agent_version=__version__,
                run_id=info.run_id,
                catalog_version=info.profile.names.catalog_version,
                profile_digest=first.digest,
                seed=info.seed,
                time_base=TimeBase(info.origin_ms),
                source=info.source,
                mode=info.mode,
            )
        )

    @property
    def status(self) -> RecordingStatus:
        lost = self._refused + self._failed
        problem = self._problem
        if self._writer.closing and self._finished is not True:
            problem = problem or "關閉時限內沒有寫完錄製檔"
        return RecordingStatus(self._path, lost == 0 and problem is None, lost, self._frames, problem)

    # --- Recorder ------------------------------------------------------------------------------

    def profile(self, profile: LoadedProfile, epoch: int) -> None:
        self._put(lambda r: ProfileRecord.of(r.profile(profile), epoch))

    def command(self, command: Command, before_frame: int) -> None:
        self._put(lambda r: CommandRecord(r.command(command), before_frame))

    def frame(self, frame: Frame) -> None:
        self._put(lambda r: FrameRecord(r.frame(frame)))

    def decision(self, decision: Decision) -> None:
        self._put(lambda r: DecisionRecord(r.decision(decision)))

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self._put(lambda r: SubmittedRecord(operation_id, r.intent(intent), r.ticket(ticket)))

    def state(self, state: RunState, reason: str, now_ms: int) -> None:
        self._put(lambda r: StateRecord(state, r.text(reason), now_ms))

    async def close(self) -> None:
        drained = await self._writer.close(self._close_limit_s)
        if self._finished is None:
            self._finished = drained
        if not drained:
            error = self._writer.error
            self._note(f"錄製寫入失敗：{error}" if error else "關閉時限內沒有寫完錄製檔")

    def _put(self, pending: _Pending) -> None:
        if self._refused_untold:
            lost = self._refused_untold
            if self._writer.put(lambda r: GapRecord(lost, "寫入跟不上")):
                self._refused_untold = 0
        if self._refused_untold or not self._writer.put(pending):
            self._refused += 1
            self._refused_untold += 1
            self._note("錄製已經關閉" if self._writer.closing else "寫入跟不上，遺失部分紀錄")

    def _note(self, problem: str) -> None:
        self._problem = self._problem or problem

    # --- writer thread -------------------------------------------------------------------------

    def _write_batch(self, batch: list[_Pending]) -> None:
        lines: list[bytes] = []
        # If the batch cannot be written: records that are lost with it, and losses its gap lines were to tell about.
        fresh = 0
        told = 0
        frames = 0
        for pending in batch:
            try:
                record = pending(self._redactor)
                if isinstance(record, FrameRecord) and not self._in_order(record.frame):
                    continue
                line = self._encoder.encode(record)
            except Exception as error:
                # One value that cannot be written must not take the rest of the run with it.
                self._lose(1, f"無法編碼（{type(error).__name__}）")
                continue
            frames += isinstance(record, FrameRecord)
            if self._failed_untold:
                told += self._failed_untold
                lines.append(self._gap_line())
            if isinstance(record, GapRecord):
                told += record.lost
            else:
                fresh += 1
            lines.append(line)
        if lines and not self._append(lines):
            self._encoder.forget()
            self._lose(fresh, self._fail_reason)
            self._failed_untold += told
        else:
            self._frames += frames

    def _in_order(self, frame: Frame) -> bool:
        """A reader refuses frames out of order: leave them out, and mark the place where one is missing."""
        last, now = self._last_frame, (frame.index, frame.now_ms)
        if last is not None and (now[0] <= last[0] or now[1] < last[1]):
            self._lose(1, "影格序號或時間倒退")
            return False
        if last is not None and now[0] > last[0] + 1 and not self._failed_untold:
            self._lose(now[0] - last[0] - 1, "影格序號跳號")
        self._last_frame = now
        return True

    def _lose(self, count: int, reason: str) -> None:
        self._failed += count
        self._failed_untold += count
        self._fail_reason = reason
        self._note(f"遺失部分紀錄：{reason}")

    def _gap_line(self) -> bytes:
        line = encode(GapRecord(self._failed_untold, self._fail_reason))
        self._failed_untold = 0
        return line

    def _append(self, lines: list[bytes], *, last: bool = False) -> bool:
        """All of it or, as far as a reader can see, none of it."""
        if self._cannot_open or (self._no_room and not last):
            return False
        try:
            if self._good_size >= self._next_check and not last:
                self._next_check = self._good_size + self._check_every
                if self._room(self._path) < LEAST_ROOM:
                    self._no_room, self._fail_reason = True, "磁碟快滿了，不再錄製"
                    return False
            if self._file is None:
                self._file = self._open()
            if self._torn:
                self._file.truncate(self._good_size)
                self._file.seek(self._good_size)
                self._torn = False
            data = b"".join(lines)
            if self._good_size == 0:
                data = self._header + data
            self._torn = True
            view = memoryview(data)
            while view:
                view = view[self._file.write(bytes(view)) or 0 :]
            self._torn = False
        except OSError as error:
            self._fail_reason = f"磁碟寫入失敗：{error.strerror or type(error).__name__}"
            return False
        self._good_size += len(data)
        self._lines += len(lines)
        return True

    def _open(self) -> RecordingFile:
        try:
            return self._create(self._path)
        except OSError:
            self._cannot_open = True
            raise

    def _finish(self, drained: bool) -> None:
        if drained:
            if self._refused_untold:
                self._failed_untold += self._refused_untold
                self._fail_reason = self._fail_reason or "寫入跟不上"
                self._refused_untold = 0
            tail = [self._gap_line()] if self._failed_untold else []
            tail.append(encode(EndRecord(self._lines + len(tail), self._refused + self._failed)))
            if not self._append(tail, last=True):
                self._note(f"錄製檔沒有寫完：{self._fail_reason}")
        if self._file is not None:
            if self._torn:
                self._file.truncate(self._good_size)
            self._file.close()


_Pending = Callable[[Redactor], Record]


def open_recorder(
    state_dir: Path | None, info: RunInfo, *, enabled: bool = False, read_only: bool = False
) -> JsonlRecorder | NullRecorder:
    """Off unless asked for, and always off with read-only storage: then no file or folder is made (267 §6)."""
    if not enabled or read_only or state_dir is None:
        return NullRecorder()
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]{0,99}", info.run_id):
        raise ValueError(f"run id cannot be a file name: {info.run_id!r}")
    return JsonlRecorder(state_dir / REPLAY_DIR / f"{info.run_id}.jsonl", info)


if TYPE_CHECKING:
    _recorders: tuple[type[Recorder], ...] = (JsonlRecorder, NullRecorder)
