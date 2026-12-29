"""What tools/datagen/listed_weapons.py takes to be in the hand of whoever follows a route."""

from __future__ import annotations

import importlib
import math
import sys
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest

DATAGEN = Path(__file__).parents[4] / "tools" / "datagen"

pytestmark = pytest.mark.skipif(not DATAGEN.is_dir(), reason="ro_agent stands without the rest of the repository")


@pytest.fixture
def rack(monkeypatch: pytest.MonkeyPatch) -> Any:
    monkeypatch.setattr(sys, "path", [str(DATAGEN), *sys.path])
    # Those read the files of rAthena, with a library that only the tools have.
    monkeypatch.setitem(sys.modules, "rank_hunting_spots", SimpleNamespace(World=object, body=None, is_boss=None))
    monkeypatch.setitem(sys.modules, "ground_nature", SimpleNamespace(Nature=object))
    module: Any = importlib.import_module("listed_weapons")
    made = module.Rack.__new__(module.Rack)
    # The road to it is short at 105 only: at 110 we stand on a map where the hours are reckoned worse.
    made._way = lambda way, who: {95: 5.0, 100: 90.0, 105: 60.0}.get(who, 200.0)
    return made


@pytest.mark.parametrize(
    ("level", "begins", "hours"),
    [
        # Before the third job four hours are the most, after it eighty.
        (95, 95, math.inf),
        (100, 95, math.inf),
        (105, 95, 60.0),
        # Fetched once, it is still in the hand.
        (110, 95, 60.0),
        (199, 95, 60.0),
        # Not looked for before the list says so.
        (110, 110, math.inf),
    ],
)
def test_who_has_fetched_a_weapon_keeps_it(rack: Any, level: int, begins: int, hours: float) -> None:
    assert rack._hours([{"from": begins}], 95, level, lambda at: at) == hours


def test_what_nobody_can_fetch_takes_for_ever(rack: Any) -> None:
    assert rack._hours([], 95, 150, lambda at: at) == math.inf
