#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/arrow_table.py: what Arrow Crafting makes of which loot, what each arrow is
worth, and the best arrow of each hunting map. ro-agent decides by it which loot becomes arrows
(docs/2-dev/26-agent/265 §5.26).

  python tools/datagen/build_agent_arrows.py --rathena upstream/rathena
  python tools/datagen/build_agent_arrows.py --rathena upstream/rathena --check

Read at build time: create_arrow_db.yml and db/re/item_db_*.yml of rAthena, item_db.yml of ro_server's import folder,
which replaces what it names, and ro_agent/presets/maps.json. Only numbers are taken over. Left out: sources that are
gear or cards, and arrows that do more than hit with an element (poison, sleep and the like), for nothing here can tell
what those are worth.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import textwrap
from pathlib import Path

import yaml
from build_agent_quivers import IMPORT, ITEM_FILES, items
from build_agent_routes import ARROWS, PRESETS

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "arrow_table.py"
PLAIN = 1750
# An element, and for the holy ones a little more against demons.
ELEMENT = re.compile(r"\s*(?:bonus\s+bAtkEle\s*,\s*Ele_(\w+)\s*;)?\s*(?:bonus2\s+bAddRace\s*,[^;]*;)?\s*")


def build(rathena: Path) -> str:
    known: dict[int, dict[str, str]] = {}
    for path in (*(rathena / "db" / "re" / name for name in ITEM_FILES), IMPORT):
        for item, row in items(path).items():
            known[item] = known.get(item, {}) | row
    ids = {row["AegisName"].lower(): item for item, row in known.items() if "AegisName" in row}
    recipes = yaml.safe_load((rathena / "db" / "create_arrow_db.yml").read_text(encoding="utf-8"))["Body"]
    sold = {PLAIN, *ARROWS}

    arrows: dict[int, tuple[str, int, int]] = {}
    for item in sorted({ids[made["Item"].lower()] for row in recipes for made in row["Make"]} | sold):
        row = known[item]
        script = ELEMENT.fullmatch(re.sub(r"/\*.*?\*/|//[^\n]*", "", row.get("Script", ""), flags=re.DOTALL))
        if script is not None and row.get("SubType") == "Arrow":
            price = int(row.get("Buy", 0)) if item in sold else 0
            arrows[item] = script[1] or "Neutral", int(row.get("Attack", 0)), price
    crafts = {}
    for row in recipes:
        source = ids[row["Source"].lower()]
        made = [(ids[each["Item"].lower()], each["Amount"]) for each in row["Make"]]
        made = [(item, amount) for item, amount in made if item in arrows]
        if made and known[source].get("Type", "Etc") == "Etc":
            crafts[source] = tuple(made)
    better = {
        item: tuple(sorted(found, key=lambda other: -arrows[other][1]))
        for item, (element, attack, price) in arrows.items()
        if price
        and (
            found := [
                other for other, (ele, hits, cost) in arrows.items() if ele == element and hits > attack and not cost
            ]
        )
    }
    maps = json.loads((PRESETS / "maps.json").read_text(encoding="utf-8"))["maps"]
    return render(arrows, crafts, better, {row["map"]: row["arrows"][0] for row in maps if row.get("arrows")})


def render(
    arrows: dict[int, tuple[str, int, int]],
    crafts: dict[int, tuple[tuple[int, int], ...]],
    better: dict[int, tuple[int, ...]],
    best: dict[str, int],
) -> str:
    kinds = "".join(f'    {i}: Arrow("{ele}", {hits}, {price}),\n' for i, (ele, hits, price) in sorted(arrows.items()))
    makes = "".join(f"    {source}: {made},\n" for source, made in sorted(crafts.items()))
    above = "".join(f"    {item}: {found},\n" for item, found in sorted(better.items()))
    on = {
        arrow: " ".join(sorted(place for place, of in best.items() if of == arrow))
        for arrow in sorted({*best.values()})
    }
    places = "".join(f'    {arrow}: """\n{textwrap.fill(names, 120)}\n""",\n' for arrow, names in on.items())
    return (
        '"""Made by tools/datagen/build_agent_arrows.py from the recipes, the item database and presets/maps.json. Not '
        'to be\nchanged by hand."""\n\n'
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Arrow(NamedTuple):\n    element: str\n    attack: int\n"
        "    # What a shop asks for one. 0: none has it.\n    price: int\n\n\n"
        f"ARROWS: Mapping[int, Arrow] = {{\n{kinds}}}\n"
        "# Of one piece of the loot: which arrows, and how many of each.\n"
        f"CRAFTS: Mapping[int, tuple[tuple[int, int], ...]] = {{\n{makes}}}\n"
        "# To an arrow of the shops those of the same element that hit harder and that no shop has.\n"
        f"BETTER: Mapping[int, tuple[int, ...]] = {{\n{above}}}\n"
        "# To a hunting map the arrow of the shops that kills fastest what lives there.\n"
        f"_ON = {{\n{places}}}\n"
        "BEST: Mapping[str, int] = {place: arrow for arrow, on in _ON.items() for place in on.split()}\n"
    )


def main() -> int:
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/arrow_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = build(args.rathena)
    if args.check:
        same = args.out.is_file() and args.out.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {args.out}")
        return 0 if same else 1
    args.out.write_text(made, encoding="utf-8", newline="\n")
    print(f"{args.out}: {made.count('Arrow(')} arrows")
    return 0


if __name__ == "__main__":
    sys.exit(main())
