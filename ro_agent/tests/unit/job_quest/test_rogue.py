"""The guild of the rogues: its written test, what Mr. Smith asks for, and the four ways into the tunnel that the quest
log does not tell apart once one has been sent down there (npc/jobs/2-2/rogue.txt)."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, field, replace
from functools import partial
from pathlib import Path

import pytest
from course_world import CourseWorld, Run
from exam_papers import SETS, sit, wrong
from quest_world import PRESETS

from ro_agent.config.job_quests import read
from ro_agent.engine.types import Quest
from ro_agent.sources.mock_town import Npc, Page, Script, TownWorld

GUILD = "in_rogue"
MARKIE, SMITH = (GUILD, 363, 122), (GUILD, 376, 23)
# The first number of a way, and who lets one down into the tunnel then: three seniors, and the door behind the fourth.
SENIORS = {2022: (GUILD, 244, 39), 2023: (GUILD, 177, 109), 2024: (GUILD, 160, 34), 2025: (GUILD, 270, 130)}
FEE = 10_000


@dataclass
class Den(CourseWorld):
    """As strict as the script: only the senior of our own way knows us, and Smith takes his fee."""

    # What the server remembers of us, and the log does not show.
    way: int | None = None
    # Sent away by those whom we have nothing to do with.
    refused: list[tuple[str, int, int]] = field(default_factory=list)
    marks: list[int] = field(default_factory=list)
    # Smith has what he wanted, and tells whom to see.
    handed: bool = False
    # The tunnel is behind us, and Markie will have us.
    through: bool = False

    def go_on(self, at: int) -> None:
        super().go_on(at)
        self.way = next((quest.quest_id for quest in self.quests if quest.quest_id in SENIORS), self.way)
        self.through = self.through or self.quest.steps[at].do == "trial"
        if self.raw["steps"][at]["name"].startswith("交"):
            self.handed = True
            self.me = replace(self.me, zeny=(self.me.zeny or 0) - FEE)


def stranger(place: tuple[str, int, int], real: Callable[[TownWorld], Script], world: TownWorld) -> Script:
    """Whoever does not know us, or the talk that the file describes."""
    assert isinstance(world, Den)
    log = {quest.quest_id for quest in world.quests}
    if place == MARKIE:
        known = not log or world.through
    elif place == SMITH:
        at = world.step_now(Npc(0, "", *_split(SMITH)))
        known = world.handed or at is None or not world.quest.steps[at].when.guess
    else:
        known = SENIORS.get(world.way or 0) == place
    if known:
        yield from real(world)
        return
    world.refused.append(place)
    yield Page("next", "你是誰？")
    yield Page("close", "快滾！")


def markie(real: Callable[[TownWorld], Script], world: TownWorld) -> Script:
    assert isinstance(world, Den)
    if world.quests:
        yield from real(world)
        return
    if (yield Page("menu", "準備好了嗎？", ("等一下，我還要準備！", "我準備好了。"))) != 1:
        return
    world.marks.append((yield from sit("rogue", world.variant % 3 + 1)))
    at = world.step_now(Npc(0, "", *_split(MARKIE)))
    if world.marks[-1] >= 9 and at is not None:
        world.go_on(at)
        yield Page("close", "通過了。")


def _split(place: tuple[str, int, int]) -> tuple[str, tuple[int, int]]:
    return place[0], (place[1], place[2])


def furnish(world: CourseWorld) -> None:
    for npc in world.npcs:
        place = (npc.map, *npc.cell)
        if npc.talk is None or place not in {MARKIE, SMITH, *SENIORS.values()}:
            continue
        real = partial(markie, npc.talk) if place == MARKIE else npc.talk
        npc.talk = partial(stranger, place, real)


def sent_down(way: int, *, through: bool = False) -> Callable[[CourseWorld], None]:
    """The program starts with 2026 in the log, and has never seen what was there before."""

    def change(world: CourseWorld) -> None:
        furnish(world)
        assert isinstance(world, Den)
        world.way, world.through, world.quests = way, through, [Quest(2026, "轉職")]

    return change


@pytest.mark.parametrize("translated", [False, True])
@pytest.mark.parametrize("number", SETS)
def test_every_question_of_the_paper_is_answered(number: int, translated: bool) -> None:
    exam = next(step for step in read(PRESETS)["流氓"].steps if any(answer.ask for answer in step.answers))
    assert wrong(exam.answers, "rogue", number, translated=translated) == []


@pytest.mark.parametrize("variant", range(4))
async def test_the_way_is_remembered_also_after_the_tunnel_has_thrown_us_out(tmp_path: Path, variant: int) -> None:
    def change(world: CourseWorld) -> None:
        furnish(world)
        world.unlucky = 1

    run = Run(tmp_path, "rogue", variant, change, world=Den)
    await run.until(run.changed, 60_000)
    world = run.world
    assert isinstance(world, Den)
    assert world.marks == [10] and world.ended == ["unlucky", "passed"] and world.handed
    # No other senior is asked, not even after a death. Smith is once, for it might all have been handed in before.
    assert world.refused in ([], [SMITH])


@pytest.mark.parametrize("way", SENIORS)
async def test_after_a_restart_all_the_seniors_are_asked(tmp_path: Path, way: int) -> None:
    run = Run(tmp_path, "rogue", 0, sent_down(way), world=Den)
    await run.until(run.changed, 60_000)
    world = run.world
    assert isinstance(world, Den)
    assert world.ended == ["passed"]
    # None of them twice.
    assert len(set(world.refused)) == len(world.refused) <= 3 and SENIORS[way] not in world.refused


async def test_whoever_has_been_through_the_tunnel_is_known_by_markie_alone(tmp_path: Path) -> None:
    run = Run(tmp_path, "rogue", 0, sent_down(2026, through=True), world=Den)
    await run.until(run.changed, 60_000)
    assert isinstance(run.world, Den)
    assert set(run.world.refused) == set(SENIORS.values()) and run.world.ended == []


async def test_it_ends_with_the_reason_when_nobody_knows_us(tmp_path: Path) -> None:
    run = Run(tmp_path, "rogue", 0, sent_down(2026), world=Den)
    await run.until(lambda: "沒有人認得我們" in run.reasons[-1], 60_000)


async def test_the_fee_is_earned_before_smith_is_asked(tmp_path: Path) -> None:
    def change(world: CourseWorld) -> None:
        furnish(world)
        world.quests = [Quest(2019, "轉職")]
        world.me = replace(world.me, zeny=500)
        for item in (511, 910, 926, 964):
            world.give(item, 10)

    run = Run(tmp_path, "rogue", 1, change, bring=False, world=Den)
    await run.until(lambda: run.world._attacking is not None)
    assert (run.world.me.zeny or 0) < FEE
    assert [quest.quest_id for quest in run.world.quests] == [2019]
    run.world.me = replace(run.world.me, zeny=50_000)
    await run.until(run.changed, 60_000)
    assert run.world.ended == ["passed"]
