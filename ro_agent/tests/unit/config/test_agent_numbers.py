"""tools/datagen/list_agent_numbers.py: each number that stays in the program is of a kind that is no setting."""

from __future__ import annotations

import importlib.util
import sys
from pathlib import Path
from types import ModuleType

import pytest

TOOL = Path(__file__).parents[4] / "tools" / "datagen" / "list_agent_numbers.py"


@pytest.fixture(scope="module")
def tool() -> ModuleType:
    if not TOOL.is_file():
        pytest.skip("only in the repository")
    spec = importlib.util.spec_from_file_location("list_agent_numbers", TOOL)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def test_every_number_that_stays_has_its_reason(tool: ModuleType) -> None:
    left = [f"{n.file}:{n.line} {n.name}" for n in tool.numbers(tool.SOURCE) if tool.kind_of(n) == tool.OPEN]
    assert not left, "a player may want these otherwise: config/models.py, or say in the tool why not (265 §5.37)"


def test_a_name_in_the_tool_is_one_of_the_program(tool: ModuleType) -> None:
    known = {f"{n.file}:{n.name}" for n in tool.numbers(tool.SOURCE)}
    assert sorted(set(tool.ONES) - known) == []


def test_a_new_number_is_asked_about(tool: ModuleType, tmp_path: Path) -> None:
    (tmp_path / "behavior").mkdir()
    (tmp_path / "behavior" / "new.py").write_text(
        "# So many eggs.\nEGGS = 12\nWAIT_MS, HENS = 500, -3\nNAME = 'x'\n", encoding="utf-8"
    )
    found = {n.name: (n.value, n.remark, tool.kind_of(n)) for n in tool.numbers(tmp_path)}
    assert found["EGGS"] == ("12", "So many eggs.", tool.OPEN) and found["HENS"][2] == tool.OPEN
    assert found["WAIT_MS"][2] == tool.WAITS and "NAME" not in found
