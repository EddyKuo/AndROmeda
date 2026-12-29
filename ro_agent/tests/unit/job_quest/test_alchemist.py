"""What is special about the way to alchemist: goods sold in a talk, and people whose part does not show in the quest
log (npc/jobs/2-2/alchemist.txt, npc/quests/counteragent_mixture.txt, npc/quests/quests_yuno.txt)."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from functools import partial
from pathlib import Path

import pytest
from course_world import PLAN, CourseWorld, Run, person

from ro_agent.engine.types import Cell, Quest
from ro_agent.sources.mock_town import GLASS, SPARE_BOW, WEIGHTS, Npc, Page, Script, TownWorld, new_item

FLOWER, FURNACE, KARVODAILNIROL, MIXTURE = 710, 612, 972, 974
# What Juno wants, as the quest has it by then.
FOR_JUNO = {FURNACE: 5, 1003: 5, 7068: 5, 7043: 5, 756: 3, 757: 3, MIXTURE: 1}
LOUITZ, AURE, MORGENSTEIN, VAN_HELMONT = (
    ("alberta_in", 133, 55),
    ("geffen", 181, 114),
    ("geffen_in", 141, 140),
    ("alde_alche", 79, 19),
)
BAIN, NICHOLAS = ("yuno_in01", 103, 157), ("alde_alche", 145, 19)


def begin_at(world: CourseWorld, quest: int, bag: dict[int, int]) -> None:
    world.quests = [Quest(quest, "轉職")]
    for item, amount in bag.items():
        world.give(item, amount)


def replace_person(world: CourseWorld, who: tuple[str, int, int], script: Callable[[TownWorld], Script]) -> None:
    world.npcs = [replace(npc, talk=script) if (npc.map, *npc.cell) == who else npc for npc in world.npcs]


def talks(world: CourseWorld, seen: list[tuple[str, int, int]]) -> None:
    """Writes down who is spoken to."""

    def noted(who: tuple[str, int, int], world: TownWorld) -> Script:
        seen.append(who)
        yield from person(who, world)

    for who in (LOUITZ, AURE, MORGENSTEIN, VAN_HELMONT, BAIN, NICHOLAS):
        replace_person(world, who, partial(noted, who))


@pytest.mark.parametrize("variant", range(3))
async def test_the_long_way_without_the_flower(tmp_path: Path, variant: int) -> None:
    """Nobody has the flower that saves most of it. test_every_quest goes with it."""

    def without(world: CourseWorld) -> None:
        world._take(FLOWER, world.has(FLOWER))

    run = Run(tmp_path, "alchemist", variant, without)
    states: list[int] = []

    def changed() -> bool:
        states.extend(quest.quest_id for quest in run.world.quests if quest.quest_id not in states)
        return run.changed()

    await run.until(changed)
    assert states == [2028 + variant, *range(2031, 2034), *range(2035, 2040)]


async def test_a_hundred_furnaces_are_bought_in_a_talk_and_carried_home(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    # More than half of what a weak merchant can carry: too much to hunt with, but not to walk with.
    monkeypatch.setitem(WEIGHTS, FURNACE, 200)

    def weak(world: CourseWorld) -> None:
        begin_at(world, 2029, {})
        world.me = replace(world.me, max_weight=40_000)

    run = Run(tmp_path, "alchemist", 1, weak, bring=False)
    await run.until(lambda: run.world.quests[0].quest_id == 2031)
    assert run.world.said.count(105) == 1
    # Those for Juno are there already.
    assert run.world.has(FURNACE) == 5


async def test_what_was_made_out_at_the_storage_is_not_sold_at_the_dealer_of_the_quest(tmp_path: Path) -> None:
    """Seen live: three bows made out in Prontera, and off on foot to sell them to the arrow dealer in Lighthalzen."""

    def finds(world: CourseWorld) -> None:
        begin_at(world, 2030, {})
        world.pays[SPARE_BOW] = 100
        world.bag += [new_item(90 + n, SPARE_BOW, 1, identified=False) for n in range(3)]
        # With wings nothing has to be bought first, on another trip.
        world.bag += [new_item(80, GLASS, 5), new_item(81, 602, 5)]

    more = PLAN + "items: {{ identify: {{ enabled: true }} }}\n"
    run = Run(tmp_path, "alchemist", 0, finds, bring=False, plan=more)
    await run.until(lambda: any("買轉職要的" in reason for reason in run.reasons))
    first = next(at for at, reason in enumerate(run.reasons) if "先看倉庫" in reason)
    assert any(reason.startswith("鑑定裝備") for reason in run.reasons[first:])
    assert not [reason for reason in run.reasons[first:] if reason.startswith("和商人交易")]


async def test_the_hidden_way_begins_again_when_somebody_was_not_ready(tmp_path: Path) -> None:
    seen: list[tuple[str, int, int]] = []

    def busy(world: CourseWorld) -> None:
        begin_at(world, 2036, {KARVODAILNIROL: 1})
        talks(world, seen)
        script = next(npc for npc in world.npcs if (npc.map, *npc.cell) == AURE).talk

        def once(world: TownWorld) -> Script:
            if AURE not in seen:
                seen.append(AURE)
                yield Page("close", "我現在沒空。")
                return
            assert script is not None
            yield from script(world)

        replace_person(world, AURE, once)

    run = Run(tmp_path, "alchemist", 0, busy, bring=False)
    await run.until(lambda: run.world.quests[0].quest_id == 2037)
    assert seen == [LOUITZ, AURE, MORGENSTEIN, VAN_HELMONT] * 2
    assert run.world.has(KARVODAILNIROL) == 1


@pytest.mark.parametrize("takes", [True, False])
async def test_juno_may_take_nothing_and_it_counts_all_the_same(tmp_path: Path, takes: bool) -> None:
    seen: list[tuple[str, int, int]] = []

    def juno(world: CourseWorld) -> None:
        begin_at(world, 2038, FOR_JUNO)
        talks(world, seen)
        script = next(npc for npc in world.npcs if (npc.map, *npc.cell) == BAIN).talk

        def paid(made: TownWorld) -> Script:
            assert isinstance(made, CourseWorld)
            assert script is not None
            if not takes:
                yield from script(made)
                return
            seen.append(BAIN)
            for item, amount in FOR_JUNO.items():
                made._take(item, amount)
            yield Page("close", "成功了！")

        replace_person(world, BAIN, paid)

    run = Run(tmp_path, "alchemist", 0, juno, bring=False)
    await run.until(run.changed)
    assert seen == [BAIN, NICHOLAS]


async def test_somebody_who_calls_out_on_the_way_is_not_the_one_we_look_for(tmp_path: Path) -> None:
    """Seen live: the landlord by the door of the inn in Juno was taken for the first of the two."""
    seen: list[tuple[str, int, int]] = []

    def landlord(world: TownWorld) -> Script:
        seen.append(("yuno", 0, 0))
        yield Page("close", "真的太不妙了！")

    def noisy(world: CourseWorld) -> None:
        begin_at(world, 2038, FOR_JUNO)
        talks(world, seen)
        change_map = world.change_map

        def enter(place: str, cell: Cell, *, expected: bool) -> None:
            change_map(place, cell, expected=expected)
            if place == "yuno" and not seen:
                world.talk_to(Npc(9_999, "主人", "yuno", cell, landlord))

        monkey.setattr(world, "change_map", enter)

    with pytest.MonkeyPatch.context() as monkey:
        run = Run(tmp_path, "alchemist", 0, noisy, bring=False)
        await run.until(run.changed)
    assert seen == [("yuno", 0, 0), BAIN, NICHOLAS]
