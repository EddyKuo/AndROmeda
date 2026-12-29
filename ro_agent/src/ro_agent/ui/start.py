"""The start menu as a screen: lists to choose from by mouse or keys, and boxes to type into.

The starter (ro_agent.starter) stays as it is, a talk of one question after the other. It runs in a thread of its own;
here each question becomes a page, and the thread waits for the answer. The game itself is run by the main thread, with
the screen closed, so that the console and what is printed have the terminal for themselves.
"""

from __future__ import annotations

import queue
import threading
import time
from collections.abc import Callable, Sequence
from dataclasses import dataclass, field
from typing import Any, ClassVar

from textual.app import App, ComposeResult
from textual.binding import Binding, BindingType
from textual.containers import Container, Vertical, VerticalScroll
from textual.content import Content
from textual.events import Key, Resize
from textual.filter import LineFilter
from textual.geometry import Size
from textual.widget import Widget
from textual.widgets import Button, Input, OptionList, Static
from textual.widgets.option_list import Option

from ro_agent.starter import Cancelled, Run, Talk
from ro_agent.ui import banner, cells
from ro_agent.ui.draw import MAIN, SOFT, row, rows, wrap
from ro_agent.ui.look import Look, dress
from ro_agent.ui.style import SHARED
from ro_agent.ui.text import line
from ro_agent.ui.widgets import Keys

POLL_SEC = 0.05
# Numbers typed within this time belong together: 1 and 2 are the twelfth.
TYPED_SEC = 1.0
# More said than this before a list of choices gets a page of its own.
SHORT = 8
# Fewer rows than this and there are none to spare for room between the parts.
LOW = 24

STYLE = (
    SHARED
    + """
#title { height: 1; padding: 0 1; background: $hero; align-horizontal: center; }
#title.-roomy { height: 5; padding: 1 2; }
#name { width: 100%; max-width: 96; }
#body { height: 1fr; padding: 0 1; align-horizontal: center; }
#body > * { width: 100%; max-width: 96; }
#said { height: auto; background: $surface; margin-top: 1; padding: 0 1; scrollbar-size-vertical: 1; }
#said.-with { max-height: 40%; border-left: outer $track-line; }
#said.-long { height: 1fr; padding: 1 2; }
#words { height: auto; }
#prompt { height: auto; padding: 1 1 0 0; text-style: bold; color: $primary; }
#choices { height: auto; max-height: 1fr; border: none; background: $surface; padding: 1 0;
    scrollbar-size-vertical: 1; }
#choices > .option-list--option { padding: 0 2; }
#choices > .option-list--option-highlighted, #choices:focus > .option-list--option-highlighted {
    background: $primary 30%; color: $foreground; text-style: none; }
#choices > .option-list--option-hover { background: $panel; }
#answer { height: 3; border: none; border-left: outer $primary; padding: 1 2; background: $track; margin-top: 1; }
#hint { dock: bottom; height: 2; padding-top: 1; color: $foreground 62%; }
#body > #go { width: auto; min-width: 12; margin: 1 0; border: none; }
#body > #go, #body > #go:hover, #body > #go:focus { background: $primary; color: $ink; text-style: bold; }
.-low #choices { padding: 0; }
.-low #hint { height: 1; }
.-low #prompt, .-low #hint, .-low #said, .-low #answer { padding-top: 0; margin-top: 0; }
.-low #answer { height: 1; padding: 0 1; }
"""
)


@dataclass(slots=True, eq=False)
class Question:
    prompt: str
    # Said since the last answer.
    said: tuple[str, ...] = ()
    # Not None: one of these; the first line of each is its name.
    rows: tuple[str, ...] | None = None
    # What Esc does, in words.
    back: str = "返回"
    secret: bool = False
    # Only to be read.
    reading: bool = False
    # Never in a repr: it may be a password.
    answers: queue.SimpleQueue[Any] = field(default_factory=queue.SimpleQueue, repr=False)


@dataclass(slots=True, eq=False)
class Job:
    options: Any
    answers: queue.SimpleQueue[Any] = field(default_factory=queue.SimpleQueue, repr=False)


@dataclass(slots=True, eq=False)
class Working:
    """What goes on while there is no question."""

    words: str
    # Only when the player does not want to wait for it.
    answers: queue.SimpleQueue[BaseException] = field(default_factory=queue.SimpleQueue, repr=False)


@dataclass(slots=True, eq=False)
class Done:
    code: int = 0
    error: BaseException | None = None


Item = Question | Job | Working | Done


class ScreenTalk:
    """The starter's side, used in its thread alone. See ``starter.Chooser``."""

    def __init__(self, items: queue.SimpleQueue[Item]) -> None:
        self._items = items
        self._said: list[str] = []
        self.unread: tuple[str, ...] = ()
        self._work: Working | None = None

    def say(self, text: str = "") -> None:
        self._said.extend(text.splitlines() or [""])
        self.unread = tuple(self._said)

    def ask(self, prompt: str) -> str:
        return str(self._put(Question(prompt)))

    def secret(self, prompt: str) -> str:
        return str(self._put(Question(prompt, secret=True)))

    def choose(self, prompt: str, rows: Sequence[str], back: str) -> int | None:
        if len(self._said) > SHORT:
            self.wait("")
        found: int | None = self._put(Question(prompt, rows=tuple(rows), back=back))
        return found

    def wait(self, words: str) -> None:
        self._put(Question(words, reading=True))

    def working(self, words: str) -> None:
        """Raises Cancelled when the player has gone back since the last time."""
        before, self._work = self._work, Working(words)
        if before is not None and not before.answers.empty():
            self._work = None
            raise before.answers.get()
        self._items.put(self._work)

    def run(self, options: Any) -> int:
        return int(self._put(Job(options)))

    def _put(self, item: Question | Job) -> Any:
        self._work = None
        if isinstance(item, Question):
            item.said = self.unread
        self._items.put(item)
        answer = item.answers.get()
        self._said, self.unread = [], ()
        if isinstance(answer, BaseException):
            raise answer
        return answer


class Choices(OptionList):
    """Numbered, each with what it means below its name. Wrapped here, or the rest would begin below the number."""

    def __init__(self, choices: Sequence[str], **options: Any) -> None:
        self._choices, self._wide = choices, 0
        super().__init__(*(self._option(at) for at in range(len(choices))), **options)

    def on_resize(self, _: Resize) -> None:
        width = self.scrollable_content_region.width - 4
        if width > 0 and width != self._wide:
            self._wide = width
            for at in range(len(self._choices)):
                self.replace_option_prompt_at_index(at, self._option(at).prompt)

    def _option(self, at: int) -> Option:
        name, *about = self._choices[at].splitlines()
        number = f"{at + 1}. "
        width = max(20, self._wide - len(number)) if self._wide else 1_000
        first, *more = wrap(name, width)
        under = [(each, "bold") for each in more] + [(each, SOFT) for text in about for each in wrap(text, width)]
        return Option(
            rows([row((number, f"bold {MAIN}"), (first, "bold")), *(row(" " * len(number), each) for each in under)])
        )


class Words(Widget):
    """What was said, each line as far in as it begins, also where it goes on."""

    def __init__(self, said: Sequence[str]) -> None:
        super().__init__(id="words")
        self._said = said

    def _rows(self, width: int) -> list[Content]:
        found: list[Content] = []
        for text in self._said:
            words = text.lstrip()
            before = min(len(text) - len(words), 8)
            found.extend(row(" " * before, each) for each in wrap(words, max(20, width - before)))
        return found

    def get_content_height(self, container: Size, viewport: Size, width: int) -> int:
        return len(self._rows(width))

    def render(self) -> Content:
        return rows(self._rows(self.size.width))


class StartScreen(App[Item]):
    """Shows one question after the other, until there is something else to do: that is what it returns."""

    TITLE = "RO Agent"
    ENABLE_COMMAND_PALETTE = False
    CSS = STYLE
    BINDINGS: ClassVar[list[BindingType]] = [
        Binding("escape", "none", "返回", key_display="Esc", priority=True),
        Binding("f9", "look", "深淺", key_display="F9", priority=True),
        Binding("ctrl+c,ctrl+q", "end", show=False, priority=True),
        # What was said may be longer than the page. Lists and boxes take these for themselves.
        Binding("up", "read(-1)", show=False),
        Binding("down", "read(1)", show=False),
        Binding("pageup", "read(-10)", show=False),
        Binding("pagedown", "read(10)", show=False),
    ]

    def __init__(self, items: queue.SimpleQueue[Item], first: Question, look: Look) -> None:
        cells.draws_wide()
        super().__init__()
        self._items, self._look = items, look
        self.question: Question | None = first
        self._work: Working | None = None
        self._typed, self._typed_at = "", 0.0
        dress(self, look.theme)

    def get_line_filters(self) -> Sequence[LineFilter]:
        return [*super().get_line_filters(), *cells.filters(self.console.color_system)]

    def compose(self) -> ComposeResult:
        with Container(id="title"):
            yield Static(id="name")
        yield Vertical(id="body")
        yield Keys(show_command_palette=False)

    def on_resize(self, event: Resize) -> None:
        width, height = event.size
        # An old console draws the blocks of the big letters wider than their cells.
        roomy = not cells.draws_wide() and width >= banner.WIDTH and height >= banner.HEIGHT
        self.query_one("#title").set_class(roomy, "-roomy")
        self.screen.set_class(height < LOW, "-low")
        self.query_one("#name", Static).update(banner.banner(min(96, width - (4 if roomy else 2)), roomy))

    async def on_mount(self) -> None:
        assert self.question is not None
        await self._show(self.question)
        self.set_interval(POLL_SEC, self._next)

    async def _next(self) -> None:
        if self.question is not None:
            return
        try:
            item = self._items.get_nowait()
        except queue.Empty:
            return
        if isinstance(item, Question):
            await self._show(item)
        elif isinstance(item, Working):
            await self._show_work(item)
        else:
            self.exit(item)

    async def _show_work(self, work: Working) -> None:
        if self._work is None or self._work.answers.empty():
            await self._tell(work.words)
        else:
            # Answered while this one was already on its way: only the last one is looked at.
            work.answers.put(self._work.answers.get())
        self._work = work

    async def _tell(self, words: str) -> None:
        body = self.query_one("#body", Vertical)
        with self.batch_update():
            await body.remove_children()
            await body.mount(Static(line(words), id="prompt"))

    async def _show(self, question: Question) -> None:
        self.question, self._work = question, None
        self._typed = ""
        body = self.query_one("#body", Vertical)
        with self.batch_update():
            await body.remove_children()
            await body.mount(*self._page(question))
        if question.reading:
            self.query_one("#go").focus()
        elif question.rows is not None:
            self.query_one(OptionList).focus()
        else:
            self.query_one(Input).focus()

    def _page(self, question: Question) -> list[Any]:
        said = "\n".join(question.said).strip("\n").splitlines()
        found: list[Any] = []
        if said:
            classes = "-with" if not question.reading else "-long" if len(said) > SHORT else ""
            found.append(VerticalScroll(Words(said), id="said", classes=classes, can_focus=False))
        if prompt := question.prompt.strip():
            found.append(Static(line(prompt), id="prompt"))
        if question.reading:
            found.append(Button("繼續", id="go", compact=True))
        elif question.rows is not None:
            found.append(Choices(question.rows, id="choices"))
            found.append(Static(f"↑↓、數字或滑鼠選擇，Enter 確定，Esc {question.back}", id="hint"))
        else:
            found.append(Input(id="answer", password=question.secret, select_on_focus=False))
            found.append(Static("Enter 確定，Esc 返回", id="hint"))
        return found

    # --- answers -------------------------------------------------------------------------------

    def _answer(self, answer: Any) -> None:
        question, self.question = self.question, None
        if question is None:
            return
        for box in self.query(Input):
            box.disabled = True
            box.clear()
        question.answers.put(answer)

    def on_option_list_option_selected(self, event: OptionList.OptionSelected) -> None:
        self._answer(event.option_index)

    def on_input_submitted(self, event: Input.Submitted) -> None:
        self._answer(event.value.strip())

    def on_button_pressed(self) -> None:
        self._answer("")

    def on_key(self, event: Key) -> None:
        question = self.question
        if question is None or question.rows is None or event.character is None or not event.character.isdecimal():
            return
        now = time.monotonic()
        self._typed = (self._typed if now - self._typed_at < TYPED_SEC else "") + event.character
        self._typed_at = now
        number = int(self._typed)
        if not 1 <= number <= len(question.rows):
            self._typed, number = event.character, int(event.character)
        if 1 <= number <= len(question.rows):
            self.query_one(OptionList).highlighted = number - 1

    def action_read(self, rows: int) -> None:
        for box in self.query("#said"):
            box.scroll_relative(y=rows, animate=False)

    async def action_none(self) -> None:
        question = self.question
        if question is not None:
            self._answer("" if question.reading else None if question.rows is not None else Cancelled())
        else:
            await self._leave(Cancelled())

    async def _leave(self, why: BaseException) -> None:
        if self._work is not None:
            self._work.answers.put(why)
            await self._tell("正在取消…")

    def action_look(self) -> None:
        self.theme = self._look.switch()

    async def action_end(self) -> None:
        if self.question is not None:
            self._answer(KeyboardInterrupt())
        else:
            await self._leave(KeyboardInterrupt())

    def _fatal_error(self) -> None:
        # Not Textual's traceback: it prints local variables, and one of them may be a password.
        self.panic()


def start(work: Callable[[Talk, Run], int], run: Run, plain: Talk, look: Look | None = None) -> int:
    """``work`` in a thread, its questions on the screen and its runs here. ``plain`` takes over when the screen fails,
    and tells what has to stay on the terminal: what is said right before and after a run."""
    items: queue.SimpleQueue[Item] = queue.SimpleQueue()
    talk = ScreenTalk(items)
    look = look or Look()

    def thread() -> None:
        try:
            items.put(Done(work(talk, talk.run)))
        except BaseException as error:
            items.put(Done(error=error))

    threading.Thread(target=thread, name="starter", daemon=True).start()
    broken = after_run = False
    item = _wait(items)
    while True:
        match item:
            case Done(error=None):
                _tell(plain, talk.unread)
                return item.code
            case Done(error=error):
                assert error is not None
                _tell(plain, talk.unread)
                raise error
            case Job():
                _tell(plain, talk.unread)
                item.answers.put(_try(run, item.options))
                after_run = True
                item = _wait(items)
            case Working():
                # The screen opens with a question.
                plain.say(item.words)
                item = _wait(items)
            case Question() if broken or (after_run and item.reading):
                # The run has just printed how it ended.
                item.answers.put(_try(_plainly, plain, item))
                after_run = False
                item = _wait(items)
            case Question():
                after_run = False
                app = StartScreen(items, item, look)
                following = app.run()
                if following is None:
                    broken = True
                    plain.say("選單畫面出了問題，改用文字選單。")
                    if app.question is not None:
                        item = app.question
                        continue
                    following = _wait(items)
                item = following


def _wait(items: queue.SimpleQueue[Item]) -> Item:
    while True:
        try:
            # In short pieces: Windows would not hear Ctrl+C meanwhile.
            return items.get(timeout=0.2)
        except queue.Empty:
            continue


def _try(work: Callable[..., Any], *args: Any) -> Any:
    """What it gives, or the error as a value: it belongs to the starter's thread."""
    try:
        return work(*args)
    except BaseException as error:
        return error


def _tell(plain: Talk, said: Sequence[str]) -> None:
    for text in said:
        plain.say(text)


def _plainly(plain: Talk, question: Question) -> Any:
    _tell(plain, question.said)
    if question.secret:
        return plain.secret(question.prompt)
    if question.rows is None:
        return plain.ask(question.prompt or "\n按 Enter 繼續")
    for number, words in enumerate(question.rows, 1):
        plain.say(f"  {number}. " + words.replace("\n", "\n       "))
    while answer := plain.ask(f"{question.prompt}（輸入數字，Enter＝{question.back}）"):
        if answer == "0":
            break
        if answer.isdecimal() and 1 <= int(answer) <= len(question.rows):
            return int(answer) - 1
        plain.say(f"請輸入 0 到 {len(question.rows)} 的數字。")
    return None
