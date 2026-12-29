"""The whole way from archer to hunter through the controller, with the shipped presets and quest data."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from quest_world import (
    ARENA,
    HUNTER,
    HUNTER_BOW,
    HUNTER_ID,
    NECKLACE,
    PRESETS,
    SETS,
    HunterWorld,
    standard,
    step_of,
)

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town import travel, warper
from ro_agent.behavior.town.places import Place
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.job_quests import is_gathering
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, Mode, RunState, SelfState
from ro_agent.engine.types import Quest as QuestLine
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import FIELD, JELLOPY, WING, new_item

PLAN = """
mode: active
home: 普隆德拉
server_features: { tw_warper: true }
lock_map: { map: prt_fild08, waypoints: [[155, 190], [175, 180]] }
combat: { auto_ammo: [箭矢] }
job_change: [{ to: 獵人 }]
safety: { on_death: respawn, keep_going: true }
"""


class Run:
    def __init__(self, folder: Path, change: Callable[[HunterWorld], None] | None = None, plan: str = PLAN) -> None:
        book = folder / "設定.yaml"
        lines = "".join(f"    {line}\n" for line in plan.strip().splitlines())
        book.write_text(f"plans:\n  小弓:\n{lines}", encoding="utf-8")
        self.loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)

        def build(world: Any) -> None:
            standard(world)
            if change is not None:
                change(world)

        self.source = MockSource(Scenario("hunter", "", build, self.loader.load("小弓"), HunterWorld), seed=5)
        self.reasons: list[str] = []
        self.maps: set[str] = set()
        self.controller = self._controller(self.source.profile)

    def _controller(self, profile: LoadedProfile) -> Controller:
        return Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=profile,
            run_id=f"hunter-{len(self.maps)}",
            mode=Mode.ACTIVE,
            loader=self.loader,
        )

    @property
    def world(self) -> HunterWorld:
        assert isinstance(self.source.world, HunterWorld)
        return self.source.world

    @property
    def profile(self) -> str:
        return self.controller.view().profile_name

    async def begin(self) -> Run:
        await self.controller.start()
        self.controller.post(Command(CommandKind.START, None))
        return self

    async def restart(self) -> None:
        """The program was closed, and is started again with the plan's own settings."""
        await self.controller.shutdown()
        self.source._closed = False
        # The game goes on meanwhile.
        self.source.set_running(True)
        for _ in range(20):
            await self.source.next_frame()
        self.controller = self._controller(self.loader.load("小弓"))
        await self.begin()

    async def until(self, done: Callable[[], bool], steps: int = 40_000) -> None:
        for _ in range(steps):
            assert await self.controller.step()
            self.maps.add(self.world.me.map or "")
            view = self.controller.view()
            reason = view.decision.reason if view.decision else ""
            if not self.reasons or self.reasons[-1] != reason:
                self.reasons.append(reason)
            if done():
                return
            assert view.run_state is RunState.RUNNING, (view.state_reason, self.reasons[-12:])
        me = self.world.me
        raise AssertionError((me.map, me.cell, me.job_id, self.world.quests, self.world.ended, self.reasons[-14:]))

    def hunts_again(self) -> bool:
        world = self.world
        return world.me.job_id == HUNTER_ID and world.me.map == FIELD and world._attacking is not None


def wants(number: int) -> Callable[[HunterWorld], None]:
    def change(world: HunterWorld) -> None:
        world.wanted = number

    return change


POOR = PLAN.replace("combat:", "items: { sell_others_below_zeny: 30000 }\ncombat:")


async def test_a_poor_archer_stores_the_materials_and_sells_the_rest(tmp_path: Path) -> None:
    """Before Job 50, with less money than the settings want: whatever may be asked for later is no way to get some."""
    wanted = [item for number in SETS for item in step_of(HUNTER, "gather", number).items]

    def poor(world: HunterWorld) -> None:
        for item in wanted:
            world.give(item.item, item.count)
            world.pays[item.item] = 10
        asked = {item.item for item in wanted}
        world.bag = [replace(i, category="material") if i.item_id in asked else i for i in world.bag]
        world.me = replace(world.me, job_level=40, zeny=5_000, weight=(world.me.max_weight or 0) * 7 // 10)

    run = await Run(tmp_path, poor, POOR).begin()
    await run.until(lambda: any(kind is ActionKind.SHOP_SELL for kind, _ in run.world.done))
    await run.until(lambda: run.world.me.map == FIELD)
    assert run.world.has(JELLOPY) + run.world.has_stored(JELLOPY) == 0
    for item in wanted:
        assert run.world.has(item.item) + run.world.has_stored(item.item) >= item.count, item.name


async def test_nobody_sets_out_for_a_far_guild_without_the_money_for_the_way_back(tmp_path: Path) -> None:
    """It went to Hugel with 854 Zeny and no butterfly wing, walked home from there, and was killed on the way."""

    def poor(world: HunterWorld) -> None:
        carries_all(world)
        world.me = replace(world.me, zeny=854)
        # Nothing to sell either, or that would be the money for the wing.
        world.bag = [item for item in world.bag if item.item_id != JELLOPY]

    run = await Run(tmp_path, poor).begin()
    hunted = False

    def far() -> bool:
        nonlocal hunted
        hunted = hunted or run.world._attacking is not None
        return "hugel" in run.maps

    await run.until(far)
    assert hunted and run.world.has(WING)


def carries_all(world: HunterWorld) -> None:
    """The materials are in the bag already, so that a test comes to the arena at once."""
    for item in step_of(HUNTER, "gather", world.wanted).items:
        world.give(item.item, item.count)


@pytest.mark.parametrize("number", SETS)
async def test_an_archer_becomes_a_hunter_and_hunts_on(tmp_path: Path, number: int) -> None:
    run = await Run(tmp_path, wants(number)).begin()
    await run.until(lambda: run.world.me.job_id == HUNTER_ID)
    assert run.world.ended == ["passed"]
    await run.until(run.hunts_again)
    assert run.profile == "小弓" and not is_gathering(run.profile)
    assert not run.world.has(NECKLACE)
    # What the guild gives is better than the plain bow, which is of no use any more.
    assert HUNTER_BOW in {item.item_id for item in run.world.bag if item.equipped}


async def test_what_the_storage_has_is_not_hunted_for(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        for at, item in enumerate(step_of(HUNTER, "gather", 4002).items):
            world.stored.append(new_item(40 + at, item.item, item.count))

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.has_quest(4009))
    assert not {"prt_sewb4", "pay_fild10", "mjolnir_03"} & run.maps


async def test_the_storage_is_looked_into_once_for_all_materials(tmp_path: Path) -> None:
    """Seen live: again after the first of three, with 0 Zeny for its fee."""

    def change(world: HunterWorld) -> None:
        world.me = replace(world.me, weight=300)

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.has_quest(4009))
    trips = [reason for reason in run.reasons if reason.startswith("準備回城") and "收集" in reason]
    assert ["倉庫" in reason for reason in trips] == [True, False, False]


async def test_a_new_step_of_the_training_route_is_no_second_look_into_the_storage(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        world.me = replace(world.me, base_level=61)

    route = "mode: active\nroute: 自動\njob_change: [{ to: 獵人 }]\nsafety: { on_death: respawn, keep_going: true }"
    run = await Run(tmp_path, change, route).begin()
    await run.until(lambda: run.world.has_quest(4002))
    run.world.me = replace(run.world.me, base_level=66)
    first = step_of(HUNTER, "gather", 4002).items[0]
    await run.until(lambda: any(b.item_id == first.item for b in run.world.bag))
    assert sum("先看倉庫" in reason and reason.startswith("準備回城") for reason in run.reasons) == 1


async def test_the_server_may_speak_english(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        carries_all(world)
        world.english = True
        world.unlucky = 1

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.me.job_id == HUNTER_ID)


async def test_a_failed_trial_is_done_again(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        carries_all(world)
        world.unlucky = 3

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.me.job_id == HUNTER_ID)
    assert run.world.ended == ["unlucky"] * 3 + ["passed"]


async def test_a_trial_that_never_works_ends_the_run_with_the_reason(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        carries_all(world)
        world.unlucky = 1_000

    run = await Run(tmp_path, change, PLAN.replace("keep_going: true", "keep_going: false")).begin()
    with pytest.raises(AssertionError, match="試煉連續 10 次沒有過"):
        await run.until(lambda: run.world.me.job_id == HUNTER_ID)
    assert len(run.world.ended) == 10


@pytest.mark.parametrize("where", ["prt_sewb4", ARENA])
async def test_a_death_on_the_way_is_no_end(tmp_path: Path, where: str) -> None:
    run = await Run(tmp_path, carries_all if where == ARENA else None).begin()
    await run.until(lambda: run.world.me.map == where and run.world._attacking is not None)
    run.world.die()
    await run.until(lambda: run.world.me.job_id == HUNTER_ID)
    assert run.world.ended[-1] == "passed"


@pytest.mark.parametrize("stage", ["exam", "gather", "waiting", "arena", "necklace"])
@pytest.mark.parametrize("how", ["reconnect", "restart"])
async def test_it_goes_on_from_where_it_was(tmp_path: Path, stage: str, how: str) -> None:
    run = await Run(tmp_path, None if stage == "gather" else carries_all).begin()
    world = run.world
    at = {
        "exam": lambda: world.has_quest(4000),
        "gather": lambda: world.has(928) == 2,
        "waiting": lambda: world.me.map == ARENA and world.has_quest(4011),
        "arena": lambda: world.fallen == 2,
        "necklace": lambda: world.has_quest(4013),
    }[stage]
    await run.until(at)
    if how == "restart":
        await run.restart()
    else:
        world.break_connection()
        for _ in range(20):
            await run.controller.step()
        world.login_again()
        await run.controller.step()
        run.controller.post(Command(CommandKind.START, None))
        await run.controller.step()
    await run.until(lambda: world.me.job_id == HUNTER_ID)
    await run.until(run.hunts_again)


async def test_points_are_spent_before_the_guild_is_asked(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        world.skill_points = 3

    run = await Run(tmp_path, change, PLAN.replace("keep_going: true", "keep_going: false")).begin()
    with pytest.raises(AssertionError, match="還有 3 點沒有設定要點什麼"):
        await run.until(lambda: run.world.me.job_id == HUNTER_ID, 2_000)
    assert not run.world.quests


async def test_a_quest_that_does_not_work_out_is_put_off_and_the_hunt_goes_on(tmp_path: Path) -> None:
    """Seen live: 267 seconds in town, and it would have been all night, for points that only the player spends."""

    def change(world: HunterWorld) -> None:
        world.skill_points = 3

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.me.map == FIELD and run.world._attacking is not None)
    assert any("先不做" in reason and "還有 3 點沒有設定要點什麼" in reason for reason in run.reasons)
    assert not run.world.quests
    # The player has seen to it.
    run.world.skill_points = 0
    await run.until(lambda: run.world.me.job_id == HUNTER_ID, 80_000)


async def test_nothing_begins_below_job_50(tmp_path: Path) -> None:
    def change(world: HunterWorld) -> None:
        world.me = replace(world.me, job_level=49)

    run = await Run(tmp_path, change).begin()
    await run.until(lambda: run.world.me.map == FIELD and run.world._attacking is not None)
    for _ in range(3_000):
        await run.controller.step()
    # A better bow is bought in Payon.
    assert not run.world.quests and run.maps <= {FIELD, "prontera", "prt_in", "payon", "payon_in01"}


@pytest.mark.parametrize(
    ("zeny", "to", "quest", "fare"),
    # The road to the warper stands for all that leads out: from him every way is free.
    [
        (3_128, warper.PLACE, 4012, 2_000),
        (1_250, warper.PLACE, 4012, 1_250),
        (1_100, warper.PLACE, 4012, 1_100),
        (3_128, Place("geffen", (120, 60)), 4012, 964),
        (3_128, warper.PLACE, None, 1_828),
    ],
)
def test_the_kept_fare_is_there_to_be_spent(tmp_path: Path, zeny: int, to: Place, quest: int | None, fare: int) -> None:
    """Seen live: an archer had passed the trial in Payon, where the quest had saved it, and walked round by Morroc to
    the warper for three minutes with 3,128 Zeny, for the 1,200 for the Kafra were kept, and half of the rest too."""
    profile = Run(tmp_path, plan=PLAN + "town_service: { max_fare: 2000 }\n").source.profile
    frame = SimpleNamespace(
        now_ms=0, quests=(QuestLine(quest),) if quest else (), unread=(), bag=(), pay_once=None, pay_left=None
    )
    s: Any = SimpleNamespace(
        now=0,
        known={},
        quest=None,
        profile=profile,
        config=profile.settings.config,
        context=SimpleNamespace(counters={}),
        memory=Memory(),
        me=SelfState(map="payon", job_id=3, job_level=50, base_level=78, zeny=zeny),
        frame=frame,
        here="payon",
        no_bow=False,
        trade_in_doubt=False,
        skip=lambda *_: None,
        where=lambda *_: None,
    )
    assert travel.fare(s, to) == fare
