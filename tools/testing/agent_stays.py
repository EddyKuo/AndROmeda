"""What did ro-agent do on each map that it hunted on? Reads its recordings (state/replays/*.jsonl, docs 267 section 6)
and writes a row for each stay: how long, what it killed, how hard it struck and was struck, what it drank, wore and
picked up. The model of the grounds (ro_agent rules/grounds.py) is held against these rows
(tools/datagen/fit_agent_grounds.py, docs/1-guide/15-agent-routes/152).

    python tools/testing/agent_stays.py FILES_OR_FOLDERS... --out stays.jsonl [--since 20261226-0900] [--jobs 4]
                                        [--least 30]

A stay begins with the first blow on a map and ends when the map is left, or with the recording. A monster that is
walked to counts, and so does the search for the next one; time in which no data came does not. Experience and Zeny are
not taken from here: test servers have other rates. What a kill brings is in the monster database.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
from collections import Counter, defaultdict
from concurrent.futures import ProcessPoolExecutor, as_completed
from dataclasses import asdict, dataclass, field
from typing import Any

from agent_stalls import GAP_MS, files

# A blow this long after the last one belongs to another fight.
FIGHT_MS = 2_500
# Nobody walks so many cells from one frame to the next.
JUMP = 18


@dataclass
class Stay:
    run: str
    file: str
    map: str
    job: int | None = None
    # The plan in use, with the name of the route and of its step; and the build that the player chose.
    plan: str = ""
    build: str = ""
    level: int = 0
    level_end: int = 0
    # Since the recording began, that is, since the login.
    begun_s: float = 0.0
    # Monsters that were still after us when we got away since then: to another map, with a wing, or by dying. Until
    # 2026-12-29 the test server counted them as attackers for good, so flee and defence fell each time
    # (docs/2-dev/28-agent-testing/results/map-yields.md).
    behind: int = 0
    job_level: int = 0
    seconds: float = 0.0
    fight_s: float = 0.0
    sit_s: float = 0.0
    kills: dict[int, int] = field(default_factory=dict)
    # By kind of monster: blows that landed, blows that missed, damage.
    dealt: dict[int, list[int]] = field(default_factory=dict)
    taken: dict[int, list[int]] = field(default_factory=dict)
    # HP that went, by the bar.
    lost: int = 0
    lowest: float = 1.0
    max_hp: int = 0
    # Those that attack us, summed over the seconds of the stay.
    foes_s: float = 0.0
    deaths: int = 0
    stats: dict[str, int] = field(default_factory=dict)
    # Item, refine.
    worn: list[tuple[int, int]] = field(default_factory=list)
    ammo: int = 0
    used: dict[int, int] = field(default_factory=dict)
    got: dict[int, int] = field(default_factory=dict)
    weight: tuple[int, int] = (0, 0)
    max_weight: int = 0


class Watch:
    def __init__(self, run: str, file: str) -> None:
        self.run, self.file = run, file
        self.done: list[Stay] = []
        self.me: dict[str, Any] = {}
        self.bag: dict[int, dict[str, Any]] = {}
        self.units: dict[str, dict[str, Any]] = {}
        self.kind_of: dict[str, int] = {}
        self.plan = self.build = ""
        self.now = self.first = self.behind = 0
        self.stay: Stay | None = None
        self.struck_ms = 0

    def profile(self, record: dict[str, Any]) -> None:
        shot = record["snapshot"]
        config = shot["settings"]["config"]
        self.plan, build = shot["name"], config.get("build")
        self.build = build if isinstance(build, str) else json.dumps(build, ensure_ascii=False)

    def frame(self, new: dict[str, Any]) -> None:
        now = new.get("now_ms", self.now)
        passed = now - self.now if self.now else 0
        passed = 0 if passed > GAP_MS else passed
        self.now = now
        self.first = self.first or now
        before = self.me
        if isinstance(new.get("self"), dict):
            self.me = {**self.me, **new["self"]}
        if _got_away(before, self.me):
            for unit in self.units.values():
                # Each of them once: they are still in the list when the next frame has left them out already.
                self.behind += bool(unit.pop("attacking_us", False))
        self.bag = _merged(self.bag, new.get("bag"), "index")
        self.units = _merged(self.units, new.get("units"), "key")
        for key, unit in self.units.items():
            if unit.get("kind") == "monster" and unit.get("class_id"):
                self.kind_of[key] = unit["class_id"]
        if self.stay is not None and self.me.get("map") != self.stay.map:
            self.finish()
        for event in new.get("events") or ():
            self._event(event, now)
        if (stay := self.stay) is None:
            return
        stay.seconds += passed / 1000
        if now - self.struck_ms < FIGHT_MS:
            stay.fight_s += passed / 1000
        if self.me.get("sitting"):
            stay.sit_s += passed / 1000
        stay.foes_s += passed / 1000 * sum(bool(u.get("attacking_us")) for u in self.units.values())
        hp, had, most = self.me.get("hp"), before.get("hp"), self.me.get("max_hp")
        if hp is not None and had is not None and most:
            stay.lost += max(0, had - hp)
            stay.lowest = min(stay.lowest, hp / most)
        if self.me.get("alive") is False and before.get("alive"):
            stay.deaths += 1
        stay.level_end = self.me.get("base_level") or stay.level_end

    def _begin(self) -> None:
        me = self.me
        weight = me.get("weight") or 0
        self.stay = Stay(
            self.run, self.file, me.get("map") or "", me.get("job_id"), self.plan, self.build, me.get("base_level") or 0,
            me.get("base_level") or 0, (self.now - self.first) / 1000, self.behind, me.get("job_level") or 0,
            max_hp=me.get("max_hp") or 0,
            stats={name: row[0] + row[1] for name, row in (me.get("stats") or {}).items()},
            worn=[(i["item_id"], i.get("refine") or 0) for i in self.bag.values() if i.get("equipped")],
            ammo=me.get("ammo_item_id") or 0, weight=(weight, weight), max_weight=me.get("max_weight") or 0,
        )  # fmt: skip

    def _event(self, event: dict[str, Any], now: int) -> None:
        kind, data = event["type"], event.get("data") or {}
        if kind == "DamageObserved":
            if data.get("source") == "self" and (mob := self.kind_of.get(data.get("target") or "")):
                if self.stay is None:
                    self._begin()
                assert self.stay is not None
                self.struck_ms = now
                _add(self.stay.dealt, mob, data)
            elif data.get("target") == "self" and self.stay is not None:
                _add(self.stay.taken, self.kind_of.get(data.get("source") or "", 0), data)
        elif self.stay is None:
            return
        elif kind == "Death" and data.get("by") == "self" and (mob := self.kind_of.get(event.get("key") or "")):
            self.stay.kills[mob] = self.stay.kills.get(mob, 0) + 1
        elif kind == "ItemUsed" and data.get("ok"):
            self.stay.used[data["item_id"]] = self.stay.used.get(data["item_id"], 0) + 1
        elif kind == "BagChanged" and (data.get("delta") or 0) > 0 and data.get("item_id"):
            self.stay.got[data["item_id"]] = self.stay.got.get(data["item_id"], 0) + data["delta"]

    def finish(self) -> None:
        if (stay := self.stay) is not None:
            stay.weight = (stay.weight[0], self.me.get("weight") or 0)
            self.done.append(stay)
        self.stay = None


def _got_away(before: dict[str, Any], me: dict[str, Any]) -> bool:
    if not before.get("alive"):
        return False
    if me.get("map") != before.get("map") or me.get("alive") is False:
        return True
    was, now = before.get("cell"), me.get("cell")
    return bool(was and now and max(abs(was[0] - now[0]), abs(was[1] - now[1])) > JUMP)


def _add(rows: dict[int, list[int]], mob: int, data: dict[str, Any]) -> None:
    row = rows.setdefault(mob, [0, 0, 0])
    row[bool(data.get("miss"))] += 1
    row[2] += data.get("amount") or 0


def _merged(old: dict[Any, Any], change: Any, key: str) -> dict[Any, Any]:
    """A whole list in the first frame, and only what is new and what is gone later."""
    if isinstance(change, list):
        return {row[key]: row for row in change}
    if isinstance(change, dict):
        for gone in change.get("gone") or ():
            old.pop(gone, None)
        for row in change.get("set") or ():
            old[row[key]] = {**old.get(row[key], {}), **row}
    return old


def scan(path: str) -> list[dict[str, Any]]:
    parts = os.path.normpath(path).split(os.sep)
    run = parts[parts.index("live") + 1] if "live" in parts[:-2] else os.path.basename(os.path.dirname(path))
    watch = Watch(run, os.path.basename(path)[:15])
    with open(path, encoding="utf-8", errors="replace") as file:
        for line in file:
            try:
                if line.startswith(('{"type":"changes"', '{"type":"frame"')):
                    watch.frame(json.loads(line)["frame"])
                elif line.startswith('{"type":"profile"'):
                    watch.profile(json.loads(line))
            except (ValueError, KeyError):
                continue
    watch.finish()
    return [asdict(stay) for stay in watch.done]


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    ask = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter, fromfile_prefix_chars="@"
    )
    ask.add_argument("places", nargs="+")
    ask.add_argument("--since", default="")
    ask.add_argument("--until", default="")
    ask.add_argument("--jobs", type=int, default=4)
    ask.add_argument("--least", type=float, default=30, help="seconds; shorter stays are left out")
    ask.add_argument("--out", required=True)
    args = ask.parse_args()
    todo = files(args.places, args.since, args.until)
    rows, on = 0, Counter[str]()
    hours: dict[str, float] = defaultdict(float)
    with ProcessPoolExecutor(args.jobs) as pool, open(args.out, "w", encoding="utf-8", newline="\n") as out:
        # Written as they come, for all of it takes a while.
        for done in as_completed([pool.submit(scan, path) for path in todo]):
            for row in done.result():
                if row["seconds"] >= args.least:
                    rows += 1
                    on[row["map"]] += sum(row["kills"].values())
                    hours[row["map"]] += row["seconds"] / 3600
                    out.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")
            out.flush()
    print(f"{len(todo)} files, {rows} stays, {sum(hours.values()):.1f} h on {len(hours)} maps")
    for name, kills in on.most_common(15):
        print(f"  {name:<12} {kills:>6} kills in {hours[name]:.1f} h")


if __name__ == "__main__":
    main()
