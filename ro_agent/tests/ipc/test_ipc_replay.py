"""What was decided live must come out again from the recording alone: everything a decision hangs on is in it."""

from __future__ import annotations

import asyncio
from collections.abc import Callable
from pathlib import Path
from typing import Any

from engine_fakes import command, profile
from fake_host import FakeHost, Operation, monster

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import CommandKind
from ro_agent.engine.types import ActionKind, Mode, RunState, SourceKind
from ro_agent.sources.live import connect_live
from ro_agent.telemetry.format import load_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts, ReplayRun, Verdict

SETTINGS: dict[str, Any] = {
    "recovery_items": [{"item": "白色藥水", "hp_below": "50%"}],
    "lock_map": {"attack_mode": "active"},
}


class Loader:
    def __init__(self, settings: LoadedProfile) -> None:
        self.settings = settings

    def load(self, name: str | None) -> LoadedProfile:
        return self.settings

    def names(self) -> tuple[str, ...]:
        return (self.settings.name,)


async def test_a_live_run_replays_the_same(tmp_path: Path) -> None:
    settings = profile(SETTINGS)
    path = tmp_path / "run.jsonl"
    async with FakeHost(allow_active=True) as host:
        host.on_submit = _play(host)
        link = await connect_live(host.info(), reconnect=host.reconnect)
        clock = link.source.clock
        recorder = JsonlRecorder(path, RunInfo("run", settings, SourceKind.LIVE, Mode.ACTIVE, 0, clock.now_ms()))
        controller = Controller(
            source=link.source,
            sink=link.sink,
            planner=RulePlanner(),
            profile=settings,
            run_id="run",
            loader=Loader(profile({**SETTINGS, "loot": {"mode": "none"}})),
            recorder=recorder,
            mode=Mode.ACTIVE,
        )
        await controller.start()

        async def until(seen: Callable[[], object], steps: int = 60) -> None:
            for _ in range(steps):
                if seen():
                    return
                await asyncio.wait_for(controller.step(), 5)
            raise AssertionError(f"{controller.view().state_reason} {controller.view().log[-8:]}")

        def running() -> bool:
            return controller.view().run_state is RunState.RUNNING

        controller.post(command(CommandKind.START))
        await until(running)
        host.patch("self", hp=400)
        await until(lambda: "use_item" in _kinds(host))
        host.put("units", "50:81", monster(104, 100, hp=50, maxHp=50, engagedByOthers=False))
        await until(lambda: "attack" in _kinds(host))

        # Slow answers, lost answers, a new map, new settings, a broken connection and the player's own hand.
        host.upset("query.path", "slow", sec=0.2)
        host.put("units", "51:81", monster(98, 103, engagedByOthers=False))
        host.upset("action.submit", "silent")
        host.patch("self", hp=300)
        await until(lambda: len(host.operations) >= 4, 80)
        controller.post(command(CommandKind.RELOAD))
        await until(lambda: host.profile_epoch >= 4)
        host.change_map("prontera", expected=True)
        for _ in range(4):
            await controller.step()
        host.takeover()
        await until(lambda: not running())
        controller.post(command(CommandKind.START))
        await until(running)
        host.generation += 1
        await host.disconnect()
        await until(lambda: not running())
        await until(lambda: host.accepted == 2 and controller.view().connected)
        controller.post(command(CommandKind.START))
        await until(running)
        for _ in range(4):
            await controller.step()
        await controller.shutdown()
        assert max(host.carried_out.values()) == 1

    def build(parts: ReplayParts) -> Controller:
        return Controller(
            source=parts.source,
            sink=parts.sink,
            planner=RulePlanner(),
            profile=parts.profile,
            run_id=parts.run_id,
            loader=parts.loader,
            recorder=parts.recorder,
            mode=parts.mode,
        )

    recording = load_recording(path)
    report = await ReplayRun(recording, build).finish()
    assert (report.verdict, report.differences, report.violations) == (Verdict.SAME, (), ())
    assert report.submissions_recorded == report.submissions_replayed >= 4
    assert report.decisions_compared >= 20


def _kinds(host: FakeHost) -> set[str]:
    return {operation.summary["kind"] for operation in host.operations.values()}


def _play(host: FakeHost) -> Callable[[Operation], str]:
    def on_submit(operation: Operation) -> str:
        if operation.summary["kind"] == ActionKind.USE_ITEM:
            host.patch("self", hp=1000)
        return "Confirmed"

    return on_submit
