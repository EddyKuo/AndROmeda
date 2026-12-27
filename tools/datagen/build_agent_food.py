#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/food_table.py: what monsters drop that gives back HP or SP when it is used, and
does nothing else. ro-agent eats it where it finds it (docs/2-dev/26-agent/265 §5.24).

  python tools/datagen/build_agent_food.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_food.py --rathena upstream/rathena --tables dist/data/tables --check
  python tools/datagen/build_agent_food.py --rathena upstream/rathena --tables dist/data/tables --left-out

Read at build time: item_db_*.yml and mob_db.yml of rAthena, item_db.yml of ro_server (which uses rAthena's scripts and
its formula for the rest), the names of agent_catalog.tsv. Only numbers are taken over.

Left out, and so kept as before: what heals by percent (Yggdrasil berries and seeds, the dishes, festival cakes), what
has a delay of its own, freezes, stuns, warps or puts any state on who eats it.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path
from typing import Any

from build_agent_bows import ROOT
from build_agent_worth import IMPORT, read_items
from rank_hunting_spots import body

OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "food_table.py"
AMOUNT = r"(?:rand\((\d+),(\d+)\)|(\d+))"
HEAL = re.compile(rf"itemheal {AMOUNT},{AMOUNT};")
# To be rid of a bad state is no reason to keep it.
CURE = re.compile(r"sc_end SC_(?:POISON|SILENCE|BLIND|CONFUSION|CURSE|Hallucination);", re.IGNORECASE)
HEALS = re.compile(r"\b(?:itemheal|percentheal)\b")
WHY = (
    ("sc_start", "有狀態效果"),
    ("itemskill", "會放技能"),
    ("warp", "會傳送"),
    ("percentheal", "照百分比補"),
)


def healed(script: str) -> tuple[float, float] | None:
    """HP and SP on the average. None: it does something else as well."""
    plain = re.sub(r"/\*.*?\*/|//[^\n]*", "", script, flags=re.DOTALL)
    found = HEAL.search(plain)
    if found is None or CURE.sub("", HEAL.sub("", plain, count=1)).strip():
        return None
    low_hp, high_hp, hp, low_sp, high_sp, sp = found.groups()
    return (
        float(hp) if hp else (int(low_hp) + int(high_hp)) / 2,
        float(sp) if sp else (int(low_sp) + int(high_sp)) / 2,
    )


def build(rathena: Path, tables: Path) -> tuple[str, list[str]]:
    items, rows = read_items(rathena), dict[int, dict[str, Any]]()
    for file in [*(rathena / f"db/re/item_db_{kind}.yml" for kind in ("usable", "etc")), IMPORT]:
        for row in body(file) if file.is_file() else ():
            rows[row["Id"]] = rows.get(row["Id"], {}) | row
    dropped = {
        items.ids[drop["Item"]]
        for mob in body(rathena / "db/re/mob_db.yml")
        for drop in mob.get("Drops") or ()
        if drop["Item"] in items.ids
    }
    names = {}
    for line in (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines():
        cells = line.split("\t")
        if cells[0] == "item":
            names[int(cells[1])] = cells[3] or cells[2]
    out, left_out = [], []
    for number in sorted(dropped & rows.keys()):
        row = rows[number]
        script = row.get("Script") or ""
        if not HEALS.search(script):
            continue
        heals, name = healed(script), names.get(number, row["AegisName"])
        if heals is None or "Delay" in row:
            other = next((text for word, text in WHY if word in script), "還有別的作用")
            why = "有自己的延遲" if "Delay" in row else other
            left_out.append(f"{number}\t{name}\t{why}\t{items.pays[number]}")
            continue
        hp, sp = (f"{value:g}" for value in heals)
        weight, level = row.get("Weight", 0), row.get("EquipLevelMin", 0)
        out.append(f'    {number}: Food("{name}", {hp}, {sp}, {weight}, {items.pays[number]}, {level}),\n')
    return (
        '"""Made by tools/datagen/build_agent_food.py from the item and monster databases. '
        'Not to be changed by hand."""\n'
        "\nfrom __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Food(NamedTuple):\n    name: str\n    # On the average, without VIT, INT and skills.\n"
        "    hp: float\n    sp: float\n    # In tenths of what the client shows.\n    weight: int\n"
        "    # What a shop pays for it.\n    pays: int\n    level: int\n\n\n"
        "# What monsters drop that heals and does nothing else.\n"
        f"FOODS: Mapping[int, Food] = {{\n{''.join(out)}}}\n"
    ), left_out


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only say whether the file is up to date")
    parser.add_argument("--left-out", action="store_true", help="only list what heals and is not in the table, and why")
    args = parser.parse_args()
    text, left_out = build(args.rathena, args.tables)
    if args.left_out:
        print("\n".join(left_out))
        return 0
    if args.check:
        same = OUT.is_file() and OUT.read_text(encoding="utf-8") == text
        print("up to date" if same else f"{OUT} is not up to date")
        return 0 if same else 1
    OUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"{OUT}: {text.count(': Food(')} things to eat, {len(left_out)} left out")
    return 0


if __name__ == "__main__":
    sys.exit(main())
