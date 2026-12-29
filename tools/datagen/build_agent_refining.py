#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/refining_table.py: what each step of refining costs, how likely it is to go
well, what is lost when it does not and what it adds; who refines in which town, and where the ore for it is sold and
exchanged. ro-agent refines its own weapon and armour by it (docs/2-dev/26-agent/265 §5.28).

  python tools/datagen/build_agent_refining.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_refining.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time, and only numbers, cells and item ids are taken over:

* db/re/refine.yml of rAthena, which ro_server reads as well (RefineDb.cs).
* item_db_equip.yml and ro_server's own item_db.yml: what cannot be refined, and the armour of the second level.
* the NPC files that ro_server loads: a script that calls refineui() is a refiner; one that opens a market_refine_*
  shop from its menu is a dealer in ore. npcshopupdate gives the prices. With feature.refineui on (rAthena's default,
  and ro_server's) the refiners for +11 and above are taken away when the server starts, and the others do it all.
* npc/re/merchants/barters/refine.yml: what these dealers exchange, and for what.
"""

from __future__ import annotations

import argparse
import re
import sys
from collections.abc import Iterable
from pathlib import Path
from typing import Any, NamedTuple

import build_map_npcs as npcs
from agent_items import EQUIP, ETC, IMPORT, items, numbers
from agent_stamps import finish, watch
from build_agent_bows import ROOT
from build_agent_gear import BITS
from build_agent_towns import collect, prices, town_names, towns_of
from rank_hunting_spots import body as rows_of

OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "refining_table.py"
GROUPS = {"Weapon": "WEAPONS", "Armor": "ARMOUR"}
REFINER = re.compile(r"\brefineui\s*\(\s*\)")
MARKET, BARTER = "market_refine_", "barter_refine_"
OPENS = re.compile(rf'\bcallshop\s*\(?\s*"({MARKET}|{BARTER}\d+)"')
TOLD = re.compile(r'\bnpcshopupdate\s+"(\w+)"\s*,\s*(\d+)\s*,\s*(\d+)\s*,')
# The branch of a script for a server that has the window.
WITH_WINDOW = re.compile(
    r'if\s*\(\s*getbattleflag\(\s*"feature\.refineui"\s*\)\s*\)\s*\{(.*?)\}\s*(?:else|end)',
    re.DOTALL,
)


class Dealer(NamedTuple):
    place: str
    # Which entry of the menu opens the shop, and which the exchange named so.
    shop: int
    goods: dict[int, int]
    exchanges: dict[str, int]


def steps(
    rathena: Path, ids: dict[str, int]
) -> dict[str, dict[int, list[tuple[Any, ...]]]]:
    """Group, level of the item, and one row for each step from +0 to +1 on."""
    found: dict[str, dict[int, list[tuple[Any, ...]]]] = {}
    for group in rows_of(rathena / "db/re/refine.yml"):
        if group["Group"] not in GROUPS:
            continue
        for about in group["Levels"]:
            rows = []
            for at, step in enumerate(
                sorted(about["RefineLevels"], key=lambda r: r["Level"]), 1
            ):
                if step["Level"] != at:
                    raise SystemExit(
                        f"refine.yml: {group['Group']} {about['Level']} has no step to +{at}"
                    )
                ways = tuple(
                    (
                        ids[way["Material"]],
                        way.get("Rate", 0),
                        way.get("Price", 0),
                        way.get("BreakingRate", 0),
                        way.get("DowngradeAmount", 0),
                    )
                    for way in step["Chances"]
                )
                amount = step.get("BlacksmithBlessingAmount", 0)
                rows.append(
                    (step.get("Bonus", 0), step.get("RandomBonus", 0), amount, ways)
                )
            found.setdefault(group["Group"], {})[about["Level"]] = rows
    return found


def gear(known: dict[int, dict[str, Any]]) -> tuple[list[int], list[int]]:
    """(what cannot be refined, the armour of the second level that can), of all that gear_table may hold."""
    fixed, second = [], []
    for item, row in known.items():
        places = {name for name, on in (row.get("Locations") or {}).items() if on}
        if (
            row.get("Type") not in ("Weapon", "Armor")
            or not places
            or places - BITS.keys()
        ):
            continue
        if not row.get("Refineable"):
            fixed.append(item)
        elif row["Type"] == "Armor" and row.get("ArmorLevel", 1) == 2:
            second.append(item)
    return fixed, second


def stands(
    files: Iterable[str],
) -> tuple[list[tuple], list[tuple[tuple, dict[str, int]]], dict[str, dict[int, int]]]:
    """(cells of the refiners; cells of the dealers with their menus; the goods of each shop)."""
    refiners, dealers = [], []
    bodies: dict[str, str] = {}
    placed: list[tuple[str, tuple]] = []
    gone: set[str] = set()
    goods: dict[str, dict[int, int]] = {}
    for path in files:
        for w1, w2, w3, _, body in npcs.top_level(
            Path(path).read_text(encoding=npcs.LATIN1)
        ):
            kind, unique, place = w2.strip(), npcs.split_name(w3)[1], npcs.placement(w1)
            if copied := re.fullmatch(r"duplicate\s*\((.*)\)", kind, re.IGNORECASE):
                body = bodies.get(copied[1], "")
            elif kind.lower() != "script" or not (
                REFINER.search(body) or OPENS.search(body) or "refine" in body
            ):
                continue
            bodies[unique] = body
            for branch in WITH_WINDOW.findall(body):
                gone |= set(re.findall(r'\bunloadnpc\s*"([^"]+)"', branch))
            for shop, item, price in TOLD.findall(body):
                goods.setdefault(shop, {})[int(item)] = int(price)
            if place is not None and not npcs.starts_hidden(body, unique):
                placed.append((unique, place))
    for unique, place in placed:
        if unique in gone:
            continue
        if REFINER.search(bodies[unique]) and not OPENS.search(bodies[unique]):
            refiners.append(place)
        parts = re.split(r"\bcase\s+(\d+)\s*:", bodies[unique])
        menu = {
            opened[1]: int(number)
            for number, text in zip(parts[1::2], parts[2::2], strict=True)
            if (opened := OPENS.search(text))
        }
        if MARKET in menu:
            dealers.append((place, menu))
    return refiners, dealers, goods


def exchanges(
    rathena: Path, ids: dict[str, int], names: set[str]
) -> list[tuple[int, str, int, int, dict[int, int]]]:
    """(what is got, the name of the exchange, its row, Zeny, what is given)."""
    found = []
    for shop in rows_of(rathena / "npc/re/merchants/barters/refine.yml"):
        if shop["Name"] in names:
            for row in shop["Items"]:
                needs = {
                    ids[need["Item"]]: need.get("Amount", 1)
                    for need in row["RequiredItems"]
                }
                found.append(
                    (
                        ids[row["Item"]],
                        shop["Name"],
                        row["Index"],
                        row.get("Zeny", 0),
                        needs,
                    )
                )
    return sorted(found, key=lambda row: (row[0], row[3], row[1], row[2]))


def text(place: tuple) -> str:
    return " ".join(map(str, place))


def build(rathena: Path, tables: Path) -> str:
    ids = numbers(items(rathena, ETC, "usable"))
    levels = steps(rathena, ids)
    fixed, second = gear(dict(items(rathena, EQUIP)))
    files = npcs.npc_files(str(rathena), str(IMPORT))
    refiners, dealers, goods = stands(files)
    warps, names = collect(files, prices(rathena))[3], town_names(tables)
    who, ore = {}, {}
    for town in towns_of(files):
        near = {town} | {to for start, to in warps if start == town and "_in" in to}
        if town not in names:
            continue
        # A house that has doors to two towns is told with the first of them.
        if here := [
            place
            for place in refiners
            if place[0] in near and text(place) not in who.values()
        ]:
            who[town] = text(here[0])
        for place, menu in dealers:
            if (
                place[0] in near
                and town not in ore
                and text(place) not in {about.place for about in ore.values()}
            ):
                swaps = {name: entry for name, entry in menu.items() if name != MARKET}
                ore[town] = Dealer(
                    text(place), menu[MARKET], goods[MARKET + place[0]], swaps
                )
    offered = {name for dealer in ore.values() for name in dealer.exchanges}
    if (
        not who
        or not ore
        or any(set(dealer.exchanges) != offered for dealer in ore.values())
    ):
        raise SystemExit(
            "the scripts of the refiners are not written as before; look at them again"
        )
    return render(levels, fixed, second, who, ore, exchanges(rathena, ids, offered))


def render(
    levels: dict[str, dict[int, list[tuple[Any, ...]]]],
    fixed: list[int],
    second: list[int],
    who: dict[str, str],
    ore: dict[str, Dealer],
    swaps: list[tuple[int, str, int, int, dict[int, int]]],
) -> str:
    def step(row: tuple[Any, ...]) -> str:
        bonus, chance_bonus, blessings, ways = row
        listed = "".join(
            f"            Way({', '.join(map(str, way))}),\n" for way in ways
        )
        return f"        Step({bonus}, {chance_bonus}, {blessings}, (\n{listed}        )),\n"

    def table(name: str, by_level: dict[int, list[tuple[Any, ...]]]) -> str:
        rows = "".join(
            f"    {level}: (\n{''.join(map(step, rows))}    ),\n"
            for level, rows in by_level.items()
        )
        return f"{name}: Mapping[int, tuple[Step, ...]] = {{\n{rows}}}\n"

    def ids(name: str, found: list[int]) -> str:
        lines, line = [], "   "
        for item in sorted(found):
            if len(line) + len(f" {item},") > 120:
                lines.append(line)
                line = "   "
            line += f" {item},"
        return (
            f"{name}: frozenset[int] = frozenset((\n"
            + "\n".join([*lines, line])
            + "\n))\n"
        )

    def dealer(about: Dealer) -> str:
        entries = (
            "{"
            + ", ".join(f'"{name}": {entry}' for name, entry in about.exchanges.items())
            + "}"
        )
        return f'Dealer("{about.place}", {about.shop}, {about.goods}, {entries})'

    by_item: dict[int, list[str]] = {}
    for item, name, row, zeny, needs in swaps:
        by_item.setdefault(item, []).append(
            f'        Exchange("{name}", {row}, {zeny}, {needs}),\n'
        )
    return (
        '"""Made by tools/datagen/build_agent_refining.py from the databases. Not to be changed by hand."""\n\n'
        "# fmt: off\n"
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Way(NamedTuple):\n"
        "    # One of it is used up each time.\n    material: int\n"
        "    # Of 10,000.\n    chance: int\n    fee: int\n"
        "    # When it goes wrong: of 10,000 so often the thing is gone, and else so many levels are.\n"
        "    breaks: int\n    down: int\n\n\n"
        "class Step(NamedTuple):\n"
        "    # Attack or defence of all the steps up to here together, in hundredths.\n    bonus: int\n"
        "    # Up to so much more with each blow, in hundredths.\n    chance_bonus: int\n"
        "    # So many blessings of the blacksmith, and nothing is lost when it goes wrong; 0: they are of no use.\n"
        "    blessings: int\n    ways: tuple[Way, ...]\n\n\n"
        "class Dealer(NamedTuple):\n"
        "    place: str\n    # Which entry of his menu opens the shop, and what that sells for how much.\n    shop: int\n"
        "    goods: Mapping[int, int]\n    # And which entry opens an exchange.\n    exchanges: Mapping[str, int]\n\n\n"
        "class Exchange(NamedTuple):\n"
        "    name: str\n    row: int\n    zeny: int\n    needs: Mapping[int, int]\n\n\n"
        "# By the level of the weapon; the first of the steps leads from +0 to +1.\n"
        + table("WEAPONS", levels["Weapon"])
        + "\n# By the level of the armour.\n"
        + table("ARMOUR", levels["Armor"])
        + "\n# Weapons and armour that nobody refines.\n"
        + ids("FIXED", fixed)
        + "\n# Armour of the second level; all other is of the first.\n"
        + ids("SECOND", second)
        + "\n# Town to who refines there.\n"
        + "REFINERS: Mapping[str, str] = {\n"
        + "".join(f'    "{town}": "{place}",\n' for town, place in who.items())
        + "}\n\n# Town to who has the ore.\n"
        + "DEALERS: Mapping[str, Dealer] = {\n"
        + "".join(f'    "{town}": {dealer(about)},\n' for town, about in ore.items())
        + "}\n\n# What they give for other ore, the cheapest way first.\n"
        + "EXCHANGES: Mapping[int, tuple[Exchange, ...]] = {\n"
        + "".join(
            f"    {item}: (\n{''.join(rows)}    ),\n" for item, rows in by_item.items()
        )
        + "}\n"
    )


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(
        description="Builds ro_agent/src/ro_agent/rules/refining_table.py"
    )
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument(
        "--tables", type=Path, required=True, help="the folder with world_info.tsv"
    )
    parser.add_argument(
        "--check", action="store_true", help="only tell whether the file is up to date"
    )
    args = parser.parse_args()
    made = build(args.rathena, args.tables)
    return finish(
        {OUT: made}, args.rathena, args.check, f"{OUT.name}: {len(made) // 1024} KiB"
    )


if __name__ == "__main__":
    sys.exit(main())
