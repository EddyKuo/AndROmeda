"""A run against a host on a real socket: the first look, following it, and everything that breaks on the way."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator, Callable

import pytest
from fake_host import FakeHost, item, monster

from ro_agent.engine.types import Frame, SourceKind, Unit
from ro_agent.ipc.errors import IpcError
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


async def until(link: LiveLink, seen: Callable[[Frame], bool], *, frames: int = 60) -> list[Frame]:
    """The frames up to and with the first one that ``seen`` accepts."""
    found = []
    for _ in range(frames):
        frame = await link.source.next_frame()
        assert frame is not None, f"the source ended: {link.ended_reason}"
        found.append(frame)
        if seen(frame):
            return found
    raise AssertionError(f"not seen in {frames} frames")


def whole(frame: Frame) -> bool:
    return frame.complete and frame.connected


async def test_first_frame_shows_the_whole_world(host: FakeHost, link: LiveLink) -> None:
    frame = await link.source.next_frame()

    assert frame is not None and whole(frame) and frame.unread == ()
    assert (link.source.kind, frame.index) == (SourceKind.LIVE, 0)
    assert (frame.self.hp, frame.self.cell, frame.self.map) == (1000, (100, 100), "prt_fild08")
    assert [(one.item_id, one.amount) for one in frame.bag] == [(504, 10), (1750, 100)]
    assert frame.skills[0].skill_id == 46
    assert (frame.epochs.session, frame.epochs.map, frame.epochs.generation) == (12, 4, 1)
    assert link.session.hello.host_pid == 4242


async def test_changes_and_events_arrive(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.put("units", "50:81", monster(103, 100))
    host.event("UnitSeen", "50:81")
    host.patch("self", hp=240)

    frames = await until(link, lambda frame: bool(frame.units))

    assert frames[-1].self.hp == 240
    unit: Unit = frames[-1].units[0]
    assert (unit.key, unit.cell, unit.in_sight_line, unit.path_cells) == ("50:81", (103, 100), True, 3)
    assert [event.type for frame in frames for event in frame.events] == ["UnitSeen"]

    host.drop("units", "50:81")
    host.put("bag", "7", item(7, 909, 3))
    last = (await until(link, lambda frame: not frame.units))[-1]
    assert [one.item_id for one in last.bag] == [504, 1750, 909]

    # As the client sends it: equipSlots is where it can be worn, wearSlots where it is.
    host.put("bag", "8", item(8, 2301, category="equipment", equipSlots=16, wearSlots=0, damaged=True))
    shirt = (await until(link, lambda frame: len(frame.bag) == 4))[-1].bag[-1]
    assert (shirt.wear_slots, shirt.equip_slots, shirt.damaged) == (16, 0, True)


async def test_a_wrong_token_is_told(host: FakeHost) -> None:
    info = host.info()
    link = await connect_live(info)
    await link.close()
    with pytest.raises(IpcError) as used:
        await connect_live(info)
    assert used.value.code == "AuthFailed"
    assert info.token not in str(used.value) + repr(info)


async def test_close_twice(host: FakeHost, link: LiveLink) -> None:
    await link.close()
    await link.close()
    assert link.ended_reason == "已關閉連線"
    assert await asyncio.wait_for(link.source.next_frame(), 1) is not None
    assert await link.source.next_frame() is None


# --- the wire going wrong ----------------------------------------------------------------------


async def test_a_long_state_comes_in_one_reply(host: FakeHost) -> None:
    for index in range(1, 700):
        host.world["bag"][str(index)] = item(index, 1000 + index, name="很長的名字" * 4)
    link = await connect_live(host.info())
    frame = await link.source.next_frame()
    await link.close()
    assert frame is not None and len(frame.bag) == 699


async def test_pages_are_put_together(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.page_records = 3
    host.set("bag", {**host.world["bag"], **{str(index): item(index, 1000 + index) for index in range(10, 30)}})
    host.event("BagChanged", itemId=1010, delta=1)

    frames = await until(link, lambda frame: len(frame.bag) > 2)

    assert len(frames[-1].bag) == 22
    assert [event.type for event in frames[-1].events] == ["BagChanged"]
    assert host.asked("api.page")


async def test_pages_that_expire_show_nothing_half(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.page_records, host.expire_pages = 3, 2
    host.set("bag", {str(index): item(index, 1000 + index) for index in range(10, 30)})

    frames = await until(link, lambda frame: len(frame.bag) == 20)

    assert {len(frame.bag) for frame in frames} <= {2, 20}
    assert len(host.asked("api.snapshot")) >= 2


async def test_lost_events_are_told_once(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.lose_events()
    host.patch("self", hp=77)

    frames = await until(link, lambda frame: whole(frame) and frame.self.hp == 77)
    frames += await until(link, whole)

    assert [event.type for frame in frames for event in frame.events] == ["EventsLost"]


async def test_a_change_of_map_brings_its_event_along(host: FakeHost, link: LiveLink) -> None:
    host.put("units", "50:81", monster(103, 100))
    await until(link, lambda frame: bool(frame.units))
    host.event("Death", "50:81", by="self")
    host.change_map("prontera", expected=True)

    frames = await until(link, lambda frame: whole(frame) and frame.epochs.map == 5)

    last = frames[-1]
    assert (last.self.map, last.self.cell, last.units) == ("prontera", (50, 60), ())
    told = [(event.type, event.data.get("expected")) for frame in frames for event in frame.events]
    assert told == [("Death", None), ("MapChanged", True)]
    assert last.events[-1].data["map_epoch"] == 5


async def test_a_right_taken_away_leaves_the_section_unknown(host: FakeHost, link: LiveLink) -> None:
    host.put("party", "1", {"name": "朋友", "online": True})
    first = (await until(link, lambda frame: bool(frame.party)))[-1]
    assert first.party is not None and first.party[0].name == "朋友"

    host.revoke("read.party", "read.bag")
    lost = (await until(link, lambda frame: whole(frame) and frame.party is None))[-1]
    assert lost.epochs.access == first.epochs.access + 1
    assert {"party", "bag", "cart"} <= set(lost.unread) and lost.bag == ()
    assert lost.self.hp == 1000

    host.grant("read.party", "read.bag")
    back = (await until(link, lambda frame: whole(frame) and bool(frame.party)))[-1]
    assert len(back.bag) == 2


async def test_a_host_without_a_section(host: FakeHost) -> None:
    host.capabilities -= {"section:hazards", "section:quests", "query.los"}
    host.put("units", "50:81", monster(103, 100))
    link = await connect_live(host.info())
    frame = (await until(link, lambda frame: whole(frame) and frame.units[0].path_cells is not None))[-1]
    await link.close()
    assert (frame.hazards, frame.quests) == (None, None)
    assert (frame.units[0].in_sight_line, frame.units[0].path_cells) == (None, 3)


async def test_nonsense_in_a_section(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.put("party", "1", {"name": ["not", "a", "name"]})
    odd = (await until(link, lambda frame: frame.party is None))[-1]
    assert whole(odd)

    host.patch("self", hp="many")
    broken = (await until(link, lambda frame: not frame.complete))[-1]
    assert broken.self.hp is None
    assert "self（hp）" in (link.source.problem or "")

    host.patch("self", hp=500)
    assert (await until(link, whole))[-1].self.hp == 500


async def test_unknown_is_never_zero(host: FakeHost, link: LiveLink) -> None:
    host.patch("self", hp=None, zeny=None, x=None, weaponBroken=None, spirits=None)
    host.put("units", "9:1", {"kind": "dragon", "x": 1, "y": 2, "element": "plasma"})
    host.put("units", "9:2", {"kind": "monster", "x": None, "y": 2})
    frame = (await until(link, lambda frame: bool(frame.units)))[-1]
    own = frame.self
    assert (own.hp, own.zeny, own.cell, own.weapon_broken, own.spirits) == (None, None, None, None, None)
    unit = frame.units[0]
    assert len(frame.units) == 1
    assert (unit.kind.value, unit.hp, unit.element, unit.engaged_by_others, unit.statuses) == (
        "other",
        None,
        None,
        None,
        None,
    )


async def test_a_slow_reply_is_waited_for(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.upset("api.poll_tick", "slow", sec=1.0)
    await until(link, lambda frame: not host.trouble["api.poll_tick"])
    host.patch("self", hp=5)
    before = host.now_ms()
    frames = await until(link, lambda frame: frame.self.hp == 5)
    assert host.now_ms() - before >= 400
    # The engine goes on meanwhile and can see how old the state is.
    assert len(frames) > 1 and frames[-2].now_ms - (frames[-2].observed_ms or 0) >= 200


async def test_a_reply_that_comes_twice(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    host.upset("api.poll_tick", "twice", times=5)
    host.event("ExpGained", base=10, job=1)
    host.patch("self", hp=5)
    frames = await until(link, lambda frame: frame.self.hp == 5)
    frames += [frame for _ in range(3) if (frame := await link.source.next_frame()) is not None]
    assert [event.type for frame in frames for event in frame.events] == ["ExpGained"]


# --- the link going and coming back ------------------------------------------------------------


@pytest.mark.parametrize("raw", [b'{"id":', b"not json\n", b"[1]\n", b'{"id":1,"id":2}\n', b"\xff\xfe\n"])
async def test_nonsense_on_the_wire_ends_the_connection(host: FakeHost, link: LiveLink, raw: bytes) -> None:
    await link.source.next_frame()
    host.push(raw)
    if not raw.endswith(b"\n"):
        await host.disconnect()
    frames = await until(link, lambda frame: not frame.connected)
    assert not frames[-1].complete
    back = (await until(link, whole))[-1]
    assert host.accepted == 2 and "EventsLost" in [event.type for event in back.events]


async def test_a_connection_that_broke_comes_back(host: FakeHost, link: LiveLink) -> None:
    before = await link.source.next_frame()
    host.generation += 1
    await host.disconnect()
    host.patch("self", hp=9)
    frames = await until(link, lambda frame: whole(frame) and frame.self.hp == 9)
    assert any(not frame.connected for frame in frames)
    assert before is not None and frames[-1].epochs.generation == before.epochs.generation + 1
    assert [frame.index for frame in frames] == sorted({frame.index for frame in frames})


async def test_a_game_started_anew_counts_its_time_from_zero(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    await host.restart()
    frames = await until(link, lambda frame: whole(frame) and frame.epochs.generation == 2)
    assert [frame.now_ms for frame in frames] == sorted(frame.now_ms for frame in frames)
    assert frames[-1].epochs.session == 1
    host.patch("self", castEndsAtMs=host.now_ms() + 1000, casting=True)
    cast = (await until(link, lambda frame: frame.self.casting is True))[-1]
    assert cast.self.cast_ends_at_ms is not None
    assert 700 <= cast.self.cast_ends_at_ms - cast.now_ms <= 1010


async def test_without_a_new_token_the_run_ends(host: FakeHost) -> None:
    link = await connect_live(host.info())
    assert await link.source.next_frame() is not None
    await host.disconnect()
    frame: Frame | None = None
    for _ in range(20):
        last, frame = frame, await link.source.next_frame()
        if frame is None:
            break
    assert frame is None and last is not None and not last.connected
    assert link.ended_reason == "和遊戲的連線中斷"
    await link.close()


async def test_shutdown_is_a_proper_end_for_the_copy_that_the_game_started(host: FakeHost) -> None:
    link = await connect_live(host.info())
    await link.source.next_frame()
    host.shutdown(1200)
    for _ in range(5):
        if await link.source.next_frame() is None:
            break
    else:
        raise AssertionError("the source goes on")
    assert (link.ended_reason, link.session.grace_ms) == ("遊戲要求外掛結束", 1200)
    await link.close()


async def test_another_version_is_refused(host: FakeHost) -> None:
    host.client_api = {"major": 2, "minor": 0}
    with pytest.raises(IpcError) as refused:
        await connect_live(host.info())
    assert refused.value.code == "VersionMismatch"


async def test_what_the_fight_waits_for_does_not_wait_for_the_next_tick(host: FakeHost, link: LiveLink) -> None:
    await link.source.next_frame()
    link.source.set_pace(5.0)
    host.put("units", "50:81", monster(103, 100))
    host.event("Death", "50:81", by="self")
    async with asyncio.timeout(1.0):
        frames = await until(link, lambda frame: any(event.type == "Death" for event in frame.events))
    assert frames
