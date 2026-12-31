#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/unstorable.json: the items that no storage takes. The server says nothing
when it refuses one, so ro-agent waited twenty seconds for each on every trip.

  python tools/datagen/build_agent_unstorable.py --rathena upstream/rathena
  python tools/datagen/build_agent_unstorable.py --rathena upstream/rathena --check

Read at build time: "Trade: NoStorage" in db/re/item_db_*.yml of rAthena, then in item_db.yml of ro_server's import
folder. Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from agent_items import items
from agent_stamps import finish, watch
from agent_tables import TABLES, table

OUT = TABLES / "unstorable.json"


def build(rathena: Path) -> list[int]:
    return [number for number, row in items(rathena).items() if (row.get("Trade") or {}).get("NoStorage")]


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/tables/unstorable.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    ids = build(args.rathena)
    return finish({OUT: table(__file__, {"items": ids})}, args.rathena, args.check, f"{len(ids)} items")


if __name__ == "__main__":
    sys.exit(main())
