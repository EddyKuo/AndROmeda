"""Characters that an old Windows console with a Chinese font draws two cells wide, and everybody else one.

Textual reckons with one, so a line with such a character is a cell too long there: it runs over the edge, and at the
bottom the whole screen moves up. In such a console, and only there, others of the same meaning take their place.
"""

from __future__ import annotations

import sys
import unicodedata
from functools import cache, lru_cache

from rich.color import Color as RichColor
from rich.segment import Segment
from rich.style import Style
from textual.color import Color
from textual.filter import LineFilter

_STAND_INS = str.maketrans(
    {
        **dict(zip("→←↑↓▶◀▲▼", "►◄▴▾►◄▴▾", strict=True)),
        **dict.fromkeys("●•■◆★☆※○□◇", "*"),
        **dict.fromkeys("…‧", "·"),
        **dict.fromkeys("–—―", "-"),
        **dict(zip("‘’“”αβγⅠⅡⅢⅣⅤ①②③℃", "''\"\"abg1234512" + "3C", strict=True)),
    }
)


@cache
def draws_wide() -> bool:
    """Tries it on the console, at the cursor, so call it before the screen is set up. False where it cannot be told."""
    if sys.platform != "win32":
        return False
    import ctypes
    from ctypes import wintypes

    class Info(ctypes.Structure):
        _fields_ = (
            ("size", wintypes._COORD),
            ("cursor", wintypes._COORD),
            ("attributes", wintypes.WORD),
            ("window", wintypes.SMALL_RECT),
            ("largest", wintypes._COORD),
        )

    kernel = ctypes.WinDLL("kernel32")
    kernel.GetStdHandle.restype = wintypes.HANDLE
    output = wintypes.HANDLE(kernel.GetStdHandle(-11))
    before, after, written = Info(), Info(), wintypes.DWORD()
    if not kernel.GetConsoleScreenBufferInfo(output, ctypes.byref(before)):
        return False
    kernel.WriteConsoleW(output, "→", 1, ctypes.byref(written), None)
    kernel.GetConsoleScreenBufferInfo(output, ctypes.byref(after))
    kernel.SetConsoleCursorPosition(output, before.cursor)
    kernel.WriteConsoleW(output, "  ", 2, ctypes.byref(written), None)
    kernel.SetConsoleCursorPosition(output, before.cursor)
    return bool(after.cursor.X - before.cursor.X == 2)


# Numbers change all the time: not all that was ever shown.
@lru_cache(4_096)
def _in_one_cell(text: str) -> str:
    text = text.translate(_STAND_INS)
    return "".join("?" if _doubtful(char) else char for char in text)


def _doubtful(char: str) -> bool:
    # Lines, bars and blocks (2500 to 259F) are one cell wide in every console, and so is all of Latin-1.
    return char >= "Α" and not "\u2500" <= char <= "\u259f" and unicodedata.east_asian_width(char) == "A"


class OneCell(LineFilter):
    def apply(self, segments: list[Segment], background: Color) -> list[Segment]:
        return [
            segment if segment.text.isascii() else Segment(_in_one_cell(segment.text), segment.style, segment.control)
            for segment in segments
        ]


class ThinInk(LineFilter):
    """With sixteen colours bold black is drawn as grey, which can hardly be read on a filled ground."""

    def apply(self, segments: list[Segment], background: Color) -> list[Segment]:
        return [
            Segment(segment.text, segment.style + _THIN, segment.control)
            if segment.style is not None and segment.style.bold and _is_black(segment.style.color)
            else segment
            for segment in segments
        ]


_THIN = Style(bold=False)


def _is_black(colour: RichColor | None) -> bool:
    return colour is not None and colour.triplet is not None and max(colour.triplet) < 0x30


def filters(colours: str | None) -> list[LineFilter]:
    found: list[LineFilter] = [OneCell()] if draws_wide() else []
    return [*found, ThinInk()] if colours in ("standard", "windows") else found
