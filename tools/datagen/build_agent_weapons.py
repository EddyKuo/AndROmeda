#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/tables/weapon.json: how hard each weapon hits, and which jobs can hold it.
ro-agent puts one on when a character holds none, and does not sell it (docs/2-dev/26-agent/265 §5.16). Bows are in
bow.json, made by build_agent_bows.py.

  python tools/datagen/build_agent_weapons.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_weapons.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: item_db_equip.yml and the job numbers of rAthena, then item_db.yml of ro_server's import folder.
Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Any

from agent_items import EQUIP, items
from agent_stamps import finish, watch
from agent_tables import TABLES, table
from build_agent_routes import Tables

OUT = TABLES / "weapon.json"
# What the item database calls a job, and that job with those after it. Archers and hunters hold bows. Taekwon and star
# gladiators are left out: they fight with their feet, and a taekwon can hold nothing.
LINES = {
    "Novice": ["novice", "novice_high"],
    "SuperNovice": ["supernovice", "super_novice_e", "hyper_novice"],
    "Swordman": ["swordman", "swordman_high"],
    "Mage": ["mage", "mage_high"],
    "Acolyte": ["acolyte", "acolyte_high"],
    "Merchant": ["merchant", "merchant_high"],
    "Thief": ["thief", "thief_high"],
    "Knight": ["knight", "lord_knight", "rune_knight", "rune_knight_t", "dragon_knight"],
    "Crusader": ["crusader", "paladin", "royal_guard", "royal_guard_t", "imperial_guard"],
    "Wizard": ["wizard", "high_wizard", "warlock", "warlock_t", "arch_mage"],
    "Sage": ["sage", "professor", "sorcerer", "sorcerer_t", "elemental_master"],
    "Priest": ["priest", "high_priest", "arch_bishop", "arch_bishop_t", "cardinal"],
    "Monk": ["monk", "champion", "sura", "sura_t", "inquisitor"],
    "Blacksmith": ["blacksmith", "whitesmith", "mechanic", "mechanic_t", "meister"],
    "Alchemist": ["alchemist", "creator", "genetic", "genetic_t", "biolo"],
    "Assassin": ["assassin", "assassin_cross", "guillotine_cross", "guillotine_cross_t", "shadow_cross"],
    "Rogue": ["rogue", "stalker", "shadow_chaser", "shadow_chaser_t", "abyss_chaser"],
    "SoulLinker": ["soul_linker", "soul_reaper", "soul_ascetic"],
    "Ninja": ["ninja"],
    "KagerouOboro": ["kagerou", "oboro", "shinkiro", "shiranui"],
    "Gunslinger": ["gunslinger"],
    "Rebellion": ["rebellion", "night_watch"],
    "Summoner": ["summoner"],
    "Spirit_Handler": ["spirit_handler"],
}
# Bows have a table of their own, and a grenade launcher does not shoot what the other guns do.
LEFT_OUT = {"Bow", "Grenade"}


def holders(row: dict[str, Any]) -> int:
    """One bit for each of LINES. What only some of a line can hold (reborn, third job) is nobody's."""
    classes = row.get("Classes") or {"All": True}
    if not (classes.get("All") or classes.get("Normal")):
        return 0
    jobs = row.get("Jobs") or {"All": True}
    return sum(1 << at for at, name in enumerate(LINES) if jobs.get(name, jobs.get("All", False)))


def build(rathena: Path, tables: Path) -> tuple[dict[int, tuple[int, int, bool, int]], dict[int, int], list[str]]:
    wrong: list[str] = []
    known = items(rathena, EQUIP)
    weapons = {
        # The magic counts as well: a rod is worth more to a mage than a knife.
        item: (
            row.get("Attack", 0) + row.get("MagicAttack", 0),
            row.get("EquipLevelMin", 0),
            bool((row.get("Locations") or {}).get("Both_Hand")),
            bits,
        )
        for item, row in sorted(known.items())
        if row.get("Type") == "Weapon" and row.get("SubType") not in LEFT_OUT and (bits := holders(row))
    }
    names = Tables(rathena, tables)
    jobs = {number: at for at, line in enumerate(LINES.values()) for number in names.ids_of(line, wrong)}
    return weapons, dict(sorted(jobs.items())), wrong


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds rules/tables/weapon.json of ro_agent")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    weapons, jobs, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    done = f"{OUT.name}: {len(weapons)} weapons, {len(jobs)} jobs"
    return finish({OUT: table(__file__, {"holders": jobs, "weapons": weapons})}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
