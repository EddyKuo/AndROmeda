from __future__ import annotations

import asyncio
import io
import json
import os
import subprocess
import sys
from pathlib import Path

import pytest

from ro_agent.connect import (
    ConnectError,
    ConnectRefused,
    Details,
    Instance,
    ReusedFile,
    choose_instance,
    find_instances,
    instances_folder,
    is_alive,
    parse,
    read_file,
    read_stdin,
)

GOOD = {"port": 5123, "token": "tok-SECRET", "pluginId": "ro-agent", "later": [1]}


def raw(**changes: object) -> bytes:
    return json.dumps(GOOD | changes).encode()


def test_reads_one_line_from_the_client() -> None:
    stream = io.BytesIO(raw(clientVersion="1.2") + b"\n" + b"more")
    assert read_stdin(stream) == Details(5123, "tok-SECRET", "1.2")
    assert stream.read() == b"more"
    assert "SECRET" not in repr(parse(raw(), "x"))


@pytest.mark.parametrize(
    "line",
    [
        b"",
        b"\n",
        b"tok-SECRET",
        b'["tok-SECRET"]',
        b'\xff{"token":"tok-SECRET"}',
        raw(port=0),
        raw(port=70000),
        raw(port=True),
        raw(port="5123"),
        raw(token=""),
        raw(token=5),
        b'{"token":"tok-SECRET' + b"x" * 70_000,
    ],
)
def test_a_wrong_line_is_refused_without_quoting_it(line: bytes) -> None:
    with pytest.raises(ConnectError) as error:
        read_stdin(io.BytesIO(line))
    assert "SECRET" not in str(error.value)
    assert error.value.__cause__ is None


def test_a_missing_file_is_told(tmp_path: Path) -> None:
    with pytest.raises(ConnectError, match="讀不到連線檔"):
        read_file(tmp_path / "沒有.json")


def test_the_player_said_no() -> None:
    with pytest.raises(ConnectRefused, match="拒絕"):
        parse(b'{"refused":true}', "x")


async def test_a_file_is_good_for_one_connection_until_it_is_written_anew(tmp_path: Path) -> None:
    path = tmp_path / "連線 檔.json"
    path.write_bytes(raw())
    file = ReusedFile(path)
    assert file.first().token == "tok-SECRET"
    assert await file.next(0.01) is None
    waiting = asyncio.create_task(file.next(5))
    await asyncio.sleep(0.01)
    path.write_bytes(raw(token="second"))
    found = await waiting
    assert found is not None and found.token == "second"


def write(folder: Path, name: str, **data: object) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    (folder / name).write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")


def test_finds_the_clients_that_run(tmp_path: Path) -> None:
    folder = instances_folder({"APPDATA": str(tmp_path)})
    assert folder == tmp_path / "ro-research" / "ro_client" / "runtime" / "instances"
    assert find_instances(folder) == []
    file = str(tmp_path / "a.json")
    write(folder, "1.json", hostPid=1, characterName="風鷹艾迪", job="獵人", level=78, map="prontera", connectFile=file)
    write(folder, "2.json", hostPid=2, characterName=None, connectFile=None, attached=True, instanceTag="二")
    write(folder, "3.json", hostPid=3, connectFile=file)
    write(folder, "4.json", hostPid="4")
    write(folder, "5.json", hostPid=5, connectFile="relative.json")
    (folder / "6.json").write_text("{", encoding="utf-8")
    (folder / "7.tmp").write_text("{}", encoding="utf-8")
    found = find_instances(folder, alive=lambda pid: pid != 3)
    assert [i.pid for i in found] == [1, 2, 5]
    assert [i.free for i in found] == [True, False, False]
    assert found[0].label == "風鷹艾迪　獵人　Lv.78　prontera　PID 1"
    assert found[1].label == "還沒選角色　[二]　PID 2"


A = Instance(1, Path("a"), character="甲", tag="一")
B = Instance(2, Path("b"), character="乙", tag="二")
TAKEN = Instance(3, None, True, character="丙")


def test_chooses_one_client_and_never_guesses() -> None:
    assert choose_instance([A, TAKEN]) is A
    assert choose_instance([A, B], character="乙") is B
    assert choose_instance([A, B], tag="一") is A
    assert choose_instance([A, B], pid=2) is B
    assert choose_instance([A, B], ask=lambda found: found[1]) is B
    for options, said in (
        ({}, "好幾個"),
        ({"ask": lambda found: None}, "好幾個"),
        ({"character": "丁"}, "沒有符合條件"),
    ):
        with pytest.raises(ConnectError, match=said):
            choose_instance([A, B, TAKEN], **options)  # type: ignore[arg-type]
    # The only one that is meant is worth waiting for, though it is taken; of several the player has to say which.
    assert choose_instance([A, TAKEN], character="丙") is TAKEN
    assert choose_instance([TAKEN]) is TAKEN
    with pytest.raises(ConnectError, match="都沒有在等連線"):
        choose_instance([TAKEN, Instance(4, None)])
    with pytest.raises(ConnectError, match="找不到開著的遊戲"):
        choose_instance([])


def test_tells_a_running_program_from_one_that_ended() -> None:
    assert is_alive(os.getpid())
    process = subprocess.Popen([sys.executable, "-c", ""])
    process.wait()
    # We still hold its handle, so the number cannot belong to another program yet.
    assert not is_alive(process.pid)


def test_another_data_folder_moves_everything(tmp_path: Path) -> None:
    folder = instances_folder({"APPDATA": "C:/users", "RO_CLIENT_DATA_DIR": str(tmp_path)})
    assert folder == tmp_path / "runtime" / "instances"
