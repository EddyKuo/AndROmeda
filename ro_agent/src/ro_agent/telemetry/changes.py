"""Frames in a replay file: the first one whole, the ones after it only as what changed (267 §6).

A bag, a skill list and the units in sight are large and mostly stay the same, ten times a second.
"""

from __future__ import annotations

import json
from collections.abc import Mapping, Sequence
from dataclasses import dataclass, fields, replace
from typing import Any, get_type_hints

from pydantic import TypeAdapter

from ro_agent.engine import types
from ro_agent.engine.types import Frame

_HINTS = get_type_hints(Frame, vars(types))
_ADAPTERS: dict[str, TypeAdapter[Any]] = {f.name: TypeAdapter(_HINTS[f.name]) for f in fields(Frame)}
# Lists whose entries keep a name of their own: only the entries that changed are written.
_KEYS = {
    "units": "key",
    "ground_items": "key",
    "hazards": "key",
    "party": "key",
    "bag": "index",
    "cart": "index",
    "skills": "skill_id",
    "quests": "quest_id",
}
_ENTRIES: dict[str, TypeAdapter[Any]] = {
    "units": TypeAdapter(tuple[types.Unit, ...]),
    "ground_items": TypeAdapter(tuple[types.GroundItem, ...]),
    "hazards": TypeAdapter(tuple[types.Hazard, ...]),
    "party": TypeAdapter(tuple[types.PartyMember, ...]),
    "bag": TypeAdapter(tuple[types.BagItem, ...]),
    "cart": TypeAdapter(tuple[types.BagItem, ...]),
    "skills": TypeAdapter(tuple[types.SkillState, ...]),
    "quests": TypeAdapter(tuple[types.Quest, ...]),
}


@dataclass(frozen=True, slots=True)
class ChangesRecord:
    # The frame just before it in the file, which it changes.
    base: int
    # Field of Frame to its new value; {"gone": [keys], "set": [entries]} for a list of which only some changed.
    frame: dict[str, Any]


def changes(before: Frame, after: Frame) -> ChangesRecord:
    changed = {}
    for name, adapter in _ADAPTERS.items():
        old, new = getattr(before, name), getattr(after, name)
        if old != new:
            part = _part(name, old, new)
            changed[name] = adapter.dump_python(new, mode="json", warnings="error") if part is None else part
    return ChangesRecord(before.index, changed)


def _part(name: str, old: Sequence[Any] | None, new: Sequence[Any] | None) -> dict[str, Any] | None:
    key = _KEYS.get(name)
    if key is None or not old or not new:
        return None
    was = {getattr(entry, key): entry for entry in old}
    kept = {getattr(entry, key) for entry in new}
    if len(was) != len(old) or len(kept) != len(new):
        return None
    gone = [k for k in was if k not in kept]
    entries = tuple(entry for entry in new if was.get(getattr(entry, key)) != entry)
    # A rule may take the first of a list, so a list that was put in another order is written whole.
    if _merge(key, old, gone, entries) != tuple(new):
        return None
    return {"gone": gone, "set": _ENTRIES[name].dump_python(entries, mode="json", warnings="error")}


def _merge(key: str, old: Sequence[Any], gone: Sequence[Any], entries: Sequence[Any]) -> tuple[Any, ...]:
    merged = {getattr(entry, key): entry for entry in old}
    for k in gone:
        del merged[k]
    merged.update((getattr(entry, key), entry) for entry in entries)
    return tuple(merged.values())


def apply(before: Frame, record: ChangesRecord) -> Frame:
    """Raises ValueError, KeyError or TypeError when the record does not fit."""
    if record.base != before.index:
        raise ValueError(f"第 {record.base} 格不在它前面")
    new: dict[str, Any] = {}
    for name, value in record.frame.items():
        old = getattr(before, name) if name in _KEYS else None
        if old is not None and isinstance(value, Mapping):
            new[name] = _merge(_KEYS[name], old, value["gone"], _read(_ENTRIES[name], value["set"]))
        else:
            new[name] = _read(_ADAPTERS[name], value)
    return replace(before, **new)


def _read(adapter: TypeAdapter[Any], value: Any) -> Any:
    # As JSON: only then does strict reading take a list for a tuple.
    return adapter.validate_json(json.dumps(value), strict=True)
