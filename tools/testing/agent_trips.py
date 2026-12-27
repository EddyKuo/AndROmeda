"""How often does ro-agent go to town, why, and with how much room in the bag? Reads its recordings
(state/replays/*.jsonl, docs 267 section 6). A visit: no blow falls, and a shop or the storage was open.

    python tools/testing/agent_trips.py FILES_OR_FOLDERS... [--since 20261226-0900] [--jobs 4] [--each]

Shown for each: what it said when it left, how long it had hunted, what the visit took, the weight when it left the
ground and when it was back, and what the bag was made of when it was back (all in percent of what can be carried).
Then for each character: monsters, deaths, and what it earned and spent by its purse, so what a night there would bring.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
from collections import defaultdict
from concurrent.futures import ProcessPoolExecutor
from dataclasses import asdict, dataclass
from statistics import median
from typing import Any

from agent_stalls import GAP_MS, NUMBER, files

WHY = re.compile("^準備回城：(.*)")


@dataclass
class Visit:
    run: str
    file: str
    at_s: int
    level: int | None
    job: int | None
    ground: str
    why: str
    hunted_s: float
    away_s: float
    # Percent of what can be carried.
    left_pct: float
    back_pct: float
    # Of the bag when it was back: category to percent.
    back: dict[str, float]
    left: dict[str, float]
    zeny: int


@dataclass
class Run:
    """What a recording says of the whole hunt."""

    run: str
    seconds: float = 0.0
    kills: int = 0
    deaths: int = 0
    earned: int = 0
    spent: int = 0
    zeny: int | None = None
    level: int | None = None
    ground: str = ""


class Watch:
    def __init__(self, run: str, file: str) -> None:
        self.run, self.file = run, file
        self.visits: list[Visit] = []
        self.whole = Run(run)
        self.me: dict[str, Any] = {}
        self.bag: dict[int, dict[str, Any]] = {}
        self.first: int | None = None
        self.now = self.hunt_ms = self.away_ms = 0
        self.why = ""
        self.traded = False
        self.leaving: tuple[str, float, dict[str, float], int] | None = None

    def feed(self, record: dict[str, Any]) -> None:
        kind = record.get("type")
        if kind == "decision":
            reason = record["decision"].get("reason") or ""
            if not self.why and (said := WHY.search(reason)):
                self.why = said[1]
        elif kind in ("frame", "changes"):
            self._frame(record["frame"])

    def _load(self) -> tuple[float, dict[str, float]]:
        most = self.me.get("max_weight") or 1
        parts: dict[str, float] = defaultdict(float)
        for item in self.bag.values():
            name = "worn" if item.get("equipped") else item.get("category") or "?"
            parts[name] += 100 * item["amount"] * (item.get("unit_weight") or 0) / most
        return 100 * (self.me.get("weight") or 0) / most, {k: round(v, 1) for k, v in parts.items() if v >= 0.1}

    def _count(self, new: dict[str, Any]) -> None:
        whole, zeny = self.whole, new.get("zeny")
        if zeny is not None:
            more = zeny - (zeny if whole.zeny is None else whole.zeny)
            whole.earned, whole.spent, whole.zeny = whole.earned + max(0, more), whole.spent + max(0, -more), zeny
        if new.get("alive") is False and self.me.get("alive"):
            whole.deaths += 1
        whole.level = new.get("base_level") or whole.level

    def _frame(self, new: dict[str, Any]) -> None:
        now = new.get("now_ms", self.now)
        self.first = now if self.first is None else self.first
        passed, self.now = (now - self.now if self.now else 0), now
        passed = 0 if passed > GAP_MS else passed
        if isinstance(new.get("self"), dict):
            self._count(new["self"])
            self.me = {**self.me, **new["self"]}
        if isinstance(change := new.get("bag"), dict):
            for gone in change["gone"]:
                self.bag.pop(gone, None)
            self.bag |= {item["index"]: item for item in change["set"]}
        elif change is not None:
            self.bag = {item["index"]: item for item in change}
        self.whole.seconds += passed / 1000
        self.whole.kills += sum(event["type"] == "ExpGained" for event in new.get("events") or ())
        self.hunt_ms += 0 if self.traded else passed
        self.away_ms += passed
        if new.get("shop") or new.get("storage"):
            self.traded = True
        struck = any(
            e["type"] == "DamageObserved" and (e.get("data") or {}).get("source") == "self"
            for e in new.get("events") or ()
        )
        if not struck or not self.me.get("max_weight"):
            return
        if self.traded and self.leaving is not None:
            ground, left_pct, left, hunted = self.leaving
            back_pct, back = self._load()
            self.visits.append(
                Visit(
                    self.run, self.file, (now - (self.first or 0)) // 1000, self.me.get("base_level"),
                    self.me.get("job_id"), ground, self.why, round(hunted / 1000, 1), round(self.away_ms / 1000, 1),
                    round(left_pct, 1), round(back_pct, 1), back, left, self.me.get("zeny") or 0,
                )
            )  # fmt: skip
            self.hunt_ms = 0
        self.traded, self.why, self.away_ms = False, "", 0
        share, parts = self._load()
        self.whole.ground = self.me.get("map") or ""
        self.leaving = (self.whole.ground, share, parts, self.hunt_ms)


def scan(path: str) -> tuple[Run, list[Visit]]:
    parts = os.path.normpath(path).split(os.sep)
    run = parts[parts.index("live") + 1] if "live" in parts[:-2] else os.path.basename(os.path.dirname(path))
    watch = Watch(run, os.path.basename(path)[:15])
    with open(path, encoding="utf-8", errors="replace") as file:
        for line in file:
            # Most of a recording is decisions of the hunt; to read them all would take ten times as long.
            if line.startswith(('{"type":"changes"', '{"type":"frame"')) or "準備回城" in line[:900]:
                try:
                    watch.feed(json.loads(line))
                except ValueError:
                    continue
    return watch.whole, watch.visits


def together(runs: list[Run]) -> list[Run]:
    """The recordings of a character in a row. What came into the purse between two of them was not earned."""
    found: dict[str, Run] = {}
    for run in runs:
        if (old := found.get(run.run)) is None:
            found[run.run] = run
            continue
        for name in ("seconds", "kills", "deaths", "earned", "spent"):
            setattr(old, name, getattr(old, name) + getattr(run, name))
        old.zeny, old.level, old.ground = run.zeny, run.level, run.ground or old.ground
    return list(found.values())


def purse(run: Run) -> str:
    hours = max(run.seconds, 1) / 3600
    return (
        f"{run.run}: {run.seconds / 60:.0f} min, lv{run.level} {run.ground}, {run.kills / hours:,.0f} monsters/h, "
        f"{run.deaths} deaths, +{run.earned:,} -{run.spent:,} z = {(run.earned - run.spent) / hours:+,.0f} z/h, "
        f"has {run.zeny or 0:,}"
    )


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    ask = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ask.add_argument("places", nargs="+")
    ask.add_argument("--since", default="")
    ask.add_argument("--until", default="")
    ask.add_argument("--jobs", type=int, default=4)
    ask.add_argument("--out")
    ask.add_argument("--each", action="store_true", help="a line for every visit")
    args = ask.parse_args()
    todo = files(args.places, args.since, args.until)
    runs, rows = list[Run](), list[Visit]()
    with ProcessPoolExecutor(args.jobs) as pool:
        for run, found in pool.map(scan, todo):
            runs, rows = [*runs, run], rows + found
    played = sum(run.seconds for run in runs)
    if args.out:
        with open(args.out, "w", encoding="utf-8") as file:
            file.writelines(json.dumps(asdict(row), ensure_ascii=False) + "\n" for row in rows)
    away = sum(row.away_s for row in rows) / max(played, 1)
    print(f"{len(todo)} files, {played / 3600:.1f} h, {len(rows)} visits to town, {away:.0%} of the time")
    for run in together(runs):
        print(purse(run))
    if rows:
        show(rows, each=args.each)


def show(rows: list[Visit], *, each: bool) -> None:
    hunted, away, back, left = (
        median(getattr(row, name) for row in rows) for name in ("hunted_s", "away_s", "back_pct", "left_pct")
    )
    print(f"median: hunted {hunted:.0f} s, away {away:.0f} s, weight back {back}% -> left {left}%")
    names = sorted({k for r in rows for k in r.back}, key=lambda k: -sum(r.back.get(k, 0) for r in rows))
    for title, part in (("back on the ground", "back"), ("on leaving it", "left")):
        loads = (f"{name} {sum(getattr(r, part).get(name, 0) for r in rows) / len(rows):.1f}%" for name in names)
        print(f"mean load {title}: {', '.join(loads)}")
    groups: dict[str, list[Visit]] = defaultdict(list)
    for row in rows:
        groups[NUMBER.sub("#", row.why)[:70] or "(not said)"].append(row)
    for why, group in sorted(groups.items(), key=lambda g: -len(g[1]))[:25]:
        after, heavy = median(r.hunted_s for r in group), median(r.back_pct for r in group)
        print(f"{len(group):4d}x hunted {after:5.0f} s, back {heavy:4.0f}%  {why}")
    for r in rows if each else ():
        times = f"{r.hunted_s:.0f}s/{r.away_s:.0f}s {r.back_pct}%<-{r.left_pct}%"
        print(f"{r.run} +{r.at_s} {r.ground} lv{r.level} {times} z{r.zeny} {r.why[:80]} {r.back}")


if __name__ == "__main__":
    main()
