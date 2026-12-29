#!/usr/bin/env python3
"""Builds ro_agent/presets/skill_quests.json: quests that teach a skill which no skill point buys.

  python tools/datagen/build_agent_skill_quests.py --rathena upstream/rathena --tables dist/data/tables [--check]

Source: ro_agent/skill_quests/*.yaml (README.md there). Each becomes a quest of the same shape as in job_quests.json, so
the same engine does it, with ``skill`` on top. Checked as there (build_agent_jobs.py): the NPCs, the answers, who drops
the materials and where, the shops. And here: that the script teaches this skill, from which job level on, and takes
just what the first step has in the bag.
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path
from typing import Any

import yaml
from build_agent_jobs import Job, Sources, generate
from build_agent_routes import PRESETS
from quest_files import strange
from rank_hunting_spots import body

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "skill_quests"
OUT = PRESETS / "skill_quests.json"


class Lesson(Job):
    """One file."""

    def build_lesson(self) -> dict[str, Any]:
        d = self.data
        steps = [self.step(number, step) for number, step in enumerate(d["steps"])]
        self.check()
        return {
            "job": f"skill:{d['skill']}",
            "name": d["name"],
            "ids": [],
            "from": self.src.tables.ids_of([name.lower() for name in d["jobs"]], self.wrong),
            "zeny": d.get("zeny", 0),
            "awaits": [],
            "base_level": d["base_level"],
            **({"until": d["until_base_level"]} if "until_base_level" in d else {}),
            "job_level": d["first_job_level"],
            "quests": [],
            "keep": [],
            "weapon": None,
            "steps": steps,
            "skill": d["skill"],
        }

    def check(self) -> None:
        """The part of whoever teaches it."""
        d, first = self.data, self.data["steps"][0]
        npc = first["npc"]
        start = rf"(?m)^(?={npc['map']},{npc['x']},{npc['y']},)"
        part = re.split(r"(?m)^\}", [*re.split(start, self.script), ""][1])[0]
        skills = {row["Id"]: row["Name"] for row in body(self.src.rathena / "db/re/skill_db.yml")}
        name = skills.get(d["skill"], "")
        if not name or not re.search(rf'skill\s*\(?\s*"?({name}|{d["skill"]})"?\s*,', part):
            self.bad(f"nobody at {npc} teaches {d['skill']} {name}")
        if f"JobLevel >= {d['first_job_level']}" not in part:
            self.bad(f"not from job level {d['first_job_level']}")
        # delitem 907,20;
        taken = {int(item): int(count) for item, count in re.findall(r"delitem\s*\(?\s*(\d+)\s*,\s*(\d+)", part)}
        if taken != first["when"].get("has"):
            self.bad(f"what is taken is {taken}")
        gathered = {item["item"]: item["count"] for step in d["steps"] for item in step.get("items", ())}
        if gathered != taken:
            self.bad(f"what is gathered is {gathered}")


def build(rathena: Path, tables: Path) -> tuple[str, list[str], list[str]]:
    sources, wrong, rows, left_out = Sources(rathena, tables), [], [], []
    for file in sorted(SOURCE.glob("*.yaml")):
        data = yaml.safe_load(file.read_text(encoding="utf-8"))
        lesson = Lesson(sources, data | {"quest_ids": []})
        rows.append(lesson.build_lesson())
        wrong += [f"{file.name}: {text}" for text in (*strange("skill", data), *lesson.wrong)]
        left_out += [f"{file.name}: {text}" for text in lesson.left_out]
    lines = ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows)
    return '{"quests":[\n' + lines + "\n]}\n", wrong, left_out


if __name__ == "__main__":
    sys.exit(generate(__doc__, OUT, build, "quests"))
