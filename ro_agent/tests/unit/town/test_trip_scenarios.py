"""Trips and the features of one map in one run, from the first frame to the next fight; and each replays the same."""

from __future__ import annotations

from collections.abc import Callable
from pathlib import Path
from typing import Any

import pytest
from town_fakes import Tape

from ro_agent.behavior.planner import RulePlanner
from ro_agent.engine import controller
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, Mode, RunState
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_town import BOW, FIELD, SPARE, SPARE_BOW, TOWN, TownWorld
from ro_agent.sources.mock_trips import TRIPS
from ro_agent.sources.mock_world import JELLOPY, WHITE_POTION
from ro_agent.telemetry.format import load_recording
from ro_agent.telemetry.recorder import JsonlRecorder, RunInfo
from ro_agent.telemetry.replay_runner import ReplayParts, ReplayRun, Verdict


class Played:
    def __init__(self, scenario: str, recorder: Any = None, **more: Any) -> None:
        self.source = MockSource(scenario, seed=3)
        self.tape = Tape()
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=self.source.profile,
            run_id=scenario,
            mode=Mode.ACTIVE,
            recorder=recorder or self.tape,
            **more,
        )

    @property
    def world(self) -> TownWorld:
        world = self.source.world
        assert isinstance(world, TownWorld)
        return world

    async def begin(self) -> Played:
        await self.controller.start()
        self.controller.post(Command(CommandKind.START, None))
        return self

    async def until(self, done: Callable[[], bool], steps: int = 3_000) -> None:
        for _ in range(steps):
            assert await self.controller.step()
            view = self.controller.view()
            assert view.run_state is RunState.RUNNING, view.state_reason
            if done():
                return
        raise AssertionError(self.controller.view().decision)

    def kills(self) -> int:
        return self.controller.view().stats.kills

    def here(self, name: str) -> Callable[[], bool]:
        return lambda: self.world.me.map == name and self.world._goal is None

    async def fights_on(self) -> None:
        before = self.kills()
        await self.until(lambda: self.kills() > before)

    def did(self, kind: ActionKind) -> list[dict[str, Any]]:
        return [args for done, args in self.world.done if done is kind]


async def test_killed_made_ready_and_fighting_again() -> None:
    game = await Played("death-refit").begin()
    await game.until(game.here(TOWN))
    assert game.did(ActionKind.RESPAWN) == [{}]
    await game.until(game.here(FIELD))
    # Enough potions to go on with before, and still filled up: storage first, then the shop.
    assert game.world.has(WHITE_POTION) >= 19 and game.world.has_stored(WHITE_POTION) == 0
    assert len(game.did(ActionKind.SHOP_BUY)) == len(game.did(ActionKind.RESPAWN)) == 1
    await game.fights_on()
    assert game.controller.view().stats.deaths == 1


async def test_the_screens_are_told_which_part_of_the_trip_it_is() -> None:
    game = await Played("death-refit").begin()
    told: list[str] = []

    def back() -> bool:
        said = game.controller.view().errand
        if said is not None and (not told or told[-1] != said):
            told.append(said)
        return bool(told) and game.world.me.map == FIELD and game.world._goal is None

    await game.until(back)
    assert told == [f"復活後重新整備｜{part}" for part in ("存取倉庫", "買賣補給", "準備出發")]
    await game.fights_on()
    assert game.controller.view().errand is None


async def test_nothing_is_told_while_it_does_not_run() -> None:
    game = await Played("death-refit").begin()
    await game.until(lambda: game.controller.view().errand is not None)
    game.controller.post(Command(CommandKind.PAUSE))
    await game.controller.step()
    assert game.controller.view().errand is None


async def test_a_full_bag_behind_a_leader() -> None:
    game = await Played("leader-town").begin()
    await game.fights_on()
    assert game.world.me.map == FIELD
    await game.until(lambda: bool(game.did(ActionKind.SHOP_SELL)))
    # An unidentified thing is not sold, but stored.
    assert game.world.has_stored(SPARE_BOW) == 1 and game.world.has(JELLOPY) == 0
    # The leader went on meanwhile: to them, not to the hunting ground of the settings.
    await game.until(game.here(SPARE))
    goals = [i.args["map"] for _, i in game.tape.sent if i.kind is ActionKind.NAVIGATE]
    assert goals[-1] == SPARE and FIELD not in goals
    await game.fights_on()
    assert game.world.me.map == SPARE


async def test_a_spare_weapon_goes_before_a_trip() -> None:
    game = await Played("spare-weapon").begin()
    await game.until(lambda: bool(game.did(ActionKind.EQUIP)))
    worn = [i.item_id for i in game.world.bag if i.equipped and i.category == "equipment"]
    assert worn == [SPARE_BOW]
    await game.fights_on()
    assert game.did(ActionKind.REPAIR) == [] and game.did(ActionKind.NAVIGATE) == []
    assert game.world.me.map == FIELD


async def test_without_a_spare_the_weapon_is_repaired_in_town() -> None:
    game = await Played("broken-weapon").begin()
    await game.until(lambda: bool(game.did(ActionKind.REPAIR)))
    await game.until(game.here(FIELD))
    bow = next(i for i in game.world.bag if i.item_id == BOW)
    assert bow.equipped and not bow.damaged and len(game.did(ActionKind.REPAIR)) == 1
    await game.fights_on()


@pytest.mark.parametrize("name", [scenario.name for scenario in TRIPS])
async def test_each_replays_the_same(tmp_path: Path, monkeypatch: pytest.MonkeyPatch, name: str) -> None:
    source = MockSource(name)
    info = RunInfo(name, source.profile, source.kind, Mode.ACTIVE, 3)
    # Whether it is the same is asked, not how fast: nine hundred steps without a pause are more than a busy computer
    # writes down in the few seconds that are usual. Two limits stand one inside the other, and the shorter one counts.
    monkeypatch.setattr(controller, "RECORDER_CLOSE_SEC", 60.0)
    recorder = JsonlRecorder(tmp_path / f"{name}.jsonl", info, close_limit_s=60)
    game = await Played(name, recorder, local_minute=lambda: 600).begin()
    for _ in range(900):
        await game.controller.step()
    assert game.controller.view().run_state is RunState.RUNNING, game.controller.view().state_reason
    await game.controller.shutdown()
    assert recorder.status.complete and recorder.status.path is not None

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

    report = await ReplayRun(load_recording(recorder.status.path), factory).finish()
    assert report.verdict is Verdict.SAME, (report.differences, report.problems, report.violations)
    assert report.decisions_compared > 500
