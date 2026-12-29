"""The console (267 §3). It reads DashboardView and posts commands; it never decides or sends anything itself."""

from __future__ import annotations

import asyncio
from collections.abc import Callable, Iterable, Sequence
from functools import partial
from typing import ClassVar

from rich.console import RenderableType
from textual.app import App, ComposeResult
from textual.binding import Binding, BindingType
from textual.command import CommandPalette, Hit, Hits, Provider
from textual.containers import Horizontal
from textual.filter import LineFilter
from textual.screen import Screen
from textual.widgets import Button, ContentSwitcher, OptionList, Static, Tab, Tabs
from textual.widgets.option_list import Option

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import DashboardView
from ro_agent.rules.error_words import error_text
from ro_agent.ui import cells, parts
from ro_agent.ui.digest import LogBook
from ro_agent.ui.look import Look, dress
from ro_agent.ui.news import News
from ro_agent.ui.pages import Details, Goods, LogTab, Overview, Plan, Sheet
from ro_agent.ui.runner import Runner
from ro_agent.ui.style import STYLE
from ro_agent.ui.text import line
from ro_agent.ui.widgets import Block, Keys

REDRAW_SEC = 1 / 6
# Pieces of pictures that the terminal has not taken yet. With more than this, new pictures are left out.
UNSENT = 30

Choices = Sequence[tuple[str, str]]


class Page(Screen[None]):
    """Every page keeps the header and the status on top: what runs, and in which mode, is never out of sight."""

    def compose(self) -> ComposeResult:
        yield Block(id="header")
        with Horizontal(id="bar"):
            yield from self.heading()
            with Horizontal(id="buttons"):
                for name, label, action in BUTTONS:
                    yield Button(label, id=f"do-{name}", action=f"app.{action}", compact=True, classes="do")
        yield Block(id="status")
        yield from self.body()
        yield Keys(show_command_palette=False)

    def heading(self) -> ComposeResult:
        """What stands beside the buttons."""
        raise NotImplementedError

    def body(self) -> ComposeResult:
        raise NotImplementedError

    @property
    def tells_state(self) -> bool:
        """Whether the page itself says what goes on and why."""
        return False

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        self.query_one("#header", Block).put(parts.header(view, app.size.width - 2))
        told = parts.status(view, app.size.width - 2, app.runner.error, app.runner.ended, brief=self.tells_state)
        status = self.query_one("#status", Block)
        if status.display != bool(told.plain):
            status.display = bool(told.plain)
        status.set_class(parts.alarms(view, app.runner.error, app.runner.ended), "-alert")
        status.put(told)
        self._name_buttons(app, view)

    def _name_buttons(self, app: AgentConsole, view: DashboardView) -> None:
        running, replay = view.run_state is RunState.RUNNING, view.source is SourceKind.REPLAY
        mode = self.query_one("#do-mode", Button)
        other = "模擬執行" if view.source is SourceKind.MOCK else "自動操作"
        for button, label in (
            (self.query_one("#do-start", Button), "播放／暫停" if replay else "開始"),
            (mode, "改為觀察" if view.mode is Mode.ACTIVE else f"改為{other}"),
        ):
            if str(button.label) != label:
                button.label = label
                # It keeps the width of the old words otherwise.
                button.refresh(layout=True)
        mode.display = app.can_switch
        # What is of use now stands out; nothing is ever locked, for the view may be a moment old.
        self.query_one("#do-start").set_class(not running, "-hot")
        self.query_one("#do-pause").set_class(running, "-hot")


BUTTONS = (
    ("start", "開始", "start"),
    ("pause", "暫停", "pause"),
    ("stop", "停止", "stop"),
    ("reload", "重載設定", "reload"),
    ("plans", "換方案", "profiles"),
    ("mode", "改為觀察", "toggle_mode"),
)


#: Action, name and meaning, as the list of commands has them.
ORDERS = (
    ("start", "開始", "F1　開始自動操作；重播時切換播放和暫停"),
    ("pause", "暫停", "F2　先停下來，角色交回給你"),
    ("stop", "停止", "F3　立刻停止，不再送出任何動作"),
    ("reload", "重載設定", "F4　改好設定檔後用，會列出改了什麼"),
    ("profiles", "換方案", "F5　從你的方案裡選一個"),
    ("toggle_mode", "切換觀察和執行", "F7　觀察時只說會怎麼做，不動你的角色"),
    ("scenarios", "換情境", "F8　模擬用的假狀況"),
    ("look", "切換深色和淺色", "F9　會記住你的選擇"),
    ("leave", "離開", "Q　停止並離開，遊戲不會關閉"),
)


class Orders(Provider):
    """What the list of commands offers, in our order: Textual sorts by score, and by name when nothing is typed."""

    async def discover(self) -> Hits:
        for hit in self._found(lambda name: 1.0):
            yield hit

    async def search(self, query: str) -> Hits:
        matcher = self.matcher(query)
        nothing = True
        for hit in self._found(matcher.match):
            nothing = False
            yield hit
        if nothing:
            yield Hit(0.1, "沒有這個指令", lambda: None)

    def _found(self, score: Callable[[str], float]) -> Iterable[Hit]:
        app = self.app
        assert isinstance(app, AgentConsole)
        for at, (name, about, do) in enumerate(app.orders()):
            if (found := score(name)) > 0:
                yield Hit(max(0.01, found - at / 1_000), name, do, help=about)


class Dashboard(Page):
    TABS: ClassVar[tuple[type[Sheet], ...]] = (Overview, LogTab, Goods, Plan, Details)

    def heading(self) -> ComposeResult:
        yield Tabs(*(Tab(tab.TITLE, id=f"tab-{tab.ID}") for tab in self.TABS))

    def body(self) -> ComposeResult:
        with ContentSwitcher(initial=self.TABS[0].ID, id="pages"):
            for tab in self.TABS:
                yield tab()

    @property
    def tab(self) -> Sheet:
        found = self.query_one("#pages", ContentSwitcher).visible_content
        assert isinstance(found, Sheet)
        return found

    @property
    def tells_state(self) -> bool:
        return isinstance(self.tab, Overview)

    def show(self, app: AgentConsole, view: DashboardView) -> None:
        super().show(app, view)
        self.tab.show(app, view)

    def open(self, name: str) -> None:
        self.query_one(Tabs).active = f"tab-{name}"

    def on_tabs_tab_activated(self, event: Tabs.TabActivated) -> None:
        name = (event.tab.id or "").removeprefix("tab-")
        pages = self.query_one("#pages", ContentSwitcher)
        if pages.current != name:
            pages.current = name
            if (main := self.tab.main) is not None:
                self.set_focus(main)
            self.app.call_after_refresh(self.app.redraw)  # type: ignore[attr-defined]


class PickPage(Page):
    BINDINGS: ClassVar[list[BindingType]] = [Binding("escape", "app.close_page", "返回", key_display="Esc")]

    def __init__(self, title: str, choices: Choices, current: str | None, pick: Callable[[str], None]) -> None:
        super().__init__()
        self._heading = title
        self._choices = choices
        self._current = current
        self._pick = pick

    def heading(self) -> ComposeResult:
        yield Static(line(self._heading), id="heading")

    def body(self) -> ComposeResult:
        options = [
            Option(line((value, "bold"), f"　{note}" if note else "", "（使用中）" if value == self._current else ""))
            for value, note in self._choices
        ]
        yield OptionList(*options, id="picker", classes="box")
        yield Static("↑↓ 或滑鼠選擇，Enter 確定，Esc 返回", id="pick-hint")

    def on_mount(self) -> None:
        values = [value for value, _ in self._choices]
        picker = self.query_one(OptionList)
        if self._current in values:
            picker.highlighted = values.index(self._current)
        picker.focus()

    def on_option_list_option_selected(self, event: OptionList.OptionSelected) -> None:
        self._pick(self._choices[event.option_index][0])


class AgentConsole(App[None]):
    TITLE = "RO Agent"
    ENABLE_COMMAND_PALETTE = False
    # Nothing has the focus until the player gives it: a stray Enter must press no button.
    AUTO_FOCUS = None
    # From PAIR columns on the cards stand beside each other, and each has a place of its own size.
    PAIR = 78
    HORIZONTAL_BREAKPOINTS = [(0, "-tiny"), (65, "-narrow"), (PAIR, "-pair"), (90, "-row"), (110, "-wide")]  # noqa: RUF012 (declared by Textual without ClassVar)
    VERTICAL_BREAKPOINTS = [(0, "-short"), (28, "-mid"), (34, "-tall"), (46, "-huge")]  # noqa: RUF012
    CSS = STYLE
    # priority: they work on every page, whatever has the focus. A letter or a number is not: it may be typed.
    BINDINGS: ClassVar[list[BindingType]] = [
        Binding("f1", "start", "開始", key_display="F1", priority=True),
        Binding("f2", "pause", "暫停", key_display="F2", priority=True),
        Binding("f3", "stop", "停止", key_display="F3", priority=True),
        Binding("q", "leave", "離開", key_display="Q"),
        Binding("f4", "reload", "重載", key_display="F4", priority=True),
        Binding("f5", "profiles", "方案", key_display="F5", priority=True),
        Binding("f6", "details", show=False, priority=True),
        Binding("f7", "toggle_mode", "模式", key_display="F7", priority=True),
        Binding("f8", "scenarios", "情境", key_display="F8", priority=True),
        Binding("f9", "look", "深淺", key_display="F9", priority=True),
        Binding("ctrl+p", "command_palette", "指令", key_display="^P", priority=True),
        Binding("ctrl+q,ctrl+c", "leave", show=False, priority=True),
        Binding("escape", "home", show=False),
        *(Binding(str(at), f"tab('{tab.ID}')", show=False) for at, tab in enumerate(Dashboard.TABS, 1)),
    ]

    def __init__(
        self,
        runner: Runner,
        *,
        profiles: Callable[[], Sequence[str]],
        scenarios: Choices = (),
        read_only: bool = False,
        redraw_sec: float = REDRAW_SEC,
        look: Look | None = None,
    ) -> None:
        cells.draws_wide()
        super().__init__()
        self.runner = runner
        self.read_only = read_only
        # The step that will have dealt with the last reload or change of plan, and what it was; None: none yet.
        self.reload: tuple[str, int] | None = None
        self._profiles = profiles
        self._scenarios = scenarios
        self._redraw_sec = redraw_sec
        self._drawn: object = None
        self._left_out = False
        self._leaving = False
        # The step that will have dealt with the last F7, and the mode it asked for.
        self._mode_asked = (0, Mode.OBSERVE)
        self._look = look or Look()
        self.book, self.news = LogBook(), News()
        # What it plays is the same for the whole run.
        self._source = runner.controller.view().source
        dress(self, self._look.theme)

    @property
    def dashboard(self) -> DashboardView:
        return self.runner.controller.view()

    @property
    def can_switch(self) -> bool:
        return self._source is not SourceKind.REPLAY and not self.read_only

    def get_default_screen(self) -> Screen[None]:
        return Dashboard()

    def check_action(self, action: str, parameters: tuple[object, ...]) -> bool | None:
        """Keys that can do nothing in this run are not offered."""
        if action == "scenarios":
            return self._source is SourceKind.MOCK and bool(self._scenarios)
        return self.can_switch if action == "toggle_mode" else True

    def on_mount(self) -> None:
        self.runner.start()
        self.set_interval(self._redraw_sec, self.redraw)
        self.set_interval(1.0, self._listen)
        self.call_after_refresh(self.redraw)

    def on_resize(self) -> None:
        self._drawn = None
        self.call_after_refresh(self.redraw)

    def _listen(self) -> None:
        """Whatever page is in sight: the few things worth looking up for."""
        for toast in self.news.hear(self.dashboard) if self.is_running else ():
            self.notify(
                line(toast.text).plain,
                title=toast.title,
                severity=toast.severity,
                timeout=toast.seconds,
                markup=False,
            )

    def _unsent(self) -> int:
        """Marking text in an old console window stops all output until it is let go. Textual's queue would then hold
        whoever writes, which is the loop that the engine runs in as well. So it takes everything, and is watched."""
        queue = getattr(getattr(self._driver, "_writer_thread", None), "_queue", None)
        if queue is None:
            return 0
        queue.maxsize = 0
        return int(queue.qsize())

    def _display(self, screen: Screen[object], renderable: RenderableType | None) -> None:
        if self._unsent() > UNSENT:
            self._left_out = True
        else:
            super()._display(screen, renderable)

    def redraw(self) -> None:
        if self._left_out and not self._unsent():
            # A picture holds only what has changed since the one before.
            self._left_out = False
            self.refresh()
        # What lies above the page, like the list of commands, does not stop it.
        page = next((screen for screen in reversed(self.screen_stack) if isinstance(screen, Page)), self.screen)
        # While it closes, the timer still comes and the pages are half gone.
        if not self.is_running or not isinstance(page, Page) or not page.is_mounted:
            return
        view = self.dashboard
        # Also while another page is in sight: the controller forgets old lines.
        self.book.hear(view.log)
        # Whether the answer to a command is there does not show in the view.
        answered = self.reload is None or self.runner.handled(self.reload[1])
        about = page.tab if isinstance(page, Dashboard) else None
        wanted = (page, about, self.size, view, self.runner.error, self.runner.ended, self.reload, answered)
        if wanted != self._drawn:
            page.show(self, view)
            self._drawn = wanted

    def on_sheet_asked(self) -> None:
        self._drawn = None
        self.redraw()

    # --- keys ----------------------------------------------------------------------------------

    def _post(self, kind: CommandKind, arg: str | None = None) -> int:
        return self.runner.post(Command(kind, arg))

    def action_start(self) -> None:
        view = self.dashboard
        playing = view.source is SourceKind.REPLAY and view.run_state is RunState.RUNNING
        self._post(CommandKind.PAUSE if playing else CommandKind.START)

    def action_pause(self) -> None:
        self._post(CommandKind.PAUSE)

    def action_stop(self) -> None:
        self._post(CommandKind.STOP)

    def action_reload(self) -> None:
        self._show_result("重載設定", self._post(CommandKind.RELOAD))

    def _show_result(self, title: str, number: int) -> None:
        self.reload = title, number
        self.action_tab("plan")

    async def action_profiles(self) -> None:
        try:
            names = await asyncio.to_thread(self._profiles)
        except Exception as error:
            self.tell(f"讀不到方案清單：{error_text(error)}")
            return
        if not names:
            self.tell("沒有可以選的方案")
            return
        choices = [(name, "") for name in names]
        self._open(PickPage("選擇方案", choices, self.dashboard.profile_name, self._pick_profile))

    def _pick_profile(self, name: str) -> None:
        self._show_result(f"換用方案 {name}", self._post(CommandKind.SELECT_PROFILE, name))

    def action_details(self) -> None:
        self.action_tab("details")

    def action_toggle_mode(self) -> None:
        view = self.dashboard
        if view.source is SourceKind.REPLAY:
            self.tell("重播不能切換執行模式")
        elif self.read_only:
            self.tell("這次啟動時指定了只觀察（--observe），不能切換成執行")
        else:
            number, asked = self._mode_asked
            # The view does not show a mode that was asked for a moment ago.
            now = view.mode if self.runner.handled(number) else asked
            other = Mode.OBSERVE if now is Mode.ACTIVE else Mode.ACTIVE
            self._mode_asked = (self._post(CommandKind.SET_MODE, other.value), other)

    def action_scenarios(self) -> None:
        self._open(PickPage("選擇情境", self._scenarios, self.dashboard.scenario, self._pick_scenario))

    def _pick_scenario(self, name: str) -> None:
        self._post(CommandKind.SELECT_SCENARIO, name)
        self.action_close_page()

    def action_look(self) -> None:
        self.theme = self._look.switch()
        for screen in self.screen_stack:
            for block in screen.query(Block):
                block.forget()
        self._drawn = None
        self.call_after_refresh(self.redraw)

    def action_tab(self, name: str) -> None:
        self.action_close_page()
        # The screens above it are gone by now, or going.
        if isinstance(first := self.screen_stack[0], Dashboard):
            first.open(name)

    def action_home(self) -> None:
        if isinstance(page := self.screen, Dashboard):
            page.set_focus(None)
        self.action_tab(Overview.ID)

    def _open(self, page: Page) -> None:
        if len(self.screen_stack) > 1:
            self.switch_screen(page)
        else:
            self.push_screen(page)
        self.call_after_refresh(self.redraw)

    def action_close_page(self) -> None:
        if len(self.screen_stack) > 1:
            self.pop_screen()
            self.call_after_refresh(self.redraw)

    def tell(self, message: str) -> None:
        self.notify(line(message).plain, markup=False)

    # --- the list of commands -----------------------------------------------------------------------

    def action_command_palette(self) -> None:
        if not isinstance(self.screen, CommandPalette):
            self.push_screen(CommandPalette([Orders], placeholder="要做什麼？打幾個字就會找"))

    def orders(self) -> Iterable[tuple[str, str, Callable[[], object]]]:
        """Name, meaning and what it does, of all that can be done in this run."""
        for action, name, about in ORDERS:
            if self.check_action(action, ()):
                yield name, about, getattr(self, f"action_{action}")
        for at, tab in enumerate(Dashboard.TABS, 1):
            yield f"看{tab.TITLE}", f"{at}　換到這個分頁", partial(self.action_tab, tab.ID)

    # --- leaving -------------------------------------------------------------------------------

    def action_leave(self) -> None:
        if not self._leaving:
            self._leaving = True
            self._post(CommandKind.STOP)
            self.run_worker(self._leave(), exit_on_error=False)

    async def _leave(self) -> None:
        await self.runner.close()
        self.exit()

    def get_line_filters(self) -> Sequence[LineFilter]:
        return [*super().get_line_filters(), *cells.filters(self.console.color_system)]

    def _handle_exception(self, error: Exception) -> None:
        # Textual comes here for every error of the screen: close the gate before anything else (267 §3).
        self.runner.fail(error)
        super()._handle_exception(error)

    def _fatal_error(self) -> None:
        # Not Textual's traceback: it prints local variables, which hold names from the game.
        self.panic()


async def run_console(app: AgentConsole) -> None:
    """Returns once the run is shut down, however the screen ended. ``app.runner.error`` tells of a failure."""
    try:
        await app.run_async()
    finally:
        await app.runner.close()
