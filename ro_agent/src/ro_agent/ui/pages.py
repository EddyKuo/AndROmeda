"""The pages behind the tabs. Each reads the view it is given; only the one in sight is drawn."""

from __future__ import annotations

from collections.abc import Callable, Iterable, Iterator, Sequence
from typing import TYPE_CHECKING, ClassVar

from rich.text import Text
from textual.app import ComposeResult
from textual.containers import Container, Horizontal, Vertical, VerticalScroll
from textual.content import Content
from textual.message import Message
from textual.widget import Widget
from textual.widgets import DataTable, Input, Tree
from textual.widgets.tree import TreeNode

from ro_agent.engine.play import Planned, SettingRow
from ro_agent.engine.view import DashboardView
from ro_agent.engine.words import SHIPPED
from ro_agent.ui import hero, members, panels, parts
from ro_agent.ui.digest import FILTERS, RAW, LogBook, Told, passes
from ro_agent.ui.draw import SOFT, WARN, head, row, rows
from ro_agent.ui.text import line, lines
from ro_agent.ui.widgets import Block, Chips, Journal

if TYPE_CHECKING:
    from ro_agent.ui.dashboard import AgentConsole


class Sheet(Vertical):
    TITLE: ClassVar = ""
    ID: ClassVar = ""

    class Asked(Message):
        """The player wants to see something else of the same data."""

    def __init__(self) -> None:
        super().__init__(id=self.ID, classes="sheet")

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        raise NotImplementedError

    @property
    def main(self) -> Widget | None:
        """What the arrow keys move once the page is opened."""
        return None


class Card(Block):
    """What it says depends on its size, which it only has once it is placed: with a party the cards change places."""

    def on_resize(self) -> None:
        self.post_message(Sheet.Asked())


class Overview(Sheet):
    TITLE, ID = "總覽", "overview"
    #: Rows of a card that is as high as what it says.
    FREE = 7

    def compose(self) -> ComposeResult:
        with VerticalScroll(id="sheet", can_focus=False):
            yield Card(id="loop", classes="card")
            # The order they are placed in, row by row; ui.style says how many beside each other.
            with Container(id="cards"):
                for name in ("character", "income", "party", "stocks", "haul", "recent"):
                    yield Card(id=name, classes="card")

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        self.query_one("#sheet").set_class(bool(members.others(view)), "-party")
        placed = app.size.width >= app.PAIR
        cards: tuple[tuple[str, Callable[[int, int], Content]], ...] = (
            ("loop", lambda width, height: hero.hero(view, width, height if placed else 0)),
            ("character", lambda width, _: parts.character(view, width)),
            ("income", lambda width, height: parts.income(view, width, height)),
            (
                "party",
                lambda width, height: members.party(view, width, height if placed else len(members.others(view)) + 1),
            ),
            ("stocks", lambda width, height: parts.stocks(view, width, height)),
            ("haul", lambda width, height: parts.haul(view, app.news.happened, width, height)),
            ("recent", lambda width, height: parts.recent(app.book.important, width, height)),
        )
        for name, render in cards:
            block = self.query_one(f"#{name}", Block)
            if width := block.content_size.width:
                block.put(render(width, block.content_size.height if placed else self.FREE))


class LogTab(Sheet):
    TITLE, ID = "紀錄", "log"

    def __init__(self) -> None:
        super().__init__()
        self._book: LogBook | None = None
        # How many lines of the book have been looked at.
        self._seen = 0

    def compose(self) -> ComposeResult:
        with Horizontal(id="log-tools"):
            yield Chips(FILTERS, id="log-filter")
            yield Input(placeholder="搜尋紀錄", compact=True, id="log-search")
        yield Journal(id="journal")
        yield Block(id="log-foot")

    @property
    def main(self) -> Widget:
        return self.query_one(Journal)

    @property
    def _raw(self) -> bool:
        return self.query_one(Chips).chosen == RAW

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        self._book = book = app.book
        count = book.raw_count if self._raw else book.told_count
        if new := count - self._seen:
            lines = self._lines()
            self._seen = count
            self.query_one(Journal).add(self._sifted(lines[-new:]), folded=not self._raw)
        self._tell()

    def _lines(self) -> list[Told]:
        if self._book is None:
            return []
        if self._raw:
            return [Told(entry.at_ms, entry.category, entry.text) for entry in self._book.raw]
        return list(self._book.told)

    def _sifted(self, lines: Iterable[Told]) -> Iterator[Told]:
        name = self.query_one(Chips).chosen
        words = self.query_one(Input).value.casefold().split()
        for told in lines:
            text = f"{told.category} {told.text}".casefold()
            if (name == RAW or passes(name, told)) and all(word in text for word in words):
                yield told

    def _sift(self) -> None:
        if self._book is not None:
            self._seen = self._book.raw_count if self._raw else self._book.told_count
        journal = self.query_one(Journal)
        journal.draw(())
        journal.add(self._sifted(self._lines()), folded=not self._raw)
        self._tell()

    def on_chips_chosen(self) -> None:
        self._sift()

    def on_input_changed(self) -> None:
        self._sift()

    def on_journal_follows(self) -> None:
        self._tell()

    def _tell(self) -> None:
        journal = self.query_one(Journal)
        follows = "跟著最新的一行" if journal.following else "停在這裡，按 End 或捲到底就繼續跟著最新的一行"
        style = SOFT if journal.following else f"bold {WARN}"
        more = "　每個步驟都在「全部」" if not self._raw else ""
        self.query_one("#log-foot", Block).put(row((follows, style), (f"　{journal.count} 行{more}", SOFT)))


class Goods(Sheet):
    TITLE, ID = "物品", "goods"
    COLUMNS = ("東西", "數量", "會怎樣", "為什麼")
    MOVED: ClassVar = (("picked", "撿到"), ("sold", "賣掉"), ("stored", "存倉"), ("bought", "買進"), ("taken", "領出"))

    def __init__(self) -> None:
        super().__init__()
        self._drawn: tuple[object, str] | None = None

    def compose(self) -> ComposeResult:
        yield Block(id="goods-head")
        yield Chips(("全部", *parts.FATES.values()), id="goods-filter")
        yield DataTable(id="goods-table", cursor_type="row", zebra_stripes=True)
        yield Block(id="goods-stocks", classes="card")
        yield Block(id="goods-moved", classes="card")

    def on_mount(self) -> None:
        self.query_one(DataTable).add_columns(*self.COLUMNS)

    @property
    def main(self) -> Widget:
        return self.query_one(DataTable)

    def on_chips_chosen(self) -> None:
        self.post_message(self.Asked())

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        bag = None if view.play is None else view.play.survey.bag
        chosen = self.query_one(Chips).chosen
        if self._drawn is None or self._drawn[0] is not bag or self._drawn[1] != chosen:
            self._drawn = bag, chosen
            self._fill([thing for thing in bag or () if chosen in ("全部", parts.FATES[thing.fate])])
        self.query_one("#goods-head", Block).put(parts.bag_head(bag))
        stocks = self.query_one("#goods-stocks", Block)
        if width := stocks.content_size.width:
            stocks.put(parts.every_stock(view, width))
        moved = () if view.play is None else view.play.moved
        found = self.query_one("#goods-moved", Block)
        if width := found.content_size.width:
            told = parts.moved(moved, self.MOVED, view.item_names, width)
            found.put(rows([head("這次開始以來", width), told]))

    def _fill(self, things: Sequence[Planned]) -> None:
        table: DataTable[Text] = self.query_one(DataTable)
        at, top = table.cursor_row, table.scroll_y
        table.clear()
        for thing in things:
            table.add_row(*parts.bag_row(thing), key=str(thing.index))
        table.move_cursor(row=min(at, max(0, len(things) - 1)), scroll=False)
        table.scroll_to(y=top, animate=False)


class Plan(Sheet):
    """The settings in use. They are changed in the file, never here."""

    TITLE, ID = "設定", "plan"

    def __init__(self) -> None:
        super().__init__()
        self._drawn: tuple[object, str] | None = None

    def compose(self) -> ComposeResult:
        yield Block(id="plan-head")
        with VerticalScroll(id="plan-news", can_focus=False):
            yield Block(id="plan-result")
        yield Chips(("有寫的", "你寫的", "連預設值"), id="plan-filter")
        yield Tree("設定", id="plan-tree")
        yield Block(id="plan-about")

    def on_mount(self) -> None:
        self.query_one(Tree).show_root = False

    @property
    def main(self) -> Widget:
        return self.query_one(Tree)

    def on_chips_chosen(self) -> None:
        self.post_message(self.Asked())

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        self.query_one("#plan-head", Block).put(parts.plan_head(view))
        news = parts.plan_news(view) if app.reload is None else _answer(app, view, app.reload)
        self.query_one("#plan-news").display = bool(news.plain)
        self.query_one("#plan-result", Block).put(news)
        chosen = self.query_one(Chips).chosen
        if self._drawn is None or self._drawn[0] is not view.settings or self._drawn[1] != chosen:
            self._drawn = view.settings, chosen
            self._grow([told for told in view.settings if _written(told, chosen)])

    def _grow(self, told: Sequence[SettingRow]) -> None:
        tree: Tree[SettingRow | tuple[str, ...]] = self.query_one(Tree)
        first = not tree.root.children
        opened = {node.data for node in _nodes(tree.root) if node.is_expanded and isinstance(node.data, tuple)}
        tree.clear()
        made: dict[tuple[str, ...], TreeNode[SettingRow | tuple[str, ...]]] = {(): tree.root}
        for each in told:
            for depth in range(1, len(each.path)):
                path = each.path[:depth]
                if path not in made:
                    # The file is known from the row, so its first part says nothing new.
                    made[path] = made[path[:-1]].add(
                        line((path[-1], "bold")), path, expand=path in opened or (first and depth == 1)
                    )
            made[each.path[:-1]].add_leaf(parts.setting(each), each)
        if not told:
            tree.root.add_leaf(line("還沒有設定可以列"))
        tree.root.expand()

    def on_tree_node_highlighted(self, event: Tree.NodeHighlighted[SettingRow | tuple[str, ...]]) -> None:
        found = event.node.data
        about = parts.about_setting(found) if isinstance(found, SettingRow) else row("")
        self.query_one("#plan-about", Block).put(about)


def _answer(app: AgentConsole, view: DashboardView, asked: tuple[str, int]) -> Text:
    title, number = asked
    return lines([line((title, "bold")), panels.reload_result(view, app.runner.handled(number))])


def _written(told: SettingRow, how: str) -> bool:
    """All that is written in a file, only what the player wrote, or the defaults as well."""
    if how == "連預設值":
        return True
    return told.source is not None and (how == "有寫的" or not told.source.file.startswith(SHIPPED))


def _nodes[T](node: TreeNode[T]) -> Iterator[TreeNode[T]]:
    for child in node.children:
        yield child
        yield from _nodes(child)


class Details(Sheet):
    TITLE, ID = "詳情", "details"

    def compose(self) -> ComposeResult:
        with VerticalScroll(id="details-box"):
            yield Block(id="details-text")

    @property
    def main(self) -> Widget:
        return self.query_one("#details-box")

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        self.query_one("#details-text", Block).put(panels.details(view))


__all__ = ["Details", "Goods", "LogTab", "Overview", "Plan", "Sheet"]
