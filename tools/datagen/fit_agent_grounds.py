#!/usr/bin/env python3
"""Says from recorded runs of ro-agent what the constants of rules/grounds.py and the damage of each way to fight
(ground_fighters.py) should be: docs/1-guide/15-agent-routes/152 §4. How far off they are is written by
build_agent_grounds.py into 152i.

  python tools/testing/agent_stays.py E:/runs --out stays.jsonl            from recordings to stays on a map
  python tools/datagen/fit_agent_grounds.py --take stays.jsonl ...         keeps what is needed in agent_stays.jsonl
  python tools/datagen/fit_agent_grounds.py --rathena upstream/rathena --tables build            better constants

Kills and lost HP do not depend on the rates of a server, so runs at x1000 count as well; experience and Zeny are always
reckoned from the database. Each stay is reckoned with the HP, the defence and the attack that the character had.
"""

from __future__ import annotations

import argparse
import json
import math
import statistics
import sys
from collections import defaultdict
from collections.abc import Sequence
from dataclasses import replace
from pathlib import Path
from typing import Any

from ground_fighters import Normal, measured
from ground_measured import KEPT, Stay, hunting, shares, stays
from ground_nature import Nature

from ro_agent.rules import grounds

#: One day of one character on one map is one row.
SUMS = ("seconds", "fight_s", "sit_s", "lost", "deaths")
#: From so many attackers on each one costs flee and defence. Until 2026-12-29 10:00 the test server went on counting
#: those that we had got away from, until the next login: what is lost after that many says nothing about the ground.
CROWD = 3


def take(files: Sequence[Path], *, more: bool = False, mobs: float | None = None) -> None:
    """The stays of one run on one map, of the same five levels and in the same dress, become one row. ``mobs``: so many
    times the monsters of the database stood there (BattleConf mob_count_rate of the test server). None: from before
    2026-12-29 03:00, when every weapon skill had an element by chance."""
    kept = KEPT.read_text(encoding="utf-8").splitlines() if more else []
    found: dict[tuple[Any, ...], dict[str, Any]] = {}
    for file in files:
        for line in file.read_text(encoding="utf-8").splitlines():
            row = json.loads(line)
            plan = row["plan"].rpartition("＠")[2]
            if not row["stats"] or row["seconds"] < 20 or "＠" not in row["plan"]:
                continue
            level = (row["level"] + row["level_end"]) // 2
            # Recordings read before that was known do not say it.
            fresh = row.get("behind", CROWD) < CROWD
            key = (row["run"], row["file"][:8], row["map"], plan, level // 5, row["job"], str(sorted(row["worn"])), fresh)
            into = found.get(key)
            if into is None:
                stats = {k: v for k, v in row["stats"].items() if v > 1}
                into = found[key] = {
                    "run": row["run"], "day": row["file"][:8], "map": row["map"], "plan": plan, "job": row["job"],
                    "level": level, "hp": row["max_hp"], "stats": stats, "worn": row["worn"], "low": 1.0,
                    "kills": {}, "wings": 0, "drinks": 0, **dict.fromkeys(SUMS, 0),
                }  # fmt: skip
                if fresh:
                    into["fresh"] = 1
            for name in SUMS:
                into[name] += row[name]
            for mob, count in row["kills"].items():
                into["kills"][mob] = into["kills"].get(mob, 0) + count
            into["low"] = min(into["low"], row["lowest"])
            into["wings"] += row["used"].get("601", 0)
            into["drinks"] += sum(n for item, n in row["used"].items() if item not in ("601", "602"))
    rows = []
    for row in found.values():
        row |= {name: round(row[name]) for name in SUMS} | {"low": round(row["low"], 2)}
        if mobs is not None:
            row["mobs"] = mobs
        rows.append(json.dumps(row, ensure_ascii=False, separators=(",", ":")))
    KEPT.write_text("\n".join(sorted({*kept, *rows})) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(rows)} rows, {sum(row['seconds'] for row in found.values()) / 3600:.0f} h")


# --- better constants --------------------------------------------------------------------------------------------------

TUNED = ("EXTRA_SEC", "WALK_SEC", "NEAR", "OTHERS")
PRIOR = 4
BANDS = ((1, 45), (45, 90), (90, 130), (130, 200), (200, 276))


def fit_deaths(all_of_them: Sequence[Stay], book: grounds.Book) -> None:
    """Most likely for the deaths seen, each stay a draw of Poisson."""
    rows = shares([stay for stay in all_of_them if stay.fresh], book)
    best = max(
        (
            sum(
                stay.row["deaths"] * math.log(max(1e-9, at * (share / 0.01) ** rise * stay.hours))
                - at * (share / 0.01) ** rise * stay.hours
                for share, stay in rows
                if share > 0
            ),
            at,
            rise,
        )
        for at in (0.05, 0.08, 0.1, 0.12, 0.15, 0.2, 0.25, 0.3, 0.4, 0.5)
        for rise in (0.6, 0.7, 0.8, 0.9, 1.0, 1.1, 1.2, 1.3, 1.4, 1.5, 1.6, 1.8)
    )
    print(f"DEATHS_AT, DEATHS_RISE = {best[1]}, {best[2]}")


def fit(all_of_them: Sequence[Stay], book: grounds.Book, normal: Normal) -> None:
    rows = hunting(all_of_them)

    def loss(damage: dict[int, float]) -> float:
        total = weights = 0.0
        for stay in rows:
            low = next(a for a, b in BANDS if a <= stay.who.level < b)
            who = replace(stay.who, dps=stay.who.dps * damage[low])
            hour = Stay(stay.row, stay.key, who, stay.ground, stay.kills).hour(book)
            if hour is None:
                continue
            weight = min(8.0, math.sqrt(stay.kills))
            total += weight * min(1.2, abs(math.log(stay.kills / stay.hours / hour.kills_h)))
            if stay.fresh:
                # The lost HP are the smaller part: one blow more or less, and it is half as much again.
                lost = (stay.row["lost"], hour.lost_h * stay.hours)
                seen, said = (hp / stay.kills / stay.row["hp"] for hp in lost)
                total += 0.2 * weight * min(1.5, abs(math.log((seen + 0.01) / (said + 0.01))))
            weights += weight
        # Where everything dies of the first blow any damage fits: then it stays as it is.
        return total / weights + 0.004 * sum(abs(math.log(share)) for share in damage.values())

    damage = {low: 1.0 for low, _ in BANDS}
    best, step = loss(damage), dict.fromkeys([*TUNED, *damage], 0.3)
    print(f"now {best:.4f}", flush=True)
    for _ in range(12):
        for what in step:
            for sign in (1, -1):
                before = damage[what] if isinstance(what, int) else getattr(grounds, what)
                now = before * math.exp(sign * step[what])
                if isinstance(what, int):
                    damage[what] = now
                else:
                    setattr(grounds, what, now)
                if (new := loss(damage)) < best - 1e-5:
                    best = new
                    break
                if isinstance(what, int):
                    damage[what] = before
                else:
                    setattr(grounds, what, before)
            else:
                step[what] *= 0.5
        print(f"{best:.4f}", {n: round(getattr(grounds, n), 4) for n in TUNED}, {k: round(v, 2) for k, v in damage.items()}, flush=True)
    # The rest is the damage of each style, where there are fights long enough to tell. A few stays do not outweigh
    # what is true of all: they count against PRIOR of the usual ones.
    print("\nMEASURED_OF: share of what the routes assume, by route and level (stays; before it was)")
    by: dict[tuple[str, int], list[float]] = defaultdict(list)
    for stay in rows:
        low = next(a for a, b in BANDS if a <= stay.who.level < b)
        who = replace(stay.who, dps=stay.who.dps * damage[low])
        seen = stay.hours * 3600 / stay.kills
        quick = Stay(stay.row, stay.key, replace(who, dps=1e9), stay.ground, stay.kills).hour(book)
        slow = Stay(stay.row, stay.key, who, stay.ground, stay.kills).hour(book)
        if quick is None or slow is None:
            continue
        walk, all_of_it = 3600 / quick.kills_h, 3600 / slow.kills_h
        if all_of_it - walk > 1.0:
            by[stay.key, low].append(math.log((all_of_it - walk) / max(0.7, seen - walk)))
    for (key, low), values in sorted(by.items()):
        usual = measured(key, low + 5) * damage[low]
        share = usual * math.exp(statistics.median(values) * len(values) / (len(values) + PRIOR))
        print(f"{key:<22}{low:4d} {share:.2f} ({len(values)}; {measured(key, low + 5):.2f})")


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--take", type=Path, nargs="+", help="what agent_stays.py wrote")
    parser.add_argument("--more", action="store_true", help="add them to what is kept, do not replace it")
    parser.add_argument(
        "--mobs", type=float, help="recorded since 2026-12-29 03:00: how many times the monsters of the database there were"
    )
    parser.add_argument("--rathena", type=Path)
    parser.add_argument("--tables", type=Path)
    args = parser.parse_args()
    if args.take:
        take(args.take, more=args.more, mobs=args.mobs)
        return 0
    nature = Nature(args.rathena, args.tables)
    normal = Normal(args.rathena, nature)
    found = stays(nature, normal)
    fit_deaths(found, nature.known)
    fit(found, nature.known, normal)
    return 0


if __name__ == "__main__":
    sys.exit(main())
