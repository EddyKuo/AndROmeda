#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/plant.json: what drops from the herbs, mushrooms and stones that lose one
HP a blow. A plan that wants a herb strikes the plants that have it (docs/2-dev/26-agent/265 §5.3).

  python tools/datagen/build_agent_plants.py --rathena upstream/rathena
  python tools/datagen/build_agent_plants.py --rathena upstream/rathena --check

Read at build time: mob_db.yml and item_db_*.yml of rAthena, item_db.yml of ro_server. Which monsters they are stands
in ro_agent/src/ro_agent/rules/one_a_blow.py. Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from agent_items import items, numbers
from agent_stamps import ROOT, finish, watch
from agent_tables import TABLES, table
from rank_hunting_spots import body

sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from ro_agent.rules.one_a_blow import ONE_A_BLOW

OUT = TABLES / "plant.json"


def build(rathena: Path) -> dict[int, list[int]]:
    """Monster to what it drops, the most frequent first."""
    ids = numbers(items(rathena))
    found = {}
    for mob in body(rathena / "db/re/mob_db.yml"):
        if mob["Id"] in ONE_A_BLOW:
            drops = sorted(mob.get("Drops") or (), key=lambda drop: -drop["Rate"])
            found[mob["Id"]] = list(dict.fromkeys(ids[drop["Item"]] for drop in drops if drop["Item"] in ids))
    return {number: drops for number, drops in sorted(found.items()) if drops}


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/tables/plant.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    plants = build(args.rathena)
    text = table(__file__, {"drops": plants})
    return finish({OUT: text}, args.rathena, args.check, f"{OUT.name}: {len(plants)} kinds")


if __name__ == "__main__":
    sys.exit(main())
