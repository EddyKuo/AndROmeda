"""Compares what a preset says with what was made of it, field by field."""

from __future__ import annotations

import json
from collections import defaultdict
from collections.abc import Callable, Mapping
from dataclasses import MISSING, fields, is_dataclass
from pathlib import Path
from typing import Any

PRESETS = Path(__file__).parents[3] / "presets"

Row = Mapping[str, Any]


def rows(file: str, key: str) -> list[dict[str, Any]]:
    found: list[dict[str, Any]] = json.loads((PRESETS / file).read_text(encoding="utf-8"))[key]
    return found


def plain(value: Any) -> Any:
    """As JSON would have it."""
    if is_dataclass(value) and not isinstance(value, type):
        return {f.name: plain(getattr(value, f.name)) for f in fields(value) if f.compare}
    if isinstance(value, Mapping):
        return {str(plain(key)): plain(entry) for key, entry in value.items()}
    if isinstance(value, (set, frozenset)):
        return sorted(plain(entry) for entry in value)
    return [plain(entry) for entry in value] if isinstance(value, (tuple, list)) else value


class Rows:
    """``said``: what a row says of a field, where that is more than the entry of the same name."""

    def __init__(self, kind: type, said: Mapping[str, Callable[[Row], Any]] | None = None) -> None:
        self.kind, self.said = kind, dict(said or {})
        self._columns: dict[str, list[str]] = defaultdict(list)

    def __call__(self, row: Row) -> dict[str, Any]:
        wanted = {}
        for f in fields(self.kind):
            if not f.compare:
                continue
            if f.name in self.said:
                wanted[f.name] = plain(self.said[f.name](row))
            elif f.name in row or (f.default is MISSING and f.default_factory is MISSING):
                wanted[f.name] = plain(row[f.name])
            else:
                wanted[f.name] = plain(f.default if f.default_factory is MISSING else f.default_factory())
            self._columns[f.name].append(json.dumps(wanted[f.name], sort_keys=True))
        return wanted

    def in_order(self, values: Any) -> dict[str, Any]:
        """One that is a list, without names."""
        return self(dict(zip((f.name for f in fields(self.kind)), values, strict=False)))

    def look_alike(self) -> list[tuple[str, ...]]:
        """Fields that say the same in all the rows: nobody would see it if they were mixed up."""
        same: dict[tuple[str, ...], list[str]] = defaultdict(list)
        for name, column in self._columns.items():
            same[tuple(column)].append(name)
        return [tuple(names) for names in same.values() if len(names) > 1]


def compare(where: str, made: Any, wanted: Any) -> None:
    """With the name of the field that is wrong."""
    made = plain(made)
    wrong = {key: (made.get(key), wanted[key]) for key in wanted if made.get(key) != wanted[key]}
    assert not wrong and made.keys() == wanted.keys(), (where, wrong)
