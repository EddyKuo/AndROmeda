"""Hunting quests for their experience (presets/exp_quests.json): taken when they pay, done, handed in, and home."""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from pathlib import Path
from types import SimpleNamespace
from typing import cast

import pytest
from quest_world import PRESETS, warper

from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.job_quest.offers import _strikes_there, ran_dry
from ro_agent.behavior.job_quest.state import Offers
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.planner import RulePlanner
from ro_agent.behavior.situation import Situation
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.exp_quests import read
from ro_agent.config.job_quests import Reward, gather_name, is_gathering, without_gathering
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import SkillRule
from ro_agent.engine.controller import Controller
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import Cell, Mode, Quest, QuestObjective, RunState, SkillState, SkillTarget
from ro_agent.sources.mock import MockSink, MockSource
from ro_agent.sources.mock_scenarios import Scenario
from ro_agent.sources.mock_town import FIELD, KAFRA, TOWN, WARPER, WING, Npc, Page, Script, TownWorld, kafra
from ro_agent.sources.mock_town import standard as town_with_fields
from ro_agent.sources.mock_world import Monster

BOOK = read(PRESETS)
FIRST = next(quest for quest in BOOK.known.values() if 5916 in quest.quests)
PREY = next(step for step in FIRST.steps if step.do == "gather").items[0].places[0].hunt[0][0]
GROUND, EXAMINER, NEED, DAY = "ein_fild06", (257, 351), 6, 86_400_000
PLAN = """plans:
  練功:
    mode: active
    home: 普隆德拉
    route: 自動
    server_features: {{ tw_warper: true }}
    safety: {{ on_death: respawn, keep_going: true }}
    items: {{ gear: {{ goals: false }}, craft_arrows: {{ enabled: false }} }}
    exp_quests: {on}
{more}
"""


@dataclass
class TaskWorld(TownWorld):
    taken: int = 0
    handed_in: int = 0
    been: list[str] = field(default_factory=list)

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.been.append(name)
        # Where we come in; those of the quest beside the one who gives it.
        mob, (x, y) = 1002, cell
        if name == GROUND:
            mob, (x, y) = PREY, EXAMINER
        if name != TOWN:
            for n in range(3):
                self.add(Monster(700 + n, mob, "怪", (x - 4 - n, y - 4), hp=60, bite=(0, 0)))

    def _route(self, goal: str) -> list[tuple[str, Cell]] | None:
        return super()._route(goal) or [(goal, (100, 100))]

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if monster.hp <= 0 and self.me.map == GROUND:
            self.quests = [self.hunt(q.objectives[0].count + 1) if q.quest_id == 5916 else q for q in self.quests]

    @staticmethod
    def hunt(count: int) -> Quest:
        # The game does not say which monsters count.
        return Quest(5916, "討伐", count >= NEED, (QuestObjective(min(count, NEED), NEED, None),))


def examiner(world: TownWorld) -> Script:
    assert isinstance(world, TaskWorld)
    quest = next((quest for quest in world.quests if quest.quest_id == 5916), None)
    if any(quest.quest_id == 5917 for quest in world.quests):
        yield Page("close", "明天再來。")
    elif quest is None:
        yield Page("next", "你好！")
        if (yield Page("menu", "你好！", ("接受討伐任務。", "討伐任務？", "傳送到附近的城市。"))) == 0:
            world.quests, world.taken = [world.hunt(0)], world.taken + 1
            yield Page("close", "請小心。")
    elif quest.complete:
        world.handed_in += 1
        world.quests = [Quest(5917, "待命", False, (), world.now_ms + DAY)]
        yield Page("close", "辛苦了！")
    else:
        yield Page("close", "還沒打完呢。")


def build(world: TownWorld) -> None:
    town_with_fields(world)
    world.prices |= {WING: 300}
    dealer = next(npc for npc in world.npcs if npc.shop)
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (152, 326), kafra),
        dealer,
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
        Npc(600, "地圖鑑定員", GROUND, EXAMINER, examiner),
    ]
    # Nothing else is to be had at this level.
    world.me = replace(world.me, base_level=70, hp=5_000, max_hp=5_000, zeny=1_000_000, max_weight=30_000)


class Run:
    def __init__(self, folder: Path, more: str = "") -> None:
        book = folder / "設定.yaml"
        book.write_text(PLAN.format(more=more, on="true"), encoding="utf-8")
        loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)
        self.source = MockSource(Scenario("task", "", build, loader.load("練功"), TaskWorld), seed=5)
        self.planner = RulePlanner()
        self.controller = Controller(
            source=self.source,
            sink=MockSink(self.source),
            planner=self.planner,
            profile=self.source.profile,
            run_id="task",
            mode=Mode.ACTIVE,
            loader=loader,
        )
        self.reasons: list[str] = []

    @property
    def world(self) -> TaskWorld:
        assert isinstance(self.source.world, TaskWorld)
        return self.source.world

    async def go(self, steps: int, *, until: str = "") -> None:
        if self.controller.view().run_state is not RunState.RUNNING:
            await self.controller.start()
            self.controller.post(Command(CommandKind.START, None))
        for _ in range(steps):
            assert await self.controller.step()
            view = self.controller.view()
            reason = view.decision.reason if view.decision else ""
            if not self.reasons or self.reasons[-1] != reason:
                self.reasons.append(reason)
            if until and getattr(self.world, until):
                return
            assert view.run_state is RunState.RUNNING, (view.state_reason, self.reasons[-12:])
        assert not until, (self.world.me.map, self.world.me.cell, self.world.quests, self.reasons[-20:])


async def test_the_quest_is_taken_done_and_handed_in(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.go(20_000, until="handed_in")
    been = len(run.world.been)
    await run.go(4_000)
    # Not again on the same day, and back to the ground of the route.
    assert (run.world.taken, run.world.handed_in) == (1, 1)
    assert run.world.me.map not in (GROUND, TOWN) and GROUND not in run.world.been[been:]


@pytest.mark.parametrize(("on", "route"), [("false", "自動"), ("", "自動"), ("true", "prt_fild08")])
async def test_not_when_it_is_off_or_the_player_names_the_map(tmp_path: Path, on: str, route: str) -> None:
    text = PLAN.format(more="", on=on).replace("自動", route)
    if not on:
        text = text.replace("    exp_quests: \n", "")
    book = tmp_path / "設定.yaml"
    book.write_text(text, encoding="utf-8")
    assert not FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load("練功").exp_quests.known


async def test_dying_there_once_is_enough(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    # Until the talk is over.
    await run.go(30)
    run.controller._stats._deaths += 1
    await run.go(3_000)
    assert run.planner._memory.offers.rests.levels() == {FIRST.name: 73}
    assert run.world.me.map != GROUND and not run.world.handed_in


@pytest.mark.parametrize("gathers", [False, True])
async def test_dying_there_says_nothing_about_our_own_ground(tmp_path: Path, gathers: bool) -> None:
    """By the usual settings on the way to who gives it, or by those of the quest among its monsters: once the usual
    ones were back, the step of the route was too hard."""
    # With the boards of the Eden Group we would go straight on to the next one, by the settings of this one.
    run = Run(tmp_path, '    eden_quests: { enabled: true, gear: false, lessons: false, boards: "off" }')
    for _ in range(20_000):
        await run.go(1)
        if run.world.me.map == GROUND and is_gathering(run.controller.view().profile_name or "") is gathers:
            break
    assert run.world.me.map == GROUND
    run.world.hurt_to(0)
    if not gathers:
        # It was not begun yet, so it is not given up.
        await run.go(20_000, until="handed_in")
    seen, offers = run.planner._memory.training, run.planner._memory.offers
    for _ in range(3_000):
        await run.go(1)
        if not offers.name and run.world.me.map not in (GROUND, TOWN, "prt_in"):
            break
    await run.go(100)
    assert run.controller.view().stats.deaths == 1 and not offers.name and bool(offers.rests.levels()) is gathers
    assert seen.stage and not seen.rests.of


async def test_who_cannot_pay_for_potions_earns_the_money_first(tmp_path: Path) -> None:
    run = Run(tmp_path)
    run.world.me = replace(run.world.me, zeny=262)
    await run.go(20)
    assert not run.planner._memory.offers.name


@pytest.mark.parametrize(
    ("zeny", "hard", "taken"), [(20_000, 0, False), (60_000, 0, True), (60_000, 1, True), (60_000, 2, False)]
)
async def test_who_is_poor_or_was_beaten_twice_takes_none(tmp_path: Path, zeny: int, hard: int, taken: bool) -> None:
    run = Run(tmp_path)
    run.world.me = replace(run.world.me, zeny=zeny)
    others = [name for name in BOOK.known if name != FIRST.name][:hard]
    for name in others:
        run.planner._memory.offers.rests.put_off(name, level=73)
    await run.go(20)
    assert bool(run.planner._memory.offers.name) is taken


async def test_a_better_ground_of_our_own_is_not_left(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.go(20)
    offers = run.planner._memory.offers
    # Nothing is measured yet: reckoned by the monsters of our own ground.
    assert offers.name == FIRST.name and offers.prey and not offers.own.rate
    # By the table, a minute; the way alone costs more than the reward.
    offers.name, offers.own.ms, offers.own.exp = "", 600_000, 600_000.0
    await run.go(1)
    assert offers.name == ""


@pytest.mark.parametrize(("prey", "taken"), [(1015, False), (1052, True)])
async def test_not_where_our_skills_do_not_work(tmp_path: Path, prey: int, taken: bool) -> None:
    """Seen live: a high priest who strikes the undead with Heal went to hit moles with its staff. Who hunts rockers
    with the staff anyway loses nothing there."""
    run = Run(tmp_path)
    await run.go(20)
    offers, s = run.planner._memory.offers, run.planner._memory
    assert offers.name == FIRST.name and FIRST.reward is not None and "不死" not in FIRST.reward.elements
    heal = SkillRule(skill=28, target_elements=["不死"])
    plan = run.source.profile
    config = plan.settings.config.model_copy(update={"attack_skills": [heal]})
    profile = replace(plan, settings=plan.settings.model_copy(update={"config": config}))
    frame = replace(run.world.frame(1), skills=(SkillState(28, 10, SkillTarget.FRIEND, "治癒術"),))
    now = Situation(PlanContext(frame, profile, (), Mode.ACTIVE), s, (), None, True)
    offers.prey = (prey,)
    assert _strikes_there(now, offers, FIRST.reward) is taken


async def test_where_nothing_falls_it_does_not_stay(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    monkeypatch.setattr(TaskWorld, "_hit", lambda self, monster, damage: None)
    await run.go(30)
    offers = run.planner._memory.offers
    assert offers.name == FIRST.name
    run.world.quests = [run.world.hunt(0)]
    offers.task.ms = 5 * 60_000
    await run.go(1)
    assert offers.name != FIRST.name and offers.rests.about(FIRST.name).until_ms > 0


@pytest.mark.parametrize(("drunk", "zeny", "goes_on"), [(100_000, 100_000, False), (100_000, 5_000_000, True)])
async def test_not_when_the_potions_take_all_of_the_money(tmp_path: Path, drunk: int, zeny: int, goes_on: bool) -> None:
    """Seen live: 205,000 Zeny for potions in nine minutes, and the quest pays none."""
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    await run.go(30)
    offers = run.planner._memory.offers
    run.world.quests, run.world.me = [run.world.hunt(1)], replace(run.world.me, zeny=zeny)
    offers.task.ms, offers.task.drunk = 5 * 60_000, drunk
    await run.go(1)
    left = FIRST.name in offers.rests.of
    assert (offers.name == FIRST.name) is goes_on and left is not goes_on


async def test_where_the_potions_are_gone_at_once_is_too_hard(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.go(20)
    memory, own = run.planner._memory, run.source.profile
    step = next(step for step in FIRST.steps if step.do == "gather")
    task = replace(own, name=gather_name("練功", FIRST, step, step.items[0], 0))
    memory.offers.name = FIRST.name
    for profile, hard in ((replace(own, name="練功"), {}), (task, {FIRST.name: 73})):
        ran_dry(Situation(PlanContext(run.world.frame(1), profile, (), Mode.ACTIVE), memory, (), None, True))
        assert memory.offers.rests.levels() == hard


@pytest.mark.parametrize(("seconds", "drunk", "goes_on"), [(70, 7_000, False), (70, 700, True), (40, 7_000, True)])
async def test_what_ruins_us_shows_after_a_minute(tmp_path: Path, seconds: int, drunk: int, goes_on: bool) -> None:
    """Seen live: 24,000 Zeny for potions in four minutes, of 50,000."""
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    await run.go(30)
    offers = run.planner._memory.offers
    run.world.me = replace(run.world.me, zeny=50_000)
    offers.task.ms, offers.task.drunk = seconds * 1_000, drunk
    await run.go(1)
    assert (offers.name == FIRST.name) is goes_on
    assert offers.rests.levels() == ({} if goes_on else {FIRST.name: 73})


@pytest.mark.parametrize(("level", "killed", "goes_on"), [(90, 1, True), (150, 1, False), (150, NEED, True)])
async def test_what_was_begun_long_ago_is_left(tmp_path: Path, level: int, killed: int, goes_on: bool) -> None:
    """Seen live: a soul ascetic of Base 200 went on with the coyotes it had begun with at 99."""
    run = Run(tmp_path)
    await run.go(20_000, until="taken")
    await run.go(30)
    run.world.quests, run.world.me = [run.world.hunt(killed)], replace(run.world.me, base_level=level)
    await run.go(2)
    assert (run.planner._memory.offers.name == FIRST.name) is goes_on


async def test_not_right_after_a_change_of_job(tmp_path: Path) -> None:
    run = Run(tmp_path)
    await run.go(20)
    offers = run.planner._memory.offers
    assert offers.name == FIRST.name
    # A ninja, and the settings are still those of the job before.
    run.world.me = replace(run.world.me, job_id=25, job_name="忍者", job_level=1)
    await run.go(5)
    assert offers.name == ""


async def test_who_can_rise_no_further_takes_none(tmp_path: Path) -> None:
    run = Run(tmp_path)
    run.world.me = replace(run.world.me, base_exp_next=99_999_999, job_exp_next=999_999_999)
    await run.go(200)
    assert not run.planner._memory.offers.name


async def test_who_only_lacks_the_price_of_the_next_job_takes_none(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Seen live: a merchant 70/50 with 1,800 Zeny took a hunt that pays none, and died of it twice."""
    monkeypatch.setattr(offers, "next_job", SimpleNamespace(ripe=lambda s: 0))
    run = Run(tmp_path)
    await run.go(200)
    assert not run.planner._memory.offers.name


async def test_who_has_no_money_takes_none(tmp_path: Path) -> None:
    """Seen live: with the last wing and 436 Zeny to a hunt behind Einbroch, and home on foot."""
    run = Run(tmp_path)
    run.world.me = replace(run.world.me, zeny=436)
    await run.go(200)
    assert not run.planner._memory.offers.name


async def test_without_the_skills_of_the_job_none_with_monsters_above_us(tmp_path: Path) -> None:
    """Seen live: a blacksmith 86/1 with the axe of a novice, dead twice within a minute on ra_fild04."""
    run = Run(tmp_path)
    run.world.me = replace(run.world.me, job_id=10, job_level=1)
    await run.go(200)
    assert not run.planner._memory.offers.name


def test_the_table_of_the_server() -> None:
    assert (BOOK.share(0), BOOK.share(-200)) == (1.0, 0.1)
    assert all(quest.reward is not None and quest.goal.startswith("經驗任務") for quest in BOOK.known.values())


def test_the_settings_for_each_ground_load(tmp_path: Path) -> None:
    book = tmp_path / "設定.yaml"
    book.write_text(PLAN.format(more="", on="true"), encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)
    for quest in list(BOOK.known.values())[::6]:
        step = next(step for step in quest.steps if step.do == "gather")
        profile = loader.load(gather_name("練功", quest, step, step.items[0], 0))
        assert quest.reward is not None and profile.settings.config.lock_map.map == quest.reward.map
        rules = profile.settings.monsters.rules
        assert all(rules[mob].policy == "attack" for mob, _ in step.items[0].places[0].hunt)
        assert is_gathering(profile.name) and without_gathering(profile.name) == "練功"


async def _seen(
    tmp_path: Path, ground: str, prey: tuple[int, ...], level: int, hp: int
) -> tuple[Situation, Offers, Reward]:
    run = Run(tmp_path)
    await run.go(20)
    memory, reward = (
        run.planner._memory,
        next(q.reward for q in BOOK.known.values() if q.reward and q.reward.map == ground),
    )
    run.world.me = replace(run.world.me, base_level=level, max_hp=hp, hp=hp)
    frame = run.world.frame(1)
    memory.offers.prey = prey
    return (
        Situation(PlanContext(frame, run.source.profile, (), Mode.ACTIVE), memory, (), None, True),
        memory.offers,
        reward,
    )


@pytest.mark.parametrize(
    ("ground", "prey", "level", "hp", "deadly"),
    [
        ("lhz_fild01", (1493,), 72, 3_000, True),
        ("lhz_fild01", (1493,), 72, 5_000, False),
        # As hard as where the plan would send us anyway.
        ("lhz_fild01", (1117,), 72, 3_000, False),
        # An arch bishop won nine levels there within a quarter of an hour, and died once.
        ("pay_d03_i", (1117,), 100, 9_011, False),
        ("pay_d03_i", (1117,), 100, 7_000, True),
    ],
)
async def test_not_where_a_few_blows_kill(
    tmp_path: Path, ground: str, prey: tuple[int, ...], level: int, hp: int, deadly: bool
) -> None:
    s, o, reward = await _seen(tmp_path, ground, prey, level, hp)
    assert offers._deadly(s, o, reward) is deadly


async def test_what_takes_longer_to_kill_takes_longer(tmp_path: Path) -> None:
    """The dead of the abbey (1117: 4,720 HP) and those of the nightmare (20,000 HP, twice the experience)."""
    s, o, reward = await _seen(tmp_path, "pay_d03_i", (1117,), 80, 9_011)
    assert 1.8 < offers._tougher(s, o, reward, offers._each(s, reward)) < 2.5
    o.prey = ()
    assert offers._tougher(s, o, reward, offers._each(s, reward)) == 1


def test_what_falls_after_a_new_start_counts_from_the_first_on() -> None:
    """The run counts from zero again: until it had killed as many as the one before, our own ground gave nothing, and
    every quest was better than that."""
    memory = Memory()
    book = SimpleNamespace(mobs={1002: (1, 10)}, share=lambda above: 1)

    def killed(so_many: int) -> float:
        s = SimpleNamespace(profile=SimpleNamespace(exp_quests=book), me=SimpleNamespace(base_level=1))
        s.context = SimpleNamespace(counters={"kills": so_many, "kills:1002": so_many})
        return offers._killed(cast(Situation, s), memory.offers, True)

    assert killed(50) == 500
    memory.forget("stop")
    assert killed(3) == 30 and killed(4) == 10
