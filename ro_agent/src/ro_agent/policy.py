"""What the player allows, from 設定.yaml to the game: the file behind ``--plugin-policy`` (262 §3).

The game takes permissions and spending limits from it, looks at it once a second, and asks nothing of its own.
"""

from __future__ import annotations

import json
import threading
import time
from dataclasses import dataclass, field
from pathlib import Path

from ro_agent import PLUGIN_ID
from ro_agent.config import book, denied
from ro_agent.config.book import HomeKeys
from ro_agent.config.denied import Places
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.ports import ProfileLoader
from ro_agent.rules.error_words import error_text
from ro_agent.rules.permissions import LABELS
from ro_agent.whole_file import write_whole

# The game looks once a second.
SEEN_SEC = 1.3


def allowed(keys: HomeKeys, places: Places | None = None) -> tuple[str, ...]:
    """All that is not denied. Raises ConfigError for a name that is none."""
    without = denied.read(keys, places)
    return tuple(name for name in LABELS if name not in without)


def render(keys: HomeKeys, places: Places | None = None) -> str:
    limits = keys.spending
    data = {
        "version": 1,
        "plugin": PLUGIN_ID,
        "source": book.NAME,
        "permissions": list(allowed(keys, places)),
        "limits": {
            "maxPerPurchase": limits.max_per_purchase or None,
            "maxTotal": limits.max_total or None,
            "minZenyLeft": limits.min_zeny_left,
        },
        "allowActive": not keys.ask_in_game,
    }
    return json.dumps(data, ensure_ascii=False, indent=1) + "\n"


def read_keys(file: Path, plan: str | None) -> tuple[HomeKeys, Places]:
    """And where each was written. ``plan`` may be a step of one. Raises ConfigError."""
    return book.home_keys(book.read_whole(file), plan)


def write(target: Path, settings: Path, plan: str | None) -> bool:
    """True: it is not what the game has read so far. Raises ConfigError, OSError."""
    return _put(target, render(*read_keys(settings, plan)))


def _put(target: Path, text: str) -> bool:
    try:
        if target.read_text(encoding="utf-8") == text:
            return False
    except OSError:
        pass
    write_whole(target, text)
    return True


@dataclass(slots=True)
class TellingLoader:
    """Loads a plan and tells the game what the player allows with it: at the start, on 重載設定 and on a change of
    plan. Only a file that is there already is kept up: without one the game was started by somebody else.

    The engine does not wait for a load when it wants another one, and the thread of the older goes on. What that one
    brings is thrown away, so it must not tell the game anything either.

    What was told for settings that are given up later is taken back by ``put_back``. The text is kept for that: the
    player's file may say something else by then."""

    inner: ProfileLoader
    target: Path
    settings: Path
    _asked: int = field(default=0, init=False)
    # What the game was told last, and what holds for the settings in use. None: nothing yet.
    _told: str | None = field(default=None, init=False, repr=False)
    _in_use: str | None = field(default=None, init=False, repr=False)
    _lock: threading.Lock = field(default_factory=threading.Lock, init=False, repr=False)

    def names(self) -> tuple[str, ...]:
        return self.inner.names()

    def load(self, name: str | None) -> LoadedProfile:
        with self._lock:
            self._asked += 1
            turn = self._asked
        profile = self.inner.load(name)
        if self.target.is_file():
            try:
                with self._lock:
                    changed = turn == self._asked and self._tell(render(*read_keys(self.settings, name)))
            except OSError as error:
                text = f"寫不進 {self.target.name}（{error_text(error)}）"
                raise ConfigError([Problem(text)]) from None
            if changed:
                # We are asked next whether the new settings may be used: by then the game must know what is allowed.
                time.sleep(SEEN_SEC)
        return profile

    def _tell(self, text: str) -> bool:
        changed = _put(self.target, text)
        self._told = text
        if self._in_use is None:
            # The first ones are those the run begins with.
            self._in_use = text
        return changed

    def used(self) -> None:
        with self._lock:
            self._in_use = self._told

    def put_back(self) -> None:
        with self._lock:
            if self._in_use is not None and self._told != self._in_use and self.target.is_file():
                self._tell(self._in_use)
