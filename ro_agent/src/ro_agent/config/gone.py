"""Options that never did anything, or that had one value only, and are no more.

The player's files may still have them: they are left out with a word about it. That is no mistake.
"""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any

from ro_agent.config.profile import Problem
from ro_agent.config.yaml_reader import Map
from ro_agent.engine.types import SourceRef

_BY_CLIENT = "路線由遊戲客戶端決定"
_KEEP_GOING = "遇到時要暫停還是接著做，看 safety 的 keep_going"
# Section, then the way to it; and what holds instead.
OPTIONS: Mapping[str, Mapping[tuple[str, ...], str]] = {
    "config": {
        ("routing",): _BY_CLIENT,
        ("server_features", "preset"): "只是註記，要用的功能在 server_features 分別開啟",
        ("server_features", "boss_radar"): "這項功能沒有做",
        ("safety", "manual_takeover"): _KEEP_GOING,
        ("safety", "on_unknown_dialog"): "不認得的對話一律交給你",
        ("safety", "on_unexpected_warp"): _KEEP_GOING,
    },
    "timeouts": {("move_retry_sec",): "走路重試由遊戲客戶端決定"},
}
# Whole files of a control/ folder, by their name without .yaml.
FILES: Mapping[str, str] = {"routing": _BY_CLIENT}


def drop(section: str, tree: Map) -> list[Problem]:
    """Takes them out of ``tree``."""
    told = []
    for path, instead in OPTIONS.get(section, {}).items():
        holder: Any = tree
        for part in path[:-1]:
            entry = holder.entries.get(part)
            holder = entry.value if entry is not None and isinstance(entry.value, Map) else Map({}, tree.at)
        if (entry := holder.entries.pop(path[-1], None)) is not None:
            told.append(_word(".".join(path), instead, entry.at))
    return told


def file_word(stem: str, at: SourceRef) -> Problem | None:
    return _word(f"{stem}.yaml", FILES[stem], at) if stem in FILES else None


def without(settings: Mapping[str, Any]) -> dict[str, Any]:
    """The settings of an old recording."""
    kept = {section: value for section, value in settings.items() if section not in FILES}
    for section, paths in OPTIONS.items():
        for path in paths:
            kept = _leave_out(kept, (section, *path))
    return kept


def _leave_out(data: Mapping[str, Any], path: tuple[str, ...]) -> dict[str, Any]:
    name, *rest = path
    if name not in data:
        return dict(data)
    if not rest:
        return {key: value for key, value in data.items() if key != name}
    return {**data, name: _leave_out(data[name], tuple(rest))}


def _word(name: str, instead: str, at: SourceRef) -> Problem:
    return Problem(f"「{name}」已經沒有這個選項，可以刪掉：{instead}", at)
