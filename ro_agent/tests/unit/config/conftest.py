from __future__ import annotations

from collections.abc import Callable
from pathlib import Path

import pytest
from settings_folders import Folders

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.profile import Problem


@pytest.fixture
def folders(tmp_path: Path) -> Folders:
    return Folders(tmp_path)


@pytest.fixture(scope="session")
def demo() -> JsonCatalog:
    return JsonCatalog.demo()


@pytest.fixture
def one_problem(folders: Folders) -> Callable[[str], Problem]:
    """The only problem of a control/config.yaml with this text."""

    def find(text: str) -> Problem:
        folders.write({"control/config.yaml": text})
        problems = folders.problems()
        assert len(problems) == 1, [str(p) for p in problems]
        return problems[0]

    return find
