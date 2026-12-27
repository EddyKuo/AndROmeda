"""A recorded trip decides the same again, frame by frame, and nothing private is in the file."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

import pytest
from town_fakes import Town

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine.controller import Controller
from ro_agent.engine.types import ActionKind, Mode, Quest, SourceKind
from ro_agent.sources.mock_town import FIELD, TOWN, Page, Script, TownWorld, demo_profile
from ro_agent.telemetry.format import load_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts, ReplayRun, Verdict

OWN = "風鷹艾迪"


def personal(world: TownWorld) -> Script:
    yield Page("next", f"{OWN}，歡迎光臨。")
    yield Page("menu", "需要什麼服務呢？", ("使用倉庫", f"送信給{OWN}"))
    yield Page("close", "我來為您開啟倉庫。")
    world.open_storage()


def world_of_one(world: TownWorld) -> None:
    world.me = replace(world.me, name=OWN)
    world.npcs[0].talk = personal
    world.quests = [Quest(60_001, "清除波利", True)]


@pytest.mark.parametrize("broken", [False, True])
async def test_a_trip_replays_the_same(tmp_path: Path, broken: bool) -> None:
    minute = [23 * 60]
    settings = demo_profile(
        break_schedule=[{"start": "23:30", "end": "07:00"}],
        quest_goals=[{"quest": 60_001, "auto_turn_in": True, "npc": f"{TOWN} 160 34", "options": ["回報任務"]}],
    )
    recorder = JsonlRecorder(tmp_path / "trip.jsonl", RunInfo("town", settings, SourceKind.MOCK, Mode.ACTIVE, 7))
    town = Town(world_of_one, profile=settings, recorder=recorder, local_minute=lambda: minute[0])
    if broken:
        town.world.breaks_at = (ActionKind.SHOP_BUY, "after")
    await town.begin()

    async def through(until_map: str) -> None:
        for _ in range(3_000):
            assert await town.controller.step()
            if town.why.startswith("連線中斷"):
                town.world.reconnect()
                await town.controller.step()
                town.go_on()
            if town.world.me.map == until_map and town.world._goal is None:
                return
        raise AssertionError(f"{town.why}: {town.controller.view().decision}")

    await through(TOWN)
    await through(FIELD)
    minute[0] = 23 * 60 + 40
    await through(TOWN)
    for _ in range(100):
        await town.controller.step()
    assert town.world.me.sitting
    minute[0] = 8 * 60
    await through(FIELD)
    assert town.world.quests == []
    await town.controller.shutdown()

    assert recorder.status.path is not None and recorder.status.complete
    recording = load_recording(recorder.status.path)
    assert OWN not in repr(recording)

    def factory(parts: ReplayParts) -> Controller:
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

    report = await ReplayRun(recording, factory).finish()
    assert report.verdict is Verdict.SAME, (report.differences, report.problems, report.violations)
    assert report.decisions_compared > 300
