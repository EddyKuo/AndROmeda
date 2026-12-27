"""The wizard's trial: a room for each element, and guards that never move."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

import pytest
from scholar_world import COLD, FIRE, SOUL, THUNDER, MageWorld, mage, world_of

HYDRA, SPHERE, MANDRAGORA, GENERAL = 1068, 1142, 1020, 1277
WATER = {1158, 1074, 1066, 1067, 1141, 1242, 1138, HYDRA, SPHERE}
EARTH = {1057, 1105, 1103, 1121, 1060, 1023, 1176, MANDRAGORA}


def rooted(world: MageWorld) -> None:
    world.rooted = {HYDRA: 7, MANDRAGORA: 4, GENERAL: 3, SPHERE: 5}


@pytest.mark.parametrize(
    ("levels", "water", "earth", "fire"),
    [
        ({"FIRE": 10, "COLD": 5, "THUNDER": 4, "SIGHT": 1}, THUNDER, FIRE, COLD),
        ({"COLD": 10, "THUNDER": 10, "SIGHT": 1}, THUNDER, COLD, COLD),
        ({"SOUL": 10, "COLD": 5, "THUNDER": 4, "SIGHT": 1}, THUNDER, COLD, COLD),
        ({"SOUL": 10}, SOUL, SOUL, SOUL),
    ],
)
async def test_each_room_gets_its_element_as_far_as_it_is_learned(
    tmp_path: Path, levels: dict[str, int], water: int, earth: int, fire: int
) -> None:
    run = mage(tmp_path, "wizard", rooted, **levels)
    await run.until(run.changed)
    world = world_of(run)
    # The second one is the wait for being carried out.
    assert world.ended == ["passed", "passed"]
    inside = world.cast[world.cast.index(next(c for c in world.cast if c[2] in WATER)) :]
    for skill, _, mob, _ in inside:
        assert skill == (water if mob in WATER else earth if mob in EARTH else fire)


async def test_who_never_moves_is_struck_from_out_of_its_reach(tmp_path: Path) -> None:
    run = mage(tmp_path, "wizard", rooted)
    await run.until(run.changed)
    world = world_of(run)
    far = [apart for _, _, mob, apart in world.cast if mob in (HYDRA, SPHERE, MANDRAGORA, GENERAL)]
    assert len(far) >= 14 and min(far) >= 8
    # At most while walking off, when they come up around us.
    assert world.bitten <= 8


async def test_hp_and_sp_are_full_before_the_waiting_room(tmp_path: Path) -> None:
    run = mage(tmp_path, "wizard", rooted)
    await run.until(lambda: run.world.entered > 0)
    assert all(share >= 95 for share in world_of(run).fresh[0])


async def test_lost_hp_come_back_by_potion_and_not_by_sitting(tmp_path: Path) -> None:
    """Seen live: seven times two minutes on the floor before the trial, with thirty potions in the bag."""
    run = mage(tmp_path, "wizard", rooted)
    await run.until(lambda: run.world.me.map == "job_wiz")
    run.world.give(504, 30)
    me = run.world.me
    run.world.me = replace(me, hp=(me.max_hp or 0) * 8 // 10, sp=me.max_sp)
    before = len(run.reasons)
    await run.until(lambda: run.world.entered > 0)
    assert not any("進場前先休息" in why for why in run.reasons[before:])
    assert world_of(run).fresh[0][0] >= 95


async def test_after_the_last_guard_nobody_walks_off_before_the_door_opens(tmp_path: Path) -> None:
    run = mage(tmp_path, "wizard", rooted)
    await run.until(lambda: any(quest.quest_id == 9018 for quest in run.world.quests))
    await run.until(lambda: run.world.me.map != "job_wiz")
    assert run.world.me.map == "gef_tower" and run.world.ended == ["passed", "passed"]
