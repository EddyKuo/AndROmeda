"""Names, tables and the map: how much is asked, and what is remembered."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator
from typing import Any

import pytest
from fake_host import FakeHost, monster

from ro_agent.ipc.errors import TIMEOUT, IpcError
from ro_agent.sources.live import LiveLink, connect_live


@pytest.fixture
async def host() -> AsyncIterator[FakeHost]:
    async with FakeHost() as running:
        yield running


@pytest.fixture
async def link(host: FakeHost) -> AsyncIterator[LiveLink]:
    connected = await connect_live(host.info(), reconnect=host.reconnect)
    yield connected
    await connected.close()


# --- names -------------------------------------------------------------------------------------


async def test_names_are_found(host: FakeHost, link: LiveLink) -> None:
    host.names[("monster", "蜂兵")] = {
        "status": "ambiguous",
        # As AgentCatalog::resolve (ro_client/src/game_api/agent_catalog.cpp) answers.
        "candidates": ['"蜂兵 #1004"（HORNET）', '"蜂兵 #1303"（GIANT_HORNET）'],
        "ids": [1004, 1303],
    }
    host.names[("item", "白色")] = {"status": "not_found", "candidates": [{"id": 504, "name": "白色藥水"}]}
    potion, hornet, none = (
        await asyncio.to_thread(link.catalog.resolve, "item", ["白色藥水"])
        + await asyncio.to_thread(link.catalog.resolve, "monster", ["蜂兵"])
        + await asyncio.to_thread(link.catalog.resolve, "item", ["白色"])
    )
    [field] = await asyncio.to_thread(link.catalog.resolve, "map", ["prt_fild08"])
    assert (potion.status, potion.id, potion.name) == ("resolved", 504, "白色藥水")
    assert (hornet.status, hornet.ids) == ("ambiguous", (1004, 1303))
    assert "1303" in hornet.candidates[1]
    assert none.status == "not_found" and "504" in none.candidates[0]
    assert (field.status, field.id, field.name) == ("resolved", None, "prt_fild08")


async def test_a_busy_game_is_asked_for_the_names_again(link: LiveLink, monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: the settings for the next job were not loaded because one question had no answer in time."""
    real, asked = link.queries.resolve, 0

    async def resolve(domain: str, refs: Any) -> Any:
        nonlocal asked
        asked += 1
        if asked < 4:
            raise IpcError(TIMEOUT)
        return await real(domain, refs)

    monkeypatch.setattr(link.queries, "resolve", resolve)
    [potion] = await asyncio.to_thread(link.catalog.resolve, "item", ["白色藥水"])
    assert potion.id == 504 and asked == 4
    asked = -10
    with pytest.raises(IpcError):
        await asyncio.to_thread(link.catalog.resolve, "item", ["白色藥水"])


async def test_many_names_go_in_batches(host: FakeHost, link: LiveLink) -> None:
    found = await asyncio.to_thread(link.catalog.resolve, "item", [504, *range(1, 150)])
    assert len(found) == 150 and found[0].id == 504 and {one.status for one in found[1:]} == {"not_found"}
    assert [len(params["requests"]) for params in host.asked("query.resolve_name")] == [64, 64, 22]


async def test_long_names_go_in_smaller_batches(host: FakeHost) -> None:
    host.limits["requestBytes"] = 4096
    link = await connect_live(host.info())
    names = [f"{'很長的名字' * 10}{number}" for number in range(40)]
    assert len(await asyncio.to_thread(link.catalog.resolve, "item", names)) == 40
    await link.close()
    assert len(host.asked("query.resolve_name")) > 1


async def test_the_catalog_never_blocks_the_loop(link: LiveLink) -> None:
    with pytest.raises(RuntimeError):
        link.catalog.resolve("item", ["白色藥水"])


async def test_another_version_of_the_tables_shows(host: FakeHost, link: LiveLink) -> None:
    assert link.catalog.version == "test-1"
    host.catalog_version = "test-2"
    await asyncio.to_thread(link.catalog.resolve, "item", [504])
    assert link.catalog.version == "test-2"


async def test_rows_are_kept(host: FakeHost, link: LiveLink) -> None:
    first = await link.queries.catalog("item", [504, 9999, 504])
    again = await link.queries.catalog("item", [504])
    assert first == again == {504: host.rows[("item", 504)]}
    assert [params["ids"] for params in host.asked("query.catalog")] == [[504, 9999]]


# --- the map -----------------------------------------------------------------------------------


async def test_the_same_question_is_asked_once(host: FakeHost, link: LiveLink) -> None:
    host.upset("query.path", "slow", sec=0.05)
    answers = await asyncio.gather(*(link.queries.path((1, 1), (4, 4)) for _ in range(5)))
    await link.queries.path((1, 1), (4, 4))
    assert {len(answer.cells or ()) for answer in answers} == {4}
    assert len(host.asked("query.path")) == 1

    host.change_map("prontera")
    await _next_map(link, 5)
    await link.queries.path((1, 1), (4, 4))
    assert [params["mapEpoch"] for params in host.asked("query.path")] == [4, 5]


async def _next_map(link: LiveLink, epoch: int) -> None:
    for _ in range(20):
        frame = await link.source.next_frame()
        if frame is not None and frame.complete and frame.epochs.map == epoch:
            return
    raise AssertionError("the map did not change")


async def test_a_wall_in_between(host: FakeHost, link: LiveLink) -> None:
    host.walls = {(102, 100)}
    host.put("units", "1:1", monster(104, 100))
    host.put("units", "2:1", monster(100, 103))
    host.put("units", "3:1", monster(100, 160))
    host.put("units", "4:1", {**monster(101, 101), "kind": "player"})
    wanted = {"1:1": (False, 999), "2:1": (True, 3), "3:1": (None, None), "4:1": (None, None)}
    seen = {}
    for _ in range(10):
        frame = await link.source.next_frame()
        assert frame is not None
        seen = {unit.key: (unit.in_sight_line, unit.path_cells) for unit in frame.units}
        if seen == wanted:
            break
    assert seen == wanted


async def test_a_frame_does_not_wait_for_a_slow_answer(host: FakeHost, link: LiveLink) -> None:
    host.upset("query.los", "slow", sec=1.0)
    host.put("units", "1:1", monster(104, 100))
    times, seen = [], []
    for _ in range(14):
        before = host.now_ms()
        frame = await link.source.next_frame()
        times.append(host.now_ms() - before)
        assert frame is not None
        seen += [unit.in_sight_line for unit in frame.units]
    assert seen[0] is None and seen[-1] is True
    assert max(times) < 800


async def test_without_the_right_nothing_is_asked(host: FakeHost) -> None:
    host.granted.discard("query.path")
    host.put("units", "1:1", monster(104, 100))
    link = await connect_live(host.info())
    frame = await link.source.next_frame()
    await link.close()
    assert frame is not None and frame.units[0].path_cells is None
    assert not host.asked("query.path") and not host.asked("query.los")


async def test_routes_and_prices(host: FakeHost, link: LiveLink) -> None:
    route = await link.queries.route("prontera", (150, 150), 500)
    assert (route.reachable, route.zeny, route.legs) == (True, 500, 2)
    assert (await link.queries.shop_quote("k", 3, {504: 10}))["total"] == 1000
    host.fail("query.route", "Forbidden", "query.path")
    with pytest.raises(IpcError) as refused:
        await link.queries.route("prontera", (150, 150))
    assert refused.value.code == "Forbidden"


async def test_an_old_look_at_the_map_is_taken_again(
    host: FakeHost, link: LiveLink, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr("ro_agent.ipc.queries.MAP_KEPT_MS", 50)
    assert (await link.queries.path((1, 1), (4, 1))).reachable
    host.walls = {(2, 1)}
    await asyncio.sleep(0.15)
    assert not (await link.queries.path((1, 1), (4, 1))).reachable


async def test_a_crowd_does_not_fill_the_line(host: FakeHost, link: LiveLink) -> None:
    host.upset("query.los", "slow", times=50, sec=0.2)
    host.upset("query.path", "slow", times=50, sec=0.2)
    host.set("units", {f"{number}:1": monster(90 + number, 97) for number in range(20)})
    for _ in range(4):
        await link.source.next_frame()
        assert len(host.asked("query.los")) + len(host.asked("query.path")) <= 30
    client = link.session._client
    assert client is not None and client.pending <= 12
