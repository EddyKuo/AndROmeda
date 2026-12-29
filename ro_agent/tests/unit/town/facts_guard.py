"""Is anything out of date that is kept for a look (behavior/once.py)? With this every question is reckoned anew each
time, and compared with what was kept: as long as the things named in ``may_change`` are the same, so is the answer.

test_once.py uses it for one trip. As a plugin it does the same in any tests, and fails those where something differs:
``PYTHONPATH="src;tests/unit/town" python -m pytest -p facts_guard tests/unit/job_quest/test_ranger.py``
(The two tests of test_once.py that count how often something is reckoned fail with it, as they should.)
"""

from __future__ import annotations

from collections.abc import Iterator
from typing import Any

import pytest

from ro_agent.behavior.situation import Situation


class Checked(dict[Any, Any]):
    wrong: list[str]

    def get(self, key: Any, default: object = None) -> None:
        return None

    def __setitem__(self, key: Any, found: tuple[object, object]) -> None:
        kept = super().get(key)
        if kept is not None and kept[0] == found[0] and kept[1] != found[1]:
            self.wrong.append(f"{key.__qualname__}: {kept[1]!r} was kept, now it is {found[1]!r}")
        super().__setitem__(key, found)


def watch(monkeypatch: pytest.MonkeyPatch) -> list[str]:
    """What was found, as it is found."""
    wrong: list[str] = []
    begin = Situation.__init__

    def init(self: Situation, *args: Any, **more: Any) -> None:
        begin(self, *args, **more)
        self.known = Checked()
        self.known.wrong = wrong

    monkeypatch.setattr(Situation, "__init__", init)
    return wrong


@pytest.fixture(autouse=True)
def _nothing_is_out_of_date(monkeypatch: pytest.MonkeyPatch) -> Iterator[None]:
    """Of the plugin only: a fixture that a test file does not import is not used there."""
    wrong = watch(monkeypatch)
    yield
    assert not wrong, wrong[0]
