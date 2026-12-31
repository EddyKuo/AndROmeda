"""Writes the tables of ro_agent/src/ro_agent/rules/tables: JSON that Git can compare line by line."""

from __future__ import annotations

import json
import textwrap
from collections.abc import Mapping, Sequence
from pathlib import Path
from typing import Any

TABLES = Path(__file__).resolve().parents[2] / "ro_agent" / "src" / "ro_agent" / "rules" / "tables"
WIDTH = 116


def table(generator: str, parts: Mapping[str, Any]) -> str:
    """The whole file. Each part is a mapping or a list: rows that hold more than one value stand on a line each, single
    values are filled up to the width. A tuple becomes a list, and a number as key a string: the module that reads the
    table makes them what they were."""
    made = f"Made by tools/datagen/{Path(generator).name}. Not to be changed by hand."
    return (
        "{\n"
        + ",\n".join([f'"made": {_text(made)}', *(f"{_text(name)}: {_part(it)}" for name, it in parts.items())])
        + "\n}\n"
    )


def _part(it: Any) -> str:
    if isinstance(it, Mapping):
        rows, ends = [f"{_text(str(key))}: {_text(value)}" for key, value in it.items()], "{}"
        long = any(_is_row(value) for value in it.values())
    elif isinstance(it, Sequence) and not isinstance(it, str):
        rows, ends = [_text(value) for value in it], "[]"
        long = any(_is_row(value) for value in it)
    else:
        return _text(it)
    if not rows:
        return ends
    return f"{ends[0]}\n{',\n'.join(rows) if long else _filled(rows)}\n{ends[1]}"


def _is_row(value: Any) -> bool:
    return isinstance(value, Mapping | Sequence) and not isinstance(value, str)


def _filled(rows: Sequence[str]) -> str:
    """As many to a line as there is room for."""
    # A space inside of a value is no place to break the line.
    text = textwrap.fill(
        ", ".join(row.replace(" ", "\0") for row in rows), WIDTH, break_on_hyphens=False, break_long_words=False
    )
    return text.replace("\0", " ")


def _text(value: Any) -> str:
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"))
