"""What must outlive the program, by character: one small file for each (behavior/keeping.py says what is in it).

Every window of the game has an agent of its own, and all of them share the folder. With one file for all characters
each of them wrote back what it had read a moment before, and a file that was busy for that moment was written anew with
one character in it.
"""

from __future__ import annotations

import json
import os
import re
import time
from collections.abc import Callable, Mapping
from hashlib import sha256
from pathlib import Path
from typing import Any

from ro_agent.whole_file import write_whole

FOLDER = "characters"
# Until 2026-12-28 there were two files for all characters, by "server/character". They are read, never written.
OLD_ZENY, OLD_DEEDS = "bank.json", "eden.json"
# For so long the client may not have told its server's name yet. After that it does not tell it at all.
NAMELESS_MS = 60_000
_NOT_IN_A_NAME = re.compile(r'[\x00-\x1f<>:"/\\|?* ]+')


class CharacterFiles:
    def __init__(
        self, folder: Path, server: Callable[[], str | None], wall_ms: Callable[[], int] | None = None
    ) -> None:
        self._folder = folder
        self._server = server
        self.wall_ms = wall_ms or (lambda: time.time_ns() // 1_000_000)
        # The same character must not be looked for under two names.
        self._at: str | None = None
        self._asked_ms: int | None = None

    def load(self, character: str) -> dict[str, Any] | None:
        """Empty: nothing has been written down. None: it cannot be read now, and nothing may be written over it."""
        if (server := self._name_of_server()) is None:
            return None
        path = self.path(server, character)
        try:
            row = json.loads(path.read_text(encoding="utf-8"))
        except FileNotFoundError:
            return self._from_before(f"{server}/{character}")
        except OSError:
            return None
        except ValueError:
            row = None
        if isinstance(row, dict):
            return row
        try:
            # For whoever wants to know what was in it.
            os.replace(path, path.with_name(f"{path.name}.bad"))
        except OSError:
            return None
        return {}

    def save(self, character: str, row: Mapping[str, Any]) -> bool:
        """False: try again. What was there before is still there."""
        if (server := self._name_of_server()) is None:
            return False
        path = self.path(server, character)
        text = json.dumps({"server": server, "character": character, **row}, ensure_ascii=False, indent=1)
        try:
            write_whole(path, text)
        except OSError:
            return False
        return True

    def path(self, server: str, character: str) -> Path:
        """To be recognised by people, and with what tells two of them apart whose names look the same in a folder."""
        told = "_".join(_NOT_IN_A_NAME.sub("_", part) for part in (server, character) if part)
        return self._folder / FOLDER / f"{told}-{sha256(f'{server}/{character}'.encode()).hexdigest()[:8]}.json"

    def _name_of_server(self) -> str | None:
        if self._at is None:
            now = self.wall_ms()
            self._asked_ms = now if self._asked_ms is None else self._asked_ms
            if (name := self._server()) or now - self._asked_ms >= NAMELESS_MS:
                self._at = name or ""
        return self._at

    def _from_before(self, key: str) -> dict[str, Any] | None:
        row: dict[str, Any] = {}
        for file in (OLD_DEEDS, OLD_ZENY):
            try:
                everybody = json.loads((self._folder / file).read_text(encoding="utf-8"))
            except (FileNotFoundError, ValueError):
                continue
            except OSError:
                return None
            ours = everybody.get(key) if isinstance(everybody, dict) else None
            if file == OLD_DEEDS and isinstance(ours, dict):
                row |= ours
            elif file == OLD_ZENY and isinstance(ours, int):
                row["banked"] = ours
        return row
