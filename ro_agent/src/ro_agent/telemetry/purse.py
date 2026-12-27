"""What was put into the bank for a quest and not taken back yet, kept on disk: a new start must not forget it."""

from __future__ import annotations

import contextlib
import json
import os
from collections.abc import Callable
from pathlib import Path

FILE = "bank.json"


class PurseFile:
    """Zeny by server and character. A file that cannot be read or written counts as empty: the game goes on."""

    def __init__(self, folder: Path, server: Callable[[], str | None]) -> None:
        self._path = folder / FILE
        self._server = server
        # Asked once: the same character must not be looked for under two names.
        self._at: str | None = None

    def load(self, character: str) -> int:
        zeny = self._read().get(self._key(character), 0)
        return zeny if isinstance(zeny, int) and zeny > 0 else 0

    def save(self, character: str, zeny: int) -> None:
        all_of_it = self._read()
        all_of_it[self._key(character)] = zeny
        kept = {key: value for key, value in all_of_it.items() if value}
        fresh = self._path.with_suffix(".new")
        with contextlib.suppress(OSError):
            self._path.parent.mkdir(parents=True, exist_ok=True)
            fresh.write_text(json.dumps(kept, ensure_ascii=False), encoding="utf-8")
            os.replace(fresh, self._path)

    def _key(self, character: str) -> str:
        if self._at is None:
            self._at = self._server() or ""
        return f"{self._at}/{character}"

    def _read(self) -> dict[str, object]:
        try:
            data = json.loads(self._path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return {}
        return data if isinstance(data, dict) else {}
