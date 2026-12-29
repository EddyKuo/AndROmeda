"""What a map is called for a player: the Chinese name, and the code in brackets behind it, because twenty fields of
one land have the same name. The client tells only the code."""

from __future__ import annotations

import re
from functools import cache

from ro_agent.engine.types import Cell
from ro_agent.rules.map_names_table import ROWS

UNKNOWN = "未知的地圖"
# The server puts the number of the run before the name of the map of an instance: "0011@tower" is a copy of "1@tower".
_COPY = re.compile(r"^\d+(?=\d@)|^\d+#")
# The code and the cell that ``told`` puts behind the name.
_CODE = re.compile(r"（[0-9a-z_@#-]+(?: \d+, \d+)?）")

# A code that stands by itself, not yet behind its name.
_ALONE = re.compile(r"(?<![\w@#（-])[0-9a-z][0-9a-z_@#-]+(?![\w@#-])", re.ASCII)


@cache
def _names() -> dict[str, str]:
    rows = (row.partition(" ") for row in ROWS.splitlines())
    return {code: text for code, _, text in rows}


def name(code: str | None) -> str | None:
    """None: we have no name for it."""
    if not code:
        return None
    key = code.casefold().removesuffix(".gat")
    return _names().get(key) or _names().get(_COPY.sub("", key))


def told(code: str | None, cell: Cell | None = None) -> str:
    """「斐揚森林（pay_fild01）」, or with the cell 「普隆德拉（prontera 151, 29）」."""
    if not code:
        return UNKNOWN
    where = code if cell is None else f"{code} {cell[0]}, {cell[1]}"
    return f"{name(code) or '沒有名稱的地圖'}（{where}）"


def spoken(text: str) -> str:
    """Somebody else's line, that calls the maps by their codes: 「走向 prontera 的出口」."""
    return _ALONE.sub(lambda found: told(found[0]) if name(found[0]) else found[0], text)


def in_short(text: str) -> str:
    """The same line without the codes, where there is little room."""
    return _CODE.sub("", text)
