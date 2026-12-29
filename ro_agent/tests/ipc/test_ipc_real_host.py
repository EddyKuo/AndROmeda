"""The same link against the C++ host itself: ro_plugin_test_host, the plugin host over a made-up game.

Only with RO_PLUGIN_TEST_HOST set to that program; it needs the client's build. It speaks to nobody but us.
"""

from __future__ import annotations

import asyncio
import json
import os
from collections.abc import AsyncIterator, Callable
from pathlib import Path
from typing import Any

import pytest
from engine_fakes import RED, ListRecorder, command, profile

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.profile import LoadedProfile
from ro_agent.connect import TokenFile, WayBack
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import CommandKind, Grant
from ro_agent.engine.reasons import code_of
from ro_agent.engine.types import (
    ActionKind,
    Frame,
    Intent,
    MakeList,
    Mode,
    Priority,
    RefineMaterial,
    RunState,
    ShopCost,
    Ticket,
    TicketState,
)
from ro_agent.ipc.client import ConnectInfo
from ro_agent.ipc.errors import IpcError
from ro_agent.ipc.panel import ClientPanel
from ro_agent.sources.live import LiveLink, connect_live

PROGRAM = os.environ.get("RO_PLUGIN_TEST_HOST", "")
pytestmark = pytest.mark.skipif(not PROGRAM, reason="RO_PLUGIN_TEST_HOST is not set")

KNIFE, HYDRA, STONE, ORIDECON, PHRACON = 1201, 4035, 756, 984, 1010

SETTINGS: dict[str, Any] = {
    "recovery_items": [{"item": "紅色藥水", "hp_below": "50%"}],
    "lock_map": {"attack_mode": "active", "respect_other_parties": False},
    "loot": {"mode": "none"},
}


class RealHost:
    def __init__(self, folder: Path) -> None:
        self.file = folder / "connect.json"
        self.lines: list[dict[str, Any]] = []
        self.used: set[str] = set()
        self._process: asyncio.subprocess.Process | None = None
        self._reading: asyncio.Task[None] | None = None

    async def start(self, *options: str) -> None:
        self._process = await asyncio.create_subprocess_exec(
            PROGRAM,
            str(self.file),
            "--seconds",
            "40",
            *options,
            stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE,
            stderr=asyncio.subprocess.DEVNULL,
        )
        self._reading = asyncio.create_task(self._read())

    async def _read(self) -> None:
        assert self._process is not None and self._process.stdout is not None
        async for line in self._process.stdout:
            self.lines.append(json.loads(line))

    @property
    def running(self) -> bool:
        return self._process is not None and self._process.returncode is None

    def tell(self, line: str) -> None:
        assert self._process is not None and self._process.stdin is not None
        self._process.stdin.write(line.encode() + b"\n")

    def started(self, kind: str) -> list[dict[str, Any]]:
        return [line for line in self.lines if line.get("started") == kind and not line.get("refused")]

    async def info(self) -> ConnectInfo:
        """Each token is good once; the file gets a new one after each connection."""
        async with asyncio.timeout(10):
            while True:
                try:
                    told = json.loads(self.file.read_text(encoding="utf-8"))
                    if told["token"] not in self.used:
                        self.used.add(told["token"])
                        return ConnectInfo(told["port"], told["token"])
                except (OSError, ValueError):
                    pass
                await asyncio.sleep(0.02)

    async def reconnect(self) -> ConnectInfo | None:
        return await self.info()

    async def close(self) -> None:
        if self._process is not None and self._process.returncode is None:
            self.tell("quit")
            try:
                await asyncio.wait_for(self._process.wait(), 5)
            except TimeoutError:
                self._process.kill()
                await self._process.wait()
        if self._reading is not None:
            await self._reading


@pytest.fixture
async def host(tmp_path: Path) -> AsyncIterator[RealHost]:
    running = RealHost(tmp_path)
    yield running
    await running.close()


class Run:
    def __init__(self, link: LiveLink, settings: LoadedProfile | None = None) -> None:
        self.link, self.records = link, ListRecorder()
        self.controller = Controller(
            source=link.source,
            sink=link.sink,
            planner=RulePlanner(),
            profile=settings or profile(SETTINGS),
            run_id="real",
            recorder=self.records,
            mode=Mode.ACTIVE,
        )

    async def start(self) -> None:
        await self.controller.start()
        await self.controller.step()

    async def until(self, seen: Callable[[], object], seconds: float = 8) -> None:
        async with asyncio.timeout(seconds + 5):
            until = asyncio.get_running_loop().time() + seconds
            while asyncio.get_running_loop().time() < until:
                if seen():
                    return
                assert await self.controller.step(), self.link.ended_reason
        view = self.controller.view()
        raise AssertionError(f"{view.run_state} {view.state_reason} {view.log[-8:]}")

    @property
    def state(self) -> RunState:
        return self.controller.view().run_state

    @property
    def frame(self) -> Frame:
        frame: Frame = [entry[1] for entry in self.records.seen if entry[0] == "frame"][-1]
        return frame

    async def running(self) -> None:
        self.controller.post(command(CommandKind.START))
        await self.until(lambda: self.state is RunState.RUNNING)


async def test_a_whole_run(host: RealHost) -> None:
    await host.start()
    link = await connect_live(await host.info(), reconnect=host.reconnect)
    run = Run(link)
    await run.start()
    panel = ClientPanel(link.session, run.controller.post, run.controller.view)
    await panel.start()

    # The player is asked first.
    run.controller.post(command(CommandKind.START))
    await run.until(lambda: any(line.get("awaiting") for line in host.lines))
    assert run.state is RunState.READY and run.controller.view().lease == "等待授權"
    host.tell("confirm")
    await run.until(lambda: run.state is RunState.RUNNING)
    assert link.source.problem is None and run.frame.complete
    assert {unit.class_id for unit in run.frame.units} >= {1002, 83}

    # It fights, and the blows and kills come back as events.
    await run.until(lambda: host.started("attack"))
    kills = [(ActionKind.ATTACK, TicketState.CONFIRMED)]
    await run.until(lambda: kills[0] in _recent(run))
    await run.until(lambda: run.controller.view().stats.kills >= 1)

    # It drinks, once for each time.
    host.tell("hurt 200")
    await run.until(lambda: (ActionKind.USE_ITEM, TicketState.CONFIRMED) in _recent(run))
    assert host.started("use_item")[0]["args"]["itemId"] == RED

    # The player's own hand.
    host.tell("takeover")
    await run.until(lambda: run.state is RunState.PAUSED)
    assert "手動" in run.controller.view().state_reason or "控制權" in run.controller.view().state_reason
    await run.running()

    # Another map that nobody asked for.
    before = run.frame.epochs.map
    host.tell("map")
    await run.until(lambda: run.state is RunState.PAUSED)
    assert run.frame.epochs.map > before and run.frame.self.map == "geffen"

    await panel.close()
    await run.controller.shutdown()
    assert link.source.problem is None


async def test_stopped_and_started_in_the_game_the_same_run_plays_on(host: RealHost) -> None:
    await host.start("--allow-active")
    await host.info()
    file = TokenFile(host.file)
    way = WayBack(file.next, lambda: host.running)

    async def again() -> ConnectInfo | None:
        details = await way.next()
        return None if details is None else ConnectInfo(details.port, details.token)

    first = await file.next()
    assert first is not None
    link = await connect_live(ConnectInfo(first.port, first.token), reconnect=again)
    run = Run(link)
    await run.start()
    await run.running()
    # More often than the three times in ten minutes after which a program of the game's own is given up.
    for _ in range(4):
        before = run.frame.epochs.generation
        host.tell("stop")
        await run.until(lambda: not run.controller.view().connected)
        await asyncio.sleep(0.5)
        assert await run.controller.step() and link.ended_reason is None
        host.tell("start")
        await run.until(lambda before=before: run.frame.connected and run.frame.epochs.generation > before)
        await run.running()
        assert link.session.control.epoch is not None
    await run.controller.shutdown()


async def test_a_potion_nobody_answers_for(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await connect_live(await host.info(), reconnect=host.reconnect)
    run = Run(link)
    await run.start()
    host.tell("hurt 239")
    await run.until(lambda: run.frame.self.hp == 1)
    host.tell("silent")
    await asyncio.sleep(0.05)
    await run.running()
    await run.until(lambda: host.started("use_item"))
    sent = asyncio.get_running_loop().time()
    await run.until(lambda: asyncio.get_running_loop().time() - sent > 2)
    # Still open there and here: not another one, whatever the hit points say.
    assert len(host.started("use_item")) == 1
    assert [ticket.kind for ticket in run.controller.view().open_tickets] == [ActionKind.USE_ITEM]
    await run.controller.shutdown()


async def test_a_new_connection_finds_what_is_open(host: RealHost) -> None:
    await host.start("--allow-active")
    first = await connect_live(await host.info())
    run = Run(first)
    await run.start()
    host.tell("hurt 239")
    host.tell("silent")
    await run.until(lambda: run.frame.self.hp == 1)
    await run.running()
    await run.until(lambda: run.controller.view().open_tickets)
    await run.controller.shutdown()

    second = await connect_live(await host.info())
    frame = await second.source.next_frame()
    assert frame is not None
    [ticket] = frame.tickets
    assert (ticket.kind, ticket.args["item_id"], ticket.open) == (ActionKind.USE_ITEM, RED, True)
    await second.close()


async def test_an_order_outlives_the_program_that_gave_it(host: RealHost) -> None:
    await host.start("--allow-active")
    first = await _in_control(host)
    opened = await _submit(first, "one", ActionKind.SHOP_OPEN, {"shop_key": "900:0", "mode": "buy"})
    assert opened.open or opened.state is TicketState.CONFIRMED, opened
    shop = None
    async with asyncio.timeout(5):
        while shop is None or not shop.open:
            frame = await first.source.next_frame()
            assert frame is not None
            shop = frame.shop
    order: dict[str, Any] = {"shop_key": shop.shop_key, "revision": shop.revision, "max_total": 100}
    order["items"] = [{"item_id": RED, "amount": 5, "unit_price": 10}]
    host.tell("silent")
    await asyncio.sleep(0.1)
    bought = await _submit(first, "two", ActionKind.SHOP_BUY, order)
    assert bought.open, bought
    async with asyncio.timeout(5):
        while not host.started("shop_buy"):  # noqa: ASYNC110
            await asyncio.sleep(0.01)
    # Killed: nothing is given back, nothing is said.
    assert first.session._client is not None
    first.session._client._writer.transport.abort()

    second = await connect_live(await host.info())
    [ticket] = [each for each in second.session.ledger.entries.values() if each.ticket.kind is ActionKind.SHOP_BUY]
    assert ticket.ticket.operation_id == "two" and ticket.ticket.open
    # And if we forgot, the host would not: no control before it is known what became of the order.
    for _ in range(12):
        answer = second.sink.ask(profile(SETTINGS))
        await second.source.next_frame()
    assert answer.grant is Grant.WAITING and "還沒對帳" in answer.reason
    again = await _submit(second, "three", ActionKind.SHOP_BUY, order)
    assert (again.state, code_of(again.reason)) == (TicketState.REJECTED, "LeaseLost")
    assert len(host.started("shop_buy")) == 1
    await second.close()
    await first.close()


async def _done(link: LiveLink, ticket: Ticket) -> Ticket:
    async with asyncio.timeout(5):
        while ticket.open:
            frame = await link.source.next_frame()
            assert frame is not None
            ticket = next((each for each in frame.tickets if each.operation_id == ticket.operation_id), ticket)
    return ticket


async def test_arrows_out_of_the_list(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await _in_control(host)
    none = await _done(link, await _submit(link, "none", ActionKind.MAKE, {"item": 990}))
    assert (none.state, code_of(none.reason)) == (TicketState.REJECTED, "NotReady")
    host.tell("craft")
    frame = await link.source.next_frame()
    async with asyncio.timeout(5):
        while frame is None or frame.make_list is None:
            frame = await link.source.next_frame()
    assert frame.make_list == MakeList("arrow", (990,)) and frame.blocking_window == "make_list"
    made = await _done(link, await _submit(link, "made", ActionKind.MAKE, {"item": 990}))
    assert made.state is TicketState.CONFIRMED
    async with asyncio.timeout(5):
        while frame is None or frame.make_list is not None or not any(i.item_id == 1752 for i in frame.bag):
            frame = await link.source.next_frame()
    assert {i.item_id: i.amount for i in frame.bag if i.item_id in (990, 1752)} == {990: 1, 1752: 600}
    host.tell("craft")
    async with asyncio.timeout(5):
        while frame is None or frame.make_list is None:
            frame = await link.source.next_frame()
    closed = await _done(link, await _submit(link, "closed", ActionKind.MAKE_CANCEL, {}))
    assert closed.state is TicketState.DISPATCHED
    async with asyncio.timeout(5):
        while frame is None or frame.make_list is not None:
            frame = await link.source.next_frame()
    await link.close()


async def _seen(link: LiveLink, wanted: Callable[[Frame], object]) -> Frame:
    async with asyncio.timeout(5):
        while (frame := await link.source.next_frame()) is None or not wanted(frame):
            pass
    return frame


def _in_bag(frame: Frame, item_id: int) -> int:
    return sum(item.amount for item in frame.bag if item.item_id == item_id)


def _this(frame: Frame, item_id: int) -> dict[str, Any]:
    item = next(item for item in frame.bag if item.item_id == item_id)
    return {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint}


async def test_a_smith_and_a_card(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await _in_control(host)
    frame = await _seen(link, lambda frame: frame.refine is not None)
    assert frame.refine is not None and not frame.refine.open
    host.tell("smith")
    frame = await _seen(link, lambda frame: frame.blocking_window == "refine" and _in_bag(frame, KNIFE))
    assert frame.refine is not None and frame.refine.open and frame.refine.index is None

    put = await _done(link, await _submit(link, "put", ActionKind.REFINE_PUT, _this(frame, KNIFE)))
    assert put.state is TicketState.CONFIRMED
    frame = await _seen(link, lambda frame: frame.refine and frame.refine.materials)
    assert frame.refine is not None and frame.refine.item_id == KNIFE
    assert frame.refine.materials == (RefineMaterial(ORIDECON, 2000, 60, "Oridecon"),)

    money = frame.self.zeny
    assert money is not None
    dear = _this(frame, KNIFE) | {"material": ORIDECON, "max_total": 1999}
    refused = await _done(link, await _submit(link, "dear", ActionKind.REFINE_DO, dear))
    assert (refused.state, code_of(refused.reason)) == (TicketState.REJECTED, "BudgetExceeded")
    order = _this(frame, KNIFE) | {"material": ORIDECON, "max_total": 2000}
    tried = await _done(link, await _submit(link, "try", ActionKind.REFINE_DO, order))
    assert tried.state is TicketState.CONFIRMED
    assert tried.result == {"result": "success", "refine": 5, "spent": 2000}
    frame = await _seen(link, lambda frame: any(item.refine == 5 for item in frame.bag))
    assert frame.self.zeny == money - 2000 and _in_bag(frame, ORIDECON) == 2

    # The thing as it was: an order for that one is not carried out on what it has become.
    late = await _done(link, await _submit(link, "late", ActionKind.REFINE_DO, order))
    assert (late.state, code_of(late.reason)) == (TicketState.REJECTED, "StaleFingerprint")
    assert len(host.started("refine_do")) == 1

    card = next(item for item in frame.bag if item.item_id == HYDRA)
    insert = _this(frame, KNIFE) | {"card_index": card.index, "card_item_id": HYDRA}
    assert (
        await _done(link, await _submit(link, "card", ActionKind.CARD_INSERT, insert))
    ).state is TicketState.CONFIRMED
    frame = await _seen(link, lambda frame: not _in_bag(frame, HYDRA))
    assert [item.cards for item in frame.bag if item.item_id == KNIFE] == [(HYDRA,)]

    host.tell("break")
    await asyncio.sleep(0.1)
    order = _this(frame, KNIFE) | {"material": ORIDECON, "max_total": 2000}
    broken = await _done(link, await _submit(link, "break", ActionKind.REFINE_DO, order))
    assert broken.state is TicketState.CONFIRMED
    assert broken.result == {"result": "broken", "refine": None, "spent": 2000}
    frame = await _seen(link, lambda frame: not _in_bag(frame, KNIFE))
    assert frame.refine is not None and frame.refine.open and frame.refine.index is None
    closed = await _done(link, await _submit(link, "closed", ActionKind.REFINE_CLOSE, {}))
    assert closed.state is TicketState.DISPATCHED
    await _seen(link, lambda frame: frame.refine is not None and not frame.refine.open)
    await link.close()


async def test_a_try_whose_answer_is_lost_is_not_made_again(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await _in_control(host)
    host.tell("smith")
    frame = await _seen(link, lambda frame: _in_bag(frame, KNIFE))
    await _done(link, await _submit(link, "put", ActionKind.REFINE_PUT, _this(frame, KNIFE)))
    host.tell("unheard")
    order = _this(frame, KNIFE) | {"material": ORIDECON, "max_total": 2000}
    money = frame.self.zeny
    lost = await _submit(link, "lost", ActionKind.REFINE_DO, order)
    frame = await _seen(link, lambda frame: any(item.refine == 5 for item in frame.bag))
    again = await _submit(link, "again", ActionKind.REFINE_DO, order | _this(frame, KNIFE))
    assert (again.state, code_of(again.reason)) == (TicketState.REJECTED, "PendingReconciliation")
    async with asyncio.timeout(20):
        while lost.state not in (TicketState.CONFIRMED, TicketState.REJECTED):
            seen = await link.source.next_frame()
            assert seen is not None
            lost = next((each for each in seen.tickets if each.operation_id == "lost"), lost)
    # Money and Oridecon tell that the smith tried. How it ended is not known from that: the bag shows it.
    assert (lost.state, code_of(lost.reason), lost.result) == (TicketState.CONFIRMED, "Reconciled", {})
    assert len(host.started("refine_do")) == 1
    assert money is not None and seen.self.zeny == money - 2000 and _in_bag(seen, ORIDECON) == 2
    await link.close()


async def test_a_barter_shop(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await _in_control(host)
    host.tell("trader")
    frame = await _seen(link, lambda frame: frame.shop.open and _in_bag(frame, STONE))
    shop = frame.shop
    assert shop.mode == "barter" and frame.blocking_window == "shop"
    assert (shop.rows[0].row, shop.rows[0].item_id, shop.rows[0].cost) == (
        0,
        ORIDECON,
        (ShopCost(STONE, 5, "Rough Oridecon", 0),),
    )
    money = frame.self.zeny
    assert money is not None

    def order(*rows: tuple[int, int, int], most: int = 0) -> dict[str, Any]:
        wanted = [{"row": row, "item_id": item, "amount": amount} for row, item, amount in rows]
        return {"shop_key": shop.shop_key, "revision": shop.revision, "rows": wanted, "max_total": most}

    many = await _done(link, await _submit(link, "many", ActionKind.BARTER_BUY, order((0, ORIDECON, 3))))
    assert (many.state, code_of(many.reason)) == (TicketState.REJECTED, "MissingItem")
    both = order((0, ORIDECON, 2), (3, PHRACON, 1), most=200)
    bought = await _done(link, await _submit(link, "both", ActionKind.BARTER_BUY, both))
    assert bought.state is TicketState.CONFIRMED and bought.result == {"spent": 200}
    frame = await _seen(link, lambda frame: not frame.shop.open)
    assert [_in_bag(frame, each) for each in (STONE, ORIDECON, PHRACON)] == [2, 2, 1]
    assert frame.self.zeny == money - 200
    await link.close()


async def _in_control(host: RealHost) -> LiveLink:
    link = await connect_live(await host.info())
    async with asyncio.timeout(5):
        while (answer := link.sink.ask(profile(SETTINGS))).grant is Grant.WAITING:
            await link.source.next_frame()
    assert answer.grant is Grant.HELD, answer
    frame = await link.source.next_frame()
    # The host tells what the player's limits still allow together with the control.
    assert frame is not None and frame.pay_left is not None and frame.pay_once is not None
    assert frame.pay_once <= frame.pay_left
    return link


async def _submit(link: LiveLink, operation_id: str, kind: ActionKind, args: dict[str, Any]) -> Ticket:
    frame = await link.source.next_frame()
    assert frame is not None
    return await link.sink.submit(operation_id, Intent(kind, args, Priority.RECOVERY, "測試", "測試", frame.epochs))


async def test_rights_that_change(host: RealHost) -> None:
    await host.start("--deny", "read.skills")
    link = await connect_live(await host.info())
    run = Run(link)
    await run.start()
    assert "skills" in run.frame.unread and run.frame.bag
    host.tell("revoke read.bag")
    await run.until(lambda: "bag" in run.frame.unread and run.frame.complete)
    host.tell("grant read.skills")
    await run.until(lambda: "skills" not in run.frame.unread and run.frame.complete)
    assert {skill.skill_id for skill in run.frame.skills} == {1, 5}
    await run.controller.shutdown()


async def test_questions_and_the_end(host: RealHost) -> None:
    await host.start()
    info = await host.info()
    link = await connect_live(info)
    assert (await link.queries.path((100, 100), (103, 100))).reachable
    assert (await link.queries.line_of_sight((100, 100), (103, 100))).clear
    assert set(await link.queries.catalog("item", [501, 9999])) == {501}
    with pytest.raises(IpcError) as used:
        await connect_live(info)
    assert used.value.code in ("AuthFailed", "ConnectFailed", "LinkLost")
    host.tell("quit")
    async with asyncio.timeout(5):
        while await link.source.next_frame() is not None:
            pass
    assert link.ended_reason in ("遊戲要求外掛結束", "和遊戲的連線中斷")
    await link.close()


async def test_the_login_screens(host: RealHost) -> None:
    await host.start("--login")
    link = await connect_live(await host.info())
    frame = await link.source.next_frame()
    assert frame is not None and frame.login is not None
    assert (frame.scene, frame.login.stage) == ("login", "login")
    await link.call("session.login", {"user": "somebody", "password": "something"})
    async with asyncio.timeout(5):
        while frame is None or frame.login is None or not frame.login.slots:
            frame = await link.source.next_frame()
        assert frame.login.slots[0].name == "Eva"
        await link.call("char.select", {"slot": 0})
        while frame is None or frame.scene != "map" or not frame.complete or frame.self.hp is None:
            frame = await link.source.next_frame()
    assert frame.self.hp == 240 and not any("something" in str(line) for line in host.lines)
    await link.close()


def _recent(run: Run) -> list[tuple[ActionKind, TicketState]]:
    return [(ticket.kind, ticket.state) for ticket in run.controller.view().recent_tickets]


def in_party(leader: str, members: list[str]) -> LoadedProfile:
    return profile(SETTINGS | {"party": {"name": "小隊", "leader": leader, "members": members, "start": 1}})


async def test_the_leader_makes_the_party_and_asks_the_others(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await connect_live(await host.info())
    run = Run(link, in_party("Eva", ["Mate", "小美"]))
    await run.start()
    await run.running()
    await run.until(lambda: (ActionKind.PARTY_CREATE, TicketState.CONFIRMED) in _recent(run))
    await run.until(lambda: (ActionKind.PARTY_INVITE, TicketState.CONFIRMED) in _recent(run))
    await run.until(lambda: run.frame.party_info is not None and run.frame.party_info.exp == "even")
    assert run.frame.party_info is not None and run.frame.party_info.name == "小隊"
    assert run.frame.party is not None and "Mate" in {m.name for m in run.frame.party}
    await run.until(lambda: (ActionKind.PARTY_INVITE, TicketState.REJECTED) in _recent(run))
    assert run.state is RunState.RUNNING
    await run.controller.shutdown()


async def test_who_is_asked_joins_that_party_and_no_other(host: RealHost) -> None:
    await host.start("--allow-active")
    link = await connect_live(await host.info())
    run = Run(link, in_party("Mate", ["Eva"]))
    await run.start()
    await run.running()
    host.tell("asked 別人的隊")
    await run.until(lambda: host.started("party_answer"))
    assert host.started("party_answer")[0]["args"] == {"party": "別人的隊", "accept": False}
    await run.until(lambda: (ActionKind.PARTY_ANSWER, TicketState.CONFIRMED) in _recent(run))
    host.tell("asked 小隊")
    await run.until(lambda: len(host.started("party_answer")) > 1, seconds=12)
    assert host.started("party_answer")[1]["args"] == {"party": "小隊", "accept": True}
    await run.until(lambda: run.frame.party_info is not None and run.frame.party_info.name == "小隊")
    await run.controller.shutdown()
