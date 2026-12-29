from __future__ import annotations

import asyncio
import json
import os
import sys
import tempfile
import time
from dataclasses import dataclass
from pathlib import Path

import pytest

from ro_agent.connect import ConnectError, ConnectRefused, Details, read_file
from ro_agent.launch import (
    CLIENT,
    LaunchedClient,
    LaunchPlan,
    check_extra,
    check_instance,
    clear_left_behind,
    find_client,
    prepare_prefs,
)

# Stands in for ro_client: says what it was given, writes the way in, and a second one when told to.
FAKE = """
import json, os, sys, time
args = sys.argv[1:]
file = args[args.index("--plugin-ipc-file") + 1]
out = args[args.index("--prefs") + 1] + ".seen"
with open(out, "w", encoding="utf-8") as seen:
    json.dump({"args": args, "env": [k for k in os.environ if "RO_AGENT" in k.upper()]}, seen)
if "fail" in args:
    print("no such map", flush=True)
    sys.exit(4)
def write(data):
    with open(file + ".tmp", "w") as f:
        json.dump(data, f)
    os.replace(file + ".tmp", file)
def wait_for(name):
    while not os.path.exists(out + name):
        time.sleep(0.01)
if "ask" in args:
    wait_for(".answer")
    write({"refused": True})
else:
    write({"port": 5000, "token": "t0"})
    wait_for(".again")
    write({"port": 5001, "token": "t1"})
time.sleep(60)
"""


@pytest.fixture(autouse=True)
def temporary(tmp_path_factory: pytest.TempPathFactory, monkeypatch: pytest.MonkeyPatch) -> Path:
    folder = tmp_path_factory.mktemp("temp")
    monkeypatch.setattr(tempfile, "tempdir", str(folder))
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(folder / "none"))
    return folder


@dataclass(frozen=True, slots=True)
class FakePlan(LaunchPlan):
    def command(self, ipc_file: Path) -> list[str]:
        # slots=True makes the class anew, so super() without arguments does not work.
        return [sys.executable, *LaunchPlan.command(self, ipc_file)]


def plan(folder: Path, *extra: str, allow_active: bool = False) -> FakePlan:
    folder.mkdir(parents=True, exist_ok=True)
    script = folder / "假 client.py"
    script.write_text(FAKE, encoding="utf-8")
    return FakePlan(script, folder / "plugins", "席位 1", folder / "偏好 1.ini", allow_active, extra)


def files_in(folder: Path) -> list[str]:
    return [path.name for path in folder.rglob("*") if path.is_file()]


async def test_starts_a_client_and_gets_each_way_in_once(
    tmp_path: Path, temporary: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("RO_AGENT_PASSWORD", "hunter2")
    monkeypatch.delenv("RO_AGENT_RELEASE", raising=False)  # tests/release: may be set for the whole run
    client = LaunchedClient(plan(tmp_path / "有 空白", "--host", "127.0.0.1", allow_active=True))
    try:
        details = await client.start()
        assert (details.port, details.token) == (5000, "t0")
        assert await client.next_details(0.05) is None
        seen_file = tmp_path / "有 空白" / "偏好 1.ini.seen"
        seen = json.loads(seen_file.read_text(encoding="utf-8"))
        assert seen["env"] == []
        args = seen["args"]
        assert args[args.index("--plugin") + 1] == args[args.index("--plugin-allow-active") + 1] == "ro-agent"
        assert args[args.index("--instance") + 1] == "席位 1"
        assert args[-3:] == ["--online", "--host", "127.0.0.1"]
        seen_file.with_name(seen_file.name + ".again").touch()
        again = await client.next_details(5)
        assert again is not None and again.token == "t1"
        assert client.running
    finally:
        await client.close(end_client=True)
    assert not client.running
    assert list(temporary.iterdir()) == []  # noqa: ASYNC240


async def test_a_game_that_stays_open_keeps_only_its_way_in(tmp_path: Path, temporary: Path) -> None:
    client = LaunchedClient(plan(tmp_path))
    try:
        await client.start()
        await client.close()
        assert client.running
        # The log goes although the game still writes into it; what is left the game removes at its end.
        assert files_in(temporary) == ["connect.json"]
    finally:
        await client.close(end_client=True)
    assert list(temporary.iterdir()) == []  # noqa: ASYNC240


async def test_a_game_that_is_just_closing_leaves_nothing(tmp_path: Path, temporary: Path) -> None:
    client = LaunchedClient(plan(tmp_path))
    await client.start()
    assert client._process is not None
    # The player closed the game: we are told first, and it ends a moment later.
    asyncio.get_running_loop().call_later(0.3, client._process.kill)
    await client.close()
    assert list(temporary.iterdir()) == []  # noqa: ASYNC240


def test_what_a_run_ended_by_force_left_behind(temporary: Path) -> None:
    def left(name: str, age_h: float) -> Path:
        folder = temporary / name
        folder.mkdir()
        (folder / "client.log").touch()
        for path in (folder / "client.log", folder):
            os.utime(path, (time.time() - age_h * 3600,) * 2)
        return folder

    old, new, used, other = left("ro-agent-a", 30), left("ro-agent-b", 2), left("ro-agent-c", 30), left("else-d", 30)
    clear_left_behind(temporary, live=[used / "connect.json", None])
    assert not old.exists()
    assert new.exists() and used.exists() and other.exists()


async def test_waits_for_the_player_and_takes_a_no(tmp_path: Path) -> None:
    client = LaunchedClient(plan(tmp_path, "ask"))
    try:
        starting = asyncio.create_task(client.start())
        done, _ = await asyncio.wait({starting}, timeout=0.5)
        assert not done
        (tmp_path / "偏好 1.ini.seen.answer").touch()
        with pytest.raises(ConnectRefused):
            await starting
        # The player may still want to play by hand.
        await client.close()
        assert client.running
    finally:
        await client.close(end_client=True)


async def test_a_client_that_ends_is_told_with_what_it_said(tmp_path: Path) -> None:
    client = LaunchedClient(plan(tmp_path, "fail"))
    with pytest.raises(ConnectError, match=r"代碼 4）[\s\S]*no such map"):
        await client.start()
    await client.close()


async def test_a_program_that_cannot_start_is_told(tmp_path: Path) -> None:
    client = LaunchedClient(LaunchPlan(tmp_path / "沒有.exe", tmp_path, "a", None))
    with pytest.raises(ConnectError, match="無法啟動遊戲"):
        await client.start()
    await client.close()


def test_the_client_decides_about_sending_unless_the_player_said_so(tmp_path: Path) -> None:
    command = LaunchPlan(tmp_path, tmp_path, "a", None, extra=("--online",)).command(tmp_path)
    assert "--plugin-allow-active" not in command
    assert "--no-prefs" in command and "--prefs" not in command
    assert command.count("--online") == 1


@pytest.mark.parametrize(
    "word",
    [
        "--password",
        "--user=me",
        "--pincode",
        "--new-pincode=0012",
        "--pincode-console",
        "--pincode-ui-test",
        "--login-script",
        "--prefs",
        "--plugin",
        "--plugin-allow-active",
        "--on-disconnect",
        "--instance",
    ],
)
def test_what_may_not_be_passed_on(word: str) -> None:
    with pytest.raises(ConnectError):
        check_extra(["--host", "127.0.0.1", word, "hunter2"])


def test_the_value_of_a_refused_word_is_not_told() -> None:
    with pytest.raises(ConnectError) as error:
        check_extra(["--password=hunter2"])
    assert "hunter2" not in str(error.value)


@pytest.mark.parametrize("name", ["", "../a", "a/b", "a\\b", "C:", ".hidden", "a.", "x" * 41, "弓" * 22])
def test_a_window_name_is_a_plain_folder_name(name: str) -> None:
    with pytest.raises(ConnectError):
        check_instance(name)
    assert check_instance("弓手 1-a_b") == "弓手 1-a_b"


def test_the_players_preferences_are_copied_once_and_never_changed(tmp_path: Path) -> None:
    own = tmp_path / "preferences.ini"
    own.write_text("Audio.BGM.play=true\n", encoding="utf-8")
    prefs = prepare_prefs(tmp_path, "席位")
    assert prefs.read_text(encoding="utf-8") == "Audio.BGM.play=true\n"
    prefs.write_text("Audio.BGM.play=false\n", encoding="utf-8")
    assert prepare_prefs(tmp_path, "席位") == prefs
    assert prefs.read_text(encoding="utf-8") == "Audio.BGM.play=false\n"
    assert own.read_text(encoding="utf-8") == "Audio.BGM.play=true\n"
    # The client makes a file of its own when the player has none.
    assert not prepare_prefs(tmp_path / "新", "席位").exists()


def test_finds_the_client_it_is_installed_in(tmp_path: Path) -> None:
    program = tmp_path / "plugins" / "ro-agent"
    with pytest.raises(ConnectError, match="--client"):
        find_client(None, program)
    (tmp_path / CLIENT).touch()
    assert find_client(None, program) == tmp_path / CLIENT
    assert find_client(tmp_path, program) == find_client(tmp_path / CLIENT, program) == (tmp_path / CLIENT).resolve()
    with pytest.raises(ConnectError, match="找不到遊戲程式"):
        find_client(tmp_path / "x.exe", program)


async def test_a_file_that_cannot_be_read_for_a_moment(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """Windows refuses to open a file while it is being put in place, or looked at by a virus scanner."""
    client = LaunchedClient(plan(tmp_path))
    failures = [3]

    def read(path: Path) -> Details:
        if failures[0]:
            failures[0] -= 1
            raise ConnectError("讀不到連線檔")
        return read_file(path)

    monkeypatch.setattr("ro_agent.connect.read_file", read)
    try:
        assert (await client.start()).token == "t0"
        failures[0] = 10_000
        (tmp_path / "偏好 1.ini.seen.again").touch()
        monkeypatch.setattr("ro_agent.connect.UNREADABLE_SEC", 0.3)
        with pytest.raises(ConnectError):
            await client.next_details(5)
    finally:
        await client.close(end_client=True)
