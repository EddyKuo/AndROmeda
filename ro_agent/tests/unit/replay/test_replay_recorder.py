from __future__ import annotations

import socket
from dataclasses import replace
from pathlib import Path

import pytest
from replay_fakes import (
    LEADER,
    OWN,
    STRANGER,
    Gate,
    MemoryFile,
    full_frame,
    full_intent,
    info,
    make_profile,
    record_run,
    wait_until,
)

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    Decision,
    GameEvent,
    HelperState,
    PartyMember,
    PetState,
    RunState,
    SourceRef,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.telemetry.format import EndRecord, FrameRecord, GapRecord, ProfileRecord, SubmittedRecord, load_recording
from ro_agent.telemetry.recorder import LEAST_ROOM, JsonlRecorder, NullRecorder, open_recorder


def recorder_on(file: MemoryFile, **options: object) -> JsonlRecorder:
    return JsonlRecorder(Path("unused"), info(), create=lambda _: file, **options)  # type: ignore[arg-type]


async def test_the_same_input_gives_the_same_bytes_but_for_the_run_id() -> None:
    one, two = MemoryFile(), MemoryFile()
    await record_run(one)
    await record_run(two)
    assert one.data == two.data

    here, there = MemoryFile(), MemoryFile()
    for file, run_id in ((here, "run-1"), (there, "run-2")):
        recorder = JsonlRecorder(Path("unused"), info(run_id), create=lambda _, file=file: file)
        recorder.profile(make_profile(), 0)
        recorder.frame(full_frame())
        await recorder.close()
    assert here.data != there.data
    assert here.data.replace(b"run-1", b"run-2", 1) == there.data


async def test_how_the_batches_fall_does_not_matter() -> None:
    async def record(file: MemoryFile, gate: Gate | None) -> bytes:
        recorder = recorder_on(file)
        # A frame with a stranger comes first, so the aliases would differ if they were given out per batch.
        recorder.frame(replace(full_frame(0, 0), units=(Unit("1:1", UnitKind.PLAYER, (0, 0), name="陌生人"),)))
        if gate:
            assert gate.reached.wait(5)
        recorder.profile(make_profile(), 0)
        for index in range(1, 50):
            recorder.frame(full_frame(index, index))
            if not gate:
                wait_until(lambda index=index: recorder.status.frames > index)
        if gate:
            gate.open()
        await recorder.close()
        return bytes(file.data)

    gate = Gate()
    assert await record(MemoryFile(), None) == await record(MemoryFile(gate), gate)


async def test_writes_a_real_file_and_never_over_another(tmp_path: Path) -> None:
    for expected in (True, False):
        recorder = open_recorder(tmp_path, info(), enabled=True)
        assert isinstance(recorder, JsonlRecorder)
        recorder.profile(make_profile(), 0)
        recorder.frame(full_frame())
        await recorder.close()
        assert recorder.status.complete is expected
        path = recorder.status.path
        assert path == tmp_path / "replays" / "run-1.jsonl"
        assert load_recording(path).complete
    assert "磁碟寫入失敗" in (recorder.status.problem or "")


@pytest.mark.parametrize("options", [{}, {"enabled": False}, {"enabled": True, "read_only": True}])
async def test_off_means_no_file_no_folder_no_socket(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, options: dict[str, bool]
) -> None:
    def refuse(*_: object, **__: object) -> None:
        raise AssertionError("no socket")

    state_dir = tmp_path / "state"
    recorder = open_recorder(state_dir, info(), **options)
    monkeypatch.setattr(socket.socket, "connect", refuse)
    recorder.profile(make_profile(), 0)
    recorder.frame(full_frame())
    recorder.submitted("r-1", full_intent(), full_frame().tickets[0])
    await recorder.close()
    assert isinstance(recorder, NullRecorder)
    assert recorder.status.path is None
    assert not state_dir.exists()


def test_a_run_id_cannot_leave_the_folder(tmp_path: Path) -> None:
    with pytest.raises(ValueError):
        open_recorder(tmp_path, info("../outside"), enabled=True)
    assert not list(tmp_path.iterdir())


async def test_a_slow_disk_never_holds_the_caller_and_the_gap_is_marked() -> None:
    gate = Gate()
    file = MemoryFile(gate)
    recorder = recorder_on(file, capacity=4)
    recorder.profile(make_profile(), 0)
    assert gate.reached.wait(5)  # the thread is stuck in its first write
    for index in range(10):
        recorder.frame(full_frame(index, 100 * index))
    assert recorder.status.lost == 6
    assert not recorder.status.complete
    gate.open()
    await recorder.close()
    recording = file.recording()
    assert [f.index for f in recording.frames] == [0, 1, 2, 3]
    assert [r for r in recording.records if isinstance(r, GapRecord)] == [GapRecord(6, "寫入跟不上")]
    assert recording.records[-1] == EndRecord(6, 6)
    assert not recording.complete


async def test_after_a_gap_recording_goes_on() -> None:
    gate = Gate()
    file = MemoryFile(gate)
    recorder = recorder_on(file, capacity=2)
    recorder.profile(make_profile(), 0)
    assert gate.reached.wait(5)
    for index in range(4):
        recorder.frame(full_frame(index, 100 * index))
    gate.open()
    wait_until(lambda: recorder.status.frames == 2)
    recorder.frame(full_frame(4, 400))
    await recorder.close()
    recording = file.recording()
    assert [f.index for f in recording.frames] == [0, 1, 4]
    assert not recording.complete


async def test_a_failed_write_leaves_a_readable_file_with_the_gap_marked() -> None:
    file = MemoryFile()

    def fail_second(n: int) -> None:
        if n == 2:
            file.data.extend(b'{"type":"fra')  # half of it got through
            raise OSError(28, "No space left on device")

    file._before_write = fail_second
    recorder = recorder_on(file)
    for index in range(3):
        recorder.frame(full_frame(index, 100 * index))
        wait_until(lambda index=index: file.writes > index)
    await recorder.close()
    recording = file.recording()
    assert [f.index for f in recording.frames] == [0, 2]
    assert any("No space left" in problem for problem in recording.problems)
    assert recorder.status.lost == 1
    assert "No space left" in (recorder.status.problem or "")


async def test_a_disk_that_stays_broken_is_reported() -> None:
    def fail(_: int) -> None:
        raise OSError(5, "I/O error")

    file = MemoryFile(fail)
    recorder = recorder_on(file)
    recorder.frame(full_frame())
    await recorder.close()
    assert not recorder.status.complete
    assert recorder.status.lost == 1
    assert file.closed
    assert not file.data


async def test_what_cannot_be_written_is_a_gap_not_a_crash() -> None:
    file = MemoryFile()
    recorder = recorder_on(file)
    recorder.profile(make_profile(), 0)
    recorder.frame(replace(full_frame(0, 100), events=(GameEvent(1, "X", 1, data={"bad": object()}),)))
    recorder.frame(full_frame(1, 200))
    recorder.frame(full_frame(1, 200))  # twice
    recorder.frame(full_frame(2, 150))  # back in time
    recorder.frame(full_frame(5, 500))  # some never came
    await recorder.close()
    recording = file.recording()
    assert [f.index for f in recording.frames] == [1, 5]
    assert not recording.complete
    assert recorder.status.frames == 2


async def test_close_drains_and_can_be_called_again() -> None:
    file = MemoryFile()
    recorder = recorder_on(file)
    for index in range(1000):
        recorder.frame(full_frame(index, index))
    await recorder.close()
    size = len(file.data)
    await recorder.close()
    assert recorder.status.complete
    assert len(file.recording().frames) == 1000
    assert len(file.data) == size
    recorder.frame(full_frame(1000, 1000))
    assert recorder.status.lost == 1
    assert not recorder.status.complete


async def test_close_gives_up_after_its_limit() -> None:
    gate = Gate()
    file = MemoryFile(gate)
    recorder = recorder_on(file, close_limit_s=0.01)
    recorder.frame(full_frame())
    assert gate.reached.wait(5)
    recorder.frame(full_frame(1, 200))
    await recorder.close()
    await recorder.close()
    assert not recorder.status.complete
    assert "時限" in (recorder.status.problem or "")
    gate.open()
    recorder._writer._done.wait(5)
    # What was being written is whole; the end is missing, so a reader knows.
    assert not file.recording().complete
    assert file.closed


async def test_nothing_private_reaches_the_file() -> None:
    secrets = [
        "tok-SECRET-1",
        "hunter2",
        "pin-9876",
        "你好嗎這是聊天",
        OWN,
        LEADER,
        "路人甲乙",
        "另一個分身",
        "寵物小名",
    ]
    file = MemoryFile()
    recorder = JsonlRecorder(Path("unused"), info(own_names=("另一個分身",)), create=lambda _: file)
    profile = replace(make_profile(name=f"{OWN}的方案"), sources={"mode": SourceRef(f"profiles/{OWN}.yaml", 1)})
    recorder.profile(profile, 0)
    recorder.command(Command(CommandKind.SELECT_PROFILE, f"{OWN}的方案"), 0)
    frame = full_frame()
    events = (
        GameEvent(1, "ChatReceived", 1, data={"text": secrets[3], "from": "路人甲乙", "extra": [secrets[3]]}),
        GameEvent(2, "Whisper", 1, data={"line": secrets[3]}),
        GameEvent(3, "Debug", 1, data={"authToken": secrets[0], "nested": {"password": secrets[1], "pin_code": 9876}}),
        GameEvent(4, "Debug", 1, data={"note": f"token={secrets[0]} PIN: {secrets[2]} 路人甲乙"}),
        GameEvent(5, "PartyInvite", 1, data={"name": "路人甲乙", "members": ["路人甲乙", OWN]}),
    )
    pet = Unit("80:1", UnitKind.COMPANION, (1, 1), name="寵物小名")
    recorder.frame(replace(frame, events=events, units=(*frame.units, pet)))
    label = f"治癒 {LEADER}"
    intent = replace(full_intent(), label=label, reason="路人甲乙 HP 30%", args={"name": LEADER, "text": secrets[3]})
    recorder.decision(Decision(0, 100, intent, f"{OWN} 看到 {LEADER}"))
    ticket = Ticket("r-1", "t1", intent.kind, TicketState.REJECTED, intent.args, reason=f"{LEADER} 太遠")
    recorder.submitted("r-1", intent, ticket)
    recorder.state(RunState.PAUSED, f"{OWN} 手動接管", 100)
    await recorder.close()

    assert recorder.status.complete, recorder.status.problem
    text = file.data.decode()
    for secret in [*secrets, "9876"]:
        assert secret not in text, secret
    recording = file.recording()
    seen = recording.frames[0]
    submitted = next(r for r in recording.records if isinstance(r, SubmittedRecord))
    # One alias for one person, wherever they turn up; keys and game names stay.
    assert seen.units[1].name == submitted.intent.args["name"]
    assert seen.units[1].name in submitted.intent.label
    assert seen.units[1].key == "60:80"
    assert seen.units[0].name == "波利"
    assert seen.self.map == "prontera"
    # And it is the name the settings look for.
    settings = next(r for r in recording.records if isinstance(r, ProfileRecord)).load().settings
    assert settings.config.party_follow.leader_name == seen.units[1].name


async def test_a_short_player_name_does_not_garble_game_names() -> None:
    file = MemoryFile()
    recorder = recorder_on(file)
    recorder.profile(make_profile(), 0)
    frame = replace(full_frame(), units=(Unit("61:81", UnitKind.PLAYER, (9, 9), name=STRANGER),))
    recorder.frame(frame)
    recorder.decision(Decision(0, 100, full_intent(), "喝白色藥水，旁邊有水"))
    await recorder.close()
    text = file.data.decode()
    assert "喝白色藥水，旁邊有〔玩家" in text


async def test_friends_and_companions_are_not_named_in_the_file() -> None:
    file = MemoryFile()
    recorder = recorder_on(file)
    recorder.profile(make_profile(), 0)
    party = (PartyMember("1", "路過的隊友", map="prt_fild08"), PartyMember("0", "我自己的角色", is_self=True))
    recorder.frame(
        replace(full_frame(), party=party, pet=PetState("小寶貝", 50), homunculus=HelperState("70:1", "大寶貝"))
    )
    await recorder.close()
    text = file.data.decode()
    assert not [name for name in ("路過的隊友", "我自己的角色", "小寶貝", "大寶貝") if name in text]
    frame = next(r.frame for r in file.recording().records if isinstance(r, FrameRecord))
    assert frame.party is not None and frame.party[0].name.startswith("〔玩家") and frame.party[1].name == "〔角色〕"
    assert frame.pet is not None and frame.pet.hunger == 50


async def test_records_come_in_the_order_they_happened() -> None:
    file = MemoryFile()
    await record_run(file, frames=10)
    kinds = [type(r).__name__ for r in file.recording().records]
    assert kinds[:5] == ["ProfileRecord", "CommandRecord", "StateRecord", "FrameRecord", "DecisionRecord"]
    first_use = kinds.index("SubmittedRecord")
    assert kinds[first_use - 2 : first_use] == ["FrameRecord", "DecisionRecord"]
    assert any(isinstance(r, FrameRecord) and r.frame.tickets for r in file.recording().records)


async def test_a_long_run_does_not_fill_the_disk() -> None:
    """One client writes about 185 MB an hour. The game and its server need the rest of the disk more."""
    file, room = MemoryFile(), [LEAST_ROOM]
    recorder = recorder_on(file, room=lambda _: room[0], check_every=1)
    recorder.frame(full_frame(0, 100))
    wait_until(lambda: file.writes == 1)
    room[0] -= 1
    recorder.frame(full_frame(1, 200))
    wait_until(lambda: recorder.status.lost == 1)
    room[0] += 1  # It does not begin again: what comes after a hole of hours helps nobody.
    recorder.frame(full_frame(2, 300))
    await recorder.close()
    assert [f.index for f in file.recording().frames] == [0]
    assert "快滿了" in (recorder.status.problem or "")
