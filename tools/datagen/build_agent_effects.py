#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/effect.json: which statuses an item gives, and what it heals. ro-agent
needs it for ``auto_use`` (docs/2-dev/26-agent/265 §5.26): "the effect of this potion is missing", and which of a group
of food is for HP and which for SP.

  python tools/datagen/build_agent_effects.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_effects.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_usable.yml, skill_db.yml, status.yml and the numbers of the statuses of rAthena, and
item_db.yml of ro_server's import folder (agent_items.py). Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path
from typing import Any

from agent_items import USABLE, items
from agent_stamps import finish, watch
from agent_tables import TABLES, table
from rank_hunting_spots import body

OUT = TABLES / "effect.json"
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
        return 0.0, 0.0
    low, high, plain, sp_low, sp_high, sp_plain = (int(part) if part else 0 for part in found.groups())
    return float(plain or (low + high) / 2), float(sp_plain or (sp_low + sp_high) / 2)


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
    skills = {
        row["Name"]: row["Status"].casefold()
        for row in body(rathena / "db/re/skill_db.yml")
        if "Status" in row and row.get("TargetType") in ("Self", "Support")
    }
    gives: dict[int, list[int]] = {}
    food: dict[int, tuple[float, float]] = {}
    for number, row in items(rathena, USABLE).items():
        if number not in known:
            continue
        if found := effects(row, icons, skills):
            gives[number] = [numbers[icon] for icon in found]
        if any(healed := heals(row)):
            food[number] = healed
    return table(__file__, {"gives": gives, "heals": food})


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/tables/effect.json")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = build(args.rathena, args.tables)
    return finish({OUT: made}, args.rathena, args.check, f"{OUT.name}: written")


if __name__ == "__main__":
    sys.exit(main())
