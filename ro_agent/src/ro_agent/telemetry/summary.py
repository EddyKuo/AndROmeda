"""What a finished run or replay came to: plain data, and how it looks in a terminal without the full screen."""

from __future__ import annotations

import json
from collections.abc import Mapping
from dataclasses import asdict, dataclass
from typing import Any

from rich.console import Group, RenderableType
from rich.table import Table
from rich.text import Text

from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import DashboardView, RunStats
from ro_agent.telemetry.recorder import RecordingStatus
from ro_agent.telemetry.replay_runner import VERDICTS, Difference, ReplayReport, Verdict

UNKNOWN = "未知"

_SOURCES = {SourceKind.MOCK: "模擬", SourceKind.REPLAY: "重播", SourceKind.LIVE: "連線"}
_MODES = {Mode.OBSERVE: "觀察", Mode.ACTIVE: "執行"}
_STATES = {
    RunState.DISABLED: "停用",
    RunState.READY: "待命",
    RunState.RUNNING: "執行中",
    RunState.PAUSED: "暫停",
    RunState.RECOVERING: "恢復中",
    RunState.STOPPING: "停止中",
    RunState.FAULTED: "故障",
}
_COLOURS = {
    Verdict.SAME: "green",
    Verdict.DIFFERENT: "red",
    Verdict.INCOMPLETE: "yellow",
    Verdict.VIOLATION: "red",
}
_KINDS = {"decision": "決策", "submission": "操作"}


@dataclass(frozen=True, slots=True)
class RunSummary:
    run_id: str
    source: SourceKind
    mode: Mode
    profile: str
    state: RunState
    state_reason: str
    stats: RunStats
    # Operations whose result is still not known.
    open_operations: tuple[str, ...]
    recording: RecordingStatus | None = None

    def to_dict(self) -> dict[str, Any]:
        return _plain(self)


def summarize_run(run_id: str, view: DashboardView, recording: RecordingStatus | None = None) -> RunSummary:
    """Ask for ``recording`` after the recorder is closed: only then is it known to be complete."""
    return RunSummary(
        run_id=run_id,
        source=view.source,
        mode=view.mode,
        profile=view.profile_name,
        state=view.run_state,
        state_reason=view.state_reason,
        stats=view.stats,
        open_operations=tuple(ticket.operation_id for ticket in view.open_tickets),
        recording=recording if recording is not None and recording.path is not None else None,
    )


def report_dict(report: ReplayReport) -> dict[str, Any]:
    return _plain(report)


def _plain(value: Any) -> dict[str, Any]:
    plain: dict[str, Any] = json.loads(json.dumps(asdict(value), ensure_ascii=False, default=str))
    return plain


def render(value: RunSummary | ReplayReport, item_names: Mapping[int, str] | None = None) -> RenderableType:
    if isinstance(value, RunSummary):
        return _render_run(value, item_names or {})
    return _render_replay(value)


def _text(value: object, style: str = "") -> Text:
    """Never markup, and no control characters: some of this comes from the game."""
    return Text("".join(c if c.isprintable() else " " for c in str(value)), style=style)


def _grid(rows: list[tuple[str, object]]) -> Table:
    table = Table.grid(padding=(0, 2))
    table.add_column(style="dim", no_wrap=True)
    table.add_column()
    for name, value in rows:
        table.add_row(_text(name), value if isinstance(value, Text) else _text(value))
    return table


def _number(value: int | None, missing: str = UNKNOWN) -> str:
    return missing if value is None else f"{value:,}"


def _duration(ms: int) -> str:
    seconds = ms // 1000
    return f"{seconds // 3600:02}:{seconds // 60 % 60:02}:{seconds % 60:02}"


def _render_run(run: RunSummary, item_names: Mapping[int, str]) -> RenderableType:
    stats = run.stats
    used = "、".join(f"{item_names.get(i, f'#{i}')} × {n:,}" for i, n in sorted(stats.items_used.items()))
    rows: list[tuple[str, object]] = [
        ("趟次", run.run_id),
        ("來源", f"{_SOURCES[run.source]}｜{_MODES[run.mode]}"),
        ("方案", run.profile),
        ("狀態", f"{_STATES[run.state]}　{run.state_reason}".rstrip()),
        ("有效時間", _duration(stats.active_ms)),
        ("擊殺／死亡", f"{stats.kills:,}／{stats.deaths:,}"),
        ("Base 經驗", _number(stats.base_exp_gained)),
        ("Job 經驗", _number(stats.job_exp_gained)),
        ("經驗／時", _number(stats.base_exp_per_hour, "樣本不足")),
        ("花費 Zeny", _number(stats.zeny_spent)),
        ("耗用物品", used or "無"),
    ]
    if run.open_operations:
        rows.append(("結果未明", _text(f"{len(run.open_operations)} 筆：{'、'.join(run.open_operations)}", "yellow")))
    if run.recording is not None:
        rows.append(("錄製檔", run.recording.path))
        if not run.recording.complete:
            why = run.recording.problem or "原因不明"
            rows.append(("", _text(f"不完整，遺失 {run.recording.lost:,} 筆：{why}", "yellow")))
    return Group(Text("本趟摘要", style="bold"), _grid(rows))


def _render_replay(report: ReplayReport) -> RenderableType:
    verdict, colour = VERDICTS[report.verdict], _COLOURS[report.verdict]
    rows: list[tuple[str, object]] = [
        ("錄製檔", report.recording or UNKNOWN),
        ("趟次", report.run_id),
        ("結論", _text(verdict, f"bold {colour}")),
        ("影格", f"{report.frames:,}／{report.total_frames:,}"),
    ]
    if report.decisions_compared:
        rows.append(("決策", f"比較 {report.decisions_compared:,} 個，{report.decisions_different:,} 個不同"))
        rows.append(("操作", f"錄製 {report.submissions_recorded:,} 筆，{report.submissions_different:,} 筆不同"))
    else:
        rows.append(("決策", f"重算 {report.decisions_replayed:,} 個，沒有比較"))
    rows += [("不完整", _text(problem, "yellow")) for problem in report.problems]
    rows += [("違反", _text(violation, "red")) for violation in report.violations]
    rows += [("備註", note) for note in report.notes]
    parts: list[RenderableType] = [Text("重播結果", style="bold"), _grid(rows)]
    if report.differences:
        table = Table(title="最先出現的差異", title_justify="left", title_style="")
        for name in ("影格", "種類", "欄位", "錄製", "重播"):
            table.add_column(name, overflow="fold")
        for difference in report.differences:
            table.add_row(*_difference_row(difference))
        parts.append(table)
    return Group(*parts)


def _difference_row(difference: Difference) -> tuple[Text, ...]:
    return (
        _text("" if difference.frame_index is None else difference.frame_index),
        _text(_KINDS[difference.kind]),
        _text(difference.field or "整筆"),
        _text(_value(difference.recorded)),
        _text(_value(difference.replayed)),
    )


def _value(value: Any) -> str:
    if value is None:
        return "無"
    return value if isinstance(value, str) else json.dumps(value, ensure_ascii=False)
