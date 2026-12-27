"""Frames are written as what changed; what comes back must be the same frames."""

from __future__ import annotations

import json
from dataclasses import replace
from pathlib import Path

import pytest
from replay_fakes import LEADER, OWN, MemoryFile, full_frame, info, make_profile

from ro_agent.engine.types import (
    BagItem,
    CharSlot,
    DialogState,
    Frame,
    Hazard,
    HelperState,
    LoginState,
    NavState,
    PartyMember,
    PetState,
    Quest,
    QuestObjective,
    ShopRow,
    ShopState,
    StorageState,
    Unit,
    UnitKind,
)
from ro_agent.telemetry.changes import ChangesRecord, apply, changes
from ro_agent.telemetry.format import FormatError, FrameRecord, encode, load_recording, parse_recording
from ro_agent.telemetry.recorder import JsonlRecorder


def item(index: int, amount: int = 1) -> BagItem:
    return BagItem(index, 500 + index, amount, f"fp{index}")


def back(before: Frame, after: Frame) -> Frame:
    line = encode(changes(before, after))
    raw = json.loads(line)
    return apply(before, ChangesRecord(raw["base"], raw["frame"]))


LIVE = replace(
    full_frame(1, 200),
    scene="map",
    blocking_window="shop",
    hazards=(Hazard("9:1", (3, 3), 89, hostile=None),),
    party=(PartyMember("150001", LEADER, cell=(1, 2)), PartyMember("150002", OWN, is_self=True)),
    pet=PetState("小波利", 50),
    homunculus=HelperState("80:1", "莉芙"),
    quests=(Quest(7, "打波利", False, (QuestObjective(1, 5, 1002),)),),
    nav=NavState(True, "walk", "prontera", (1, 1)),
    dialog=DialogState(True, "5:1", "卡普拉", 3, "menu", f"你好，{OWN}", ("存倉", "離開")),
    shop=ShopState(True, "s1", 2, "buy", (ShopRow(501, 50),)),
    storage=StorageState(True, "personal", 1, 600, (item(1),)),
    has_cart=True,
    cart=(item(2),),
)


@pytest.mark.parametrize(
    "after",
    [
        full_frame(1, 200),
        LIVE,
        replace(LIVE, bag=(), cart=None, party=None, dialog=None),
        # Added at the end, taken from the middle, changed in place.
        replace(LIVE, bag=(item(1), item(3, 9), item(4))),
        # Put in another order, and the same key twice: neither may come back tidied up.
        replace(LIVE, bag=(item(3), item(1), item(2))),
        replace(LIVE, bag=(item(1), item(1, 5))),
    ],
)
def test_a_frame_comes_back_as_it_was(after: Frame) -> None:
    for before in (replace(LIVE, index=0, bag=(item(1), item(2), item(3))), full_frame(0, 100)):
        assert back(before, after) == after


def test_what_did_not_change_is_not_written() -> None:
    before = replace(LIVE, bag=tuple(item(i) for i in range(60)))
    after = replace(before, index=2, now_ms=300, bag=(item(0, 7), *before.bag[1:]))
    record = changes(before, after)
    assert set(record.frame) == {"index", "now_ms", "bag"}
    assert [entry["index"] for entry in record.frame["bag"]["set"]] == [0]


def test_a_change_without_its_frame_is_refused() -> None:
    header, whole, second, _ = _file((full_frame(0, 100), full_frame(1, 200)))
    with pytest.raises(FormatError, match="沒有完整的影格"):
        parse_recording([header, second])
    broken = json.loads(second) | {"base": 5}
    with pytest.raises(FormatError, match="對不起來"):
        parse_recording([header, whole, json.dumps(broken).encode() + b"\n"])
    odd = json.loads(second)
    odd["frame"]["bag"] = {"gone": [99], "set": []}
    with pytest.raises(FormatError, match="對不起來"):
        parse_recording([header, whole, json.dumps(odd).encode() + b"\n"])


def _file(frames: tuple[Frame, ...]) -> list[bytes]:
    from ro_agent.telemetry.format import EndRecord, FrameEncoder, Header, TimeBase

    run = info()
    encoder = FrameEncoder()
    header = Header("0", "r", "c", make_profile().digest(), 0, TimeBase(), run.source, run.mode)
    return [
        encode(header),
        *(encoder.encode(FrameRecord(frame)) for frame in frames),
        encode(EndRecord(len(frames), 0)),
    ]


async def test_after_a_failed_write_a_whole_frame_comes_first() -> None:
    def fail_second(number: int) -> None:
        if number == 2:
            raise OSError(28, "No space left")

    file = MemoryFile(fail_second)
    recorder = JsonlRecorder(Path("unused"), info(), create=lambda _: file)
    for index in range(4):
        written = file.writes
        recorder.frame(full_frame(index, 100 * index))
        while file.writes == written:
            await _tick()
    await recorder.close()
    seen = [frame.index for frame in file.recording().frames]
    assert seen == [0, 2, 3]
    assert file.recording().frames[-1].bag == full_frame(3).bag


async def _tick() -> None:
    import asyncio

    await asyncio.sleep(0.001)


async def test_a_long_quiet_run_is_small(tmp_path: Path) -> None:
    """267: 20 units, 60 items and 30 skills took 21 KB a frame when all of it was written each time."""
    from ro_agent.engine.types import SkillState, SkillTarget

    base = replace(
        full_frame(),
        bag=tuple(BagItem(i, 500 + i, 5, "0123456789abcdef", f"道具{i}", "usable", 10) for i in range(60)),
        skills=tuple(SkillState(i, 10, SkillTarget.ENEMY, f"技能{i}", 12, range_cells=9) for i in range(30)),
        units=tuple(Unit(f"{i}:1", UnitKind.MONSTER, (i, i), 1002, "波利", 50, 60) for i in range(20)),
    )
    recorder = JsonlRecorder(tmp_path / "long.jsonl", info())
    frames = []
    for index in range(200):
        # Three of the twenty take a step.
        units = tuple(
            replace(u, cell=(n + index % 7, n)) if (n + index) % 7 == 0 else u for n, u in enumerate(base.units)
        )
        frames.append(replace(base, index=index, now_ms=index * 100, observed_ms=index * 100, units=units))
        recorder.frame(frames[-1])
    await recorder.close()
    assert (tmp_path / "long.jsonl").stat().st_size / 200 < 3500
    seen = load_recording(tmp_path / "long.jsonl").frames
    assert [f.units for f in seen] == [f.units for f in frames]


async def test_names_in_the_live_only_parts_are_taken_out() -> None:
    file = MemoryFile()
    recorder = JsonlRecorder(Path("unused"), info(), create=lambda _: file)
    slots = (CharSlot(0, OWN), CharSlot(1, "小號二二"))
    error = "NameTaken: 小號二二"
    recorder.frame(replace(full_frame(), scene="login", login=LoginState("chars", slots=slots, error=error)))
    recorder.frame(LIVE)
    await recorder.close()
    text = file.data.decode()
    for name in (OWN, LEADER, "小號二二", "小波利", "莉芙"):
        assert name not in text
    seen = file.recording().frames[1]
    # What an NPC says stays, for the rules look at it.
    assert seen.dialog is not None and seen.dialog.text == "你好，〔角色〕" and seen.dialog.options == ("存倉", "離開")
    assert "NameTaken" in text
