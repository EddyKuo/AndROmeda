#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/worth_table.py: what a shop pays for everything that monsters drop, and which of
it is rare. ro-agent leaves cheap and heavy things lying as the bag fills up (docs/2-dev/26-agent/265 §5.20).

  python tools/datagen/build_agent_worth.py --rathena upstream/rathena
  python tools/datagen/build_agent_worth.py --rathena upstream/rathena --check

Read at build time: item_db_*.yml and mob_db.yml of rAthena, item_db.yml of ro_server. Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
import textwrap
from dataclasses import dataclass
from pathlib import Path

from agent_items import items, numbers, pays
from agent_stamps import finish, watch
from build_agent_bows import ROOT
from rank_hunting_spots import body

OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "worth_table.py"
# Of 10000: no monster drops it more often than one in 200 times. Gear is judged by its price all the same.
RARE = 50


@dataclass(frozen=True)
class Items:
    # Aegis name to id, and id to what a shop pays.
    ids: dict[str, int]
    pays: dict[int, int]
    gear: set[int]
    cards: set[int]


def read_items(rathena: Path) -> Items:
    """Of rAthena, with what ro_server changes."""
    rows = items(rathena)
    kinds = {number: row.get("Type", "Etc") for number, row in rows.items()}
    return Items(
        numbers(rows),
        {number: pays(row) for number, row in rows.items()},
        {number for number, kind in kinds.items() if kind in ("Weapon", "Armor", "Shadowgear", "Petarmor")},
        {number for number, kind in kinds.items() if kind == "Card"},
    )


def build(rathena: Path) -> str:
    found = read_items(rathena)
    ids, gear, cards = found.ids, found.gear, found.cards
    best: dict[int, int] = {}
    given = set[int]()
    for mob in body(rathena / "db/re/mob_db.yml"):
        # What the one who killed an MVP is given never lies on the ground: only its price counts.
        given |= {ids[drop["Item"]] for drop in mob.get("MvpDrops") or () if drop["Item"] in ids} - cards
        for drop in mob.get("Drops") or ():
            if (number := ids.get(drop["Item"])) is not None and number not in cards:
                best[number] = max(best.get(number, 0), drop["Rate"])
    rare = sorted(number for number, rate in best.items() if rate <= RARE and number not in gear)
    prices = " ".join(f"{number}:{found.pays[number]}" for number in sorted(best.keys() | given))
    return f'''"""Made by tools/datagen/build_agent_worth.py from the item and monster databases. Not to be changed by hand."""

from __future__ import annotations

from collections.abc import Mapping

# Item id to what a shop pays for it (without the merchants' skill).
PAYS: Mapping[int, int] = {{
    int(number): int(zeny)
    for number, _, zeny in (
        row.partition(":")
        for row in """
{_lines(prices)}
""".split()
    )
}}
# No monster drops these more often than one in {10000 // RARE} times. Without gear and cards.
RARE = frozenset(
    int(number)
    for number in """
{_lines(" ".join(map(str, rare)))}
""".split()
)
'''


def _lines(text: str) -> str:
    return textwrap.fill(text, 116, break_on_hyphens=False)


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="only say whether the file is up to date")
    args = parser.parse_args()
    text = build(args.rathena)
    return finish({OUT: text}, args.rathena, args.check, f"{OUT.name}: {text.count(':')} rows, {len(text) // 1024} KB")


if __name__ == "__main__":
    sys.exit(main())
