from __future__ import annotations

import socket
from typing import Any

import pytest

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.models import Settings
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.controller import Controller, ScenarioSource
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Frame,
    Intent,
    Mode,
    Priority,
    RunState,
    SourceKind,
    Ticket,
    TicketState,
)
from ro_agent.sources.mock import SCENARIOS, MockSink, MockSource
from ro_agent.sources.mock_world import WHITE_POTION, OperationConflict

START, PAUSE, STOP = CommandKind.START, CommandKind.PAUSE, CommandKind.STOP


class Tape:
    """Keeps what the controller tells a recorder, in order."""

    def __init__(self) -> None:
        self.frames: list[Frame] = []
        self.decisions: list[Decision] = []
        self.commands: list[tuple[Command, int]] = []
        self.sent: list[tuple[str, Intent, Ticket]] = []
        self.profiles: list[LoadedProfile] = []
        self.states: list[RunState] = []

    def profile(self, profile: LoadedProfile, epoch: int) -> None:
        self.profiles.append(profile)

    def command(self, command: Command, before_frame: int) -> None:
        self.commands.append((command, before_frame))

    def frame(self, frame: Frame) -> None:
        self.frames.append(frame)

    def decision(self, decision: Decision) -> None:
        self.decisions.append(decision)

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self.sent.append((operation_id, intent, ticket))

    def state(self, state: RunState, reason: str, now_ms: int) -> None:
        self.states.append(state)

    async def close(self) -> None: ...


class Game:
    def __init__(self, scenario: str = "low-hp", mode: Mode = Mode.OBSERVE, **more: Any) -> None:
        self.source = MockSource(scenario, seed=more.pop("seed", 0))
        self.tape = Tape()
        values: dict[str, Any] = {"profile": self.source.profile, **more}
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            run_id="mock",
            mode=mode,
            recorder=self.tape,
            **values,
        )

    async def begin(self) -> Game:
        await self.controller.start()
        self.do(START)
        return self

    def do(self, kind: CommandKind, arg: str | None = None) -> None:
        self.controller.post(Command(kind, arg))

    async def play(self, steps: int) -> None:
        for _ in range(steps):
            assert await self.controller.step()

    async def until(self, now_ms: int) -> None:
        while self.source.clock.now_ms() < now_ms:
            assert await self.controller.step()

    @property
    def potions(self) -> int:
        return sum(item.amount for item in self.tape.frames[-1].bag if item.item_id == WHITE_POTION)

    def drunk(self) -> list[str]:
        return [op for op, intent, _ in self.tape.sent if intent.kind is ActionKind.USE_ITEM]


async def test_the_first_acceptance_scene() -> None:
    """267 §7: 60 % at first, 42 % in the third second, one ticket, two periods, 12 potions become 11."""
    game = await Game().begin()
    await game.play(1)
    view = game.controller.view()
    assert (view.self.hp, view.self.max_hp, view.self.sp, game.potions) == (600, 1000, 210, 12)
    await game.until(2_900)
    decision = game.controller.view().decision
    assert decision is not None and decision.intent is not None
    assert decision.intent.kind is not ActionKind.USE_ITEM
    await game.until(3_000)

    # Only a suggestion so far.
    view = game.controller.view()
    decision = view.decision
    assert view.self.hp == 420 and decision is not None and decision.intent is not None
    assert decision.intent.label == "白色藥水 × 1"
    assert decision.reason == "42% < 45%，剩 12 瓶"
    assert str(decision.intent.source) == "control/config.yaml:23"
    assert "二連矢後僅剩 198 SP" in decision.skipped[0].reason
    assert view.target is not None and view.target.name == "波利"
    assert game.tape.sent == []

    game.do(CommandKind.SET_MODE, "active")
    await game.play(1)
    assert game.drunk() == ["mock-0001"] and game.potions == 12
    await game.play(1)
    waiting = game.controller.view()
    assert waiting.decision is not None and waiting.decision.intent is None
    assert len(waiting.open_tickets) == 1 and game.potions == 12
    assert len(game.tape.sent) == 1
    await game.play(1)
    after = game.controller.view()
    assert game.potions == 11 and after.recent_tickets[-1].state is TicketState.CONFIRMED
    assert ActionKind.USE_ITEM not in {ticket.kind for ticket in after.open_tickets}
    assert after.stats.items_used == {WHITE_POTION: 1} and (after.self.hp or 0) > 700
    await game.play(100)
    assert len(game.drunk()) == 1


@pytest.mark.parametrize("ending", [STOP, PAUSE])
async def test_ending_before_the_answer_updates_the_books_but_does_not_go_on(ending: CommandKind) -> None:
    game = await Game(mode=Mode.ACTIVE).begin()
    await game.until(3_000)
    assert len(game.drunk()) == 1 and game.potions == 12
    before = game.controller.view().stats.active_ms
    game.do(ending)
    await game.play(10)
    view = game.controller.view()
    assert game.potions == 11 and view.open_tickets == ()
    assert view.stats.items_used == {WHITE_POTION: 1}
    assert view.run_state is (RunState.READY if ending is STOP else RunState.PAUSED)
    assert view.stats.active_ms == before and game.source.clock.now_ms() == 3_000
    sent = len(game.tape.sent)
    await game.play(10)
    assert len(game.tape.sent) == sent


async def test_nothing_moves_before_start_and_while_paused() -> None:
    game = Game(mode=Mode.ACTIVE)
    await game.controller.start()
    await game.play(5)
    assert len(game.tape.frames) == 1 and game.controller.view().stats.active_ms == 0
    game.do(START)
    await game.play(10)
    game.do(PAUSE)
    await game.play(1)
    seen, stats = game.controller.view().frame_index, game.controller.view().stats
    await game.play(20)
    view = game.controller.view()
    assert view.stats == stats and view.data_age_ms == 0
    assert view.frame_index is not None and seen is not None and view.frame_index <= seen + 2
    game.do(START)
    await game.play(1)
    assert game.controller.view().stats.active_ms == stats.active_ms + 100


async def test_no_arrows_changes_kind_and_then_pauses() -> None:
    game = await Game("no-arrows", Mode.ACTIVE).begin()
    for _ in range(300):
        await game.controller.step()
        if game.controller.view().run_state is RunState.PAUSED:
            break
    view = game.controller.view()
    assert view.decision is not None and view.decision.halt == "no_supply" and view.ammo_count == 0
    assert [i.args["item_id"] for _, i, _ in game.tape.sent if i.kind is ActionKind.EQUIP_AMMO] == [1770]


async def test_no_target_walks_the_round_and_touches_nobody() -> None:
    game = await Game("no-target", Mode.ACTIVE).begin()
    await game.play(400)
    kinds = {intent.kind for _, intent, _ in game.tape.sent}
    assert kinds == {ActionKind.CAST_UNIT, ActionKind.MOVE_TO}
    view = game.controller.view()
    assert view.run_state is RunState.RUNNING and view.target is None and view.decision is not None
    assert {"綠草", "瘋兔", "波利"} <= {s.label for s in view.decision.skipped}
    goals = {(i.args["x"], i.args["y"]) for _, i, _ in game.tape.sent if i.kind is ActionKind.MOVE_TO}
    assert len(goals) >= 4


async def test_manual_takeover_stops_in_the_same_frame() -> None:
    game = await Game("manual-takeover", Mode.ACTIVE).begin()
    await game.until(2_500)
    view = game.controller.view()
    assert view.run_state is RunState.PAUSED and "手動操作（移動）" in view.state_reason
    last = game.tape.frames[-1]
    assert any(event.type == "ManualTakeover" for event in last.events)
    sent = len(game.tape.sent)
    assert all(ticket.created_ms < 2_500 for _, _, ticket in game.tape.sent)
    await game.play(10)
    assert len(game.tape.sent) == sent
    game.do(START)
    await game.play(10)
    assert game.controller.view().run_state is RunState.RUNNING and len(game.tape.sent) > sent


@pytest.mark.parametrize("name", [name for name, _ in SCENARIOS])
@pytest.mark.parametrize("mode", list(Mode))
async def test_the_same_scenario_plays_the_same(name: str, mode: Mode) -> None:
    async def run(seed: int) -> Tape:
        game = await Game(name, mode, seed=seed).begin()
        for _ in range(300):
            await game.controller.step()
        return game.tape

    first, second, other = await run(3), await run(3), await run(4)
    assert first.frames == second.frames and first.decisions == second.decisions and first.sent == second.sent
    if name == "low-hp" and mode is Mode.ACTIVE:
        assert first.frames != other.frames


async def test_scenarios_change_while_running_and_frames_count_on() -> None:
    game = await Game(mode=Mode.ACTIVE).begin()
    assert isinstance(game.source, ScenarioSource)
    await game.until(3_000)
    assert game.controller.view().open_tickets
    game.do(CommandKind.SELECT_SCENARIO, "manual-takeover")
    await game.play(2)
    view = game.controller.view()
    assert view.scenario == "manual-takeover" and view.run_state is RunState.READY
    assert view.open_tickets == () and view.recent_tickets == () and view.stats.active_ms == 0
    assert view.self.hp == 900 and view.profile_name == game.source.profile.name
    game.do(START)
    await game.play(100)
    assert game.controller.view().run_state is RunState.PAUSED
    game.do(CommandKind.SELECT_SCENARIO, "nowhere")
    await game.play(1)
    assert game.controller.view().scenario == "manual-takeover"
    indexes = [frame.index for frame in game.tape.frames]
    assert indexes == list(range(len(indexes)))
    times = [frame.now_ms for frame in game.tape.frames]
    assert times == sorted(times)
    assert len({op for op, _, _ in game.tape.sent}) == len(game.tape.sent)


def outside(gate: str) -> LoadedProfile:
    demo = MockSource().profile
    data = demo.settings.model_dump(mode="json", exclude_unset=True)
    data["config"]["recovery_items"][0]["hp_below"] = gate
    return LoadedProfile(f"外部 {gate}", Settings.model_validate(data), demo.names, demo.sources)


async def test_settings_from_outside_are_used_and_kept() -> None:
    game = await Game(profile=outside("30%")).begin()
    await game.until(3_500)
    decision = game.controller.view().decision
    assert decision is not None and decision.intent is not None and decision.intent.kind is not ActionKind.USE_ITEM
    game.do(CommandKind.SELECT_SCENARIO, "no-target")
    await game.play(1)
    assert game.controller.view().profile_name == "外部 30%"


async def test_a_changed_gate_changes_the_decision() -> None:
    """267 v0.2: move the potion gate and see the difference."""

    class Loader:
        results: list[Any] = [outside("30%"), ConfigError([Problem("不行")]), outside("50%")]  # noqa: RUF012

        def load(self, name: str | None) -> LoadedProfile:
            found = self.results.pop(0)
            if isinstance(found, Exception):
                raise found
            assert isinstance(found, LoadedProfile)
            return found

        def names(self) -> tuple[str, ...]:
            return ()

    game = await Game(loader=Loader()).begin()
    await game.until(3_000)
    kinds = []
    for _ in range(3):
        game.do(CommandKind.RELOAD)
        await game.play(1)
        decision = game.controller.view().decision
        assert decision is not None and decision.intent is not None
        kinds.append(decision.intent.kind)
    assert kinds == [ActionKind.ATTACK, ActionKind.ATTACK, ActionKind.USE_ITEM]


async def test_a_recorded_run_can_be_played_again() -> None:
    """With nothing but what the recorder was told, another controller comes to the same decisions."""

    class Again:
        kind = SourceKind.REPLAY

        def __init__(self, tape: Tape) -> None:
            self.left = list(tape.frames)
            self.clock = MockSource().clock

        async def start(self) -> None: ...
        def set_running(self, running: bool) -> None: ...
        async def close(self) -> None: ...

        async def next_frame(self) -> Frame | None:
            if not self.left:
                return None
            self.clock.set(self.left[0].now_ms)
            return self.left.pop(0)

    class Compare:
        can_dispatch = False

        def __init__(self, tape: Tape) -> None:
            self.known = {op: (intent, ticket) for op, intent, ticket in tape.sent}

        async def submit(self, operation_id: str, intent: Intent) -> Ticket:
            expected, ticket = self.known.pop(operation_id)
            assert intent == expected
            return ticket

        async def cancel_unsent(self) -> None: ...
        async def release(self) -> None: ...

    class Profiles:
        def __init__(self, tape: Tape) -> None:
            self.left = tape.profiles[1:]

        def load(self, name: str | None) -> LoadedProfile:
            return self.left.pop(0)

        def names(self) -> tuple[str, ...]:
            return ()

    class Files:
        def load(self, name: str | None) -> LoadedProfile:
            return outside("50%")

        def names(self) -> tuple[str, ...]:
            return ()

    game = await Game(mode=Mode.ACTIVE, loader=Files()).begin()
    await game.play(60)
    for kind, arg, steps in (
        (PAUSE, None, 5),
        (START, None, 40),
        (CommandKind.RELOAD, None, 70),
        (CommandKind.SET_MODE, "active", 30),
        (STOP, None, 3),
        (START, None, 30),
        (CommandKind.SELECT_PROFILE, "x", 10),
    ):
        game.do(kind, arg)
        await game.play(steps)
    other = await Game(mode=Mode.ACTIVE).begin()
    await other.play(35)
    other.do(CommandKind.SELECT_SCENARIO, "no-arrows")
    other.do(START)
    await other.play(60)

    for tape in (game.tape, other.tape):
        source, sink, again = Again(tape), Compare(tape), Tape()
        controller = Controller(
            source=source,
            sink=sink,
            planner=RulePlanner(),
            profile=tape.profiles[0],
            loader=Profiles(tape),
            run_id="mock",
            mode=Mode.ACTIVE,
            recorder=again,
        )
        await controller.start()
        commands = list(tape.commands)
        while True:
            while commands and (not source.left or commands[0][1] <= source.left[0].index):
                controller.post(commands.pop(0)[0])
            if not await controller.step():
                break
        assert again.decisions == tape.decisions and again.frames == tape.frames
        assert sink.known == {} and [op for op, _, _ in again.sent] == [op for op, _, _ in tape.sent]


async def test_no_socket_is_opened(monkeypatch: pytest.MonkeyPatch) -> None:
    def refuse(*args: object, **kwargs: object) -> None:
        raise AssertionError("the mock opened a socket")

    monkeypatch.setattr(socket.socket, "connect", refuse)
    monkeypatch.setattr(socket.socket, "bind", refuse)
    monkeypatch.setattr(socket.socket, "listen", refuse)
    for name, _ in SCENARIOS:
        game = await Game(name, Mode.ACTIVE).begin()
        await game.play(30)
        await game.controller.shutdown()


# --- the world by itself ---------------------------------------------------------------------------


def potion(source: MockSource) -> Intent:
    stack = next(item for item in source.world.bag if item.item_id == WHITE_POTION)
    args = {"index": stack.index, "item_id": stack.item_id, "fingerprint": stack.fingerprint, "amount": 1}
    return Intent(ActionKind.USE_ITEM, args, Priority.RECOVERY, "", "", source.world.epochs)


async def test_the_same_operation_is_done_once() -> None:
    source = MockSource()
    sink = MockSink(source)
    await source.next_frame()
    wanted = potion(source)
    first = await sink.submit("a", wanted)
    assert await sink.submit("a", wanted) == first
    for _ in range(4):
        last = await source.next_frame()
    assert await sink.submit("a", wanted) != first  # now answered, still the same operation
    assert last is not None and next(i.amount for i in last.bag if i.item_id == WHITE_POTION) == 11
    other = Intent(ActionKind.SET_SITTING, {"sitting": True}, Priority.RECOVERY, "", "", source.world.epochs)
    with pytest.raises(OperationConflict):
        await sink.submit("a", other)


async def test_stale_epochs_and_a_changed_bag_are_refused() -> None:
    source = MockSource()
    sink = MockSink(source)
    old = potion(source)
    source.world.change_map("prontera", (10, 10))
    assert (await sink.submit("a", old)).reason == "StaleEpoch"
    wanted = potion(source)
    source.world.bag.reverse()
    source.world.bag[:] = [i for i in source.world.bag if i.item_id != WHITE_POTION]
    refused = await sink.submit("b", wanted)
    assert refused.state is TicketState.REJECTED and refused.reason == "背包已變動"


async def test_walking_against_something_ends_in_another_waypoint() -> None:
    game = Game("no-target", Mode.ACTIVE)
    game.source.world.blocked = frozenset((158, y) for y in range(150, 220))
    await game.begin()
    await game.play(300)
    # The first and the last waypoint are behind the wall; the others are still visited.
    assert game.controller.view().run_state in (RunState.RUNNING, RunState.PAUSED)
    cells = {frame.self.cell for frame in game.tape.frames if frame.self.cell is not None}
    assert min(x for x, _ in cells) > 158 and max(x for x, _ in cells) >= 170


async def test_dying_pauses_and_a_new_scenario_brings_the_character_back() -> None:
    game = await Game(mode=Mode.ACTIVE).begin()
    await game.play(3)
    game.source.world.hurt(10_000)
    await game.play(1)
    view = game.controller.view()
    assert view.run_state is RunState.PAUSED and view.stats.deaths == 1
    game.do(START)
    await game.play(1)
    assert game.controller.view().run_state is RunState.PAUSED
    game.do(CommandKind.SELECT_SCENARIO, "low-hp")
    game.do(START)
    await game.play(1)
    assert game.controller.view().run_state is RunState.RUNNING


def test_the_list_of_scenarios() -> None:
    assert [name for name, _ in SCENARIOS] == [
        "low-hp",
        "no-arrows",
        "no-target",
        "manual-takeover",
        "surrounded",
        "death",
        "party",
        "leader-gone",
        "boss",
        "boss-vanishes",
        "healer-down",
        "skills",
        "upkeep",
        "town",
        "death-refit",
        "leader-town",
        "spare-weapon",
        "broken-weapon",
    ]
    assert all(text for _, text in SCENARIOS)
    assert MockSource().tick_ms == 100
    with pytest.raises(ValueError):
        MockSource("nowhere")
