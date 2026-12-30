"""The builder that finds the way through a map of many small floors: what the script of the instance says of doors."""

from __future__ import annotations

import sys
from pathlib import Path

import pytest

TOOLS = Path(__file__).parents[4] / "tools" / "datagen"
if not TOOLS.is_dir():
    pytest.skip("the tools are not here", allow_module_level=True)
sys.path.insert(0, str(TOOLS))

from maze import Door, Maze, doors_of  # noqa: E402

# Five floors in a row, ten cells each. From the second a door that a tree shuts, whose gardener lives on the third.
SCRIPT = """
1@mist,15,0,0\tscript\tRem's Tree\t527,{
\tcallfunc "F_Mora_Mist","shut";
OnInstanceInit:
\tmonster instance_mapname("1@mist"),25,0,"Rem the Gardener",2136,1,instance_npcname("Rem's Tree")+"::OnMyMobDead";
\tend;
}
1@mist,9,0,0\twarp\tone\t1,1,1@mist,11,0
1@mist,19,0,0\twarp\ttwo\t1,1,1@mist,21,0
1@mist,29,0,0\twarp\tback\t1,1,1@mist,12,0
1@mist,41,0,0\twarp\taside\t1,1,1@mist,11,0
1@mist,1,1,0\tscript\t#init\t844,{
OnInstanceInit:
\tdisablenpc instance_npcname("shut");
\tend;
}
1@mist,15,0,0\twarp\tshut\t1,1,1@mist,31,0\t//Rem
"""
WISH = {"text": "走迷宮", "start": [1, 0], "opens": [], "acts": [{"text": "洛基", "speaks": [[35, 0]]}]}


def maze() -> Maze:
    return Maze(doors_of(SCRIPT, "1@mist"), lambda cell: {(cell[0] // 10 * 10 + x, 0) for x in range(10)})


def test_a_shut_door_is_told_by_the_script_with_its_keeper() -> None:
    doors = {door.name: door for door in doors_of(SCRIPT, "1@mist", [(3, 0, 5, 0)])}
    assert doors[""] == Door((3, 0), (5, 0))
    assert doors["shut"] == Door((15, 0), (31, 0), "shut", (((25, 0), 2136),))
    assert [name for name, door in doors.items() if door.keepers] == ["shut"]


def test_the_way_leads_by_the_keeper_and_back_to_his_tree() -> None:
    here = maze()
    acts, wrong = here.acts(WISH)
    assert not wrong
    main = [(act["on"], act.get("treads") or act.get("kills") or act["speaks"][0]) for act in acts]
    first, second, third, fourth, fifth = (here.at((x, 0)) for x in (1, 11, 21, 31, 41))
    assert main == [
        (first, [9, 0]),
        (second, [19, 0]),
        (third, [2136]),
        (third, [29, 0]),
        (second, [15, 0]),
        (second, [15, 0]),
        (fourth, [35, 0]),
        # Whoever ends up on the floor that is on no way of ours.
        (fifth, [41, 0]),
    ]


def test_the_tree_is_cut_from_outside_the_door_that_it_opens() -> None:
    tree = next(act for act in maze().acts(WISH)[0] if act["text"].endswith("砍樹"))
    assert tree["back"] == [12, 0], "three cells from this door and from the two others of that floor"


def test_what_nothing_leads_to_is_said() -> None:
    assert maze().acts(WISH | {"acts": [{"text": "x", "speaks": [[45, 0]]}]})[1] == ["no way to 45 0"]


def test_a_round_sees_all_of_the_floor() -> None:
    wide = Maze([], lambda _: {(x, y) for x in range(40) for y in range(30)})
    points = wide.round(wide.at((0, 0)), (0, 0))
    assert all(min(max(abs(x - a), abs(y - b)) for a, b in points) <= 12 for x in range(40) for y in range(30))
    assert wide.rows(0)[:2] == [[0, 0, 39], [1, 0, 39]]


def test_a_door_that_the_script_opens_later_is_a_door_too() -> None:
    """``warp2(DISABLED)``: the water garden opens it when the floor is empty. It has no keeper to be looked for."""
    script = "1@mist,9,0,0\twarp2(DISABLED)\t#w2\t2,2,1@mist,11,0\n1@mist,19,0,0\twarp2\t#w3\t2,2,1@mist,21,0\n"
    assert doors_of(script, "1@mist") == [Door((9, 0), (11, 0), "#w2"), Door((19, 0), (21, 0), "#w3")]
