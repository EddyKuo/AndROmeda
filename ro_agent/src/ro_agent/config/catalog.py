"""Name tables read from a JSON file, for mock, tests and offline checks. Live runs ask the game instead (266 §8).

The packaged ``demo_catalog.json`` is made by ``catalog_build``; it knows every skill, but only the monsters, items,
statuses and maps that the presets use. A name missing from such a partial table is ``unsupported`` ("still to be
checked"), never ``not_found``: the table cannot tell a typing mistake from a thing it does not know.
"""

from __future__ import annotations

import json
import re
import unicodedata
from collections.abc import Mapping, Sequence
from dataclasses import dataclass
from difflib import get_close_matches
from functools import cache, lru_cache
from importlib.resources import files
from pathlib import Path
from typing import Any

from ro_agent.config.profile import Resolved
from ro_agent.config.values import Ref

DOMAINS = ("item", "monster", "skill", "status", "map")
_IN_THE_TABLE = {"item": "item", "mob": "monster", "skill": "skill", "status": "status", "map": "map"}
_SLOTS = re.compile(r"^(.*?)\s*\[(\d)\]$")


@dataclass(frozen=True, slots=True)
class Row:
    id: int
    # The symbol: Red_Potion, PORING, AC_DOUBLE, EFST_BLESSING; the map's file name.
    aegis: str | None
    # In Traditional Chinese.
    name: str | None = None
    slots: int = 0

    @property
    def label(self) -> str:
        shown = self.name or self.aegis or str(self.id)
        return f"{shown} [{self.slots}]" if self.slots else shown

    @property
    def candidate(self) -> str:
        """Can be copied into a file as it is, in quotes."""
        return f'"{self.label} #{self.id}"' + (f"（{self.aegis}）" if self.aegis and self.name else "")


def fold(text: str) -> str:
    """Full and half width, letter case, spaces and kinds of dashes make no difference to a name."""
    text = unicodedata.normalize("NFKC", text).casefold()
    return re.sub(r"\s+", "", re.sub("[\u2010-\u2015\u2212]", "-", text))


class NoCatalog:
    """Nothing to look in: every name stays to be checked."""

    version = "none"

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        return [Resolved("unsupported") for _ in refs]


class JsonCatalog:
    def __init__(self, data: Mapping[str, Any]) -> None:
        self._version = str(data["version"])
        self._tables = {
            domain: _Table([Row(*row) for row in table["rows"]], bool(table["complete"]))
            for domain, table in data["domains"].items()
        }

    @classmethod
    def load(cls, path: Path) -> JsonCatalog:
        return cls(json.loads(path.read_text(encoding="utf-8")))

    @classmethod
    def of_the_game(cls, path: Path) -> JsonCatalog:
        """All names, from the table that lies with the game (tools/datagen/build_agent_catalog.py)."""
        return cls(_table_of_the_game(path, path.stat().st_mtime_ns))

    @classmethod
    @cache
    def demo(cls) -> JsonCatalog:
        text = files("ro_agent.config").joinpath("demo_catalog.json").read_text(encoding="utf-8")
        return cls(json.loads(text))

    @property
    def version(self) -> str:
        return self._version

    def resolve(self, domain: str, refs: Sequence[Ref]) -> list[Resolved]:
        table = self._tables.get(domain)
        return [table.resolve(ref) if table else Resolved("unsupported") for ref in refs]

    def rows(self, domain: str, ref: Ref) -> list[Row]:
        table = self._tables.get(domain)
        return table.find(ref) if table else []


@lru_cache(maxsize=1)
def _table_of_the_game(path: Path, _changed: int) -> dict[str, Any]:
    rows: dict[str, list[list[Any]]] = {domain: [] for domain in _IN_THE_TABLE.values()}
    version = ""
    for line in path.read_text(encoding="utf-8").splitlines():
        kept = line.split("\t")
        if kept[0] == "version":
            version = kept[1]
        elif (domain := _IN_THE_TABLE.get(kept[0])) == "map":
            rows["map"].append([len(rows["map"]), kept[1], kept[2] or None])
        elif domain:
            slots = int(kept[6]) if domain == "item" else 0
            rows[domain].append([int(kept[1]), kept[2] or None, kept[3] or None, slots])
    tables = {domain: {"complete": bool(found), "rows": found} for domain, found in rows.items()}
    return {"version": version, "domains": tables}


class _Table:
    def __init__(self, rows: Sequence[Row], complete: bool) -> None:
        self.complete = complete
        self.by_id = {row.id: row for row in reversed(rows)}
        self.by_name: dict[str, list[Row]] = {}
        for row in rows:
            for text in {fold(t) for t in (row.aegis, row.name) if t}:
                self.by_name.setdefault(text, []).append(row)

    def find(self, ref: Ref) -> list[Row]:
        if isinstance(ref, int):
            return [self.by_id[ref]] if ref in self.by_id else []
        if found := self.by_name.get(fold(ref)):
            return found
        if match := _SLOTS.match(unicodedata.normalize("NFKC", ref).strip()):
            return [row for row in self.by_name.get(fold(match[1]), []) if row.slots == int(match[2])]
        return []

    def resolve(self, ref: Ref) -> Resolved:
        rows = self.find(ref)
        if len({row.id for row in rows}) == 1:
            return Resolved("resolved", rows[0].id, rows[0].label)
        if rows:
            ids = tuple(sorted({row.id for row in rows}))
            return Resolved("ambiguous", candidates=tuple(row.candidate for row in rows), ids=ids)
        near = () if isinstance(ref, int) else self.near(ref)
        return Resolved("not_found" if self.complete else "unsupported", candidates=near)

    def near(self, ref: str) -> tuple[str, ...]:
        wanted = fold(ref)
        # One wrong character out of two is a likely slip; out of a longer name it takes more to be alike.
        cutoff = 0.5 if len(wanted) <= 2 else 0.6
        names = get_close_matches(wanted, self.by_name, n=3, cutoff=cutoff)
        return tuple(dict.fromkeys(row.candidate for name in names for row in self.by_name[name]))[:3]
