"""The strokes that the console is drawn with: rows of words, gauges, small charts, the heads of the cards.

They know the colours of the theme (ui.look) and nothing of the run. Colour is never the only sign: whatever has one
also says it in a word, a number or a mark (NO_COLOR, old consoles). Only characters that the usual fonts of a Windows
terminal have, each as wide as Textual reckons.
"""

from __future__ import annotations

import re
from collections.abc import Iterable, Sequence
from functools import lru_cache

from rich.cells import cell_len, set_cell_size
from textual.content import Content

from ro_agent.ui.look import STEPS
from ro_agent.ui.text import UNKNOWN, clean, duration

Part = str | Content | tuple[str, str]

SOFT = "$foreground 62%"
#: What the colours mean, everywhere.
MAIN, GOOD, WARN, BAD = "$primary", "$success", "$warning", "$error"
HP, SP, EXP, ZENY, FOE = "$success", "$secondary", "$accent", "$primary", "$error"
#: Words on a filled ground.
INK = "$ink"

_FILLED = "▆"
_HEIGHTS = " ▁▂▃▄▅▆▇█"


def row(*parts: Part) -> Content:
    """Cleaned parts side by side. Markup in them stays plain text."""
    return Content.assemble(
        *(
            part if isinstance(part, Content) else (clean(part[0]), part[1]) if isinstance(part, tuple) else clean(part)
            for part in parts
        )
    )


def rows(found: Iterable[Content]) -> Content:
    return Content("\n").join(found)


def fit(width: int, *found: Content) -> Content:
    """As many of them as there is room for; the first in any case."""
    result = found[0]
    for each in found[1:]:
        if result.cell_length + each.cell_length > width:
            break
        result += each
    return result


def pack(items: Iterable[Content], width: int, gap: int = 2) -> Content:
    """Items side by side, going on to a new line rather than cutting one in two."""
    result: list[Content | str] = []
    used = 0
    for item in items:
        cells = item.cell_length
        if used:
            result.append("\n" if used + gap + cells > width else " " * gap)
            used = 0 if used + gap + cells > width else used + gap
        result.append(item)
        used += cells
    return Content.assemble(*result)


#: A word of Latin letters with the spaces after it, or one Chinese character; with what may not end or begin a line.
_PIECE = re.compile(r"[（「『【［]*(?:[!-~]+|.)[，。、；：？！）」』】］…]* *")


def wrap(text: str, width: int) -> list[str]:
    """Chinese breaks anywhere but before a closing mark; Textual breaks at spaces, which it hardly has."""
    found, used = [""], 0
    for piece in _PIECE.findall(clean(text, 4_000)):
        cells = cell_len(piece.rstrip())
        if used and used + cells > width:
            found[-1] = found[-1].rstrip()
            found.append("")
            used = 0
        while cells > width:
            cut = set_cell_size(piece, width).rstrip()
            found[-1], piece = cut, piece[len(cut) :]
            found.append("")
            cells = cell_len(piece.rstrip())
        found[-1] += piece
        used += cell_len(piece)
    return found


def warning(name: str, style: str, text: str, width: int) -> Content:
    """A name and what it is about, folded in its own column."""
    first, *more = wrap(text, max(20, width - cell_len(name)))
    return rows([Content.assemble((name, style), first), *(Content(" " * cell_len(name) + line) for line in more)])


def spread(left: Content, right: Content, width: int) -> Content:
    """One at each end. The right one goes first when there is no room, then the left one is cut."""
    room = width - left.cell_length - right.cell_length
    if room >= 1:
        return Content.assemble(left, " " * room, right)
    return left.truncate(width, ellipsis=True, pad=True)


def pad(text: str, width: int) -> str:
    """Exactly so many cells: a Chinese character takes two."""
    if cell_len(text) <= width:
        return set_cell_size(text, width)
    return set_cell_size(set_cell_size(text, width - 1).rstrip() + "…", width)


def right(text: str, width: int) -> str:
    return " " * (width - cell_len(text)) + text


def head(title: str, width: int, about: Part = "", colour: str = MAIN) -> Content:
    """The strip on top of a card: what it is about, and at the right the one thing most worth knowing."""
    told = row(about if isinstance(about, Content | tuple) else (about, SOFT))
    room = max(0, width - 2)
    left = row(("▌", colour), (title, "bold"))
    if left.cell_length + 1 + told.cell_length > room and told.cell_length:
        rest = room - left.cell_length - 2
        told = told.truncate(rest, ellipsis=True) if rest >= 8 else row("")
    return Content.assemble(spread(left, told, width - 1), " ").stylize_before("on $panel")


# --- gauges and charts -----------------------------------------------------------------------------


def bar(now: int | None, top: int | None, width: int, colour: str) -> Content:
    """Lower than the line, so that gauges below each other stay apart. The cell in which it ends is mixed: finer than
    whole cells. Nothing at all when it is not known: that is not zero."""
    if now is None or not top or width <= 0:
        return Content(" " * max(0, width))
    done = min(width * 4, max(0, now) * width * 4 // top)
    # Little is still something.
    return _bar(max(1, done) if now > 0 else 0, width, colour)


@lru_cache(2_048)
def _bar(quarters: int, width: int, colour: str) -> Content:
    full, rest = divmod(quarters, 4)
    found: list[tuple[str, str]] = []
    for step in range(STEPS):
        begin, end = width * step // STEPS, width * (step + 1) // STEPS
        if (cells := min(full, end) - begin) > 0:
            found.append((_FILLED * cells, f"{colour}-step-{step}"))
        if rest and begin <= full < end:
            found.append((_FILLED, f"{colour}-part-{rest}"))
    found.append((_FILLED * (width - full - bool(rest)), "$track"))
    return Content.assemble(*found)


def chart(values: Sequence[int | None], width: int, height: int, colour: str) -> list[Content]:
    """A column for each value, the newest at the right and brightest. Fewer values than columns leave room at the left,
    or a few minutes would look like a whole evening. None: not known, and left out."""
    kept = tuple(values)[-width:]
    return _chart((None,) * (width - len(kept)) + kept, height, colour) if width > 0 else []


@lru_cache(64)
def _chart(values: tuple[int | None, ...], height: int, colour: str) -> list[Content]:
    top = max((value for value in values if value is not None), default=0) or 1
    tall = [None if v is None else max(1, v * 8 * height // top) if v > 0 else 0 for v in values]
    found = []
    for level in reversed(range(height)):
        parts: list[tuple[str, str]] = []
        for at, eighths in enumerate(tall):
            char = " " if eighths is None else _HEIGHTS[min(8, max(0, eighths - 8 * level))]
            style = colour if at == len(tall) - 1 else f"{colour}-step-1"
            if eighths == 0 and not level:
                # The ground line shows that there was a minute, and that it brought nothing.
                char, style = "▁", "$track-line"
            if parts and (parts[-1][1] == style or char == " "):
                parts[-1] = parts[-1][0] + char, parts[-1][1]
            else:
                parts.append((char, style))
        found.append(Content.assemble(*parts))
    return found


def trend(values: Sequence[int | None]) -> list[int | None]:
    """For a chart of what goes up and down far from zero: from its lowest to its highest."""
    seen = [value for value in values if value is not None]
    if not seen:
        return []
    low, high = min(seen), max(seen)
    foot = max(1, (high - low) // 7)
    return [None if value is None else value - low + foot for value in values]


# --- numbers and times -----------------------------------------------------------------------------


def percent(now: int | None, top: int | None) -> str:
    """Rounded down: 44.9% must not read as 45% next to a rule that says "below 45%"."""
    return UNKNOWN if now is None or not top else f"{now * 100 // top}%"


def number(value: int | None) -> str:
    return UNKNOWN if value is None else f"{value:,}"


def short_time(ms: int) -> str:
    """12:03, and 1:12:03 from an hour on."""
    text = duration(ms)
    return text[3:] if text.startswith("00:") else text.lstrip("0")


def span(ms: int) -> str:
    """About how long, short enough for a narrow panel."""
    minutes = max(1, ms // 60_000)
    hours, minutes = divmod(minutes, 60)
    if hours >= 48:
        return f"{hours // 24} 天"
    return f"{hours} 時 {minutes} 分" if hours else f"{minutes} 分"
