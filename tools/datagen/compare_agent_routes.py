#!/usr/bin/env python3
"""Holds every step of ro_agent/routes/*.yaml against all other maps that ro-agent can get to: experience an hour over the
whole band of levels, and how hard the monsters hit whoever trains there alone.

  python tools/datagen/compare_agent_routes.py --rathena upstream/rathena                      every solo route
  python tools/datagen/compare_agent_routes.py --rathena upstream/rathena --route bow --top 8
  python tools/datagen/compare_agent_routes.py --rathena upstream/rathena --below 0.7          only the weak steps

What is computed on top of rank_hunting_spots.py (the same sources, the same estimate of walking and fighting):

* the mean over the levels of the step, since level_penalty.yml cuts the experience to a tenth from 31 levels on.
* which monsters pay: those that attack first are always fought, of the others only the kinds that raise the result.
* danger: the HP that one loses in one fight, as a share of what one has. HP by job and level (job_basepoints.yml), VIT as
  in the plans, defence of what shops sell; damage of the monster from Attack (for magic: Attack2) and AttackDelay;
  how many come at once from how dense those are that attack first. Potions are counted against it.

A map whose danger is above --most-danger is only shown with a mark: what is best there is what kills the character.
The numbers are for comparing maps with each other. What a character really kills is measured live
(docs/2-dev/28-agent-testing/results/grounds.md).
"""

from __future__ import annotations

import argparse
import functools
import math
import sys
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import yaml
from rank_hunting_spots import AGGRESSIVE, CELL_SEC, EXTRA_SEC, ROOT, World, body, is_boss, is_plant, search_sec

SOURCE = ROOT / "ro_agent" / "routes"
#: Whoever keeps away from the monster is hit less often (ranged attacks reach further than most monsters).
KEEPS_AWAY = 0.55
#: HP a second that potions give back while fighting: a white one (about 400 with some VIT) every second and a half.
POTION_SEC = 1.5
#: Cells of the circle in which a monster that attacks first notices us.
NOTICED = 250
MOST_AT_ONCE = 6.0
#: Drops with less than half a percent are luck: nobody saves up with them.
RARE = 50
#: Zeny for each HP that is given back by what one drinks (syrups from the shop).
ZENY_FOR_HP = 1.0
#: What is really lost of the damage reckoned here, in 80 recorded stays (2026-12-26): one flees, dodges and kills first.
REALLY_LOST = 0.3


@dataclass(frozen=True)
class Fighter:
    dps: float
    range: float
    targets: float
    element: str
    magic: bool
    job: str
    #: The share of its HP one may lose in a fight.
    most_danger: float = 0.6


@dataclass
class Spot:
    map: str
    base_hour: float
    job_hour: float
    kills_hour: float
    danger: float
    hunt: list[str] = field(default_factory=list)
    level: float = 0.0
    lost_hour: float = 0.0
    #: What NPCs pay for what falls, less what the potions cost.
    zeny_hour: float = 0.0


class Life:
    """How much HP a job has at a level, dressed from shops."""

    def __init__(self, rathena: Path) -> None:
        self.base: dict[str, dict[int, int]] = {}
        for row in body(rathena / "db/re/job_basepoints.yml"):
            if "BaseHp" in row:
                table = {entry["Level"]: entry["Hp"] for entry in row["BaseHp"]}
                self.base |= {job.lower().replace("super_novice", "supernovice"): table for job in row["Jobs"]}

    # The fourth jobs have no table of their own: they go on from the third with about 200 a level.
    BEFORE = {
        "dragon_knight": "rune_knight", "meister": "mechanic", "shadow_cross": "guillotine_cross",
        "arch_mage": "warlock", "cardinal": "arch_bishop", "windhawk": "ranger", "imperial_guard": "royal_guard",
        "biolo": "genetic", "abyss_chaser": "shadow_chaser", "elemental_master": "sorcerer", "inquisitor": "sura",
        "troubadour": "minstrel", "trouvere": "wanderer", "shinkiro": "kagerou", "shiranui": "oboro",
        "night_watch": "rebellion", "spirit_handler": "summoner", "sky_emperor": "star_emperor",
        "soul_ascetic": "soul_reaper", "hyper_novice": "supernovice_e", "super_novice_e": "supernovice_e",
    }  # fmt: skip

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def hp(self, job: str, level: int) -> float:
        table = self.base.get(job) or self.base[self.BEFORE[job]]
        top = max(table)
        base = table.get(level) or table[top] + max(0, level - top) * 200
        reborn = 1.25 if level > 99 else 1.0
        return base * (1 + self.vit(level) / 100) * reborn

    @staticmethod
    def vit(level: int) -> float:
        return min(100.0, 10 + level * 0.45)

    @staticmethod
    def defence(level: int) -> float:
        """Hard defence of things from shops with a little refining."""
        return min(160.0, 20 + level * 0.8)


class Judge:
    def __init__(self, rathena: Path, drops: float = 1.0, by: str = "base_hour") -> None:
        #: How many times as much falls on the server as rAthena says.
        self.drops = drops
        #: The number of a Spot that decides which of the monsters that do not attack first are hunted too.
        self.by = by
        self.world, self.life = World(rathena), Life(rathena)
        #: Percent of a map that one can walk to from where one is set down; 100 when it is not known.
        self.landing: dict[str, int] = {}

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def prey(self, name: str) -> tuple[tuple[dict[str, Any], int, float], ...]:
        mobs = self.world.mobs
        rows = [(mobs[i], count, delay) for i, (count, delay) in self.world.spawns.get(name, {}).items()]
        return tuple(r for r in rows if "Hp" in r[0] and r[1] and not is_boss(r[0]) and not is_plant(r[0]))

    def sold(self, mob: dict[str, Any], level: int, place: str) -> float:
        """What NPCs pay for what one of them drops, on average."""
        rate = self.world.rate("Drop", mob.get("Level", 1) - level, place)
        return sum(
            self.world.sells.get(drop["Item"], 0) * min(1.0, drop["Rate"] / 10_000 * rate * self.drops)
            for drop in mob.get("Drops") or []
            if drop["Rate"] * self.drops >= RARE
        )

    def fight_sec(self, who: Fighter, mob: dict[str, Any]) -> float:
        factor = max(0.0, self.world.element(who.element, mob))
        guard = mob.get("MagicDefense" if who.magic else "Defense", 0)
        taken = (1000 + guard) / (1000 + guard * 10) if who.magic else (4000 + guard) / (4000 + guard * 10)
        return float(mob["Hp"]) / (who.dps * factor * taken) if factor else math.inf

    def hits(self, who: Fighter, mob: dict[str, Any], level: int) -> float:
        """HP a second that one of them takes."""
        guard = self.life.defence(level)
        blow = mob.get("Attack", 0) + mob.get("Level", 1)
        by_hand = blow * (4000 + guard) / (4000 + guard * 10) - level / 2
        away = KEEPS_AWAY if who.range >= 5 and mob.get("AttackRange", 1) < 4 else 1.0
        return max(1.0, by_hand) * away * 1000 / max(500, mob.get("AttackDelay", 0) or 1500)

    def spot(self, name: str, who: Fighter, levels: tuple[int, int], hunt: list[str] | None = None) -> Spot | None:
        if name not in self.world.maps:
            return None
        middle = sum(levels) // 2
        steps = range(levels[0], levels[1], max(1, (levels[1] - levels[0]) // 6))
        rows = []
        for mob, count, back in self.prey(name):
            sec = self.fight_sec(who, mob)
            rate = sum(self.world.rate("Exp", mob.get("Level", 1) - at, name) for at in steps) / len(steps)
            first = str(mob.get("Ai", 6)).zfill(2) in AGGRESSIVE
            rows.append((mob, count, back, sec, rate, first, self.sold(mob, middle, name)))
        if hunt is not None:
            rows = [r for r in rows if r[5] or r[0]["AegisName"] in hunt]
        rows = [r for r in rows if not math.isinf(r[3])]
        if not rows:
            return None
        rows.sort(key=lambda r: -(r[0].get("BaseExp", 0) * r[4]) / (r[3] + EXTRA_SEC))
        cells = self.world.maps[name][2]
        best: Spot | None = None
        must = [r for r in rows if r[5]] if hunt is None else rows
        may = [r for r in rows if not r[5]] if hunt is None else []
        for some in range(len(may) + 1):
            chosen = [*must, *may[:some]]
            if not chosen:
                continue
            total = sum(r[1] for r in chosen)
            apart = 0.5 * math.sqrt(cells * who.targets / total) * 1.3
            walk = max(0.0, apart - who.range / 2) * CELL_SEC
            fight = sum(r[1] * r[3] for r in chosen) / total
            each = fight + (walk + EXTRA_SEC + search_sec(cells / total, self.landing.get(name, 100))) / who.targets
            back = sum(r[1] / max(1.0, r[2]) for r in chosen)
            an_hour = 3600 * min(1 / each, back)
            at_once = min(MOST_AT_ONCE, 1 + NOTICED * sum(r[1] for r in chosen if r[5]) / cells)
            at_once = max(at_once, min(who.targets, 3))
            hurt = sum(r[1] * self.hits(who, r[0], middle) for r in chosen) / total * at_once
            hp = self.life.hp(who.job, middle)
            long = fight * at_once
            danger = max(0.0, (hurt - 400 / POTION_SEC) * long) / hp

            def mean(key: str, chosen: list[Any] = chosen, total: int = total) -> float:
                return float(sum(r[1] * r[0].get(key, 0) * r[4] for r in chosen) / total)

            found = Spot(
                name, mean("BaseExp") * an_hour, mean("JobExp") * an_hour, an_hour, danger,
                [r[0]["AegisName"] for r in sorted(chosen, key=lambda r: -r[1])],
                sum(r[1] * r[0].get("Level", 1) for r in chosen) / total, hurt * fight * an_hour * REALLY_LOST,
                sum(r[1] * r[6] for r in chosen) / total * an_hour - hurt * fight * an_hour * REALLY_LOST * ZENY_FOR_HP,
            )  # fmt: skip
            if best is None or getattr(found, self.by) > getattr(best, self.by):
                best = found
        return best


def fighter(route: dict[str, Any], step: dict[str, Any], most: float) -> Fighter:
    job = next((j for j in route["jobs"] if fits(j, step["levels"][0])), route["jobs"][-1])
    text = str(route["styles"]) + route["key"]
    magic = any(
        word in text for word in ("火", "冰雷", "念力", "元素", "魔法", "忍術", "驅魔", "soul_", "summoner_support")
    )
    return Fighter(step["dps"], step["range"], step["targets"], step.get("element", "Neutral"), magic, job, most)


FOURTH = frozenset(Life.BEFORE)
THIRD = frozenset(Life.BEFORE.values()) | {"kagerou", "oboro"}


def fits(job: str, low: int) -> bool:
    if low >= 200:
        return job in FOURTH
    if low >= 99:
        return job in THIRD
    first = {"swordman", "mage", "archer", "acolyte", "merchant", "thief", "novice", "taekwon", "ninja", "gunslinger"}
    if low < 45:
        return job in first | {"summoner"}
    return job not in FOURTH | THIRD | first and not job.endswith("_high") or job == "summoner"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--route", help="only the routes whose key begins so")
    parser.add_argument("--from", dest="low", type=int, default=1, help="only steps that end above this level")
    parser.add_argument("--top", type=int, default=4)
    parser.add_argument("--below", type=float, default=9, help="only steps with less than this share of the best map")
    parser.add_argument("--most-danger", type=float, default=0.6)
    parser.add_argument("--dps-times", type=float, default=1.0, help="what is assumed in the routes, times this")
    parser.add_argument("--drops", type=float, default=1.0, help="how many times as much falls on the server")
    args = parser.parse_args()
    judge = Judge(args.rathena, args.drops)
    places = sorted(judge.world.by_warper & judge.world.spawns.keys())
    for file in sorted(SOURCE.glob("*.yaml")):
        for route in yaml.safe_load(file.read_text(encoding="utf-8")).get("routes", ()):
            if route["mode"] != "solo" or (args.route and not route["key"].startswith(args.route)):
                continue
            print(f"## {route['key']} {route['name']}")
            for step in route["steps"]:
                low, high = step["levels"]
                if high <= args.low:
                    continue
                who = fighter(route, step, args.most_danger)
                who = Fighter(who.dps * args.dps_times, *list(vars(who).values())[1:])
                open_now = [name for name in places if judge.world.least_level(name) <= low]
                found = [s for name in open_now if (s := judge.spot(name, who, (low, high))) is not None]
                found.sort(key=lambda s: -s.base_hour)
                safe = [s for s in found if s.danger <= who.most_danger]
                mine = judge.spot(step["map"], who, (low, high), step["hunt"])
                best = safe[0] if safe else None
                share = mine.base_hour / best.base_hour if mine and best and best.base_hour else 0
                if share >= args.below and mine and mine.danger <= who.most_danger:
                    continue
                mine_text = (
                    f"{mine.base_hour:,.0f}/h {mine.zeny_hour:,.0f}z/h {mine.kills_hour:.0f} kills danger {mine.danger:.2f}"
                    if mine
                    else "-"
                )
                print(
                    f" {low}-{high} {step['map']} [{who.job} dps {who.dps:.0f} {who.element}] {mine_text} = {share:.2f} of best"
                )
                print(
                    "     safe: "
                    + " | ".join(f"{s.map} {s.base_hour / 1000:,.0f}k d{s.danger:.2f}" for s in safe[: args.top])
                )
                risky = [s for s in found if s.danger > who.most_danger and best and s.base_hour > best.base_hour][:3]
                if risky:
                    print(
                        "     hard: " + " | ".join(f"{s.map} {s.base_hour / 1000:,.0f}k d{s.danger:.2f}" for s in risky)
                    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
