from __future__ import annotations

import asyncio
from collections.abc import Callable

import pytest
from ui_fakes import FakeController

from ro_agent.engine.clock import ManualClock
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.ui import runner as runner_module
from ro_agent.ui.runner import NoWait, RealTime, RecordedTime, Runner


class Forever:
    """Only a command brings the next step."""

    def delay(self) -> float:
        return 3600.0


async def until(condition: Callable[[], bool]) -> None:
    async with asyncio.timeout(5):
        while not condition():  # noqa: ASYNC110
            await asyncio.sleep(0)


async def test_a_command_goes_out_at_once_and_wakes_the_loop() -> None:
    fake = FakeController()
    runner = Runner(fake, Forever())
    runner.start()
    await until(lambda: runner.steps == 1)
    number = runner.post(Command(CommandKind.STOP))
    assert not fake.gate_open and fake.calls[-1] == "stop"  # before any further step
    assert not runner.handled(number)
    await until(lambda: runner.handled(number))
    assert fake.steps == 2
    await runner.close()


async def test_a_command_posted_during_a_step_waits_for_the_next_one() -> None:
    fake = FakeController()
    runner = Runner(fake, Forever())
    number = 0
    seen: list[bool] = []

    def during(_: FakeController) -> None:
        nonlocal number
        if fake.steps == 1:
            number = runner.post(Command(CommandKind.RELOAD))
        seen.append(runner.handled(number))

    fake.on_step = during
    runner.start()
    await until(lambda: runner.steps == 2)
    assert seen == [False, False]
    assert runner.handled(number)
    await runner.close()


async def test_close_stops_first_then_shuts_down_once() -> None:
    fake = FakeController()
    runner = Runner(fake, NoWait())
    runner.start()
    await until(lambda: fake.steps > 3)
    await asyncio.gather(runner.close(), runner.close())
    assert fake.shutdowns == 1
    assert fake.calls.index("stop") < fake.calls.index("shutdown")
    assert fake.calls[-1] == "shutdown"


async def test_a_failing_step_closes_the_gate_and_shuts_down() -> None:
    fake = FakeController()

    def fail(_: FakeController) -> None:
        raise RuntimeError("壞了")

    fake.on_step = fail
    runner = Runner(fake, NoWait())
    runner.start()
    await until(lambda: fake.shutdowns == 1)
    assert isinstance(runner.error, RuntimeError)
    assert fake.calls == ["step", "stop", "shutdown"]
    await runner.close()
    assert fake.shutdowns == 1


async def test_a_stuck_step_is_cancelled(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(runner_module, "STOP_WAIT_SEC", 0.01)

    class Stuck(FakeController):
        async def step(self) -> bool:
            self.calls.append("step")
            await asyncio.Event().wait()
            return True

    fake = Stuck()
    runner = Runner(fake, NoWait())
    runner.start()
    await until(lambda: "step" in fake.calls)
    await runner.close()
    assert fake.calls == ["step", "stop", "shutdown"]


async def test_a_stuck_shutdown_is_given_up_and_reported(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(runner_module, "SHUTDOWN_WAIT_SEC", 0.01)

    class Stuck(FakeController):
        async def shutdown(self) -> None:
            await asyncio.Event().wait()

    runner = Runner(Stuck(), NoWait())
    await runner.close()
    assert isinstance(runner.error, TimeoutError)


async def test_after_the_last_frame_only_a_command_steps() -> None:
    fake = FakeController(frames=2)
    runner = Runner(fake, NoWait())
    runner.start()
    await until(lambda: runner.ended)
    for _ in range(20):
        await asyncio.sleep(0)
    assert fake.steps == 2
    runner.post(Command(CommandKind.SELECT_SCENARIO, "low-hp"))
    await until(lambda: fake.steps == 3)
    await runner.close()


def test_real_time_leaves_out_the_time_of_a_step_and_does_not_burst() -> None:
    now = 0.0
    pacer = RealTime(0.1, lambda: now)
    assert pacer.delay() == pytest.approx(0.1)
    now = 0.13  # the step took 30 ms
    assert pacer.delay() == pytest.approx(0.07)
    now = 5.0  # a very long one
    assert pacer.delay() == 0
    assert pacer.delay() == pytest.approx(0.1)


def test_recorded_time() -> None:
    clock = ManualClock(1000)
    pacer = RecordedTime(clock, idle=0.1, longest=2.0)
    assert pacer.delay() == 0.1
    clock.advance(250)
    assert pacer.delay() == 0.25
    assert pacer.delay() == 0.1  # paused: the clock stands still
    clock.advance(60_000)
    assert pacer.delay() == 2.0
