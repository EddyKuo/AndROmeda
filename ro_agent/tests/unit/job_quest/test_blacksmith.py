"""What is special about the way to blacksmith: a weapon to deliver, of which the quest log never says whether it has
arrived (npc/jobs/2-1/blacksmith.txt)."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.config.job_quests import read
from ro_agent.engine.types import Quest

RECEIPT, ANVIL = 1073, 1005
WAND, GEMSTONE = 1610, 717
WEAPONS = {2008: 1610, 2009: 1219, 2010: 1119, 2011: 1713, 2012: 1122}


@pytest.mark.parametrize(("quest", "weapon"), WEAPONS.items())
async def test_a_weapon_that_was_lost_is_bought_again(tmp_path: Path, quest: int, weapon: int) -> None:
    def lost(world: CourseWorld) -> None:
        world.quests = [Quest(quest, "轉職")]

    run = Run(tmp_path, "blacksmith", quest - 2008, lost, bring=False)
    await run.until(lambda: run.world.quests[0].quest_id == 2013)
    assert not run.world.has(weapon)
    assert not run.world.has(RECEIPT)


async def test_the_materials_come_first_while_the_money_for_the_weapon_is_missing(tmp_path: Path) -> None:
    """Seen live: at Job 50 with 4,329 Zeny it was to save 70,000 first, for the dearest of five sets."""
    assert read(PRESETS)["鐵匠"].zeny <= 10_000

    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(2003, "轉職")]
        world.me = replace(world.me, zeny=9_000)

    run = Run(tmp_path, "blacksmith", 0, poor, bring=False)
    await run.until(lambda: any("收集腐爛繃帶" in reason for reason in run.reasons))
    assert run.world.has(GEMSTONE) == 2, "what is cheap was bought"
    assert not run.world.has(WAND)


def test_the_receipt_goes_before_another_delivery() -> None:
    """Both may be in the bag: the server counts the first delivery, and a second one brings no receipt."""
    steps = read(PRESETS)["鐵匠"].steps
    for quest, weapon in WEAPONS.items():
        due = [step for step in steps if quest in step.when.quests]
        assert [dict(step.when.has) for step in due] == [{RECEIPT: 1}, {weapon: 1}, {}]
        assert [step.do for step in due] == ["talk", "talk", "gather"]


@pytest.mark.parametrize("name", ["鐵匠", "鍊金術師"])
def test_no_step_hides_behind_the_one_before(name: str) -> None:
    """The first that fits is done, so whatever holds without anything in the bag has to be the last of its quest."""
    quest = read(PRESETS)[name]
    for number in quest.quests:
        due = [step.when for step in quest.steps if number in step.when.quests]
        plain = [when for when in due if not (when.has or when.has_any or when.lacks)]
        assert len(plain) <= 1, number
        assert not plain or due[-1] is plain[0], number


def test_nothing_is_sold_that_cannot_be_had_again() -> None:
    assert {RECEIPT, ANVIL} <= read(PRESETS)["鐵匠"].keep
    # What Nicholas gives for Juno, and what was bought for it before.
    assert {612, 756, 757, 974, 1003, 7043, 7068} <= read(PRESETS)["鍊金術師"].keep


async def test_the_menu_of_the_warper_is_known_at_once_on_the_way_to_a_talk(tmp_path: Path) -> None:
    """Seen live: three seconds before it each time, for the way to him had just ended."""

    def delivered(world: CourseWorld) -> None:
        world.quests = [Quest(2008, "轉職")]
        world.give(RECEIPT, 1)

    run = Run(tmp_path, "blacksmith", 0, delivered, bring=False)
    await run.until(lambda: run.world.me.map in ("einbech", "einbroch"))
    assert not any("先看是不是導航的" in reason for reason in run.reasons)
