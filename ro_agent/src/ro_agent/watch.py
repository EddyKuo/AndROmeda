"""Saved is in use: looks at 設定.yaml once a second and has the settings read again when it has changed (265 §3)."""

from __future__ import annotations

import asyncio
import contextlib
from collections.abc import Callable
from pathlib import Path

from ro_agent import policy
from ro_agent.config.profile import ConfigError
from ro_agent.rules.error_words import fault_text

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
    write it in parts. What is wrong in the file is then told by whoever reads it, once for each change too.
    ``tell``: an error of our own, for the player."""

    def __init__(
        self,
        file: Path,
        plan: Callable[[], str],
        changed: Callable[[], None],
        tell: Callable[[str], None] = lambda text: None,
    ) -> None:
        self._file, self._plan, self._changed, self._tell = file, plan, changed, tell
        # From now on: made before the settings are read for the first time, it misses nothing.
        self._seen = stamp(file)
        self._new: Stamp | None = None
        self._wanted = True
        self._told: str | None = None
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
            before = self._seen
            try:
                await self.check()
            except Exception as error:
                # One error, and no save would take effect any more. The same one is looked at again.
                self._seen = before
                if (why := fault_text(error)) != self._told:
                    self._told = why
                    self._tell(f"檢查設定檔有沒有改過時出錯：{why}。會再試，急的話按「重載設定」")

    async def check(self) -> None:
        if not self.look():
            return
        # Asked here and not in the thread: what it looks at changes meanwhile.
        plan = self._plan()
        if await asyncio.to_thread(self._is_wanted, plan):
            self._changed()
        self._told = None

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

    def _is_wanted(self, plan: str) -> bool:
        """``auto_reload``. In a file with mistakes it cannot be read: then what it said before counts."""
        with contextlib.suppress(ConfigError):
            self._wanted = policy.read_keys(self._file, plan)[0].auto_reload
        return self._wanted
