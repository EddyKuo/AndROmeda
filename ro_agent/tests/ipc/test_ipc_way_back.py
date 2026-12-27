"""The game lets go of us, or is busy for long: the same run finds it again by itself."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator

import pytest
from fake_host import FakeHost
from test_ipc_live import until, whole

from ro_agent.ipc import session
from ro_agent.ipc.client import ConnectInfo
from ro_agent.ipc.session import LinkState
from ro_agent.sources.live import connect_live


@pytest.fixture
async def host() -> AsyncIterator[FakeHost]:
    async with FakeHost() as running:
        yield running


async def test_stopped_in_the_game_it_waits_for_start(host: FakeHost) -> None:
    door: asyncio.Queue[ConnectInfo | None] = asyncio.Queue()
    link = await connect_live(host.info(), reconnect=door.get)
    await until(link, whole)
    host.shutdown()
    await until(link, lambda frame: not frame.connected)
    # As long as it takes: nothing here ends the run.
    for _ in range(5):
        assert await link.source.next_frame() is not None
    assert link.session.state is LinkState.RECONNECTING and link.ended_reason is None

    door.put_nowait(host.info())
    await until(link, whole)
    assert host.accepted == 2

    host.shutdown()
    door.put_nowait(None)  # this time the game is closed
    for _ in range(20):
        if await link.source.next_frame() is None:
            break
    assert link.ended_reason == "遊戲要求外掛結束"
    await link.close()


async def test_many_tries_that_fail_are_no_end(host: FakeHost, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(session, "RECONNECT_WAIT_SEC", (0.0,))
    tries = 0

    async def reconnect() -> ConnectInfo | None:
        nonlocal tries
        tries += 1
        return host.info() if tries > 45 else ConnectInfo(host.port, "used before")

    link = await connect_live(host.info(), reconnect=reconnect)
    await until(link, whole)
    await host.disconnect()
    await until(link, lambda frame: whole(frame) and tries > 45, frames=400)
    await link.close()


async def test_a_closed_game_is_told_in_words(host: FakeHost) -> None:
    async def closed() -> ConnectInfo | None:
        return None

    link = await connect_live(host.info(), reconnect=closed)
    await until(link, whole)
    await host.disconnect()
    for _ in range(20):
        if await link.source.next_frame() is None:
            break
    assert link.ended_reason == "遊戲已經關閉"
    await link.close()


async def test_an_error_of_our_own_in_the_link_is_survived(host: FakeHost, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(session, "RECONNECT_WAIT_SEC", (0.0,))

    async def reconnect() -> ConnectInfo | None:
        return host.info()

    link = await connect_live(host.info(), reconnect=reconnect)
    await until(link, whole)
    real = session.LiveSession._poll
    broken = 0

    async def poll(self: session.LiveSession, wait_ms: int | None = None) -> None:
        nonlocal broken
        broken += 1
        if broken < 3:  # the second time while it begins anew
            raise KeyError("something the mirror did not expect")
        await real(self, wait_ms)

    monkeypatch.setattr(session.LiveSession, "_poll", poll)
    await until(link, lambda frame: whole(frame) and broken > 3, frames=400)
    assert link.ended_reason is None and "KeyError" in (link.session.trouble or "")
    await link.close()
