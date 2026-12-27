"""Shared by the tests of the settings. Not in conftest.py, so that it has a name to import."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import Catalog, ConfigError, Problem

ROOT = Path(__file__).parents[3]
PRESETS = ROOT / "presets"

Files = dict[str, str]


class Folders:
    """A small presets folder and a player's folder made from text."""

    def __init__(self, root: Path) -> None:
        self.root = root
        self.presets = root / "presets"
        self.own = root / "own"
        (self.presets / "control").mkdir(parents=True)
        self.own.mkdir()

    def write(self, files: Files) -> None:
        """``presets/...`` goes to the presets, everything else to the player's folder."""
        for name, text in files.items():
            path = self.root / name if name.startswith("presets/") else self.own / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")

    def loader(self, catalog: Catalog | None = None) -> FileProfileLoader:
        return FileProfileLoader(self.presets, self.own, catalog or JsonCatalog.demo())

    def problems(self, name: str | None = None, catalog: Catalog | None = None) -> list[Problem]:
        with pytest.raises(ConfigError) as caught:
            self.loader(catalog).load(name)
        return list(caught.value.problems)
