"""presets/job_quests.json as it is shipped, and the settings that are made of it."""

from __future__ import annotations

from pathlib import Path

import pytest
from quest_world import HUNTER, PRESETS, ROOM_STEP, START_CELL, step_of

from ro_agent.behavior.job_quest.arena import MARGIN, _floor
from ro_agent.behavior.job_quest.floor import Floor, between, reaches
from ro_agent.config import job_quests, routes
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.route_layer import _all_there
from ro_agent.engine.types import Cell
from ro_agent.rules.names import id_of

ARENA = ROOM_STEP.trial["arena"]
PLACES = [
    (quest, step, item) for quest in job_quests.read(PRESETS).values() for step in quest.steps for item in step.items
]


@pytest.fixture
def loader(tmp_path: Path) -> FileProfileLoader:
    book = tmp_path / "設定.yaml"
    book.write_text("plans:\n  小弓: { route: 自動, job_change: [{ to: 弓箭手 }, { to: 獵人 }] }\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, book)


def test_every_material_can_be_found_somewhere_and_its_settings_load(loader: FileProfileLoader) -> None:
    for quest, step, item in PLACES:
        # Neither found nor sold: then the player is told what to do.
        assert item.places or item.shop or item.text, item
        if item.shop is not None:
            shopping = loader.load(job_quests.gather_name("小弓＠弓箭單人練功1", quest, step, item, None))
            town = shopping.settings.config.town_service
            assert (town.more_shops if item.shop.menu else [town.shop_npc]) == [item.shop.place], item
            # Under the name that the presets have for it, if they have one.
            rows = shopping.settings.items.supplies.items()
            supplies = {id_of(shopping.names, "item", ref): row for ref, row in rows}
            assert supplies[item.item].buy_to == item.count
        if not item.places and item.shop is None:
            # It may still lie in the storage.
            kept = loader.load(job_quests.gather_name("小弓", quest, step, item, None)).settings.items.supplies
            assert (kept[item.item].keep, kept[item.item].buy_to) == (item.count, 0)
        for number, place in enumerate(item.places):
            name = job_quests.gather_name("小弓＠弓箭單人練功1", quest, step, item, number)
            profile = loader.load(name)
            config = profile.settings.config
            assert profile.name == name and config.lock_map.map == place.map and config.lock_map.waypoints
            # By name where the presets have a rule for it already.
            rules = profile.settings.monsters.rules
            assert all((rules.get(mob) or rules[name]).policy == "attack" for mob, name in place.hunt)
            banned = {str(ref) for ref in profile.settings.monsters.ignore_list}
            assert not banned & {text for mob, name in place.hunt for text in (str(mob), name)}
            if item.quest:
                # Only one of them may be there: from place to place, and no blow for what is met on the way.
                assert config.teleport_search.enabled and profile.settings.monsters.default_policy == "retaliate"
                assert item.item not in profile.settings.items.supplies
                continue
            supply = profile.settings.items.supplies[item.item]
            assert (supply.min, supply.keep, supply.buy_to) == (0, item.count, 0)


def test_the_name_of_the_settings_goes_there_and_back(loader: FileProfileLoader) -> None:
    quest, step, item = PLACES[0]
    for base in ("小弓", "小弓＠弓箭單人1"):
        name = job_quests.gather_name(base, quest, step, item, 0)
        assert job_quests.is_gathering(name) and job_quests.without_gathering(name) == base
        assert job_quests.gather_name(name, quest, step, item, 1) == job_quests.gather_name(base, quest, step, item, 1)
    with pytest.raises(ConfigError):
        loader.load(f"小弓{routes.MARK}{job_quests.GATHER}獵人4002：沒有的東西1")


def test_the_kinds_of_one_map_are_hunted_together() -> None:
    """Seen live: ten each of four kinds in nif_fild01, one kind after the other, and 45 minutes for forty kills."""
    step = next(step for step in job_quests.read(PRESETS)["盧恩騎士"].steps if step.key == "3208")
    kinds = [item.item for item in step.items]
    hunted = [[mob for mob, _ in _all_there(step, item, item.places[0])] for item in step.items]
    assert hunted == [kinds[n:] for n in range(4)], "what is done already is left alone"


def test_the_quest_is_in_a_snapshot(loader: FileProfileLoader) -> None:
    profile = loader.load("小弓")
    assert profile.job_quests["獵人"] == HUNTER and profile.settings.config.job_change[1].at_job_level == 0
    assert LoadedProfile.from_snapshot(profile.to_snapshot()).job_quests == profile.job_quests


def test_every_state_of_the_quest_log_has_a_step() -> None:
    named = {number for step in HUNTER.steps for number in step.when.quests}
    assert named == HUNTER.quests


def cells(floor: Floor, start: Cell, way: list[Cell]) -> list[Cell]:
    return [cell for a, b in zip([start, *way], way, strict=False) for cell in (*between(a, b), b)]


def test_no_way_in_the_arena_touches_a_trap() -> None:
    floor, reach = _floor(ARENA), 9 - MARGIN
    assert floor.safe(START_CELL) and any("x" in row for row in floor.rows)
    stands: list[Cell] = [START_CELL]
    for x, y in ARENA["seen_at"]:

        def shoots(cell: Cell, goal: Cell = (x, y)) -> bool:
            return reaches(cell, goal, reach) and floor.sees(cell, goal)

        for start in list(stands):
            way = floor.way(start, shoots)
            assert way is not None, (start, (x, y))
            assert all(floor.safe(cell) for cell in cells(floor, start, way))
            stands += way[-1:]
    for x, y, tolerance in ARENA["then"]:

        def there(cell: Cell, goal: Cell = (x, y), near: int = tolerance) -> bool:
            return max(abs(cell[0] - goal[0]), abs(cell[1] - goal[1])) <= near

        for start in set(stands):
            way = floor.way(start, there)
            assert way is not None and all(floor.safe(cell) for cell in cells(floor, start, way))


def test_the_exam_has_one_answer_for_each_question() -> None:
    first = step_of(HUNTER, "talk", 4000)
    assert len({answer.zh for answer in first.answers}) == len(first.answers) == 10
