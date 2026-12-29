"""Our own Chinese for what twRO's data has no Chinese for: tools/twro_text/tables/own_*.tsv.

The tables of the game files are always asked first. Only a name that is not there, or says nothing in Chinese
("(null)", "noname", "%s", an English word), is taken from here, so an official name replaces ours by itself as soon as
twRO has one. twro_text_check.py --official lists the rows that are then no longer needed.

One row is <kind> TAB <id> TAB <English or symbol> TAB <Chinese>:

    itemname    item ID                          statusname  EFST number (rathena src/map/status.hpp)
    skillname   skill ID                         mobname     monster class ID (read by build_twro_text.py)
    itemtext    item ID, its description with \\n between the lines
    itemline    item ID, one line of twRO's Chinese description that is English: it is put in the place of that line

Read by build_appearance.py, build_ui_partials.py and build_agent_catalog.py in tools/datagen
(docs/3-features/34-text/345-own-names.md).
"""

from __future__ import annotations

import re
from collections.abc import Iterator
from pathlib import Path

TABLES = Path(__file__).resolve().parent / "tables"
KINDS = ("itemname", "skillname", "statusname", "mobname", "itemtext", "itemline")
CHINESE = re.compile("[\u3400-\u9fff]")
#: What the game files write where there is no name.
NOTHING = {"", "(null)", "noname", "%s", "???"}


def rows(kind: str, tables: Path = TABLES) -> Iterator[tuple[int, str, str]]:
    """ID, English, Chinese of every row of a kind that is filled in."""
    for path in sorted(tables.glob("own_*.tsv")):
        for line in path.read_text(encoding="utf-8").splitlines():
            cells = line.split("\t")
            if cells[0] == kind and len(cells) == 4 and cells[3]:
                yield int(cells[1]), cells[2], cells[3]


def own(kind: str, tables: Path = TABLES) -> dict[int, str]:
    return {number: chinese for number, _, chinese in rows(kind, tables)}


def better(official: str, ours: str | None) -> str:
    """twRO's name when it is Chinese, else ours, else what twRO has if that is a name at all (a model like RAG203)."""
    if CHINESE.search(official):
        return official
    return ours or ("" if official.strip().lower() in NOTHING else official)
