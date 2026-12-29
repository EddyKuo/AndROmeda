"""The settings in use as a flat list, with the file and line of each, for the console."""

from __future__ import annotations

import re
from collections.abc import Iterator
from typing import Any

from pydantic import BaseModel

from ro_agent.config import titles
from ro_agent.config.auto_use import NAME
from ro_agent.config.in_force import Line, lines
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.validate import IDENTITY, text_of
from ro_agent.config.walk import Path, child_hint, model_of
from ro_agent.engine.play import SettingRow

# The group that comes first: the rules in force, as they would be written.
IN_FORCE = "自動使用"
# Lists as short as this are one value; longer ones are opened up, like those of rules.
MOST_CELLS = 60
_STATE = re.compile(r"\bEFST_\w+")


def setting_rows(profile: LoadedProfile) -> tuple[SettingRow, ...]:
    """In the order of the settings. Secrets are not among them: accounts are read elsewhere (config.credentials)."""
    data = profile.settings.model_dump()
    data["config"].pop(NAME, None)
    told = enumerate(lines(profile), 1)
    first = (SettingRow((IN_FORCE, f"第 {n} 條"), each.said, each.source, _in_the_file(each)) for n, each in told)
    return (*first, *_walk(profile, data, type(profile.settings), (), (), ""))


def _in_the_file(rule: Line) -> str:
    """How the player changes one of them."""
    note = f"{rule.note}。" if rule.note else ""
    return f"{note}在「設定.yaml」的 {NAME} 寫成 {rule.text}。你寫的排在內建的前面"


def _walk(
    profile: LoadedProfile, value: Any, hint: Any, path: Path, shown: tuple[str, ...], about: str
) -> Iterator[SettingRow]:
    if isinstance(value, dict) and value:
        children: list[tuple[str | int, Any]] = list(value.items())
    elif isinstance(value, list) and value and (isinstance(value[0], dict) or len(str(value)) > MOST_CELLS):
        children = list(enumerate(value))
    else:
        source = profile.sources.get(LoadedProfile.path_of(*path)) or _written_above(profile, path)
        # The main part of the settings needs no name of its own.
        told = titles.meaning(_with_names(profile, text_of(value) or "") or "（沒有）", about)
        yield SettingRow(shown[1:] if path[0] == "config" else shown, told, source, about)
        return
    owner = model_of(hint)
    for key, child in children:
        info = None if owner is None else owner.model_fields.get(str(key))
        told = about if info is None else info.description or ""
        yield from _walk(profile, child, child_hint(hint, key), (*path, key), (*shown, _part(key, child, owner)), told)


def _with_names(profile: LoadedProfile, text: str) -> str:
    """Our own files call the states of the newest jobs by their code: the name of the game beside it."""

    def named(found: re.Match[str]) -> str:
        name = profile.names.label("status", found[0])
        return found[0] if name == found[0] else f"{name}（{found[0]}）"

    return _STATE.sub(named, text)


def _part(part: str | int, value: Any, owner: type[BaseModel] | None) -> str:
    if not isinstance(part, int):
        return part if owner is None else titles.told(part, owner.__name__)
    name = next((str(value[key]) for key in IDENTITY if value.get(key)), "") if isinstance(value, dict) else ""
    return f"第 {part + 1} 條{f' {name}' if name else ''}"


def _written_above(profile: LoadedProfile, path: Path) -> Any:
    """A value inside a list or a table that was written as one has the place of that."""
    for depth in range(len(path) - 1, 1, -1):
        if (found := profile.sources.get(LoadedProfile.path_of(*path[:depth]))) is not None:
            return found if any(isinstance(part, int) for part in path[depth:]) else None
    return None
