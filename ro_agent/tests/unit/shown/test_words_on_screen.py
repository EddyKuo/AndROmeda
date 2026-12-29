"""What is really shown while it plays: everything that a view holds, over the made-up worlds of same_decisions.py, and
every page and dialog of the console. The texts are put together at run time, from names, reasons and answers of the
game: the scanner of the code (test_words_in_code.py) only sees their parts.
"""

from __future__ import annotations

import json
import re
import sys
from collections.abc import Iterator
from functools import cache
from html import unescape
from importlib.resources import files
from pathlib import Path

import pytest
from speech import faults

from ro_agent.engine.controller import Controller
from ro_agent.engine.view import DashboardView, LiveStatus
from ro_agent.ui import client_panel, digest, hero, panels, parts
from ro_agent.ui.news import News

TESTS = Path(__file__).resolve().parents[2]
sys.path[:0] = [
    str(TESTS / part) for part in ("manual", "ui", "unit/engine", "unit/mock", "unit/town", "unit/job_quest")
]
#: The names of characters and settings in the worlds are nobody's words but the tests'.
MADE_UP = ("MockHero",)
#: How often the whole screen is read. The log and the reasons are read in every step.
EVERY = 25


@cache
def names() -> tuple[str, ...]:
    """What the game itself writes with Latin letters."""
    tables = json.loads(files("ro_agent.config").joinpath("demo_catalog.json").read_text(encoding="utf-8"))["domains"]
    found = {str(row[2]) for table in tables.values() for row in table["rows"] if row[2]}
    return (*MADE_UP, *sorted(name for name in found if re.search("[A-Za-z]", name)))


def _worlds() -> list[str]:
    import same_decisions

    return [name for name, world in same_decisions.worlds().items() if world.steps]


class Reader:
    """Everything that a view has to say, each text once."""

    def __init__(self) -> None:
        self.found: dict[str, str] = {}
        self._news, self._book, self._seen = News(), digest.LogBook(), 0

    def add(self, where: str, *texts: object) -> None:
        for text in texts:
            for row in str(text).split("\n"):
                if row.strip():
                    self.found.setdefault(row.strip(), where)

    def read(self, view: DashboardView) -> None:
        self._seen += 1
        self.add("狀態", view.state_reason, view.errand or "", *view.config_errors, *view.config_warnings, *view.to_do)
        self.add("紀錄", *(f"{line.category} {line.text}" for line in view.log[-8:]))
        if (made := view.decision) is not None:
            self.add("原因", made.reason, *(f"{rule.label}：{rule.reason}" for rule in made.skipped))
            if made.intent is not None:
                self.add("動作", made.intent.label, made.intent.reason)
        for toast in self._news.hear(view):
            self.add("通知", toast.title, toast.text)
        if self._seen % EVERY == 1:
            self._read_all(view)

    def _read_all(self, view: DashboardView) -> None:
        self.add("詳情", panels.details(view).plain)
        self.add("標頭", parts.header(view, 220).plain, parts.status(view, 220, None, False, brief=False).plain)
        self.add("總覽", hero.hero(view, 200, 12).plain, parts.character(view, 160).plain)
        self.add("收益", parts.income(view, 160, 12).plain, parts.stocks(view, 160, 40).plain)
        self.add("戰果", parts.haul(view, [*self._news.happened], 160, 90).plain)
        if view.play is not None:
            self.add("背包", *(f"{thing.name}：{thing.why}" for thing in view.play.survey.bag or ()))
        for row in client_panel.rows(view):
            self.add("遊戲內面板", *(value for key, value in row.items() if key in ("text", "label", "value")))
            if row["type"] == "table":
                self.add("遊戲內面板", *(cell for line in row["rows"] for cell in line))  # type: ignore[union-attr]
        for told in view.settings:
            self.add("設定", parts.setting(told).plain)


def _wrong(found: dict[str, str]) -> list[str]:
    settings = ("設定",)
    return [
        f"{where}　{'、'.join(bad)}：{text[:160]}"
        for text, where in found.items()
        if (bad := faults(text, names(), settings=where in settings))
    ]


@pytest.mark.parametrize("name", _worlds())
async def test_what_a_run_shows_is_chinese(name: str, monkeypatch: pytest.MonkeyPatch, tmp_path: Path) -> None:
    import same_decisions

    reader, view_of = Reader(), Controller.view

    def view(self: Controller) -> DashboardView:
        reader.read(found := view_of(self))
        return found

    monkeypatch.setattr(Controller, "view", view)
    world = same_decisions.worlds()[name]
    await world.play(world.steps, tmp_path)
    assert len(reader.found) > 20
    assert not (wrong := _wrong(reader.found)), "\n".join(wrong)


# --- the pages -------------------------------------------------------------------------------------


def _rows(svg: str) -> Iterator[str]:
    """The text of a picture of the console, row by row."""
    rows: dict[str, list[str]] = {}
    for y, text in re.findall(r'<text [^>]*\by="([\d.]+)"[^>]*>(.*?)</text>', svg, re.DOTALL):
        rows.setdefault(y, []).append(unescape(text).replace("\xa0", " "))
    yield from ("　".join(parts) for parts in rows.values())


#: What to press for each page and dialog.
PAGES = {
    "總覽": ("1",),
    "紀錄": ("2",),
    "物品": ("3",),
    "設定": ("4",),
    "詳情": ("5",),
    "停止前先問": ("f3",),
    "重載設定": ("f4",),
    "換方案": ("f5",),
    "切換模式": ("f7",),
    "換情境": ("f8",),
    "指令": ("ctrl+p",),
}


@pytest.mark.parametrize("page", PAGES)
async def test_a_page_of_the_console_is_chinese(page: str) -> None:
    from ui_demo import demo_view, party
    from ui_fakes import FakeController

    from ro_agent.ui.dashboard import AgentConsole
    from ro_agent.ui.runner import Runner

    class Forever:
        def delay(self) -> float:
            return 3600.0

    app = AgentConsole(
        Runner(FakeController(demo_view(live=LiveStatus(party=party(3)))), Forever()),
        profiles=lambda: ("弓手練功", "新手練功"),
        scenarios=[("low-hp", "低血量"), ("no-ammo", "缺箭")],
        redraw_sec=3600,
    )
    async with app.run_test(size=(220, 70)) as pilot:
        await pilot.pause()
        app.redraw()
        for key in PAGES[page]:
            await pilot.press(key)
            await app.workers.wait_for_complete()
            await pilot.pause()
            app.redraw()
            await pilot.pause()
        svg = app.export_screenshot()
    await app.runner.close()
    found = dict.fromkeys((row.strip() for row in _rows(svg) if row.strip()), page)
    wrong = [
        f"{'、'.join(bad)}：{text}"
        for text in found
        if (bad := faults(text, names(), settings=page in ("設定", "重載設定")))
    ]
    assert found
    assert not wrong, "\n".join(wrong)
