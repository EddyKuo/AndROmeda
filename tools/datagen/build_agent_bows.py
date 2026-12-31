#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/bow.json: how hard each bow hits, and which archers can hold it. ro-agent
puts one on when an archer holds none, and never sells a better one than it holds (docs/2-dev/26-agent/265 §5.16).

  python tools/datagen/build_agent_bows.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_bows.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_equip.yml and the job numbers of rAthena, then item_db.yml of ro_server's import folder.
Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Any

from agent_items import EQUIP, items
from agent_stamps import ROOT, finish, watch  # noqa: F401 (other generators take ROOT from here)
from agent_tables import TABLES, table
from build_agent_routes import Tables

OUT = TABLES / "bow.json"
# How far a character has come: archer, hunter, third job, fourth job. Those before the hunter hold only what an archer
# may.
LINE = (
    ["archer", "archer_high"],
    ["hunter", "sniper"],
    ["ranger", "ranger_t"],
    ["windhawk"],
)
FIRST, SECOND, THIRD, FOURTH = range(4)


def rank(row: dict[str, Any]) -> int | None:
    """The first of LINE that can hold it; None: none of them."""
    jobs, classes = row.get("Jobs") or {"All": True}, row.get("Classes") or {"All": True}
    allowed = {name for name, on in jobs.items() if on}
    if "All" in allowed:
        allowed |= {"Archer", "Hunter"} - {name for name, on in jobs.items() if not on}
    if not allowed & {"Archer", "Hunter"}:
        return None
    lowest = FIRST if "Archer" in allowed else SECOND
    if classes.get("All") or classes.get("Normal"):
        return lowest
    # Whatever names the reborn too, names the third jobs as well.
    return THIRD if any(name.startswith(("All_Third", "Third", "Upper", "All_Upper")) for name in classes) else FOURTH


def build(rathena: Path, tables: Path) -> tuple[dict[int, tuple[int, int, int]], dict[int, int], list[str]]:
    wrong: list[str] = []
    known = items(rathena, EQUIP)
    bows = {
        item: (row.get("Attack", 0), row.get("EquipLevelMin", 0), lowest)
        for item, row in sorted(known.items())
        if row.get("SubType") == "Bow" and (lowest := rank(row)) is not None
    }
    names = Tables(rathena, tables)
    archers = {number: at for at, jobs in enumerate(LINE) for number in names.ids_of(jobs, wrong)}
    return bows, dict(sorted(archers.items())), wrong


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds rules/tables/bow.json of ro_agent")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    bows, archers, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    done = f"{OUT.name}: {len(bows)} bows, {len(archers)} jobs"
    return finish({OUT: table(__file__, {"archers": archers, "bows": bows})}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
