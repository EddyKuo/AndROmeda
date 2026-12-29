"""Reads the statistics file as somebody else would: the agent only writes it."""

from __future__ import annotations

import contextlib
import sqlite3
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from ro_agent.engine.types import Mode, SourceKind
from ro_agent.engine.view import RunStats
from ro_agent.telemetry.stats_store import FILE_NAME


@dataclass(frozen=True, slots=True)
class Count:
    """How often something was seen in a run, and how much of it."""

    kind: str
    subject: str
    # False: not known whose it was.
    attributed: bool
    times: int
    amount: int


@dataclass(frozen=True, slots=True)
class KeptRun:
    run_id: str
    server: str
    # The alias.
    character: str
    profile: str
    source: SourceKind
    mode: Mode
    started_at_ms: int
    ended_at_ms: int | None
    outcome: str | None
    lost: int
    stats: RunStats
    counts: tuple[Count, ...]
    recording: str | None
    recording_complete: bool


def kept(folder: Path, table: str, more: str = "") -> list[dict[str, Any]]:
    with contextlib.closing(sqlite3.connect(folder / FILE_NAME)) as db:
        db.row_factory = sqlite3.Row
        return [dict(row) for row in db.execute(f"SELECT * FROM {table} {more}")]


def kept_runs(folder: Path) -> list[KeptRun]:
    """In the order they were begun. ``await stats.start()`` first, or what is still queued is not there."""
    items, counts = kept(folder, "run_items"), kept(folder, "run_counts", "ORDER BY kind, attributed DESC, subject")
    recordings = {row["run_id"]: row for row in kept(folder, "recordings")}
    found = []
    for row in kept(folder, "runs", "ORDER BY rowid"):
        run_id, recording = row["run_id"], recordings.get(row["run_id"])
        found.append(
            KeptRun(
                run_id=run_id,
                server=row["server"],
                character=row["character"],
                profile=row["profile"],
                source=SourceKind(row["source"]),
                mode=Mode(row["mode"]),
                started_at_ms=row["started_at_ms"],
                ended_at_ms=row["ended_at_ms"],
                outcome=row["outcome"],
                lost=row["lost"],
                stats=RunStats(
                    active_ms=row["active_ms"],
                    kills=row["kills"],
                    deaths=row["deaths"],
                    base_exp_gained=row["base_exp_gained"],
                    job_exp_gained=row["job_exp_gained"],
                    base_exp_per_hour=row["base_exp_per_hour"],
                    zeny_spent=row["zeny_spent"],
                    items_used={one["item_id"]: one["amount"] for one in items if one["run_id"] == run_id},
                ),
                counts=tuple(
                    Count(one["kind"], one["subject"], bool(one["attributed"]), one["times"], one["amount"])
                    for one in counts
                    if one["run_id"] == run_id
                ),
                recording=None if recording is None else recording["path"],
                recording_complete=recording is not None and bool(recording["complete"]),
            )
        )
    return found
