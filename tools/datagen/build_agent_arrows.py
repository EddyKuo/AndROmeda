#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/arrow_table.py: what Arrow Crafting makes of which loot, what each arrow is
worth, the best arrow of each hunting map, and which arrows belong to which bow. ro-agent decides by it which loot
becomes arrows (docs/2-dev/26-agent/265 §5.27) and which arrows it fetches from far away (§5.33).

  python tools/datagen/build_agent_arrows.py --rathena upstream/rathena
  python tools/datagen/build_agent_arrows.py --rathena upstream/rathena --check

Read at build time: create_arrow_db.yml, db/re/item_db_*.yml, item_combos.yml, attr_fix.yml, mob_db.yml and
npc/re/merchants/quivers.txt of rAthena, item_db.yml of ro_server's import folder, which replaces what it names, and
ro_agent/presets/maps.json. Only numbers are taken over. Left out: sources that are gear or cards, and arrows that do
more than hit with an element (poison, sleep and the like), for nothing here can tell what those are worth.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import textwrap
from pathlib import Path
from typing import Any

import yaml
from agent_items import asks, items, numbers
from agent_stamps import finish, watch
from build_agent_routes import ARROWS, PRESETS
from rank_hunting_spots import World, body, is_boss, is_plant

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "arrow_table.py"
PLAIN = 1750
# The one dealer of the arrows that belong to a bow, his shop, and the entry of his menu that opens it.
DEALER, DEALERS_SHOP, DEALERS_ENTRY = "npc/re/merchants/quivers.txt", "Catch_Arrows", 2
# With this much more from the element of the weapon the pair is no better: what comes from the status points has no
# element, but takes part in what the pair adds, and is half of the blow or more.
TOO_MUCH = 200
HARDER = re.compile(r"bonus\s+bLongAtkRate\s*,\s*(\d+)\s*;")
# An element, and for the holy ones a little more against demons.
ELEMENT = re.compile(r"\s*(?:bonus\s+bAtkEle\s*,\s*Ele_(\w+)\s*;)?\s*(?:bonus2\s+bAddRace\s*,[^;]*;)?\s*")


def build(rathena: Path) -> str:
    known = items(rathena)
    ids = {name.lower(): item for name, item in numbers(known).items()}
    recipes = yaml.safe_load((rathena / "db" / "create_arrow_db.yml").read_text(encoding="utf-8"))["Body"]
    sold = {PLAIN, *ARROWS}

    arrows: dict[int, tuple[str, int, int]] = {}
    for item in sorted({ids[made["Item"].lower()] for row in recipes for made in row["Make"]} | sold):
        row = known[item]
        script = ELEMENT.fullmatch(re.sub(r"/\*.*?\*/|//[^\n]*", "", row.get("Script", ""), flags=re.DOTALL))
        if script is not None and row.get("SubType") == "Arrow":
            arrows[item] = script[1] or "Neutral", row.get("Attack", 0), asks(row) if item in sold else 0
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
    best = {row["map"]: row["arrows"][0] for row in maps if row.get("arrows")}
    ghosts = bare_fails(World(rathena), {place: ARROWS[arrow] for place, arrow in best.items()})
    return render(arrows, crafts, better, best, ghosts, *pairs(rathena, ids, known))


def pairs(
    rathena: Path, ids: dict[str, int], known: dict[int, dict[str, Any]]
) -> tuple[dict[int, tuple[int, int]], dict[int, tuple[str, int, int]]]:
    """To a bow the arrow that hits harder with it and by how many per cent; where that is sold, the price, the weight.
    Only arrows that no shop near by has: those of the others are bought anyway where they are the best."""
    script = (rathena / DEALER).read_text(encoding="utf-8")
    shop = re.search(rf"\tmarketshop\t{DEALERS_SHOP}\t[^,\n]*,(.*)", script)
    who = re.search(r"^(\w+),(\d+),(\d+),\d+\tscript\t", script, flags=re.MULTILINE)
    assert shop is not None and who is not None, f"{DEALER} is written in another way by now"
    place = f"{who[1]} {who[2]} {who[3]} {DEALERS_ENTRY}"
    prices = {int(item): int(price) for item, price, _ in (row.split(":") for row in shop[1].split(","))}
    found: dict[int, tuple[int, int]] = {}
    for row in body(rathena / "db/re/item_combos.yml"):
        harder = HARDER.fullmatch(row["Script"].strip())
        for combo in row["Combos"]:
            two = [ids[name.lower()] for name in combo["Combo"]] if len(combo["Combo"]) == 2 else []
            for arrow, bow in (two, two[::-1]) if harder is not None and two else ():
                if arrow in prices:
                    found[bow] = arrow, int(harder[1])
    sold = sorted({arrow for arrow, _ in found.values()})
    return found, {arrow: (place, prices[arrow], known[arrow].get("Weight", 0)) for arrow in sold}


def bare_fails(world: World, maps: dict[str, str]) -> list[str]:
    """The hunting maps where the weapon does more than ``TOO_MUCH`` per cent with the best arrow of what it does with
    one that has no element: ghosts, mostly."""

    def time(element: str, place: str, hunt: list[int]) -> float:
        there = world.spawns[place]
        return sum(
            there[mob][0] * world.mobs[mob]["Hp"] / max(0.01, world.element(element, world.mobs[mob])) for mob in hunt
        )

    found = []
    for place, best in maps.items():
        there = world.spawns.get(place, {})
        hunt = [mob for mob in there if not is_boss(world.mobs[mob]) and not is_plant(world.mobs[mob])]
        if hunt and 100 * time("Neutral", place, hunt) > TOO_MUCH * time(best, place, hunt):
            found.append(place)
    return sorted(found)


def render(
    arrows: dict[int, tuple[str, int, int]],
    crafts: dict[int, tuple[tuple[int, int], ...]],
    better: dict[int, tuple[int, ...]],
    best: dict[str, int],
    ghosts: list[str],
    pair: dict[int, tuple[int, int]],
    far: dict[int, tuple[str, int, int]],
) -> str:
    kinds = "".join(f'    {i}: Arrow("{ele}", {hits}, {price}),\n' for i, (ele, hits, price) in sorted(arrows.items()))
    makes = "".join(f"    {source}: {made},\n" for source, made in sorted(crafts.items()))
    above = "".join(f"    {item}: {found},\n" for item, found in sorted(better.items()))
    on = {
        arrow: " ".join(sorted(place for place, of in best.items() if of == arrow))
        for arrow in sorted({*best.values()})
    }
    places = "".join(f'    {arrow}: """\n{textwrap.fill(names, 120)}\n""",\n' for arrow, names in on.items())
    twos = "".join(f"    {bow}: {found},\n" for bow, found in sorted(pair.items()))
    dealers = "".join(f'    {arrow}: ("{place}", {price}, {each}),\n' for arrow, (place, price, each) in far.items())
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
        "# Where one without an element is not worth shooting, whatever else speaks for it.\n"
        f'GHOSTS = frozenset(\n    """\n{textwrap.fill(" ".join(ghosts), 120)}\n""".split()\n)\n'
        "# To a bow the arrow that belongs to it, and by how many per cent the two hit harder from afar.\n"
        f"PAIRS: Mapping[int, tuple[int, int]] = {{\n{twos}}}\n"
        "# Of those arrows: who alone has them, as in the settings (map, cell, entry of his menu), the price of one,\n"
        "# and its weight in tenths.\n"
        f"FAR: Mapping[int, tuple[str, int, int]] = {{\n{dealers}}}\n"
    )


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds ro_agent/src/ro_agent/rules/arrow_table.py")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = build(args.rathena)
    return finish({OUT: made}, args.rathena, args.check, f"{OUT.name}: {made.count('Arrow(')} arrows")


if __name__ == "__main__":
    sys.exit(main())
