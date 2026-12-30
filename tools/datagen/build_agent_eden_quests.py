#!/usr/bin/env python3
"""Builds ro_agent/presets/eden_quests.json: the quests of the Eden Group that are more than a hunt.

  python tools/datagen/build_agent_eden_quests.py --rathena upstream/rathena --tables dist/data/tables [--check]

Source: ro_agent/eden_quests/*.yaml (README.md there): the courses that give equipment, the tutorials, stories that open
other quests, errands and searches. Each becomes a quest of the same shape as in job_quests.json, so the same engine does
it, with ``chain`` on top. The hunts of the boards are in exp_quests.json. Checked as there (build_agent_jobs.py): the
NPCs, the answers, what is counted, who drops the materials and where, the shops. And here: that every field is known,
and that somebody says the words which show that a course is over.
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path
from typing import Any

import yaml
from build_agent_jobs import Job, Sources, by_turns, generate
from build_agent_routes import PRESETS
from quest_files import strange, unknown_jobs, who_fits, with_job

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from ro_agent.rules.gear_table import GEAR  # noqa: E402

SOURCE = ROOT / "ro_agent" / "eden_quests"
HUNTS = ROOT / "ro_agent" / "exp_quests"
OUT = PRESETS / "eden_quests.json"
# By the beginning of the name of the file. In this order they are done.
KINDS = {"gear": "gear", "tutorial": "lesson", "aigu": "story", "tickets": "daily", "search": "daily"}
KINDS |= {"delivery": "daily", "gear2_errand": "craft", "token": "token"}
# There is nothing to fight on the way to the tokens, and what they buy is worth more than what a course gives.
ORDER = ("token", "gear", "lesson", "story", "daily", "craft")


class Course(Job):
    """One file."""

    family = "eden"
    kinds = ORDER

    def __init__(self, sources: Sources, data: dict[str, Any], kind: str, group: str = "") -> None:
        super().__init__(sources, data)
        self.kind, self.group = data.get("kind", kind), group

    def build_course(self) -> dict[str, Any]:
        d = self.data
        for quest in d["quest_ids"]:
            if quest not in self.src.quests:
                self.bad(f"no quest {quest}")
        # ``door: true``: all of them are in the members' rooms, and nothing more need be said of the way.
        rows = [*(joining() if d.get("join") else ()), *(doors() if d.get("door") else ()), *d["steps"]]
        steps = [self.step(number, row) for number, row in enumerate(rows)]
        # A course may be for those who can wear what it gives.
        fits, no_jobs = who_fits([d, *rows])
        self.wrong += no_jobs
        done = d.get("done") or {}
        logged = done.get("quest", [])
        logged = logged if isinstance(logged, list) else [logged]
        for quest in logged:
            if quest not in self.src.quests:
                self.bad(f"done: no quest {quest}")
        least, most = d["levels"]
        chain = {
            "kind": self.kind,
            "levels": [least, most],
            "base": d["exp"][0],
            "again": d.get("again", 0),
            "finished": self.finished(),
            "proof": sorted(done.get("has", {})),
            "gifts": self.gifts(),
            "logged": logged,
            "carded": done.get("carded", []),
            "needs": sorted((d.get("needs") or {}).items()),
            "group": self.group,
            "after": names_in(d.get("after")),
            "brings": self.brings(),
        }
        if again := d.get("again"):
            if again not in self.src.timed:
                self.bad(f"{again} is not the time to wait")
        if self.kind not in self.kinds:
            self.bad(f"no kind {self.kind}")
        goes_on = self.kind in ("daily", "craft") or (self.kind == "token" and again)
        if not goes_on and not any(chain[k] for k in ("finished", "proof", "logged")) and not self.tells(steps):
            self.bad("nothing shows that it is over")
        return {
            "job": f"{self.family}:{d['name']}",
            "family": self.family,
            "name": d["name"],
            "ids": [],
            "from": fits,
            "zeny": d.get("zeny", 0),
            "awaits": [],
            "base_level": least,
            "quests": d["quest_ids"],
            "keep": sorted(d.get("never_sell", ())),
            "weapon": None,
            "steps": steps,
            "chain": {key: value for key, value in chain.items() if value},
        }

    def tells(self, steps: list[dict[str, Any]]) -> bool:
        """Whether something else shows that it is over."""
        return False

    def brings(self) -> list[int]:
        """What a piece of the gear list is paid with, and how many of it at a time."""
        rows = self.data.get("reward") or ()
        if self.kind != "token":
            return []
        if len(rows) != 1 or not self.src.items.get(rows[0]["item"]) or not rows[0].get("count"):
            self.bad("one thing, and how many of it, is the reward of such a quest")
            return []
        return [rows[0]["item"], rows[0]["count"]]

    def gifts(self) -> list[int]:
        """The gear. ``weapons`` is of those that let us choose one."""
        if self.kind != "gear":
            return []
        given = {row["item"] for row in self.data.get("reward") or ()} | set(self.data.get("weapons") or ())
        for item in sorted(given - GEAR.keys()):
            self.bad(f"no gear {item}")
        if not any(GEAR[item].kind for item in given & GEAR.keys()) and self.group != "gear_1":
            self.bad("nobody says which weapons it gives")
        return sorted(given)

    def finished(self) -> list[str]:
        words = []
        for entry in self.data.get("finished") or ():
            zh, en = str(entry["zh"]).strip(), str(entry["en"]).strip()
            if en not in self.spoken or not any(zh in shown and en in said for shown, said in self.src.said):
                self.bad(f"finished: nobody says {en!r}, {zh!r}")
            words += [zh, en]
        return words

    def step(self, number: int, step: dict[str, Any]) -> dict[str, Any]:
        if step["do"] == "wait" and step["when"].get("timer") != "running":
            self.bad(f"step {number}: nothing to wait for")
        return super().step(number, step)

    def when(self, when: dict[str, Any]) -> dict[str, Any]:
        out = super().when(when)
        return out | {name: when[name] for name in ("base_level", "mercenary") if name in when}

    def answers(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        rows = []
        for answer in by_turns(step.get("answers") or []):
            if answer.get("built"):
                # Put together by the script, so nobody has it in one piece.
                row = [answer["zh"], answer["en"], "", ""]
            else:
                found = super().answers(who, {"answers": [answer]})
                if not found:
                    continue
                row = found[0]
            jobs = with_job(answer.get("jobs", []), answer.get("jobs_only", []))
            if missing := unknown_jobs([answer]):
                self.bad(f"{who}: no jobs {missing}")
            elif not jobs and ("jobs" in answer or "jobs_only" in answer):
                self.bad(f"{who}: for nobody: {answer}")
            if jobs or answer.get("plain") or answer.get("has"):
                row = [*row, *[0] * (7 - len(row)), jobs, answer.get("plain", 0), answer.get("has", 0)]
            if row not in rows:
                rows.append(row)
        return rows

    def inputs(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        """Of the joining any word will do."""
        if any("ask" in entry or "kind" in entry for entry in step.get("inputs") or ()):
            return super().inputs(who, step)
        return [[entry["value"], "", ""] for entry in step.get("inputs") or ()]


def names_in(written: str | list[str] | None) -> list[str]:
    """``after``: one name, or several."""
    return [written] if isinstance(written, str) else [*(written or ())]


def joining() -> list[dict[str, Any]]:
    """Whoever has no mark joins first; the way through the door is written by each file itself."""
    before = yaml.safe_load((HUNTS / "eden.yaml").read_text(encoding="utf-8"))["before"]
    return [row for row in before if not row.get("door")]


def doors() -> list[dict[str, Any]]:
    before = yaml.safe_load((HUNTS / "eden.yaml").read_text(encoding="utf-8"))["before"]
    return [{key: value for key, value in row.items() if key != "door"} for row in before if row.get("door")]


def searches(family: dict[str, Any], name_of: Any) -> list[dict[str, Any]]:
    """``visit``: whoever is to be clicked on; ``visited``: what the log shows from then on."""
    rows = []
    for entry in family["each"]:
        place, x, y = family["npc"]
        giver = {"do": "talk", "npc": {"map": place, "x": x, "y": y}, "nearest_town": family["town"], "retry": 4}
        giver["answers"] = [*family["answers"], *entry["answers"]]
        there = {"map": entry["visit"][0], "x": entry["visit"][1], "y": entry["visit"][2]}
        quest, visited = entry["quest"], entry["visited"]
        back = {"quest": visited}
        rows.append(
            {
                "name": f"{family['name']} {name_of(entry['visit'][0])}",
                "levels": [entry["level"], entry["until"]],
                "script": family["script"],
                "quest_ids": [quest, visited],
                "join": True,
                "again": entry["again"],
                "exp": entry["exp"],
                "steps": [
                    *({**door, "when": {**door["when"], **back}} for door in doors()),
                    {**giver, "when": back},
                    {
                        "when": {"quest": quest},
                        "do": "talk",
                        "npc": there,
                        "nearest_town": entry.get("land", entry["visit"][0]),
                        "retry": 4,
                    },
                    *doors(),
                    {**giver, "when": {"no_quest": True}},
                ],
            }
        )
    return rows


def build(rathena: Path, tables: Path) -> tuple[str, list[str], list[str]]:
    sources, wrong, rows, left_out = Sources(rathena, tables), [], [], []
    for file in sorted(SOURCE.glob("*.yaml")):
        data = yaml.safe_load(file.read_text(encoding="utf-8"))
        wrong += [f"{file.name}: {text}" for text in strange("eden", data)]
        word = re.split(r"[_\d]", file.stem)[0]
        # Of two courses of one step only one can be had.
        step = re.match(r"gear_\d", file.stem)
        for one in searches(data, sources.map) if "each" in data else [data]:
            course = Course(sources, one, KINDS.get(file.stem) or KINDS.get(word, word), step[0] if step else "")
            rows.append(course.build_course())
            wrong += [f"{file.name}, {one['name']}: {text}" for text in course.wrong]
            left_out += [f"{file.name}: {text}" for text in course.left_out]
    if len({row["name"] for row in rows}) < len(rows):
        wrong.append("two quests have the same name")
    names = {row["name"] for row in rows}
    for row in rows:
        for before in row["chain"].get("after", ()):
            if before not in names:
                wrong.append(f"{row['name']}: there is no quest {before}")
    rows.sort(key=lambda row: (ORDER.index(row["chain"]["kind"]), row["chain"]["levels"][0], row["name"]))
    lines = ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows)
    return '{"quests":[\n' + lines + "\n]}\n", wrong, left_out


if __name__ == "__main__":
    sys.exit(generate(__doc__, OUT, build, "quests"))
