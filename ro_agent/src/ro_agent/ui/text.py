"""Text that is safe to draw. Names and messages come from the game and from files: never trust them."""

from __future__ import annotations

import re
import unicodedata
from collections.abc import Iterable

from rich.text import Text

UNKNOWN = "未知"
MAX_LENGTH = 400

_ESCAPES = re.compile(
    r"\x1b[P\]X^_].*?(?:\x07|\x1b\\|\x9c|$)"  # OSC, DCS and the like, with their text
    r"|(?:\x1b\[|\x9b)[0-?]*[ -/]*[@-~]?"  # CSI
    r"|\x1b[ -/]*[0-~]?",
    re.DOTALL,
)
_SPACES = re.compile(r"[\t\n\v\f\r\x85\u2028\u2029]+")

Part = str | tuple[str, str]


def clean(text: object, limit: int = MAX_LENGTH) -> str:
    """One line without escape sequences, control characters or marks that change the writing direction."""
    raw = _SPACES.sub(" ", _ESCAPES.sub("", str(text)))
    # C: control, format (bidi marks, zero width), surrogates, private use.
    kept = "".join(c for c in raw if not unicodedata.category(c).startswith("C"))
    return kept if len(kept) <= limit else kept[: limit - 1] + "…"


def line(*parts: Part) -> Text:
    """A line of cleaned parts, each a string or (string, style). Markup in them stays plain text."""
    text = Text(end="")
    for part in parts:
        if isinstance(part, tuple):
            text.append(clean(part[0]), part[1])
        else:
            text.append(clean(part))
    return text


def known(value: object | None) -> str:
    return UNKNOWN if value is None else clean(value)


def lines(rows: Iterable[Text]) -> Text:
    return Text("\n", end="").join(rows)


def duration(ms: int, tenths: bool = False) -> str:
    seconds, rest = divmod(max(ms, 0), 1000)
    text = f"{seconds // 3600:02}:{seconds // 60 % 60:02}:{seconds % 60:02}"
    return f"{text}.{rest // 100}" if tenths else text


def to_the_minute(ms: int) -> str:
    """00:08, and 100:45 after four days."""
    return duration(ms).rpartition(":")[0]
