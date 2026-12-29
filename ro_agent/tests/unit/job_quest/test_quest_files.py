"""The files of the quests say nothing that no builder reads: a field with a slip in its name would only be missing, and
the quest go another way. Without rathena, so this holds without a new build of the presets."""

from __future__ import annotations

import importlib.util
import sys
from collections.abc import Callable
from pathlib import Path
from types import ModuleType, SimpleNamespace
from typing import Any

import pytest
from ruamel.yaml import YAML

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


def step_with(data: dict[str, Any], name: str) -> dict[str, Any]:
    found: dict[str, Any] = next(step for step in data["steps"] if name in step or name in step["when"])
    return found


@pytest.mark.parametrize("folder", ["job", "eden", "exp", "skill"])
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
    job.src = SimpleNamespace(
        tables=SimpleNamespace(world=world, ground=ground),
        drops=lambda _mob, _item: True,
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


def test_the_monsters_of_one_map_count_together(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seven of each of two kinds are fourteen to find, for they are hunted together."""
    monkeypatch.syspath_prepend(str(TOOLS))
    monkeypatch.setitem(sys.modules, "yaml", ModuleType("yaml"))
    jobs = tool("build_agent_jobs")
    job = object.__new__(jobs.Job)
    ground = SimpleNamespace(landing=("there",), part=lambda _place: (0, 100))
    world = SimpleNamespace(spawns={"there": {1002: (7, 0), 1113: (7, 0)}})
    job.src = SimpleNamespace(
        tables=SimpleNamespace(world=world, ground=ground), drops=lambda _mob, _item: True, item=lambda _item: ""
    )
    job.wrong, job.left_out = [], []
    job.ground = lambda place, _mob, _here: {"map": place}
    both = [{"monster": mob, "map": "there"} for mob in (1002, 1113)]
    assert job.place("step 3", 909, both[0], both[:1]) is None
    assert job.place("step 3", 909, both[0], both) == {"map": "there"}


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
