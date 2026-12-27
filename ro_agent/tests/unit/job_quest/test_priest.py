"""The three halls of the priests, with those who speak up on the way, and the gate that lets in one at a time."""

from __future__ import annotations

from dataclasses import dataclass, field
from itertools import pairwise
from pathlib import Path

import pytest
from course_world import CourseWorld, Run

from ro_agent.engine.types import Quest
from ro_agent.sources.mock_town import Npc, Page, Script, TownWorld

HALLS = "job_prist"
# After npc/jobs/2-1/priest.txt: the line where each stands, and how often we have to refuse.
DEMONS = {45: 2, 80: 2, 115: 2, 150: 1}


@dataclass
class Tempted(CourseWorld):
    demons: list[int] = field(default_factory=list)
    welcomed: int = 0

    def advance(self, tick_ms: int) -> None:
        super().advance(tick_ms)
        if self.me.map != HALLS or self.me.cell is None or self.trial is None or self._page is not None:
            return
        x, y = self.me.cell
        if self.room == 0 and self.welcomed < self.entered:
            self.welcomed = self.entered
            self.talk_to(Npc(900, "彼特神父", HALLS, (24, 44), welcome))
        line = next((line for line in DEMONS if abs(y - line) <= 1), None)
        if self.room == 1 and line is not None and line not in self.demons:
            self.demons.append(line)
            self._stand_still("有人搭話")
            self.talk_to(Npc(901 + line, "惡魔", HALLS, (x, line), demon))


def welcome(world: TownWorld) -> Script:
    yield Page("next", "打倒所有的腐屍。")
    yield Page("close", "願神與你同在。")


def demon(world: TownWorld) -> Script:
    assert isinstance(world, Tempted)
    first = sum(DEMONS[line] for line in world.demons[:-1])
    trial = next(step for step in world.quest.steps if step.do == "trial")
    for answer in trial.answers[first : first + DEMONS[world.demons[-1]]]:
        yield Page("next", "來吧，跟我做個交易。")
        if (yield Page("menu", "來吧，跟我做個交易。", ("我答應。", answer.zh))) != 1:
            world.fail("tempted")
            return
        world.said.append(answer.zh)
    yield Page("close", "你會後悔的。")


async def test_every_demon_is_refused_and_the_way_goes_on(tmp_path: Path) -> None:
    run = Run(tmp_path, "priest", world=Tempted)
    await run.until(run.changed)
    assert isinstance(run.world, Tempted)
    assert run.world.ended == ["passed"] and run.world.demons == list(DEMONS)
    trial = next(step for step in run.world.quest.steps if step.do == "trial")
    assert len(trial.answers) == sum(DEMONS.values())
    assert set(run.world.said) >= {answer.zh for answer in trial.answers}


async def test_the_gate_is_asked_again_until_the_one_before_us_is_done(tmp_path: Path) -> None:
    """Five minutes at the most, for whoever is in there."""
    talks: list[int] = []

    def change(world: CourseWorld) -> None:
        peter = next(npc for npc in world.npcs if npc.map == HALLS)
        real = peter.talk
        assert real is not None

        def busy(world: TownWorld) -> Script:
            talks.append(world.now_ms)
            if world.now_ms - talks[0] < 302_000:
                yield Page("close", "請稍等。")
            else:
                yield from real(world)

        peter.talk = busy

    run = Run(tmp_path, "priest", 0, change)
    await run.until(run.changed, 60_000)
    assert run.world.ended == ["passed"]
    assert all(after - before >= 20_000 for before, after in pairwise(talks))


@pytest.mark.parametrize(("number", "told"), [(8010, "魯帕卡法拉神父"), (8009, "對話斷掉")])
async def test_what_the_player_has_to_do_is_said(tmp_path: Path, number: int, told: str) -> None:
    def change(world: CourseWorld) -> None:
        world.quests = [Quest(number, "轉職")]

    run = Run(tmp_path, "priest", 0, change)
    await run.until(lambda: told in run.reasons[-1])
