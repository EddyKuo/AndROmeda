from __future__ import annotations

import pytest
from rich.cells import cell_len
from rich.segment import Segment
from test_ui_dashboard import console
from textual.color import Color
from ui_demo import demo_view

from ro_agent.ui import cells


@pytest.mark.parametrize(
    ("text", "shown"),
    [
        ("二連矢 Lv10 → 長老樹精", "二連矢 Lv10 ► 長老樹精"),
        ("▶ 進行中 ●••", "► 進行中 ***"),
        ("Ⅱ★δ", "2*?"),
        ("─━▁█│【】×°「」", "─━▁█│【】×°「」"),
    ],
)
def test_the_same_meaning_in_as_many_cells(text: str, shown: str) -> None:
    (segment,) = cells.OneCell().apply([Segment(text)], Color(0, 0, 0))
    assert segment.text == shown and cell_len(shown) == cell_len(text)


async def test_only_where_the_console_needs_it(monkeypatch: pytest.MonkeyPatch) -> None:
    async with console(demo_view()) as c:
        assert "Lv10 → 長老樹精" in c.text
    monkeypatch.setattr(cells, "draws_wide", lambda: True)
    async with console(demo_view()) as c:
        assert "Lv10 ► 長老樹精" in c.text and "→" not in c.text
