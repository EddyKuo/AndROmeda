"""The seams between the parts (267 §4). Build a run by choosing one source and one sink that fit together."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field
from enum import StrEnum
from typing import TYPE_CHECKING, Protocol, runtime_checkable

from ro_agent.engine.clock import Clock
from ro_agent.engine.play import Survey
from ro_agent.engine.types import Decision, Frame, Intent, Mode, RunState, SourceKind, Ticket

if TYPE_CHECKING:
    from ro_agent.config.profile import LoadedProfile
    from ro_agent.engine.view import DashboardView


class CommandKind(StrEnum):
    START = "start"
    PAUSE = "pause"
    STOP = "stop"
    RELOAD = "reload"
    SELECT_PROFILE = "select_profile"  # arg: profile name
    SET_MODE = "set_mode"  # arg: "observe" / "active"
    SELECT_SCENARIO = "select_scenario"  # arg: scenario name; mock only
    QUIT = "quit"


@dataclass(frozen=True, slots=True)
class Command:
    kind: CommandKind
    arg: str | None = None
    # "console", "client_panel", "replay", "system"
    origin: str = "console"


class Source(Protocol):
    @property
    def kind(self) -> SourceKind: ...

    @property
    def clock(self) -> Clock: ...

    async def start(self) -> None: ...

    async def next_frame(self) -> Frame | None:
        """The next whole frame. None: there are no more (end of a replay, connection closed)."""
        ...

    def set_running(self, running: bool) -> None:
        """Mock and replay stop their clock while paused; a live source ignores it."""
        ...

    async def close(self) -> None: ...


class Sink(Protocol):
    @property
    def can_dispatch(self) -> bool:
        """False for observe and replay sinks: nothing they are given ever leaves the program.

        It is for people to see. The controller hands every intent of a running active run to its sink, whichever it
        is: a replay sink must get them too, to compare them with the recording. Observe mode hands over nothing.
        """
        ...

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        """The same operation_id again gives the same ticket back and does nothing (266 §7)."""
        ...

    async def cancel_unsent(self) -> None: ...

    async def release(self) -> None:
        """Give control back. Tickets already sent stay open."""
        ...


#: LeaseAnswer.reason after a "no" in the game: that is not asked again.
REFUSED_BY_PLAYER = "玩家沒有同意"


class Grant(StrEnum):
    HELD = "held"
    WAITING = "waiting"
    REFUSED = "refused"


@dataclass(frozen=True, slots=True)
class LeaseAnswer:
    grant: Grant
    # For people: what is waited for, or why not.
    reason: str = ""


@runtime_checkable
class LeasedSink(Protocol):
    """A sink that somebody else must let us use: the game's plugin host (266 §7.5, §9).

    ``ask`` and ``adopt`` do not wait. The controller calls them again in each step until the answer is not WAITING.
    """

    @property
    def lease(self) -> str:
        """無, 等待授權 or 持有."""
        ...

    def ask(self, profile: LoadedProfile) -> LeaseAnswer:
        """Active mode with these settings, and the control lease. ``release`` takes the wish back."""
        ...

    def fitted(self, profile: LoadedProfile) -> LoadedProfile:
        """The settings as far as they are permitted: without the functions that the plan can do without. The same
        object when there is nothing to leave out."""
        ...

    def adopt(self, profile: LoadedProfile) -> LeaseAnswer:
        """New settings while the mode stays: they may be used once this says HELD."""
        ...

    async def observe(self) -> None:
        """The player went back to observe mode."""
        ...


@dataclass(frozen=True, slots=True)
class PlanContext:
    frame: Frame
    profile: LoadedProfile
    # Open tickets, oldest first.
    open_tickets: tuple[Ticket, ...]
    mode: Mode
    # Milliseconds of play since the run started, pauses left out.
    active_ms: int = 0
    counters: dict[str, int] = field(default_factory=dict)


class Planner(Protocol):
    """Same contexts in the same order, same decisions: no wall clock, no unseeded random, no I/O."""

    def plan(self, context: PlanContext) -> Decision: ...

    def see(self, tickets: Sequence[Ticket], now_ms: int) -> None:
        """Tickets of a frame that nothing is planned on, such as while paused: cooldowns run on all the same."""
        ...

    def reset(self, reason: str) -> None: ...


@runtime_checkable
class Foresight(Protocol):
    """A planner that may ask to go on through a death or a change of map: it brought it about, or knows what to do."""

    def expects(self, code: str, context: PlanContext) -> bool:
        """``code``: one of state_store.MAY_BE_EXPECTED. Asked before plan() gets the frame; must change nothing."""
        ...


@runtime_checkable
class Errands(Protocol):
    """A planner that can say how far it is with something besides fighting."""

    @property
    def errand(self) -> str | None:
        """For people, as of the last plan(). None: nothing of the kind is under way."""
        ...


@runtime_checkable
class Surveys(Protocol):
    """A planner that can say where in the round it is and what it carries, for people."""

    def survey(self, context: PlanContext, running: bool) -> Survey:
        """After plan() or see() of the same frame. Must change nothing that a later plan() could tell."""
        ...


class ProfileLoader(Protocol):
    def load(self, name: str | None) -> LoadedProfile:
        """Reads files; call it off the event loop. Raises config.profile.ConfigError and changes nothing."""
        ...

    def names(self) -> tuple[str, ...]: ...


class Recorder(Protocol):
    """Told everything a replay needs, in order. Must not block: it queues, a writer task writes."""

    def profile(self, profile: LoadedProfile, epoch: int) -> None: ...
    def command(self, command: Command, before_frame: int) -> None: ...
    def frame(self, frame: Frame) -> None: ...
    def decision(self, decision: Decision) -> None: ...
    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None: ...
    def state(self, state: RunState, reason: str, now_ms: int) -> None: ...
    async def close(self) -> None: ...


class ControllerPort(Protocol):
    """What the console, the headless loop and the replay runner use."""

    async def start(self) -> None: ...

    async def step(self) -> bool:
        """Commands, then one frame, tickets, decision, submission. False: the source has ended or QUIT was handled."""
        ...

    def post(self, command: Command) -> None:
        """Queue a command. PAUSE and STOP close the dispatch gate at once, before the next step."""
        ...

    def view(self) -> DashboardView: ...

    async def shutdown(self) -> None:
        """267 §5.5. Safe to call twice."""
        ...
