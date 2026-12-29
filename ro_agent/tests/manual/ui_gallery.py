"""Pictures of every page of the console, of the start menu and of the panel in the game, to be looked at by a person.

    python tests/manual/ui_gallery.py OUT_FOLDER [--size 140x46] [--only 總覽] [--replay RECORDING [--steps 1500]]

Each picture is an SVG; with Edge or Chrome on this computer a PNG of it as well. Nothing is played: the views are
made up (tests/ui/ui_demo.py). With a recording of a live run there are the pages of the console as they were after so
many steps of it: true words and lengths, which showed what no made-up view had. README.md tells more.
"""

from __future__ import annotations

import argparse
import asyncio
import queue
import re
import subprocess
import sys
import tempfile
from collections.abc import Awaitable, Callable
from html import escape, unescape
from pathlib import Path
from typing import Any

from rich.cells import cell_len

TESTS = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(TESTS.parent / "src"), str(TESTS / "ui")]

BROWSERS = (
    Path("C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"),
    Path("C:/Program Files/Google/Chrome/Application/chrome.exe"),
)
# Textual asks for a font from the web; what Windows has will do.
FONT = "Cascadia Mono, Consolas, Microsoft JhengHei, monospace"

# rich gives every letter one cell; a Chinese one has two.
_TEXT = re.compile(r'textLength="([\d.]+)"([^>]*)>([^<]*)<')
Save = Callable[[str, str], None]


def _as_wide_as_its_cells(found: re.Match[str]) -> str:
    text = unescape(found[3])
    width = float(found[1]) / max(1, len(text)) * cell_len(text)
    return f'textLength="{width:.1f}"{found[2]}>{found[3]}<'


async def console(size: tuple[int, int], save: Save) -> None:
    from ui_demo import demo_view, party
    from ui_fakes import FakeController

    from ro_agent.app import Options, make_loader
    from ro_agent.config.listing import setting_rows
    from ro_agent.engine.types import Mode, RunState
    from ro_agent.engine.view import LiveStatus
    from ro_agent.ui.dashboard import AgentConsole
    from ro_agent.ui.runner import Runner

    class Forever:
        def delay(self) -> float:
            return 3600.0

    async def shoot(name: str, view: Any, *keys: str, settle: Callable[[Any], Awaitable[None]] | None = None) -> None:
        app = AgentConsole(
            Runner(FakeController(view), Forever()),
            profiles=lambda: ("弓手練功", "新手練功", "單張地圖"),
            scenarios=[("low-hp", "低血量"), ("no-ammo", "缺箭")],
            redraw_sec=3600,
        )
        async with app.run_test(size=size) as pilot:
            await pilot.pause()
            app.redraw()
            await pilot.pause()
            for key in keys:
                await pilot.press(key)
                await app.workers.wait_for_complete()
                await pilot.pause()
                app.redraw()
                await pilot.pause()
            if settle is not None:
                await settle(app)
                await pilot.pause()
            save(name, app.export_screenshot(title=name))
        await app.runner.close()

    view = demo_view()
    for key, name in (("1", "總覽"), ("2", "紀錄"), ("3", "物品"), ("4", "設定"), ("5", "詳情")):
        await shoot(f"主控台-{key}-{name}", view, key)
    await shoot("主控台-6-組隊", demo_view(live=LiveStatus(party=party(5))))
    await shoot("主控台-7-換方案", view, "f5")
    await shoot("主控台-8-指令", view, "ctrl+p")
    await shoot("主控台-9-重載設定", view, "f4")
    # All of a plan that comes with the program, for its true words and lengths.
    real = make_loader(Options(read_only=True)).load("全自動")
    await shoot("主控台-10-真的設定", demo_view(settings=setting_rows(real)), "4")
    wants = "Base 和 Job 都滿級了，不會再升，現在只賺錢。要繼續，在方案寫「job_change: 神射手」（會先去轉生）"
    await shoot("主控台-11-要你處理", demo_view(to_do=(wants,)))
    wrong = ("設定.yaml 第 12 行第 5 欄：不認得的欄位「lock_mpa」，你是不是指「lock_map」？",)
    paused = demo_view(run_state=RunState.PAUSED, state_reason="玩家手動操作，交回控制權", lease="無")
    await shoot("主控台-12-暫停", paused)
    asked = demo_view(run_state=RunState.READY, state_reason="等待授權", lease="等待授權", config_errors=wrong)
    await shoot("主控台-13-等待授權", asked)
    await shoot("主控台-14-觀察", demo_view(mode=Mode.OBSERVE, lease="無"))


async def replay(size: tuple[int, int], save: Save, recording: Path, steps: int) -> None:
    from ro_agent.app import Options, _open_replay
    from ro_agent.ui.dashboard import AgentConsole
    from ro_agent.ui.runner import Runner

    class Forever:
        def delay(self) -> float:
            return 3600.0

    controller = _open_replay(Options(replay=recording), paused=False).controller
    await controller.start()
    for _ in range(steps):
        if not await controller.step():
            break
    app = AgentConsole(Runner(controller, Forever()), profiles=tuple, redraw_sec=3600)
    async with app.run_test(size=size) as pilot:
        for key, name in (("1", "總覽"), ("2", "紀錄"), ("3", "物品"), ("4", "設定"), ("5", "詳情")):
            await pilot.press(key)
            await pilot.pause()
            app.redraw()
            await pilot.pause()
            save(f"重播-{key}-{name}", app.export_screenshot(title=name))
    await app.runner.close()


async def menu(size: tuple[int, int], save: Save) -> None:
    from ro_agent.starter_help import ACCOUNT, MENU
    from ro_agent.ui.look import Look
    from ro_agent.ui.start import Question, StartScreen

    questions = (
        ("開始選單-1", Question("要做什麼？", rows=MENU, back="離開")),
        ("開始選單-2", Question("帳號", said=("這個方案還沒有帳號。",), rows=ACCOUNT)),
        ("開始選單-3", Question("角色名稱：")),
    )
    for name, question in questions:
        app = StartScreen(queue.SimpleQueue(), question, Look())
        async with app.run_test(size=size) as pilot:
            await pilot.pause()
            save(name, app.export_screenshot(title=name))


def panel(save: Save) -> None:
    """As plain as the rows are: the game draws them in its own way."""
    from ui_demo import demo_view

    from ro_agent.ui.client_panel import rows

    tones = {"good": "#5b5", "warn": "#db4", "bad": "#e66", "dim": "#999", "normal": "#eee"}
    told = []
    for row in rows(demo_view()):
        colour = tones[str(row.get("tone", "normal"))]
        if row["type"] == "table":
            told += ["　".join(str(cell) for cell in line) for line in (row["columns"], *row["rows"])]
            continue
        words = str(row.get("text") or f"{row.get('label')}　{row.get('value')}")
        told.append(f'<tspan fill="{colour}">{escape(words)}</tspan>')
    lines = "".join(f'<text x="12" y="{24 + 20 * at}" fill="#eee">{text}</text>' for at, text in enumerate(told))
    height = 24 + 20 * len(told)
    save(
        "遊戲內面板",
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 420 {height}" font-family="Microsoft JhengHei" '
        f'font-size="14"><rect width="420" height="{height}" fill="#1c222b"/>{lines}</svg>',
    )


def to_png(svg: Path, browser: Path, profile: str) -> None:
    text = svg.read_text(encoding="utf-8")
    found = re.search(r'viewBox="0 0 ([\d.]+) ([\d.]+)"', text)
    assert found is not None
    width, height = int(float(found[1])) + 1, int(float(found[2])) + 1
    # The window has a frame of its own, also without a head.
    page = Path(profile) / "page.html"
    page.write_text(f"<body style='margin:0;width:{width}px'>{text}</body>", encoding="utf-8")
    out = svg.with_suffix(".png")
    subprocess.run(
        [
            str(browser),
            "--headless=new",
            "--hide-scrollbars",
            "--disable-gpu",
            "--no-first-run",
            f"--user-data-dir={profile}/browser",
            f"--window-size={width + 20},{height + 20}",
            f"--screenshot={out}",
            page.as_uri(),
        ],
        check=False,
        capture_output=True,
        timeout=60,
    )


def main() -> None:
    asked = argparse.ArgumentParser(description="每一頁畫面的圖")
    asked.add_argument("out", type=Path)
    asked.add_argument("--size", default="140x46")
    asked.add_argument("--only", default="")
    asked.add_argument("--replay", type=Path)
    asked.add_argument("--steps", type=int, default=1_500)
    given = asked.parse_args()
    given.out.mkdir(parents=True, exist_ok=True)
    width, height = (int(part) for part in given.size.split("x"))
    made: list[Path] = []

    def save(name: str, svg: str) -> None:
        if given.only in name:
            svg = re.sub(r"@font-face \{.*?\}\s*", "", svg, flags=re.DOTALL).replace("Fira Code, monospace", FONT)
            svg = _TEXT.sub(_as_wide_as_its_cells, svg)
            (path := given.out / f"{name}.svg").write_text(svg, encoding="utf-8")
            made.append(path)

    if given.replay is not None:
        asyncio.run(replay((width, height), save, given.replay, given.steps))
    else:
        asyncio.run(console((width, height), save))
        asyncio.run(menu((width, height), save))
        panel(save)
    browser = next((path for path in BROWSERS if path.is_file()), None)
    if browser is not None:
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
            for path in made:
                to_png(path, browser, profile)
    print("\n".join(str(path) for path in made))


if __name__ == "__main__":
    main()
