"""The start menu as a screen. The starter's own flows are tested in tests/unit/starter; here is how it is asked."""

from __future__ import annotations

import asyncio
import queue
import threading
import time
from collections.abc import AsyncIterator, Callable
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Any

import pytest
from textual.pilot import Pilot
from textual.widgets import Input

from ro_agent.app import RunFailed
from ro_agent.launch import CLIENT
from ro_agent.starter import Cancelled, Chooser, Starter, StartOptions
from ro_agent.ui import start as screen
from ro_agent.ui.look import Look
from ro_agent.ui.start import Done, Item, Job, Question, ScreenTalk, StartScreen, Working

Work = Callable[[ScreenTalk], Any]


class Menu:
    def __init__(self, app: StartScreen, pilot: Pilot[Item]) -> None:
        self.app, self.pilot = app, pilot

    @property
    def text(self) -> str:
        shown = self.app.screen._compositor.render_strips()
        return "\n".join("".join(segment.text for segment in strip) for strip in shown)

    async def until(self, words: str, *, question: bool = True) -> None:
        for _ in range(2000):
            await self.pilot.pause(0.01)
            if (self.app.question is not None) == question and words in self.text:
                return
        raise AssertionError(f"no {words}:\n{self.text}")

    async def press(self, *keys: str) -> None:
        await self.pilot.press(*keys)

    async def write(self, text: str) -> None:
        self.app.query_one(Input).value = text
        await self.press("enter")


@asynccontextmanager
async def menu(work: Work, size: tuple[int, int] = (100, 30)) -> AsyncIterator[tuple[Menu, list[Any]]]:
    items: queue.SimpleQueue[Item] = queue.SimpleQueue()
    talk, result = ScreenTalk(items), []

    def thread() -> None:
        try:
            result.append(work(talk))
        except BaseException as error:
            result.append(error)
        items.put(Done())

    running = threading.Thread(target=thread, daemon=True)
    running.start()
    first = await asyncio.to_thread(items.get)
    assert isinstance(first, Question)
    app = StartScreen(items, first, Look())
    async with app.run_test(size=size) as pilot:
        yield Menu(app, pilot), result
    if app.question is not None:
        app.question.answers.put(Cancelled())
    await asyncio.to_thread(running.join, 5)


ROWS = tuple(f"第{n}種\n說明{n}" for n in range(1, 13))


@pytest.mark.parametrize(
    ("keys", "chosen"),
    [(("enter",), 0), (("down", "enter"), 1), (("3", "enter"), 2), (("1", "2", "enter"), 11), (("escape",), None)],
)
async def test_a_choice_by_keys(keys: tuple[str, ...], chosen: int | None) -> None:
    async with menu(lambda talk: talk.choose("要哪個？", ROWS, "離開")) as (m, result):
        await m.until("要哪個？")
        assert "1. 第1種" in m.text and "說明1" in m.text and "Esc 離開" in m.text
        await m.press(*keys)
        await m.pilot.pause(0.2)
    assert result == [chosen]


async def test_a_choice_by_mouse() -> None:
    async with menu(lambda talk: talk.choose("要哪個？", ROWS, "離開")) as (m, result):
        await m.until("要哪個？")
        # Two rows for each, below the border.
        await m.pilot.click("#choices", offset=(5, 3))
        await m.pilot.pause(0.2)
    assert result == [1]


async def test_what_was_said_stands_above_the_question() -> None:
    def work(talk: ScreenTalk) -> str:
        talk.say("\n這個[red]名稱[/red]已經有了\x1b[31m")
        first = talk.ask("名稱：")
        return first + talk.ask("再一次：")

    async with menu(work) as (m, result):
        await m.until("名稱：")
        assert "這個[red]名稱[/red]已經有了" in m.text and "\x1b" not in m.text
        await m.write(" 甲 ")
        await m.until("再一次：")
        assert "已經有了" not in m.text
        await m.write("乙")
        await m.pilot.pause(0.2)
    assert result == ["甲乙"]


async def test_what_takes_long_is_shown_at_once() -> None:
    go_on = [threading.Event(), threading.Event()]

    def work(talk: ScreenTalk) -> str:
        talk.ask("哪個方案？")
        for n, gate in enumerate(go_on):
            talk.working(f"檢查中，第 {n} 段")
            gate.wait(5)
        talk.say("設定正確")
        return talk.ask("名稱：")

    async with menu(work) as (m, result):
        await m.until("哪個方案？")
        await m.write("甲")
        for n, gate in enumerate(go_on):
            await m.until(f"檢查中，第 {n} 段", question=False)
            assert "哪個方案？" not in m.text
            # There is nothing to answer.
            await m.press("enter", "3")
            gate.set()
        await m.until("名稱：")
        assert "設定正確" in m.text and "檢查中" not in m.text
        await m.write("乙")
        await m.pilot.pause(0.2)
    assert result == ["乙"]


@pytest.mark.parametrize(("key", "kind"), [("escape", Cancelled), ("ctrl+c", KeyboardInterrupt)])
async def test_what_takes_long_can_be_left(key: str, kind: type[BaseException]) -> None:
    pressed = threading.Event()

    def work(talk: ScreenTalk) -> str:
        for _ in range(2):
            talk.ask("哪個方案？")
            talk.working("檢查中")
        pressed.wait(5)
        talk.working("還在檢查")
        time.sleep(0.3)
        talk.working("還在檢查")
        return "not left"

    async with menu(work) as (m, result):
        await m.until("哪個方案？")
        await m.press("enter")
        await m.until("哪個方案？")
        await m.press("enter")
        await m.until("檢查中", question=False)
        await m.press(key)
        await m.until("正在取消", question=False)
        pressed.set()
        await m.pilot.pause(0.2)
    assert [type(found) for found in result] == [kind]


async def test_a_password_is_never_shown() -> None:
    async with menu(lambda talk: talk.secret("密碼（不會顯示）：")) as (m, result):
        await m.until("密碼")
        await m.press(*"s3cret")
        assert "s3cret" not in m.text and "••••••" in m.text
        assert "s3cret" not in repr(m.app.question)
        await m.press("enter")
        await m.pilot.pause(0.2)
        assert all(not box.value for box in m.app.query(Input))
    assert result == ["s3cret"]


@pytest.mark.parametrize(("key", "kind"), [("escape", Cancelled), ("ctrl+c", KeyboardInterrupt)])
async def test_going_back(key: str, kind: type[BaseException]) -> None:
    async with menu(lambda talk: talk.ask("名稱：")) as (m, result):
        await m.until("名稱：")
        await m.press(key)
        await m.pilot.pause(0.2)
    assert [type(found) for found in result] == [kind]


async def test_much_to_read_gets_a_page_of_its_own() -> None:
    def work(talk: ScreenTalk) -> int | None:
        for n in range(60):
            talk.say(f"第 {n} 行")
        return talk.choose("要哪個？", ROWS, "離開")

    async with menu(work, size=(60, 20)) as (m, result):
        await m.until("第 0 行")
        assert "要哪個" not in m.text and "繼續" in m.text
        await m.press(*["pagedown"] * 6)
        await m.until("第 59 行")
        await m.press("enter")
        await m.until("要哪個？")
        await m.press("enter")
        await m.pilot.pause(0.2)
    assert result == [0]


# --- between the screen and the terminal --------------------------------------------------------


class Plain:
    def __init__(self, *answers: str) -> None:
        self.answers, self.shown = list(answers), list[str]()

    def say(self, text: str = "") -> None:
        self.shown.append(text)

    def ask(self, prompt: str) -> str:
        self.shown.append(prompt)
        return self.answers.pop(0)

    secret = ask


def test_the_game_runs_here_with_the_screen_closed(monkeypatch: pytest.MonkeyPatch) -> None:
    """And what is said just before and after stays on the terminal, with how the run ended."""
    order: list[str] = []

    def shown(self: StartScreen) -> Item:
        assert self.question is not None
        order.append(self.question.prompt)
        self.question.answers.put(0)
        return self._items.get()

    def run(options: Any) -> int:
        assert threading.current_thread() is threading.main_thread()
        order.append(f"run {options}")
        return 3

    def work(talk: Any, start: Callable[[Any], int]) -> int:
        talk.choose("選一個", ("甲",), "離開")
        talk.say("遊戲會先問你")
        code = start("甲")
        talk.wait("結束了。按 Enter 回選單")
        talk.choose("再選一個", ("甲",), "離開")
        return code

    monkeypatch.setattr(StartScreen, "run", shown)
    plain = Plain("")
    assert screen.start(work, run, plain) == 3
    assert order == ["選一個", "run 甲", "再選一個"]
    assert plain.shown == ["遊戲會先問你", "結束了。按 Enter 回選單"]


def test_errors_come_out_where_they_did_before() -> None:
    def fails(_: Any) -> int:
        raise RunFailed("斷線")

    with pytest.raises(RunFailed, match="斷線"):
        screen.start(lambda talk, run: run(1), fails, Plain())


def test_without_a_screen_the_words_do(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(StartScreen, "run", lambda self: None)
    plain = Plain("9", "2", "甲", "密")

    def work(talk: Any, _: Any) -> int:
        assert isinstance(talk, Chooser)
        assert talk.choose("要哪個？", ("甲", "乙\n說明"), "離開") == 1
        talk.working("檢查中")
        assert talk.ask("名稱：") + talk.secret("密碼：") == "甲密"
        return 0

    assert screen.start(work, lambda _: 0, plain) == 0
    assert "  2. 乙\n       說明" in plain.shown and "請輸入 0 到 2 的數字。" in plain.shown
    assert "檢查中" in plain.shown


# --- with the starter --------------------------------------------------------------------------


async def test_from_the_menu_to_a_run(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    program = tmp_path / "遊戲 資料夾" / "plugins" / "ro-agent"
    program.mkdir(parents=True)
    (program / "plugin.json").touch()
    (tmp_path / "遊戲 資料夾" / CLIENT).touch()
    monkeypatch.setenv("RO_CLIENT_DATA_DIR", str(tmp_path / "設定"))
    monkeypatch.delenv("RO_AGENT_USER", raising=False)
    items: list[Any] = []

    def work(talk: ScreenTalk) -> int:
        def run(live: Any) -> int:
            items.append(live)
            return 0

        return Starter(StartOptions(), talk, run, program).menu()

    async with menu(work) as (m, result):
        await m.until("要做什麼？")
        assert "1. 開始玩" in m.text and "Esc 離開" in m.text
        await m.press("enter")
        await m.until("從範本建立")
        await m.press("escape")
        await m.until("要做什麼？")
        await m.press("7", "enter")
        await m.until("繼續")
        await m.press("enter")
        await m.until("要做什麼？")
        await m.press("escape")
        await m.pilot.pause(0.3)
    assert result == [0] and not items


def test_a_job_holds_nothing_of_the_account() -> None:
    assert "answers" not in repr(Job("x")) and "answers" not in repr(Question("密碼："))


async def test_leaving_is_not_lost_on_words_that_were_on_their_way() -> None:
    async with menu(lambda talk: talk.ask("名稱：")) as (m, _):
        await m.until("名稱：")
        first, second = Working("檢查中"), Working("還在檢查")
        m.app.question = None
        await m.app._show_work(first)
        await m.press("escape")
        await m.app._show_work(second)
        assert isinstance(second.answers.get_nowait(), Cancelled)
        await m.until("正在取消", question=False)
