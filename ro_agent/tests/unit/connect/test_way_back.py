"""How the console finds its game again: without an end while the game runs, and in plain words meanwhile."""

from __future__ import annotations

import asyncio
import json
import os
import subprocess
import sys
import time
from pathlib import Path

import pytest

from ro_agent import connect
from ro_agent.connect import ConnectError, Details, Instance, WayBack, find_instances, wait_until_free, why_not_in

PID = os.getpid()


@pytest.fixture(autouse=True)
def windows(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Path:
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(tmp_path))
    monkeypatch.setattr(connect, "LOOK_AGAIN_SEC", 0.02)
    monkeypatch.setattr(connect, "SETTLE_SEC", 0.0)
    folder = connect.instances_folder()
    folder.mkdir(parents=True)
    return folder


def window(folder: Path, **about: object) -> Instance:
    (folder / f"{PID}.json").write_text(
        json.dumps({"hostPid": PID, "characterName": "小艾", **about}), encoding="utf-8"
    )
    return find_instances(folder)[0]


async def soon(what: object, seconds: float = 5) -> None:
    async with asyncio.timeout(seconds):
        while not what():  # type: ignore[operator]  # noqa: ASYNC110
            await asyncio.sleep(0.01)


async def test_a_game_that_is_long_busy_is_waited_for() -> None:
    looks = 0

    async def look(seconds: float) -> Details | None:
        nonlocal looks
        looks += 1
        await asyncio.sleep(0)
        if looks % 3 == 0:
            raise ConnectError("讀不到連線檔")
        return Details(1, "new") if looks > 100 else None

    assert await WayBack(look, lambda: True).next() == Details(1, "new")


async def test_only_a_closed_game_ends_it() -> None:
    runs = [True, True, False]

    async def look(seconds: float) -> Details | None:
        return None

    assert await WayBack(look, lambda: runs.pop(0)).next() is None
    # Nobody to wait for.
    assert await WayBack(look).next() is None


async def test_says_what_it_waits_for(windows: Path) -> None:
    async def look(seconds: float) -> Details | None:
        await asyncio.sleep(0.01)
        return None

    window(windows)
    way = WayBack(look, pid=PID)
    waiting = asyncio.create_task(way.next())
    await soon(lambda: "按「開始」" in way.waiting)
    window(windows, attached=True)
    await soon(lambda: "另一個 ro-agent" in way.waiting)
    window(windows, ownPlugins=["ro-agent"])
    await soon(lambda: "遊戲自己開的" in way.waiting and "F1" in way.waiting)
    way.ask()
    assert json.loads((windows / f"{PID}.attach").read_text(encoding="utf-8")) == {"plugin": "ro-agent"}
    waiting.cancel()


class Clock:
    """Stands in for the module time: each look at it takes ``step`` seconds."""

    def __init__(self, step: float) -> None:
        self.at, self.step = 0.0, step

    def monotonic(self) -> float:
        self.at += self.step
        return self.at


async def nothing(seconds: float) -> Details | None:
    await asyncio.sleep(0)
    return None


async def test_a_long_wait_says_how_long(windows: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """A game that hung for hours looked like one that loads a map."""
    monkeypatch.setattr(connect, "time", Clock(step=20))
    # It looks at every window of the computer from a thread, which gets hardly a turn beside the loop below.
    monkeypatch.setattr(connect, "is_hung", lambda pid: False)
    window(windows, attached=True)
    way = WayBack(nothing, pid=PID)
    waiting = asyncio.create_task(way.next())
    seen: list[str] = []
    async with asyncio.timeout(60):
        while "2 小時" not in way.waiting:
            await asyncio.sleep(0)
            if way.waiting not in seen:
                seen.append(way.waiting)
    # Each text is a row in the log.
    told = [text.partition("已經等了 ")[2] for text in seen if "已經等了" in text]
    assert told == ["5 分鐘）", "10 分鐘）", "20 分鐘）", "30 分鐘）", "1 小時）", "2 小時）"]
    # This one waits for the player, who knows.
    window(windows, attached=False, ownPlugins=["ro-agent"], connectFile=None)
    await soon(lambda: "F1" in way.waiting)
    assert "小時" not in way.waiting
    waiting.cancel()


@pytest.mark.parametrize("ours", [True, False])
async def test_a_game_that_hangs_is_ended_only_when_it_is_ours(
    windows: Path, monkeypatch: pytest.MonkeyPatch, ours: bool
) -> None:
    clock = Clock(step=0.5)
    monkeypatch.setattr(connect, "time", clock)
    monkeypatch.setattr(connect, "is_hung", lambda pid: pid == PID)
    window(windows, attached=True)
    way, ended = WayBack(nothing, pid=PID), []
    way.may_end, way.end = lambda: ours, lambda: ended.append(clock.at)
    waiting = asyncio.create_task(way.next())
    await soon(lambda: "沒有回應" in way.waiting)
    assert ("重新啟動" in way.waiting, "自己關掉" in way.waiting) == (ours, not ours)
    if ours:
        assert await asyncio.wait_for(waiting, 10) is None
        assert len(ended) == 1 and 600 <= ended[0] < 700
        return
    await soon(lambda: clock.at > 1500, 10)
    assert not ended and not waiting.done()
    waiting.cancel()


async def test_a_game_that_answers_again_is_kept(windows: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """Now and then a map takes long; and a computer that slept makes one look seem to last for hours."""
    clock, looks = Clock(step=0.5), 0
    monkeypatch.setattr(connect, "time", clock)

    def hung(pid: int) -> bool:
        nonlocal looks
        looks += 1
        if looks == 50:
            clock.at += 7200
        return looks % 100 != 0

    monkeypatch.setattr(connect, "is_hung", hung)
    window(windows, attached=True)
    way, ended = WayBack(nothing, pid=PID), []
    way.may_end, way.end = lambda: True, lambda: ended.append(True)
    waiting = asyncio.create_task(way.next())
    await soon(lambda: looks > 800, 20)
    assert not ended
    waiting.cancel()


@pytest.mark.skipif(os.name != "nt", reason="Windows tells it")
def test_windows_tells_which_window_hangs() -> None:
    code = """
import ctypes, time
user = ctypes.WinDLL("user32")
user.CreateWindowExW.restype = ctypes.c_void_p
user.CreateWindowExW(0, "STATIC", "x", 0, 0, 0, 9, 9, None, None, None, None)
print("ready", flush=True)
time.sleep(60)
"""
    # Not the python.exe of the virtual environment: that one only starts the real one.
    python = getattr(sys, "_base_executable", sys.executable)
    child = subprocess.Popen([python, "-c", code], stdout=subprocess.PIPE, creationflags=0x08000000)
    try:
        assert child.stdout is not None and child.stdout.readline()
        assert not connect.is_hung(child.pid)
        end = time.monotonic() + 20
        while not connect.is_hung(child.pid):
            assert time.monotonic() < end
            time.sleep(0.2)
        assert not connect.is_hung(os.getpid())
    finally:
        child.kill()
        child.communicate()


def test_another_plugin_of_the_game_is_not_our_copy(windows: Path) -> None:
    assert not window(windows, ownPlugins=["other"]).own_copy
    assert not window(windows, ownPlugins="ro-agent").own_copy
    assert "停止" in why_not_in(window(windows, ownPlugins=["other"]))


async def test_the_copy_in_the_game_makes_room(windows: Path, tmp_path: Path) -> None:
    said: list[str] = []
    work = asyncio.create_task(wait_until_free(window(windows, ownPlugins=["ro-agent"]), said.append))
    request = windows / f"{PID}.attach"
    await soon(request.exists)
    # The game takes the request, sends its copy away and opens the door.
    request.unlink()
    window(windows, connectFile=str(tmp_path / "x"))
    assert (await asyncio.wait_for(work, 5)).free
    assert len(said) == 1 and "讓位" in said[0]


async def test_another_console_is_waited_for_and_not_pushed_out(windows: Path, tmp_path: Path) -> None:
    said: list[str] = []
    work = asyncio.create_task(wait_until_free(window(windows, attached=True), said.append))
    await asyncio.sleep(0.2)
    assert not work.done() and len(said) == 1 and "正在等" in said[0]
    assert not (windows / f"{PID}.attach").exists()
    window(windows, connectFile=str(tmp_path / "x"))
    assert (await asyncio.wait_for(work, 5)).free


async def test_a_file_that_cannot_be_read_for_a_moment_is_no_closed_window(windows: Path, tmp_path: Path) -> None:
    work = asyncio.create_task(wait_until_free(window(windows, attached=True), lambda _: None))
    for _ in range(5):
        (windows / f"{PID}.json").write_bytes(b"")
        await asyncio.sleep(0.05)
        window(windows, attached=True)
        await asyncio.sleep(0.05)
    assert not work.done()
    window(windows, connectFile=str(tmp_path / "x"))
    assert (await asyncio.wait_for(work, 5)).free


async def test_a_window_that_is_closed_meanwhile_is_told(windows: Path) -> None:
    work = asyncio.create_task(wait_until_free(window(windows, attached=True), lambda _: None))
    (windows / f"{PID}.json").unlink()
    with pytest.raises(ConnectError, match="已經關掉"):
        await asyncio.wait_for(work, 5)
