"""The mock game as a source and a sink. No socket, no file, no real time.

How time passes: every ``next_frame`` while the run is going covers ``MockSource.tick_ms`` of the made-up world (100 ms
unless told otherwise) and never waits. So a test calls ``Controller.step()`` in a loop and is done at once, and a
console that wants real speed calls ``step()`` once every ``tick_ms`` of real time.

While the run is not going the clock stands still and the same frame is handed out again (same ``index``), except when
an answer to something already sent comes in: that makes a new frame at the same time. ``Frame.index`` goes up by one
with every new frame and the clock never goes back, also when the scenario changes.
"""

from __future__ import annotations

from typing import TYPE_CHECKING

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.ports import Sink, Source
from ro_agent.engine.types import Frame, Intent, SourceKind, Ticket
from ro_agent.sources.mock_fights import FIGHTS
from ro_agent.sources.mock_scenarios import ALL, Scenario
from ro_agent.sources.mock_trips import TRIPS
from ro_agent.sources.mock_world import MockWorld

#: Name and description, in the order to list them.
BY_NAME: dict[str, Scenario] = {scenario.name: scenario for scenario in (*ALL, *FIGHTS, *TRIPS)}
SCENARIOS: tuple[tuple[str, str], ...] = tuple((s.name, s.description) for s in BY_NAME.values())
DEFAULT_SCENARIO = SCENARIOS[0][0]


class MockSource:
    """``scenario``: one of SCENARIOS, or one of your own; an unknown name raises ValueError.

    The same scenario and seed play the same.
    """

    def __init__(self, scenario: str | Scenario = DEFAULT_SCENARIO, *, seed: int = 0, tick_ms: int = 100) -> None:
        if tick_ms <= 0:
            raise ValueError("tick_ms must be above 0")
        self.tick_ms = tick_ms
        self.seed = seed
        self._clock = ManualClock()
        self._index = 0
        self._running = False
        self._closed = False
        self._last: Frame | None = None
        self._scenario = _find(scenario) if isinstance(scenario, str) else scenario
        self._world = self._make_world(0)

    def _make_world(self, generation: int) -> MockWorld:
        world = self._scenario.world(self._clock.now_ms(), self.seed, generation)
        self._scenario.build(world)
        return world

    @property
    def kind(self) -> SourceKind:
        return SourceKind.MOCK

    @property
    def clock(self) -> ManualClock:
        return self._clock

    @property
    def world(self) -> MockWorld:
        """For the sink and for tests that want to change something."""
        return self._world

    @property
    def scenario(self) -> str:
        return self._scenario.name

    @property
    def scenario_text(self) -> str:
        return self._scenario.description.partition("：")[0]

    @property
    def scenarios(self) -> tuple[str, ...]:
        return tuple(BY_NAME)

    @property
    def profile(self) -> LoadedProfile:
        """Settings to show this scenario with. Hand them to the controller, or settings of your own instead."""
        return self._scenario.profile

    def select_scenario(self, name: str) -> None:
        self._scenario = _find(name)
        self._running, self._last = False, None
        self._world = self._make_world(self._world.epochs.generation + 1)

    async def start(self) -> None: ...

    def set_running(self, running: bool) -> None:
        self._running = running

    async def next_frame(self) -> Frame | None:
        if self._closed:
            return None
        first = self._last is None
        if self._running and not first:
            self._clock.advance(self.tick_ms)
            self._world.advance(self.tick_ms)
        news = self._world.deliver()
        if self._last is not None and not self._running and not news:
            return self._last
        self._last = self._world.frame(self._index)
        self._index += 1
        return self._last

    async def close(self) -> None:
        self._closed = True


class MockSink:
    """Acts on the world of its source, and on nothing else."""

    def __init__(self, source: MockSource) -> None:
        self._source = source

    @property
    def can_dispatch(self) -> bool:
        return True

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        return self._source.world.submit(operation_id, intent)

    async def cancel_unsent(self) -> None:
        self._source.world.cancel_unsent()

    async def release(self) -> None:
        self._source.world.release()


def _find(name: str) -> Scenario:
    if name not in BY_NAME:
        raise ValueError(f"沒有「{name}」這個情境，可用：{'、'.join(BY_NAME)}")
    return BY_NAME[name]


if TYPE_CHECKING:
    _source: type[Source] = MockSource
    _sink: type[Sink] = MockSink
