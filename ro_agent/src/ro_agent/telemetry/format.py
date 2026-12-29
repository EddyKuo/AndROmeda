"""The replay file: one JSON object a line, in the order things happened (267 §6).

Line 1 is the header. ``gap`` lines stand where records were lost, and ``end`` closes a file that was written out in
full; without it the recording was cut off. A frame after the first is a ``changes`` line on the frame before it;
readers hand it out as a whole ``FrameRecord``. Raise FORMAT_VERSION when a record or a type of engine/types.py changes
in a way an older reader would get wrong.
"""

from __future__ import annotations

import hashlib
import json
from collections.abc import Iterable, Iterator, Mapping
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

from pydantic import TypeAdapter, ValidationError

from ro_agent.config import gone
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command
from ro_agent.engine.types import Decision, Frame, Intent, Mode, RunState, SourceKind, Ticket
from ro_agent.telemetry.changes import ChangesRecord, apply, changes

# 2: "changes" lines. Files of version 1 have none and are read the same way.
# 3: other names for the places of a BagItem. They are put into older files while those are read.
FORMAT_VERSION = 3
_RENAMED = {"equip_slots": "worn_in", "wear_slots": "fits_in"}


class FormatError(Exception):
    """The file was refused. ``line`` counts from 1."""

    def __init__(self, line: int, message: str) -> None:
        self.line = line
        super().__init__(f"錄製檔第 {line} 行：{message}")


@dataclass(frozen=True, slots=True)
class TimeBase:
    """All times in the file are on the clock of the recorded source, which stood at ``origin_ms`` at the start."""

    origin_ms: int = 0
    unit: str = "ms"


@dataclass(frozen=True, slots=True)
class Header:
    agent_version: str
    run_id: str
    catalog_version: str
    profile_digest: str
    seed: int
    time_base: TimeBase
    source: SourceKind
    mode: Mode
    format: int = FORMAT_VERSION


@dataclass(frozen=True, slots=True)
class ProfileRecord:
    epoch: int
    digest: str
    snapshot: dict[str, Any]

    @classmethod
    def of(cls, snapshot: Mapping[str, Any], epoch: int) -> ProfileRecord:
        plain = json.loads(json.dumps(snapshot, ensure_ascii=False))
        return cls(epoch, snapshot_digest(plain), plain)

    def load(self) -> LoadedProfile:
        return LoadedProfile.from_snapshot({**self.snapshot, "settings": gone.without(self.snapshot["settings"])})


@dataclass(frozen=True, slots=True)
class CommandRecord:
    command: Command
    before_frame: int


@dataclass(frozen=True, slots=True)
class FrameRecord:
    frame: Frame


@dataclass(frozen=True, slots=True)
class DecisionRecord:
    decision: Decision


@dataclass(frozen=True, slots=True)
class SubmittedRecord:
    operation_id: str
    intent: Intent
    # The first answer. Later states come with the frames.
    ticket: Ticket


@dataclass(frozen=True, slots=True)
class StateRecord:
    state: RunState
    reason: str
    now_ms: int


@dataclass(frozen=True, slots=True)
class GapRecord:
    lost: int
    reason: str


@dataclass(frozen=True, slots=True)
class EndRecord:
    # Lines between the header and this one.
    records: int
    # Records lost over the whole run.
    lost: int


Record = (
    ProfileRecord | CommandRecord | FrameRecord | DecisionRecord | SubmittedRecord | StateRecord | GapRecord | EndRecord
)

_TYPES: dict[str, type[Any]] = {
    "header": Header,
    "profile": ProfileRecord,
    "command": CommandRecord,
    "frame": FrameRecord,
    "changes": ChangesRecord,
    "decision": DecisionRecord,
    "submitted": SubmittedRecord,
    "state": StateRecord,
    "gap": GapRecord,
    "end": EndRecord,
}
_NAMES = {cls: name for name, cls in _TYPES.items()}
_ADAPTERS: dict[str, TypeAdapter[Any]] = {name: TypeAdapter(cls) for name, cls in _TYPES.items()}


def snapshot_digest(snapshot: Mapping[str, Any]) -> str:
    """The same number as LoadedProfile.digest, from a snapshot that may have been redacted."""
    text = json.dumps(snapshot, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(text.encode()).hexdigest()


def to_plain(value: Header | Record | ChangesRecord) -> dict[str, Any]:
    name = _NAMES[type(value)]
    # A value of the wrong type is an error here, not a file nobody can read later.
    return {"type": name, **_ADAPTERS[name].dump_python(value, mode="json", warnings="error")}


def encode(value: Header | Record | ChangesRecord) -> bytes:
    return json.dumps(to_plain(value), ensure_ascii=False, allow_nan=False, separators=(",", ":")).encode() + b"\n"


class FrameEncoder:
    """For one file, in its order. Call ``forget`` when a line it made did not get into the file."""

    def __init__(self) -> None:
        self._last: Frame | None = None

    def encode(self, value: Record) -> bytes:
        if not isinstance(value, FrameRecord):
            return encode(value)
        line = encode(value if self._last is None else changes(self._last, value.frame))
        self._last = value.frame
        return line

    def forget(self) -> None:
        self._last = None


def _renamed(entry: dict[str, Any]) -> dict[str, Any]:
    return {_RENAMED.get(name, name): value for name, value in entry.items()}


def _decode(line: bytes, number: int, version: int = FORMAT_VERSION) -> Header | Record | ChangesRecord:
    try:
        raw = json.loads(line)
    except ValueError as error:
        raise FormatError(number, "內容損壞，讀不出來") from error
    name = raw.get("type") if isinstance(raw, dict) else None
    if not isinstance(name, str) or name not in _TYPES:
        raise FormatError(number, f"不認得的紀錄種類：{name!r}")
    if name == "header":
        _check_version(raw.get("format"), number)
    if version < 3 and name in ("frame", "changes"):
        line = json.dumps(json.loads(line, object_hook=_renamed)).encode()
    try:
        value: Header | Record | ChangesRecord = _ADAPTERS[name].validate_json(line, strict=True)
    except ValidationError as error:
        first = error.errors(include_url=False, include_input=False)[0]
        where = ".".join(str(part) for part in first["loc"])
        raise FormatError(number, f"{name} 紀錄的內容不正確（{where}：{first['msg']}）") from error
    return value


def _check_version(version: object, number: int) -> None:
    if not isinstance(version, int) or isinstance(version, bool) or version < 1:
        raise FormatError(number, f"檔頭的格式版本不正確：{version!r}")
    if version > FORMAT_VERSION:
        raise FormatError(
            number, f"格式版本 {version} 比這個程式支援的版本 {FORMAT_VERSION} 新，請先更新 RO Agent 再重播"
        )


class RecordingReader:
    """Iterate once over ``(line number, record)``. ``problems`` is filled while reading: empty means complete.

    Raises FormatError for anything that is wrong inside the file. Only the last line may be broken off.
    """

    def __init__(self, lines: Iterable[bytes]) -> None:
        self._lines = _numbered(lines)
        self.problems: list[str] = []
        self._last: Frame | None = None
        self._decided = False
        self._gap = False
        number, line, whole = next(self._lines, (1, b"", True))
        if not line.strip():
            raise FormatError(number, "缺少檔頭，檔案是空的")
        try:
            first = _decode(line, number)
        except FormatError as error:
            if whole:
                raise
            raise FormatError(number, "檔頭不完整") from error
        if not isinstance(first, Header):
            raise FormatError(number, "缺少檔頭，不是 RO Agent 錄下的檔案")
        self.header = first

    def __iter__(self) -> Iterator[tuple[int, Record]]:
        count = 0
        ended = False
        for number, line, whole in self._lines:
            try:
                record = _decode(line, number, self.header.format)
            except FormatError:
                if whole:
                    raise
                self.problems.append(f"第 {number} 行沒有寫完，只讀到前一行")
                break
            if ended:
                raise FormatError(number, "結尾之後還有內容")
            if isinstance(record, Header):
                raise FormatError(number, "重複的檔頭")
            if isinstance(record, ChangesRecord):
                record = self._whole(number, record)
            self._check(number, record, count)
            ended = isinstance(record, EndRecord)
            count += 1
            yield number, record
        if not ended and not self.problems:
            self.problems.append("沒有結尾紀錄，錄製中途中斷")

    def _whole(self, number: int, record: ChangesRecord) -> FrameRecord:
        if self._last is None:
            raise FormatError(number, "影格只記了變動，前面沒有完整的影格")
        try:
            return FrameRecord(apply(self._last, record))
        except (ValueError, KeyError, TypeError) as error:
            raise FormatError(number, "影格的變動和前一格對不起來") from error

    def _check(self, number: int, record: Record, count: int) -> None:
        match record:
            case FrameRecord(frame):
                last = self._last
                if last is not None:
                    if frame.index <= last.index or (frame.index != last.index + 1 and not self._gap):
                        raise FormatError(number, f"影格序號不連續，第 {last.index} 格之後是第 {frame.index} 格")
                    if frame.now_ms < last.now_ms:
                        raise FormatError(number, f"時間倒退，從 {last.now_ms} 變成 {frame.now_ms} 毫秒")
                self._last, self._decided, self._gap = frame, False, False
            case DecisionRecord(decision):
                if not self._gap and (self._last is None or decision.frame_index != self._last.index):
                    raise FormatError(number, f"第 {decision.frame_index} 格的決策前面沒有對應的影格")
                if self._decided and not self._gap:
                    raise FormatError(number, f"第 {decision.frame_index} 格有重複的決策")
                self._decided = not self._gap
            case ProfileRecord():
                if snapshot_digest(record.snapshot) != record.digest:
                    raise FormatError(number, "設定副本和它的摘要不符")
                try:
                    record.load()
                except (ValueError, KeyError, TypeError, AttributeError) as error:
                    raise FormatError(number, "設定副本無法還原") from error
            case GapRecord():
                self._gap = True
                self.problems.append(f"第 {number} 行：遺失 {record.lost} 筆紀錄（{record.reason}）")
            case EndRecord():
                if record.records != count:
                    raise FormatError(number, f"筆數不符，應有 {record.records} 筆，實際讀到 {count} 筆")
                if record.lost and not self.problems:
                    self.problems.append(f"錄製時遺失 {record.lost} 筆紀錄")


def _numbered(lines: Iterable[bytes]) -> Iterator[tuple[int, bytes, bool]]:
    """(number, line, was it ended by a newline)."""
    for number, line in enumerate(lines, 1):
        yield number, line, line.endswith(b"\n")


@dataclass(frozen=True, slots=True)
class Recording:
    header: Header
    records: tuple[Record, ...]
    # Why it is not complete, for people. Empty: it is.
    problems: tuple[str, ...] = ()
    name: str = field(default="", compare=False)

    @property
    def complete(self) -> bool:
        return not self.problems

    @property
    def frames(self) -> tuple[Frame, ...]:
        return tuple(r.frame for r in self.records if isinstance(r, FrameRecord))


def parse_recording(lines: Iterable[bytes], name: str = "") -> Recording:
    reader = RecordingReader(lines)
    records = tuple(record for _, record in reader)
    problems = list(reader.problems)
    if not any(isinstance(r, ProfileRecord) for r in records):
        problems.append("沒有設定副本")
    return Recording(reader.header, records, tuple(problems), name)


def load_recording(path: Path) -> Recording:
    """Reads the whole file; call it off the event loop. Raises FormatError or OSError."""
    with path.open("rb") as file:
        return parse_recording(file, path.name)
