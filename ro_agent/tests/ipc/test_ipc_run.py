"""The controller on a live link: asking for control, losing it, and what becomes of operations nobody answers for."""

from __future__ import annotations

import asyncio
from collections.abc import AsyncIterator, Callable, Iterable
from dataclasses import replace
from typing import Any

import pytest
from engine_fakes import ListRecorder, command, profile
from fake_host import FakeHost, Operation

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind, Grant, LeaseAnswer, PlanContext
from ro_agent.engine.types import ActionKind, Decision, Epochs, Intent, Mode, Priority, RunState, Ticket, TicketState
from ro_agent.sources.live import LiveLink, connect_live
from ro_agent.sources.mock_town import demo_profile

POTION = {"item_id": 504, "index": 2, "fingerprint": "504-2", "amount": 1}


def drink(epochs: Epochs) -> Intent:
    return Intent(ActionKind.USE_ITEM, dict(POTION), Priority.RECOVERY, "白色藥水 × 1", "HP 40% ≤ 50%", epochs)


def walk(x: int, epochs: Epochs) -> Intent:
    return Intent(ActionKind.MOVE_TO, {"x": x, "y": 100}, Priority.MOVE, "走動", "測試", epochs)


class Wants:
    """Wants what it is told to, once for each time it is told."""

    def __init__(self) -> None:
        self.next: list[Callable[[Epochs], Intent]] = []
        self.resets: list[str] = []
        self.steady: Callable[[Epochs], Intent] | None = None

    def plan(self, context: PlanContext) -> Decision:
        make = self.next.pop(0) if self.next else self.steady
        intent = None if make is None else make(context.frame.epochs)
        return Decision(context.frame.index, context.frame.now_ms, intent, "測試")

    def see(self, tickets: Iterable[Ticket], now_ms: int) -> None: ...

    def reset(self, reason: str) -> None:
        self.resets.append(reason)


class Run:
    def __init__(self, host: FakeHost, link: LiveLink, settings: LoadedProfile) -> None:
        self.host, self.link, self.wants, self.records = host, link, Wants(), ListRecorder()
        self.loads: dict[str, LoadedProfile] = {}
        self.controller = Controller(
            source=link.source,
            sink=link.sink,
            planner=self.wants,
            profile=settings,
            run_id="run",
            recorder=self.records,
            loader=self,
            mode=Mode.ACTIVE,
        )

    def load(self, name: str | None) -> LoadedProfile:
        return self.loads[name or "測試"]

    def names(self) -> tuple[str, ...]:
        return tuple(self.loads)

    def press(self, kind: CommandKind, arg: str | None = None) -> None:
        self.controller.post(command(kind, arg))

    async def until(self, seen: Callable[[], Any], steps: int = 80) -> None:
        for _ in range(steps):
            if seen():
                return
            await asyncio.wait_for(self.controller.step(), 5)
        view = self.controller.view()
        raise AssertionError(f"not in {steps} steps: {view.run_state} {view.state_reason} {view.log[-6:]}")

    @property
    def state(self) -> RunState:
        return self.controller.view().run_state

    async def running(self) -> None:
        self.press(CommandKind.START)
        await self.until(lambda: self.state is RunState.RUNNING)

    def recorded(self) -> list[Any]:
        return [entry[1] for entry in self.records.seen if entry[0] == "command"]

    def final(self) -> list[tuple[ActionKind, TicketState]]:
        return [(ticket.kind, ticket.state) for ticket in self.controller.view().recent_tickets]


@pytest.fixture
async def host() -> AsyncIterator[FakeHost]:
    async with FakeHost(allow_active=True) as running:
        running.on_submit = lambda operation: "Confirmed"
        yield running


@pytest.fixture
async def run(host: FakeHost) -> AsyncIterator[Run]:
    link = await connect_live(host.info(), reconnect=host.reconnect)
    made = Run(host, link, profile())
    await made.controller.start()
    yield made
    await made.controller.shutdown()
    assert max(host.carried_out.values(), default=1) == 1


# --- control -----------------------------------------------------------------------------------


async def test_start_takes_control_and_pause_gives_it_back(host: FakeHost, run: Run) -> None:
    await run.running()
    assert host.lease_held and run.controller.view().lease == "持有"

    run.press(CommandKind.PAUSE)
    await run.until(lambda: run.state is RunState.PAUSED)
    assert not host.lease_held and run.controller.view().lease == "無"

    await run.running()
    await run.until(lambda: run.controller.view().frame_index > 12)
    # Our own coming and going is never a takeover.
    assert run.state is RunState.RUNNING and host.lease_held
    assert run.recorded() == [CommandKind.START, CommandKind.PAUSE, CommandKind.START]


async def test_nothing_runs_before_the_player_agrees(host: FakeHost, run: Run) -> None:
    host.allow_active = False
    run.wants.steady = drink
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player is not None)
    for _ in range(3):
        await run.controller.step()
    view = run.controller.view()
    assert (view.run_state, view.lease) == (RunState.READY, "等待授權")
    assert run.recorded() == [] and not host.operations

    host.answer(True)
    await run.until(lambda: run.state is RunState.RUNNING)
    assert run.recorded() == [CommandKind.START]


async def test_the_player_says_no(host: FakeHost, run: Run) -> None:
    host.allow_active = False
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player is not None)
    host.answer(False)
    await run.until(lambda: "不能開始" in run.controller.view().state_reason)
    assert "沒有同意" in run.controller.view().state_reason
    assert run.state is RunState.READY and run.recorded() == [] and host.mode == "observe"


async def test_starting_again_asks_again(host: FakeHost, run: Run) -> None:
    """The player closed the game's window with the question in it."""
    host.allow_active = False
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player is not None)
    first = host.waiting_for_player
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player not in (None, first))
    assert run.state is RunState.READY and run.recorded() == [] and not host.lease_held

    host.answer(True)
    await run.until(lambda: run.state is RunState.RUNNING)
    assert run.recorded() == [CommandKind.START]


async def test_dying_before_the_player_agrees(host: FakeHost, run: Run) -> None:
    host.allow_active = False
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player is not None)
    host.patch("self", alive=False, hp=0)
    host.answer(True)
    await run.until(lambda: "不能開始" in run.controller.view().state_reason)
    view = run.controller.view()
    assert "角色已倒下" in view.state_reason and view.run_state is RunState.READY
    # Control nobody uses is given back: otherwise what the player does next counts as taking it from us.
    assert not host.lease_held and view.lease == "無"
    host.takeover()

    host.patch("self", alive=True, hp=500)
    await run.until(lambda: (frame := run.controller._store.frame) is not None and frame.self.alive is True)
    run.press(CommandKind.START)
    await run.until(lambda: run.state is RunState.RUNNING)
    assert host.lease_held and run.controller.view().state_reason == "開始"


async def test_start_with_a_dead_character_says_why(host: FakeHost, run: Run) -> None:
    host.patch("self", alive=False, hp=0)
    await run.until(lambda: (frame := run.controller._store.frame) is not None and frame.self.alive is False)
    run.press(CommandKind.START)
    await run.controller.step()
    assert run.controller.view().state_reason == "不能開始：角色已倒下，復活後才能開始"


async def test_stopping_takes_the_question_back(host: FakeHost, run: Run) -> None:
    host.allow_active = False
    run.press(CommandKind.START)
    await run.until(lambda: host.waiting_for_player is not None)
    run.press(CommandKind.STOP)
    await run.until(lambda: host.waiting_for_player is None)
    for _ in range(3):
        await run.controller.step()
    assert run.state is not RunState.RUNNING and not host.lease_held and host.mode == "observe"


async def test_missing_rights_are_named(host: FakeHost, run: Run) -> None:
    host.revoke("act.move", "control.acquire")
    await run.until(lambda: (frame := run.controller.view()).epochs.access == 2 and frame.connected)
    run.press(CommandKind.START)
    await run.until(lambda: "不能開始" in run.controller.view().state_reason)
    assert "Forbidden" in run.controller.view().state_reason or "權限" in run.controller.view().state_reason
    assert not host.lease_held


async def test_a_function_that_is_not_permitted_is_off_and_the_rest_runs(host: FakeHost, run: Run) -> None:
    """The game leaves what costs something unticked the first time: that kept every plan from starting."""
    town = {"enabled": True, "auto_sell_whitelist": True, "auto_repair": True}
    run.loads["測試"] = replace(demo_profile(town_service=town, loot={"mode": "after_kill"}), name="測試")
    run.press(CommandKind.RELOAD)
    await run.until(lambda: "第 1 版" in str(run.controller.view().log))
    host.revoke("act.shop.sell", "act.pickup")
    await run.until(lambda: (frame := run.controller.view()).epochs.access == 2 and frame.connected)
    await run.running()
    config = run.controller._profile.settings.config
    assert not config.town_service.auto_sell_whitelist and config.loot.mode == "none"
    assert config.town_service.auto_repair, "that one is permitted"
    told = str(run.controller.view().log)
    assert "遊戲沒有准許「賣東西給 NPC」，所以不賣東西" in told and "遊戲沒有准許「撿物品」，所以不撿東西" in told
    # Permitted and loaded again.
    host.grant("act.shop.sell", "act.pickup")
    await run.until(lambda: run.controller.view().epochs.access == 3)
    run.press(CommandKind.RELOAD)
    await run.until(lambda: run.controller._profile.settings.config.town_service.auto_sell_whitelist)
    assert run.controller._profile.settings.config.loot.mode == "after_kill"


async def test_the_player_moves(host: FakeHost, run: Run) -> None:
    await run.running()
    run.wants.steady = drink
    host.on_submit = lambda operation: "hold"
    await run.until(lambda: host.operations)
    host.takeover("move")
    sent = len(host.operations)
    await run.until(lambda: run.state is RunState.PAUSED)
    for _ in range(4):
        await run.controller.step()
    assert "玩家手動操作（移動）" in run.controller.view().state_reason
    assert len(host.operations) == sent and not host.lease_held


async def test_moving_while_we_only_look_is_no_takeover(host: FakeHost, run: Run) -> None:
    await run.controller.step()
    host.takeover("move")
    for _ in range(3):
        await run.controller.step()
    await run.running()


@pytest.mark.parametrize(
    ("reason", "text"), [("emergency", "緊急停止"), ("revoked", "RO Agent 面板"), ("expired", "控制權逾時")]
)
async def test_control_that_is_taken_away(host: FakeHost, run: Run, reason: str, text: str) -> None:
    await run.running()
    host._drop_lease(host._holder, reason)
    await run.until(lambda: run.state is RunState.PAUSED)
    assert text in run.controller.view().state_reason


async def test_control_lost_before_the_first_frame_is_missed_too(host: FakeHost, run: Run) -> None:
    """The run would go on, and every order be refused for good."""
    control = run.link.session.control
    ask = control.ask

    def and_lose(profile: LoadedProfile) -> LeaseAnswer:
        answer = ask(profile)
        if answer.grant is Grant.HELD:
            control.lose("控制權逾時")
        return answer

    control.ask = and_lose  # type: ignore[method-assign]
    await run.running()
    control.ask = ask  # type: ignore[method-assign]
    await run.until(lambda: run.state is RunState.PAUSED)


async def test_an_engine_that_hangs_loses_control(host: FakeHost, run: Run, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr("ro_agent.ipc.session.ENGINE_SEC", 0.2)
    host.limits["leaseMs"] = 400
    await run.running()
    await asyncio.sleep(0.8)
    assert not host.lease_held
    run.wants.steady = drink
    await run.until(lambda: run.state is RunState.PAUSED)
    assert not host.operations


async def test_control_is_kept_through_a_slow_reply(host: FakeHost, run: Run) -> None:
    # Longer than the lease of 1000 ms, which must be renewed meanwhile.
    await run.running()
    host.upset("api.poll_tick", "slow", sec=1.6)
    until = host.now_ms() + 2000
    await run.until(lambda: host.now_ms() > until)
    assert run.state is RunState.RUNNING and host.lease_held


async def test_observe_tells_the_host(host: FakeHost, run: Run) -> None:
    await run.running()
    run.press(CommandKind.SET_MODE, "observe")
    await run.until(lambda: host.mode == "observe")
    assert not host.lease_held and run.controller.view().mode is Mode.OBSERVE
    run.press(CommandKind.SET_MODE, "active")
    await run.until(lambda: host.lease_held)
    await run.until(lambda: run.controller.view().mode is Mode.ACTIVE)
    assert run.recorded() == [CommandKind.START, CommandKind.SET_MODE, CommandKind.SET_MODE]


async def test_new_settings_are_told_to_the_host_first(host: FakeHost, run: Run) -> None:
    await run.running()
    run.loads["測試"] = profile({"loot": {"mode": "none"}})
    before = host.profile_epoch
    run.press(CommandKind.RELOAD)
    await run.until(lambda: any(entry[0] == "profile" and entry[2] > 0 for entry in run.records.seen[1:]))
    assert host.profile_epoch == before + 1
    run.wants.next = [drink]
    await run.until(lambda: host.operations)
    assert next(iter(host.operations.values())).params["profileEpoch"] == host.profile_epoch
    assert run.state is RunState.RUNNING


@pytest.mark.parametrize("waits", ["for the answer", "for the player"])
async def test_settings_given_up_after_the_host_had_them(host: FakeHost, run: Run, waits: str) -> None:
    """Another request came that failed. The run goes on with the old settings, and the host counts with it."""
    await run.running()
    if waits == "for the player":
        host.on_submit = lambda operation: "Unknown"
        run.wants.next = [drink]
        await run.until(lambda: run.controller.view().open_tickets)
        await run.until(lambda: run.controller.view().open_tickets[0].state is TicketState.UNKNOWN)
    else:
        host.upset("profile.commit", "slow", sec=0.4)
    run.loads["乙"] = profile({"mode": "active", "loot": {"mode": "none"}}, name="乙")
    told = len(host.asked("profile.commit"))
    run.press(CommandKind.SELECT_PROFILE, "乙")
    await run.until(lambda: len(host.asked("profile.commit")) > told)
    run.press(CommandKind.SELECT_PROFILE, "丙")
    await run.until(lambda: run.controller.view().config_errors)
    for operation_id in host.operations:
        host.settle(operation_id, "Rejected", "NoEffect")
    await run.until(lambda: not run.controller.view().open_tickets)
    host.on_submit = lambda operation: "Confirmed"
    await run.until(lambda: run.controller.view().epochs.profile == host.profile_epoch > 2)
    for _ in range(8):
        await run.controller.step()
    assert "方案「測試」" in host.asked("profile.commit")[-1]["summary"]
    run.wants.next = [drink]
    await run.until(lambda: run.final() and run.final()[-1][1] is TicketState.CONFIRMED)
    last = list(host.operations.values())[-1]
    assert last.params["profileEpoch"] == host.profile_epoch and run.state is RunState.RUNNING
    assert run.controller.view().profile_name == "測試" and CommandKind.SELECT_PROFILE in run.recorded()
    assert [entry[1] for entry in run.records.seen if entry[0] == "profile"] == ["測試"]


# --- operations --------------------------------------------------------------------------------


async def test_an_intent_becomes_an_operation(host: FakeHost, run: Run) -> None:
    await run.running()
    run.wants.next = [drink]
    await run.until(lambda: run.final())
    [operation] = host.operations.values()
    assert operation.summary["args"] == {"itemId": 504, "index": 2, "fingerprint": "504-2", "amount": 1}
    assert operation.params["controlEpoch"] == host.control_epoch
    assert operation.params["reason"] == "白色藥水 × 1：HP 40% ≤ 50%"
    assert run.final() == [(ActionKind.USE_ITEM, TicketState.CONFIRMED)]


async def test_an_order_that_nobody_looked_at_in_time_is_given_longer(host: FakeHost, run: Run) -> None:
    host.on_submit = lambda operation: "Queued"
    await run.running()
    run.wants.next = [drink]
    await run.until(lambda: host.operations)
    [first] = host.operations
    await run.until(lambda: run.controller.view().open_tickets)
    host.settle(first, "Cancelled", "Timeout")
    await run.until(lambda: run.final())
    run.wants.next = [drink]
    await run.until(lambda: len(host.operations) == 2)
    assert [operation.params["ttlMs"] for operation in host.operations.values()] == [500, 1000]


async def test_the_end_of_an_operation_comes_with_a_poll(host: FakeHost, run: Run) -> None:
    host.on_submit = lambda operation: "Sent"
    await run.running()
    run.wants.next = [drink]
    await run.until(lambda: host.operations)
    [operation_id] = host.operations
    await run.until(lambda: run.controller.view().open_tickets)
    host.settle(operation_id, "Rejected", "ServerRefused: 冷卻中")
    await run.until(lambda: run.final())
    assert run.final() == [(ActionKind.USE_ITEM, TicketState.REJECTED)]
    assert any("伺服器" in line.text for line in run.controller.view().log)


async def test_the_end_heard_while_the_answer_is_waited_for(
    host: FakeHost, run: Run, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr("ro_agent.sources.live_sink.SUBMIT_SEC", 0.3)
    await run.running()
    host.upset("action.submit", "silent")
    host.upset("action.lookup", "silent", times=9)
    run.wants.next.append(drink)
    await run.until(run.final)
    assert run.final() == [(ActionKind.USE_ITEM, TicketState.CONFIRMED)]
    assert run.state is RunState.RUNNING


async def test_an_answer_older_than_the_end_opens_nothing_again(host: FakeHost, run: Run) -> None:
    host.on_submit = lambda operation: "Sent"
    await run.running()
    ledger = run.link.session.ledger
    host.upset("action.submit", "slow", sec=0.5)

    async def end_it() -> None:
        # As soon as a poll has told that it was sent.
        while not any(entry.known for entry in ledger.entries.values()):  # noqa: ASYNC110
            await asyncio.sleep(0.01)
        host.settle(next(iter(host.operations)), "Confirmed")

    ending = asyncio.create_task(end_it())
    run.wants.next = [drink]
    await run.until(run.final)
    await ending
    for _ in range(4):
        await run.controller.step()
    assert run.final() == [(ActionKind.USE_ITEM, TicketState.CONFIRMED)]
    assert not ledger.entries and not host.asked("action.lookup") and len(host.asked("action.submit")) == 1


@pytest.mark.parametrize("trouble", ["cut_after", "cut_before", "silent"])
async def test_an_answer_that_never_came(
    host: FakeHost, run: Run, trouble: str, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr("ro_agent.sources.live_sink.SUBMIT_SEC", 0.3)
    monkeypatch.setattr("ro_agent.ipc.ledger.SURE_MS", 100)
    await run.running()
    host.upset("action.submit", trouble)
    run.wants.next = [drink]

    await run.until(lambda: run.final())

    [(kind, state)] = run.final()
    assert kind is ActionKind.USE_ITEM
    assert state is (TicketState.CANCELLED if trouble == "cut_before" else TicketState.CONFIRMED)
    assert len(host.asked("action.submit")) == 1
    # Over a link that holds, a poll has told the end while the answer was waited for.
    assert trouble == "silent" or host.asked("action.lookup")


async def test_an_open_operation_survives_the_connection(host: FakeHost, run: Run) -> None:
    host.holds_settings = False
    host.on_submit = lambda operation: "Sent"
    await run.running()
    run.wants.steady = drink
    await run.until(lambda: run.controller.view().open_tickets)
    host.generation += 1
    await host.disconnect()
    await run.until(lambda: run.state is RunState.PAUSED)
    await run.until(lambda: host.accepted == 2 and run.controller.view().connected)
    await run.running()
    for _ in range(4):
        await run.controller.step()
    # The lock is still held: no second potion.
    assert len(host.operations) == 1 and len(run.controller.view().open_tickets) == 1

    host.settle(next(iter(host.operations)), "Confirmed")
    await run.until(lambda: len(host.operations) == 2)


LINE = {"item_id": 504, "amount": 10, "unit_price": 1200}


def buy(epochs: Epochs) -> Intent:
    args: dict[str, Any] = {"shop_key": "9:1", "revision": 3, "items": [LINE]}
    args["max_total"] = 12000
    return Intent(ActionKind.SHOP_BUY, args, Priority.RECOVERY, "購買白色藥水 × 10", "剩 5 瓶", epochs)


async def killed_while_buying(host: FakeHost, state: str) -> None:
    """A first agent, gone without a word right after its order went out."""
    host.on_submit = lambda operation: state
    link = await connect_live(host.info())
    first = Run(host, link, profile())
    await first.controller.start()
    await first.running()
    first.wants.steady = buy
    await first.until(lambda: first.controller.view().open_tickets)
    host.generation += 1
    await host.disconnect()
    await link.close()
    host.on_submit = lambda operation: "Confirmed"


@pytest.mark.parametrize("state", ["Sent", "Unknown"])
@pytest.mark.parametrize("at_login", [False, True])
async def test_a_new_process_does_not_buy_again(host: FakeHost, state: str, at_login: bool) -> None:
    # Our own lock has to hold even where the game would let us start.
    host.holds_settings = False
    await killed_while_buying(host, state)
    if at_login:
        host.leave()
    link = await connect_live(host.info())
    assert at_login == (host.asked("action.pending") != [] and not link.session.ledger.entries)
    run = Run(host, link, profile())
    run.wants.steady = buy
    await run.controller.start()
    if at_login:
        await run.until(lambda: run.records.seen)
        host.enter("測試者")
        await run.until(lambda: run.controller.view().open_tickets)
    await run.running()
    for _ in range(8):
        await run.controller.step()
    assert len(host.operations) == 1 and len(host.asked("action.submit")) == 1
    [ticket] = run.controller.view().open_tickets
    assert (ticket.kind, ticket.state.value) == (ActionKind.SHOP_BUY, state)

    # Once somebody knows how it ended, buying goes on.
    host.settle(ticket.operation_id, "Rejected", "NoEffect")
    await run.until(lambda: len(host.operations) == 2)
    await run.controller.shutdown()


async def test_starting_waits_for_an_order_that_is_not_settled(host: FakeHost) -> None:
    await killed_while_buying(host, "Unknown")
    link = await connect_live(host.info())
    run = Run(host, link, profile())
    run.wants.steady = buy
    await run.controller.start()
    run.press(CommandKind.START)
    for _ in range(8):
        await run.controller.step()
    view = run.controller.view()
    assert view.run_state is RunState.READY and "還沒對帳" in view.state_reason
    assert len(host.asked("action.submit")) == 1
    host.settle(next(iter(host.operations)), "Rejected", "NoEffect")
    await run.until(lambda: run.state is RunState.RUNNING)
    await run.controller.shutdown()


async def test_no_frame_of_a_character_before_its_open_operations(host: FakeHost) -> None:
    await killed_while_buying(host, "Unknown")
    host.leave()
    link = await connect_live(host.info())
    assert await link.source.next_frame() is not None
    host.enter("測試者")
    for _ in range(20):
        frame = await link.source.next_frame()
        assert frame is not None
        if frame.complete and frame.scene == "map":
            break
    assert [ticket.kind for ticket in frame.tickets] == [ActionKind.SHOP_BUY]
    await link.close()


async def test_changing_characters_settles_nothing(host: FakeHost, run: Run, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr("ro_agent.ipc.ledger.SILENCE_MS", 50)
    host.on_submit = lambda operation: "Unknown"
    await run.running()
    run.wants.steady = buy
    await run.until(lambda: run.controller.view().open_tickets)

    host.leave()
    asked = len(host.asked("action.lookup"))
    await run.until(lambda: len(host.asked("action.lookup")) > asked + 2)
    host.enter("另一個人")
    await run.until(lambda: run.records.seen[-1][0] == "frame" and run.records.seen[-1][1].scene == "map")
    # It is not theirs, and keeps them from nothing.
    assert run.controller.view().open_tickets == ()

    host.leave()
    host.enter("測試者")
    await run.until(lambda: run.controller.view().open_tickets)
    assert [ticket.state for ticket in run.controller.view().open_tickets] == [TicketState.UNKNOWN]
    host.settle(next(iter(host.operations)), "Confirmed", "Reconciled")
    await run.until(lambda: run.final() == [(ActionKind.SHOP_BUY, TicketState.CONFIRMED)])
    assert len(host.asked("action.submit")) == 1


async def test_a_game_started_anew_leaves_the_potion_unknown(host: FakeHost, run: Run) -> None:
    host.on_submit = lambda operation: "Sent"
    await run.running()
    run.wants.steady = drink
    await run.until(lambda: run.controller.view().open_tickets)
    await host.restart()
    await run.until(lambda: host.accepted == 2 and run.controller.view().connected)
    [ticket] = run.controller.view().open_tickets
    assert ticket.state is TicketState.UNKNOWN
    await run.running()
    for _ in range(4):
        await run.controller.step()
    assert host.operations == {}


@pytest.mark.parametrize("expected", [True, False])
async def test_a_slow_change_of_map(host: FakeHost, run: Run, expected: bool) -> None:
    await run.running()
    host.upset("action.pending", "slow", sec=0.6)
    host.change_map("prontera", expected=expected)
    await run.until(lambda: run.records.seen[-1][0] != "frame" or not run.records.seen[-1][1].complete)
    await run.until(lambda: [e[1] for e in run.records.seen if e[0] == "frame"][-1].self.map == "prontera")
    frames = [entry[1] for entry in run.records.seen if entry[0] == "frame"]
    assert any(not frame.complete for frame in frames), "the new copy was to be late"
    # While we wait for it the old map is all we know, and our own journey is not taken for a surprise.
    assert {frame.epochs.map for frame in frames if not frame.complete} == {4}
    assert run.state is (RunState.RUNNING if expected else RunState.PAUSED)


async def test_what_was_sent_under_an_old_generation_stays_there(host: FakeHost, run: Run) -> None:
    await run.running()
    frame = await run.link.source.next_frame()
    assert frame is not None
    old = drink(replace(frame.epochs, generation=99))
    ticket = await run.link.sink.submit("old-1", old)
    assert (ticket.state, ticket.reason) == (TicketState.REJECTED, "StaleEpoch")
    assert not host.asked("action.submit")


async def test_the_same_id_is_never_sent_twice(host: FakeHost, run: Run) -> None:
    await run.running()
    frame = await run.link.source.next_frame()
    assert frame is not None
    first = await run.link.sink.submit("one", drink(frame.epochs))
    again = await run.link.sink.submit("one", drink(frame.epochs))
    assert first == again and len(host.asked("action.submit")) == 1


@pytest.mark.parametrize("code", ["InvalidParams", "Forbidden", "StaleEpoch", "PendingReconciliation", "LeaseLost"])
async def test_a_refusal_is_final(host: FakeHost, run: Run, code: str) -> None:
    await run.running()
    host.fail("action.submit", code, "why")
    run.wants.next = [drink]
    await run.until(lambda: run.final())
    assert run.final() == [(ActionKind.USE_ITEM, TicketState.REJECTED)]
    assert run.controller.view().recent_tickets[0].reason == f"{code}: why"
    assert not host.operations


async def test_a_host_that_wants_a_rest_gets_one(host: FakeHost, run: Run) -> None:
    await run.running()
    host.fail("action.submit", "RateLimited", retry_after_ms=400)
    epochs = run.controller.view().epochs
    assert epochs is not None
    first = await run.link.sink.submit("a", walk(1, epochs))
    second = await run.link.sink.submit("b", walk(2, epochs))
    assert [first.state, second.state] == [TicketState.REJECTED] * 2
    assert len(host.asked("action.submit")) == 1
    until = host.now_ms() + 450
    await run.until(lambda: host.now_ms() > until)
    assert (await run.link.sink.submit("c", walk(3, epochs))).state is not TicketState.REJECTED


async def test_an_action_the_host_does_not_have(host: FakeHost) -> None:
    host.capabilities.discard("action:use_item")
    link = await connect_live(host.info())
    run = Run(host, link, profile())
    await run.controller.start()
    await run.running()
    run.wants.next = [drink]
    await run.until(lambda: run.final())
    assert run.controller.view().recent_tickets[0].reason == "Unsupported"
    await run.controller.shutdown()


async def test_a_walk_the_host_replaced(host: FakeHost, run: Run) -> None:
    def newest(operation: Operation) -> str:
        for operation_id, other in host.operations.items():
            if other is not operation and other.summary["state"] == "Queued":
                host.settle(operation_id, "Cancelled", "Superseded")
        return "hold"

    host.on_submit = newest
    await run.running()
    run.wants.next = [lambda epochs: walk(1, epochs), lambda epochs: walk(2, epochs)]
    await run.until(lambda: run.final())
    assert run.final() == [(ActionKind.MOVE_TO, TicketState.CANCELLED)]
    run.press(CommandKind.PAUSE)
    await run.until(lambda: run.state is RunState.PAUSED)
    await run.until(lambda: len(run.final()) == 2)


async def test_closing_gives_everything_back(host: FakeHost, run: Run) -> None:
    await run.running()
    await run.controller.shutdown()
    assert not host.lease_held
    assert not isinstance(run.records.seen[-1], Command)


async def test_stopped_and_started_in_the_game_the_same_run_can_play_on(host: FakeHost, run: Run) -> None:
    await run.running()
    host.shutdown()
    await run.until(lambda: not run.controller.view().connected)
    await run.until(lambda: run.controller.view().connected)
    await run.running()
    assert host.lease_held
    assert host.accepted == 2 and run.link.ended_reason is None


async def test_shutdown_from_the_game(host: FakeHost) -> None:
    run = Run(host, await connect_live(host.info()), profile())
    await run.controller.start()
    await run.running()
    host.shutdown()
    for _ in range(10):
        if not await run.controller.step():
            break
    else:
        raise AssertionError("still running")
    await run.controller.shutdown()
    assert run.link.ended_reason == "遊戲要求外掛結束"
    assert host.asked("control.release")
