"""The hunt for a piece on the list of gear, from the settings of the player to the way back (config/gear_goals.py)."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from pathlib import Path

import pytest
from quest_world import PRESETS, warper

from ro_agent.behavior.job_quest import pieces
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.town import gear_goals
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.gear_goals import read
from ro_agent.config.job_quests import is_gathering
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Cell, Frame, Mode, RunState, SkillState, SkillTarget
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    CATEGORIES,
    FIELD,
    KAFRA,
    NAMES,
    PLACES,
    TOWN,
    WARPER,
    WEIGHTS,
    WING,
    Npc,
    TownWorld,
    kafra,
    new_item,
)
from ro_agent.sources.mock_town import standard as town_with_fields
from ro_agent.sources.mock_world import Monster

RANGER, BOW, ELVEN_BOW, RED_POTION = 4056, 1714, 1746, 501
GOALS = read(PRESETS)
(PIECE,) = [piece for piece in GOALS.pieces.values() if piece.piece == ELVEN_BOW]
((PLACE,),) = [item.places for item in PIECE.steps[0].items]
PLAN = """plans:
  大弓:
    mode: active
    home: 普隆德拉
    # The bow is on the list for some styles only, and is not taken when the plan names none.
    build: 弓箭
    route: {route}
    server_features: {{ tw_warper: true, drop_rate: {rate} }}
    safety: {{ on_death: respawn, keep_going: true }}
{more}
"""


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in {BOW: "角弓", ELVEN_BOW: "小精靈弓"}.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, 100)
        monkeypatch.setitem(CATEGORIES, item_id, "equipment")
        monkeypatch.setitem(PLACES, item_id, 34)


@dataclass
class PieceWorld(TownWorld):
    been: set[str] = field(default_factory=set)
    # So many of them carry nothing.
    empty: int = 3

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.been.add(name)
        if name == PLACE.map:
            for n in range(3):
                self.add(Monster(700 + n, PLACE.hunt[0][0], PLACE.hunt[0][1], (cell[0] + 3 + n, cell[1] + 4)))
        elif name != TOWN:
            self.add(Monster(790, 1002, "波利", (cell[0] - 4, cell[1] - 4), hp=60, bite=(0, 0)))

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        return replace(seen, self=replace(seen.self, attack_range=10))

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if monster.hp <= 0 and monster.class_id == PLACE.hunt[0][0]:
            self.empty -= 1
            if self.empty < 0:
                self._item_seq += 1
                more = replace(self.ground[-1], key=f"drop:{self._item_seq}", item_id=ELVEN_BOW, name="小精靈弓")
                self.ground.append(replace(more, amount=1, category="equipment"))


def build(world: TownWorld) -> None:
    town_with_fields(world)
    world.prices |= {WING: 300, RED_POTION: 10}
    dealer = next(npc for npc in world.npcs if npc.shop)
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (152, 326), kafra),
        Npc(KAFRA + 5_000, "卡普拉 職員", TOWN, (151, 29), kafra),
        dealer,
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
    ]
    world.me = replace(
        world.me, job_id=RANGER, job_name="遊俠", base_level=110, job_level=40, zeny=1_000_000, max_weight=30_000
    )
    world.me = replace(world.me, hp=9_000, max_hp=9_000)
    world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]
    world.bag = [item for item in world.bag if item.category != "equipment"]
    world.bag.append(replace(new_item(60, BOW, 1, equipped=True), refine=0, cards=(), options=0, identified=True))


class Run:
    def __init__(
        self,
        folder: Path,
        change: Callable[[PieceWorld], None] = lambda world: None,
        rate: float = 30,
        more: str = "",
        route: str = "自動",
    ) -> None:
        def made(world: TownWorld) -> None:
            assert isinstance(world, PieceWorld)
            build(world)
            change(world)

        book = folder / "設定.yaml"
        book.write_text(PLAN.format(rate=rate, more=more, route=route), encoding="utf-8")
        load = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)
        self.source = MockSource(Scenario("piece", "", made, load.load("大弓"), PieceWorld), seed=5)
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=self.source.profile,
            run_id="piece",
            mode=Mode.ACTIVE,
            loader=load,
        )
        self.reasons: list[str] = []
        self.hunted = False

    @property
    def world(self) -> PieceWorld:
        assert isinstance(self.source.world, PieceWorld)
        return self.source.world

    @property
    def hunts(self) -> bool:
        return is_gathering(name := self.controller.view().profile_name) and PIECE.name in name

    async def until(self, done: Callable[[], bool], steps: int = 40_000) -> None:
        if self.controller.view().run_state is not RunState.RUNNING:
            await self.controller.start()
            self.controller.post(Command(CommandKind.START, None))
        for _ in range(steps):
            assert await self.controller.step()
            self.hunted = self.hunted or self.hunts
            view = self.controller.view()
            reason = view.decision.reason if view.decision else ""
            if not self.reasons or self.reasons[-1] != reason:
                self.reasons.append(reason)
            if done():
                return
            assert view.run_state is RunState.RUNNING, (view.state_reason, self.reasons[-12:])
        raise AssertionError((self.world.me.map, self.world.me.cell, self.world.bag, self.reasons[-20:]))


GEAR = "    items: { gear: { enabled: true }, craft_arrows: { enabled: false } }\n    town_service: { gear_shops: [] }"


async def test_from_the_hunt_to_the_bow_in_the_hand_and_back(tmp_path: Path) -> None:
    run = Run(tmp_path, more=GEAR)
    await run.until(lambda: run.hunts)
    await run.until(lambda: any(item.item_id == ELVEN_BOW and item.equipped for item in run.world.bag))
    assert PLACE.map in run.world.been
    await run.until(lambda: not run.hunts and run.world.me.map not in (TOWN, FIELD))
    assert run.world.has(ELVEN_BOW) == 1


async def test_after_so_long_without_it_the_training_goes_on(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(gear_goals, "most_ms", lambda s, way: 10 * pieces.MINUTE)
    run = Run(tmp_path, lambda world: setattr(world, "empty", 10_000), rate=1_000, more=GEAR)
    await run.until(lambda: run.hunts)
    await run.until(lambda: not run.hunts)
    await run.until(lambda: run.world.me.map not in (TOWN, FIELD))
    run.hunted = False
    await run.until(lambda: run.world.now_ms > 1_500_000)
    assert not run.hunted


async def test_nobody_leaves_the_map_that_a_plan_without_a_route_has_locked(tmp_path: Path) -> None:
    """The plans from before the routes: a ranger of 150 went away for a hat, 4 hours."""
    run = Run(tmp_path, more=GEAR + "\n    lock_map: { map: prt_fild08 }", route='""')
    await run.until(lambda: run.controller.view().stats.kills >= 5)
    assert not run.hunted and run.source.profile.training is None


@pytest.mark.parametrize(
    ("more", "route"),
    [
        (GEAR.replace("enabled: true", "enabled: false", 1), "自動"),
        (GEAR.replace("enabled: true", "enabled: true, goals: false", 1), "自動"),
        # Who asks for one map does not find us on another.
        (GEAR, "單地圖練功"),
    ],
)
async def test_nobody_hunts_without_the_list_or_away_from_the_map_of_the_player(
    tmp_path: Path, more: str, route: str
) -> None:
    run = Run(tmp_path, more=more, route=route)
    await run.until(lambda: run.world.now_ms > 300_000)
    assert not run.hunted
