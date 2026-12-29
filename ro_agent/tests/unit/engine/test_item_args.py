"""How an operation names a stack in the bag."""

from __future__ import annotations

from pathlib import Path

import ro_agent
from ro_agent.engine.types import BagItem

STACK = BagItem(4, 501, 30, "501-0")


def test_an_operation_names_the_stack_by_place_kind_and_fingerprint() -> None:
    assert STACK.args() == {"index": 4, "item_id": 501, "fingerprint": "501-0"}
    assert STACK.args(2) == {**STACK.args(), "amount": 2}
    assert STACK.args(0)["amount"] == 0


def test_nobody_writes_it_out() -> None:
    """Whoever forgets the fingerprint sells or wears what has come to lie there meanwhile."""
    package = Path(ro_agent.__file__).parent
    places = [p for p in (package / "behavior").rglob("*.py") if '"fingerprint":' in p.read_text(encoding="utf-8")]
    assert places == []
