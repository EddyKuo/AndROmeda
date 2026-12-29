#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/needs_table.py: what the server asks for before it casts a skill, besides SP and
the kind of weapon (rules/gear_table.py has that): a shield, a cart, a mount or a falcon, a state of ours, spheres of
the spirit, the ammunition that is worn, and what is used up (docs/2-dev/26-agent/265 §4.6). And which of the skills for
the ground or around oneself hurt at once, and whose cast no blow breaks off.

  python tools/datagen/build_agent_needs.py --rathena upstream/rathena
  python tools/datagen/build_agent_needs.py --rathena upstream/rathena --check

Read at build time: skill_db.yml (Requires, Flags), status.yml, item_db_*.yml and the numbers of the states in
src/map/status.hpp of rAthena, and item_db.yml of ro_server's import folder (agent_items.py). ro_server reads the same
skill_db. Only numbers are taken over. What the code of a single skill asks for besides stands in rules/needs.py. It
writes tests/unit/config/skill_kinds.json too.
"""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path
from typing import Any

from agent_items import items, numbers
from agent_stamps import finish, watch
from build_agent_bows import ROOT
from rank_hunting_spots import body

TABLE = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "needs_table.py"
# For the test that looks for attacks which a build learns and no preset uses (test_fights.py).
KINDS = ROOT / "ro_agent" / "tests" / "unit" / "config" / "skill_kinds.json"
# States that ro-agent sees as statuses of ours.
STANCES = {
    "Sunstance": ("Sunstance", "Universestance"),
    "Moonstance": ("Lunarstance", "Universestance"),
    "Starstance": ("Starstance", "Universestance"),
    "Universestance": ("Universestance",),
}
# States that are left to the server: they pass, or nothing tells of them.
UNSEEN = {"Move_Enable", "Water", "Recover_Weight_Rate", "Elementalspirit", "Elementalspirit2"}
THINGS = {"Shield", "Cart", "Falcon", "Wug", "Riding", "Ridingdragon", "Mado"}
# Skills of players; those of monsters, guilds, homunculi and mercenaries have other numbers.
PLAYERS = range(1, 8000)
# Is over so soon that all of it is one wave.
ONE_WAVE_MS = 500
# By the database these hurt at once as well. Their code does otherwise (src/map/skill.cpp, src/map/skills/).
NOT_AT_ONCE = {
    61,  # Auto Counter, 139 Poison React, 1006 Sight Blaster, 2242 Warg Dash, 5286 Dancing Knife: a stance first
    139,
    1006,
    2242,
    5286,
    2034,  # Phantom Menace, 2246 Sensitive Keen: only who is hidden
    2246,
    2559,  # Quick Draw Shot, 5437 Hogogong Strike, 5205 Servant Weapon: Demolition: only who was marked before
    5437,
    5205,
    3008,  # Rapid Throw: a matter of luck
    5215,  # Destructive Hurricane, 5225 Crystal Impact: with Climax some levels do something else
    5225,
}


def states(rathena: Path) -> dict[str, int]:
    """Name of a status in the skill database to the number (EFST) that the client is told."""
    text = (rathena / "src/map/status.hpp").read_text(encoding="utf-8", errors="replace")
    found, at = {}, -1
    for line in text.partition("enum efst_type")[2].partition("};")[0].splitlines():
        if (match := re.match(r"\s*(EFST_\w+)\s*(?:=\s*(-?\d+))?\s*,", line)) is None:
            continue
        at = int(match[2]) if match[2] is not None else at + 1
        found[match[1]] = at
    rows = body(rathena / "db/re/status.yml")
    return {row["Status"].casefold(): found[row["Icon"]] for row in rows if found.get(row.get("Icon", ""), 0) > 0}


def things(rathena: Path) -> tuple[dict[str, int], dict[int, str]]:
    """(database name to number; the kind of each ammunition)."""
    rows = items(rathena)
    ammo = {number: row.get("SubType", "") for number, row in rows.items() if row.get("Type") == "Ammo"}
    return {name.casefold(): number for name, number in numbers(rows).items()}, ammo


def by_level(value: Any, most: int) -> tuple[int, ...]:
    """One number if every level asks for the same."""
    if isinstance(value, list):
        known = {row["Level"]: row["Amount"] for row in value if "Level" in row}
        last, found = 0, []
        for level in range(1, most + 1):
            last = known.get(level, last)
            found.append(last)
    else:
        found = [int(value or 0)]
    return tuple(found[:1]) if len(set(found)) == 1 else tuple(found)


def used_up(rows: list[dict[str, Any]], names: dict[str, int], most: int) -> tuple[tuple[tuple[int, int], ...], ...]:
    """Per level the things and how many; one entry if every level asks for the same. None of a thing: one is there."""
    always = [(names[row["Item"].casefold()], max(1, row["Amount"])) for row in rows if "Level" not in row]
    if all("Level" not in row for row in rows):
        return (tuple(always),)
    found = []
    for level in range(1, most + 1):
        own = [(names[r["Item"].casefold()], max(1, r["Amount"])) for r in rows if r.get("Level") == level]
        found.append((*own, *always))
    return (found[0],) if len(set(found)) == 1 else tuple(found)


def at_once(row: dict[str, Any]) -> bool:
    """Whether a skill for the ground or around oneself hurts whoever stands there the moment it is cast. Traps, walls,
    buffs and storms of many waves do not: that nothing is seen of those at first says nothing."""
    aimed, flags, unit = row.get("TargetType"), row.get("Flags") or {}, row.get("Unit")
    if aimed not in {"Ground", "Self"} or not hits(row) or "Type" not in row or flags.get("IsNpc"):
        return False
    if row["Id"] in NOT_AT_ONCE:
        return False
    if unit is not None:
        lasts = longest(row.get("Duration1"), "Time")
        return unit["Id"] == "Dummyskill" and lasts <= min(ONE_WAVE_MS, longest(unit.get("Interval"), "Time"))
    # The next blow of a combo needs no target: it goes to the one before. Whom else would it hit?
    return aimed == "Ground" or bool(row.get("SplashArea")) or bool(flags.get("NoTargetSelf"))


def longest(value: Any, key: str) -> int:
    return max((int(each[key]) for each in value), default=0) if isinstance(value, list) else int(value or 0)


def hits(row: dict[str, Any]) -> bool:
    aimed = row.get("TargetType", "Passive") in {"Attack", "Ground", "Self"}
    return aimed and "Hit" in row and not (row.get("DamageFlags") or {}).get("NoDamage")


def build(rathena: Path) -> str:
    status, (names, ammo) = states(rathena), things(rathena)
    rows, on_mado, on_warg, soon, steady = [], [], [], [], []
    for row in sorted(body(rathena / "db/re/skill_db.yml"), key=lambda r: r["Id"]):
        skill, asks, most = row["Id"], row.get("Requires") or {}, row.get("MaxLevel", 1)
        if skill not in PLAYERS:
            continue
        flags = row.get("Flags") or {}
        on_mado += [skill] if flags.get("AllowOnMado") else []
        on_warg += [skill] if flags.get("AllowOnWarg") else []
        soon += [skill] if at_once(row) else []
        # Without the word a blow breaks it off (skill.cpp, SkillDatabase::parseBodyNode).
        steady += (
            [skill] if row.get("CastCancel") is False and (row.get("CastTime") or row.get("FixedCastTime")) else []
        )
        state, told = asks.get("State", ""), []
        if state in STANCES:
            told.append(tuple(sorted(status[name.casefold()] for name in STANCES[state])))
        elif state and state not in THINGS and state not in UNSEEN:
            raise SystemExit(f"skill {skill}: no such state: {state}")
        # Some have no number for the client: those are left to the server too.
        wanted = [status.get(name.casefold()) for name, on in (asks.get("Status") or {}).items() if on]
        told += [(number,) for number in wanted if number is not None]
        fields = {
            "state": state if state in THINGS else "",
            "statuses": tuple(told),
            "spheres": by_level(asks.get("SpiritSphereCost", 0), most),
            "ammo": tuple(sorted(kind for kind, on in (asks.get("Ammo") or {}).items() if on)),
            "shots": max(by_level(asks.get("AmmoAmount", 0), most)),
            "items": used_up(asks.get("ItemCost") or [], names, most),
            "worn": tuple(names[name.casefold()] for name, on in (asks.get("Equipment") or {}).items() if on),
        }
        empty = {"spheres": (0,), "items": ((),), "shots": 0}
        said = ", ".join(f"{k}={v!r}" for k, v in fields.items() if v and v != empty.get(k))
        if said:
            rows.append(f"    {skill}: Need({said}),\n".replace("'", '"'))
    kinds = "".join(f'    {item}: "{kind}",\n' for item, kind in ammo.items())

    def numbers(ids: list[int]) -> str:
        return "".join(f"        {number},\n" for number in ids)

    return (
        '"""Made by tools/datagen/build_agent_needs.py from the databases. Not to be changed by hand."""\n\n'
        "# ruff: noqa: E501\n\n"
        "from __future__ import annotations\n\n"
        "from collections.abc import Mapping\nfrom typing import NamedTuple\n\n\n"
        "class Need(NamedTuple):\n"
        "    # Shield, Cart, Falcon, Wug, Riding, Ridingdragon or Mado; empty: none of them.\n"
        '    state: str = ""\n'
        "    # EFST ids: of each group we have to have one.\n    statuses: tuple[tuple[int, ...], ...] = ()\n"
        "    # By level; a single number: for all of them. -1: all there are, at least one.\n"
        "    spheres: tuple[int, ...] = (0,)\n"
        "    # Kinds of ammunition of which one is worn, and how many a cast takes at most.\n"
        "    ammo: tuple[str, ...] = ()\n    shots: int = 0\n"
        "    # Item id and number, by level as above.\n"
        "    items: tuple[tuple[tuple[int, int], ...], ...] = ((),)\n"
        "    # Gear; what it is asked for is in rules/needs.py.\n    worn: tuple[int, ...] = ()\n\n\n"
        f"# fmt: off\nNEEDS: Mapping[int, Need] = {{\n{''.join(rows)}}}\n# fmt: on\n\n"
        "# The kind of each ammunition.\n"
        f"AMMO: Mapping[int, str] = {{\n{kinds}}}\n\n"
        "# On a madogear, or on the back of a warg, no other skill works.\n"
        f"ON_MADO = frozenset(\n    {{\n{numbers(on_mado)}    }}\n)\n"
        f"ON_WARG = frozenset(\n    {{\n{numbers(on_warg)}    }}\n)\n\n"
        "# Cast on the ground or around oneself, and whoever stands there is hurt at once.\n"
        f"AT_ONCE = frozenset(\n    {{\n{numbers(soon)}    }}\n)\n\n"
        "# The cast goes on whatever strikes us.\n"
        f"STEADY = frozenset(\n    {{\n{numbers(steady)}    }}\n)\n"
    )


def kinds(rathena: Path) -> str:
    """Name of a skill to its number and what it is: attack, other or passive."""
    rows = []
    for row in body(rathena / "db/re/skill_db.yml"):
        if row["Id"] not in PLAYERS:
            continue
        kind = "passive" if row.get("TargetType", "Passive") == "Passive" else "attack" if hits(row) else "other"
        rows.append(f'  "{row["Name"]}": [{row["Id"]}, "{kind}"]')
    return "{\n" + ",\n".join(rows) + "\n}\n"


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description="Builds rules/needs_table.py of ro_agent")
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    made = {TABLE: build(args.rathena), KINDS: kinds(args.rathena)}
    done = ", ".join(f"{out.name}: {len(text) // 1024} KiB" for out, text in made.items())
    return finish(made, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
