"""The settings in use as a flat list, with the file and line of each, for the console."""

from __future__ import annotations

from collections.abc import Iterator
from typing import Any

from ro_agent.config.auto_use import NAME
from ro_agent.config.in_force import lines
from ro_agent.config.models import ConfigFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.validate import IDENTITY, text_of
from ro_agent.config.walk import Path, child_hint, model_of
from ro_agent.engine.play import SettingRow

# The group that comes first: the rules in force, as they would be written.
IN_FORCE = "自動使用"
# Lists as short as this are one value; longer ones are opened up, like those of rules.
MOST_CELLS = 60


def setting_rows(profile: LoadedProfile) -> tuple[SettingRow, ...]:
    """In the order of the settings. Secrets are not among them: accounts are read elsewhere (config.credentials)."""
    data = profile.settings.model_dump()
    data["config"].pop(NAME, None)
    about = ConfigFile.model_fields[NAME].description or ""
    told = enumerate(lines(profile), 1)
    first = (SettingRow((IN_FORCE, f"第 {n} 條"), each.text, each.source, about) for n, each in told)
    return (*first, *_walk(profile, data, type(profile.settings), (), (), ""))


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
        yield SettingRow(shown[1:] if path[0] == "config" else shown, text_of(value) or "（沒有）", source, about)
        return
    owner = model_of(hint)
    for key, child in children:
        info = None if owner is None else owner.model_fields.get(str(key))
        told = about if info is None else info.description or ""
        yield from _walk(profile, child, child_hint(hint, key), (*path, key), (*shown, _part(key, child)), told)


def _part(part: str | int, value: Any) -> str:
    if not isinstance(part, int):
        return str(part)
    name = next((str(value[key]) for key in IDENTITY if value.get(key)), "") if isinstance(value, dict) else ""
    return f"第 {part + 1} 條{f' {name}' if name else ''}"


def _written_above(profile: LoadedProfile, path: Path) -> Any:
    """A value inside a list or a table that was written as one has the place of that."""
    for depth in range(len(path) - 1, 1, -1):
        if (found := profile.sources.get(LoadedProfile.path_of(*path[:depth]))) is not None:
            return found if any(isinstance(part, int) for part in path[depth:]) else None
    return None
