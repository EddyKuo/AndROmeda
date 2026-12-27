"""What the crusaders ask for beyond the usual: a rosary that is worn, holy water that nobody sells, and a quest log
that stands still once an exam was failed."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path

from course_world import CourseWorld, Run

from ro_agent.engine.types import ActionKind, Cell, Intent, Quest
from ro_agent.sources.mock_town import FIELD, Page, Script, TownWorld, new_item

ROSARY, WATER = 2608, 523
EXAMINER, PATRON, LEADER = ("prt_church", (95, 127)), ("prt_cas", (261, 101)), ("prt_cas", (251, 75))


def without_water(world: CourseWorld) -> None:
    world.bag = [item for item in world.bag if item.item_id != WATER]


def at_quest(number: int) -> Callable[[CourseWorld], None]:
    def change(world: CourseWorld) -> None:
        world.quests = [Quest(number, "轉職")]
        world.give(ROSARY, 1)

    return change


def says(world: CourseWorld, who: tuple[str, Cell], talk: Callable[[TownWorld], Script]) -> None:
    npc = next(npc for npc in world.npcs if (npc.map, npc.cell) == who)
    npc.talk = talk


def go_elsewhere(world: TownWorld) -> Script:
    yield Page("close", "你該去找別人。")


def ordained(world: TownWorld) -> Script:
    assert isinstance(world, CourseWorld)
    yield Page("next", "恭喜！")
    world.go_on(next(at for at, step in enumerate(world.quest.steps) if step.when.quests == (3015,)))
    yield Page("close", "願神保佑你。")


async def test_the_rosary_is_bought_and_put_on_before_anybody_asks_for_it(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader")
    await run.until(lambda: run.world.entered == 1)
    orders = [kind for kind, args in run.world.done if args.get("item_id") == ROSARY]
    assert run.world.wears(ROSARY) and orders.count(ActionKind.EQUIP) == 1


async def test_without_holy_water_the_hunt_goes_on(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader", 0, without_water)
    await run.until(lambda: run.world.now_ms > 120_000)
    assert not run.world.quests and run.world.me.map == FIELD
    view = run.controller.view()
    assert view.decision is not None
    assert any("聖水 1 個" in skipped.reason for skipped in view.decision.skipped)


async def test_holy_water_out_of_the_storage_will_do(tmp_path: Path) -> None:
    def stored(world: CourseWorld) -> None:
        without_water(world)
        world.stored.append(new_item(40, WATER, 3))

    run = Run(tmp_path, "crusader", 0, stored)
    await run.until(lambda: bool(run.world.quests))
    assert run.world.has(WATER) == 1


async def test_the_player_is_told_when_the_water_is_gone_before_the_last_trial(tmp_path: Path) -> None:
    def change(world: CourseWorld) -> None:
        at_quest(3014)(world)
        without_water(world)

    run = Run(tmp_path, "crusader", 0, change)
    await run.until(lambda: "天使之淚" in run.reasons[-1])
    # Put there while the agent waits.
    run.world.stored.append(new_item(40, WATER, 1))
    await run.until(run.changed)


async def test_after_a_failed_exam_all_three_are_asked_in_turn(tmp_path: Path) -> None:
    def change(world: CourseWorld) -> None:
        at_quest(3012)(world)
        says(world, EXAMINER, go_elsewhere)
        says(world, PATRON, go_elsewhere)
        says(world, LEADER, ordained)

    run = Run(tmp_path, "crusader", 0, change)
    await run.until(run.changed)
    assert not run.world.entered


async def test_a_failed_exam_that_is_passed_since_leads_on_to_the_last_trial(tmp_path: Path) -> None:
    def patron(world: TownWorld) -> Script:
        yield Page("close", "走吧。")
        world.enter("job_cru", (24, 169), expected=False)

    def change(world: CourseWorld) -> None:
        at_quest(3012)(world)
        says(world, EXAMINER, go_elsewhere)
        says(world, PATRON, patron)

    run = Run(tmp_path, "crusader", 0, change)
    await run.until(run.changed)
    assert run.world.ended == ["passed"]


@dataclass
class Bareheaded(CourseWorld):
    def _why_refused(self, intent: Intent) -> str | None:
        if intent.kind is ActionKind.EQUIP and intent.args.get("item_id") == ROSARY:
            return "ServerRefused: level"
        return super()._why_refused(intent)


async def test_a_rosary_that_cannot_be_put_on_is_for_the_player(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader", 0, at_quest(3010), world=Bareheaded)
    await run.until(lambda: "戴不上" in run.reasons[-1])


@dataclass
class Shut(CourseWorld):
    """The first time the exit does not open: a monster was left where we did not see it."""

    def _at_the_door(self, at: int, legs: list[dict[str, object]], cell: Cell) -> None:
        if "time" in self.ended:
            super()._at_the_door(at, legs, cell)


async def test_an_exit_that_stays_shut_is_waited_out_and_tried_again(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader", 0, at_quest(3014), world=Shut)
    await run.until(run.changed, 60_000)
    assert run.world.ended == ["time", "passed"]


def test_the_player_hears_at_the_start_what_to_bring(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader")
    told = [w.message for w in run.source.profile.warnings if "十字軍要先有" in w.message]
    assert len(told) == 1 and "聖水 1 個" in told[0]
