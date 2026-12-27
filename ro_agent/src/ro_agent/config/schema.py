"""Writes ``schemas/*.schema.json`` from the models, for hints and checks in an editor (265 §6.1).

    uv run python -m ro_agent.config.schema          write them
    uv run python -m ro_agent.config.schema --check  only tell whether they are up to date

The program itself checks files with the models, never with these.
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
from typing import Any

from pydantic import BaseModel

from ro_agent.config.book import Book
from ro_agent.config.models import (
    ConfigFile,
    EncounterFile,
    ItemsFile,
    JobFile,
    MonstersFile,
    PlanFile,
    TimeoutsFile,
)

SCHEMA_DIR = Path(__file__).parents[3] / "schemas"
FILES: dict[str, tuple[type[BaseModel], str]] = {
    "settings": (Book, "ro-agent 設定.yaml：全部的設定都在這一個檔案"),
    "plan": (PlanFile, "ro-agent 方案，一個方案一個檔案"),
    "config": (ConfigFile, "ro-agent 主設定檔 config.yaml"),
    "job": (JobFile, "ro-agent 職業打法檔 jobs/*.yaml"),
    "monsters": (MonstersFile, "ro-agent 怪物設定 monsters.yaml"),
    "items": (ItemsFile, "ro-agent 物品設定 items.yaml"),
    "timeouts": (TimeoutsFile, "ro-agent 動作節奏設定 timeouts.yaml"),
    "encounter": (EncounterFile, "ro-agent 首領戰設定 encounters/*.yaml"),
}


def build(model: type[BaseModel], title: str) -> dict[str, Any]:
    schema = model.model_json_schema()
    for definition in schema.get("$defs", {}).values():
        _drop_code_words(definition)
    _drop_code_words(schema)
    return {"$schema": "https://json-schema.org/draft/2020-12/schema", "title": title, **schema}


def _drop_code_words(model: dict[str, Any]) -> None:
    """The titles and the models' docstrings are English words for programmers, not hints for players."""
    model.pop("title", None)
    model.pop("description", None)
    for field in model.get("properties", {}).values():
        field.pop("title", None)
    for arm in model.get("anyOf", []):
        _drop_code_words(arm)


def render(name: str) -> str:
    return json.dumps(build(*FILES[name]), ensure_ascii=False, indent=2) + "\n"


def stale(folder: Path = SCHEMA_DIR) -> list[str]:
    """The schemas that are missing or not what the models say now."""
    wrong = []
    for name in FILES:
        path = folder / f"{name}.schema.json"
        if not path.is_file() or path.read_text(encoding="utf-8") != render(name):
            wrong.append(path.name)
    return wrong


def write(folder: Path = SCHEMA_DIR) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    for name in FILES:
        (folder / f"{name}.schema.json").write_text(render(name), encoding="utf-8", newline="\n")


def main() -> int:
    parser = argparse.ArgumentParser(description="Writes schemas/*.schema.json")
    parser.add_argument("--check", action="store_true")
    if parser.parse_args().check:
        wrong = stale()
        print("up to date" if not wrong else f"stale: {', '.join(wrong)}")
        return 1 if wrong else 0
    write()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
