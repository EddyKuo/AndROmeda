"""The quest for Arrow Crafting: when it is begun, how it is done, and when it is left alone."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from pathlib import Path

import pytest
from quest_world import ARCHER, HUNTER_ID, PRESETS, warper

from ro_agent.behavior.job_quest import lessons
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import goods
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.job_quests import gather_name, is_gathering, read_for_skills
from ro_agent.config.loader import FileProfileLoader
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import Cell, Frame, Mode, RunState, SkillState, SkillTarget
from ro_agent.rules.arrow_table import CRAFTS
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import (
    CRAFTING,
    FIELD,
    KAFRA,
    NAMES,
    TOWN,
    WARPER,
    WEIGHTS,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    kafra,
    new_item,
)
from ro_agent.sources.mock_town import standard as town_with_fields
from ro_agent.sources.mock_world import Monster

LESSON = read_for_skills(PRESETS)["製作箭矢"]
MATERIALS = {item.item: item for step in LESSON.steps for item in step.items}
RED_POTION, TRUNK, ROBERTO = 501, 1019, ("moc_ruins", (118, 99))
# Of the training route at this level.
GROUND = "cmd_fild04"
NAMES |= {number: item.name for number, item in MATERIALS.items() if number not in NAMES}
WEIGHTS |= {number: 10 for number in MATERIALS if number not in WEIGHTS}
PLAN = """plans:
  小弓:
    mode: active
    home: 普隆德拉
    route: {route}
    server_features: {{ tw_warper: true }}
    safety: {{ on_death: respawn, keep_going: true }}
{more}
"""
LEARNED = SkillState(CRAFTING, 1, SkillTarget.SELF, "製作箭矢", 10, 0, 0, cast_ms=0, ready_at_ms=0)


@dataclass
class LessonWorld(TownWorld):
    been: set[str] = field(default_factory=set)
    learned: int = 0
    # Nothing falls to us.
    barren: bool = False

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.been.add(name)
        here = {mob for item in MATERIALS.values() for p in item.places if p.map == name for mob, _ in p.hunt}
        for at, mob in enumerate(sorted(here)):
            for n in range(3):
                self.add(Monster(700 + 10 * at + n, mob, f"怪{mob}", (cell[0] + 3 + n, cell[1] + 4 + at)))
        if name != TOWN:
            self.add(Monster(790, 1002, "波利", (cell[0] - 4, cell[1] - 4), hp=60, bite=(0, 0)))

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        return replace(seen, self=replace(seen.self, attack_range=10))

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        for item in MATERIALS.values():
            here = any(p.map == self.me.map and monster.class_id in dict(p.hunt) for p in item.places)
            if monster.hp <= 0 and here and not self.barren:
                self._item_seq += 1
                more = replace(
                    self.ground[-1], key=f"drop:{self._item_seq}", item_id=item.item, name=item.name, amount=5
                )
                self.ground.append(more)


def roberto(world: TownWorld) -> Script:
    assert isinstance(world, LessonWorld)
    if any(world.has(item.item) < item.count for item in MATERIALS.values()):
        yield Page("close", "孤單好可憐喔～")
        return
    yield Page("next", "你帶來了！")
    for item in MATERIALS.values():
        world._take(item.item, item.count)
    world.skills.append(LEARNED)
    world.learned += 1
    yield Page("close", "以後不用擔心沒有箭了。")


def build(world: TownWorld) -> None:
    town_with_fields(world)
    world.prices |= {WING: 300, RED_POTION: 10}
    dealer = next(npc for npc in world.npcs if npc.shop)
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (152, 326), kafra),
        Npc(KAFRA + 5_000, "卡普拉 職員", TOWN, (151, 29), kafra),
        dealer,
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
        Npc(601, "爵 納利", *ROBERTO, roberto),
    ]
    world.links[TOWN] |= {"moc_ruins": (100, 100)}
    world.me = replace(
        world.me, job_id=ARCHER, job_name="弓箭手", base_level=55, job_level=40, zeny=1_000_000, max_weight=30_000
    )
    world.me = replace(world.me, hp=5_000, max_hp=5_000)
    world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]


def loader(folder: Path, route: str = "自動", more: str = "") -> FileProfileLoader:
    book = folder / "設定.yaml"
    book.write_text(PLAN.format(route=route, more=more), encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)


class Run:
    def __init__(
        self, folder: Path, change: Callable[[LessonWorld], None] = lambda world: None, route: str = "自動"
    ) -> None:
        def made(world: TownWorld) -> None:
            assert isinstance(world, LessonWorld)
            build(world)
            change(world)

        load = loader(folder, route)
        self.source = MockSource(Scenario("lesson", "", made, load.load("小弓"), LessonWorld), seed=5)
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=RulePlanner(),
            profile=self.source.profile,
            run_id="lesson",
            mode=Mode.ACTIVE,
            loader=load,
        )
        self.reasons: list[str] = []

    @property
    def world(self) -> LessonWorld:
        assert isinstance(self.source.world, LessonWorld)
        return self.source.world

    async def until(self, done: Callable[[], bool], steps: int = 40_000) -> None:
        if self.controller.view().run_state is not RunState.RUNNING:
            await self.controller.start()
            self.controller.post(Command(CommandKind.START, None))
        for _ in range(steps):
            assert await self.controller.step()
            view = self.controller.view()
            reason = view.decision.reason if view.decision else ""
            if not self.reasons or self.reasons[-1] != reason:
                self.reasons.append(reason)
            if done():
                return
            assert view.run_state is RunState.RUNNING, (view.state_reason, self.reasons[-12:])
        raise AssertionError((self.world.me.map, self.world.me.cell, self.world.bag, self.reasons[-20:]))


async def test_from_the_first_material_to_the_hunt_afterwards(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.until(lambda: run.world.learned == 1)
    assert {"pay_fild01", "pay_fild08", "pay_fild06", "pay_fild10"} <= run.world.been
    await run.until(lambda: run.world.me.map == GROUND)
    assert run.world.learned == 1 and not is_gathering(run.controller.view().profile_name)


@pytest.mark.parametrize("route", ["自動", GROUND])
async def test_with_all_of_it_in_the_storage_only_the_way(tmp_path: Path, route: str) -> None:
    def stored(world: LessonWorld) -> None:
        world.stored += [new_item(50 + at, item.item, item.count) for at, item in enumerate(MATERIALS.values())]

    run = Run(tmp_path, stored, route)
    await run.until(lambda: run.world.learned == 1)
    assert not run.world.been & {"pay_fild01", "pay_fild08", "pay_fild06", "pay_fild10"}


async def test_where_nothing_falls_the_training_goes_on(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(lessons, "MOST_MS", 10 * lessons.MINUTE)
    run = Run(tmp_path, lambda world: setattr(world, "barren", True))
    await run.until(lambda: is_gathering(run.controller.view().profile_name))
    await run.until(lambda: not is_gathering(run.controller.view().profile_name))
    await run.until(lambda: run.world.me.map == GROUND)
    run.world.been.clear()
    await run.until(lambda: run.world.now_ms > 1_200_000)
    assert not run.world.learned and not run.world.been & {"pay_fild01", "pay_fild10"}


def seen(folder: Path, change: Callable[[LessonWorld], None], route: str = "自動", more: str = "") -> Situation:
    world = LessonWorld(1_000_000, 1)
    build(world)
    world.enter(TOWN, (150, 180), expected=True)
    change(world)
    profile = loader(folder, route, more).load("小弓")
    return Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)


def nothing(world: LessonWorld) -> None:
    pass


def me(**changes: object) -> Callable[[LessonWorld], None]:
    def change(world: LessonWorld) -> None:
        world.me = replace(world.me, **changes)  # type: ignore[arg-type]

    return change


@pytest.mark.parametrize(
    ("change", "wanted"),
    [
        (nothing, True),
        (me(job_level=29), False),
        (me(base_level=49), False),
        # A hunter is taught at any job level, and so is a windhawk.
        (me(job_id=HUNTER_ID, job_level=5), True),
        (me(job_id=4257, base_level=210), True),
        (me(job_id=7), False),
        (lambda world: world.skills.append(LEARNED), False),
    ],
)
def test_who_can_be_taught(tmp_path: Path, change: Callable[[LessonWorld], None], wanted: bool) -> None:
    s = seen(tmp_path, change)
    quest = lessons.missing(s)
    assert (quest is not None and lessons._may_be_taught(s, quest)) is wanted


def test_not_when_it_is_off(tmp_path: Path) -> None:
    s = seen(tmp_path, nothing, more="    items: { craft_arrows: { enabled: false } }")
    assert not s.profile.skill_quests and lessons.current(s) is None and not lessons.reserve(s)


def test_a_map_that_the_player_names_is_not_left_for_the_materials(tmp_path: Path) -> None:
    s = seen(tmp_path, nothing, "prt_fild08")
    s.memory.town.stored = {907: 20, 921: 7, 906: 41, TRUNK: 12}
    assert lessons.reserve(s) and lessons.current(s) is None
    assert not lessons._has_all(s)
    s.memory.town.stored[TRUNK] = 13
    assert lessons._has_all(s)


def test_shortly_before_the_rebirth_it_is_left(tmp_path: Path) -> None:
    more = "    job_change: [{ to: 弓箭手 }, { to: 獵人 }, { to: 轉生 }]"
    for level, wanted in ((60, True), (90, False)):
        s = seen(tmp_path, me(job_id=HUNTER_ID, base_level=level), more=more)
        quest = lessons.missing(s)
        assert quest is not None and lessons._may_be_taught(s, quest) is wanted


def test_what_he_asks_for_is_kept_from_the_first_job_on(tmp_path: Path) -> None:
    def loot(world: LessonWorld) -> None:
        world.bag.append(new_item(60, TRUNK, 20))
        world.me = replace(world.me, base_level=20, job_level=10)

    s = seen(tmp_path, loot)
    assert lessons.reserve(s) == {907: 20, 921: 7, 906: 41, TRUNK: 13}
    # And no more than that.
    assert [move.amount for move in goods._spare(s) if move.item.item_id == TRUNK] == [7]


def test_the_settings_for_each_place_load_and_go_into_a_recording(tmp_path: Path) -> None:
    load = loader(tmp_path)
    for step in LESSON.steps:
        for item in step.items:
            for number, place in enumerate(item.places):
                name = gather_name("小弓", LESSON, step, item, number)
                profile = load.load(name)
                assert is_gathering(name) and profile.name == name
                assert profile.settings.config.lock_map.map == place.map
    profile = load.load("小弓")
    assert type(profile).from_snapshot(profile.to_snapshot()).skill_quests == profile.skill_quests
    assert LESSON.skill == CRAFTING and TRUNK in CRAFTS
