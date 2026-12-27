from __future__ import annotations

import json
from pathlib import Path

from replay_fakes import MemoryFile, engine, full_frame, record_run
from rich.console import Console, RenderableType

from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import DashboardView, RunStats
from ro_agent.telemetry.recorder import NullRecorder, RecordingStatus
from ro_agent.telemetry.replay_runner import Difference, ReplayReport, Verdict, run_replay
from ro_agent.telemetry.summary import render, report_dict, summarize_run


def shown(what: RenderableType) -> str:
    console = Console(width=100, color_system=None, force_terminal=False)
    with console.capture() as capture:
        console.print(what)
    return capture.get()


def view(**changes: object) -> DashboardView:
    return DashboardView(  # type: ignore[arg-type]
        **{
            "source": SourceKind.MOCK,
            "mode": Mode.ACTIVE,
            "run_state": RunState.PAUSED,
            "state_reason": "玩家接管",
            "profile_name": "bow_ranged",
            **changes,
        }
    )


def test_a_run_summary_says_unknown_and_never_zero_for_it() -> None:
    stats = RunStats(3_723_000, 1234, 0, None, 5, None, 0, {504: 2, 1750: 40})
    summary = summarize_run("run-1", view(stats=stats, open_tickets=full_frame().tickets), NullRecorder().status)
    text = shown(render(summary, {504: "白色藥水"}))
    assert "01:02:03" in text
    assert "1,234" in text
    assert "白色藥水 × 2、#1750 × 40" in text
    lines = {line.split()[0]: line for line in text.splitlines() if line.strip()}
    assert "未知" in lines["Base"]
    assert "樣本不足" in lines["經驗／時"]
    assert "1 筆：r-1" in text
    assert "錄製檔" not in text
    plain = summary.to_dict()
    assert plain["stats"]["base_exp_gained"] is None
    assert json.loads(json.dumps(plain)) == plain


def test_an_incomplete_recording_is_said_out_loud() -> None:
    status = RecordingStatus(Path("replays/run-1.jsonl"), False, 3, 10, "寫入跟不上")
    text = shown(render(summarize_run("run-1", view(), status)))
    assert "不完整，遺失 3 筆：寫入跟不上" in text


def test_text_from_the_game_is_neither_markup_nor_control_codes() -> None:
    text = shown(render(summarize_run("run-1", view(state_reason="[red]假的[/red]\x1b[2J\r"))))
    assert "[red]假的[/red]" in text
    assert "\x1b" not in text


async def test_replay_reports() -> None:
    file = MemoryFile()
    await record_run(file)
    report = await run_replay(file.recording(), engine())
    text = shown(render(report))
    assert "決策一致" in text
    assert "比較 12 個，0 個不同" in text
    assert report_dict(report)["verdict"] == "same"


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
