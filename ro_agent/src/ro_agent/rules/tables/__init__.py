"""The numbers of the game that tools/datagen/build_agent_*.py take out of the databases, as JSON files in this folder.
What a table is called and what its columns mean stands in the module beside it: ``rules/worth_table.py`` for
``worth.json``. Nobody else reads these files, and nobody changes them by hand."""

from __future__ import annotations

import json
from importlib.resources import files
from typing import Any


def read(name: str) -> dict[str, Any]:
    text = files("ro_agent.rules.tables").joinpath(f"{name}.json").read_text(encoding="utf-8")
    found: dict[str, Any] = json.loads(text)
    return found
