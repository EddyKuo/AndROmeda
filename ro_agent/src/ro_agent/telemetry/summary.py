"""What a replay came to, as it looks in a terminal without the full screen."""

from __future__ import annotations

import json
from typing import Any

from rich.console import Group, RenderableType
from rich.table import Table
from rich.text import Text

from ro_agent.telemetry.replay_runner import VERDICTS, Difference, ReplayReport, Verdict

UNKNOWN = "未知"

_COLOURS = {
    Verdict.SAME: "green",
    Verdict.DIFFERENT: "red",
    Verdict.INCOMPLETE: "yellow",
    Verdict.VIOLATION: "red",
}
_KINDS = {"decision": "決策", "submission": "操作"}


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


def render(report: ReplayReport) -> RenderableType:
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
