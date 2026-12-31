#!/usr/bin/env python3
"""Builds mob_drops.tsv for the drops on the world map (ro_client/src/windows/mob_drops.hpp,
docs/3-features/33-ui/336-world-map-monsters.md).

No packet tells the client what a monster drops, so it is read from the server's own files:

* db/re/mob_db.yml: Drops and MvpDrops (rates of 10000), Level, FixedItemDrop (no level penalty);
  db/import/mob_db.yml overrides.
* db/re/map_drops.yml: what falls on one map only (rates of 100000).
* db/re/level_penalty.yml, Type Drop: the rate by monster level minus player level.
* The monster lines of every NPC script the server loads (the file list of build_map_npcs.py: npc/re/scripts_main.conf,
  and with --import ro_server's own). Monsters a script summons (the `monster` command) have no such line.
* --catalog agent_catalog.tsv: twRO's names, for monsters the client's Navi_Mob table does not have.

Only numbers and names are taken over.

Output lines (tab separated):
    penalty  <monster level - player level> <rate, 100 = unchanged>      (the steps of the table; between them the nearest
                                                                          step towards 0 holds, pc.cpp loadingFinished)
    mob      <id> <level> <1: no level penalty> <name>
    drop     <monster id> <item id> <rate / 10000> <1: MVP reward>
    mapdrop  <map> <monster id, 0 = every monster> <item id> <rate / 100000>
    spawn    <map> <monster id> <amount> <respawn ms> <1: MVP>

usage: build_mob_drops.py --rathena upstream/rathena [--import ro_server/data/import] [--catalog build/agent_catalog.tsv]
       > build/mob_drops.tsv
"""

import argparse
import re
import sys
from pathlib import Path

from build_map_npcs import LATIN1, npc_files, top_level

ITEM_FILES = [f"db/re/item_db_{kind}.yml" for kind in ("equip", "usable", "etc")] + ["db/import/item_db.yml"]
MOB_FILES = ["db/re/mob_db.yml", "db/import/mob_db.yml"]


def lines(path: Path) -> list[str]:
    if not path.is_file():
        return []
    return [line for line in path.read_text(encoding="utf-8", errors="replace").splitlines() if not line.lstrip().startswith("#")]


def value(text: str) -> str:
    text = text.split(" #")[0].strip()
    return text[1:-1] if len(text) > 1 and text[0] == text[-1] and text[0] in "\"'" else text


def read_items(root: Path, extra: list[Path]) -> dict[str, int]:
    """Aegis name, in lower case as the server looks it up, to item ID."""
    ids: dict[str, int] = {}
    for path in [root / name for name in ITEM_FILES] + extra:
        current = 0
        for line in lines(path):
            if m := re.match(r"^  - Id: (\d+)", line):
                current = int(m.group(1))
            elif current and (m := re.match(r"^    AegisName: (.+)", line)):
                ids[value(m.group(1)).lower()] = current
    return ids


class Mob:
    def __init__(self) -> None:
        self.aegis = self.name = ""
        self.level = 1
        self.fixed = self.mvp = False
        self.drops: list[tuple[str, int]] = []
        self.mvp_drops: list[tuple[str, int]] = []


def read_mobs(root: Path) -> dict[int, Mob]:
    mobs: dict[int, Mob] = {}
    for name in MOB_FILES:
        mob, into, item, first = None, None, "", False
        for line in lines(root / name):
            if m := re.match(r"^  - Id: (\d+)", line):
                mob, into = mobs.setdefault(int(m.group(1)), Mob()), None
                continue
            if mob is None:
                continue
            if m := re.match(r"^    (\w+):\s*(.*)$", line):
                key, text = m.group(1), value(m.group(2))
                into = {"Drops": mob.drops, "MvpDrops": mob.mvp_drops}.get(key)
                first = into is not None
                if key == "AegisName":
                    mob.aegis = text
                elif key == "Name":
                    mob.name = text
                elif key == "Level":
                    mob.level = int(text)
                elif key == "Class" and text == "Event":  # mob.cpp: CLASS_EVENT has MD_FIXEDITEMDROP
                    mob.fixed = True
                elif key == "MvpExp" and int(text) > 0:  # navi.cpp write_spawn: mexp
                    mob.mvp = True
                continue
            if m := re.match(r"^      FixedItemDrop: (\w+)", line):
                mob.fixed = m.group(1) == "true"
            if into is None:
                continue
            if m := re.match(r"^      - (?:Index: \d+|Item: (\S+))", line):
                if first:  # a list in an import file stands for the whole one before
                    into.clear()
                    first = False
                item = value(m.group(1) or "")
            elif m := re.match(r"^        Item: (\S+)", line):
                item = value(m.group(1))
            elif item and (m := re.match(r"^        Rate: (\d+)", line)):
                into.append((item, int(m.group(1))))
    return mobs


def read_map_drops(root: Path) -> list[tuple[str, str, str, int]]:
    """(map, monster's aegis name or "", item, rate of 100000)"""
    out = []
    for name in ("db/re/map_drops.yml", "db/import/map_drops.yml"):
        where = mob = item = ""
        for line in lines(root / name):
            if m := re.match(r"^  - Map: (\S+)", line):
                where, mob = value(m.group(1)), ""
            elif re.match(r"^    GlobalDrops:", line):
                mob = ""
            elif m := re.match(r"^      - Monster: (\S+)", line):
                mob = value(m.group(1))
            elif m := re.match(r"^\s+(?:- )?Item: (\S+)", line):
                item = value(m.group(1))
            elif item and (m := re.match(r"^\s+Rate: (\d+)", line)):
                out.append((where, mob, item, int(m.group(1))))
                item = ""
    return out


def read_penalty(root: Path) -> dict[int, int]:
    steps: dict[int, int] = {}
    for name in ("db/re/level_penalty.yml", "db/import/level_penalty.yml"):
        kind, difference = "", 0
        for line in lines(root / name):
            if m := re.match(r"^  - Type: (\w+)", line):
                kind = m.group(1).lower()
            elif m := re.match(r"^      - Difference: (-?\d+)", line):
                difference = int(m.group(1))
            elif kind == "drop" and (m := re.match(r"^        Rate: (\d+)", line)):
                steps[difference] = int(m.group(1))
    return steps


SHORTEST_RESPAWN = 1000  # conf/battle/monster.conf mob_respawn_time


def read_spawns(files: list[str]) -> dict[tuple[str, int, int], int]:
    """(map, monster, respawn ms) to the amount: the monster lines (npc.cpp npc_parse_mob: id,amount,delay1,...)."""
    out: dict[tuple[str, int, int], int] = {}
    for path in files:
        for w1, w2, _, w4, _ in top_level(Path(path).read_text(encoding=LATIN1)):
            if w2.strip().lower() not in ("monster", "boss_monster"):
                continue
            fields = [field.strip() for field in w4.split(",")]
            if len(fields) < 2 or not fields[0].isdigit() or not fields[1].isdigit():
                continue
            # Left out or below mob_respawn_time: 5 seconds (npc_parse_mob; ro_server NpcFiles.cs has the same).
            delay = int(fields[2]) if len(fields) > 2 and fields[2].isdigit() else 0
            delay = delay if delay >= SHORTEST_RESPAWN else 5000
            key = (w1.split(",")[0].strip(), int(fields[0]), delay)
            out[key] = out.get(key, 0) + int(fields[1])
    return out


def read_names(path: Path | None) -> dict[int, str]:
    if path is None or not path.is_file():
        return {}
    rows = (line.split("\t") for line in path.read_text(encoding="utf-8").splitlines() if line.startswith("mob\t"))
    return {int(row[1]): row[3] for row in rows if len(row) > 3 and row[3]}


def build(rathena: Path, import_root: Path | None, catalog: Path | None) -> tuple[list[str], list[str]]:
    own = [import_root / "db/item_db.yml"] if import_root else []
    items, mobs, names = read_items(rathena, own), read_mobs(rathena), read_names(catalog)
    by_aegis = {mob.aegis.lower(): number for number, mob in mobs.items()}
    missing: set[str] = set()

    def item_id(name: str) -> int:
        found = items.get(name.lower(), 0)
        if not found:
            missing.add(name)
        return found

    out = ["# Made by tools/datagen/build_mob_drops.py. Not to be changed by hand."]
    out += [f"penalty\t{difference}\t{rate}" for difference, rate in sorted(read_penalty(rathena).items())]
    for number, mob in sorted(mobs.items()):
        out.append(f"mob\t{number}\t{mob.level}\t{int(mob.fixed)}\t{names.get(number) or mob.name}")
        for kind, drops in enumerate((mob.drops, mob.mvp_drops)):
            out += [f"drop\t{number}\t{item_id(item)}\t{rate}\t{kind}" for item, rate in drops if rate and item_id(item)]
    for where, aegis, item, rate in read_map_drops(rathena):
        number = by_aegis.get(aegis.lower(), -1) if aegis else 0
        if number >= 0 and item_id(item):
            out.append(f"mapdrop\t{where}\t{number}\t{item_id(item)}\t{rate}")
    for (where, number, delay), amount in sorted(read_spawns(npc_files(str(rathena), str(import_root) if import_root else None)).items()):
        if number in mobs:
            out.append(f"spawn\t{where}\t{number}\t{amount}\t{delay}\t{int(mobs[number].mvp)}")
    return out, sorted(missing)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--import", dest="import_root", type=Path, help="ro_server's data/import")
    parser.add_argument("--catalog", type=Path, help="agent_catalog.tsv, for the Chinese names")
    args = parser.parse_args()
    out, missing = build(args.rathena, args.import_root, args.catalog)
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stdout.write("\n".join(out) + "\n")
    counts = {kind: sum(1 for line in out if line.startswith(kind + "\t")) for kind in ("mob", "drop", "mapdrop", "spawn")}
    print(", ".join(f"{count} {kind}" for kind, count in counts.items()), file=sys.stderr)
    if missing:
        print(f"{len(missing)} item names without an ID: {' '.join(missing[:10])}", file=sys.stderr)
    return 0 if counts["drop"] and counts["spawn"] else 1


if __name__ == "__main__":
    sys.exit(main())
