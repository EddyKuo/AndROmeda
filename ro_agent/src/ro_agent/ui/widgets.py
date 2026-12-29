"""The building blocks of the pages. They show what they are given, and draw it again only when it is another."""

from __future__ import annotations

import re
from collections.abc import Iterable

from rich.cells import cell_len
from rich.text import Text
from textual.app import ComposeResult
from textual.containers import Horizontal
from textual.content import Content
from textual.events import Resize
from textual.message import Message
from textual.widgets import Button, Footer, RichLog, Static
from textual.widgets._footer import FooterKey

from ro_agent.ui.digest import KEPT, Told, fold
from ro_agent.ui.text import duration, line, lines


class Block(Static):
    """Text that is only drawn when it changed: the same again once took half a processor core."""

    _shown: Content | Text | None = None

    def put(self, content: Content | Text) -> bool:
        """Whether it is another text than before."""
        was = self._shown
        if was is not None and type(was) is type(content):
            if was.is_same(content) if isinstance(was, Content) and isinstance(content, Content) else was == content:
                return False
        self._shown = content
        width = self.content_size.width
        before, now = _height(was, width), _height(content, width)
        self.update(content, layout=before is None or before != now)
        return True

    def forget(self) -> None:
        """The colours are others now."""
        self._shown = None


def _height(text: Content | Text | None, width: int) -> int | None:
    """How many rows it takes; None when a row is too long for one, or nothing is known."""
    if text is None:
        return None
    found = text.split("\n", allow_blank=True)
    cells = (each.cell_length if isinstance(each, Content) else each.cell_len for each in found)
    return len(found) if all(each <= width for each in cells) else None


class Chips(Horizontal):
    """A row of words of which one is chosen."""

    class Chosen(Message):
        def __init__(self, chips: Chips, name: str) -> None:
            super().__init__()
            self.chips, self.name = chips, name

    def __init__(self, names: Iterable[str], id: str) -> None:
        super().__init__(id=id)
        self._names = tuple(names)
        self.chosen = self._names[0]

    def compose(self) -> ComposeResult:
        for name in self._names:
            yield Button(name, compact=True, classes="chip -on" if name == self.chosen else "chip")

    def on_button_pressed(self, event: Button.Pressed) -> None:
        event.stop()
        self.choose(str(event.button.label))

    def choose(self, name: str) -> None:
        if name in self._names:
            self.chosen = name
            for button in self.query(Button):
                button.set_class(str(button.label) == name, "-on")
            self.post_message(self.Chosen(self, name))


class Journal(RichLog):
    """The log. The newest line stays in sight until the player scrolls up, and again once they are back at the end."""

    class Follows(Message):
        """It began or ceased to follow the end."""

    def __init__(self, id: str) -> None:
        super().__init__(id=id, max_lines=KEPT * 4, min_width=1, wrap=True, auto_scroll=False)
        self.following = True
        self._entries: list[Told] = []
        # The width it is drawn for; 0: not yet.
        self._drawn_at = 0
        # What there is of it for the text, as long as it is in sight; a page that is not has a width of 0.
        self._columns = 0
        # How many rows the last entry takes.
        self._last_rows = 0

    def _follow(self, following: bool) -> None:
        if following != self.following:
            self.following = following
            self.post_message(self.Follows())

    def watch_scroll_y(self, old_value: float, new_value: float) -> None:
        super().watch_scroll_y(old_value, new_value)
        at_end = new_value >= self.max_scroll_y
        # Only the player moves it up; an end that moves away with new lines is no scrolling.
        if new_value < old_value or at_end:
            self._follow(at_end)

    def action_scroll_end(self) -> None:
        """At once: lines that come while it is gliding there would move the end away from it."""
        self._follow(True)
        self.scroll_end(animate=False, x_axis=False)

    def on_resize(self, event: Resize) -> None:
        # RichLog hears of it after us, and would keep the lines back until then.
        self._size_known = self._size_known or event.size.width > 0
        if self.size.width and self.size.width != self._drawn_at:
            self.draw(self._entries)

    @property
    def count(self) -> int:
        return len(self._entries)

    def draw(self, entries: Iterable[Told]) -> None:
        """All of it anew: other lines, or another width."""
        self._entries = []
        self._drawn_at = self.size.width
        self.clear()
        self._follow(True)
        self.add(entries, folded=False)

    def add(self, entries: Iterable[Told], *, folded: bool) -> None:
        """``folded``: the same as the line before is counted there."""
        found = False
        self._columns = self.scrollable_content_region.width or self._columns
        for told in entries:
            one = fold(self._entries[-1], told) if folded and self._entries else None
            if one is not None:
                self._entries[-1] = told = one
                if self._drawn_at and self._last_rows:
                    del self.lines[-self._last_rows :]
                    # The row is cached by its place.
                    self._line_cache.clear()
            else:
                self._entries.append(told)
            found = True
            if self._drawn_at:
                before = len(self.lines) + self._start_line
                # Without a width it takes that of the console it was started in.
                width = self._columns or self._drawn_at
                self.write(_text(told, width), width=width)
                self._last_rows = len(self.lines) + self._start_line - before
        del self._entries[:-KEPT]
        if found and self._drawn_at:
            self.refresh()
            if self.following:
                self.scroll_end(animate=False, immediate=False, x_axis=False)


_RICH = {"錯誤": "bold red", "事件": "yellow", "連線": "yellow", "狀態": "green", "登入": "blue", "設定": "blue"}


# What stays in one piece: a word or a number, and a mark with what it opens or closes.
_PIECES = re.compile(r"[（「]*(?:[!-~]+|.)[，。、：；！？）」]*", re.DOTALL)


def _text(told: Told, width: int) -> Text:
    at, often = duration(told.at_ms, tenths=True), f"（{told.times} 次）" if told.times > 1 else ""
    front = cell_len(f"{at}  {told.category}  ")
    first, *more = _broken(told.text, width - front, cell_len(often)) if width > 2 * front else [told.text]
    found = [line((at, "dim"), "  ", (told.category, _RICH.get(told.category, "")), f"  {first}")]
    found += [line(" " * front, row) for row in more]
    found[-1].append(often, "dim")
    return lines(found)


def _broken(text: str, room: int, behind: int) -> list[str]:
    """Its rows. Rich breaks at blanks, and Chinese has none: 「32」 had a row for itself."""
    rows, used = [""], 0
    for piece in _PIECES.findall(text):
        if used and used + cell_len(piece) > room:
            rows, used = [*rows, ""], 0
            piece = piece.lstrip()
        rows[-1] += piece
        used += cell_len(piece)
    if used + behind > room:
        rows.append("")
    return rows


class Keys(Footer):
    """The keys, as many as there is room for: none is cut in two."""

    def compose(self) -> ComposeResult:
        left = self.app.size.width
        for key in super().compose():
            if isinstance(key, FooterKey):
                left -= cell_len(key.key_display) + cell_len(key.description) + 3
            if left >= 0:
                yield key

    async def on_resize(self, event: Resize) -> None:
        await self.recompose()
