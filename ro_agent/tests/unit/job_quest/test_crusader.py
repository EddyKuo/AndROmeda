"""What the crusaders ask for beyond the usual: a rosary that is worn, holy water that nobody sells, and a quest log
that stands still once an exam was failed."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass
from pathlib import Path

from course_world import CourseWorld, Run

from ro_agent.engine.types import ActionKind, Cell, Intent, Quest
from ro_agent.sources.mock_town import Page, Script, TownWorld, new_item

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


async def test_holy_water_out_of_the_storage_will_do(tmp_path: Path) -> None:
    """Before a coin is bought for 10,000 Zeny, or a bet is made."""

    def stored(world: CourseWorld) -> None:
        at_quest(3013)(world)
        without_water(world)
        world.stored.append(new_item(40, WATER, 3))

    run = Run(tmp_path, "crusader", 0, stored)
    await run.until(lambda: run.world.has(WATER) > 0)
    assert run.world.has_stored(WATER) == 2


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


def test_the_player_is_asked_to_bring_nothing(tmp_path: Path) -> None:
    run = Run(tmp_path, "crusader")
    assert not [w.message for w in run.source.profile.warnings if "十字軍要先有" in w.message]
