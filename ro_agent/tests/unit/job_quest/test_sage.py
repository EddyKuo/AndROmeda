"""The sage's trial, and the branches that the quest log does not tell apart."""

from __future__ import annotations

from dataclasses import replace
from functools import partial
from pathlib import Path

import pytest
from course_world import CourseWorld, Run
from scholar_world import MageWorld, mage, world_of

from ro_agent.sources.mock_town import Page, Script, TownWorld

FLY, PUPA, RABBIT, GHOST, DECOY = 1183, 1184, 1063, 1179, 1185
TWO_LISTS, THESIS = 2054, 2051
BLUE_POTION, HOLY_WATER, ARROWS = 505, 523, (1754, 1755, 1756)
NIPPER, CLAM, HEART, TENDON, SCALE = 960, 966, 950, 1050, 963
HISTORY, BIOLOGY, PHYSICS = (62, 176), (32, 102), (244, 31)


@pytest.mark.parametrize(
    "levels",
    [
        {"FIRE": 10, "COLD": 5, "THUNDER": 4, "FIRE_BALL": 10, "SIGHT": 1},
        {"COLD": 10, "THUNDER": 10, "SIGHT": 1},
        {"SOUL": 10, "COLD": 5, "THUNDER": 4, "SIGHT": 1},
    ],
)
async def test_the_ghost_that_counts_is_told_from_its_doubles_and_found_when_it_hides(
    tmp_path: Path, levels: dict[str, int]
) -> None:
    def shy(world: MageWorld) -> None:
        world.shy = frozenset({GHOST})

    run = mage(tmp_path, "sage", shy, **levels)
    await run.until(lambda: "passed" in run.world.ended)
    world = world_of(run)
    assert world.ended == ["passed"]
    assert DECOY not in {mob for _, _, mob, _ in world.cast}
    # Cheap ones for those that fall anyway: the SP has to last for all three rounds.
    assert all(level <= 2 or skill == 17 for skill, level, mob, _ in world.cast if mob in (FLY, PUPA, RABBIT))
    assert (world.me.sp or 0) > 100


async def test_without_sp_the_mage_sits_down_between_the_fights(tmp_path: Path) -> None:
    run = mage(tmp_path, "sage", None, FIRE=10, SIGHT=1)
    world = world_of(run)
    await run.until(lambda: world.trial is not None)
    world.me = replace(world.me, sp=5)
    world.bag = [item for item in world.bag if item.item_id != BLUE_POTION]
    await run.until(lambda: "passed" in world.ended)
    assert world.ended == ["passed"]
    assert any("坐下等 SP" in reason for reason in run.reasons)


@pytest.mark.parametrize(("variant", "asked"), [(0, (NIPPER, CLAM, HEART)), (2, (NIPPER, TENDON, SCALE))])
@pytest.mark.parametrize("forgotten", [False, True])
async def test_which_list_the_professor_wants_is_heard(
    tmp_path: Path, variant: int, asked: tuple[int, ...], forgotten: bool
) -> None:
    """The quest log shows the same number for both."""

    def biology(world: CourseWorld) -> None:
        world.choose = frozenset({2048, TWO_LISTS, 2056})
        # All five, but of those that he does not want one too few to notice a mistake.
        for number in (CLAM, HEART, TENDON, SCALE):
            world._take(number, world.has(number) - (5 if number in asked else 0))

    run = Run(tmp_path, "sage", variant, biology)
    await run.until(lambda: any(quest.quest_id == TWO_LISTS for quest in run.world.quests))
    if forgotten:
        run.controller._planner.reset("stop")
    await run.until(lambda: any(quest.quest_id == 2056 for quest in run.world.quests))
    assert run.world.told == ("蛤蜊肉" if CLAM in asked else "血管")
    # He took what he asked for.
    assert all(run.world.has(number) == 0 for number in asked if number != NIPPER)
    await run.until(run.changed)


@pytest.mark.parametrize("quest", [2047, 2053, 2054, 2056, 2057, 2058, 2059])
async def test_every_subject_leads_to_the_new_job(tmp_path: Path, quest: int) -> None:
    def chosen(world: CourseWorld) -> None:
        way = {2047} if quest == 2047 else {2048, quest} if quest in (2053, 2054) else {2048, 2053, quest}
        world.choose = frozenset(way)

    run = Run(tmp_path, "sage", 0, chosen)
    seen: set[int] = set()

    def done() -> bool:
        seen.update(entry.quest_id for entry in run.world.quests)
        return run.changed()

    await run.until(done)
    assert quest in seen and set(run.world.ended) == {"passed"}


async def test_physics_buys_its_arrows_and_asks_nobody_for_the_holy_water(tmp_path: Path) -> None:
    def physics(world: CourseWorld) -> None:
        world.choose = frozenset({2049})
        for number in (*ARROWS, HOLY_WATER):
            world._take(number, world.has(number))

    run = Run(tmp_path, "sage", 0, physics)
    world = run.world
    await run.until(lambda: [quest.quest_id for quest in world.quests] == [2062])
    assert all(world.has(arrow) == 0 for arrow in ARROWS)
    # Where it comes from: test_holy_water.py.
    await run.until(run.changed)
    assert not any("請服事" in reason for reason in run.reasons)


@pytest.mark.parametrize("right", [HISTORY, BIOLOGY, PHYSICS])
async def test_only_one_professor_takes_the_thesis_and_is_found(tmp_path: Path, right: tuple[int, int]) -> None:
    """After a new start nothing tells who it was: the others send one away, and are not asked twice."""
    refused: list[tuple[int, int]] = []

    def strict(world: CourseWorld) -> None:
        world.choose = frozenset({2047})
        world.variant = 0

    run = Run(tmp_path, "sage", 0, strict)
    await run.until(lambda: any(quest.quest_id == THESIS for quest in run.world.quests))
    run.controller._planner.reset("stop")

    def busy(cell: tuple[int, int], _: TownWorld) -> Script:
        refused.append(cell)
        yield Page("close", "你不是我的學生。")

    for at, npc in enumerate(run.world.npcs):
        if npc.map == "yuno_in03" and npc.cell in {HISTORY, BIOLOGY, PHYSICS} - {right}:
            run.world.npcs[at] = replace(npc, talk=partial(busy, npc.cell))
    await run.until(run.changed)
    assert len(refused) == len(set(refused)) <= 2
