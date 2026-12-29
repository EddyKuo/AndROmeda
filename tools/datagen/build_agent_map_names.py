#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/map_names_table.py: what every map is called in Chinese, so that no line that a
player reads has the code of a map alone.

  python tools/datagen/build_agent_map_names.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_map_names.py --rathena upstream/rathena --tables dist/data/tables --check

Read at build time: the names of twRO's own map table (agent_catalog.tsv, rows "map"), the list of maps of rAthena
(conf/maps_athena.conf: only which there are) and agent_map_names.tsv beside this file, for those that twRO gives no
name and for the towns. A map without a name in either is an error.
"""

from __future__ import annotations

import argparse
import re
import sys
from fnmatch import fnmatchcase
from pathlib import Path

from agent_stamps import finish, watch

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "map_names_table.py"
BY_HAND = Path(__file__).with_name("agent_map_names.tsv")
# A word that twRO's table has twice, and a sign that means nothing to a player.
SLIPS = {"妙勒妙勒尼": "妙勒尼", "2F": "2樓"}


def maps_of(rathena: Path) -> list[str]:
    text = (rathena / "conf" / "maps_athena.conf").read_text(encoding="utf-8")
    return re.findall(r"^map:\s*(\S+)", text, re.MULTILINE)


def named(tables: Path) -> dict[str, str]:
    found = {}
    for line in (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines():
        kind, *cells = line.split("\t")
        if kind == "map" and len(cells) > 1:
            found[cells[0]] = cells[1]
    return found


def by_hand() -> list[tuple[str, str]]:
    lines = BY_HAND.read_text(encoding="utf-8").splitlines()
    return [(line.split("\t")[0], line.split("\t")[1]) for line in lines if line and not line.startswith("#")]


def tidy(text: str) -> str:
    """Without brackets: the code of the map stands in brackets behind it."""
    for slip, right in SLIPS.items():
        text = text.replace(slip, right)
    return " ".join(re.sub(r"[()（）]", " ", text).split())


def told(code: str, rows: list[tuple[str, str]]) -> str | None:
    text = next((name for pattern, name in rows if fnmatchcase(code, pattern)), None)
    if text is None or "{n}" not in text:
        return text
    numbers = re.findall(r"\d+", code)
    return text.replace("{n}", str(int(numbers[-1])) if numbers else "").strip()


def build(rathena: Path, tables: Path) -> tuple[dict[str, str], list[str]]:
    names, rows = named(tables), by_hand()
    ours = dict(rows)
    out, wrong = {}, []
    for code in sorted({*names, *maps_of(rathena)}):
        if text := ours.get(f"!{code}") or names.get(code) or told(code, rows):
            out[code] = tidy(text)
        else:
            wrong.append(f"{code} has no name: write one into {BY_HAND.name}")
    return out, wrong


def render(names: dict[str, str]) -> str:
    rows = "\n".join(f"{code} {name}" for code, name in names.items())
    return f'''"""Made by tools/datagen/build_agent_map_names.py. Not to be changed by hand."""

# <code> <name>
ROWS = """\\
{rows}
"""
'''


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    names, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    return finish({OUT: render(names)}, args.rathena, args.check, f"{len(names)} maps")


if __name__ == "__main__":
    sys.exit(main())
