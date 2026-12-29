#!/usr/bin/env python3
"""Chooses the map for who wants only one (``route: 單地圖練功``, ``單地圖打寶``), for each way to fight and every
level: ro_agent/presets/one_map.json, read by ro_agent/config/ladder.py.

  python tools/datagen/build_agent_one_map.py --rathena upstream/rathena
  python tools/datagen/build_agent_one_map.py --rathena upstream/rathena --check

It begins with the maps that have been walked: those of the job's own route for experience, the farms that were measured
for money (config.ladder.usual). ro_agent/rules/grounds.py reckons what an hour there brings to the normal character of
the route, at the rates of the game itself (x1). Such a map is left out only where it is deadly, costs more than it
brings, or brings much less than another one: the numbers are right within about a quarter for the monsters killed but
only within the double for the HP lost, and were three times too high for a farm that was played for hours
(docs/2-dev/28-agent-testing/results/farm-plans.md: yuno_fild02 at Base 155).
"""

from __future__ import annotations

import argparse
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from itertools import pairwise
from pathlib import Path

from agent_stamps import ROOT, finish, watch

sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from ro_agent.config import routes
from ro_agent.config.ladder import BEGINNING, NAME, TOP, WORDS, WORTH_A_MOVE, Rung, usual
from ro_agent.config.routes import FOR_EXP, Route
from ro_agent.rules import grounds

PRESETS = ROOT / "ro_agent" / "presets"
MAPS = PRESETS / "maps.json"
# So much of a map has to be in reach of where the warper sets one down, in percent: the same as config.maps.LITTLE.
IN_REACH = 50
# A map that has been walked is kept as long as it brings so much of what the best one would.
KEPT_AT = 0.35
# One that is only reckoned to be good is kept for so much, once one is there.
STAYS_AT = 0.6
# Deaths an hour to be expected at the most on a map that nobody has walked. For the others it is grounds.DEADLY.
SAFE = 1.0
# And it is chosen for so many levels together.
AHEAD = 30
# Reckoned to be good, walked, and bad (docs/2-dev/28-agent-testing/results/careers-final.md). Doram on rockmi1 at
# 130: the first bandit struck once a second, which breaks every long cast off, and in 422 seconds not one had fallen.
# The one with the skills for a party felled eight in twenty minutes on com_d02_i at 220, down to 19 % HP.
NOT_FOR = {"summoner_magic": {"rockmi1"}, "summoner_support": {"rockmi1", "com_d02_i"}}
# The same with a level from which on it is good. The revolver felled three in seventeen minutes there at 190, and 38 in
# five minutes at 202, with the skills of the fourth job.
NOT_BEFORE = {"gunslinger_revolver": {"tur_d03_i": 200}}
# The levels that are reckoned: the normal characters are made for every ten.
EVERY = 10


# Level to what each map brings that is not deadly then.
type Hours = dict[int, dict[str, grounds.Yield]]


def begins(way: Route, aim: str) -> int:
    """From which level on there is a choice. Who begins has nothing on yet, whatever is normal for the route."""
    walked = usual(way, aim)
    first = walked[0].high if walked[0].map == BEGINNING.map else way.steps[0].low
    return -(-first // EVERY) * EVERY


def hours(way: Route, aims: tuple[str, ...], known: frozenset[str]) -> dict[str, Hours]:
    """For each aim. All of them together: the most of the work is the same."""
    found: dict[str, Hours] = {aim: {} for aim in aims}
    known -= NOT_FOR.get(way.key, set())
    early = NOT_BEFORE.get(way.key, {})
    wanted = [grounds.EXP if aim == FOR_EXP else grounds.MONEY for aim in aims]
    for level in range(min(begins(way, aim) for aim in aims), TOP, EVERY):
        if (who := grounds.normal(way.key, level)) is None:
            continue
        # What is worn changes in between too: a super novice on magic lives in the pyramid at 80 and at 90, not at 85.
        later = grounds.normal(way.key, level + EVERY // 2) or who
        for aim, ranked in zip(aims, grounds.rank(grounds.book(), who, *wanted), strict=True):
            if level >= begins(way, aim):
                here = {hour.map: hour for hour in ranked if hour.map in known and level >= early.get(hour.map, 0)}
                found[aim][level] = {n: hour for n, hour in here.items() if grounds.danger(n, later) <= grounds.DEADLY}
    return found


def climb(way: Route, aim: str, by_level: Hours) -> list[Rung]:
    """The maps to stay on, one after the other, from the first level to the last."""
    walked = usual(way, aim)
    if not by_level:
        return list(walked)

    def worth(hour: grounds.Yield | None) -> float:
        return 0.0 if hour is None else hour.exp_h if aim == FOR_EXP else hour.net_h

    def new_to_us(level: int) -> dict[str, float]:
        found = {name: worth(hour) for name, hour in by_level[level].items() if hour.danger <= SAFE}
        return {name: value for name, value in found.items() if value > 0}

    walked_maps = {rung.map for rung in walked}
    chosen: list[tuple[int, str]] = []
    for level, here in by_level.items():
        own = next(rung.map for rung in walked if rung.low <= level < rung.high)
        now = chosen[-1][1] if chosen else own
        some = new_to_us(level)
        best = max(some.values(), default=0.0)
        # From one map that has been walked to the next only if that is no step down: a thrower would leave the cave for
        # the beach at 80, be told at 90 that it does not pay, and go there again at 100.
        least = max(KEPT_AT * best, STAYS_AT * worth(here.get(now)) if now in walked_maps else 0.0)
        if not some or 0 < least <= worth(here.get(own)):
            take = own
        elif STAYS_AT * best <= worth(here.get(now)):
            take = now
        else:
            ahead = [found for later in by_level if level <= later < level + AHEAD and (found := new_to_us(later))]
            # As a share of the best each time: the later levels bring much more.
            take = max(some, key=lambda name: sum(found.get(name, 0.0) / max(found.values()) for found in ahead))
        chosen.append((level, take))
    # Where a walked map ends, one goes on at that very level and not at the next that was reckoned, if it will
    # do by then: at 62 an archer has the HP of 60, and at 70 a third more.
    borders = {rung.low for rung in walked}
    rungs = [rung for rung in walked if rung.low < min(by_level)]
    for (_, before), (level, name) in pairwise([(0, rungs[-1].map if rungs else ""), *chosen]):
        if name != before:
            low = max(
                (at for at in borders if level - EVERY < at <= level and (at == level or will_do(way, aim, at, name))),
                default=level,
            )
            rungs.append(Rung(low if rungs else 1, TOP, name))
    return together(rungs, walked)


def will_do(way: Route, aim: str, level: int, name: str) -> bool:
    """One can live there at that level, and it brings something."""
    if (who := grounds.normal(way.key, level)) is None:
        return True
    if grounds.danger(name, who) > grounds.DEADLY:
        return False
    hour = grounds.for_money(name, who) if aim != FOR_EXP else None
    return aim == FOR_EXP or (hour is not None and hour.net_h > 0)


def together(rungs: list[Rung], walked: tuple[Rung, ...]) -> list[Rung]:
    """Without a gap, and without a map for only a few levels, unless it was so before: those go to the one before, the
    easier one."""
    found: list[Rung] = []
    for at, rung in enumerate(rungs):
        high = rungs[at + 1].low if at + 1 < len(rungs) else TOP
        short = high - rung.low < WORTH_A_MOVE and Rung(rung.low, high, rung.map) not in walked
        if found and (found[-1].map == rung.map or short):
            found[-1] = Rung(found[-1].low, high, found[-1].map)
        elif high > rung.low:
            found.append(Rung(rung.low, high, rung.map))
    return found


def one(task: tuple[Route, frozenset[str]]) -> list[str]:
    way, known = task
    rows = [
        [way.key, aim, [[rung.low, rung.high, rung.map] for rung in climb(way, aim, by_level)]]
        for aim, by_level in hours(way, tuple(WORDS.values()), known).items()
    ]
    return [json.dumps(row, ensure_ascii=False) for row in rows]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True, help="only for the note which commit it was")
    parser.add_argument("--check", action="store_true", help="only tell whether the file is up to date")
    args = parser.parse_args()
    watch()
    # The warper may set one down in a corner that leads nowhere.
    rows = json.loads(MAPS.read_text(encoding="utf-8"))["maps"]
    known = frozenset(row["map"] for row in rows if row["ground"] >= IN_REACH)
    apart = tuple(routes.APART.values())
    ways = [way for way in routes.read(PRESETS) if way.mode == "solo" and not way.key.startswith(apart)]
    # Read here too: what the other processes open is not noted for the stamps.
    grounds.book()
    with ProcessPoolExecutor(4) as pool:
        made = [row for rows in pool.map(one, [(way, known) for way in ways]) for row in rows]
    return finish(
        {PRESETS / NAME: "[\n" + ",\n".join(made) + "\n]\n"}, args.rathena, args.check, f"{len(made)} ladders"
    )


if __name__ == "__main__":
    sys.exit(main())
