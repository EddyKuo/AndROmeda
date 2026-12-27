"""How far a skill reaches, as tools/datagen/build_agent_catalog.py reads it from the server's skill list."""

from __future__ import annotations

import importlib.util
from pathlib import Path
from types import ModuleType

import pytest

TOOL = Path(__file__).parents[4] / "tools" / "datagen" / "build_agent_catalog.py"


@pytest.mark.parametrize(
    ("text", "cells"),
    [
        ("    SplashArea: 3", [3]),
        # Storm Gust: a square of 4 to each side, and each of its cells hits 1 around.
        ("    Unit:\n      Id: Dummyskill\n      Layout: 4\n      Range: 1", [5]),
        # A layout for each level, one range for all.
        (
            "    Unit:\n      Layout:\n        - Level: 1\n          Size: 6\n        - Level: 2\n          Size: 7\n"
            "      Range: 1",
            [7, 8],
        ),
        ("    Unit:\n      Id: Cross_Rain\n      Range:\n        - Level: 1\n          Size: 1", [1]),
        # A layout of its own form: how far it reaches is not said.
        ("    Unit:\n      Layout: -1\n      Range: 2", [2]),
        # Its splash is said outright: where the pieces fall is not what one of them hits.
        ("    SplashArea: 3\n    Unit:\n      Layout: 9\n      Range: 3", [3]),
        # How far it can be cast is another field.
        ("    Range: 9", []),
    ],
)
def test_the_reach_of_a_skill(text: str, cells: list[int]) -> None:
    assert _tool().splash_of(text.splitlines()) == cells


def test_an_enum_counts_the_names_it_leaves_out(tmp_path: Path) -> None:
    # A name without the prefix takes a number too: Soul Collect was read as 1052, one too low.
    header = tmp_path / "status.hpp"
    header.write_text(
        "enum efst_type : int16 {\n\tEFST_BLANK = -1,\n\tEFST_PROVOKE, // 0\n\tEFST_GRAVITYCONTROL = 1050,\n"
        "\tXXX_EFST_WORLDSTORE_ACTIVE,\n\tEFST_SENDCOMPLETE,\n/* gone */\n\tEFST_SOULCOLLECT,\n\tEFST_LAST\n};\n",
        encoding="utf-8",
    )
    assert _tool().enum_values(header, "enum efst_type", "EFST_") == {
        "EFST_BLANK": -1,
        "EFST_PROVOKE": 0,
        "EFST_GRAVITYCONTROL": 1050,
        "EFST_SENDCOMPLETE": 1052,
        "EFST_SOULCOLLECT": 1053,
        "EFST_LAST": 1054,
    }


def _tool() -> ModuleType:
    if not TOOL.is_file():
        pytest.skip("the tools are not here")
    spec = importlib.util.spec_from_file_location("build_agent_catalog", TOOL)
    assert spec is not None and spec.loader is not None
    tool = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(tool)
    return tool
