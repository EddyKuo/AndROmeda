"""Field by field differences between something recorded and the same thing worked out again."""

from __future__ import annotations

import json
import re
from dataclasses import dataclass
from typing import Any

from pydantic import TypeAdapter

from ro_agent.engine.types import Decision, Intent
from ro_agent.telemetry.redact import ALIAS, REMOVED

_DECISION = TypeAdapter(Decision)
_INTENT = TypeAdapter(Intent)
# Written for people. Redaction may have put an alias where the replay, which has no real names, sees other words.
_TEXT_FIELDS = frozenset({"label", "reason", "file"})


@dataclass(frozen=True, slots=True)
class FieldDifference:
    # Dotted path, "intent.args.target".
    field: str
    recorded: Any
    replayed: Any


def decision_differences(recorded: Decision, replayed: Decision) -> tuple[FieldDifference, ...]:
    return _walk("", _plain(_DECISION, recorded), _plain(_DECISION, replayed))


def intent_differences(recorded: Intent, replayed: Intent) -> tuple[FieldDifference, ...]:
    return _walk("", _plain(_INTENT, recorded), _plain(_INTENT, replayed))


def _plain(adapter: TypeAdapter[Any], value: Any) -> Any:
    # Through JSON, as the recording went: tuples in args are lists there, number keys are text.
    return json.loads(json.dumps(adapter.dump_python(value, mode="json", warnings="error")))


def _walk(path: str, recorded: Any, replayed: Any) -> tuple[FieldDifference, ...]:
    if isinstance(recorded, dict) and isinstance(replayed, dict):
        found: list[FieldDifference] = []
        for key in sorted(recorded.keys() | replayed.keys()):
            found += _walk(f"{path}.{key}" if path else key, recorded.get(key), replayed.get(key))
        return tuple(found)
    if isinstance(recorded, list) and isinstance(replayed, list) and len(recorded) == len(replayed):
        return tuple(
            d for i, (a, b) in enumerate(zip(recorded, replayed, strict=True)) for d in _walk(f"{path}.{i}", a, b)
        )
    if type(recorded) is type(replayed) and recorded == replayed:
        return ()
    if recorded == REMOVED and replayed is not None:
        return ()
    if path.rpartition(".")[2] in _TEXT_FIELDS and isinstance(recorded, str) and isinstance(replayed, str):
        if _matches_but_for_aliases(recorded, replayed):
            return ()
    return (FieldDifference(path, recorded, replayed),)


def _matches_but_for_aliases(recorded: str, replayed: str) -> bool:
    if not ALIAS.search(recorded):
        return False
    return re.fullmatch(".{1,40}?".join(re.escape(part) for part in ALIAS.split(recorded)), replayed, re.S) is not None
