#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/quiver_table.py: which item holds which ammunition, and how much of it. ro-agent
opens a quiver when its arrows run low, and counts what is in it (docs/2-dev/26-agent/265 §5.13).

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

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "quiver_table.py"
IMPORT = ROOT / "ro_server" / "data" / "import" / "db" / "item_db.yml"
ITEM_FILES = ("item_db_usable.yml", "item_db_equip.yml", "item_db_etc.yml")
GIVES = re.compile(r'\s*getitem\s*\(?\s*("?)(\w+)\1\s*,\s*(\d+)\s*\)?\s*;\s*')
# Those that a character uses by itself. The others ask something first, or are used on something.
USABLE = {"Usable", "Healing", "DelayConsume"}


def items(path: Path) -> dict[int, dict[str, str]]:
    """Id to the fields that matter. A line reader: the files are large and their style is always the same."""
    found: dict[int, dict[str, str]] = {}
    row: dict[str, str] = {}
    block = ""
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if m := re.match(r"\s+- Id:\s*(\d+)", line):
            row, block = found.setdefault(int(m[1]), {}), ""
        elif m := re.match(r"    (\w+):\s*(.*)$", line):
            block = m[1] if m[2].strip() in ("|", "|-", ">") else ""
            row[m[1]] = "" if block else m[2].strip()
        elif block and line.startswith("      "):
            row[block] += line.strip() + "\n"
    return found


def build(rathena: Path) -> list[tuple[int, int, int, int, int]]:
    """(quiver, ammunition, how much, weight of the quiver, weight of one piece), weights in tenths."""
    known: dict[int, dict[str, str]] = {}
    for path in (*(rathena / "db" / "re" / name for name in ITEM_FILES), IMPORT):
        if path.is_file():
            for item, row in items(path).items():
                known[item] = known.get(item, {}) | row
    names = {row["AegisName"].lower(): item for item, row in known.items() if "AegisName" in row}
    rows = []
    for item, row in sorted(known.items()):
        script = re.sub(r"/\*.*?\*/|//[^\n]*", "", row.get("Script", ""), flags=re.DOTALL)
        if row.get("Type") not in USABLE or not (gives := GIVES.fullmatch(script)):
            continue
        inside = int(gives[2]) if gives[2].isdigit() else names.get(gives[2].lower())
        if inside is None or known.get(inside, {}).get("Type") != "Ammo":
            continue
        weights = (int(known[i].get("Weight", 0)) for i in (item, inside))
        rows.append((item, inside, int(gives[3]), *weights))
    return rows


def render(rows: list[tuple[int, int, int, int, int]]) -> str:
    lines = "".join(f"    {item}: Quiver({', '.join(map(str, about))}),\n" for item, *about in rows)
    return (
        '"""Made by tools/datagen/build_agent_quivers.py from the item database. Not to be changed by hand."""\n\n'
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Quiver(NamedTuple):\n"
        "    ammo: int\n    amount: int\n"
        "    # In tenths, as in the bag: of the quiver, and of one piece of what is in it.\n"
        "    weight: int\n    each: int\n\n\n"
        f"QUIVERS: Mapping[int, Quiver] = {{\n{lines}}}\n"
        "AMMUNITION = frozenset(quiver.ammo for quiver in QUIVERS.values())\n"
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/quiver_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    rows = build(args.rathena)
    made = render(rows)
    if args.check:
        same = args.out.is_file() and args.out.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {args.out}")
        return 0 if same else 1
    args.out.write_text(made, encoding="utf-8", newline="\n")
    print(f"{args.out}: {len(rows)} quivers")
    return 0


if __name__ == "__main__":
    sys.exit(main())
