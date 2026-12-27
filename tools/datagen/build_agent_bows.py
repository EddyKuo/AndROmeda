#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/bow_table.py: how hard each bow hits, and which archers can hold it. ro-agent puts
one on when an archer holds none, and never sells a better one than it holds (docs/2-dev/26-agent/265 §5.16).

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

import yaml
from build_agent_routes import Tables
from rank_hunting_spots import body

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "bow_table.py"
IMPORT = ROOT / "ro_server" / "data" / "import" / "db" / "item_db.yml"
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
    known: dict[int, dict[str, Any]] = {row["Id"]: row for row in body(rathena / "db/re/item_db_equip.yml")}
    if IMPORT.is_file():
        for row in (yaml.safe_load(IMPORT.read_text(encoding="utf-8")) or {}).get("Body") or ():
            known[row["Id"]] = known.get(row["Id"], {}) | row
    bows = {
        item: (row.get("Attack", 0), row.get("EquipLevelMin", 0), lowest)
        for item, row in sorted(known.items())
        if row.get("SubType") == "Bow" and (lowest := rank(row)) is not None
    }
    names = Tables(rathena, tables)
    archers = {number: at for at, jobs in enumerate(LINE) for number in names.ids_of(jobs, wrong)}
    return bows, dict(sorted(archers.items())), wrong


def render(bows: dict[int, tuple[int, int, int]], archers: dict[int, int]) -> str:
    rows = "".join(f"    {item}: Bow({attack}, {level}, {lowest}),\n" for item, (attack, level, lowest) in bows.items())
    jobs = "".join(f"    {job}: {at},\n" for job, at in archers.items())
    return (
        '"""Made by tools/datagen/build_agent_bows.py from the item database. Not to be changed by hand."""\n\n'
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Bow(NamedTuple):\n"
        "    attack: int\n    # Base level.\n    level: int\n    # The lowest number in ARCHERS that can hold it.\n"
        "    rank: int\n\n\n"
        "# Job id to how far it has come: 0 archer, 1 hunter, 2 third job, 3 fourth job.\n"
        f"ARCHERS: Mapping[int, int] = {{\n{jobs}}}\n\n"
        f"BOWS: Mapping[int, Bow] = {{\n{rows}}}\n"
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/bow_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    bows, archers, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    made = render(bows, archers)
    if args.check:
        same = args.out.is_file() and args.out.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {args.out}")
        return 0 if same else 1
    args.out.write_text(made, encoding="utf-8", newline="\n")
    print(f"{args.out}: {len(bows)} bows, {len(archers)} jobs")
    return 0


if __name__ == "__main__":
    sys.exit(main())
