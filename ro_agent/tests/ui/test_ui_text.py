from __future__ import annotations

import pytest

from ro_agent.ui.text import MAX_LENGTH, clean, duration, line


@pytest.mark.parametrize(
    ("raw", "shown"),
    [
        ("[red]x[/red]\x1b[2J", "[red]x[/red]"),
        ("\x1b]0;title\x07波利", "波利"),
        ("\x1b]8;;http://x\x1b\\link\x1b]8;;\x1b\\", "link"),
        ("\x9b31mred", "red"),
        ("a\nb\r\nc\td", "a b c d"),
        ("a\x00\x08\x7fb", "ab"),
        ("abc\u202edef\u200b", "abcdef"),
        ("bad\ud800", "bad"),
        ("unfinished\x1b[", "unfinished"),
        ("unfinished\x1b]0;x", "unfinished"),
        ("\x1b", ""),
    ],
)
def test_clean(raw: str, shown: str) -> None:
    assert clean(raw) == shown


def test_clean_bounds_the_length() -> None:
    assert len(clean("長" * 5000)) == MAX_LENGTH


def test_markup_stays_text() -> None:
    text = line(("[bold]a", "red"), "[/]")
    assert text.plain == "[bold]a[/]"


def test_duration() -> None:
    assert duration(492_000) == "00:08:12"
    assert duration(3_050, tenths=True) == "00:00:03.0"
