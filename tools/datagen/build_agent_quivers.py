#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/quiver.json: which item holds which ammunition, and how much of it.
ro-agent opens a quiver when its arrows run low, and counts what is in it (docs/2-dev/26-agent/265 §5.15).

  python tools/datagen/build_agent_quivers.py --rathena upstream/rathena
  python tools/datagen/build_agent_quivers.py --rathena upstream/rathena --check

Read at build time: db/re/item_db_*.yml of rAthena, then item_db.yml of ro_server's import folder, which replaces what
it names. A quiver is a usable item whose whole script gives one kind of ammunition. Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

from agent_items import items, numbers
from agent_stamps import finish, watch
from agent_tables import TABLES, table

OUT = TABLES / "quiver.json"
GIVES = re.compile(r'\s*getitem\s*\(?\s*("?)(\w+)\1\s*,\s*(\d+)\s*\)?\s*;\s*')
# Those that a character uses by itself. The others ask something first, or are used on something.
USABLE = {"Usable", "Healing", "DelayConsume"}


def build(rathena: Path) -> dict[int, tuple[int, int, int, int]]:
    """Quiver to (ammunition, how much, weight of the quiver, weight of one piece), weights in tenths."""
    known = items(rathena)
    names = {name.lower(): item for name, item in numbers(known).items()}
    found = {}
    for item, row in known.items():
        script = re.sub(r"/\*.*?\*/|//[^\n]*", "", row.get("Script", ""), flags=re.DOTALL)
        if row.get("Type") not in USABLE or not (gives := GIVES.fullmatch(script)):
            continue
        inside = int(gives[2]) if gives[2].isdigit() else names.get(gives[2].lower())
        if inside is None or known.get(inside, {}).get("Type") != "Ammo":
            continue
        weight, each = (known[i].get("Weight", 0) for i in (item, inside))
        found[item] = inside, int(gives[3]), weight, each
    return found


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/tables/quiver.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    quivers = build(args.rathena)
    text = table(__file__, {"quivers": quivers})
    return finish({OUT: text}, args.rathena, args.check, f"{OUT.name}: {len(quivers)} quivers")


if __name__ == "__main__":
    sys.exit(main())
