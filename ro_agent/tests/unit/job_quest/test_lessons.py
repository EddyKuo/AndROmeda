"""The quests for Arrow Crafting and Crazy Uproar: when they are begun, how they are done, and when they are left
alone."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from pathlib import Path

import pytest
from quest_world import ARCHER, HUNTER_ID, PRESETS, warper

from ro_agent.behavior.job_quest import lessons, untaught
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import storing
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.job_quests import JobQuest, Material, gather_name, is_gathering, read_for_skills
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.routes import read as read_routes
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

LESSON, UPROAR = (read_for_skills(PRESETS)[name] for name in ("製作箭矢", "大聲吶喊"))


def asked_for(quest: JobQuest) -> dict[int, Material]:
    return {item.item: item for step in quest.steps for item in step.items}


MATERIALS = asked_for(LESSON)
MERCHANT, BLACKSMITH = 5, 10
JUICE, SPORES, PEARL, AXE = 532, 921, 722, 1360
NECKO, JEWELER = ("alberta", (83, 96)), ("morocc", (166, 54))
RED_POTION, TRUNK, ROBERTO = 501, 1019, ("moc_ruins", (118, 99))
# Of the training route at this level.
GROUND = next(step.map for way in read_routes(PRESETS) if way.key == "bow" for step in way.steps if step.high > 55)
NAMES |= {number: item.name for q in (LESSON, UPROAR) for number, item in asked_for(q).items() if number not in NAMES}
WEIGHTS |= {number: 10 for number in (*MATERIALS, *asked_for(UPROAR)) if number not in WEIGHTS}
NAMES[AXE], WEIGHTS[AXE] = "雙手斧", 2_500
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
    lesson: JobQuest = LESSON

    @property
    def wanted(self) -> dict[int, Material]:
        return asked_for(self.lesson)

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.been.add(name)
        here = {mob for item in self.wanted.values() for p in item.places if p.map == name for mob, _ in p.hunt}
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
        for item in self.wanted.values():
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
        self,
        folder: Path,
        change: Callable[[LessonWorld], None] = lambda world: None,
        route: str = "自動",
        more: str = "",
        kind: type[LessonWorld] = LessonWorld,
    ) -> None:
        def made(world: TownWorld) -> None:
            assert isinstance(world, LessonWorld)
            build(world)
            change(world)

        load = loader(folder, route, more)
        self.source = MockSource(Scenario("lesson", "", made, load.load("小弓"), kind), seed=5)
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


def necko(world: TownWorld) -> Script:
    assert isinstance(world, LessonWorld)
    if any(world.has(item.item) < item.count for item in world.wanted.values()):
        yield Page("close", "等你準備好再來！")
        return
    if (yield Page("menu", "要學「大聲吶喊」嗎？", ("要！！！！", "不要。", "那是什麼？"))) == 0:
        for item in world.wanted.values():
            world._take(item.item, item.count)
        world.skills.append(SkillState(UPROAR.skill, 1, SkillTarget.SELF, UPROAR.name, 8, 0, 0))
        world.learned += 1
        yield Page("close", "你學會「大聲吶喊」了！！")


def a_smith(world: LessonWorld) -> None:
    world.lesson = UPROAR
    world.me = replace(world.me, job_id=BLACKSMITH, job_name="鐵匠", base_level=70, job_level=20, zeny=60_000)
    world.npcs += [Npc(602, "內寇", *NECKO, necko), Npc(603, "寶石商人", *JEWELER, shop=True)]
    world.prices[PEARL] = 6_000
    world.links[TOWN] |= {"alberta": (100, 100), "morocc": (150, 100)}
    world.bag.append(new_item(70, AXE, 1, equipped=True))


async def test_a_smith_buys_the_pearls_and_learns_to_shout(tmp_path: Path) -> None:
    """At x1 a Blacksmith goes from 70 to 99 in some eighty hours, and shouts for a seventh more damage all the time."""
    run = Run(tmp_path, a_smith)
    await run.until(lambda: run.world.learned == 1)
    assert {"um_fild02", "pay_fild08"} <= run.world.been
    assert (run.world.me.zeny or 0) < 60_000 - 7 * 5_000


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

    # The shop with the better bow is not in this world.
    run = Run(tmp_path, stored, route, more="    items: { gear: { goals: false } }")
    await run.until(lambda: run.world.learned == 1)
    assert not run.world.been & {"pay_fild01", "pay_fild08", "pay_fild06", "pay_fild10"}


async def test_the_potion_for_the_lesson_is_not_drunk(tmp_path: Path) -> None:
    """Seen live: bought for him, drunk at 65 % HP by the usual settings, and bought again, 13 times."""

    def hurt(world: LessonWorld) -> None:
        world._take(RED_POTION, world.has(RED_POTION))
        rest = [item for item in MATERIALS.values() if item.item != RED_POTION]
        world.bag += [new_item(50 + at, item.item, item.count) for at, item in enumerate(rest)]
        world.me = replace(world.me, max_hp=20_000, hp=13_000)

    run = Run(tmp_path, hurt, more="    items: { gear: { goals: false } }")
    await run.until(lambda: run.world.learned == 1)
    assert len([why for why in run.reasons if why == "買補給"]) <= 2, run.reasons


async def test_where_nothing_falls_the_training_goes_on(tmp_path: Path) -> None:
    run = Run(tmp_path, lambda world: setattr(world, "barren", True), more="    job_quests: { skill_max_min: 10 }")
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


def on_the_way(s: Situation) -> Situation:
    """Without a route the step of it need not be loaded first."""
    return replace(s, context=replace(s.context, profile=replace(s.profile, training=None)))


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
    quest = untaught.missing(s)
    assert (quest is not None and lessons._may_be_taught(s, quest)) is wanted


def test_not_when_it_is_off(tmp_path: Path) -> None:
    s = seen(tmp_path, nothing, more="    items: { craft_arrows: { enabled: false } }")
    assert LESSON.name not in s.profile.skill_quests and lessons.find(s) is None and not untaught.reserve(s)


def test_a_map_that_the_player_names_is_not_left_for_the_materials(tmp_path: Path) -> None:
    s = seen(tmp_path, nothing, "prt_fild08")
    s.memory.town.stored = {907: 20, 921: 7, 906: 41, TRUNK: 12}
    assert untaught.reserve(s) and lessons.find(s) is None
    assert not lessons._has_all(s)
    s.memory.town.stored[TRUNK] = 13
    assert lessons._has_all(s)


def test_shortly_before_the_rebirth_it_is_left(tmp_path: Path) -> None:
    more = "    job_change: [{ to: 弓箭手 }, { to: 獵人 }, { to: 轉生 }]"
    for level, wanted in ((60, True), (90, False)):
        s = seen(tmp_path, me(job_id=HUNTER_ID, base_level=level), more=more)
        quest = untaught.missing(s)
        assert quest is not None and lessons._may_be_taught(s, quest) is wanted


def test_what_he_asks_for_is_kept_from_the_first_job_on(tmp_path: Path) -> None:
    def loot(world: LessonWorld) -> None:
        world.bag.append(new_item(60, TRUNK, 20))
        world.me = replace(world.me, base_level=20, job_level=10)

    s = seen(tmp_path, loot)
    assert untaught.reserve(s) == {907: 20, 921: 7, 906: 41, TRUNK: 13}
    # And no more than that.
    assert [one.spare for one in storing.verdicts(s) if one.item.item_id == TRUNK] == [7]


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


def test_the_deaths_of_the_run_before_are_not_taken_from_those_of_this_one(tmp_path: Path) -> None:
    s = on_the_way(seen(tmp_path, nothing))
    assert lessons.find(replace(s, context=replace(s.context, counters={"deaths": 2}))) is not None
    s.memory.forget("stop")
    assert lessons.find(s) is not None
    assert lessons.find(replace(s, context=replace(s.context, counters={"deaths": 3}))) is None


def smith(**changes: object) -> Callable[[LessonWorld], None]:
    def change(world: LessonWorld) -> None:
        a_smith(world)
        me(**changes)(world)

    return change


@pytest.mark.parametrize(
    ("change", "wanted"),
    [
        (smith(), True),
        (smith(job_id=MERCHANT, job_level=30), True),
        # As far as it goes, and here to stay.
        (smith(base_level=99, job_level=50, base_exp_next=99_999_999, job_exp_next=999_999_999), True),
        # Too young for the monkeys of Umbala.
        (smith(job_id=MERCHANT, job_level=30, base_level=45), False),
        # The pearls come last, and are not to be waited for with the rest of it in the bag.
        (smith(zeny=30_000), False),
        (smith(job_id=ARCHER), False),
    ],
)
def test_when_a_merchant_goes_to_learn_to_shout(
    tmp_path: Path, change: Callable[[LessonWorld], None], wanted: bool
) -> None:
    quest = lessons.find(on_the_way(seen(tmp_path, change, more="    items: { craft_arrows: { enabled: false } }")))
    assert (quest.name if quest is not None else "") == ("大聲吶喊" if wanted else "")


def test_with_the_pearls_in_the_bag_no_more_money_is_needed(tmp_path: Path) -> None:
    def change(world: LessonWorld) -> None:
        smith(zeny=30_000)(world)
        world.bag.append(new_item(71, PEARL, 7))

    assert lessons.find(on_the_way(seen(tmp_path, change))) is not None


def test_whoever_is_soon_born_anew_waits_for_the_skill_and_keeps_nothing_for_it(tmp_path: Path) -> None:
    more = "    job_change: [{ to: 商人 }, { to: 鐵匠 }, { to: 轉生 }]"
    for level, wanted in ((88, {JUICE: 1, SPORES: 50}), (93, {})):
        s = on_the_way(seen(tmp_path, smith(base_level=level), more=more))
        assert untaught.reserve(s) == wanted and (lessons.find(s) is not None) is bool(wanted)


def test_the_skills_can_be_left_to_the_player(tmp_path: Path) -> None:
    s = seen(tmp_path, smith(), more="    job_quests: { learn_skills: false }")
    assert lessons.find(s) is None and "大聲吶喊" not in s.profile.skill_quests
