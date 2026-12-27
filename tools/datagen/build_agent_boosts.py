#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/boost_table.py: the potions of attack speed that shops sell, what they do, and
which jobs can drink them. ro-agent buys and drinks the best one (docs/2-dev/26-agent/265 §5.13).

  python tools/datagen/build_agent_boosts.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_boosts.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_usable.yml, the numbers of the statuses and of the jobs of rAthena. Only numbers are taken
over.
"""

from __future__ import annotations

import argparse
import re
import sys
import textwrap
from pathlib import Path

from build_agent_bows import ROOT
from build_agent_routes import Tables
from build_agent_weapons import LINES
from rank_hunting_spots import body

OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "boost_table.py"
EVERYBODY = LINES | {
    "Archer": ["archer", "archer_high"],
    "Hunter": ["hunter", "sniper", "ranger", "ranger_t", "windhawk"],
    "BardDancer": [
        *("bard", "dancer", "clown", "gypsy", "minstrel", "wanderer", "minstrel_t", "wanderer_t"),
        *("troubadour", "trouvere"),
    ],
    "Taekwon": ["taekwon"],
    "StarGladiator": ["star_gladiator", "star_emperor", "sky_emperor"],
}
# The better one first: SC_ASPDPOTION2, 1, 0 (rathena status.cpp: 20, 15 and 10 %).
DRINKS = (657, 656, 645)
SYRUP = 11624
ICONS = ("EFST_ATTHASTE_POTION1", "EFST_ATTHASTE_POTION2", "EFST_ATTHASTE_POTION3", "EFST_ATTHASTE_INFINITY")


def build(rathena: Path, tables: Path) -> tuple[str, list[str]]:
    wrong: list[str] = []
    names = Tables(rathena, tables)
    numbers = {}
    for line in (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines():
        cells = line.split("\t")
        if cells[0] == "status" and cells[2] in ICONS:
            numbers[cells[2]] = int(cells[1])
    known = {row["Id"]: row for row in body(rathena / "db/re/item_db_usable.yml") if row["Id"] in (*DRINKS, SYRUP)}
    rows, jobs_of_all = [], []
    for item in DRINKS:
        row = known[item]
        found = re.search(r"SC_ASPDPOTION(\d),(\d+)", row["Script"])
        assert found is not None
        jobs = row.get("Jobs") or {"All": True}
        lines = [ids for name, ids in EVERYBODY.items() if jobs.get(name, jobs.get("All", False))]
        ids = sorted({number for line in lines for number in names.ids_of(line, wrong)})
        text = textwrap.fill(" ".join(map(str, ids)), 112, initial_indent=" " * 4, subsequent_indent=" " * 4)
        status = numbers[ICONS[int(found[1])]]
        jobs_of_all.append(f'    {item}: """\n{text}\n    """,\n')
        rows.append(f"    {item}: Boost({status}, {row.get('EquipLevelMin', 0)}, _jobs({item})),\n")
    text = (
        '"""Made by tools/datagen/build_agent_boosts.py from the item database. Not to be changed by hand."""\n\n'
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Boost(NamedTuple):\n    # What shows while it works, for half an hour.\n    status: int\n"
        "    # Base level.\n    level: int\n    jobs: frozenset[int]\n\n\n"
        f"_JOBS = {{\n{''.join(jobs_of_all)}}}\n\n\n"
        "def _jobs(item: int) -> frozenset[int]:\n    return frozenset(map(int, _JOBS[item].split()))\n\n\n"
        "# The best one first.\n"
        f"SPEED: Mapping[int, Boost] = {{\n{''.join(rows)}}}\n"
        "# While one of these is on, a potion that is no better does nothing.\n"
        f"FASTER = {tuple(numbers[icon] for icon in ICONS)}\n"
        "# 藍色糖漿: SP for who fights with magic. The blue potion itself is in no shop.\n"
        f"SYRUP, SYRUP_LEVEL = {SYRUP}, {known[SYRUP]['EquipLevelMin']}\n"
    )
    return text, wrong


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/boost_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    if args.check:
        same = OUT.is_file() and OUT.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {OUT}")
        return 0 if same else 1
    OUT.write_text(made, encoding="utf-8", newline="\n")
    print(f"{OUT.name}: {len(DRINKS)} potions")
    return 0


if __name__ == "__main__":
    sys.exit(main())
