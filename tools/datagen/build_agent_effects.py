#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/effect_table.py: which statuses an item gives, and what it heals. ro-agent needs
it for ``auto_use`` (docs/2-dev/26-agent/265 §5.25): "the effect of this potion is missing", and which of a group of
food is for HP and which for SP.

  python tools/datagen/build_agent_effects.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_effects.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_usable.yml, skill_db.yml, status.yml and the numbers of the statuses. Only numbers are taken
over.
"""

from __future__ import annotations

import argparse
import re
import sys
import textwrap
from pathlib import Path
from typing import Any

from build_agent_bows import ROOT
from rank_hunting_spots import body

OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "effect_table.py"
# While a better one of these is on, a lesser potion does nothing (status.cpp): each with those that go before it.
SPEED = ("EFST_ATTHASTE_POTION1", "EFST_ATTHASTE_POTION2", "EFST_ATTHASTE_POTION3", "EFST_ATTHASTE_INFINITY")


def effects(row: dict[str, Any], icons: dict[str, str], gives: dict[str, str]) -> list[str]:
    """The icons of what it puts on whoever takes it. Not of what does harm."""
    script = str(row.get("Script") or "")
    states = [name.casefold() for name in re.findall(r"\bsc_start2?\s*\(?\s*SC_(\w+)", script)]
    states += [gives[name] for name in re.findall(r'\bitemskill\s*\(?\s*"?(\w+)', script) if name in gives]
    found = dict.fromkeys(icons[state] for state in states if state in icons)
    for icon in list(found):
        if icon in SPEED:
            found |= dict.fromkeys(SPEED[SPEED.index(icon) :])
    return list(found)


def heals(row: dict[str, Any]) -> tuple[float, float]:
    """HP and SP on the average, without VIT, INT and skills."""
    number = r"(?:rand\((\d+),(\d+)\)|(\d+))"
    script = re.sub(r"\s", "", str(row.get("Script") or ""))
    found = re.fullmatch(rf"itemheal{number},{number};?", script)
    if found is None:
        return 0, 0
    low, high, plain, sp_low, sp_high, sp_plain = (int(part) if part else 0 for part in found.groups())
    return plain or (low + high) / 2, sp_plain or (sp_low + sp_high) / 2


def build(rathena: Path, tables: Path) -> str:
    numbers: dict[str, int] = {}
    known = set[int]()
    for line in (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines():
        cells = line.split("\t")
        if cells[0] == "status":
            numbers[cells[2]] = int(cells[1])
        elif cells[0] == "item":
            known.add(int(cells[1]))
    states = body(rathena / "db/re/status.yml")
    icons = {
        row["Status"].casefold(): row["Icon"]
        for row in states
        if row.get("Icon") in numbers and not (row.get("Flags") or {}).get("Debuff")
    }
    gives = {
        row["Name"]: row["Status"].casefold()
        for row in body(rathena / "db/re/skill_db.yml")
        if "Status" in row and row.get("TargetType") in ("Self", "Support")
    }
    rows, food = [], []
    for row in body(rathena / "db/re/item_db_usable.yml"):
        if row["Id"] not in known:
            continue
        if found := effects(row, icons, gives):
            rows.append(f"{row['Id']}:{','.join(str(numbers[icon]) for icon in found)}")
        hp, sp = heals(row)
        if hp or sp:
            food.append(f"{row['Id']}:{hp:g},{sp:g}")
    return (
        '"""Made by tools/datagen/build_agent_effects.py from the item database. Not to be changed by hand."""\n\n'
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\n\n\n"
        "def _rows(text: str) -> dict[int, list[str]]:\n"
        '    return {int(id_): rest.split(",") for id_, _, rest in (row.partition(":") for row in text.split())}\n\n\n'
        "# Item to the statuses it puts on whoever takes it, or that go before what it would put on.\n"
        "GIVES: Mapping[int, tuple[int, ...]] = {\n    item: tuple(map(int, found))\n    for item, found in _rows(\n"
        f'        """\n{_fill(rows)}\n        """\n    ).items()\n}}\n'
        "# Item to the HP and the SP it heals on the average, without VIT, INT and skills.\n"
        "HEALS: Mapping[int, tuple[float, float]] = {\n    item: (float(hp), float(sp))\n    for item, (hp, sp) in _rows(\n"
        f'        """\n{_fill(food)}\n        """\n    ).items()\n}}\n'
    )


def _fill(rows: list[str]) -> str:
    return textwrap.fill(" ".join(rows), 112, initial_indent=" " * 8, subsequent_indent=" " * 8)


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/effect_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = build(args.rathena, args.tables)
    if args.check:
        same = OUT.is_file() and OUT.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {OUT}")
        return 0 if same else 1
    OUT.write_text(made, encoding="utf-8", newline="\n")
    print(f"{OUT.name}: written")
    return 0


if __name__ == "__main__":
    sys.exit(main())
