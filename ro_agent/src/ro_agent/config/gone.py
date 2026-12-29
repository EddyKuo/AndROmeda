"""Options that never did anything, or that had one value only, and are no more.

The player's files may still have them: they are left out with a word about it. That is no mistake.
"""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any

from ro_agent.config.profile import Problem
from ro_agent.config.tree import Map, chapter
from ro_agent.engine.types import SourceRef

_BY_CLIENT = "路線由遊戲客戶端決定"
_KEEP_GOING = "遇到時要暫停還是接著做，看意外處理（safety）的自動繼續（keep_going）"
# Section, then the way to it; and what holds instead.
OPTIONS: Mapping[str, Mapping[tuple[str, ...], str]] = {
    "config": {
        ("routing",): _BY_CLIENT,
        ("server_features", "preset"): "只是註記，要用的功能在伺服器功能（server_features）分別開啟",
        ("server_features", "boss_radar"): "這項功能沒有做",
        ("safety", "manual_takeover"): _KEEP_GOING,
        ("safety", "on_unknown_dialog"): "不認得的對話一律交給你",
        ("safety", "on_unexpected_warp"): _KEEP_GOING,
    },
    "timeouts": {("move_retry_sec",): "走路重試由遊戲客戶端決定"},
}
# Plans that came with the program and are one with another by now.
PLANS: Mapping[str, str] = {
    "單張地圖": "單地圖練功",
    **dict.fromkeys(("打寶", "穩定打寶-近戰", "穩定打寶-弓箭", "穩定打寶-魔法"), "單地圖打寶"),
}
# Whole files of a control/ folder, by their name without .yaml.
FILES: Mapping[str, str] = {"routing": _BY_CLIENT}


def drop(section: str, tree: Map) -> list[Problem]:
    """Takes them out of ``tree``."""
    told = []
    for path, instead in OPTIONS.get(section, {}).items():
        holder = tree
        for part in path[:-1]:
            holder = chapter(holder, part)
        if (entry := holder.entries.pop(path[-1], None)) is not None:
            told.append(_word(".".join(path), instead, entry.at))
    return told


def file_word(stem: str, at: SourceRef) -> Problem | None:
    return _word(f"{stem}.yaml", FILES[stem], at) if stem in FILES else None


def plan_word(name: str, at: SourceRef) -> Problem:
    return Problem(f"「{name}」現在叫「{PLANS[name]}」，用的就是它", at)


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
