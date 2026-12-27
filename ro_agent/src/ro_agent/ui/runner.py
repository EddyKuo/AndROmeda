"""Drives a controller: when to step, and how a run ends. Knows nothing of the screen; headless uses it too."""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable
from typing import Protocol

from ro_agent.engine.clock import Clock
from ro_agent.engine.ports import Command, CommandKind, ControllerPort

STEP_SEC = 0.1
LONGEST_GAP_SEC = 2.0
STOP_WAIT_SEC = 2.0
# More than the parts of a controller may take together.
SHUTDOWN_WAIT_SEC = 12.0


class Pacer(Protocol):
    def delay(self) -> float:
        """Seconds to wait before the next step. A command ends the wait early."""
        ...


class NoWait:
    """Headless: as fast as it goes."""

    def delay(self) -> float:
        return 0.0


class RealTime:
    """Mock: one step each ``period`` seconds, the time a step takes left out."""

    def __init__(self, period: float = STEP_SEC, now: Callable[[], float] | None = None) -> None:
        self._period = period
        self._now = now
        self._due: float | None = None

    def delay(self) -> float:
        now = self._now() if self._now else asyncio.get_running_loop().time()
        # After a long step go on from now: do not run a burst of steps to catch up.
        self._due = now + self._period if self._due is None else max(self._due + self._period, now)
        return self._due - now


class RecordedTime:
    """Replay: waits as long as the recording's clock moved. A gap in the recording is cut short."""

    def __init__(self, clock: Clock, idle: float = STEP_SEC, longest: float = LONGEST_GAP_SEC) -> None:
        self._clock = clock
        self._idle = idle
        self._longest = longest
        self._last: int | None = None

    def delay(self) -> float:
        now = self._clock.now_ms()
        moved = 0 if self._last is None else now - self._last
        self._last = now
        return min(moved / 1000, self._longest) if moved > 0 else self._idle


class Runner:
    """One controller, one loop. ``close`` is the only way out, for quitting, Ctrl+C and errors alike (267 §5.5)."""

    def __init__(self, controller: ControllerPort, pacer: Pacer) -> None:
        self.controller = controller
        self.error: BaseException | None = None
        # The source has no more frames. A command still wakes the loop: mock can go on with another scenario.
        self.ended = False
        self._pacer = pacer
        self._wake = asyncio.Event()
        self._closing = False
        self._begun = 0
        self._finished = 0
        self._loop: asyncio.Task[None] | None = None
        self._shutdown: asyncio.Task[None] | None = None

    def post(self, command: Command) -> int:
        """Hands the command over at once. Gives a number for ``handled``."""
        self.controller.post(command)
        self._wake.set()
        return self._begun + 1

    def handled(self, number: int) -> bool:
        """A step that began after the command was posted is over, so the view shows its result."""
        return self._finished >= number

    @property
    def steps(self) -> int:
        return self._finished

    @property
    def closed(self) -> bool:
        return self._closing

    def start(self) -> None:
        if self._loop is None and not self._closing:
            self._loop = asyncio.create_task(self._run(), name="ro-agent-steps")

    async def _run(self) -> None:
        try:
            await self.controller.start()
            while not self._closing:
                await self.step()
                if not self._closing:
                    await self._wait()
        except Exception as error:
            self.fail(error)
            await self._shut_down()

    async def step(self) -> bool:
        self._wake.clear()
        self._begun += 1
        self.ended = not await self.controller.step()
        self._finished = self._begun
        return not self.ended

    async def _wait(self) -> None:
        if self.ended:
            await self._wake.wait()
            return
        delay = self._pacer.delay()
        if delay <= 0:
            await asyncio.sleep(0)
            return
        with contextlib.suppress(TimeoutError):
            async with asyncio.timeout(delay):
                await self._wake.wait()

    def fail(self, error: BaseException) -> None:
        """Closes the dispatch gate first; whoever owns the run closes the rest."""
        self.error = self.error or error
        self._closing = True
        self._stop()

    def _stop(self) -> None:
        with contextlib.suppress(Exception):
            self.controller.post(Command(CommandKind.STOP, origin="system"))
        self._wake.set()

    async def close(self) -> None:
        """Safe to call twice, and while a step is going on."""
        if not self._closing:
            self._closing = True
            self._stop()
        if self._loop is not None and self._loop is not asyncio.current_task():
            # wait, not wait_for: a step gets the time to end on its own before it is cancelled.
            _, late = await asyncio.wait({self._loop}, timeout=STOP_WAIT_SEC)
            for task in late:
                task.cancel()
                await asyncio.wait({task}, timeout=STOP_WAIT_SEC)
        await self._shut_down()

    async def _shut_down(self) -> None:
        # One task for all callers, so a caller that is cancelled does not cut the shutdown short.
        if self._shutdown is None:
            self._shutdown = asyncio.create_task(self.controller.shutdown(), name="ro-agent-shutdown")
        done, late = await asyncio.wait({self._shutdown}, timeout=SHUTDOWN_WAIT_SEC)
        for task in late:
            task.cancel()
            self.error = self.error or TimeoutError("關閉流程逾時，紀錄可能不完整")
        for task in done:
            if not task.cancelled() and (error := task.exception()) is not None:
                self.error = self.error or error
