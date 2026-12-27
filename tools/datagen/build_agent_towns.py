#!/usr/bin/env python3
"""Builds ro_agent/presets/towns.json: for each town where its storage, shops and repairman stand, and what the
shops sell at what price. ro-agent's setting ``home: payon`` is filled in from it (docs/2-dev/26-agent/265).

  python tools/datagen/build_agent_towns.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_towns.py --rathena upstream/rathena --tables dist/data/tables --check

Sources, read at build time (only cells, item numbers and prices are taken over, no script text):

* the NPC files that ro_server loads (build_map_npcs.py npc_files: its own import folder, then rAthena's
  npc/re/scripts_main.conf). ``shop`` lines give the shops; a script that calls F_Kafra or openstorage is a storage
  NPC; one that calls repairmain or repairall is a repairman. duplicate() counts as what it copies.
* a script that does nothing but let one choose from a menu which shop to open (callshop): a shop for each entry that
  sells, written "prt_in 162 135 1" with the number of the entry. rAthena's ammunition dealers are such.
* npc/re/merchants/Dealer_Update.txt takes shops and goods away when the server starts, with feature.barter on
  (rAthena's default, and ro_server's).
* warps from a town to a map with "_in" in its name: that map is the inside of its houses.
* db/re/item_db_*.yml and the import folder's item_db.yml: what an item costs where a shop says -1 (Buy, else twice
  Sell: rAthena itemdb.cpp).
* world_info.tsv (twRO): the names of the towns.

A town without a storage or without a shop is left out. NPC names are not kept: ro-agent finds an NPC by its cell.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

import build_map_npcs as npcs

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "presets" / "towns.json"
IMPORT = ROOT / "ro_server" / "data" / "import"
ITEM_FILES = ("item_db_usable.yml", "item_db_equip.yml", "item_db_etc.yml")

STORAGE = re.compile(r'"F_Kafra"|\bopenstorage\b')
# Kafras of guild castles and of special places call the same function; only those in towns are looked at.
REPAIR = re.compile(r'"repairmain"|\brepairall\b')
# A cell where more than one shop stands: nobody can say which of them answers.
Shop = dict[int, int]
Cell = tuple[str, int, int]
UPDATE = "Dealer_Update.txt"


def prices(rathena: Path, extra: Path) -> dict[int, int]:
    """Item id to what a shop asks for it. A line reader: the files are large and their style is always the same."""
    found: dict[int, int] = {}
    files = [rathena / "db" / "re" / name for name in ITEM_FILES] + [extra / "db" / "item_db.yml"]
    for path in files:
        if not path.is_file():
            continue
        item, buy, sell = None, None, None

        def keep() -> None:
            if item is not None and (buy is not None or sell is not None):
                found[item] = buy if buy is not None else 2 * sell

        for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
            if m := re.match(r"\s+- Id:\s*(\d+)", line):
                keep()
                item, buy, sell = int(m[1]), None, None
            elif m := re.match(r"    (Buy|Sell):\s*(\d+)", line):
                if m[1] == "Buy":
                    buy = int(m[2])
                else:
                    sell = int(m[2])
        keep()
    return found


def goods(w4: str, cost: dict[int, int]) -> Shop:
    """``<sprite>,<item>:<price>[:<stock>][,...]``; a word such as "yes" for the discount is passed over."""
    found: Shop = {}
    for part in w4.split(",")[1:]:
        # A marketshop has a third number, its stock.
        if m := re.fullmatch(r"\s*(\d+):(-?\d+)(?::-?\d+)?\s*", part):
            item, price = int(m[1]), int(m[2])
            if price < 0:
                price = cost.get(item, 0)
            if price > 0:
                found[item] = price
    return found


def taken_away(files: list[str]) -> tuple[set[str], dict[str, set[int]]]:
    """(NPCs that are unloaded when the server starts, items that a shop no longer sells), by unique name."""
    gone: set[str] = set()
    unsold: dict[str, set[int]] = {}
    for path in files:
        if Path(path).name != UPDATE:
            continue
        text = Path(path).read_text(encoding=npcs.LATIN1)
        body = next(b for _, w2, _, _, b in npcs.top_level(text) if w2.strip().lower() == "script")
        found = re.search(r'if\s*\(\s*getbattleflag\("feature\.barter"\)\s*\)\s*\{(.*?)\}\s*else\b', body, re.DOTALL)
        if found is None:
            raise SystemExit(f"{path}: not written as before; look at it again")
        gone |= set(re.findall(r'unloadnpc\s*"([^"]+)"', found[1]))
        for name, items in re.findall(r'npcshopdelitem\s*"([^"]+)"\s*,([\d\s,]+);', found[1]):
            unsold.setdefault(name, set()).update(int(item) for item in items.split(","))
    return gone, unsold


def menu_of(body: str) -> dict[int, str]:
    """Which entry of the menu opens which shop to buy from. Empty when the script does anything else besides."""
    talk = body.split("OnInit:")[0]
    if talk.count("select(") != 1 or re.search(r"\b(if|goto|callfunc|callsub|menu)\b", talk):
        return {}
    cases = re.split(r"\bcase\s+(\d+)\s*:", talk)
    found = {}
    for number, text in zip(cases[1::2], cases[2::2], strict=True):
        if called := re.search(r'\bcallshop\s*\(?\s*"([^"]+)"\s*,\s*1\s*\)?\s*;', text):
            found[int(number)] = called[1]
    return found


def collect(files: list[str], cost: dict[int, int]) -> tuple[dict, dict, dict, list[tuple[str, str]]]:
    """(cell to goods, storage cells, repair cells, warps between maps). The key of a shop may have a fourth part: the
    entry of the menu."""
    gone, unsold = taken_away(files)
    # Where each script with a menu of shops stands.
    menus: dict[Cell, dict[int, str]] = {}
    menu_kinds: dict[str, dict[int, str]] = {}
    shops: dict[tuple, Shop] = {}
    storages: dict[tuple[str, int, int], None] = {}
    repairs: dict[tuple[str, int, int], None] = {}
    warps: list[tuple[str, str]] = []
    # Unique name to what duplicate() copies.
    kinds: dict[str, tuple[str, Shop | None]] = {}
    for path in files:
        text = Path(path).read_text(encoding=npcs.LATIN1)
        for w1, w2, w3, w4, body in npcs.top_level(text):
            kind = w2.strip()
            _, unique = npcs.split_name(w3)
            place = npcs.placement(w1)
            if kind.lower() in ("warp", "warp2"):
                to = w4.split(",")
                if place and len(to) > 2:
                    warps.append((place[0], to[2].strip()))
                continue
            if copied := re.fullmatch(r"duplicate\s*\((.*)\)", kind, re.IGNORECASE):
                what, sold = kinds.get(copied[1], ("", None))
                if place and unique not in gone and (menu := menu_kinds.get(copied[1])):
                    menus[place] = menu
            elif kind.lower() in ("shop", "marketshop"):
                what, sold = "shop", goods(w4, cost)
                sold = {item: price for item, price in sold.items() if item not in unsold.get(unique, ())}
            elif kind.lower() == "script":
                hidden = npcs.starts_hidden(body, unique)
                is_storage, is_repair = STORAGE.search(body), REPAIR.search(body)
                what = "" if hidden else "storage" if is_storage else "repair" if is_repair else ""
                sold = None
                if menu := menu_of(body):
                    menu_kinds[unique] = menu
                    if place and not hidden and unique not in gone:
                        menus[place] = menu
            else:
                continue
            kinds[unique] = what, sold
            if place is None or unique in gone:
                continue
            if what == "shop" and sold:
                seen = shops.get(place)
                shops[place] = sold if seen is None else {i: p for i, p in sold.items() if seen.get(i) == p}
            elif what == "storage":
                storages.setdefault(place)
            elif what == "repair":
                repairs.setdefault(place)
    for place, menu in menus.items():
        for number, name in menu.items():
            if (sold := kinds.get(name, ("", None))[1]) and place not in shops:
                shops[*place, number] = sold
    return shops, storages, repairs, warps


def town_names(tables: Path) -> dict[str, str]:
    """Map key to its twRO name."""
    names = {}
    for line in (tables / "world_info.tsv").read_text(encoding="utf-8").splitlines():
        kind, *rest = line.split("\t")
        if kind == "map" and len(rest) > 1:
            names[rest[0]] = rest[1]
    return names


def towns_of(files: list[str]) -> list[str]:
    """The maps with the "town" mapflag, in the order of the file."""
    found = []
    for path in files:
        for w1, w2, w3, *_ in npcs.top_level(Path(path).read_text(encoding=npcs.LATIN1)):
            if w2.strip().lower() == "mapflag" and w3.strip().lower() == "town" and w1 not in found:
                found.append(w1)
    return found


def text(place: tuple) -> str:
    return " ".join(map(str, place))


def build(rathena: Path, tables: Path) -> dict:
    files = npcs.npc_files(str(rathena), str(IMPORT))
    shops, storages, repairs, warps = collect(files, prices(rathena, IMPORT))
    names, towns = town_names(tables), {}
    for town in towns_of(files):
        inside = {to for start, to in warps if start == town and "_in" in to}
        near = [p for p in storages if p[0] == town] or [p for p in storages if p[0] in inside]
        here = [p for p in shops if p[0] == town] + [p for p in shops if p[0] in inside]
        if not near or not any(shops[p] for p in here if len(p) == 3) or town not in names:
            continue
        storage = near[0]

        def far(place: tuple[str, int, int]) -> tuple[bool, int]:
            return place[0] != storage[0], max(abs(place[1] - storage[1]), abs(place[2] - storage[2]))

        mending = sorted((p for p in repairs if p[0] == town or p[0] in inside), key=far)
        towns[town] = {
            "name": names[town],
            "storage": text(storage),
            "repair": text(mending[0]) if mending else "",
            # The ones in the open come first, the nearest to the storage before the others.
            "shops": {text(p): {str(i): c for i, c in shops[p].items()} for p in sorted(here, key=far) if shops[p]},
        }
    return towns


def render(towns: dict) -> str:
    rows = []
    for town, about in towns.items():
        shops = ",\n".join(f"   {json.dumps(at)}: {json.dumps(sold)}" for at, sold in about["shops"].items())
        head = ", ".join(
            f"{json.dumps(k)}: {json.dumps(about[k], ensure_ascii=False)}" for k in ("name", "storage", "repair")
        )
        rows.append(f' {json.dumps(town)}: {{{head}, "shops": {{\n{shops}\n }}}}')
    return "{\n" + ",\n".join(rows) + "\n}\n"


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/presets/towns.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with world_info.tsv")
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = render(build(args.rathena, args.tables))
    if args.check:
        same = args.out.is_file() and args.out.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {args.out}")
        return 0 if same else 1
    args.out.write_text(made, encoding="utf-8", newline="\n")
    print(f"{args.out}: {len(json.loads(made))} towns")
    return 0


if __name__ == "__main__":
    sys.exit(main())
