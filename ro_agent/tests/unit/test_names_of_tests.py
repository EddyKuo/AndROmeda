"""pytest imports a test file by its bare name. Two of the same name run alone, and break off the run that has both."""

from __future__ import annotations

from collections import defaultdict
from pathlib import Path


def test_no_two_test_files_have_one_name() -> None:
    folder = Path(__file__).parents[1]
    named: dict[str, list[str]] = defaultdict(list)
    for path in folder.rglob("test_*.py"):
        named[path.name].append(path.relative_to(folder).as_posix())
    assert not {name: paths for name, paths in named.items() if len(paths) > 1}
