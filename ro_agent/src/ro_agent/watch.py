"""Saved is in use: looks at 設定.yaml once a second and has the settings read again when it has changed (265 §3)."""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable
from pathlib import Path

from ro_agent import policy
from ro_agent.config.profile import ConfigError

EVERY_SEC = 1.0

Stamp = tuple[int, int]


def stamp(file: Path) -> Stamp | None:
    """None: not there, as for a moment while an editor puts the new file in place."""
    try:
        now = file.stat()
    except OSError:
        return None
    return now.st_mtime_ns, now.st_size


class SettingsWatch:
    """``changed`` is called once for each change, when the file has stayed the same for one more look: an editor may
    write it in parts. What is wrong in the file is then told by whoever reads it, once for each change too."""

    def __init__(self, file: Path, plan: Callable[[], str], changed: Callable[[], None]) -> None:
        self._file, self._plan, self._changed = file, plan, changed
        # From now on: made before the settings are read for the first time, it misses nothing.
        self._seen = stamp(file)
        self._new: Stamp | None = None
        self._wanted = True
        self._task: asyncio.Task[None] | None = None

    def start(self) -> None:
        self._task = asyncio.create_task(self._run())

    async def close(self) -> None:
        if self._task is not None:
            self._task.cancel()
            with contextlib.suppress(asyncio.CancelledError):
                await self._task

    async def _run(self) -> None:
        while True:
            await asyncio.sleep(EVERY_SEC)
            await self.check()

    async def check(self) -> None:
        if self.look() and await asyncio.to_thread(self._is_wanted):
            self._changed()

    def look(self) -> bool:
        """True: changed, and settled since the last look."""
        now = stamp(self._file)
        if now is None or now == self._seen:
            self._new = None
            return False
        if now != self._new:
            self._new = now
            return False
        self._seen, self._new = now, None
        return True

    def _is_wanted(self) -> bool:
        """``auto_reload``. In a file with mistakes it cannot be read: then what it said before counts."""
        with contextlib.suppress(ConfigError):
            self._wanted = policy.read_keys(self._file, self._plan())[0].auto_reload
        return self._wanted
