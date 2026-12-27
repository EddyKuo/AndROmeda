"""Each file of ro_agent/job_quests that is marked ``ready``, from the first talk to the new job."""

from __future__ import annotations

from pathlib import Path

import pytest
from course_world import CourseWorld, Run, read_file, ready, variants

from ro_agent.sources.mock_town import FIELD

WAYS = [(file, variant) for file in ready() for variant in range(variants(file))]
TRIALS = [
    file
    for file in ready()
    if any((step.get("trial_data") or {}).get("kind") in ("course", "dance") for step in read_file(file)["steps"])
]


@pytest.mark.parametrize(("file", "variant"), WAYS)
async def test_the_quest_leads_to_the_new_job(tmp_path: Path, file: str, variant: int) -> None:
    run = Run(tmp_path, file, variant)
    await run.until(run.changed)
    assert set(run.world.ended) <= {"passed"}
    # And back to where the monsters are.
    await run.until(lambda: run.world.me.map == FIELD and run.world._attacking is not None)


@pytest.mark.parametrize("file", TRIALS)
async def test_a_trial_that_goes_wrong_is_tried_again(tmp_path: Path, file: str) -> None:
    def unlucky(world: CourseWorld) -> None:
        world.unlucky = 2

    run = Run(tmp_path, file, 0, unlucky)
    await run.until(run.changed, 60_000)
    assert run.world.ended.count("unlucky") == 2
