#!/usr/bin/env python3
"""Builds ro_agent/presets/exp_quests.json: hunting quests that can be done again and again, for their experience.

  python tools/datagen/build_agent_exp_quests.py --rathena upstream/rathena --tables dist/data/tables [--check]

Source: ro_agent/exp_quests/*.yaml, one file for each family of quests with the same talks (README.md there). Each entry
becomes a quest of the same shape as in job_quests.json, so the same engine does it, with ``exp`` on top. Checked as
there (build_agent_jobs.py): the NPCs stand where the file says, the answers are in the script and shown like that in
Chinese. And here: the level, the experience, what is counted and how many of it, and the time until it can be had
again. Added: what lives there, and how much experience every monster of a hunting map gives.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any

import yaml
from build_agent_jobs import Job, Sources
from build_agent_routes import PRESETS
from rank_hunting_spots import body, is_boss, is_plant

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "exp_quests"
OUT = PRESETS / "exp_quests.json"
# Without ``until``: so many levels on the monsters are far below us.
BAND = 25
ANY = "怪物"
# So many of a boss without a reward for it (Galion): it is one of the crowd there, and no boss to flee.
CROWD = 20
# As the settings of the agent name them.
ELEMENTS = {
    "Neutral": "無", "Water": "水", "Earth": "地", "Fire": "火", "Wind": "風",
    "Poison": "毒", "Holy": "聖", "Dark": "暗", "Ghost": "念", "Undead": "不死",
}  # fmt: skip


def element(mob: dict[str, Any]) -> str:
    return ELEMENTS[mob.get("Element", "Neutral")]


def body_of(mob: dict[str, Any]) -> list[int]:
    return [mob.get("Hp", 1), mob.get("Attack", 0)]


class Quest(Job):
    """One entry of a file."""

    def __init__(self, sources: Sources, family: dict[str, Any], entry: dict[str, Any]) -> None:
        super().__init__(sources, family)
        self.entry = entry
        self.ids = entry["quest"] if isinstance(entry["quest"], list) else [entry["quest"]]
        self.on = entry["map"]
        self.npc_at = entry.get("npc") or ([self.on, *entry["at"]] if "at" in entry else [*family["npc"]])

    @property
    def reachable(self) -> bool:
        return self.on in self.src.tables.ground.landing

    def build_quest(self) -> dict[str, Any]:
        d, e = self.data, self.entry
        name, x, y = self.npc_at
        npc = {"npc": {"map": name, "x": x, "y": y}, "nearest_town": d.get("town") or name}
        take = {"do": "talk", **npc, "answers": [*d.get("answers", ()), *e.get("answers", ())], "retry": 8}
        rows: list[dict[str, Any]] = []
        before = [{key: value for key, value in row.items() if key != "door"} for row in d.get("before", ())]
        doors = [row for row, own in zip(before, d.get("before", ()), strict=True) if own.get("door")]
        for quest in self.ids:
            gather = {"kill": quest, "quest": quest, "count": e.get("count", d["count"]), "from": [{"map": self.on}]}
            # Whoever hands in may have to go through the same menu as for taking.
            done = {"quest": quest, "hunted": True}
            rows += [
                *({**door, "when": {**door["when"], **done}} for door in doors),
                {**take, "when": done},
                {"when": {"quest": quest}, "do": "gather", "items": [gather]},
            ]
        rows += [*before, {**take, "when": {}}]
        steps = [self.step(number, row) for number, row in enumerate(rows)]
        self.check()
        mobs = self.src.tables.world.mobs
        hunt, here = self.hunted(), self.src.tables.world.spawns.get(self.on, {})
        least = e["level"]
        return {
            "job": f"exp:{self.ids[0]}",
            "name": f"{d['name']}{self.src.map(self.on)}",
            "ids": [],
            "from": [],
            "zeny": 0,
            "awaits": [],
            "base_level": least,
            "quests": self.ids,
            "keep": [],
            "weapon": None,
            "steps": steps,
            "exp": {
                "map": self.on,
                "levels": [least, e.get("until", least + BAND)],
                "base": e["exp"][0],
                "job": e["exp"][1],
                "again": e["again"],
                "way_min": e.get("way_min", d["way_min"]),
                "mobs": [[mobs[mob]["Level"], mobs[mob].get("BaseExp", 0), here[mob][0]] for mob in hunt],
                "elements": [element(mobs[mob]) for mob in hunt],
                "bodies": [body_of(mobs[mob]) for mob in hunt],
                **({"flat": True} if self.on in self.flat else {}),
            },
        }

    @property
    def flat(self) -> set[str]:
        """Maps where the difference of level cuts nothing (pc.cpp pc_level_penalty_mod)."""
        text = (self.src.rathena / "npc/re/mapflag/norenewalpenalty.txt").read_text(encoding="utf-8")
        return set(re.findall(r"(?m)^(\S+)\tmapflag\tnorenewalexppenalty", text))

    def check(self) -> None:
        """The part of the script that is about this quest has the same level, experience and time to wait."""
        e, again = self.entry, self.entry["again"]
        parts = [part for part in re.split(r"(?m)^(?=\w+,\d+,\d+,\d+\t)", self.script) if str(self.ids[0]) in part]
        text = "\n".join(parts)
        exp = ",".join(map(str, e["exp"]))
        base, job = e["exp"]
        # The last: one base experience for all, and the job experience twice, the second for the higher levels.
        apart = rf"{self.ids[0]},{again},\d+,{job};" if f"getexp {base},getarg" in text else r"(?!)"
        ways = (f"getexp {exp}", f"{self.ids[0]},{again},{exp}")
        if not any(way in text for way in ways) and not re.search(apart, text):
            self.bad(f"no experience of {exp}")
        until = e.get("until")
        if f"BaseLevel < {e['level']}" not in text or (until and f"BaseLevel < {until + 1}" not in text):
            self.bad(f"not from Base {e['level']} to {until}")
        if f"checkquest({again},PLAYTIME)" not in text or again not in self.src.timed:
            self.bad(f"{again} is not the time to wait")

    def hunted(self) -> list[int]:
        """What counts: the one monster of the quest, those that it names for the map, or all that live there."""
        world = self.src.tables.world
        ids = {row["AegisName"]: mob for mob, row in world.mobs.items()}
        target = self.src.quests[self.ids[0]][0]
        here = world.spawns.get(self.on, {})
        named = [target["Mob"]] if "Mob" in target else list(target.get("MapMobTargets") or ())
        found = [ids[name] for name in named] if named else list(here)
        fair = [m for m in found if m in here and (named or not is_plant(world.mobs[m]))]
        return [m for m in fair if not is_boss(world.mobs[m]) or self.common(m)]

    def common(self, mob: int) -> bool:
        world = self.src.tables.world
        return "MvpExp" not in world.mobs[mob] and world.spawns[self.on][mob][0] >= CROWD

    def kill(self, who: str, item: dict[str, Any]) -> dict[str, Any]:
        quest, count = item["quest"], item["count"]
        targets = self.src.quests.get(quest) or ({},)
        target = targets[0]
        if len(targets) != 1 or target.get("Count") != count:
            self.bad(f"{who}: quest {quest} does not count {count}")
        if "Mob" not in target and target.get("Location") != self.on:
            self.bad(f"{who}: quest {quest} counts on {target.get('Location')}")
        world, hunt = self.src.tables.world, self.hunted()
        here = world.spawns.get(self.on, {})
        if not hunt:
            self.bad(f"{who}: nothing of it lives on {self.on}")
            return {}
        ground = self.ground(self.on, hunt[0], here)
        ground["hunt"] = [self.src.tables.monster(world.mobs[mob]["AegisName"]) for mob in hunt]
        ground["bosses"] = [boss for boss in ground["bosses"] if boss not in hunt]
        # 0: the game does not say which ones it counts.
        one = hunt[0] if "Mob" in target else 0
        label = ground["hunt"][0][1] if one else ANY
        return {"item": one, "name": label, "count": count, "quest": quest, "from": [ground]}

    def when(self, when: dict[str, Any]) -> dict[str, Any]:
        out = super().when({key: value for key, value in when.items() if key != "hunted"})
        return out | ({"hunted": True} if when.get("hunted") else {})

    def inputs(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        """Any word will do."""
        return [[entry["value"], "", ""] for entry in step.get("inputs") or ()]


def build(rathena: Path, tables: Path) -> tuple[str, list[str], list[str]]:
    sources, wrong, rows, left_out = Sources(rathena, tables), [], [], []
    for file in sorted(SOURCE.glob("*.yaml")):
        family = yaml.safe_load(file.read_text(encoding="utf-8"))
        family["quest_ids"] = []
        if joined := family.get("join"):
            first = yaml.safe_load((SOURCE / joined).read_text(encoding="utf-8"))["before"]
            family["before"] = [*first, *family.get("before", ())]
        for entry in family["each"]:
            quest = Quest(sources, family, entry)
            if not quest.reachable:
                left_out.append(entry["map"])
                continue
            rows.append(quest.build_quest())
            wrong += [f"{file.name}, {entry['map']} {entry['quest']}: {text}" for text in quest.wrong]
    names = [row["name"] for row in rows]
    for row in rows:
        if names.count(row["name"]) > 1:
            # Several quests or several maps of one name.
            hunt = next(step for step in row["steps"] if step["do"] == "gather")["items"][0]
            row["name"] += f"・{hunt['name'] if hunt['item'] else row['exp']['map']}"
    if len({row["name"] for row in rows}) < len(rows):
        wrong.append("two quests have the same name")
    if wrong:
        return "", wrong, left_out
    world = sources.tables.world
    living = sorted({mob for place in sources.tables.ground.landing for mob in world.spawns.get(place, {})})
    rows_of = {mob: world.mobs[mob] for mob in living if mob in world.mobs}
    mobs = {mob: [row["Level"], row.get("BaseExp", 0), element(row), *body_of(row)] for mob, row in rows_of.items()}
    penalty = next(row["LevelDifferences"] for row in body(rathena / "db/re/level_penalty.yml") if row["Type"] == "Exp")
    less = sorted([row["Difference"], row["Rate"]] for row in penalty)
    lines = ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows)
    book = json.dumps(mobs, ensure_ascii=False, separators=(",", ":"))
    tail = f'"mobs":{book},\n"penalty":{json.dumps(less, separators=(",", ":"))}'
    return '{"quests":[\n' + lines + "\n],\n" + tail + "}\n", [], left_out


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="write nothing; fail when the file is not up to date")
    args = parser.parse_args()
    text, wrong, left_out = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    if left_out:
        print("no way there, left out:", ", ".join(left_out))
    if args.check:
        same = OUT.is_file() and OUT.read_text(encoding="utf-8") == text
        print("up to date" if same else f"stale: {OUT}")
        return 0 if same else 1
    OUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"{len(json.loads(text)['quests'])} quests, {len(text.encode()) // 1024} KiB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
