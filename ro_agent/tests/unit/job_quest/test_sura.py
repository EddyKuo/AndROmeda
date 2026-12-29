"""The Sura quest: who may begin it when, and how its five minutes are held out."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any, cast

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior.town import next_job
from ro_agent.config.job_quests import read
from ro_agent.config.models import JobChange
from ro_agent.sources.mock_town import WING

SURA = read(PRESETS)["修羅"]


@pytest.mark.parametrize(("job", "wanted"), [(4016, 70), (15, 50)])
def test_a_second_job_is_left_at_its_last_level(job: int, wanted: int) -> None:
    s = cast("Any", SimpleNamespace(profile=SimpleNamespace(job_quests={"修羅": SURA}), me=SimpleNamespace(job_id=job)))
    assert next_job.level_of(s, JobChange(to="修羅")) == wanted
    assert next_job.level_of(s, JobChange(to="修羅", at_job_level=55)) == 55


def test_the_corner_is_held_where_none_of_them_sees_us() -> None:
    trials = [step.trial for step in SURA.steps if step.do == "trial"]
    assert {trial["map"] for trial in trials} == {"sword_2-1"} and trials[0] == trials[1]
    last = trials[0]["rooms"][0]["legs"][-1]
    assert last["to"] == [231, 213] and last["guard"] == 1


async def test_out_of_the_room_of_the_master_without_a_wing(tmp_path: Path) -> None:
    def there(world: CourseWorld) -> None:
        world._take(WING, world.has(WING))
        world.me = replace(world.me, job_id=4077, job_level=1, map="sword_1-1", cell=(223, 165))

    run = Run(tmp_path, "sura", 0, there)
    await run.until(lambda: run.world.me.map == "yuno_fild07")
    assert run.world.said == ["到外面去。"]
