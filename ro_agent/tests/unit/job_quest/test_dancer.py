"""The dancer's quest: a school that only a guide leads to, and a dance by the clock."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from course_world import CourseWorld, Run, read_file
from quest_world import PRESETS

from ro_agent.behavior.job_quest.progress import within
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.job_quests import read
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.engine.types import Quest

DANCER = read(PRESETS)["舞孃"]
STAGE = next(step for step in DANCER.steps if step.kind == "dance")
SCHOOL = "job_duncer"


def waiting(world: CourseWorld) -> None:
    world.quests = [Quest(7005, "轉職")]


class Late(CourseWorld):
    """The clock of the server is ahead of ours, by the way of the packet that set us down."""

    ahead_ms = 0

    def begin_trial(self, at: int, room: int = 0) -> None:
        super().begin_trial(at, room)
        self.since_ms -= self.ahead_ms


@pytest.mark.parametrize("ahead_ms", [0, 300, 600])
async def test_the_dance_is_passed_also_over_a_slow_line(tmp_path: Path, ahead_ms: int) -> None:
    run = Run(tmp_path, "dancer", 0, waiting, world=type("Later", (Late,), {"ahead_ms": ahead_ms}))
    await run.until(run.changed)
    assert run.world.ended == ["passed"] and run.world.entered == 1


async def test_a_wrong_square_throws_us_out_and_the_next_dance_is_passed(tmp_path: Path) -> None:
    """Out of the school too: the guide leads back in, and the examiner to the waiting room."""

    class Pushed(CourseWorld):
        def advance(self, tick_ms: int) -> None:
            if self.trial is not None and self.entered == 1 and self.now_ms - self.since_ms > 15_000:
                self.me, self._path = replace(self.me, cell=(72, 110)), []
            super().advance(tick_ms)

    run = Run(tmp_path, "dancer", 0, waiting, world=Pushed)
    await run.until(lambda: bool(run.world.ended))
    assert run.world.ended == ["step"] and run.world.me.map == "comodo"
    await run.until(run.changed)
    assert run.world.ended == ["step", "passed"]


async def test_she_sits_down_once_until_she_is_fit_to_dance(tmp_path: Path) -> None:
    """Seen live: down and up again ten times in two seconds, for another rule wanted her on her feet."""

    def tired(world: CourseWorld) -> None:
        waiting(world)
        world.me = replace(world.me, hp=(world.me.max_hp or 0) * 6 // 10)

    run = Run(tmp_path, "dancer", 0, tired)
    sat: list[bool] = []

    def dancing() -> bool:
        if not sat or sat[-1] is not bool(run.world.me.sitting):
            sat.append(bool(run.world.me.sitting))
        return run.world.trial is not None

    await run.until(dancing)
    assert sat == [False, True, False]


async def test_ten_failures_are_told_to_the_player(tmp_path: Path) -> None:
    def unlucky(world: CourseWorld) -> None:
        waiting(world)
        world.unlucky = 10

    run = Run(tmp_path, "dancer", 0, unlucky)
    await run.until(run.changed, 60_000)
    assert any("試煉連續 10 次沒有過" in reason for reason in run.reasons)
    assert run.world.ended == ["unlucky"] * 10 + ["passed"]


def test_it_ends_in_the_middle_row() -> None:
    """On the left or on the right the script also calls it over, but the quest does not go on."""
    data: dict[str, Any] = next(step["trial_data"] for step in read_file("dancer")["steps"] if "trial_data" in step)
    assert within(tuple(data["pass"]), tuple(STAGE.trial["dance"][-1]["at"]))
    assert STAGE.trial["dance"][-1]["until"] == 89_000


async def test_without_the_fee_it_is_earned_first(tmp_path: Path) -> None:
    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(7001, "轉職")]
        world.me = replace(world.me, zeny=5_000)

    run = Run(tmp_path, "dancer", 0, poor)
    for _ in range(600):
        await run.until(lambda: True)
    assert run.world.quests[0].quest_id == 7001 and not run.world.said
    run.world.me = replace(run.world.me, zeny=20_000)
    await run.until(lambda: run.world.quests[0].quest_id == 7004)


async def test_nobody_is_sent_to_the_school_without_the_guide(tmp_path: Path) -> None:
    for step in DANCER.steps:
        if step.do == "talk" and step.npcs[0][0] == SCHOOL:
            assert not step.town, "it would look for a way of its own"


def settings(folder: Path, more: str = "") -> LoadedProfile:
    book = folder / "設定.yaml"
    plan = "route: 自動, job_change: [{ to: 弓箭手 }, { to: 舞孃 }]"
    book.write_text(f"plans:\n  小舞: {{ {plan}{more} }}\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load("小舞")


def test_the_player_is_told_of_the_sex_before_the_start(tmp_path: Path) -> None:
    told = [problem.message for problem in settings(tmp_path).warnings]
    assert any("舞孃只收女性角色" in text for text in told)


def test_no_character_of_the_wrong_sex_is_made_for_it(tmp_path: Path) -> None:
    character = ", character: {{ name: 小舞, create_if_missing: true, sex: {sex} }}"
    with pytest.raises(ConfigError, match="sex 也要改成 female"):
        settings(tmp_path, character.format(sex="male"))
    settings(tmp_path, character.format(sex="female"))


@pytest.mark.parametrize("sex", ["", ", sex: auto"])
def test_the_character_is_made_to_fit_the_job(tmp_path: Path, sex: str) -> None:
    """Live 2026-12-29: a player who wrote nothing but the last job was told to correct a setting, and nothing began."""
    made = settings(tmp_path, f", character: {{ name: 小舞, create_if_missing: true{sex} }}")
    assert made.character.sex == "female"
    assert not [problem for problem in made.warnings if "女性" in problem.message]
    with pytest.raises(ConfigError, match="兩種不能寫在同一個方案"):
        character = f"character: {{ name: 小舞, create_if_missing: true{sex} }}"
        jobs = "job_change: [{ to: 吟遊詩人 }, { to: 舞孃 }]"
        book = tmp_path / "設定.yaml"
        book.write_text(f"plans:\n  小舞: {{ route: 自動, {character}, {jobs} }}\n", encoding="utf-8")
        FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book).load("小舞")


async def test_a_man_is_told_and_trains_on(tmp_path: Path) -> None:
    def man(world: CourseWorld) -> None:
        world.me = replace(world.me, sex="male")

    run = Run(tmp_path, "dancer", 0, man)
    skipped: set[str] = set()
    for _ in range(600):
        await run.until(lambda: True)
        decision = run.controller.view().decision
        skipped |= {f"{skip.label}：{skip.reason}" for skip in decision.skipped} if decision else set()
    assert any("轉職成舞孃：公會只收女性角色" in text for text in skipped), skipped
    assert not run.world.quests and not run.world.said and run.world.me.map != SCHOOL


async def test_a_woman_goes(tmp_path: Path) -> None:
    def woman(world: CourseWorld) -> None:
        world.me = replace(world.me, sex="female")

    run = Run(tmp_path, "dancer", 0, woman)
    await run.until(lambda: bool(run.world.quests))
