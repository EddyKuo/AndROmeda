"""Where does ro-agent stand still? Reads its recordings (state/replays/*.jsonl, docs 267 section 6) and lists every
stretch in which the character neither walked, fought, cast, talked nor traded, with the map, the cell and what the
agent said meanwhile.

    python tools/testing/agent_stalls.py FILES_OR_FOLDERS... [--since 20261226-0900] [--least 5] [--jobs 4]
                                         [--out rows.jsonl] [--right] [--top 40] [--by map]

A stretch with a reason that is right (a quest that counts the minutes, a rest that brings HP or SP back, lying dead,
being stunned) is counted by itself and shown with --right. Time in which no new data came is not the agent's: the
whole PC stops now and then. That goes for a gap in the recording as well as for data that is too old.

A second list, "pacing": it walked for longer than --pacing seconds and did nothing else, and never left a few cells.
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import re
import sys
from collections import Counter, defaultdict
from collections.abc import Iterable, Iterator
from concurrent.futures import ProcessPoolExecutor
from dataclasses import asdict, dataclass, field
from functools import partial
from typing import Any

# No frame for so long, or data that old: the client or the PC stood still, not the agent (planner.MAX_AGE_MS).
GAP_MS = 2_000
# Farther than this from the middle is going somewhere.
PACING_CELLS = 6
# What only tries to walk is no sign of life by itself: the cell has to change.
WALKS = frozenset({"navigate", "cancel_navigation", "move_to", "attack", "stop_attack"})
OURS = frozenset({"DamageObserved", "SkillUsed", "CastStarted"})
DONE = frozenset({"ItemUsed", "ZenyChanged", "BagChanged", "DialogOpened", "DialogClosed", "MapChanged"})
# Sections whose change means that something was done or answered.
SIGNS = ("dialog", "shop", "storage", "cart", "login", "party_info")
POINTS = ("status_points", "skill_points", "trait_points", "job_id", "base_level", "job_level", "sitting")
# What the agent says when the wait is right: the game or the script asks for it.
RIGHT = (
    ("任務規定的等待", re.compile("規定|倒數|冷卻|要我們等|試煉.*，等 # 秒|等候室|輪到|考場.*有人|等怪|還要等|關，等|等波利|等測驗|留 SP")),
    ("倒下", re.compile("^倒下|用復活術|等待復活")),
    ("異常狀態", re.compile("昏迷|冰凍|冰住|石化|睡眠|不能施法|不能動")),
    ("等隊友", re.compile("隊友|隊長|隊伍|隊員|組隊|邀請|入隊|等〔")),
    ("躲著等", re.compile("冰牆|冰還|隱匿|躲")),
    ("休息", re.compile("休息|坐下|先回血")),
)
NUMBER = re.compile(r"\d[\d,.]*")


@dataclass
class Stretch:
    run: str
    file: str
    at_s: int
    seconds: float
    map: str
    cell: tuple[int, int] | None
    # still, or pacing.
    kind: str
    # Empty: no good reason is known.
    right: str
    reason: str
    # Without its numbers, to be counted.
    cause: str
    # What was sent meanwhile, and how often.
    sent: dict[str, int]
    level: int | None
    job: int | None


@dataclass
class _Open:
    """The stretch going on."""

    since: int
    # Without the time in which no data came.
    ms: int = 0
    # By the reason without its numbers, or a countdown would be a new one each second; and the first of each as it was.
    said: Counter[str] = field(default_factory=Counter)
    words: dict[str, str] = field(default_factory=dict)
    sent: Counter[str] = field(default_factory=Counter)
    recovered: bool = False
    # Of a pacing one.
    cells: list[tuple[int, int]] = field(default_factory=list)


def lines(path: str) -> Iterator[dict[str, Any]]:
    with open(path, encoding="utf-8", errors="replace") as file:
        for line in file:
            # They are large and tell nothing here.
            if line.startswith(('{"type":"profile"', '{"type":"header"')):
                continue
            try:
                yield json.loads(line)
            except ValueError:
                # The last line of a run that is still going on.
                continue


def cause_of(reason: str) -> str:
    return NUMBER.sub("#", reason)[:110]


def right_reason(said: Counter[str], recovered: bool) -> str:
    text = said.most_common(1)[0][0] if said else ""
    for name, pattern in RIGHT:
        if pattern.search(text) and (name != "休息" or recovered):
            return name
    return ""


class Watch:
    """Feed it the records of one file in order; the stretches come out in ``found``."""

    def __init__(self, run: str, file: str, least: float = 5, pacing: float = 30) -> None:
        self.run, self.file, self.least, self.pacing_s = run, file, least, pacing
        self.found: list[Stretch] = []
        self.played_ms = self.lost_ms = 0
        self.me: dict[str, Any] = {}
        self.first: int | None = None
        self.now = 0
        self.observed = 0
        self.running = False
        self.scene: str | None = None
        self.ready: bool | None = None
        self.reason = ""
        self.still: _Open | None = None
        self.walk: _Open | None = None

    def feed(self, record: dict[str, Any]) -> None:
        kind = record.get("type")
        if kind == "state":
            self.running = record["state"] == "running"
            if not self.running:
                self._end()
        elif kind == "decision":
            self.reason = record["decision"].get("reason") or ""
        elif kind == "submitted":
            sent = record["intent"]["kind"]
            for part in (self.still, self.walk):
                if part is not None:
                    part.sent[sent] += 1
            if sent not in WALKS:
                self._sign(moved=False)
        elif kind in ("frame", "changes"):
            self._frame(record["frame"])

    def _frame(self, new: dict[str, Any]) -> None:
        now = new.get("now_ms", self.now)
        self.first = now if self.first is None else self.first
        passed, self.now = now - self.now if self.now else 0, now
        self.observed = new.get("observed_ms", self.observed)
        before, me = self.me, new.get("self")
        if isinstance(me, dict):
            self.me = {**before, **me}
        self.scene, self.ready = new.get("scene", self.scene), new.get("ready", self.ready)
        playing = self.running and self.scene in (None, "map") and self.ready is not False
        if not playing or self.me.get("map") is None:
            self._end()
            return
        if passed > GAP_MS or now - self.observed > GAP_MS:
            # Nobody could have done anything.
            self.lost_ms += passed
            passed = 0
        self.played_ms += passed
        for part in (self.still, self.walk):
            if part is not None and passed:
                part.ms += passed
                cause = cause_of(self.reason)
                part.said[cause] += passed
                part.words.setdefault(cause, self.reason)
        if self.still is not None and any((self.me.get(k) or 0) > (before.get(k) or 0) for k in ("hp", "sp")):
            self.still.recovered = True
        if self._acted(new, before):
            self._sign(moved=False)
        elif any(self.me.get(k) != before.get(k) for k in ("map", "cell")):
            self._sign(moved=True)
        self.still = self.still or _Open(now)
        self.walk = self.walk or _Open(now)
        if (cell := self.me.get("cell")) is not None and (not self.walk.cells or self.walk.cells[-1] != tuple(cell)):
            self.walk.cells.append(tuple(cell))
            middle = [sum(axis) / len(self.walk.cells) for axis in zip(*self.walk.cells, strict=True)]
            if any(abs(a - b) > PACING_CELLS for a, b in zip(middle, cell, strict=True)):
                self._close(self.walk, "pacing")
                self.walk = _Open(now, cells=[tuple(cell)])

    def _acted(self, new: dict[str, Any], before: dict[str, Any]) -> bool:
        if self.me.get("casting") or any(self.me.get(k) != before.get(k) for k in POINTS):
            return True
        if any(new.get(name) is not None for name in SIGNS):
            return True
        for event in new.get("events") or ():
            if event["type"] in DONE or (event["type"] in OURS and (event.get("data") or {}).get("source") == "self"):
                return True
        return False

    def _sign(self, moved: bool) -> None:
        if self.still is not None:
            self._close(self.still, "still")
        self.still = _Open(self.now)
        if not moved:
            if self.walk is not None:
                self._close(self.walk, "pacing")
            self.walk = None

    def _end(self) -> None:
        for part, kind in ((self.still, "still"), (self.walk, "pacing")):
            if part is not None:
                self._close(part, kind)
        self.still = self.walk = None

    def _close(self, part: _Open, kind: str) -> None:
        if part.ms < 1000 * (self.least if kind == "still" else self.pacing_s):
            return
        if kind == "pacing" and len(part.cells) < 4:
            # It stood, and is in the other list.
            return
        cause = part.said.most_common(1)[0][0] if part.said else ""
        cell = self.me.get("cell")
        if kind == "pacing" and part.cells:
            cell = part.cells[len(part.cells) // 2]
        self.found.append(
            Stretch(
                self.run,
                self.file,
                (part.since - (self.first or 0)) // 1000,
                round(part.ms / 1000, 1),
                self.me.get("map") or "",
                tuple(cell) if cell else None,
                kind,
                right_reason(part.said, part.recovered),
                part.words.get(cause, ""),
                cause,
                dict(part.sent),
                self.me.get("base_level"),
                self.me.get("job_id"),
            )
        )


def scan(path: str, least: float = 5, pacing: float = 30) -> tuple[int, int, list[Stretch]]:
    """Seconds played, seconds without data, and what was found."""
    parts = os.path.normpath(path).split(os.sep)
    run = parts[parts.index("live") + 1] if "live" in parts[:-2] else os.path.basename(os.path.dirname(path))
    watch = Watch(run, os.path.basename(path)[:15], least, pacing)
    for record in lines(path):
        watch.feed(record)
    watch._end()
    return watch.played_ms // 1000, watch.lost_ms // 1000, watch.found


def files(places: Iterable[str], since: str, until: str = "") -> list[str]:
    found = []
    for place in places:
        inside = glob.glob(os.path.join(place, "**", "replays", "*.jsonl"), recursive=True)
        found += inside if os.path.isdir(place) else [place]
    names = {path: os.path.basename(path) for path in found}
    return sorted(p for p in set(found) if names[p] >= since and (not until or names[p] < until))


def table(rows: Iterable[Stretch], key: str, top: int) -> str:
    groups: dict[tuple[str, ...], list[Stretch]] = defaultdict(list)
    for row in rows:
        groups[(row.map, row.cause) if key == "map" else (row.cause,)].append(row)
    out = []
    for name, group in sorted(groups.items(), key=lambda g: -sum(r.seconds for r in g[1]))[:top]:
        worst = max(group, key=lambda r: r.seconds)
        maps = ",".join(m for m, _ in Counter(r.map for r in group).most_common(3))
        out.append(
            f"{sum(r.seconds for r in group):7.0f} s {len(group):4d}x  longest {worst.seconds:5.0f} s "
            f"{worst.run} {worst.file} +{worst.at_s} {worst.map}{worst.cell} [{maps}]  {' | '.join(name)}"
        )
    return "\n".join(out)


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    ask = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ask.add_argument("places", nargs="+")
    ask.add_argument("--since", default="", help="names from here on, e.g. 20261226-0900")
    ask.add_argument("--until", default="")
    ask.add_argument("--least", type=float, default=5)
    ask.add_argument("--pacing", type=float, default=30)
    ask.add_argument("--jobs", type=int, default=4)
    ask.add_argument("--out")
    ask.add_argument("--right", action="store_true", help="show the waits that are right, too")
    ask.add_argument("--by", choices=("cause", "map"), default="cause")
    ask.add_argument("--top", type=int, default=40)
    args = ask.parse_args()
    rows: list[Stretch] = []
    played = lost = 0
    todo = files(args.places, args.since, args.until)
    with ProcessPoolExecutor(args.jobs) as pool:
        for seconds, gone, found in pool.map(partial(scan, least=args.least, pacing=args.pacing), todo):
            played, lost, rows = played + seconds, lost + gone, rows + found
    if args.out:
        with open(args.out, "w", encoding="utf-8") as file:
            file.writelines(json.dumps(asdict(row), ensure_ascii=False) + "\n" for row in rows)
    print(f"{len(todo)} files, {played / 3600:.1f} h played, {lost / 3600:.2f} h without data (left out)")
    for title, some in (
        ("still, no good reason", [r for r in rows if r.kind == "still" and not r.right]),
        ("pacing, no good reason", [r for r in rows if r.kind == "pacing" and not r.right]),
        ("right", [r for r in rows if r.right]),
    ):
        total = sum(r.seconds for r in some)
        print(f"\n## {title}: {len(some)} stretches, {total:.0f} s ({100 * total / max(played, 1):.2f}% of the time)")
        if title != "right" or args.right:
            print(table(some, args.by, args.top))
        else:
            for name, n in Counter(r.right for r in some).most_common():
                print(f"{sum(r.seconds for r in some if r.right == name):7.0f} s {n:4d}x  {name}")


if __name__ == "__main__":
    main()
