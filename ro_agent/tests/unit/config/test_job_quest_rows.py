"""Nothing of what the generators write about a quest is lost on the way in, or comes in under another name. Seen live:
a key that nobody had read ended a trial with a KeyError, among monsters."""

from __future__ import annotations

from dataclasses import fields
from typing import Any

from rows import Rows, compare, rows

from ro_agent.config import job_quests
from ro_agent.config.job_quests import (
    Answer,
    Bare,
    Chain,
    HuntingPlace,
    Input,
    JobQuest,
    Leave,
    Material,
    QuestStep,
    Reward,
    Shop,
    Told,
    When,
)
from ro_agent.rules import job_tree

FILES = (
    ("job_quests.json", "jobs"),
    ("eden_quests.json", "quests"),
    ("skill_quests.json", "quests"),
    ("gear_goals.json", "pieces"),
    ("story_quests.json", "quests"),
)
# As the builder of the stories writes one, with all that only they have.
STORY = {
    **{"job": "story:裂縫", "name": "裂縫", "family": "story", "ids": [], "from": [], "zeny": 0, "quests": [900]},
    **{"keep": [], "weapon": None, "steps": []},
    "chain": {
        "kind": "chapter",
        "levels": [140, 275],
        "chapter": "夢羅克",
        "opens": ["地圖", "每日任務"],
        "left": [900],
    },
}
# As the builder of the gear lists writes one that a smith forges himself; the lists need not have any.
FORGED = {
    **{"job": "piece:斧", "name": "斧", "piece": 1301, "ids": [], "from": [], "zeny": 0, "quests": [], "keep": []},
    **{"weapon": None, "steps": [{"when": {"lacks": {"1301": 1}}, "do": "make", "makes": 1301, "tool": 613}]},
}
# Which test of several it belongs to: the test world asks for that.
FOR_OTHERS = {"order"}


def test_every_field_of_every_row_is_what_the_file_says() -> None:
    # One map, or a list of them.
    away = {"not_map": lambda r: [there] if isinstance(there := r.get("not_map", []), str) else there}
    whens, answers, inputs, tolds = Rows(When, away), Rows(Answer), Rows(Input), Rows(Told)
    places = Rows(HuntingPlace)
    shops = Rows(
        Shop,
        {
            "map": lambda r: r["at"][0],
            "x": lambda r: r["at"][1],
            "y": lambda r: r["at"][2],
            "way_in": lambda r: [steps(row) for row in r.get("way_in", ())],
        },
    )
    materials = Rows(
        Material,
        {
            "places": lambda r: [places(place) for place in r.get("from", ())],
            "shop": lambda r: shops(r["shop"]) if r.get("shop") else None,
        },
    )
    bares = Rows(Bare)
    said = {
        "when": lambda r: whens({key: pairs(entry) for key, entry in r["when"].items()}),
        "answers": lambda r: [answers.in_order(row) for row in r.get("answers", ())],
        "inputs": lambda r: [inputs.in_order(row) for row in r.get("inputs", ())],
        "told": lambda r: [tolds.in_order(row) for row in r.get("told", ())],
        "items": lambda r: [materials(row) for row in r.get("items", ())],
        "bare": lambda r: bares({} if r["bare"] is True else r["bare"]) if r.get("bare") else None,
        "stops": lambda r: [
            steps({"when": {}, "do": r["do"], "in_turn": r.get("in_turn", False), "wear": r.get("wear", ()), **stop})
            for stop in r.get("stops", ())
        ],
        "stands": lambda r: {str([place, x, y]): [a, b] for place, x, y, a, b in r.get("stands", ())},
        "rooms": lambda r: r.get("rooms_near", ()),
        # What is no field of its own is for whoever does the trial.
        "trial": lambda r: {
            key: entry
            for key, entry in r.items()
            if key == "rooms" or key not in {f.name for f in fields(QuestStep)} | {"rooms_near"} | FOR_OTHERS
        },
    }
    steps = Rows(QuestStep, said)
    rewards = Rows(Reward, {"shares": lambda r: sorted(r.get("shares", ()))})
    chains = Rows(Chain)
    quests = Rows(
        JobQuest,
        {
            "name": lambda r: (
                r["name"] if r.keys() & {"exp", "skill", "chain", "piece"} else job_tree.official(r["job"])
            ),
            "ids": lambda r: sorted(r["ids"]),
            "base_level": lambda r: r.get("base_level", 0),
            "before": lambda r: sorted(r["from"]),
            "quests": lambda r: sorted(r["quests"]),
            "keep": lambda r: sorted(r["keep"]),
            "weapon": lambda r: (r["weapon"] or {"item": 0})["item"],
            "weaker": lambda r: sorted((r["weapon"] or {"weaker": ()})["weaker"]),
            "awaits": lambda r: [materials(row) for row in r.get("awaits", ())],
            "steps": lambda r: [steps(row) for row in r["steps"]],
            "leave": lambda r: leaves(r["leave"]) if "leave" in r else None,
            "gifts": lambda r: {str(item): [level, place] for item, level, place in r.get("gifts", ())},
            "reward": lambda r: rewards(r["exp"]) if "exp" in r else None,
            "chain": lambda r: chains(r["chain"]) if "chain" in r else None,
        },
    )
    leaves = Rows(Leave, {"towns": lambda r: [[to, answers.in_order(row)] for to, *row in r["towns"]]})
    for file, key in FILES:
        for row in rows(file, key):
            compare(row["name"], job_quests.from_data(row), quests(row))
    for row in rows("exp_quests.json", "quests"):
        compare(row["name"], job_quests.from_data(row), quests(row))
    compare("斧", job_quests.from_data(FORGED), quests(FORGED))
    compare("裂縫", job_quests.from_data(STORY), quests(STORY))
    # And a mistake would be seen.
    known = (whens, answers, inputs, tolds, places, shops, materials, bares, steps, rewards, chains, quests)
    assert [(entry.kind.__name__, entry.look_alike()) for entry in known if entry.look_alike()] == []


def pairs(entry: Any) -> Any:
    """Item and how many."""
    return [[int(item), count] for item, count in entry.items()] if isinstance(entry, dict) else entry


class Watched(dict[str, Any]):
    def __init__(self, row: dict[str, Any]) -> None:
        super().__init__(row)
        self.read: set[str] = set()

    def get(self, key: str, default: Any = None) -> Any:
        self.read.add(key)
        return super().get(key, default)

    def __getitem__(self, key: str) -> Any:
        self.read.add(key)
        return super().__getitem__(key)

    def __contains__(self, key: object) -> bool:
        self.read.add(str(key))
        return super().__contains__(key)


def test_every_key_of_a_step_is_read() -> None:
    missed: dict[str, set[str]] = {}
    for job in rows(*FILES[0]):
        for step in job["steps"]:
            row = Watched(step)
            job_quests._step(row)
            if left := set(row) - row.read - FOR_OTHERS:
                missed.setdefault(str(job.get("name")), set()).update(left)
    assert missed == {}
