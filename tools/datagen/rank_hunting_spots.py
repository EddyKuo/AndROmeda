#!/usr/bin/env python3
"""Ranks the maps to hunt on for a level: experience and Zeny an hour, estimated from the server's own numbers.

  python tools/datagen/rank_hunting_spots.py --rathena upstream/rathena --level 45 --dps 400
  python tools/datagen/rank_hunting_spots.py --rathena upstream/rathena --level 45 --dps 400 --element Fire --range 9
  python tools/datagen/rank_hunting_spots.py --rathena upstream/rathena --level 100 --dps 5000 --map gef_dun02

Read as data at run time: monsters (db/re/mob_db.yml), where and how many (the npc files the server loads), experience
by difference of level (level_penalty.yml), elements (attr_fix.yml), sizes of the maps (map_cache.dat), what NPCs pay
(item_db). Only maps that the free warper goes to (ro_agent warper_table.py) are listed.

An estimate, good for comparing maps with each other: one monster after the other (--targets for area attacks), walking
from one to the next at normal speed, never faster than they come back. Left out: rests, potions, flee, other players.
"""

from __future__ import annotations

import argparse
import functools
import json
import math
import re
import struct
import sys
import zlib
from pathlib import Path
from typing import Any

import yaml

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ro_agent" / "src"))
CELL_SEC = 0.15
#: Aiming, the last arrow's flight, waiting for what drops and picking it up.
EXTRA_SEC = 1.5
#: Looking for the next one, on top of the walk to it: seconds for each cell of ground that a monster has more than
#: SEEN_CELLS. From 247 recorded stays on 32 maps (2026-12-26): 0.1 s on orcsdun01 (80 cells each), 0.8 s with 250 cells,
#: 2.7 s on harboro2 with 523, where 42 % of the time went into looking.
SEARCH_SEC, SEEN_CELLS = 0.005, 60.0
#: The kinds of monster AI with the bit "aggressive" (mob.hpp e_aegis_monstertype).
AGGRESSIVE = {"04", "05", "08", "09", "10", "11", "12", "13", "19", "20", "21", "26", "27", "ABR_OFFENSIVE"}
WALKABLE = bytes({0, 2, 3, 4, 6})


def body(path: Path) -> list[dict[str, Any]]:
    data = yaml.load(path.read_text(encoding="utf-8"), Loader=getattr(yaml, "CSafeLoader", yaml.SafeLoader))
    return data.get("Body") or []


#: Monsters that a script sets out, not a spawn line (npc/re/mobs/dungeons/beach_dun.txt and iz_dun.txt, read 2026-12-26).
#: On com_d02_i two sets of three kinds take turns, 50 of each; a dead one is back after five seconds. The MVPs come
#: after 1500 kills, and not again for two hours. On moro_vol (npc/re/quests/quests_14_3_bis.txt) three guard a corner each,
#: and are back after a minute.
SCRIPTED = {
    "com_d02_i": {mob: (25, 5.0) for mob in (20270, 20271, 20272, 20274, 20275, 20276)}
    | {20273: (1, 7200.0), 20277: (1, 7200.0)},
    "iz_d04_i": {20811: (1, 7200.0)},
    "moro_vol": {mob: (1, 60.0) for mob in (3039, 3040, 3041)},
}


class World:
    def __init__(self, rathena: Path) -> None:
        self.root = rathena
        self.mobs = {row["Id"]: row for row in body(rathena / "db/re/mob_db.yml")}
        self.names = {row["AegisName"]: row["Id"] for row in self.mobs.values()}
        self.penalty = {
            row["Type"]: sorted((d["Difference"], d["Rate"]) for d in row["LevelDifferences"])
            for row in body(rathena / "db/re/level_penalty.yml")
        }
        self.elements = {row["Level"]: row for row in body(rathena / "db/re/attr_fix.yml")}
        self.sells: dict[str, int] = {}
        for file in ("item_db_etc", "item_db_equip", "item_db_usable"):
            for item in body(rathena / f"db/re/{file}.yml"):
                self.sells[item["AegisName"]] = item.get("Sell", item.get("Buy", 0) // 2)
        self.maps = self._maps()
        #: Map to monsters: where they are put, (x, y, cells to each side, how many). 0, 0 is anywhere on the map.
        self.spots: dict[str, dict[int, list[tuple[int, int, int, int, int]]]] = {}
        self.spawns = self._spawns()
        #: Where the difference of level cuts nothing (pc.cpp pc_level_penalty_mod): the illusion maps.
        flags = (rathena / "npc/re/mapflag/norenewalpenalty.txt").read_text(encoding="utf-8")
        self.flat = set(re.findall(r"(?m)^(\S+)\tmapflag\tnorenewalexppenalty", flags))

    def _maps(self) -> dict[str, tuple[int, int, int]]:
        found = {}
        for path in ("db/map_cache.dat", "db/re/map_cache.dat"):
            data = (self.root / path).read_bytes()
            count, at = struct.unpack_from("<H", data, 4)[0], 8
            for _ in range(count):
                name, width, height, size = struct.unpack_from("<12shhi", data, at)
                at += 20
                cells = zlib.decompress(data[at : at + size])
                at += size
                walkable = len(cells) - len(cells.translate(None, WALKABLE))
                found[name.split(b"\0")[0].decode()] = (width, height, walkable)
        return found

    def _spawns(self) -> dict[str, dict[int, tuple[int, float]]]:
        """Map to monsters: how many, and seconds until one is back."""
        files: list[Path] = []
        for conf in sorted((self.root / "npc").glob("**/scripts*.conf")):
            if "pre-re" in conf.parts:
                continue
            for line in conf.read_text(encoding="utf-8", errors="replace").splitlines():
                if (m := re.match(r"\s*npc:\s*(\S+)", line)) and "pre-re" not in m[1]:
                    files.append(self.root / m[1])
        found: dict[str, dict[int, tuple[int, float]]] = {}
        for file in dict.fromkeys(files):
            if not file.is_file():
                continue
            for line in file.read_text(encoding="utf-8", errors="replace").splitlines():
                parts = line.split("\t")
                if len(parts) < 4 or line.startswith("//") or parts[1] not in ("monster", "boss_monster"):
                    continue
                what = parts[3].split("//")[0].split(",")
                mob = int(what[0]) if what[0].strip().isdigit() else self.names.get(what[0].strip(), 0)
                if mob not in self.mobs:
                    continue
                count = int(what[1])
                delay = int(what[2]) / 1000 if len(what) > 2 and what[2].strip().isdigit() else 0.0
                had = found.setdefault(parts[0].split(",")[0], {}).get(mob, (0, 0.0))
                found[parts[0].split(",")[0]][mob] = (had[0] + count, max(had[1], delay))
                name, *at = parts[0].split(",")
                x, y, rx, ry = ([int(n) if n.strip().isdigit() else 0 for n in at] + [0] * 4)[:4]
                self.spots.setdefault(name, {}).setdefault(mob, []).append((x, y, rx, ry, count))
        for place, mobs in SCRIPTED.items():
            found.setdefault(place, {}).update(mobs)
        return found

    @functools.cached_property
    def by_warper(self) -> set[str]:
        """Also what lies one gate behind a map that he goes to."""
        from ro_agent.rules.gates import GATES
        from ro_agent.behavior.town.warper_table import REGIONS

        behind = {name for name, gate in GATES.items() if not gate.for_quests}
        return {name for places in REGIONS.values() for _, maps in places for name in maps.split()} | behind

    @staticmethod
    def least_level(place: str) -> int:
        """The Base level that the gate of a map asks for."""
        from ro_agent.rules.gates import GATES

        return GATES[place].level if place in GATES else 1

    def rate(self, kind: str, difference: int, place: str = "") -> float:
        """level_penalty.yml: from 3 up the next lower step counts, below zero the next higher (mob.cpp)."""
        if place in self.flat:
            return 1.0
        best = 100.0
        for step, rate in self.penalty[kind]:
            if (step > 0 and difference >= step) or (step < 0 and difference <= step):
                best = rate
                if step < 0:
                    return best / 100
        return best / 100

    def element(self, attack: str, mob: dict[str, Any]) -> float:
        row = self.elements[mob.get("ElementLevel", 1)].get(attack, {})
        return row.get(mob.get("Element", "Neutral"), 100) / 100


def search_sec(cells: float, landing: int = 100) -> float:
    """How long until the next monster is found: cells of ground for each one, and the percent of the map that can be
    walked to. A fly wing that lands on the rest finds nobody."""
    return SEARCH_SEC * max(0.0, cells - SEEN_CELLS) * 100 / max(1, landing)


def is_boss(mob: dict[str, Any]) -> bool:
    return mob.get("Class") == "Boss" or "MvpExp" in mob or bool((mob.get("Modes") or {}).get("Mvp"))


def is_plant(mob: dict[str, Any]) -> bool:
    return (mob["Hp"] <= 30 and mob.get("Level", 1) <= 1) or mob.get("Class") in ("Guardian", "Battlefield", "Event")


def judge(world: World, name: str, args: argparse.Namespace) -> dict[str, Any] | None:
    spawns = {world.mobs[i]["Id"]: v for i, v in world.spawns.get(name, {}).items()}
    prey, bosses = [], []
    for mob_id, (count, delay) in spawns.items():
        mob = world.mobs[mob_id]
        if is_boss(mob):
            bosses.append(mob["Name"])
        elif not is_plant(mob) and count:
            factor = max(0.0, world.element(args.element, mob))
            defense = mob.get("MagicDefense" if args.magic else "Defense", 0)
            taken = (1000 + defense) / (1000 + defense * 10) if args.magic else (4000 + defense) / (4000 + defense * 10)
            fight = mob["Hp"] / (args.dps * factor * taken) if factor else math.inf
            exp = world.rate("Exp", mob.get("Level", 1) - args.level, name)
            drop = world.rate("Drop", mob.get("Level", 1) - args.level, name)
            zeny = sum(
                world.sells.get(d["Item"], 0) * min(1, d["Rate"] / 10_000 * drop) for d in mob.get("Drops") or []
            )
            first = str(mob.get("Ai", 6)).zfill(2) in AGGRESSIVE
            prey.append(
                dict(
                    id=mob_id,
                    name=mob["Name"],
                    level=mob.get("Level", 1),
                    count=count,
                    back_sec=delay,
                    fight_sec=fight,
                    base=mob.get("BaseExp", 0) * exp,
                    job=mob.get("JobExp", 0) * exp,
                    zeny=zeny,
                    attack=mob.get("Attack", 0) + mob.get("Attack2", 0),
                    first=first,
                    element=f"{mob.get('Element', 'Neutral')}{mob.get('ElementLevel', 1)}",
                    race=mob.get("Race", "Formless"),
                    size=mob.get("Size", "Small"),
                )
            )
    if not prey or name not in world.maps:
        return None
    # What takes long and brings little is left alone, unless it attacks first.
    worth = [m for m in prey if m["fight_sec"] < args.most_sec or m["first"]]
    if not worth or any(math.isinf(m["fight_sec"]) for m in worth):
        worth = [m for m in worth if not math.isinf(m["fight_sec"])]
    total = sum(m["count"] for m in worth)
    if not total:
        return None
    cells = world.maps[name][2]
    apart = 0.5 * math.sqrt(cells * args.targets / total) * 1.3
    walk = max(0.0, apart - args.range / 2) * CELL_SEC
    each = (
        sum(m["count"] * m["fight_sec"] for m in worth) / total
        + (walk + EXTRA_SEC + search_sec(cells / total)) / args.targets
    )
    # No faster than they come back.
    back = sum(m["count"] / max(1.0, m["back_sec"]) for m in worth)
    an_hour = 3600 * min(1 / each, back)
    share = lambda key: sum(m["count"] * m[key] for m in worth) / total  # noqa: E731
    return dict(
        map=name,
        base_hour=round(share("base") * an_hour),
        job_hour=round(share("job") * an_hour),
        zeny_hour=round(share("zeny") * an_hour),
        kills_hour=round(an_hour),
        cells_per_monster=round(cells / total),
        monsters=sorted(worth, key=lambda m: -m["count"]),
        left_alone=[m["name"] for m in prey if m not in worth],
        most_attack=max(m["attack"] for m in worth),
        attack_first=sum(m["count"] for m in worth if m["first"]),
        bosses=bosses,
    )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--level", type=int, required=True, help="Base level of the character")
    parser.add_argument("--dps", type=float, required=True, help="damage a second against no defence, neutral")
    parser.add_argument("--element", default="Neutral", help="of the attack: Neutral Fire Water Wind Earth Holy ...")
    parser.add_argument("--magic", action="store_true", help="magic defence counts")
    parser.add_argument("--range", type=float, default=1, help="cells")
    parser.add_argument("--targets", type=float, default=1, help="monsters hit by one attack")
    parser.add_argument("--most-sec", type=float, default=15, help="monsters that take longer are left alone")
    parser.add_argument("--most-attack", type=float, default=math.inf, help="leave out maps with a stronger monster")
    parser.add_argument("--no-boss", action="store_true", help="leave out maps where an MVP or mini boss walks")
    parser.add_argument("--by", default="base_hour", choices=["base_hour", "job_hour", "zeny_hour"])
    parser.add_argument("--map", help="only this one, in full")
    parser.add_argument("--top", type=int, default=15)
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args()
    world = World(args.rathena)
    names = [args.map] if args.map else sorted(world.by_warper & world.spawns.keys())
    names = [name for name in names if world.least_level(name) <= args.level]
    found = [spot for name in names if (spot := judge(world, name, args)) is not None]
    if not args.map:
        found = [s for s in found if s["most_attack"] <= args.most_attack and not (args.no_boss and s["bosses"])]
        found = sorted(found, key=lambda s: -s[args.by])[: args.top]
    if args.json:
        print(json.dumps(found, ensure_ascii=False))
        return 0
    for s in found:
        print(
            f"{s['map']:<12} base/h {s['base_hour']:>9,}  job/h {s['job_hour']:>9,}  zeny/h {s['zeny_hour']:>7,}"
            f"  kills/h {s['kills_hour']:>4}  cells/mob {s['cells_per_monster']:>4}  max atk {s['most_attack']:>5}"
            f"  attack first {s['attack_first']:>3}  boss {', '.join(s['bosses']) or '-'}"
        )
        for m in s["monsters"][: None if args.map else 4]:
            print(
                f"    {m['count']:>3} x {m['name']} #{m['id']} lv{m['level']} {m['element']} {m['race']} {m['size']}"
                f"  {m['fight_sec']:.1f}s  exp {m['base']:.0f}/{m['job']:.0f}{'  attacks first' if m['first'] else ''}"
            )
    return 0


if __name__ == "__main__":
    sys.exit(main())
