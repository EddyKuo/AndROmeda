"""A small engine that follows ports.py, a scripted game to run it on, and files that misbehave."""

from __future__ import annotations

import random
import threading
import time
from collections import deque
from collections.abc import Callable, Iterable
from dataclasses import replace
from pathlib import Path

from ro_agent.config.models import Settings
from ro_agent.config.profile import ConfigError, LoadedProfile, NameTable, Resolved
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.ports import Command, CommandKind, PlanContext, ProfileLoader, Recorder, Sink, Source
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Decision,
    Epochs,
    Frame,
    GameEvent,
    GroundItem,
    Intent,
    Mode,
    Priority,
    RunState,
    SelfState,
    SkillState,
    SkillTarget,
    Skipped,
    SourceKind,
    SourceRef,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import DashboardView
from ro_agent.telemetry.format import Recording, parse_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts

OWN = "風鷹艾迪"
LEADER = "暗夜隊長"
STRANGER = "水"
POTION = 504


def make_profile(threshold: str = "45%", name: str = "bow_ranged") -> LoadedProfile:
    return LoadedProfile(
        name,
        Settings.model_validate(
            {
                "config": {
                    "character": {"name": OWN},
                    "recovery_items": [{"item": "白色藥水", "hp_below": threshold}],
                    "party_follow": {"enabled": True, "leader_name": LEADER, "protect_members": [STRANGER]},
                    "goal": {"kill_counts": {1002: 5}},
                }
            }
        ),
        NameTable({("item", "白色藥水"): Resolved("resolved", POTION, "白色藥水")}, "cat-1"),
        {"config.recovery_items.0": SourceRef("control/config.yaml", 23, 5)},
    )


def full_frame(index: int = 0, now_ms: int = 100) -> Frame:
    """Something in every field."""
    return Frame(
        index=index,
        now_ms=now_ms,
        epochs=Epochs(1, 2, 3, 4, 5, 6),
        self=SelfState(name=OWN, hp=42, max_hp=100, cell=(3, 4), map="prontera", statuses=(3, 10), mounts=("騎狼",)),
        units=(
            Unit("50:79", UnitKind.MONSTER, (8, 4), class_id=1002, name="波利", in_sight_line=True, path_cells=5),
            Unit("60:80", UnitKind.PLAYER, (5, 5), name=LEADER, party_member=True, engaged_by_others=None),
        ),
        ground_items=(GroundItem("70:1", 909, (1, 1), name="傑勒比結晶", ours=None),),
        bag=(BagItem(2, POTION, 12, "fp", name="白色藥水", category="healing", ready_at_ms=5),),
        skills=(SkillState(46, 10, SkillTarget.ENEMY, name="二連矢", sp_cost=12),),
        events=(GameEvent(9, "DamageObserved", 99, "50:79", {"damage": 12, "from": "50:79"}),),
        tickets=(Ticket("r-1", "t1", ActionKind.USE_ITEM, TicketState.CONFIRMED, {"index": 2}, 1, 2, 3, "好"),),
        observed_ms=90,
    )


def full_intent() -> Intent:
    return Intent(
        ActionKind.USE_ITEM,
        {"index": 2, "item_id": POTION},
        Priority.RECOVERY,
        "白色藥水 × 1",
        "42% < 45%，剩 12 瓶",
        Epochs(1, 2, 3, 4, 5, 6),
        source=SourceRef("control/config.yaml", 23, 5),
        cost={f"item:{POTION}": 1},
    )


class ScriptedSource:
    """Hit points go down; a used potion is answered two frames later."""

    def __init__(self, frames: int = 12, change: Callable[[Frame], Frame] = lambda f: f) -> None:
        self.clock = ManualClock(1000)
        self.kind = SourceKind.MOCK
        self._total = frames
        self._change = change
        self._index = 0
        self.hp = 60
        self.potions = 12
        self.answers: dict[int, Ticket] = {}

    async def start(self) -> None: ...

    async def next_frame(self) -> Frame | None:
        if self._index >= self._total:
            return None
        index, self._index = self._index, self._index + 1
        now = self.clock.advance(100)
        self.hp -= 3
        tickets: tuple[Ticket, ...] = ()
        if ticket := self.answers.pop(index, None):
            self.potions -= 1
            self.hp += 30
            tickets = (replace(ticket, state=TicketState.CONFIRMED, updated_ms=now),)
        return self._change(
            Frame(
                index=index,
                now_ms=now,
                epochs=Epochs(session=1, map=1),
                self=SelfState(name=OWN, hp=self.hp, max_hp=100, cell=(1, 1), map="prontera"),
                units=(
                    Unit("60:80", UnitKind.PLAYER, (5 + index, 5), name=LEADER),
                    Unit("61:81", UnitKind.PLAYER, (9, 9), name=STRANGER),
                ),
                bag=(BagItem(2, POTION, self.potions, "fp", name="白色藥水"),),
                tickets=tickets,
                observed_ms=now,
            )
        )

    def set_running(self, running: bool) -> None: ...
    async def close(self) -> None: ...


class ScriptedSink:
    can_dispatch = True

    def __init__(self, source: ScriptedSource) -> None:
        self._source = source

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        now = self._source.clock.now_ms()
        ticket = Ticket(operation_id, f"t-{operation_id}", intent.kind, TicketState.QUEUED, dict(intent.args), now, now)
        self._source.answers[self._source._index + 1] = ticket
        return ticket

    async def cancel_unsent(self) -> None: ...
    async def release(self) -> None: ...


class FakePlanner:
    """Drinks below the threshold, else walks to the leader it knows by name."""

    def __init__(self, seed: int = 0) -> None:
        self._random = random.Random(seed)

    def plan(self, context: PlanContext) -> Decision:
        frame, settings = context.frame, context.profile.settings.config
        roll = self._random.randrange(1000)
        skipped = (Skipped("等待", f"擲出 {roll}"),)
        rule = settings.recovery_items[0]
        assert rule.hp_below is not None
        hp, maximum = frame.self.hp, frame.self.max_hp
        if rule.hp_below.below(hp, maximum) and not context.open_tickets:
            left = frame.bag[0].amount
            intent = Intent(
                ActionKind.USE_ITEM,
                {"index": 2, "cell": (1, 1)},
                Priority.RECOVERY,
                "白色藥水 × 1",
                f"{hp}% < {rule.hp_below}，剩 {left} 瓶",
                frame.epochs,
                source=context.profile.where("config", "recovery_items", 0),
                cost={f"item:{POTION}": 1},
            )
            return Decision(frame.index, frame.now_ms, intent, intent.reason, skipped)
        leader = next((u for u in frame.units if u.name == settings.party_follow.leader_name), None)
        if leader is None:
            return Decision(frame.index, frame.now_ms, None, "看不到隊長", skipped)
        intent = Intent(
            ActionKind.MOVE_TO,
            {"x": leader.cell[0], "y": leader.cell[1]},
            Priority.MOVE,
            f"跟隨 {leader.name}",
            f"{leader.name} 離開了，{frame.self.name} 要跟上，旁邊有 {others_seen(frame)}",
            frame.epochs,
        )
        return Decision(frame.index, frame.now_ms, intent, "跟隨隊長", skipped, target_key=leader.key)

    def see(self, tickets: object, now_ms: int) -> None: ...

    def reset(self, reason: str) -> None: ...


def others_seen(frame: Frame) -> str:
    return "、".join(u.name or "?" for u in frame.units[1:])


class FakeController:
    def __init__(
        self,
        source: Source,
        sink: Sink,
        recorder: Recorder,
        profile: LoadedProfile,
        loader: ProfileLoader,
        *,
        run_id: str,
        seed: int = 0,
        mode: Mode = Mode.ACTIVE,
        planner: FakePlanner | None = None,
        takes_frames_while_paused: bool = True,
    ) -> None:
        self.source, self.sink, self.recorder, self.loader = source, sink, recorder, loader
        self.profile = profile
        self.run_id = run_id
        self.mode = mode
        self.planner = planner or FakePlanner(seed)
        self.takes_frames_while_paused = takes_frames_while_paused
        self.state = RunState.READY
        self.queue: deque[Command] = deque()
        self.open: dict[str, Ticket] = {}
        self.next_index = 0
        self.operations = 0
        self.epoch = 0
        self.shutdowns = 0

    async def start(self) -> None:
        self.recorder.profile(self.profile, self.epoch)

    async def step(self) -> bool:
        while self.queue:
            command = self.queue.popleft()
            self.recorder.command(command, self.next_index)
            match command.kind:
                case CommandKind.START:
                    self.state = RunState.RUNNING
                case CommandKind.PAUSE | CommandKind.STOP:
                    self.state = RunState.PAUSED
                case CommandKind.QUIT:
                    return False
                case CommandKind.RELOAD | CommandKind.SELECT_PROFILE:
                    try:
                        self.profile = self.loader.load(command.arg)
                    except ConfigError:
                        continue
                    self.epoch += 1
                    self.recorder.profile(self.profile, self.epoch)
            self.recorder.state(self.state, f"{OWN} 按了 {command.kind}", self.source.clock.now_ms())
        self.source.set_running(self.state is RunState.RUNNING)
        if self.state is not RunState.RUNNING and not self.takes_frames_while_paused:
            return True
        frame = await self.source.next_frame()
        if frame is None:
            return False
        self.next_index = frame.index + 1
        self.recorder.frame(frame)
        for ticket in frame.tickets:
            if not ticket.open:
                self.open.pop(ticket.operation_id, None)
        if self.state is not RunState.RUNNING:
            return True
        decision = self.planner.plan(PlanContext(frame, self.profile, tuple(self.open.values()), self.mode))
        self.recorder.decision(decision)
        intent = decision.intent
        if intent is not None and intent.kind is ActionKind.USE_ITEM and self.mode is Mode.ACTIVE:
            self.operations += 1
            operation_id = f"{self.run_id}-{self.operations}"
            ticket = await self.sink.submit(operation_id, intent)
            self.recorder.submitted(operation_id, intent, ticket)
            if ticket.open:
                self.open[operation_id] = ticket
        return True

    def post(self, command: Command) -> None:
        self.queue.append(command)

    def view(self) -> DashboardView:
        return DashboardView(self.source.kind, self.mode, self.state, "測試", self.profile.name)

    async def shutdown(self) -> None:
        self.shutdowns += 1


class ListLoader:
    """Gives these profiles in turn; None is a refused reload."""

    def __init__(self, *profiles: LoadedProfile | None) -> None:
        self._profiles = deque(profiles)

    def load(self, name: str | None) -> LoadedProfile:
        profile = self._profiles.popleft()
        if profile is None:
            raise ConfigError([])
        return profile

    def names(self) -> tuple[str, ...]:
        return ()


def engine(**options: object) -> Callable[[ReplayParts], FakeController]:
    def build(parts: ReplayParts) -> FakeController:
        return FakeController(
            parts.source,
            parts.sink,
            parts.recorder,
            parts.profile,
            parts.loader,
            run_id=parts.run_id,
            seed=parts.seed,
            mode=parts.mode,
            **options,  # type: ignore[arg-type]
        )

    return build


class MemoryFile:
    """Stands in for the replay file. ``before_write`` may block or raise."""

    def __init__(self, before_write: Callable[[int], None] = lambda n: None) -> None:
        self.data = bytearray()
        self.closed = False
        self.writes = 0
        self._before_write = before_write

    def write(self, data: bytes, /) -> int:
        self.writes += 1
        self._before_write(self.writes)
        self.data += data
        return len(data)

    def seek(self, offset: int, /) -> int:
        assert offset == len(self.data)
        return offset

    def truncate(self, size: int, /) -> int:
        del self.data[size:]
        return size

    def close(self) -> None:
        self.closed = True

    def recording(self) -> Recording:
        return parse_recording(bytes(self.data).splitlines(keepends=True))


class Gate:
    """Holds the writer thread until opened."""

    def __init__(self) -> None:
        self.reached = threading.Event()
        self._open = threading.Event()

    def __call__(self, _: int) -> None:
        self.reached.set()
        assert self._open.wait(10)

    def open(self) -> None:
        self._open.set()


def wait_until(ready: Callable[[], bool]) -> None:
    """For the writer thread to get somewhere."""
    deadline = time.monotonic() + 5
    while not ready():
        assert time.monotonic() < deadline, "the writer thread did not get there"
        time.sleep(0)


def info(run_id: str = "run-1", **changes: object) -> RunInfo:
    base = RunInfo(run_id, make_profile(), SourceKind.MOCK, Mode.ACTIVE, seed=7, origin_ms=1000)
    return replace(base, **changes)  # type: ignore[arg-type]


async def record_run(
    file: MemoryFile,
    *,
    run_id: str = "run-1",
    frames: int = 12,
    commands: Iterable[tuple[int, Command]] = ((0, Command(CommandKind.START)),),
    reloads: tuple[LoadedProfile | None, ...] = (),
    change: Callable[[Frame], Frame] = lambda f: f,
) -> JsonlRecorder:
    """A whole run of the fake engine, recorded. ``commands`` are posted before the step with that number."""
    recorder = JsonlRecorder(Path("unused"), info(run_id), create=lambda _: file)
    source = ScriptedSource(frames, change)
    controller = FakeController(
        source, ScriptedSink(source), recorder, make_profile(), ListLoader(*reloads), run_id=run_id, seed=7
    )
    due = deque(commands)
    await controller.start()
    step = 0
    while True:
        while due and due[0][0] <= step:
            controller.post(due.popleft()[1])
        if not await controller.step():
            break
        step += 1
    await recorder.close()
    return recorder
