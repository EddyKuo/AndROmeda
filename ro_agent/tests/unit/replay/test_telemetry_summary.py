from __future__ import annotations

from replay_fakes import MemoryFile, engine, record_run
from rich.console import Console, RenderableType

from ro_agent.telemetry.replay_runner import Difference, ReplayReport, Verdict, run_replay
from ro_agent.telemetry.summary import render


def shown(what: RenderableType) -> str:
    console = Console(width=100, color_system=None, force_terminal=False)
    with console.capture() as capture:
        console.print(what)
    return capture.get()


def test_text_from_the_game_is_neither_markup_nor_control_codes() -> None:
    report = ReplayReport(
        "a.jsonl", "[red]假的[/red]\x1b[2J\r", Verdict.SAME, True, (), 5, 5, 5, 5, 5, 0, 1, 1, 0, (), (),
    )  # fmt: skip
    text = shown(render(report))
    assert "[red]假的[/red]" in text
    assert "\x1b" not in text


async def test_replay_reports() -> None:
    file = MemoryFile()
    await record_run(file)
    report = await run_replay(file.recording(), engine())
    text = shown(render(report))
    assert "決策一致" in text
    assert "比較 12 個，0 個不同" in text


def test_differences_are_listed() -> None:
    report = ReplayReport(
        "a.jsonl", "run-1", Verdict.DIFFERENT, True, (), 5, 5, 5, 5, 5, 1, 1, 1, 0,
        (Difference(3, "decision", "intent.args.x", 5, None), Difference(None, "submission", "", "run-1-2", None)),
        (), ("版本不同",),
    )  # fmt: skip
    text = shown(render(report))
    for part in ("決策不同", "intent.args.x", "整筆", "run-1-2", "版本不同"):
        assert part in text


def test_an_incomplete_replay_does_not_look_like_a_match() -> None:
    report = ReplayReport(
        "a.jsonl", "run-1", Verdict.INCOMPLETE, False, ("第 9 行沒有寫完",), 5, 5, 5, 5, 0, 0, 1, 1, 0, (), (),
    )  # fmt: skip
    text = shown(render(report))
    assert "沒有比較" in text
    assert "第 9 行沒有寫完" in text
    assert "一致" not in text
