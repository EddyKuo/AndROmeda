"""The controller, the planner and the made-up world with towns, put together."""

from __future__ import annotations

from collections.abc import Callable
from typing import Any

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, Decision, Frame, Intent, Mode, RunState, Ticket
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import TownWorld, demo_profile, standard


class Tape:
    def __init__(self) -> None:
        self.frames: list[Frame] = []
        self.decisions: list[Decision] = []
        self.sent: list[tuple[str, Intent]] = []
        self.states: list[tuple[RunState, str]] = []

    def profile(self, profile: LoadedProfile, epoch: int) -> None: ...

    def command(self, command: Command, before_frame: int) -> None: ...

    def frame(self, frame: Frame) -> None:
        self.frames.append(frame)

    def decision(self, decision: Decision) -> None:
        self.decisions.append(decision)

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self.sent.append((operation_id, intent))

    def state(self, state: RunState, reason: str, now_ms: int) -> None:
        self.states.append((state, reason))

    async def close(self) -> None: ...


class Town:
    def __init__(
        self,
        change: Callable[[TownWorld], None] | None = None,
        *,
        profile: LoadedProfile | None = None,
        recorder: Any = None,
        **more: Any,
    ) -> None:
        def build(world: TownWorld) -> None:
            standard(world)
            if change is not None:
                change(world)

        self.source = MockSource(Scenario("town-test", "", build, profile or demo_profile(), TownWorld), seed=7)
        self.tape = Tape()
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=self.source.profile,
            run_id="town",
            mode=Mode.ACTIVE,
            recorder=recorder or self.tape,
            **more,
        )

    @property
    def world(self) -> TownWorld:
        world = self.source.world
        assert isinstance(world, TownWorld)
        return world

    @property
    def state(self) -> RunState:
        return self.controller.view().run_state

    @property
    def last(self) -> Decision:
        return self.tape.decisions[-1]

    async def begin(self) -> Town:
        await self.controller.start()
        self.go_on()
        return self

    def go_on(self) -> None:
        self.controller.post(Command(CommandKind.START, None))

    async def until(self, done: Callable[[], bool], steps: int = 6_000) -> None:
        """Until ``done`` or the run stands still; fails when neither comes."""
        for _ in range(steps):
            assert await self.controller.step()
            if done() or self.state is not RunState.RUNNING:
                return
        raise AssertionError(f"still going: {self.last.reason}")

    @property
    def why(self) -> str:
        """For the message of a failed assertion."""
        return self.controller.view().state_reason

    def did(self, kind: ActionKind) -> list[dict[str, Any]]:
        """What the server carried out."""
        return [args for done, args in self.world.done if done is kind]

    def sent(self, kind: ActionKind) -> list[Intent]:
        return [intent for _, intent in self.tape.sent if intent.kind is kind]
