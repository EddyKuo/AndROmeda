"""The rune knights: into the last test with nothing worn but what the hands hold, and with no more than 400 of weight
(npc/re/jobs/3-1/rune_knight.txt:1487-1502)."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import replace
from functools import partial
from pathlib import Path
from typing import cast

import pytest
from course_world import CourseWorld, Run, person

from ro_agent.behavior.town import outfitting
from ro_agent.rules.potions import KINDS
from ro_agent.sources.mock_town import (
    ARROW,
    BOW,
    CATEGORIES,
    FIELD,
    NAMES,
    PLACES,
    TOWN,
    WEIGHTS,
    Npc,
    Script,
    kafra,
    new_item,
)

LORD, SWORD, PLATE, JUNK, RING, BLUE = 4008, 1163, 2316, 7049, 2795, 11624
VELPINO, LAST = (114, 50), 3217
HANDS, BODY = 2 | 32, 16


@pytest.fixture(autouse=True)
def _weightless_arrows(monkeypatch: pytest.MonkeyPatch) -> None:
    """The made-up plan is an archer's: without arrows the knight goes home for some, and hundreds are too heavy."""
    monkeypatch.setitem(WEIGHTS, ARROW, 0)


def weight(world: CourseWorld) -> int:
    return sum(item.amount * WEIGHTS[item.item_id] for item in world.bag)


def strict(place: tuple[str, int, int], world: CourseWorld) -> Script:
    if LAST in {quest.quest_id for quest in world.quests}:
        assert not any(item.item_id == PLATE and item.equipped for item in world.bag)
        assert weight(world) <= 4000
    yield from person(place, world)


def knight(world: CourseWorld) -> None:
    things = (
        (SWORD, "巨劍", 2500, "equipment"),
        (PLATE, "鋼鐵鎧甲", 4500, "equipment"),
        (JUNK, "石頭", 30, "material"),
        (BLUE, "藍色糖漿", 100, "healing"),
    )
    for item, name, heavy, kind in things:
        NAMES[item], WEIGHTS[item], CATEGORIES[item] = name, heavy, kind
    # What the quest gives goes beside the sword.
    cast(dict[int, int], PLACES)[RING] = 8 | 128
    world.me = replace(world.me, job_id=LORD, base_level=99, job_level=70)
    world.bag = [
        *(item for item in world.bag if item.item_id not in (BOW, BLUE)),
        new_item(90, SWORD, 1, equipped=True, identified=True, worn_in=HANDS, fits_in=HANDS),
        new_item(91, PLATE, 1, equipped=True, identified=True, worn_in=BODY, fits_in=BODY),
        new_item(92, JUNK, 100),
        new_item(93, BLUE, 5),
    ]
    world.me = replace(world.me, weight=weight(world))
    world.npcs = [
        replace(npc, talk=partial(strict, (npc.map, *npc.cell))) if npc.cell == VELPINO else npc for npc in world.npcs
    ]
    # The one on the way from the field.
    world.npcs.append(Npc(589, "卡普拉 職員", TOWN, (151, 29), kafra))


def on(world: CourseWorld) -> Iterator[int]:
    return (item.item_id for item in world.bag if item.equipped)


async def test_with_the_sword_in_the_hands_and_little_else(tmp_path: Path) -> None:
    run = Run(tmp_path, "rune_knight", 0, knight)
    world = run.world
    await run.until(lambda: world.me.map == "job3_rune02" and LAST in {quest.quest_id for quest in world.quests})
    assert SWORD in on(world) and world.has_stored(PLATE) == 1
    await run.until(run.changed)
    # And afterwards the plate is on again.
    await run.until(lambda: PLATE in on(world))


async def test_potions_are_bought_before_a_trial(tmp_path: Path) -> None:
    """Seen live: with 28 of them left from the last try he went in again, and died again."""

    def rich(world: CourseWorld) -> None:
        knight(world)
        # They are bought twice: for the way through the castle, and for the trial.
        world.me = replace(world.me, zeny=900_000)
        dealer = next(npc for npc in world.npcs if npc.shop and npc.map == "prt_in")
        for item, kind in KINDS.items():
            NAMES.setdefault(item, kind.name)
            WEIGHTS.setdefault(item, kind.weight)
            CATEGORIES.setdefault(item, "healing")
        dealer.sells = (dealer.sells or frozenset()) | set(KINDS)
        world.prices |= {item: 500 for item in KINDS if item not in world.prices}

    run = Run(tmp_path, "rune_knight", 0, rich)
    world = run.world
    await run.until(lambda: world.me.map == "job3_rune01")
    world.bag = [item for item in world.bag if item.item_id not in KINDS]
    await run.until(lambda: world.me.map == "job3_rune02")
    assert sum(item.amount for item in world.bag if item.item_id in KINDS) > 10


@pytest.mark.parametrize("reckoned", [60_000, 20_000])
async def test_nobody_goes_into_the_trial_with_the_gear_of_a_novice(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, reckoned: int
) -> None:
    """Seen live: a lord knight of level 99 with a novice's scimitar and 15,000 Zeny died in it every ten minutes. And
    one with 1,664, on the way back to it."""

    def poor(world: CourseWorld) -> None:
        knight(world)
        world.me = replace(world.me, zeny=15_000 if reckoned == 60_000 else 1_664)

    price = {"gear": reckoned}
    monkeypatch.setattr(outfitting, "for_a_trial", lambda s, most: price["gear"])
    run = Run(tmp_path, "rune_knight", 0, poor)
    world = run.world
    await run.until(lambda: "先存到" in (run.controller.view().errand or ""))
    await run.until(lambda: world.me.map == FIELD)
    for _ in range(600):
        assert await run.controller.step()
        assert not world.me.map.startswith(("glast_01", "job3_")), "on the way to the trial again, without the gear"
    price["gear"], world.me = 0, replace(world.me, zeny=200_000)
    await run.until(lambda: world.me.map == "job3_rune02")
