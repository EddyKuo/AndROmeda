from __future__ import annotations

import json
import re
from collections.abc import Iterator
from typing import Any

import pytest

from ro_agent.config import schema

CHINESE = re.compile("[\u4e00-\u9fff]")


def test_the_checked_in_schemas_are_up_to_date() -> None:
    assert schema.stale() == [], "run: uv run python -m ro_agent.config.schema"
    assert {p.name for p in schema.SCHEMA_DIR.glob("*.json")} == {f"{name}.schema.json" for name in schema.FILES}


def properties(value: Any) -> Iterator[tuple[str, dict[str, Any]]]:
    if isinstance(value, dict):
        if isinstance(fields := value.get("properties"), dict):
            yield from fields.items()
        for item in value.values():
            yield from properties(item)


@pytest.mark.parametrize("name", list(schema.FILES))
def test_every_field_has_a_chinese_hint(name: str) -> None:
    built = json.loads(schema.render(name))
    assert built["additionalProperties"] is False
    for field, body in properties(built):
        assert CHINESE.search(body.get("description", "")), field
        assert "title" not in body, field
    for definition in built.get("$defs", {}).values():
        assert CHINESE.search(definition.get("description", "中")), "English for programmers"
