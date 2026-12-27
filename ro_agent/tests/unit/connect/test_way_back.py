"""How the console finds its game again: without an end while the game runs, and in plain words meanwhile."""

from __future__ import annotations

import asyncio
import json
import os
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
