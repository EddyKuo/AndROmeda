"""範本/全部選項.yaml, made from the models."""

from __future__ import annotations

import re
from collections.abc import Iterator
from pathlib import Path

from pydantic import BaseModel
from settings_folders import PRESETS

from ro_agent.config import book, manual, reference
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import PlanFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.validate import diff_profiles
from ro_agent.config.walk import child_hint, model_of

SPEC = manual.DOC.parents[2] / "2-dev" / "26-agent" / "265-agent-control-files.md"


def every_field() -> Iterator[tuple[type[BaseModel], str, str]]:
    """Of all that can be written in 設定.yaml: the model, the name, the description."""
    todo: list[type[BaseModel]] = [book.Book]
    seen = set()
    while todo:
        model = todo.pop()
        if model in seen or model is book.BookPlan:
            continue
        seen.add(model)
        for name, info in model.model_fields.items():
            yield model, name, info.description or ""
            for hint in (info.annotation, child_hint(info.annotation, 0)):
                if (inner := model_of(hint)) is not None:
                    todo.append(inner)


def test_every_option_is_in_it() -> None:
    text = reference.render(PRESETS)
    for model, name, description in every_field():
        assert f"{name}:" in text or f"{name}：" in text or f"{name}（" in text, (model, name)
        assert description and description[:12] in text, (model, name)
    assert PlanFile in book.Book.__mro__


def test_every_option_is_in_the_specification() -> None:
    """A name that stands for something else in another chapter is not noticed."""
    text = SPEC.read_text(encoding="utf-8")
    missing = {f"{model.__name__}.{name}" for model, name, _ in every_field() if not re.search(rf"\b{name}\b", text)}
    assert not missing, "tell of them in 265: " + ", ".join(sorted(missing))


def test_it_says_what_holds_when_nothing_is_written(tmp_path: Path) -> None:
    file = tmp_path / book.NAME

    def load(text: str) -> LoadedProfile:
        file.write_text(text, encoding="utf-8")
        return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load(None)

    all_of_it = load(reference.render(PRESETS))
    keys, _ = book.home_keys(book.read_whole(file), None)
    assert keys == book.HomeKeys()
    # Who names a map has what drops there sold (step_layers.StepLayers), and the file names the one of the presets.
    assert [diff.path for diff in diff_profiles(load("mode: active\n"), all_of_it)] == ["items.sell_whitelist"]


def test_the_lines_can_be_read() -> None:
    rows = reference.render(PRESETS).splitlines()
    assert "      return_weight_pct: 69".strip() in {row.strip() for row in rows}
    assert not [row for row in rows if row != row.rstrip()]
