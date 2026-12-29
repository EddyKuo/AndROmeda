"""What tools/datagen/build_agent_gear_goals.py finds wrong in a file of goals, with a small made-up book of items."""

from __future__ import annotations

import sys
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "datagen"))

goals = pytest.importorskip("build_agent_gear_goals")
crafts = pytest.importorskip("gear_crafts")

BOW = {"Type": "Weapon", "SubType": "Bow", "Jobs": {"Archer": True, "Hunter": True}, "Refineable": True, "Slots": 1}
BOW |= {"Locations": {"Both_Hand": True}, "EquipLevelMin": 33}
ITEMS: dict[int, dict[str, Any]] = {
    1: BOW,
    2: BOW | {"Classes": {"Fourth": True}, "EquipLevelMin": 100},
    3: BOW | {"Jobs": {"Knight": True}},
    4: {"Type": "Card", "Locations": {"Right_Hand": True}},
    5: {"Type": "Card", "Locations": {"Shoes": True}},
}


CRAFTS = ("老鐵匠", 1, 50), ("別人", 3, 0)


def wrong(**goal: Any) -> list[str]:
    source = SimpleNamespace(items=ITEMS, item=lambda number: f"item {number}")
    shops = [{"at": ["payon_in01", 1, 1], "price": 500, "town": "payon", "near": ["payon_in01", "payon"]}]
    book = SimpleNamespace(src=source, styles={11: ["弓箭"]}, sellers=lambda item: shops, courses={"課程": {1}})
    book.crafts = {name: {"item": item, "level": level} for name, item, level in CRAFTS}
    row = {"from": 40, "slot": "right_hand", "item": 1, "get": [{"buy": True}], "why": "so"} | goal
    career = goals.Career(book, "windhawk", {"career": "風鷹狩獵者", "goals": [row]})
    career.build()
    return career.wrong


def test_a_good_goal_has_nothing_wrong_with_it() -> None:
    assert wrong() == [] and wrong(refine=7, cards=[4], styles=["弓箭"], get=[{"quest": "課程"}]) == []


@pytest.mark.parametrize(
    ("goal", "said"),
    [
        ({"item": 99}, "no such piece"),
        ({"item": 3}, "no job on the way"),
        ({"item": 2, "from": 100}, "before 200"),
        ({"from": 20}, "worn from 33"),
        ({"until": 30}, "until 30"),
        ({"slot": "shoes"}, "not worn as shoes"),
        ({"slot": "feet"}, "is none of"),
        ({"cards": [4, 4]}, "2 cards"),
        ({"cards": [5]}, "does not go into it"),
        ({"cards": [1]}, "is no card"),
        ({"refine": 21}, "cannot be refined"),
        ({"styles": ["火"]}, "no style"),
        ({"why": ""}, "nobody says why"),
        ({"get": []}, "no way to get it"),
        ({"get": [{"buy": True, "zeny": 400}]}, "asks 500"),
        ({"get": [{"buy": True, "quest": "課程"}]}, "one of"),
        ({"get": [{"quest": "別的"}]}, "no course"),
        ({"get": [{"buy": True, "hours": 1}]}, "nobody reads ['hours']"),
        ({"color": "red"}, "nobody reads ['color']"),
        ({"refine": 5, "wear_at": 6}, "worn from +6"),
        ({"wear_at": 1}, "worn from +1"),
        ({"get": [{"craft": "誰"}]}, "nobody makes"),
        ({"get": [{"craft": "別人"}]}, "is another piece"),
    ],
)
def test_what_is_wrong_is_told(goal: dict[str, Any], said: str) -> None:
    assert any(said in text for text in wrong(**goal)), wrong(**goal)


SMITH = """
geffen_in,144,166,3	script	Old Smith	63,{
	switch(select("What is it?:...")) {
	case 1:
		if (countitem(999) > 49 && Zeny > 1999) {
			delitem 999,50;  //Steel
			set Zeny,Zeny-2000;
			getitem 2292,1; // Welding_Mask
			close;
		}
		delitem 998,1;
		getitem 2293,1;
		close;
	}
}

geffen_in,1,1,3	script	Somebody	63,{
	delitem 999,1;
	getitem 2292,1;
}
"""


def craft(
    item: int = 2292, has: dict[int, int] | None = None, count: int = 50, fee: int = 2_000, cost: int = 2_000
) -> Any:
    made = object.__new__(crafts.Craft)
    made.wrong, made.script, made.src = [], SMITH, SimpleNamespace(item_ids={})
    talk = {
        "when": {"has": has or {999: 50}},
        "do": "talk",
        "cost": cost,
        "npc": {"map": "geffen_in", "x": 144, "y": 166},
    }
    gather = {"when": {}, "do": "gather", "items": [{"item": 999, "count": count}]}
    made.data = {"item": item, "zeny": fee, "steps": [talk, gather]}
    made.check()
    return made.wrong


def test_what_an_npc_makes_is_compared_with_his_script() -> None:
    assert craft() == []
    assert "nobody at" in craft(fee=1_999, cost=1_999)[0] and "nobody at" in craft(item=2293)[0]
    assert "what is gathered" in craft(count=49)[0]
    assert "the talk costs 0" in craft(cost=0)[0]
    assert "nobody at" in craft(has={999: 1}, count=1, fee=0, cost=0)[0], "that is another NPC"


def test_a_smith_forges_with_the_hammer_for_the_level_of_the_weapon(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    (tmp_path / "db/re").mkdir(parents=True)
    rows = "// id, item, level, skill\n1,1201,1,98,1,998,1,909,10\n2,1219,3,98,3,984,4\n9,501,21,228,1,507,1\n"
    (tmp_path / "db/re/produce_db.txt").write_text(rows, encoding="utf-8")
    known = {998, 909}
    book = SimpleNamespace(
        src=SimpleNamespace(rathena=tmp_path, item=lambda number: f"item {number}"),
        wrong=[],
        grounds=lambda item, level: [{"map": "mjo_dun03", "monster": 1169}] if item in known else [],
        ground=lambda place, *mobs: {"map": place},
        sellers=lambda item: [],
        who_drops=lambda item: "nobody",
        part=lambda item: {"item": item["item"], "count": item["count"], "hunts": []},
    )
    monkeypatch.setattr(crafts, "_buy_hammer", lambda book, level, has: {"do": "talk", "level": level})
    made = crafts.forged(book, 1201)
    assert [step["do"] for step in made["steps"]] == ["make", "talk", "gather"]
    assert made["steps"][0]["when"]["has"] == {"998": 1, "909": 10, "613": 1} and made["steps"][0]["tool"] == 613
    assert made["needs"]["skill"] == [98, 1] and made["needs"]["parts"][-1]["price"] == 1_000
    assert "984 item 984: nobody" in crafts.forged(book, 1219)
    assert "no smith" in crafts.forged(book, 501) and "no smith" in crafts.forged(book, 7)
