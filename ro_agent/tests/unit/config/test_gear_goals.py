"""presets/gear_goals.json as it is shipped: which gear a career wants, and how to come by it."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path

import pytest

import ro_agent
from ro_agent.config import gear_goals, job_quests
from ro_agent.config.gear_goals import SLOTS, GearGoals
from ro_agent.config.plan_name import PlanName
from ro_agent.rules import grounds, job_tree, refining
from ro_agent.rules.job_tree import FOURTH, HIGH_NOVICE

PRESETS = Path(ro_agent.__file__).parents[2] / "presets"
GOALS = gear_goals.read(PRESETS)
ALL = [(career, goal) for career in GOALS.careers.values() for goal in career.goals]


def test_every_career_is_a_fourth_job_with_all_that_comes_before_it() -> None:
    assert GOALS.careers
    for name, career in GOALS.careers.items():
        job = job_tree.find(name)
        assert job is not None and job.tier == FOURTH and job.name == name
        assert career.ids >= {0, HIGH_NOVICE, *job.every} and career.goals


def test_who_stays_a_novice_for_long_is_dressed_as_one() -> None:
    """The novice who wants to be a ninja waits until Base 50, the gunslinger until 30; the others are gone before a
    course is worth it. A novice can hold neither the ninja's shield nor a revolver."""
    young = {name: {goal.item for goal in career.goals if 0 in goal.jobs} for name, career in GOALS.careers.items()}
    assert young.pop("夜行使") == {15009, 2560, 2456, 5583, 15010, 2457}
    ninja = {15009, 2560, 2456, 5583, 13050, 15010, 2457, 13051, 15011, 2458}
    assert young.pop("流浪忍者") == young.pop("疾風忍者") == ninja
    assert not any(young.values())


def hunt_of(way: gear_goals.Way) -> job_quests.HuntingPlace:
    """As the engine of the quests does it."""
    piece = GOALS.pieces[way.piece]
    aim = "收集精煉用的" if piece.piece in refining.PLAIN | refining.ROUGH else "取得裝備"
    assert piece.aside and piece.goal == f"{aim}「{piece.name}」" and [step.do for step in piece.steps] == ["gather"]
    ((place,),) = (item.places for item in piece.steps[0].items)
    assert way.hunt is not None and place.map == way.hunt.map
    return place


def test_a_mini_boss_of_which_there_are_eighty_is_nobody_to_flee() -> None:
    """Seen live: a warlock of 173 flew from each Owl Duke (1320) of the tower, and from each Baron (1295), and never
    found the two that have the staff. Of the sorrow of Thanatos (1707) there are two."""
    (tower,) = {hunt_of(way).bosses for _, goal in ALL for way in goal.ways if way.hunt and way.hunt.map == "tha_t05"}
    assert tower == (1707,)


@pytest.mark.parametrize(("career", "goal"), ALL, ids=lambda row: getattr(row, "name", ""))
def test_every_goal_can_be_worn_and_come_by(career: gear_goals.Career, goal: gear_goals.Goal) -> None:
    assert goal.slot in SLOTS.values() and goal.slots & goal.slot
    assert goal.jobs and goal.jobs <= career.ids and goal.level >= goal.worn_from
    assert len(goal.cards) <= goal.holes and goal.ways
    courses = job_quests.read_chains(PRESETS)
    for way in goal.ways:
        if way.kind == "buy":
            assert way.shops and way.shops[0].price <= way.zeny and all(shop.town for shop in way.shops)
        elif way.kind == "drop":
            assert way.hunt is not None and way.hunt.most_ms > 0 and way.hunt.kills_h > 0
            assert {mob for mob, _ in hunt_of(way).hunt} == {prey.mob for prey in way.hunt.prey}
            assert all(prey.chance > 0 for prey in way.hunt.prey) and hunt_of(way).waypoints
        elif way.kind == "barter":
            # What is paid with comes from quests that say so, and the piece is what we are given.
            assert way.needs is not None and way.needs.parts and GOALS.pieces[way.piece].piece == goal.item
            brought = {courses[name].chain.brings[0] for part in way.needs.parts for name in part.quests}
            assert brought == {part.item for part in way.needs.parts}
        else:
            chain = courses[way.quest].chain
            assert way.kind == "quest" and chain is not None and goal.item in chain.gifts


def test_the_ore_for_what_has_to_be_refined_first_is_hunted_where_anybody_can() -> None:
    """Of a weapon of level 3 or 4 no dealer has the ore; the first two levels cost 200 and 1,000 Zeny each."""
    wanted = [goal for _, goal in ALL if goal.wear_at]
    ores = {
        way.material for goal in wanted for step in refining.steps_of(goal.item)[: goal.wear_at] for way in step.ways
    }
    assert wanted and ores & refining.PLAIN <= GOALS.ores.keys() | refining.ORE_ZENY.keys()
    for ore, ways in GOALS.ores.items():
        for way in ways:
            item, each = way.gives or (ore, 1)
            place, ((gather,),) = hunt_of(way), (step.items for step in GOALS.pieces[way.piece].steps)
            assert gather.item == item and gather.count == 5 * each
            assert way.hunt is not None and way.hunt.map in grounds.book().grounds
            assert {mob for mob, _ in place.hunt} == {prey.mob for prey in way.hunt.prey}


def test_nobody_without_such_a_piece_reads_of_ore() -> None:
    without = {name for name, career in GOALS.careers.items() if not any(goal.wear_at for goal in career.goals)}
    assert without and not GOALS.only(without).ores and GOALS.only({"盧恩龍爵"}).ores == GOALS.ores
    assert not any(piece.piece in refining.PLAIN | refining.ROUGH for piece in GOALS.only(without).pieces.values())


def test_a_snapshot_holds_all_of_it() -> None:
    assert GearGoals.from_data(GOALS.to_data()) == GOALS


def test_a_plan_has_only_the_list_of_its_own_career() -> None:
    assert GOALS.only({"風鷹狩獵者"}).pieces and not GOALS.only(()).pieces and not GOALS.only(()).careers


@pytest.mark.parametrize("name", GOALS.pieces)
def test_the_settings_for_a_hunt_find_it_again(name: str) -> None:
    piece = GOALS.pieces[name]
    for step in piece.steps:
        for item in step.items:
            for at in range(len(item.places)):
                errand = job_quests.gather_name("全自動＠弓箭單人練功7", piece, step, item, at)
                found = job_quests.find(GOALS.pieces, PlanName.parse(errand).sought)
                assert found == (step, item, item.places[at])


def test_what_falls_depends_on_the_difference_of_level() -> None:
    assert [GOALS.share(difference) for difference in (0, 3, 4, 9, 20, -3, -4, -20)] == [
        *(1.0, 1.0, 0.9, 0.8, 0.5),
        *(1.0, 0.9, 0.5),
    ]


def test_what_is_only_for_some_styles_is_not_for_somebody_who_says_none() -> None:
    career = replace(GOALS.careers["風鷹狩獵者"], styles=("弓箭",))
    goal = replace(career.goals[0], styles=())
    assert career.is_for(goal, "弓箭") and not career.is_for(goal, "獵鷹")
    assert career.is_for(goal, "") and not career.is_for(replace(goal, styles=("箭雨",)), "")
