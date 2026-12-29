"""How tools/datagen/agent_items.py puts an item together from rAthena's files and our server's own."""

from __future__ import annotations

import importlib.util
import re
from pathlib import Path
from types import ModuleType

import pytest

DATAGEN = Path(__file__).parents[4] / "tools" / "datagen"

pytestmark = pytest.mark.skipif(not DATAGEN.is_dir(), reason="ro_agent stands without the rest of the repository")


@pytest.fixture(scope="module")
def agent_items() -> ModuleType:
    spec = importlib.util.spec_from_file_location("agent_items", DATAGEN / "agent_items.py")
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def test_a_row_of_our_own_changes_only_what_it_names(agent_items: ModuleType) -> None:
    potion = {"Id": 501, "AegisName": "Red_Potion", "Buy": 10, "Weight": 70, "Trade": {"NoDrop": True}}
    changed = agent_items.changed(potion, {"Id": 501, "Weight": 50, "Trade": {"NoStorage": True}})
    assert changed == potion | {"Weight": 50, "Trade": {"NoDrop": True, "NoStorage": True}}
    assert potion["Weight"] == 70 and potion["Trade"] == {"NoDrop": True}, "the one of rAthena is left alone"


def test_of_one_price_the_other_is_made(agent_items: ModuleType) -> None:
    asks, pays, changed = agent_items.asks, agent_items.pays, agent_items.changed
    assert [(asks(row), pays(row)) for row in ({"Buy": 11}, {"Sell": 5}, {"Buy": 9, "Sell": 1}, {})] == [
        (11, 5),
        (10, 5),
        (9, 1),
        (0, 0),
    ]
    # The new price is what counts, not half of it from the new row and half from the old one.
    both = {"Buy": 100, "Sell": 50}
    assert (asks(changed(both, {"Buy": 20})), pays(changed(both, {"Buy": 20}))) == (20, 10)
    assert (asks(changed(both, {"Sell": 3})), pays(changed(both, {"Sell": 3}))) == (6, 3)
    assert pays(both | {"Trade": {"NoSell": True}}) == 0


def test_every_generator_asks_there() -> None:
    """Else a potion that our server changes is changed in some of the tables and not in others."""
    own = [
        path.name
        for path in DATAGEN.glob("build_agent_*.py")
        if "item_db" in re.sub(r"#.*", "", path.read_text(encoding="utf-8").partition('"""\n')[2])
    ]
    assert not own
