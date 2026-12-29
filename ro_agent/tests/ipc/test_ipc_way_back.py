"""The game lets go of us, or is busy for long: the same run finds it again by itself."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator

import pytest
from fake_host import FakeHost
from test_ipc_live import until, whole

from ro_agent.ipc import session
from ro_agent.ipc.client import ConnectInfo
from ro_agent.ipc.errors import PROTOCOL, IpcError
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


async def test_after_an_error_of_our_own_nothing_old_is_told_as_new(
    host: FakeHost, monkeypatch: pytest.MonkeyPatch
) -> None:
    """The wait stood behind the new connection: up to a minute with a whole state that nobody kept up to date."""
    link = await connect_live(host.info(), reconnect=host.reconnect)
    await until(link, whole)
    real, bad = session.LiveSession._poll, True

    async def poll(self: session.LiveSession, wait_ms: int | None = None) -> None:
        nonlocal bad
        if bad:
            bad = False
            raise KeyError("something the mirror did not expect")
        await real(self, wait_ms)

    monkeypatch.setattr(session.LiveSession, "_poll", poll)
    await until(link, lambda frame: not whole(frame), frames=400)
    async with asyncio.timeout(10):
        await until(link, whole, frames=4_000)
    host.patch("self", hp=101)
    async with asyncio.timeout(1):
        await until(link, lambda frame: whole(frame) and frame.self.hp == 101, frames=400)
    await link.close()


async def test_a_game_that_breaks_the_protocol_is_not_asked_in_a_circle(
    host: FakeHost, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Each time the copy was whole, and then came something we cannot read: 31 connections in 6 s, and no word why."""
    link = await connect_live(host.info(), reconnect=host.reconnect)
    await until(link, whole)
    real = session.LiveSession._poll

    async def poll(self: session.LiveSession, wait_ms: int | None = None) -> None:
        if wait_ms is None:  # not the one that belongs to the copy
            raise IpcError(PROTOCOL, "遊戲送來的「data.units.7.x」不符合協定")
        await real(self, wait_ms)

    monkeypatch.setattr(session.LiveSession, "_poll", poll)
    before = host.accepted
    await asyncio.sleep(2.0)
    assert host.accepted - before < 5
    assert "data.units.7.x" in (link.session.trouble or "")
    assert link.ended_reason is None
    await link.close()


async def test_a_greeting_that_cannot_be_read_is_told(host: FakeHost, monkeypatch: pytest.MonkeyPatch) -> None:
    """Tried again and again, and the player only saw that there is no link."""
    monkeypatch.setattr(session, "RECONNECT_WAIT_SEC", (0.0,))
    link = await connect_live(host.info(), reconnect=host.reconnect)
    await until(link, whole)
    right, host.map_epoch = host.map_epoch, "secret words"  # type: ignore[assignment]
    await host.disconnect()
    await until(link, lambda _: link.session.trouble is not None, frames=400)
    told = link.session.trouble or ""
    assert "mapEpoch" in told and "secret" not in told
    host.map_epoch = right
    await until(link, whole, frames=400)
    await link.close()
