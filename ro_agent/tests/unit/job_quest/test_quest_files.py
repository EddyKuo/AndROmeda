"""The files of the quests say nothing that no builder reads: a field with a slip in its name would only be missing, and
the quest go another way. Without rathena, so this holds without a new build of the presets."""

from __future__ import annotations

import importlib.util
import re
import sys
import zlib
from collections.abc import Callable
from itertools import pairwise
from pathlib import Path
from types import ModuleType, SimpleNamespace
from typing import Any

import pytest
from ruamel.yaml import YAML

from ro_agent.rules.story_gear import STORY_GEAR

ROOT = Path(__file__).parents[4]
TOOLS = ROOT / "tools" / "datagen"
if not TOOLS.is_dir():
    pytest.skip("the tools are not here", allow_module_level=True)


def tool(name: str) -> ModuleType:
    spec = importlib.util.spec_from_file_location(name, TOOLS / f"{name}.py")
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


files = tool("quest_files")
prey = tool("prey_spots")


def read(folder: str, name: str) -> dict[str, Any]:
    text = (ROOT / "ro_agent" / f"{folder}_quests" / f"{name}.yaml").read_text(encoding="utf-8")
    found: dict[str, Any] = YAML(typ="safe").load(text)
    return found


def test_the_gear_that_a_story_gives_is_never_sold() -> None:
    """``never_sell`` holds only while the quest is under way: what it leaves us with stands in rules/story_gear.py."""
    knife, given = 1201, set()
    for path in (ROOT / "ro_agent" / "story_quests").glob("*.yaml"):
        data = read("story", path.stem)
        given |= {row["item"] for row in data.get("reward") or ()} | {*data.get("never_sell", ())}
    assert given >= STORY_GEAR
    book = ROOT / "upstream" / "rathena" / "db" / "re" / "item_db_equip.yml"
    if not book.is_file():
        pytest.skip("no rathena here to say what is gear")
    gear = {int(found) for found in re.findall(r"^  - Id: (\d+)$", book.read_text(encoding="utf-8"), re.M)}
    assert (given & gear) - {knife} == STORY_GEAR


def step_with(data: dict[str, Any], name: str) -> dict[str, Any]:
    found: dict[str, Any] = next(step for step in data["steps"] if name in step or name in step["when"])
    return found


@pytest.mark.parametrize("folder", ["job", "eden", "exp", "skill", "story"])
def test_every_field_of_every_file_is_known(folder: str) -> None:
    names = [path.stem for path in sorted((ROOT / "ro_agent" / f"{folder}_quests").glob("*.yaml"))]
    assert names
    assert {name: wrong for name in names if (wrong := files.strange(folder, read(folder, name)))} == {}


def test_every_field_of_every_shared_part_is_known() -> None:
    names = [path.stem for path in sorted((ROOT / "ro_agent" / "job_quests" / "parts").glob("*.yaml"))]
    assert names and not [wrong for name in names for wrong in files.strange("part", read("job", f"parts/{name}"))]


def misspelt(name: str, wrong: str) -> Callable[[dict[str, Any]], None]:
    def change(data: dict[str, Any]) -> None:
        step = step_with(data, name)
        row = step if name in step else step["when"]
        row[wrong] = row.pop(name)

    return change


@pytest.mark.parametrize(
    ("folder", "file", "change", "wrong"),
    [
        ("job", "rebirth", misspelt("penniless", "peniless"), "peniless"),
        ("job", "rebirth", misspelt("bare", "baer"), "baer"),
        ("job", "rebirth", misspelt("cost", "costs"), "costs"),
        ("job", "rebirth", misspelt("order", "oder"), "oder"),
        # Nothing is left of the whole trial, or of one of its rooms.
        ("job", "knight", lambda data: step_with(data, "trial_data")["trial_data"].update(kind="coarse"), "coarse"),
        (
            "job",
            "knight",
            lambda data: step_with(data, "trial_data")["trial_data"]["rooms"][0]["legs"][0].update(holds=3),
            "holds",
        ),
        ("job", "crusader", lambda data: data["pre"].update(await_=[]), "await_"),
        # Beside a part nothing else is read.
        ("job", "crusader", lambda data: step_with(data, "part").update(do="talk"), "do"),
        ("eden", "gear2_60_comodo", lambda data: data["steps"][0].update(job=["Knight"]), "job"),
        ("exp", "eden_b11", lambda data: data["each"][0].update(untill=20), "untill"),
        ("skill", "arrow_crafting", lambda data: data["steps"][0]["npc"].update(z=1), "z"),
    ],
)
def test_a_slip_in_a_name_is_told(folder: str, file: str, change: Callable[[dict[str, Any]], None], wrong: str) -> None:
    data = read(folder, file)
    assert not files.strange(folder, data)
    change(data)
    found = files.strange(folder, data)
    assert len(found) == 1 and wrong in found[0]


def test_what_only_the_eden_builder_reads_is_strange_elsewhere() -> None:
    data = read("job", "knight")
    data["steps"][0]["when"]["base_level"] = 50
    assert files.strange("job", data)


def test_jobs_that_there_are_not() -> None:
    fits, wrong = files.who_fits([{"jobs": ["Knight"]}])
    assert 7 in fits and 1 not in fits and not wrong
    assert files.who_fits([{"jobs": ["Kinght", "Wizard"]}])[1] == ["no job Kinght"]
    # A novice is named alone, for all the others come after him.
    assert files.who_fits([{}, {"jobs_only": ["Novice", "Novice_High"]}]) == ([0, 4001], [])


def test_a_course_that_nobody_can_go_through() -> None:
    # Nobody at all would be read as everybody.
    assert files.who_fits([{"jobs": ["Knight"]}, {"jobs": ["Wizard"]}])[1]
    assert files.who_fits([{}, {}]) == ([], [])


@pytest.mark.parametrize(
    ("landing", "amount", "open_to_us", "why"),
    [
        (("there",), 40, 100, None),
        ((), 40, 100, "the free warper does not go"),
        (("there",), 5, 100, "only 5 of 1002"),
        (("there",), 50, 3, "3% of the map"),
    ],
)
def test_a_place_that_is_left_out_is_told(
    monkeypatch: pytest.MonkeyPatch, landing: tuple[str, ...], amount: int, open_to_us: int, why: str | None
) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    # The builders read their files with it; nothing is read here.
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    ground = SimpleNamespace(landing=landing, part=lambda _place: (0, open_to_us))
    world = SimpleNamespace(spawns={"there": {1002: (amount, 0)}})
    job = object.__new__(jobs.Job)
    job.data = {"quest_ids": []}
    job.src = SimpleNamespace(
        tables=SimpleNamespace(world=world, ground=ground),
        drops=lambda _mob, _item, _quests: True,
        item=lambda _item: "傑勒比結晶",
    )
    job.wrong, job.left_out = [], []
    job.ground = lambda place, _mob, _here: {"map": place}
    source = {"monster": 1002, "map": "there"}
    found = job.place("step 3", 909, source, [source])
    assert job.wrong == [] and (found is None) is (why is not None)
    if why is None:
        assert job.left_out == []
    else:
        assert len(job.left_out) == 1 and why in job.left_out[0] and "傑勒比結晶" in job.left_out[0]


@pytest.mark.parametrize(
    ("step", "why"),
    [({}, True), ({"stand": [0, 1]}, False), ({"npc": {"map": "cave", "x": 1, "y": 1, "touch": True}}, False)],
)
def test_nobody_steps_on_a_trunk_that_stands_in_the_wall(
    monkeypatch: pytest.MonkeyPatch, step: dict[str, Any], why: bool
) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    # A wall at 1, 0 and floor everywhere else.
    ground = SimpleNamespace(packed={"cave": (2, 2, zlib.compress(bytes((0, 1, 0, 0))))})
    job = object.__new__(jobs.Job)
    job.src = object.__new__(jobs.Sources)
    job.src.tables = SimpleNamespace(ground=ground)
    job.wrong = []
    job.stands_on("step 3", {"npc": {"map": "cave", "x": 1, "y": 0, "touch": True}} | step)
    assert bool(job.wrong) is why


def test_the_numbers_of_a_lock_stand_in_the_script_in_this_order(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    job = object.__new__(tool("build_agent_jobs").Job)
    job.script, job.spoken, job.wrong = 'callfunc("F_lock",4,4,3);', "", []
    lock = {"inputs": [{"kind": "number", "in_turn": [4, 4, 3]}]}
    assert job.inputs("step 3", lock) == [[4, "", "", False, 1], [4, "", "", False, 2], [3, "", "", False, 3]]
    assert not job.wrong
    job.inputs("step 3", {"inputs": [{"kind": "number", "in_turn": [4, 3, 4]}]})
    assert job.wrong


def test_the_monsters_of_one_map_count_together(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seven of each of two kinds are fourteen to find, for they are hunted together."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    job = object.__new__(jobs.Job)
    job.data = {"quest_ids": []}
    ground = SimpleNamespace(landing=("there",), part=lambda _place: (0, 100))
    world = SimpleNamespace(spawns={"there": {1002: (7, 0), 1113: (7, 0)}})
    job.src = SimpleNamespace(
        tables=SimpleNamespace(world=world, ground=ground),
        drops=lambda _mob, _item, _quests: True,
        item=lambda _item: "",
    )
    job.wrong, job.left_out = [], []
    job.ground = lambda place, _mob, _here: {"map": place}
    both = [{"monster": mob, "map": "there"} for mob in (1002, 1113)]
    assert job.place("step 3", 909, both[0], both[:1]) is None
    assert job.place("step 3", 909, both[0], both) == {"map": "there"}


def test_who_calls_the_one_that_is_wanted_is_struck_as_well(monkeypatch: pytest.MonkeyPatch) -> None:
    """Ten bugs live in the Flaming Basin, and each of the ten pits there lets out three more."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    job = object.__new__(jobs.Job)
    job.data = {"quest_ids": []}
    here = {3027: (10, 0), 3026: (10, 0), 3020: (30, 0)}
    world = SimpleNamespace(spawns={"there": here}, mobs={mob: {"AegisName": str(mob)} for mob in here})
    job.src = SimpleNamespace(
        tables=SimpleNamespace(
            world=world,
            ground=SimpleNamespace(landing=("there",), part=lambda _place: (0, 100)),
            monster=lambda name: [int(name), name],
        ),
        drops=lambda _mob, _item, _quests: True,
        called={3026: {3027}},
    )
    job.wrong, job.left_out = [], []
    job.ground = lambda place, mob, _here: {"map": place, "hunt": [[mob, str(mob)]]}
    source = {"monster": 3027, "map": "there", "also": [3026]}
    assert job.place("step 3", 6689, source, [source])["hunt"] == [[3027, "3027"], [3026, "3026"]] and not job.wrong
    source["also"] = [3020]
    assert job.place("step 3", 6689, source, [source])["hunt"] == [[3027, "3027"]]
    assert job.wrong == ["step 3: 3020 does not call 3027, or does not live on there"]


@pytest.mark.parametrize(
    ("row", "many", "fled"),
    [
        ({"Class": "Boss", "MvpExp": 1}, 15, True),
        ({"Class": "Boss"}, 1, True),
        ({"Class": "Boss"}, 15, False),
        ({}, 1, False),
    ],
)
def test_a_crowd_of_bosses_without_a_reward_is_not_fled(
    monkeypatch: pytest.MonkeyPatch, row: dict[str, Any], many: int, fled: bool
) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    sources = object.__new__(tool("build_agent_jobs").Sources)
    sources.tables = SimpleNamespace(world=SimpleNamespace(mobs={1918: row}))
    assert sources.is_fled(1918, many) is fled


@pytest.mark.parametrize(("cell", "wrong"), [((51, 256), 1), ((50, 254), 1), ((49, 254), 0), ((52, 257), 0)])
def test_whoever_speaks_beside_a_portal_needs_a_cell_to_stand_on(
    monkeypatch: pytest.MonkeyPatch, cell: tuple[int, int], wrong: int
) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    job = object.__new__(jobs.Job)
    warps = {"verus03": [(52, 254, 1, 1)]}
    job.src, job.wrong = SimpleNamespace(tables=SimpleNamespace(ground=SimpleNamespace(warps=warps))), []
    job.beside_portals("step 3", [["verus03", *cell], ["prontera", *cell]])
    assert len(job.wrong) == wrong


def test_what_a_talk_gave_for_a_later_step_is_kept(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    steps = [
        {"when": {"has": {"6756": 8, "501": 1}}},
        {"when": {}, "items": [{"item": 501, "from": []}]},
        # Its number is that of a monster.
        {"when": {"has_any": {"3026": 1}}, "items": [{"item": 3026, "quest": 11355}]},
    ]
    assert tool("build_agent_story_quests").Piece.given(steps) == {6756, 3026}


def test_what_a_piece_hands_out_on_its_way_does_not_show_that_it_is_over(monkeypatch: pytest.MonkeyPatch) -> None:
    """The prisoners below Prontera: the first of eight already gives the errand that he has for us every day."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    kind = tool("build_agent_story_quests").Book
    book = kind.__new__(kind)
    first = {"name": "巡視", "chapter": "一", "quest_ids": [1], "gives": [7]}
    daily = {"name": "差事", "chapter": "一", "quest_ids": [7, 8], "after": "巡視"}
    book.files = {"a_01_x": first, "a_02_y": daily}
    book.by_name = {row["name"]: row for row in book.files.values()}
    assert book.shown_later("巡視") == {8}
    assert not book.wrong()
    first["gives"] = [7, 9]
    assert [row for row in book.wrong() if "[9]" in row]


def test_some_things_fall_only_while_the_quest_is_in_the_log(monkeypatch: pytest.MonkeyPatch) -> None:
    """The control devices of the robots in Verus (quest_db.yml 7615), which mob_db.yml knows nothing of."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    source = object.__new__(jobs.Sources)
    mobs = {3154: {"AegisName": "RECON_ROBOT", "Drops": [{"Item": "Iron_Bug"}]}, 1002: {"AegisName": "PORING"}}
    source.tables = SimpleNamespace(world=SimpleNamespace(mobs=mobs))
    source.item_ids = {"Iron_Bug": 11597, "Power_Control_Device": 6749, "Clover": 7}
    source.quest_drops = {7615: {("RECON_ROBOT", "Power_Control_Device")}, 1: {(None, "Clover")}}
    assert source.drops(3154, 11597) and not source.drops(3154, 6749)
    assert source.drops(3154, 6749, [7615]) and not source.drops(1002, 6749, [7615])
    assert source.drops(1002, 7, [7615, 1])


@pytest.mark.parametrize(
    ("counts_on", "named", "hunted", "wrong"),
    [
        ("there", (), ["Poring", "Drops"], None),
        ("there", ("DROPS",), ["Drops"], None),
        ("elsewhere", (), ["Poring", "Drops"], "counts on"),
        ("there", ("MASTERING",), None, "nothing of it lives"),
    ],
)
def test_a_quest_that_counts_whatever_falls_on_a_map(
    monkeypatch: pytest.MonkeyPatch, counts_on: str, named: tuple[str, ...], hunted: list[str] | None, wrong: str | None
) -> None:
    """Neither the plants nor the boss of the map are gone after."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    job = object.__new__(jobs.Job)
    mobs: dict[int, dict[str, Any]] = {
        1002: {"AegisName": "PORING"},
        1113: {"AegisName": "DROPS"},
        1078: {"AegisName": "RED_PLANT", "Ai": "Plant"},
        1090: {"AegisName": "MASTERING", "Class": "Boss"},
    }
    monkeypatch.setattr(jobs, "is_plant", lambda mob: "Ai" in mob)
    monkeypatch.setattr(jobs, "is_boss", lambda mob: "Class" in mob)
    job.src = SimpleNamespace(
        quests={7: [{"Location": counts_on, "Count": 10, "MapMobTargets": dict.fromkeys(named, True)}]},
        kills={7: {(0, 10)}},
        tables=SimpleNamespace(
            world=SimpleNamespace(spawns={"there": dict.fromkeys(mobs, (10, 0))}, mobs=mobs),
            ground=SimpleNamespace(landing=("there",)),
            monster=lambda aegis: aegis.capitalize(),
        ),
    )
    job.wrong = []
    job.ground = lambda place, _mob, _here: {"map": place}
    got = job.kill("step 3", {"kill": 0, "quest": 7, "count": 10, "from": [{"map": "there"}]})
    assert (got["item"], got["quest"], got["count"]) == (0, 7, 10)
    assert [place["hunt"] for place in got["from"]] == ([hunted] if hunted else [])
    assert len(job.wrong) == (wrong is not None) and (wrong is None or wrong in job.wrong[0])


def test_in_an_instance_people_stand_where_the_script_sends_them(monkeypatch: pytest.MonkeyPatch) -> None:
    """They go ahead of us: Miriam is put at 124,17 and listens to us at 124,97. A slip in a number is still told."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    told: list[Any] = []
    script = """1@adv,124,17,7\tscript\tMiriam\tEP18_NPC_MIRIAM,{
\tnpcwalkto 136,46;
\tunitwalk getnpcid(0), 124,97, instance_npcname("Miriam") + "::OnMiddle3";
\tunitwalk 'guide,45,48, instance_npcname("Almond#amond01") + "::OnEvent01";
}"""
    floor = {(x, y) for x in range(200) for y in range(200)}
    job = SimpleNamespace(
        script=script,
        src=SimpleNamespace(
            walkable_from=lambda *_: floor, items={501: ""}, tables=SimpleNamespace(world=SimpleNamespace(mobs={}))
        ),
        stands=lambda _, npc: told.append((npc["x"], npc["y"])),
        bad=told.append,
    )
    acts = [
        {"text": "a", "speaks": [[136, 46]]},
        {"text": "b", "treads": [124, 93], "until": {"out": [[124, 97]]}},
        {"text": "c", "speaks": [[124, 79]]},
        {"text": "d", "speaks": [[45, 48]]},
    ]
    jobs.tour(job, {"trial_data": {"map": "1@adv", "start": [123, 17], "acts": acts}})
    assert told == [(124, 79)]


def test_a_quest_that_counts_a_race_from_some_level_on(monkeypatch: pytest.MonkeyPatch) -> None:
    """The training of the Richards: fifty animals from level 140 on, wherever one likes to look for them."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    monkeypatch.setitem(sys.modules, "build_agent_eden_quests", SimpleNamespace(names_in=None))
    exp = tool("build_agent_exp_quests")
    quest = object.__new__(exp.Quest)
    mobs: dict[int, dict[str, Any]] = {
        3443: {"AegisName": "TAFFY", "Level": 145, "Race": "Brute"},
        1002: {"AegisName": "PORING", "Level": 1, "Race": "Plant"},
        1063: {"AegisName": "LUNATIC", "Level": 3, "Race": "Brute"},
        3444: {"AegisName": "WATCHER", "Level": 145},
        3450: {"AegisName": "BIJOU", "Level": 170, "Race": "Brute", "Class": "Boss"},
    }
    monkeypatch.setattr(exp, "is_plant", lambda _: False)
    monkeypatch.setattr(exp, "is_boss", lambda mob: "Class" in mob)
    quest.src = SimpleNamespace(
        quests={5405: [{"Id": 1, "Count": 50, "Race": "Brute", "MinLevel": 140}]},
        tables=SimpleNamespace(
            world=SimpleNamespace(spawns={"prison": dict.fromkeys(mobs, (5, 0))}, mobs=mobs, spots={}),
            monster=lambda aegis: (0, aegis.capitalize()),
        ),
        is_floor=lambda *_: True,
    )
    quest.ids, quest.on, quest.data, quest.entry, quest.wrong = [5405], "prison", {}, {"count": 50}, []
    quest.ground = lambda place, _mob, _here: {"map": place, "bosses": []}
    got = quest.kill("step 2", {"kill": 0, "quest": 5405, "count": 50})
    assert (got["item"], [place["hunt"] for place in got["from"]], quest.wrong) == (0, [[(0, "Taffy")]], [])
    # Like the sea anemones in the sewer of Rock Ridge: all of them in one corner.
    for spots, goes_to in (((50, 259, 10, 6, 20),), [[50, 259]]), (((0, 0, 0, 0, 20),), None):
        quest.src.tables.world.spots = {"prison": {3443: spots}}
        assert quest.kill("step 2", {"kill": 0, "quest": 5405, "count": 50})["from"][0].get("waypoints") == goes_to


def test_the_way_to_a_thousand_porings_goes_where_they_are_put() -> None:
    """prt_fild08 as in rathena: 60 in three corners of the north, 20 anywhere. Walking round all of the map a novice
    found one every 22 seconds."""
    grid = [[x, y] for y in range(20, 400, 40) for x in range(20, 400, 40)]
    corners = [(94, 335, 50, 50, 20), (166, 334, 50, 50, 20), (253, 337, 50, 50, 20)]
    way = prey.where_most_are(grid, [*corners, (0, 0, 0, 0, 20)], 40)
    assert 10 <= len(way) <= 24
    assert all(y >= 260 and x <= 340 for x, y in way), way
    assert prey.where_most_are(grid, [(0, 0, 0, 0, 200)], 40) == grid, "anywhere: nothing to leave out"
    assert prey.where_most_are(grid, [], 40) == grid


def test_a_private_instance_may_be_opened_by_one_and_entered_through_another(monkeypatch: pytest.MonkeyPatch) -> None:
    """The Ritual of Blessing: a mage of the court opens it, and the door is a portal beside him."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    instance = tool("build_agent_jobs").instance
    mage, door = {"map": "prt_lib", "x": 91, "y": 85}, {"map": "prt_lib", "x": 88, "y": 90}
    step = {"do": "instance", "npc": mage, "create": [{"en": "Enter now."}], "enter": [{"en": "Enter."}]}
    made = instance(step | {"through": door})
    assert [stop["npc"] for stop in made["stops"]] == [mage, door] and "through" not in made
    assert [stop["npc"] for stop in instance(step)["stops"]] == [mage, mage]


def test_each_of_several_people_may_say_where_to_stand(monkeypatch: pytest.MonkeyPatch) -> None:
    """The rock at rockrdg2 279,313: who knocks from the near side has the one it calls out in view."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    job = object.__new__(tool("build_agent_jobs").Job)
    job.wrong, job.npc, job.answers, job.inputs = [], lambda *_: {"npcs": []}, lambda *_: [], lambda *_: []
    job.src = SimpleNamespace(room_around=lambda place, cell: {cell} if cell == (283, 312) else set())
    rock = {"npc": {"map": "rockrdg2", "x": 279, "y": 313}}
    assert "stand" not in job.stop("step 1", rock)
    assert job.stop("step 1", rock | {"stand": [283, 312]})["stand"] == [283, 312] and not job.wrong
    job.stop("step 1", rock | {"stand": [281, 313]})
    assert job.wrong == ["step 1: nobody can stand at [281, 313]"]


def test_somebody_may_live_behind_more_doors_than_usual(monkeypatch: pytest.MonkeyPatch) -> None:
    """The mayor of Eclage: four doors from the town, where three are searched."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    sources = object.__new__(tool("build_agent_jobs").Sources)
    halls = ["ecl_in03", "ecl_hub01", "ecl_in02", "ecl_in01", "eclage", "ecl_fild01"]
    sources.ways_in = {(inner, 0): {(outer, 0)} for inner, outer in pairwise(halls)}
    assert sources.near("ecl_in03") == halls[:4]
    assert sources.near("ecl_in03", None, 4) == halls[:5]


@pytest.mark.parametrize(("second", "wrong"), [(22194, 0), (22195, 1)])
def test_one_of_several_quests_is_drawn_and_each_counts_something_else(
    monkeypatch: pytest.MonkeyPatch, second: int, wrong: int
) -> None:
    """Terremotus in the garden of time: 50 of each of two kinds, and which two is drawn."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    quest = object.__new__(tool("build_agent_exp_quests").Quest)
    quest.data, quest.ids, quest.wrong, quest.script = {}, [12621, 12622], [], "12621 12622 13890900"
    quest.entry = {
        "exp": [13890900, 0],
        "counts": {12621: {22192: 50, 22195: 50}, 12622: {22193: 50, second: 50}},
    }
    counted = {12621: (22192, 22195), 12622: (22193, 22194)}
    quest.src = SimpleNamespace(
        quests={one: [{"Mob": f"M{mob}", "Count": 50} for mob in mobs] for one, mobs in counted.items()},
        tables=SimpleNamespace(
            world=SimpleNamespace(mobs={mob: {"AegisName": f"M{mob}"} for mob in range(22192, 22196)})
        ),
    )
    quest.check_words()
    assert len(quest.wrong) == wrong


@pytest.mark.parametrize(("times", "wrong"), [(10, 0), (5, 1)])
def test_experience_that_is_given_in_parts(monkeypatch: pytest.MonkeyPatch, times: int, wrong: int) -> None:
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    quest = object.__new__(tool("build_agent_exp_quests").Quest)
    quest.data, quest.wrong, quest.check_words = {"by_words": True}, [], lambda: None
    quest.entry = {"exp_times": times}
    quest.script = "for ( .@i = 0; .@i < 10; ++.@i )\n\t\t\tgetexp getarg(3), getarg(4);"
    quest.check()
    assert len(quest.wrong) == wrong


def test_the_builder_knows_where_to_step_off_to_beside_a_wall(monkeypatch: pytest.MonkeyPatch) -> None:
    """The bush in the field of Splendide: south of it is a wall, so nobody ever stepped off, and it never spoke."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    sources = object.__new__(tool("build_agent_jobs").Sources)
    # Ten by ten cells; below the fifth row all is wall, and so is all east of the eighth column.
    cells = bytes(0 if y >= 5 and x < 8 else 1 for y in range(10) for x in range(10))
    sources.tables = SimpleNamespace(ground=SimpleNamespace(packed={"field": (10, 10, zlib.compress(cells))}))
    assert sources.off("field", (6, 9)) == [], "four to the south there is floor"
    assert sources.off("field", (6, 6)) == [2, 5]


def test_what_is_gathered_is_taken_by_somebody(monkeypatch: pytest.MonkeyPatch) -> None:
    """The dust and the bookmarks for the first counsellor of Eclage: nobody was told to take them."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    kept_for_ever = tool("build_agent_story_quests").kept_for_ever
    dust = [{"item": 6561, "count": 10}]
    gathers = {"when": {"quests": [7437, 7441]}, "do": "gather", "items": dust}
    second = {"when": {"quests": [7441], "has": {"6561": 10}}, "do": "talk"}
    first = {"when": {"quests": [7437], "has": {"6561": 10}}, "do": "talk"}
    assert kept_for_ever([second, gathers]) == [1]
    # Ten bottles of holy water were in the bag before the first word.
    with_water = {**second, "when": {**second["when"], "has": {**second["when"].get("has", {}), "523": 10}}}
    assert kept_for_ever([with_water, first, gathers], {523: 10}) == kept_for_ever([second, first, gathers])
    assert kept_for_ever([with_water, gathers], {}) == [1]
    assert kept_for_ever([second, first, gathers]) == []
    assert kept_for_ever([gathers, second, first]) == [0], "the first step that fits is the one"
    begins = {"when": {"no_quest": True, "lacks": {"6561": 10}}, "do": "gather", "items": dust}
    asked = {"when": {"no_quest": True}, "do": "talk"}
    assert kept_for_ever([begins, asked]) == []
    kills = {"when": {"quests": [7437]}, "do": "gather", "items": [{"item": 1, "count": 3, "quest": 7437}]}
    assert kept_for_ever([kills]) == [0]
    assert kept_for_ever([{"when": {"quests": [7437], "hunted": True}, "do": "talk"}, kills]) == []


def test_the_books_on_the_shelf_are_all_put_in_their_place(monkeypatch: pytest.MonkeyPatch) -> None:
    """Second, fourth, first...: only the first of the five was kept, and the character knew no answer to the next."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs")
    course = object.__new__(tool("build_agent_eden_quests").Course)
    course.wrong, course.spoken = [], {"Second", "Fourth", "Open it"}
    course.src = SimpleNamespace(menu={}, said=[], asked=lambda words: "")
    places = [{"zh": "第二", "en": "Second"}, {"zh": "第四", "en": "Fourth"}]
    answers = [{"zh": "打開", "en": "Open it"}, {"by_turns": places, "times": 1}]
    rows = course.answers("step 1", {"answers": answers})
    assert [(row[0], row[4:]) for row in rows] == [("打開", []), ("第二", [0, 0, 1]), ("第四", [0, 0, 1])]


def test_the_last_of_several_ends_the_round(monkeypatch: pytest.MonkeyPatch) -> None:
    """The notes on five walls in the tower of Eclage: neither the log nor the bag shows that they are read."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    job = object.__new__(tool("build_agent_jobs").Job)
    job.when, job.stop, job.told = lambda when: when, lambda who, stop: dict(stop), lambda *_: []
    job.answers = job.inputs = lambda *_: []
    walls = {"when": {}, "do": "talk", "stops": [{"stand": [1, 1]}, {"stand": [2, 2]}]}
    assert job.step(0, walls)["stops"] == walls["stops"]
    assert [stop.get("then") for stop in job.step(0, walls | {"next": {"order": 1}})["stops"]] == [None, 1]
    job.wrong = []
    job.step(0, walls | {"nearest_town": "eclage"})
    assert len(job.wrong) == 1, "nobody reads the town of the step"


@pytest.mark.parametrize(
    ("said", "asks_level", "wrong"),
    [
        ("", False, 0),
        ("", None, 1),
        ("if (BaseLevel < 100) close;", False, 1),
        ("if (BaseLevel < 100) close;", None, 0),
    ],
)
def test_a_hunt_whose_giver_asks_for_no_level(
    monkeypatch: pytest.MonkeyPatch, said: str, asks_level: bool | None, wrong: int
) -> None:
    """The suspicious cat of the nightmare pyramid gives his hunt to a novice too: the level is that of the mummies."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    quest = object.__new__(tool("build_agent_exp_quests").Quest)
    quest.data = {"family": "nightmare"} | ({} if asks_level is None else {"asks_level": asks_level})
    quest.wrong, quest.ids = [], [2289]
    quest.entry = {"level": 100, "exp": [300000, 100000], "again": 2290}
    quest.src = SimpleNamespace(timed={2290})
    quest.script = f"moc_prydn1,94,98,3\tscript\tCat\t1,{{\n{said}\nif (checkquest(2290,PLAYTIME)) close;\n"
    quest.script += "erasequest 2289; getexp 300000,100000;"
    quest.check()
    assert len(quest.wrong) == wrong


def test_a_giver_among_the_monsters_is_fought_through_to(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live in the great bath: the hunt is on the same map, so its settings are on as soon as we are there, and the
    way to the robot in the middle was given up for the next fish every few steps, for four minutes."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    kind = tool("build_agent_exp_quests").Quest
    for name, value in {
        "step": lambda self, number, row: row,
        "hand_in": lambda self, clerk: {},
        "wanted": lambda self, quest: {20646: 15},
        "check": lambda self: None,
        "hunted": lambda self: [],
        "flat": frozenset(),
    }.items():
        monkeypatch.setattr(kind, name, value)
    quest = object.__new__(kind)
    quest.data = {"family": "maison", "name": "", "way_min": 6}
    quest.entry = {"level": 130, "exp": [1, 1], "well_pct": 70, "wait_s": 8}
    quest.on, quest.ids, quest.npc_at = "ba_bath", [17379], ["ba_bath", 288, 68]
    world = SimpleNamespace(mobs={}, spawns={})
    quest.src = SimpleNamespace(tables=SimpleNamespace(world=world), map=lambda name: name)
    talks = [step for step in quest.build_quest()["steps"] if step["do"] == "talk"]
    assert len(talks) == 2
    assert all(step["fight_back"] and step["well_pct"] == 70 and step["wait_s"] == 8 for step in talks)


@pytest.mark.parametrize(("end", "wrong"), [("A dream.", 0), ("The climate is special.", 1)])
def test_what_is_said_at_the_end_is_not_said_at_the_beginning(
    monkeypatch: pytest.MonkeyPatch, end: str, wrong: int
) -> None:
    """Seen live: the botanist begins with the sentence that she has for whoever is through, and the piece was over
    after its first talk."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    piece = object.__new__(tool("build_agent_story_quests").Piece)
    piece.script = piece.spoken = (
        'if (!done) {\nmes "The climate is special.";\n}\nelse {\nmes "The climate is special.";\nmes "A dream.";\n}'
    )
    piece.data = {
        "script": "npc/quests/quests_brasilis.txt",
        "finished": [{"zh": "", "en": end}],
        "steps": [{"source": "quests_brasilis.txt:1-3"}, {"source": "npc/merchants/shops.txt:83"}],
    }
    piece.wrong = []
    piece.only_afterwards()
    assert len(piece.wrong) == wrong


@pytest.mark.parametrize(("orders", "wrong"), [([0], 1), ([0, 1], 0), (None, 0)])
def test_the_order_of_the_quest_before_is_still_kept(
    monkeypatch: pytest.MonkeyPatch, orders: list[int] | None, wrong: int
) -> None:
    """Seen live with 「朋友」 and 「躲起來的米海億」: the order of the last talk lives on over the change of the quest,
    so a step of the next quest that waits for order 0 is never taken."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    tool("build_agent_jobs"), tool("build_agent_eden_quests")
    piece = object.__new__(tool("build_agent_story_quests").Piece)
    piece.data, piece.wrong = {"quest_ids": [12000, 12001]}, []
    later = {"quests": [12001]} | ({} if orders is None else {"orders": orders})
    piece.orders_go_on([{"when": {"quests": [12000]}, "then": 1}, {"when": later}])
    assert len(piece.wrong) == wrong
