"""The items as our own server has them: those of rAthena, with what ro_server/data/import changes and adds. Every
build_agent_*.py asks here, so a potion that is changed there is changed in all of the tables.

ro_server reads its own db/item_db.yml in the place of rAthena's db/import/item_db.yml (RathenaYaml.cs), and a row there
changes only the fields it names.
"""

from __future__ import annotations

import functools
from collections.abc import Mapping
from pathlib import Path
from typing import Any

#: ro_server's import folder, in the format of rAthena's own.
IMPORT = Path(__file__).resolve().parents[2] / "ro_server" / "data" / "import"
OWN = IMPORT / "db" / "item_db.yml"
#: The files of rAthena, and what lies in them. Items of our own are in none of them, and always told.
USABLE, EQUIP, ETC = "usable", "equip", "etc"

Row = dict[str, Any]


def _rows(path: Path) -> list[Row]:
    from rank_hunting_spots import body  # here: the tests of ro_agent have no YAML reader of this kind

    return body(path)


@functools.cache
def items(rathena: Path, *kinds: str) -> Mapping[int, Row]:
    """Number to the fields of its row, by number. ``kinds``: only of these files, which is faster."""
    known: dict[int, Row] = {}
    for kind in kinds or (USABLE, EQUIP, ETC):
        known |= {row["Id"]: row for row in _rows(rathena / f"db/re/item_db_{kind}.yml")}
    for row in own():
        known[row["Id"]] = changed(known.get(row["Id"], {}), row)
    return dict(sorted(known.items()))


def own() -> list[Row]:
    """What our server changes or adds, as it is written."""
    return _rows(OWN) if OWN.is_file() else []


def changed(old: Row, new: Row) -> Row:
    """A row with what a later file says of it."""
    if ("Buy" in new) != ("Sell" in new):
        # Of one price the server makes the other (itemdb.cpp, ItemDatabase::loadingFinished).
        old = {name: value for name, value in old.items() if name not in ("Buy", "Sell")}
    flags = {
        # Jobs, Locations, Trade and the like: a flag that is not named stays as it is.
        name: {**old[name], **value}
        for name, value in new.items()
        if isinstance(value, dict) and isinstance(old.get(name), dict)
    }
    return {**old, **new, **flags}


def numbers(rows: Mapping[int, Row]) -> dict[str, int]:
    """The name in the database to the number."""
    return {row["AegisName"]: number for number, row in rows.items()}


def asks(row: Row) -> int:
    """What a shop asks for it that does not name a price of its own."""
    return int(row["Buy"] if "Buy" in row else 2 * row.get("Sell", 0))


def pays(row: Row) -> int:
    """What a shop pays for it, without the merchants' skill."""
    if (row.get("Trade") or {}).get("NoSell"):
        return 0
    return int(row.get("Sell", row.get("Buy", 0) // 2))
