"""What the player allows, from 設定.yaml to the game: the file behind ``--plugin-policy`` (262 §3).

The game takes permissions and spending limits from it, looks at it once a second, and asks nothing of its own.
"""

from __future__ import annotations

import json
import os
import time
from dataclasses import dataclass
from pathlib import Path

from ro_agent.config import book
from ro_agent.config.book import HomeKeys
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.engine.ports import ProfileLoader
from ro_agent.engine.types import SourceRef
from ro_agent.rules.permissions import LABELS, REQUIRED

PLUGIN_ID = "ro-agent"
# The game looks once a second.
SEEN_SEC = 1.3
_NAMES = {label: name for name, label in LABELS.items()} | {name: name for name in LABELS}


def allowed(keys: HomeKeys, at: SourceRef | None = None) -> tuple[str, ...]:
    """All that is not denied. Raises ConfigError for a name that is none."""
    problems, denied = [], set()
    for word in keys.deny:
        name = _NAMES.get(word)
        if name is None:
            known = "、".join(label for permission, label in LABELS.items() if permission not in REQUIRED)
            problems.append(Problem(f"沒有「{word}」這一項，可以寫的有：{known}", at, "deny"))
        elif name in REQUIRED:
            problems.append(Problem(f"「{word}」不能關，沒有它就不能執行", at, "deny"))
        else:
            denied.add(name)
    if problems:
        raise ConfigError(problems)
    return tuple(name for name in LABELS if name not in denied)


def render(keys: HomeKeys, at: SourceRef | None = None) -> str:
    limits = keys.spending
    data = {
        "version": 1,
        "plugin": PLUGIN_ID,
        "source": book.NAME,
        "permissions": list(allowed(keys, at)),
        "limits": {
            "maxPerPurchase": limits.max_per_purchase or None,
            "maxTotal": limits.max_total or None,
            "minZenyLeft": limits.min_zeny_left,
        },
        "allowActive": not keys.ask_in_game,
    }
    return json.dumps(data, ensure_ascii=False, indent=1) + "\n"


def read_keys(file: Path, plan: str | None) -> tuple[HomeKeys, SourceRef | None]:
    """And where ``deny`` was written. Raises ConfigError."""
    tree = book.read_whole(file)
    keys, places = book.home_keys(tree, plan)
    return keys, places.get("deny")


def write(target: Path, settings: Path, plan: str | None) -> bool:
    """True: it is not what the game has read so far. Raises ConfigError, OSError."""
    text = render(*read_keys(settings, plan))
    try:
        if target.read_text(encoding="utf-8") == text:
            return False
    except OSError:
        pass
    target.parent.mkdir(parents=True, exist_ok=True)
    # The game never sees half of it.
    new = target.with_name(f"{target.name}.{os.getpid()}.tmp")
    try:
        new.write_text(text, encoding="utf-8", newline="\n")
        new.replace(target)
    finally:
        new.unlink(missing_ok=True)
    return True


@dataclass(frozen=True, slots=True)
class TellingLoader:
    """Loads a plan and tells the game what the player allows with it: at the start, on 重載設定 and on a change of
    plan. Only a file that is there already is kept up: without one the game was started by somebody else."""

    inner: ProfileLoader
    target: Path
    settings: Path

    def names(self) -> tuple[str, ...]:
        return self.inner.names()

    def load(self, name: str | None) -> LoadedProfile:
        profile = self.inner.load(name)
        if self.target.is_file():
            try:
                changed = write(self.target, self.settings, name)
            except OSError as error:
                text = f"寫不進 {self.target.name}（{error.strerror or type(error).__name__}）"
                raise ConfigError([Problem(text)]) from None
            if changed:
                # We are asked next whether the new settings may be used: by then the game must know what is allowed.
                time.sleep(SEEN_SEC)
        return profile
