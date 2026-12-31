#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/boost.json: the potions of attack speed that shops sell, what they do,
and which jobs can drink them. ro-agent buys and drinks the best one (docs/2-dev/26-agent/265 §5.13).

  python tools/datagen/build_agent_boosts.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_boosts.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_usable.yml, the numbers of the statuses and of the jobs of rAthena, and item_db.yml of
ro_server's import folder (agent_items.py). Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

from agent_items import USABLE, items
from agent_stamps import finish, watch
from agent_tables import TABLES, table
from build_agent_routes import Tables
from build_agent_weapons import LINES

OUT = TABLES / "boost.json"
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
    known = items(rathena, USABLE)
    speed = {}
    for item in DRINKS:
        row = known[item]
        found = re.search(r"SC_ASPDPOTION(\d),(\d+)", row["Script"])
        assert found is not None
        jobs = row.get("Jobs") or {"All": True}
        lines = [ids for name, ids in EVERYBODY.items() if jobs.get(name, jobs.get("All", False))]
        ids = sorted({number for line in lines for number in names.ids_of(line, wrong)})
        speed[item] = numbers[ICONS[int(found[1])]], row.get("EquipLevelMin", 0), ids
    text = table(
        __file__,
        {
            "speed": speed,
            "faster": [numbers[icon] for icon in ICONS],
            "syrup": SYRUP,
            "syrup_level": known[SYRUP]["EquipLevelMin"],
        },
    )
    return text, wrong


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/tables/boost.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    return finish({OUT: made}, args.rathena, args.check, f"{OUT.name}: {len(DRINKS)} potions")


if __name__ == "__main__":
    sys.exit(main())
