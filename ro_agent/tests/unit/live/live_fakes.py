"""A client that shows what a test tells it to, behind the same seams as the real connection."""

from __future__ import annotations

import asyncio
from collections.abc import Callable
from dataclasses import replace
from pathlib import Path
from typing import Any

from ro_agent.behavior.login import LoginDriver
from ro_agent.config.models import Settings
from ro_agent.config.profile import LoadedProfile, NameTable
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    CharSlot,
    Decision,
    Epochs,
    Frame,
    GameEvent,
    Intent,
    LoginState,
    Mode,
    SelfState,
    SourceKind,
    Ticket,
    TicketState,
)
from ro_agent.live_controller import LiveController, LiveParts, LoginFailed
from ro_agent.telemetry.recorder import RunInfo, open_recorder
from ro_agent.telemetry.stats_store import open_stats
from ro_agent.telemetry.trips import TripRecorder

HERO = "風鷹艾迪"
PASSWORD = "hunter2"


def make_profile(files: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    wanted = {"mode": "active", "character": {"name": HERO}, **config}
    return LoadedProfile("p", Settings.model_validate({"config": wanted, **(files or {})}), NameTable({}, "game-1"))


class LiveSource:
    kind = SourceKind.LIVE

    def __init__(self) -> None:
        self.clock = ManualClock(1000)
        self.next: Frame | None = Frame(0, 1000, Epochs(1, 1, 1), SelfState(), scene="login", login=LoginState("busy"))

    def show(self, /, *events: str, **changes: Any) -> None:
        """The next frame: like the one before, but for ``changes``."""
        assert self.next is not None
        self.clock.advance(100)
        now = self.clock.now_ms()
        index = self.next.index + 1
        told = tuple(GameEvent(index * 10 + n, kind, now) for n, kind in enumerate(events))
        self.next = replace(self.next, index=index, now_ms=now, observed_ms=now, events=told, **changes)

    async def start(self) -> None: ...

    async def next_frame(self) -> Frame | None:
        return self.next

    def set_running(self, running: bool) -> None: ...

    async def close(self) -> None: ...


class LiveSink:
    can_dispatch = True

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        return Ticket(operation_id, "t", intent.kind, TicketState.SENT)

    async def cancel_unsent(self) -> None: ...

    async def release(self) -> None: ...


class Idle:
    halt: str | None = None

    def plan(self, context: PlanContext) -> Decision:
        return Decision(context.frame.index, context.frame.now_ms, None, "附近沒有怪物", halt=self.halt)

    def see(self, tickets: object, now_ms: int) -> None: ...

    def reset(self, reason: str) -> None: ...


class Link:
    def __init__(self) -> None:
        self.granted: frozenset[str] | None = frozenset()
        self.ended_reason: str | None = None
        self.trouble: str | None = None


class Live:
    def __init__(
        self,
        folder: Path | None = None,
        *,
        login: Callable[[], LoginDriver] | None = None,
        auto_start: bool = False,
        character: str | None = None,
        profile: LoadedProfile | None = None,
        record: bool = False,
    ) -> None:
        self.source, self.planner, self.link = LiveSource(), Idle(), Link()
        self.calls: list[tuple[str, dict[str, Any]]] = []
        self.paces: list[float] = []
        self.refuse: str | None = None
        self.unknown = False
        self.answer = asyncio.Event()
        self.answer.set()
        profile = profile or make_profile()
        self.stats = open_stats(folder)
        self.recorder = open_recorder(folder, RunInfo("run", profile, SourceKind.LIVE, Mode.ACTIVE), enabled=record)
        trips = TripRecorder(
            self.recorder,
            self.stats,
            run_id="run",
            summary=lambda: (self.inner.view().mode, self.inner.view().stats),
            wall_ms=lambda: 5000,
            server=lambda: "本機",
        )
        self.inner = Controller(
            source=self.source,
            sink=LiveSink(),
            planner=self.planner,
            profile=profile,
            run_id="run",
            recorder=trips,
        )
        self.parts = LiveParts(
            trips,
            self.stats,
            self.source.clock,
            self.link,
            self._call,
            login() if login else None,
            auto_start,
            recording=lambda: self.recorder.status,
            pace=self.paces.append,
            character=character,
        )
        self.live = LiveController(self.inner, self.parts)

    async def _call(self, command: str, params: dict[str, Any]) -> None:
        self.calls.append((command, params))
        await self.answer.wait()
        if self.refuse is not None:
            raise LoginFailed(self.refuse, unknown=self.unknown)

    async def show(self, /, *events: str, **changes: Any) -> bool:
        self.source.show(*events, **changes)
        more = await self.live.step()
        # Lets a call that was begun get its answer.
        for _ in range(3):
            await asyncio.sleep(0)
        return more

    async def login_screen(self, stage: str, *events: str, **rest: Any) -> None:
        await self.show(*events, scene="login", login=LoginState(stage, **rest))

    async def enter_map(self, session: int = 2, *events: str) -> None:
        me = SelfState(name=HERO, hp=100, max_hp=100, map="prontera", cell=(1, 1), alive=True)
        await self.show(*events, scene="map", login=None, self=me, epochs=Epochs(1, session, 1))


SLOTS = (CharSlot(3, HERO),)
