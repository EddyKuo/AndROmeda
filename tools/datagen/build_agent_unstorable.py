#!/usr/bin/env python3
"""Builds ro_agent/src/ro_agent/rules/unstorable_table.py: the items that no storage takes. The server says nothing when
it refuses one, so ro-agent waited twenty seconds for each on every trip.

  python tools/datagen/build_agent_unstorable.py --rathena upstream/rathena
  python tools/datagen/build_agent_unstorable.py --rathena upstream/rathena --check

Read at build time: "Trade: NoStorage" in db/re/item_db_*.yml of rAthena, then in item_db.yml of ro_server's import
folder. Only numbers are taken over.
"""

from __future__ import annotations

import argparse
import sys
import textwrap
from pathlib import Path

from agent_items import items
from agent_stamps import finish, watch

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "unstorable_table.py"


def build(rathena: Path) -> list[int]:
    return [number for number, row in items(rathena).items() if (row.get("Trade") or {}).get("NoStorage")]


def spans(ids: list[int]) -> list[str]:
    found: list[list[int]] = []
    for item in ids:
        if found and item == found[-1][1] + 1:
            found[-1][1] = item
        else:
            found.append([item, item])
    return [str(low) if low == high else f"{low}-{high}" for low, high in found]


def render(ids: list[int]) -> str:
    table = "\n".join(
        textwrap.wrap(
            " ".join(spans(ids)),
            112,
            initial_indent="    ",
            subsequent_indent="    ",
            break_on_hyphens=False,
        )
    )
    return f'''"""Made by tools/datagen/build_agent_unstorable.py from the item database. Not to be changed by hand."""

_SPANS = """
{table}
"""

UNSTORABLE = frozenset(
    item
    for low, _, high in (span.partition("-") for span in _SPANS.split())
    for item in range(int(low), int(high or low) + 1)
)
'''


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(
        description="Builds ro_agent/src/ro_agent/rules/unstorable_table.py"
    )
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument(
        "--check", action="store_true", help="only tell whether the file is up to date"
    )
    args = parser.parse_args()
    ids = build(args.rathena)
    return finish({OUT: render(ids)}, args.rathena, args.check, f"{len(ids)} items")


if __name__ == "__main__":
    sys.exit(main())
