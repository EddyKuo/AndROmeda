#!/usr/bin/env python3
"""Builds what ro-agent has to know to buy, put on and keep gear (docs/2-dev/26-agent/265 §5.19):

* ro_agent/src/ro_agent/rules/tables/gear.json: every weapon, shield, headgear, body armour, garment and shoes, with
  what it is worth and who can wear it; and which weapons a skill can be used with.
* ro_agent/presets/gear.json: which of these the shops of the towns sell, where and for how much; and for each first
  job and style what it could wear from them, by base level.

  python tools/datagen/build_agent_gear.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_gear.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_equip.yml, skill_db.yml and the job numbers of rAthena, item_db.yml of ro_server's import
folder, and the shops as build_agent_towns.py finds them (only those in scripts that ro_server loads). The names are
those of agent_catalog.tsv. Only numbers are taken over. Above level 99 what gear does besides its numbers counts for
much, and the numbers say nothing of it; but the best that the shops have is a weapon for level 33, and who fights with
that at level 200 kills nothing there. So it is in the table by its numbers all the same.
"""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Any

import build_agent_towns
from agent_items import EQUIP, items
from agent_stamps import ROOT, finish, watch
from agent_tables import TABLES, table
from build_agent_routes import Tables
from build_agent_weapons import LINES as FIGHTERS
from rank_hunting_spots import body

from ro_agent.rules.gear_styles import FIRST, STYLES

GEAR = TABLES / "gear.json"
SHOPS = ROOT / "ro_agent" / "presets" / "gear.json"
# The lines of build_agent_weapons.py, and those that hold bows or nothing.
LINES = FIGHTERS | {
    "Archer": ["archer", "archer_high"],
    "Hunter": ["hunter", "sniper", "ranger", "ranger_t", "windhawk"],
    "Bard": ["bard", "clown", "minstrel", "minstrel_t", "troubadour"],
    "Dancer": ["dancer", "gypsy", "wanderer", "wanderer_t", "trouvere"],
    "Taekwon": ["taekwon"],
    "StarGladiator": ["star_gladiator", "star_emperor", "sky_emperor"],
}
# The item database has one word for these two.
CALLED = {"Bard": "BardDancer", "Dancer": "BardDancer"}
# The lines of one sex only.
SEXES = {"Bard": "Male", "Dancer": "Female"}
# EQP_* of rAthena (src/map/pc.hpp), as the client sends them.
BITS = {
    "Head_Low": 1,
    "Right_Hand": 2,
    "Garment": 4,
    "Armor": 16,
    "Left_Hand": 32,
    "Both_Hand": 34,
    "Shoes": 64,
    "Head_Top": 256,
    "Head_Mid": 512,
}
# What the quests for the third jobs give: whoever gets it is the right one, though it is for one sex.
HATS = range(5746, 5761)
# ITEMJ_* of rAthena (src/map/itemdb.hpp). 0: for all of them.
CLASSES = {
    "Normal": 1,
    "Upper": 2,
    "Baby": 4,
    "Third": 8,
    "Third_Upper": 16,
    "Third_Baby": 32,
    "Fourth": 64,
    "All_Upper": 2 | 16 | 64,
    "All_Baby": 4 | 32,
    "All_Third": 8 | 16 | 32,
}
PLACES = {"shield": 32, "head": 256 | 512 | 1, "body": 16, "garment": 4, "shoes": 64}

# As Gear in rules/gear_table.py.
Row = tuple[int, int, int, int, int, int, int, int, str, int, int, int]


def wearers(row: dict[str, Any], given: bool) -> int:
    """One bit for each of LINES. What only some of a line can wear is nobody's: instruments are for bards, whips for
    dancers, and other gear for one sex is left out. ``given``: whoever gets it is the right one."""
    jobs = row.get("Jobs") or {"All": True}
    sex = "Both" if given else row.get("Gender", "Both")
    lines = [(at, name) for at, name in enumerate(LINES) if sex in ("Both", SEXES.get(name))]
    return sum(1 << at for at, name in lines if jobs.get(CALLED.get(name, name), jobs.get("All", False)))


def classes(row: dict[str, Any]) -> int:
    """Which of the forms of a job can wear it; 0: all."""
    names = {name for name, on in (row.get("Classes") or {}).items() if on}
    mask = 0
    for name in names - {"All"}:
        mask |= CLASSES[name]
    return 0 if "All" in names else mask


def own(row: dict[str, Any]) -> int:
    """0: nothing but its numbers. 1: it does something besides. 2: it changes an element, for good or ill."""
    script = row.get("Script") or ""
    if "bAtkEle" in script or "bDefEle" in script:
        return 2
    return int(any(row.get(key) for key in ("Script", "EquipScript", "UnEquipScript")))


def gear(known: dict[int, dict[str, Any]]) -> dict[int, Row]:
    found: dict[int, Row] = {}
    for item, row in sorted(known.items()):
        places = {name for name, on in (row.get("Locations") or {}).items() if on}
        weapon = row.get("Type") == "Weapon"
        if not (weapon or row.get("Type") == "Armor") or not places or places - BITS.keys():
            continue
        level, bits = row.get("EquipLevelMin", 0), wearers(row, item in HATS)
        power = row.get("Attack" if weapon else "Defense", 0)
        if not bits or not power:
            continue
        found[item] = (
            sum(BITS[name] for name in places),
            power,
            row.get("MagicAttack", 0),
            row.get("Slots", 0),
            row.get("WeaponLevel", 1) if weapon else 0,
            level,
            row.get("EquipLevelMax", 0),
            own(row),
            row.get("SubType", "") if weapon else "",
            row.get("Weight", 0),
            bits,
            classes(row),
        )
    return found


def skills(rathena: Path) -> tuple[dict[int, list[str]], list[int]]:
    """(the weapons that a skill can be used with, for those that ask for one; the skills that are magic)."""
    kinds, magic = {}, []
    for row in body(rathena / "db/re/skill_db.yml"):
        wanted = [name for name, on in ((row.get("Requires") or {}).get("Weapon") or {}).items() if on]
        if wanted and "All" not in wanted:
            kinds[row["Id"]] = sorted(wanted)
        if row.get("Type") == "Magic":
            magic.append(row["Id"])
    return dict(sorted(kinds.items())), sorted(magic)


def build(rathena: Path, tables: Path) -> tuple[str, str, list[str]]:
    wrong: list[str] = []
    names, known = Tables(rathena, tables), gear(items(rathena, EQUIP))
    jobs = {number: name for name, line in LINES.items() for number in names.ids_of(line, wrong)}
    wrong += [f"no such line: {name}" for name in (*STYLES, *FIRST) if name not in LINES]
    kinds, magic = skills(rathena)
    shops = shop_table(known, build_agent_towns.build(rathena, tables), names, wrong)
    sold = {item: row["name"] for item, row in shops["items"].items()}
    made = {
        "lines": list(LINES),
        "line_of": dict(sorted(jobs.items())),
        # Most are for all forms of a job: that stands in Gear.
        "gear": {item: row if row[-1] else row[:-1] for item, row in known.items()},
        "sold": sold,
        "skill_kinds": kinds,
        "magic_skills": magic,
    }
    return table(__file__, made), render_shops(shops), wrong


def shop_table(known: dict[int, Row], towns: dict[str, Any], names: Tables, wrong: list[str]) -> dict[str, Any]:
    items: dict[int, dict[str, Any]] = {}
    for town, about in towns.items():
        for place, goods in about["shops"].items():
            for item in sorted(set(map(int, goods)) & known.keys()):
                if (name := names.names.get(("item", str(item)))) is None:
                    wrong.append(f"no name for item {item}")
                    continue
                _, power, magic, holes, _, level, _, _, kind, _, _, _ = known[item]
                about_it = {"name": name, "level": level, ("attack" if kind else "defence"): power}
                about_it |= {"magic": magic} if magic else {}
                about_it |= {"holes": holes, "price": goods[str(item)], "shops": {}}
                row = items.setdefault(item, about_it)
                row["price"] = min(row["price"], goods[str(item)])
                row["shops"].setdefault(town, []).append(place)

    def worth(item: int) -> tuple[int, int, int]:
        return known[item][5], known[item][1], item

    lines = list(LINES)
    plans = {}
    for line, label in FIRST.items():
        ours = sorted((i for i in items if known[i][10] >> lines.index(line) & 1), key=worth)
        weapons = {style.name: [i for i in ours if known[i][8] in style.kinds] for style in STYLES[line]}
        armour = {part: [i for i in ours if not known[i][8] and known[i][0] & bits] for part, bits in PLACES.items()}
        plans[label] = {"weapons": weapons} | armour
    return {"jobs": plans, "items": dict(sorted(items.items()))}


def render_shops(shops: dict[str, Any]) -> str:
    def text(value: Any) -> str:
        return json.dumps(value, ensure_ascii=False)

    jobs = []
    for label, plan in shops["jobs"].items():
        weapons = ",\n".join(f"    {text(style)}: {text(ids)}" for style, ids in plan["weapons"].items())
        parts = [f'   "weapons": {{\n{weapons}\n   }}' if weapons else '   "weapons": {}']
        parts += [f"   {text(part)}: {text(ids)}" for part, ids in plan.items() if part != "weapons"]
        jobs.append(f"  {text(label)}: {{\n" + ",\n".join(parts) + "\n  }")
    items = ",\n".join(f'  "{item}": {text(row)}' for item, row in shops["items"].items())
    return '{\n "jobs": {\n' + ",\n".join(jobs) + '\n },\n "items": {\n' + items + "\n }\n}\n"


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds rules/tables/gear.json and presets/gear.json of ro_agent")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the files are up to date")
    args = parser.parse_args()
    worn, shops, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    done = f"tables/{GEAR.name}: {len(worn) // 1024} KiB, presets/{SHOPS.name}: {len(shops) // 1024} KiB"
    return finish({GEAR: worn, SHOPS: shops}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
