from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path

import pytest
from replay_fakes import MemoryFile, full_frame, full_intent, make_profile, record_run

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Decision,
    Mode,
    RunState,
    Skipped,
    SourceKind,
    SourceRef,
    StorageState,
    Ticket,
    TicketState,
)
from ro_agent.telemetry.changes import changes
from ro_agent.telemetry.format import (
    FORMAT_VERSION,
    CommandRecord,
    DecisionRecord,
    EndRecord,
    FormatError,
    FrameRecord,
    GapRecord,
    Header,
    ProfileRecord,
    Record,
    StateRecord,
    SubmittedRecord,
    TimeBase,
    encode,
    load_recording,
    parse_recording,
)

HEADER = Header("0.1.0", "run-1", "cat-1", make_profile().digest(), 7, TimeBase(100), SourceKind.MOCK, Mode.ACTIVE)
PROFILE = ProfileRecord.of(make_profile().to_snapshot(), 0)


def lines(*records: Record, header: Header | None = HEADER, end: bool = True) -> list[bytes]:
    tail = [EndRecord(len(records), 0)] if end else []
    return [encode(r) for r in (*([header] if header else []), *records, *tail)]


def frames(*numbers: int) -> list[Record]:
    return [FrameRecord(full_frame(n, 100 * n)) for n in numbers]


def decision(index: int) -> DecisionRecord:
    return DecisionRecord(Decision(index, 100 * index, None, "無"))


def test_every_record_type_survives(tmp_path: Path) -> None:
    ticket = Ticket("r-1", "t1", ActionKind.USE_ITEM, TicketState.QUEUED, {"index": 2}, 100, 100, 600)
    records: list[Record] = [
        PROFILE,
        CommandRecord(Command(CommandKind.SELECT_PROFILE, "打王", "client_panel"), 0),
        FrameRecord(full_frame()),
        DecisionRecord(
            Decision(
                0, 100, full_intent(), "補血", (Skipped("二連矢", "SP 不足", SourceRef("a.yaml", 3)),), "50:79", "death"
            )
        ),
        SubmittedRecord("r-1", full_intent(), ticket),
        StateRecord(RunState.RUNNING, "開始", 100),
        GapRecord(2, "寫入跟不上"),
    ]
    path = tmp_path / "a.jsonl"
    path.write_bytes(b"".join(lines(*records)))
    recording = load_recording(path)
    assert recording.header == HEADER
    assert list(recording.records) == [*records, EndRecord(len(records), 0)]
    assert recording.name == "a.jsonl"
    # The settings come back as they were, and the header says which they are.
    assert PROFILE.load().digest() == make_profile().digest() == HEADER.profile_digest


@pytest.mark.parametrize("version", [1, 2])
def test_the_places_of_an_item_come_out_of_an_older_file(version: int) -> None:
    """Up to version 2 they were called equip_slots (where it is worn) and wear_slots (where it could be)."""
    ring = BagItem(7, 2601, 1, "ring", worn_in=8, fits_in=136)
    worn = replace(full_frame(0, 0), bag=(ring, replace(ring, index=8, worn_in=128)), cart=(ring,))
    off = replace(worn, index=1, now_ms=100, bag=(replace(ring, worn_in=0), worn.bag[1]))
    stored = replace(off, index=2, now_ms=200, storage=StorageState(open=True, items=(ring,)), bag=())
    now = [encode(replace(HEADER, format=version)), encode(FrameRecord(worn))]
    if version == 1:
        now += [encode(FrameRecord(off)), encode(FrameRecord(stored))]
    else:
        now += [encode(changes(worn, off)), encode(changes(off, stored))]
    now.append(encode(EndRecord(3, 0)))
    old = [line.replace(b'"worn_in"', b'"equip_slots"').replace(b'"fits_in"', b'"wear_slots"') for line in now]
    assert [line for line in old if b"equip_slots" in line] == old[1:-1]
    assert parse_recording(old).frames == (worn, off, stored)


@pytest.mark.parametrize("version", [FORMAT_VERSION + 1, 0, True, "1", None])
def test_refuses_another_format_version(version: object) -> None:
    raw = json.loads(encode(HEADER)) | {"format": version, "added_later": 1}
    with pytest.raises(FormatError, match="第 1 行") as error:
        parse_recording([json.dumps(raw).encode() + b"\n"])
    if version == FORMAT_VERSION + 1:
        assert "請先更新" in str(error.value)


@pytest.mark.parametrize(
    ("content", "line", "message"),
    [
        ([], 1, "缺少檔頭"),
        (lines(PROFILE, header=None), 1, "缺少檔頭"),
        ([encode(HEADER)[:-20]], 1, "檔頭不完整"),
        ([encode(HEADER), encode(HEADER)], 2, "重複的檔頭"),
        ([encode(HEADER), b'{"type":"frame",\n', encode(PROFILE)], 2, "內容損壞"),
        ([encode(HEADER), b"\n"], 2, "內容損壞"),
        ([encode(HEADER), b'{"type":"nonsense"}\n'], 2, "不認得"),
        ([encode(HEADER), b"[1]\n"], 2, "不認得"),
        ([encode(HEADER), b'{"type":"state","state":"running","reason":"","now_ms":"5"}\n'], 2, "now_ms"),
        (lines(PROFILE, *frames(0, 1, 3)), 5, "第 1 格之後是第 3 格"),
        (lines(PROFILE, *frames(4, 4)), 4, "影格序號不連續"),
        (lines(FrameRecord(full_frame(0, 500)), FrameRecord(full_frame(1, 400))), 3, "時間倒退"),
        (lines(decision(0)), 2, "沒有對應的影格"),
        (lines(*frames(0), decision(0), decision(0)), 4, "重複的決策"),
        ([*lines(PROFILE), encode(PROFILE)], 4, "結尾之後"),
        ([encode(HEADER), encode(EndRecord(3, 0))], 2, "筆數不符"),
        (lines(ProfileRecord(0, "0" * 64, PROFILE.snapshot)), 2, "摘要不符"),
        (lines(ProfileRecord.of({"settings": {}}, 0)), 2, "無法還原"),
    ],
)
def test_refuses_what_is_wrong_and_says_where(content: list[bytes], line: int, message: str) -> None:
    with pytest.raises(FormatError, match=message) as error:
        parse_recording(content)
    assert error.value.line == line
    assert f"第 {line} 行" in str(error.value)


def test_a_marked_gap_may_skip_frames_but_is_not_complete() -> None:
    recording = parse_recording(lines(PROFILE, *frames(0), GapRecord(3, "寫入跟不上"), decision(1), *frames(3)))
    assert not recording.complete
    assert "第 4 行" in recording.problems[0]
    with pytest.raises(FormatError):  # not backwards, though
        parse_recording(lines(PROFILE, *frames(5), GapRecord(3, "寫入跟不上"), *frames(4)))


async def test_a_file_cut_off_anywhere_is_read_up_to_there() -> None:
    file = MemoryFile()
    await record_run(file, frames=3)
    data = bytes(file.data)
    whole = parse_recording(data.splitlines(keepends=True))
    assert whole.complete
    first_line = data.index(b"\n") + 1
    for size in range(first_line, len(data) - 1, 5):
        cut = parse_recording(data[:size].splitlines(keepends=True))
        assert not cut.complete
        assert cut.records == whole.records[: len(cut.records)]


def test_without_settings_it_is_not_complete() -> None:
    assert parse_recording(lines(*frames(0))).problems == ("沒有設定副本",)
