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

import json
import re
import sys
from collections import Counter
from collections.abc import Iterable
from pathlib import Path
from typing import Any

import yaml
from build_agent_eden_quests import names_in
from build_agent_jobs import ANY, Job, Sources, generate
from build_agent_routes import PRESETS
from quest_files import strange
from rank_hunting_spots import body, is_boss, is_plant

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "exp_quests"
STORIES = ROOT / "ro_agent" / "story_quests"
OUT = PRESETS / "exp_quests.json"
# Without ``until``: so many levels on the monsters are far below us.
BAND = 25
# Nobody is above it: written as ``until`` of a quest that is there for all from its level on.
LAST_LEVEL = 275
# So many of a boss without a reward for it (Galion): it is one of the crowd there, and no boss to flee.
CROWD = 20
# The same where the quest names that very monster.
FEW = 10
# In the lists of rAthena: put down on any cell of the map.
ANYWHERE = (0, 0)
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
        super().__init__(sources, family | ({"after": entry["after"]} if "after" in entry else {}))
        self.entry = entry
        self.ids = entry["quest"] if isinstance(entry["quest"], list) else [entry["quest"]]
        self.on = entry["map"]
        self.npc_at = entry.get("npc") or ([self.on, *entry["at"]] if "at" in entry else [*family["npc"]])

    @property
    def in_the_log(self) -> list[int]:
        return self.ids

    @property
    def reachable(self) -> bool:
        return self.on in self.src.tables.ground.landing

    def build_quest(self) -> dict[str, Any]:
        d, e = self.data, self.entry
        name, x, y = self.npc_at
        giver = {"map": name, "x": x, "y": y} | {key: e[key] for key in ("roams", "comes_out") if key in e}
        npc = {"npc": giver, "nearest_town": e.get("town") or d.get("town") or name}
        take = {"do": "talk", **npc, "answers": [*d.get("answers", ()), *e.get("answers", ())], "retry": 8}
        if "wait_s" in e:
            take["wait_s"] = e["wait_s"]
        if room := e.get("needs_room") or d.get("needs_room"):
            take["needs_room"] = room
        if worn := d.get("wear"):
            take["wear"] = worn
        if d.get("fight_back"):
            take["fight_back"] = True
        if well := e.get("well_pct"):
            # He stands among monsters, and in a long talk nobody can drink.
            take |= {"fight_back": True, "well_pct": well}
        back = take | self.hand_in(e.get("hand_in") or d.get("hand_in"))
        bring = {item["item"]: item["count"] for item in e.get("items", ())}
        rows: list[dict[str, Any]] = []
        if clerk := d.get("renew"):
            # The day of the one before is over, and he has to strike it off first.
            rows.append({**take, **self.hand_in(clerk), "when": {"quest": e["again"], "timer": "over"}})
        before = [{key: value for key, value in row.items() if key != "door"} for row in d.get("before", ())]
        doors = [row for row, own in zip(before, d.get("before", ()), strict=True) if own.get("door")]
        if d.get("door") is False:
            # Its people stand in the hall, on this side of the members' door.
            before = [row for row in before if row not in doors]
            doors = []
        for quests in [self.ids] if e.get("at_once") else [[quest] for quest in self.ids]:
            gather = [
                {"kill": mob, "quest": quest, "count": count, "from": [{"map": self.on}]}
                for quest in quests
                for mob, count in self.wanted(quest).items()
            ]
            # Whoever hands in may have to go through the same menu as for taking.
            begun = {"quest_any": quests} if len(quests) > 1 else {"quest": quests[0]}
            done = {**begun, **({"hunted": True} if gather else {}), **({"has": bring} if bring else {})}
            rows += [
                *({**door, "when": {**door["when"], **done}} for door in doors),
                {**back, "when": done},
                {"when": begun, "do": "gather", "items": [*gather, *e.get("items", ())]},
            ]
        rows += [*before, {**take, "when": {}}]
        steps = [self.step(number, row) for number, row in enumerate(rows)]
        for step in steps:
            told_apart(step.get("items", ()))
        self.check()
        mobs = self.src.tables.world.mobs
        hunt, here = self.hunted(), self.src.tables.world.spawns.get(self.on, {})
        least = e["level"]
        return {
            "job": f"exp:{self.ids[0]}",
            "family": d["family"],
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
                "base": e["exp"][0] * e.get("exp_times", 1) + e.get("exp_more", (0, 0))[0],
                "job": e["exp"][1] * e.get("exp_times", 1) + e.get("exp_more", (0, 0))[1],
                "again": e.get("again", 0),
                "way_min": e.get("way_min", d["way_min"]),
                "mobs": [[mobs[mob]["Level"], mobs[mob].get("BaseExp", 0), here[mob][0]] for mob in hunt],
                "elements": [element(mobs[mob]) for mob in hunt],
                "bodies": [body_of(mobs[mob]) for mob in hunt],
                **({"flat": True} if self.on in self.flat else {}),
                **({"brings": brings} if (brings := self.brings()) else {}),
                **({"shares": self.shares()} if d.get("one_at_a_time") else {}),
                **({"after": self.after} if self.after else {}),
            },
        }

    @property
    def after(self) -> list[str]:
        """The pieces of story_quests that open it: its own, or those of the family."""
        return names_in(self.data.get("after"))

    @property
    def count(self) -> int | dict[int, int]:
        """How many, or how many of which. 0: the game counts none, only things are asked for."""
        if counts := self.entry.get("counts"):
            return {mob: count for kills in counts.values() for mob, count in kills.items()}
        return self.entry.get("count", self.data.get("count", 0))

    def wanted(self, quest: int) -> dict[int, int]:
        kills = self.entry["counts"].get(quest, {}) if "counts" in self.entry else self.count
        return kills if isinstance(kills, dict) else {0: kills} if kills else {}

    def hand_in(self, other: dict[str, Any] | None) -> dict[str, Any]:
        """Somebody else takes it back."""
        if other is None:
            return {}
        place, x, y = other["npc"]
        row = {"npc": {"map": place, "x": x, "y": y}, "nearest_town": other.get("town") or place}
        row["answers"] = other.get("answers", [])
        return row | ({"needs_room": other["needs_room"]} if "needs_room" in other else {})

    def brings(self) -> list[list[Any]]:
        """Item, how many, and in how many of a hundred kills on our map one falls."""
        rows = []
        for item in self.entry.get("items", ()):
            falls = [source["chance_pct"] for source in item.get("from", ()) if source["map"] == self.on]
            rows.append([item["item"], item["count"], max(falls, default=0)])
        return rows

    def shares(self) -> list[int]:
        """Of all these only one can be had at a time."""
        ids = [entry["quest"] for entry in self.data["each"]]
        return sorted({one for quest in ids for one in (quest if isinstance(quest, list) else [quest])})

    @property
    def flat(self) -> set[str]:
        """Maps where the difference of level cuts nothing (pc.cpp pc_level_penalty_mod)."""
        text = (self.src.rathena / "npc/re/mapflag/norenewalpenalty.txt").read_text(encoding="utf-8")
        return set(re.findall(r"(?m)^(\S+)\tmapflag\tnorenewalexppenalty", text))

    def check(self) -> None:
        """The part of the script that is about this quest has the same level, experience and time to wait."""
        e, again = self.entry, self.entry.get("again")
        if (times := e.get("exp_times", 1)) > 1 and not re.search(rf"< {times}; \+\+\.@\w+ ?\)\s+getexp\b", self.script):
            self.bad(f"no experience that is given {times} times")
        if self.data.get("by_words") or (
            self.data["family"] == "eden" and (not again or "hand_in_level" in self.data)
        ):
            self.check_words()
            return
        # Who sends us on to him the first time may be the one who asks for the level.
        first = tuple("{map},{x},{y},".format(**row["npc"]) for row in self.data.get("before", ()) if "npc" in row)
        every = re.split(r"(?m)^(?=\w+,\d+,\d+,\d+\t)", self.script)
        text = "\n".join(part for part in every if str(self.ids[0]) in part)
        asking = text + "\n".join(part for part in every if part.startswith(first))
        exp = ",".join(map(str, e["exp"]))
        base, job = e["exp"]
        # The last: one base experience for all, and the job experience twice, the second for the higher levels.
        apart = rf"{self.ids[0]},{again},\d+,{job};" if f"getexp {base},getarg" in text else r"(?!)"
        # The last: Lily Blanc's, who hands the numbers to a part of her own talk that gives the experience.
        ways = (f"getexp {exp}", f"{self.ids[0]},{again},{exp}", f".@quest_delay, {exp} );", f"setarray .@exp[0],{exp};")
        # El Dicastes: one function for all of its clerks, and that one gives no job experience.
        ways += (f"que_dic(0,{self.ids[0]},{base},",) if not job else ()
        goods = () if job else e.get("items", ())
        ways += tuple(f"que_dic(1,{self.ids[0]},{base},{item['item']},{item['count']}," for item in goods)
        if not any(way in text for way in ways) and not re.search(apart, text):
            self.bad(f"no experience of {exp}")
        until = e.get("until")
        # Who draws lots asks for one level, and what he gives begins with that one or a later one.
        least = min(self.data.get("asks_from", e["level"]), e["level"])
        # Some only ask how far the story is, and the story has asked for the level.
        told = "BaseLevel <" in asking or not self.after
        if self.data.get("asks_level") is False:
            # Nobody asks: the levels in the file are those of the monsters.
            told = False
            if "BaseLevel" in asking:
                self.bad("``asks_level: false``, and he does ask for one")
        asks = f"BaseLevel < {least}" in asking or f".@lvl = {least};" in asking
        ends = until and until != LAST_LEVEL and f"BaseLevel < {until + 1}" not in text
        if told and (not asks or ends):
            self.bad(f"not from Base {e['level']} to {until}")
        if not re.search(rf"checkquest\({again}, ?PLAYTIME\)", text) or again not in self.src.timed:
            self.bad(f"{again} is not the time to wait")

    def check_words(self) -> None:
        """The boards of the Eden Group each reckon in a way of their own, and so do some others (``by_words``). So here
        only: the numbers stand beside the quest, and what has a time to wait has one."""
        e, again = self.entry, self.entry.get("again")
        numbers = {int(number) for number in re.findall(r"\b\d+\b", self.script)}
        for number in (*self.ids, *(n for n in (*e["exp"], *e.get("exp_more", ())) if n)):
            if number not in numbers:
                self.bad(f"the script has no {number}")
        if again and again not in self.src.timed:
            self.bad(f"{again} is not the time to wait")
        for quest in self.ids:
            counted = {row.get("Mob"): row.get("Count") for row in self.src.quests.get(quest) or ()}
            asked = e["counts"].get(quest, {}) if "counts" in e else self.count
            if isinstance(asked, dict):
                names = {row["AegisName"]: mob for mob, row in self.src.tables.world.mobs.items()}
                if {names.get(name): count for name, count in counted.items()} != asked:
                    self.bad(f"quest {quest} counts {counted}, not {asked}")
            elif bool(counted) != bool(asked):
                self.bad(f"quest {quest} counts {counted}, not {asked}")

    def hunted(self) -> list[int]:
        """What counts: the one monster of the quest, those that it names for the map, or all that live there."""
        world = self.src.tables.world
        ids = {row["AegisName"]: mob for mob, row in world.mobs.items()}
        here = world.spawns.get(self.on, {})
        if callers := self.entry.get("calls_by"):
            # It comes when so many of these have fallen, so they are what one goes there for.
            return [mob for mob in callers if mob in here]
        if isinstance(self.count, dict):
            return [mob for mob in self.count if mob in here]
        if not self.count:
            falls = [source for item in self.entry["items"] for source in item.get("from", ())]
            return list(dict.fromkeys(s["monster"] for s in falls if s["map"] == self.on and s["monster"] in here))
        target = self.src.quests[self.ids[0]][0]
        named = [target["Mob"]] if "Mob" in target else list(target.get("MapMobTargets") or ())
        found = [ids[name] for name in named] if named else list(here)
        if "Race" in target:
            # The player chooses the ground himself: whoever is of that race counts, from a level on.
            strong = [m for m in found if world.mobs[m].get("Level", 1) >= target.get("MinLevel", 0)]
            found = [m for m in strong if world.mobs[m].get("Race", "Formless") == target["Race"]]
        fair = [m for m in found if m in here and (named or not is_plant(world.mobs[m]))]
        return [m for m in fair if not is_boss(world.mobs[m]) or self.common(m, FEW if "Mob" in target else CROWD)]

    def common(self, mob: int, least: int) -> bool:
        world = self.src.tables.world
        return "MvpExp" not in world.mobs[mob] and world.spawns[self.on][mob][0] >= least

    def kill(self, who: str, item: dict[str, Any]) -> dict[str, Any]:
        quest, count = item["quest"], item["count"]
        targets = self.src.quests.get(quest) or ({},)
        target = targets[0]
        if not item["kill"] and (len(targets) != 1 or target.get("Count") != count):
            self.bad(f"{who}: quest {quest} does not count {count}")
        if not {"Mob", "Race"} & set(target) and target.get("Location") != self.on:
            self.bad(f"{who}: quest {quest} counts on {target.get('Location')}")
        world, hunt = self.src.tables.world, self.hunted()
        here = world.spawns.get(self.on, {})
        if not hunt:
            self.bad(f"{who}: nothing of it lives on {self.on}")
            return {}
        ground = self.ground(self.on, hunt[0], here)
        ground["hunt"] = [self.src.tables.monster(world.mobs[mob]["AegisName"]) for mob in hunt]
        ground["bosses"] = [boss for boss in ground["bosses"] if boss not in hunt]
        if self.entry.get("calls_by"):
            ground["hunt"].insert(0, self.src.tables.monster(world.mobs[item["kill"]]["AegisName"]))
        spots = {tuple(spot[:2]) for mob in hunt for spot in world.spots.get(self.on, {}).get(mob, [])}
        if len(spots) == 1 and (spot := spots.pop()) != ANYWHERE and self.src.is_floor(self.on, *spot):
            # Seen live: the sea anemones block one corner of a sewer, and the ranger walked and flew round all of it.
            ground["waypoints"] = [list(spot)]
        falls = [source for thing in self.entry.get("items", ()) for source in thing.get("from", ())]
        if any(source.get("fly") and source["monster"] in hunt for source in falls):
            # One and the same hunt: looked for by wing, and wings enough for it, from the first of them on.
            ground["fly"] = True
        # 0: the game does not say which ones it counts.
        one = item["kill"] or (hunt[0] if "Mob" in target else 0)
        label = self.src.tables.monster(world.mobs[one]["AegisName"])[1] if one else ANY
        return {"item": one, "name": label, "count": count, "quest": quest, "from": [ground]}

    def when(self, when: dict[str, Any]) -> dict[str, Any]:
        out = super().when({key: value for key, value in when.items() if key != "hunted"})
        return out | ({"hunted": True} if when.get("hunted") else {})

    def inputs(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        """Any word will do."""
        return [[entry["value"], "", ""] for entry in step.get("inputs") or ()]


def told_apart(items: Iterable[dict[str, Any]]) -> None:
    """The zombie, the other zombie and the ghoul of gef_d01_i are all 「活死人」, and by its name the settings for each
    are found again. What could not be built has none, and is told of already."""
    items = [item for item in items if "name" in item]
    names = Counter(item["name"] for item in items)
    for name in (name for name, times in names.items() if times > 1):
        for number, item in zip("一二三四五", (item for item in items if item["name"] == name), strict=False):
            item["name"] = f"{name}（{number}）"


def build(rathena: Path, tables: Path) -> tuple[str, list[str], list[str]]:
    sources, wrong, rows, left_out = Sources(rathena, tables), [], [], []
    pieces = {yaml.safe_load(file.read_text(encoding="utf-8"))["name"] for file in sorted(STORIES.glob("*.yaml"))}
    for file in sorted(SOURCE.glob("*.yaml")):
        family = yaml.safe_load(file.read_text(encoding="utf-8"))
        wrong += [f"{file.name}: {text}" for text in strange("exp", family)]
        for piece in (name for row in (family, *family["each"]) for name in names_in(row.get("after"))):
            if piece not in pieces:
                wrong.append(f"{file.name}: there is no piece {piece!r} in story_quests")
        family["quest_ids"] = []
        if joined := family.get("join"):
            first = yaml.safe_load((SOURCE / joined).read_text(encoding="utf-8"))["before"]
            family["before"] = [*first, *family.get("before", ())]
        for entry in family["each"]:
            if entry.get("why_not"):
                continue
            quest = Quest(sources, family, entry)
            if not quest.reachable:
                left_out.append(f"{file.name}: {entry['map']}, where the free warper does not go")
                continue
            rows.append(quest.build_quest())
            who = f"{file.name}, {entry['map']} {entry['quest']}"
            wrong += [f"{who}: {text}" for text in quest.wrong]
            left_out += [f"{who}: {text}" for text in quest.left_out]
    names = [row["name"] for row in rows]
    for row in rows:
        if names.count(row["name"]) > 1:
            # Several quests or several maps of one name.
            hunt = next(step for step in row["steps"] if step["do"] == "gather")["items"][0]
            row["name"] += f"・{hunt['name']}" if hunt["item"] else f"（{row['exp']['map']}）"
    names = [row["name"] for row in rows]
    for row in rows:
        if names.count(row["name"]) > 1:
            # Two boards want the same.
            row["name"] += f"（{row['exp']['levels'][0]} 級起）"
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


if __name__ == "__main__":
    sys.exit(generate(__doc__, OUT, build, "quests"))
