"""The guild of the assassins: its written test, the hall where only the right six may die, and the one where nobody
may, which empties when the clock of the hall before runs out (npc/jobs/2-1/assassin.txt)."""

from __future__ import annotations

from dataclasses import dataclass, field, replace
from pathlib import Path
from typing import Any

import pytest
from course_world import CourseWorld, Run
from exam_papers import SETS, sit, wrong

from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.town import potions
from ro_agent.config.job_quests import read
from ro_agent.engine.types import Cell, Quest
from ro_agent.sources.mock_town import Npc, Page, Script, TownWorld
from ro_agent.sources.mock_world import Monster

GUILD = "in_moc_16"
NAMELESS, THOMAS = (GUILD, 19, 154), (89, 98)
# The hall of the second trial, and where its keeper stands in the way.
HALL, KEEPER = (64, 46, 111, 105), (84, 97, 94, 99)
HUEY = (GUILD, 19, 33)
# From the sixth target on, until the server clears the hall behind.
CLOCK_MS = 187_000


@dataclass
class Guild(CourseWorld):
    """As strict as the script: the log keeps the old numbers, the paper is a real one, and the hall has its mummies."""

    marks: list[int] = field(default_factory=list)
    sixth_ms: int | None = None
    talks: int = 0
    crowd: int = 0
    # Mummies left when we came past their line.
    met: int = 0
    # Dies so many times on the way through the hall.
    deaths: int = 0
    _at_keeper: bool = False

    def go_on(self, at: int) -> None:
        before = self.quests
        super().go_on(at)
        if self.quests and self.quests != before:
            new = {quest.quest_id for quest in self.quests}
            self.quests = [*(quest for quest in before if quest.quest_id not in new), *self.quests]

    def _route(self, goal: str) -> list[tuple[str, Cell]] | None:
        # There is one way in from outside.
        return [(GUILD, (18, 11))] if goal == GUILD != self.me.map else super()._route(goal)

    def _hit(self, monster: Monster, damage: int) -> None:
        before = self.fallen if self.trial is not None else 0
        super()._hit(monster, damage)
        if self.trial is not None and before < self.fallen == 6:
            self.sixth_ms = self.now_ms

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        cell = self.me.cell
        if self.me.map != GUILD or cell is None or not within(HALL, cell):
            return
        if self.sixth_ms is not None and self.now_ms - self.sixth_ms >= CLOCK_MS:
            self.sixth_ms, self.monsters = None, []
        for monster in self.monsters:
            monster.angry = monster.angry or abs(monster.cell[1] - cell[1]) <= 10
        if cell[1] < 77:
            self.met = max(self.met, len(self.monsters))
            if self.deaths:
                self.deaths -= 1
                self.trial = None
                self.hurt(self.me.hp or 0)
                return
        there = within(KEEPER, cell)
        if there and not self._at_keeper and self._page is None:
            self._stand_still("有人搭話")
            self.talk_to(Npc(950, "丹驖", GUILD, THOMAS, keeper))
        self._at_keeper = there


def keeper(world: TownWorld) -> Script:
    assert isinstance(world, Guild)
    if world.talks:
        yield Page("next", "你又來了。")
        if (yield Page("menu", "還要再試嗎？", ("我要再試一次！", "我……我放棄！"))) != 0:
            world.quests = []
            return
        yield Page("close", "去吧。")
        return
    world.talks += 1
    for _ in range(4):
        yield Page("next", "不要殺任何魔物。")
    yield Page("close", "祝你好運。")
    world.crowd = 14
    for n in range(world.crowd):
        world.add(Monster(960 + n, 1041, "木乃伊", (77 + n, 77), hp=5_000, bite=(60, 90)))


def nameless(world: TownWorld) -> Script:
    assert isinstance(world, Guild)
    if any(quest.quest_id > 8002 for quest in world.quests):
        yield Page("close", "你已經通過了。")
        return
    yield Page("next", "你怕了嗎？")
    if (yield Page("menu", "你怕了嗎？", ("我好像嚇到尿褲子了！", "你只會嘴上說說。我向你挑戰！"))) != 1:
        return
    while (yield Page("menu", "想知道什麼？", ("……技能？", "……能力值？", "哼，我全都知道。"))) != 2:
        yield Page("next", "自己想。")
    world.marks.append((yield from sit("assassin", world.variant + 1)))
    at = world.step_now(Npc(0, "", GUILD, (19, 154)))
    if world.marks[-1] >= 9 and at is not None:
        world.go_on(at)
        yield Page("close", "不錯。")


def furnish(world: CourseWorld) -> None:
    for npc in world.npcs:
        if (npc.map, *npc.cell) == NAMELESS:
            npc.talk = nameless


@pytest.mark.parametrize("translated", [False, True])
@pytest.mark.parametrize("number", SETS)
def test_every_question_of_the_paper_is_answered(number: int, translated: bool) -> None:
    exam = next(step for step in _quest().steps if any(answer.ask for answer in step.answers))
    assert wrong(exam.answers, "assassin", number, translated=translated) == []


@pytest.mark.parametrize("number", SETS)
async def test_the_hall_is_crossed_when_the_clock_has_emptied_it(tmp_path: Path, number: int) -> None:
    run = Run(tmp_path, "assassin", number - 1, furnish, world=Guild)
    await run.until(run.changed)
    world = run.world
    assert isinstance(world, Guild)
    assert world.ended == ["passed"] * 3 and world.marks == [10]
    # They were there, and nobody of them was met.
    assert world.crowd and not world.met and world.me.hp == world.me.max_hp


async def test_nobody_goes_home_for_potions_between_two_tests(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: a thief walked home from the second one, across the desert, and began with the first again."""
    short = "補血藥水只夠補 58 HP"
    monkeypatch.setattr(potions, "short", lambda s, *_, **__: short if s.me.map == GUILD else None)
    run = Run(tmp_path, "assassin", 0, furnish, world=Guild)
    await run.until(run.changed)
    assert isinstance(run.world, Guild) and run.world.ended == ["passed"] * 3


async def test_a_death_in_the_hall_leads_back_to_the_targets_and_not_to_the_paper(tmp_path: Path) -> None:
    def change(world: CourseWorld) -> None:
        furnish(world)
        assert isinstance(world, Guild)
        world.deaths = 1

    run = Run(tmp_path, "assassin", 0, change, world=Guild)
    await run.until(run.changed, 60_000)
    world = run.world
    assert isinstance(world, Guild)
    # Targets and hall, targets and hall, maze.
    assert world.marks == [10] and world.ended == ["passed"] * 4


async def test_a_full_bag_is_said_before_anything_begins(tmp_path: Path) -> None:
    def change(world: CourseWorld) -> None:
        # The reward, which falls to the floor if it does not fit, weighs 130.
        world.me = replace(world.me, max_weight=2_000)
        world.quests = [Quest(8001, "轉職")]
        world.weigh_more = 1_000  # type: ignore[attr-defined]

    run = Run(tmp_path, "assassin", 0, change, world=Heavy)
    # It is said, tried again, and after some time the training goes on.
    with pytest.raises(AssertionError):
        await run.until(run.changed, steps=2_000)
    assert any("負重要空 130" in reason for reason in run.reasons)


@dataclass
class Heavy(CourseWorld):
    weigh_more: int = 0

    def frame(self, index: int) -> Any:
        seen = super().frame(index)
        return replace(seen, self=replace(seen.self, weight=self.weigh_more or seen.self.weight))


def _quest() -> Any:
    from quest_world import PRESETS

    return read(PRESETS)["刺客"]
