"""A terminal that takes nothing for a while: marking text in an old console window does that."""

from __future__ import annotations

import asyncio
import inspect
import re
import threading
import time
from collections.abc import Callable
from dataclasses import replace
from pathlib import Path

from textual.drivers._writer_thread import MAX_QUEUED_WRITES, WriterThread
from textual.drivers.headless_driver import HeadlessDriver
from ui_fakes import FakeController

from ro_agent import live
from ro_agent.ui.dashboard import AgentConsole
from ro_agent.ui.runner import Runner


class Terminal:
    def __init__(self) -> None:
        self.open = threading.Event()
        self.open.set()
        self.rows: list[str] = []

    def write(self, text: str) -> None:
        self.open.wait()
        self.rows.append(text)

    def flush(self) -> None:
        pass


class Steps:
    def delay(self) -> float:
        return 0.01


def console(terminal: Terminal) -> tuple[AgentConsole, FakeController]:
    class Driver(HeadlessDriver):
        """Writes as that of Windows does, only elsewhere."""

        is_headless = False  # type: ignore[assignment]

        def start_application_mode(self) -> None:
            self._writer_thread = WriterThread(terminal)  # type: ignore[arg-type]
            self._writer_thread.start()
            super().start_application_mode()

        def write(self, data: str) -> None:
            self._writer_thread.write(data)

        def stop_application_mode(self) -> None:
            self._writer_thread.stop()

    fake = FakeController()

    def each(controller: FakeController) -> None:
        # Something new to show each time.
        assert controller.now.self is not None
        controller.now = replace(controller.now, self=replace(controller.now.self, zeny=100_000 + controller.steps))

    fake.on_step = each
    app = AgentConsole(Runner(fake, Steps()), profiles=lambda: (), redraw_sec=0.01)
    app.driver_class = Driver
    return app, fake


async def until(done: Callable[[], bool], seconds: float) -> None:
    end = time.monotonic() + seconds
    while not done():
        assert time.monotonic() < end
        await asyncio.sleep(0.02)


async def test_the_engine_goes_on_while_the_terminal_takes_nothing() -> None:
    """After 30 pieces the next picture held the whole program: nobody drank a potion."""
    terminal = Terminal()
    app, fake = console(terminal)
    running = asyncio.create_task(app.run_async(size=(100, 30)))
    # Should it hang after all: the test fails instead of waiting for ever.
    rescue = threading.Timer(15, terminal.open.set)
    rescue.start()
    try:
        await until(lambda: fake.steps >= 5 and bool(terminal.rows), 10)
        terminal.open.clear()
        before = fake.steps
        # Far more pictures than the queue holds. Shorter than 16 ms is no wait at all on Windows.
        for turn in range(3 * MAX_QUEUED_WRITES):
            if turn == 2 * MAX_QUEUED_WRITES:
                # By now no picture is taken any more, and this one changes only once.
                fake.now = replace(fake.now, profile_name="換過的方案")
            app.redraw()
            await asyncio.sleep(0.03)
        assert not terminal.open.is_set() and fake.steps - before > 20
        # Not a pile of old pictures to be looked at later.
        assert app._unsent() < 100

        # Let go, it shows how things stand now.
        terminal.open.set()
        await until(lambda: app._unsent() == 0, 5)
        now = 100_000 + fake.steps

        def newest() -> int:
            found = re.findall(r"1\d\d,\d{3}", "".join(terminal.rows))
            return max((int(zeny.replace(",", "")) for zeny in found), default=0)

        await until(lambda: newest() > now, 5)
        # All of it, not only what has changed since the picture before.
        await until(lambda: "換過的方案" in "".join(terminal.rows), 5)
    finally:
        rescue.cancel()
        terminal.open.set()
        app.exit()
        await asyncio.wait_for(running, 10)
        await app.runner.close()


async def test_without_the_screen_it_goes_on_too() -> None:
    fake, let_go = FakeController(), threading.Event()
    said: list[str] = []

    def write(text: str) -> None:
        let_go.wait(10)
        said.append(text)

    runner = Runner(fake, Steps())
    running = asyncio.create_task(live._without_screen(runner, write))
    try:
        await until(lambda: fake.steps > 30, 5)
        assert not said and not let_go.is_set()
    finally:
        let_go.set()
        # The source has come to its end.
        fake.frames = fake.steps
        await asyncio.wait_for(running, 5)
        await runner.close()
    assert said


def test_the_drivers_still_have_what_the_console_looks_at() -> None:
    """These are inner parts of Textual: after a new version of it the console would no longer see that it must wait."""
    assert WriterThread(Terminal())._queue.empty()  # type: ignore[arg-type]
    drivers = Path(inspect.getfile(HeadlessDriver)).parent
    for name in ("windows_driver.py", "linux_driver.py"):
        assert "self._writer_thread = WriterThread(" in (drivers / name).read_text(encoding="utf-8")
