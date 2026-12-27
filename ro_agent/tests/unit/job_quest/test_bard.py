"""The bard's quest: ten talks in Lutie that the quest log does not tell apart, and a song typed line by line."""

from __future__ import annotations

from dataclasses import replace
from itertools import pairwise
from pathlib import Path

import pytest
from course_world import CourseWorld, Run, read_file
from quest_world import PRESETS

from ro_agent.behavior.job_quest.dialog import type_in
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.config.job_quests import QuestStep, read
from ro_agent.engine.types import DialogState, Quest, RunState

BARD = read(PRESETS)["吟遊詩人"]
SINGING = next(step for step in BARD.steps if step.when.quests == (3003,))
LINES = [entry.value for entry in SINGING.inputs]
SONGS = [LINES[at : at + 6] for at in range(0, len(LINES), 6)]
SNOWMAN = ("xmas", 134, 112)
ROSE = 748


def memory(run: Run) -> QuestMemory:
    planner = run.controller._planner
    return planner._memory.quest  # type: ignore[attr-defined,no-any-return]


def at_order(world: CourseWorld, order: int) -> None:
    world.quests = [Quest(3002, "轉職")]
    world.order = order


@pytest.mark.parametrize("order", range(2, 13))
async def test_after_a_restart_the_snowman_tells_how_far_we_are(tmp_path: Path, order: int) -> None:
    """The server knows, and the agent has forgotten: nothing is done twice and nobody is asked too early."""
    run = Run(tmp_path, "bard", 0, lambda world: at_order(world, order))
    asked: list[int] = []

    def changed() -> bool:
        if not asked or asked[-1] != run.world.order:
            asked.append(run.world.order)
        return run.changed()

    await run.until(changed)
    assert asked[0] == order and all(b == a + 1 for a, b in pairwise(asked)) and asked[-1] == 12


async def test_what_has_just_been_handed_over_is_not_missing(tmp_path: Path) -> None:
    """Seen live: the uncle had taken the ink and the slime, and we went back to the pirates' cave for more."""

    def change(world: CourseWorld) -> None:
        at_order(world, 5)
        for item in (1024, 938):
            world._take(item, world.has(item))
            world.give(item, 1)

    run = Run(tmp_path, "bard", 0, change)
    await run.until(lambda: run.world.order == 5 and memory(run).order == 5)
    await run.until(lambda: memory(run).order == 6)
    assert not run.world.has(1024) and not any("收集" in reason for reason in run.reasons), run.reasons


async def test_a_step_that_did_not_count_is_done_again(tmp_path: Path) -> None:
    run = Run(tmp_path, "bard", 0, lambda world: at_order(world, 2))
    await run.until(lambda: memory(run).order == 9)
    run.world.order = 6
    await run.until(run.changed)
    assert memory(run).sent_back <= 1


async def test_a_server_that_never_counts_a_step_is_told_to_the_player(tmp_path: Path) -> None:
    class Stuck(CourseWorld):
        def go_on(self, at: int) -> None:
            super().go_on(at)
            self.order = min(self.order, 9)

    run = Run(tmp_path, "bard", 0, lambda world: at_order(world, 8), world=Stuck)
    await run.until(lambda: any("做過的步驟一直沒有算到" in reason for reason in run.reasons))
    assert run.world.order == 9 and not run.changed()


def page(song: list[int | str], line: int) -> DialogState:
    """As the script shows it: the whole song, blue down to the line to type. In Chinese the client shows something
    else, and what was said before is still in the window."""
    blue, rest = "\n".join(str(text) for text in song[: line + 1]), "\n".join(str(text) for text in song[line + 1 :])
    seen = "\n".join(str(text) for text in song * 2)
    return DialogState(True, "1", "", 5, "text", text=seen, server_text=f"^3377FF{blue}^000000\n{rest}")


def test_each_line_is_typed_as_the_script_wants_it() -> None:
    assert len(SONGS) == 5 and len(set(LINES)) == 30
    for song in SONGS:
        for number, line in enumerate(song):
            assert type_in(SINGING.inputs, page(song, number)) == line
            # The packet and the client's box hold no more.
            assert len(str(line).encode()) <= 70 and str(line) == str(line).strip()


def test_the_song_starts_in_the_same_talk() -> None:
    def last(order: int) -> QuestStep:
        return next(step for step in BARD.steps if step.when.orders == (order,))

    assert last(12).inputs == SINGING.inputs and last(12).answers == SINGING.answers


def test_only_the_snowman_sends_us_back_to_the_bard() -> None:
    """Before the story is over, a talk with the bard would begin it anew."""
    for step in BARD.steps:
        if step.then == 12 or step.when.orders == (0,):
            assert step.npcs == (SNOWMAN,) and step.told


async def test_the_flower_is_paid_for_with_what_the_hunt_earns(tmp_path: Path) -> None:
    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(3001, "轉職")]
        world.me = replace(world.me, zeny=9_000)

    run = Run(tmp_path, "bard", 0, poor, bring=False)
    await run.until(lambda: any("先打怪賺錢" in reason for reason in run.reasons) or run.world._attacking is not None)
    for _ in range(400):
        assert await run.controller.step()
        assert run.controller.view().run_state is RunState.RUNNING
    assert not run.world.has(ROSE)
    run.world.me = replace(run.world.me, zeny=60_000)
    await run.until(lambda: run.world.has(ROSE) > 0)
    # And the loot of the hunt was sold.
    assert run.world.me.zeny is not None and run.world.me.zeny < 20_000


def test_what_is_for_later_is_neither_sold_nor_stored() -> None:
    assert {ROSE, 1024, 938} <= BARD.keep and read_file("bard")["ready"]
