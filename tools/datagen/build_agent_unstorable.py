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
import re
import sys
import textwrap
from collections.abc import Iterable
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ro_agent" / "src" / "ro_agent" / "rules" / "unstorable_table.py"
IMPORT = ROOT / "ro_server" / "data" / "import" / "db" / "item_db.yml"
ITEM_FILES = ("item_db_usable.yml", "item_db_equip.yml", "item_db_etc.yml")


def marked(path: Path) -> Iterable[tuple[int, bool]]:
    item = 0
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        if m := re.match(r"\s+- Id:\s*(\d+)", line):
            item = int(m[1])
        elif m := re.match(r"      NoStorage:\s*(true|false)", line):
            yield item, m[1] == "true"


def build(rathena: Path) -> list[int]:
    known: dict[int, bool] = {}
    for path in (*(rathena / "db" / "re" / name for name in ITEM_FILES), IMPORT):
        if path.is_file():
            known |= dict(marked(path))
    return sorted(item for item, no in known.items() if no)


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
    parser = argparse.ArgumentParser(
        description="Builds ro_agent/src/ro_agent/rules/unstorable_table.py"
    )
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument(
        "--check", action="store_true", help="only tell whether the file is up to date"
    )
    args = parser.parse_args()
    ids = build(args.rathena)
    made = render(ids)
    if args.check:
        same = args.out.is_file() and args.out.read_text(encoding="utf-8") == made
        print("up to date" if same else f"stale: {args.out}")
        return 0 if same else 1
    args.out.write_text(made, encoding="utf-8", newline="\n")
    print(f"{len(ids)} items")
    return 0


if __name__ == "__main__":
    sys.exit(main())
