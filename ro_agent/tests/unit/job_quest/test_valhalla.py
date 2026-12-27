"""The reborn second jobs: read the book in Juno, one talk in the hall, and be carried home from there."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

import pytest
from course_world import PLAN, CourseWorld, Run, read_file, ready
from quest_world import PRESETS

from ro_agent.config import builds, job_quests
from ro_agent.sources.mock_town import FIELD, WING

QUESTS = job_quests.read(PRESETS)
FILES = [file for file in ready() if read_file(file).get("leave") == "valhalla"]


def test_all_thirteen_have_the_names_of_the_builds() -> None:
    names = {read_file(file)["name"] for file in FILES}
    assert len(names) == 13
    for name in names:
        quest = QUESTS[name]
        assert quest.job_level == 50 and len(quest.before) == 1 and min(quest.before) > 4001
        assert any(name == job.name and quest.ids <= set(job.ids) for job in builds.read(PRESETS))


@pytest.mark.parametrize("wings", [0, 3])
async def test_home_is_a_town_he_offers(tmp_path: Path, wings: int) -> None:
    """With wings too: he costs nothing."""

    def change(world: CourseWorld) -> None:
        world._take(WING, world.has(WING))
        if wings:
            world.give(WING, wings)

    run = Run(tmp_path, "lord_knight", 0, change)
    await run.until(lambda: run.changed() and run.world.me.map == "prontera")
    assert run.world.said == ["繼續閱讀。", "是。", "普隆德拉"]
    await run.until(lambda: run.world.me.map == FIELD and run.world._attacking is not None)


async def test_whoever_has_changed_already_gets_out_too(tmp_path: Path) -> None:
    """The program was started anew in the hall."""

    def there(world: CourseWorld) -> None:
        world.me = replace(world.me, job_id=4008, job_level=1, map="valkyrie", cell=(44, 40))

    run = Run(tmp_path, "lord_knight", 0, there)
    await run.until(lambda: run.world.me.map == FIELD and run.world._attacking is not None)
    assert run.world.said == ["普隆德拉"]


async def test_one_who_will_not_have_us_is_told_of(tmp_path: Path) -> None:
    """Reborn from another job: nothing shows that but his words."""

    class Refuses(CourseWorld):
        def step_now(self, npc=None):  # type: ignore[no-untyped-def]
            return None if npc is not None and npc.map == "valkyrie" else super().step_now(npc)

    run = Run(tmp_path, "paladin", world=Refuses)
    await run.until(lambda: "沒有進展" in run.reasons[-1])
    assert "轉生前是十字軍" in run.reasons[-1] and not run.changed()


PLAN_OF_TWO = PLAN.replace("[{{ to: {job} }}]", "[{{ to: 劍士 }}, {{ to: 騎士 }}, {{ to: {job} }}]")


async def test_a_reborn_swordman_is_no_guest_of_the_knights(tmp_path: Path) -> None:
    assert not QUESTS["騎士"].before & QUESTS["騎士領主"].before
    run = Run(tmp_path, "lord_knight", plan=PLAN_OF_TWO)
    await run.until(run.changed)
