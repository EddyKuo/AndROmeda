#!/usr/bin/env python3
"""What the job quests of ro-agent ask for, where it comes from, and how long that takes: every material and every kill
of ro_agent/presets/job_quests.json, held against all other maps that ro-agent can get to.

  python tools/datagen/compare_agent_materials.py --rathena upstream/rathena --tables dist/data/tables
  ... --only Monk     one quest
  ... --better 1.5    only where another map is so many times as good
  ... --table         the tables of docs/1-guide/11-job-change/, at the drop rates 1 and 100

The estimate is that of compare_agent_routes.py (walking, searching, fighting, how hard the monsters hit), for one who
has the level at which the quest begins and what damage the routes assume there. The chance is that of mob_db.yml, cut
by level_penalty.yml for a monster far below us, times ``--drops``. A monster of the quest's own kind is always fought,
those that attack first too. The hours are for comparing: what a character really needs is measured live
(docs/2-dev/28-agent-testing/results/materials.md).
"""

from __future__ import annotations

import argparse
import copy
import json
import math
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from build_agent_jobs import FEWEST, OPEN
from build_agent_routes import Tables
from compare_agent_routes import MOST_AT_ONCE, NOTICED, POTION_SEC, Fighter, Judge
from rank_hunting_spots import (
    AGGRESSIVE,
    CELL_SEC,
    EXTRA_SEC,
    ROOT,
    body,
    is_boss,
    is_plant,
    search_sec,
)

QUESTS = ROOT / "ro_agent" / "presets" / "job_quests.json"
#: What the routes assume of each family at the level where the second job begins, and the third: damage a second,
#: reach, how many at once.
FIRST: dict[str, tuple[str, float, float, float]] = {
    "Swordman": ("swordman", 500, 1, 1), "Mage": ("mage", 800, 9, 1), "Archer": ("archer", 570, 9, 1),
    "Acolyte": ("acolyte", 195, 1, 1), "Merchant": ("merchant", 380, 1, 1), "Thief": ("thief", 290, 1, 1),
    "Taekwon": ("taekwon", 460, 1, 1), "Novice": ("novice", 80, 1, 1),
}  # fmt: skip
THIRD: dict[str, tuple[str, float, float, float]] = {
    "Royal_Guard": ("paladin", 2100, 3, 2), "Rune_Knight": ("lord_knight", 1700, 1, 2),
    "Warlock": ("high_wizard", 1500, 9, 2), "Sorcerer": ("professor", 1200, 9, 1), "Ranger": ("sniper", 1900, 9, 1),
    "Minstrel": ("clown", 1500, 9, 1), "Wanderer": ("gypsy", 1500, 9, 1), "Sura": ("champion", 800, 1, 1),
    "Shadow_Chaser": ("stalker", 1100, 1, 1), "Super_Novice_E": ("supernovice", 900, 2, 1),
    "Arch_Bishop": ("high_priest", 500, 5, 1),
}  # fmt: skip
#: The first job of each quest that asks for something.
FAMILY = {
    "Knight": "Swordman", "Crusader": "Swordman", "Wizard": "Mage", "Sage": "Mage", "Hunter": "Archer",
    "Bard": "Archer", "Dancer": "Archer", "Priest": "Acolyte", "Monk": "Acolyte", "Blacksmith": "Merchant",
    "Alchemist": "Merchant", "Assassin": "Thief", "Rogue": "Thief", "Star_Gladiator": "Taekwon",
    "Soul_Linker": "Taekwon", "Gunslinger": "Novice", "Ninja": "Novice", "SuperNovice": "Novice",
}  # fmt: skip
#: Base level at Job 50 of a first job, about.
SECOND_JOB_BASE = 70
#: A plant takes one point of damage from each blow, two blows a second.
BLOWS = 2.0
#: The two crystals of the Warlocks fall only for who wears the ring for it (item_db_equip.yml 2796, 2797), and the rate
#: of the server is no part of it.
RING = 0.007
MOST_DANGER = 0.6


@dataclass
class Place:
    map: str
    mobs: list[tuple[int, float]]
    hours: float
    danger: float


class Hunt:
    def __init__(self, rathena: Path, tables: Path, drops: float) -> None:
        self.judge = Judge(rathena, drops)
        ground = Tables(rathena, tables).ground
        #: Only where the free warper goes, and with how much of the map can be walked to from there.
        self.open = {name: ground.part(name)[1] for name in ground.landing}
        self.judge.landing = self.open
        self.world, self.drops = self.judge.world, drops
        self.items: dict[str, int] = {}
        for kind in ("usable", "equip", "etc"):
            self.items |= {row["AegisName"]: row["Id"] for row in body(rathena / f"db/re/item_db_{kind}.yml")}

    def chance(self, mob: int, item: int, level: int, place: str) -> float:
        row = self.world.mobs[mob]
        rate = self.world.rate("Drop", row.get("Level", 1) - level, place)
        left = 1.0
        for drop in row.get("Drops") or ():
            if self.items.get(drop["Item"]) == item:
                left *= 1 - min(1.0, drop["Rate"] / 10_000 * rate * self.drops)
        return 1 - left

    def at(self, place: str, who: Fighter, level: int, worth: dict[int, float], count: int) -> Place | None:
        """``worth``: what one of these gives of what is wanted (1 for a kill that counts)."""
        spawns = {i: row for i, row in self.world.spawns.get(place, {}).items() if row[0]}
        wanted = {mob: share for mob, share in worth.items() if share and mob in spawns}
        if not wanted or place not in self.world.maps:
            return None
        cells = self.world.maps[place][2]
        fights: list[tuple[int, float, float, float, bool]] = []
        for mob, (many, _) in spawns.items():
            row = self.world.mobs[mob]
            first = str(row.get("Ai", 6)).zfill(2) in AGGRESSIVE
            if "Hp" not in row or is_boss(row) or not (mob in wanted or (first and not is_plant(row))):
                continue
            sec = row["Hp"] / BLOWS if is_plant(row) else self.judge.fight_sec(who, row)
            if math.isinf(sec):
                if mob in wanted:
                    return None
                continue
            hurt = 0.0 if is_plant(row) else self.judge.hits(who, row, level)
            fights.append((many, sec, hurt, wanted.get(mob, 0.0), first))
        total = sum(row[0] for row in fights)
        ours = sum(row[0] for row in fights if row[3])
        if not ours:
            return None
        apart = 0.5 * math.sqrt(cells * who.targets / total) * 1.3
        walk = max(0.0, apart - who.range / 2) * CELL_SEC
        fight = sum(row[0] * row[1] for row in fights) / total
        each = fight + (walk + EXTRA_SEC + search_sec(cells / total, self.judge.landing.get(place, 100))) / who.targets
        back = sum(many / max(1.0, spawns[mob][1]) for mob, (many, _) in spawns.items() if mob in wanted)
        kills = min(1 / each * ours / total, back) if back else 0.0
        a_second = kills * sum(row[0] * row[3] for row in fights) / ours
        at_once = min(MOST_AT_ONCE, 1 + NOTICED * sum(row[0] for row in fights if row[4]) / cells)
        hurt = sum(row[0] * row[2] for row in fights) / total * at_once
        danger = max(0.0, (hurt - 400 / POTION_SEC) * fight * at_once) / self.judge.life.hp(who.job, level)
        if not a_second:
            return None
        return Place(
            place,
            sorted(wanted.items(), key=lambda row: -row[1]),
            count / a_second / 3600,
            danger,
        )

    def fits(self, place: str, worth: dict[int, float]) -> bool:
        """The rule of build_agent_jobs.py: monsters enough where we can walk, or nearly all of the map open to us."""
        many = sum(count for mob, (count, _) in self.world.spawns.get(place, {}).items() if worth.get(mob))
        return self.open[place] >= OPEN or many * self.open[place] >= FEWEST * 100

    def best(self, who: Fighter, level: int, worth: dict[int, float], count: int) -> list[Place]:
        places = [p for p in sorted(self.open) if self.fits(p, worth) and self.world.least_level(p) <= level]
        found = [row for p in places if (row := self.at(p, who, level, worth, count))]
        return sorted(
            (row for row in found if row.danger <= MOST_DANGER),
            key=lambda row: row.hours,
        )


def fighter(quest: dict[str, Any]) -> tuple[Fighter, int]:
    job = quest["job"]
    if job in THIRD:
        name, dps, reach, targets = THIRD[job]
        return Fighter(dps, reach, targets, "Neutral", False, name), 99
    family = FAMILY[job]
    name, dps, reach, targets = FIRST[family]
    level = max(quest["base_level"], 45 if family == "Novice" else SECOND_JOB_BASE)
    return Fighter(dps, reach, targets, "Neutral", False, name), level


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True)
    parser.add_argument("--only", default="")
    parser.add_argument("--drops", type=float, default=1.0)
    parser.add_argument("--better", type=float, default=0.0)
    parser.add_argument("--table", action="store_true")
    args = parser.parse_args()
    if args.table:
        usual = Hunt(args.rathena, args.tables, 1)
        tests = copy.copy(usual)
        tests.drops = 100
        print(tables(usual, tests, args.only))
        return 0
    hunt = Hunt(args.rathena, args.tables, args.drops)
    lines: list[tuple[float, str]] = []
    for quest in json.loads(QUESTS.read_text(encoding="utf-8"))["jobs"]:
        rows = {(i["item"], i["count"], i.get("quest", 0)): i for s in quest["steps"] for i in s.get("items", ())}
        if not rows or (args.only and quest["job"] != args.only):
            continue
        who, level = fighter(quest)
        for item in rows.values():
            hours, text = judge(hunt, who, level, item)
            ours, best = hours
            if args.better and not (best and ours / best >= args.better):
                continue
            lines.append((ours, f"{quest['name']} {item['name']} x{item['count']}: {text}"))
    for hours, text in sorted(lines, key=lambda row: -row[0]):
        print(f"{hours * 60:7.1f} min  {text}")
    return 0


def judge(hunt: Hunt, who: Fighter, level: int, item: dict[str, Any]) -> tuple[tuple[float, float], str]:
    """Hours in the best place of the file, and in the best of all; and what to say of it."""
    kill = item.get("quest", 0)
    mobs = hunt.world.mobs
    worth = {item["item"]: 1.0} if kill else {}
    text = f"shop {item['shop']['price']}z " if item.get("shop") else ""
    here = []
    for place in item.get("from", ()):
        for mob, _ in place["hunt"]:
            share = 1.0 if kill else hunt.chance(mob, item["item"], level, place["map"]) or RING
            here.append((place["map"], mob, share))
    ours: list[Place] = []
    for place in dict.fromkeys(name for name, _, _ in here):
        there = {mob: share for name, mob, share in here if name == place}
        if found := hunt.at(place, who, level, there, item["count"]):
            ours.append(found)
        else:
            text += f"[{place} none] "
    text += " / ".join(show(mobs, row) for row in sorted(ours, key=lambda row: row.hours))
    if not kill:
        worth = {mob: hunt.chance(mob, item["item"], level, "") for mob, row in mobs.items() if row.get("Drops")}
    others = hunt.best(who, level, {mob: share for mob, share in worth.items() if share}, item["count"])
    text += " || " + " / ".join(show(mobs, row) for row in others[:4])
    mine = min((row.hours for row in ours), default=0.0 if item.get("shop") else math.inf)
    return (mine, others[0].hours if others else 0.0), text


def tables(usual: Hunt, tests: Hunt, only: str) -> str:
    """One for each quest, in the order in which its steps ask."""
    lines: list[str] = []
    for quest in json.loads(QUESTS.read_text(encoding="utf-8"))["jobs"]:
        lists = [step["items"] for step in quest["steps"] if step.get("items")]
        if not lists or (only and quest["job"] != only):
            continue
        who, level = fighter(quest)
        lines += ["", f"### {quest['name']}（以 {level} 級估）", ""]
        lines += [
            "| 第幾份 | 要什麼 | 數量 | 哪裡拿 | 約幾分（1 倍） | 約幾分（掉寶 100 倍） | 危險 |",
            "| ---: | --- | ---: | --- | ---: | ---: | ---: |",
        ]
        sums = []
        for number, items in enumerate(lists, 1):
            rows = [row_of(usual, tests, who, level, item) for item in items]
            lines += [f"| {number} | " + " | ".join(row) + " |" for row in rows]
            sums.append(sum(int(row[3] or 0) for row in rows))
        if len(lists) > 1 and any(sums):
            lines += [
                "",
                "各份合計（1 倍，要買的不算）：" + "、".join(f"{n}：{m} 分" for n, m in enumerate(sums, 1) if m),
            ]
    return "\n".join(lines[1:])


def row_of(usual: Hunt, tests: Hunt, who: Fighter, level: int, item: dict[str, Any]) -> list[str]:
    """What, how many, where from, the minutes with either drop rate, and how much of our HP a minute there costs."""
    kill, shop, best = item.get("quest", 0), item.get("shop"), None
    where = []
    if shop:
        market = "伊甸園市集" if shop.get("way_in") else "商店"
        first = "，先存錢買" if item.get("save_up") else ""
        where.append(f"{market} `{shop['at'][0]}` {shop['price']:,}z{first}")
    minutes: list[str] = []
    for hunt in (usual, tests):
        found = []
        for place in item.get("from", ()):
            worth = {
                m: 1.0 if kill else hunt.chance(m, item["item"], level, place["map"]) or RING for m, _ in place["hunt"]
            }
            if row := hunt.at(place["map"], who, level, worth, item["count"]):
                found.append((row.hours, row, place))
        quickest = min(found, key=lambda row: row[0], default=None)
        best = best or quickest
        minutes.append("" if quickest is None else f"{max(1, math.ceil(quickest[0] * 60))}")
    chance = {}
    for place in item.get("from", ()):
        names = "、".join(
            name if kill else f"{name} {100 * (usual.chance(mob, item['item'], level, place['map']) or RING):.3g}%"
            for mob, name in place["hunt"]
        )
        chance[place["map"]] = f"{names}（`{place['map']}`）"
    first_map = best[2]["map"] if best else ""
    where += [chance[name] for name in sorted(chance, key=lambda name: name != first_map)]
    where = where or ["任務中 NPC 給"]
    danger = "" if best is None else f"{best[1].danger:.1f}"
    what = f"打倒 {item['name']}" if kill else item["name"]
    return [what, f"{item['count']:,}", "；".join(where), *minutes, danger]


def show(mobs: dict[int, Any], place: Place) -> str:
    who = ",".join(
        f"{mobs[mob]['AegisName']} Lv{mobs[mob].get('Level', 1)} {share * 100:.3g}%" for mob, share in place.mobs
    )
    return f"{place.map} {place.hours * 60:.1f}m d{place.danger:.2f} ({who})"


if __name__ == "__main__":
    sys.exit(main())
