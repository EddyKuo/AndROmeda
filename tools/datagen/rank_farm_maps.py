#!/usr/bin/env python3
"""Ranks the maps for steady farming: what NPCs pay in an hour for what falls, less potions, on maps where a way of
fighting is safe. The plans 穩定打寶 (ro_agent/presets/profiles) are chosen from this and from live runs
(docs/2-dev/28-agent-testing/results/farm-plans.md).

  python tools/datagen/rank_farm_maps.py --rathena upstream/rathena --who 近戰
  python tools/datagen/rank_farm_maps.py --rathena upstream/rathena --who 弓箭 --levels 60-80 --top 12
  python tools/datagen/rank_farm_maps.py --rathena upstream/rathena --map yuno_fild02 --levels 85-105 --dps 1200
  python tools/datagen/rank_farm_maps.py --rathena upstream/rathena --item 7097        who drops it, and hours for 100

The estimate is that of compare_agent_routes.py: one monster after the other, the way to it and the search for it, the
penalty for the difference of level on what falls, HP lost at one Zeny each. Shown besides: the weight of what falls in
an hour, since a bag is full after so much, and which drops pay. Left out: trips to town, arrows, rests.
"""

from __future__ import annotations

import argparse
import sys
from itertools import pairwise
from pathlib import Path
from typing import Any

from compare_agent_routes import Fighter, Judge, Spot
from rank_hunting_spots import body, is_boss, is_plant

#: Lowest level of a band, and what a careful character with weapons from the shop does there: damage a second, one
#: target (ro_agent/routes, measured from 90 on). Of each way the weaker jobs, not the best one.
BANDS = (12, 22, 32, 44, 54, 64, 74, 84, 95, 110, 130, 150, 175, 200, 230, 276)
DPS = {
    "近戰": (110, 190, 270, 340, 380, 480, 600, 700, 1700, 3400, 4100, 7600, 9800, 49000, 98000),
    "弓箭": (110, 150, 260, 380, 440, 570, 680, 720, 1800, 3900, 4700, 9000, 11000, 50000, 60000),
    "魔法": (120, 200, 300, 360, 450, 700, 800, 1000, 1500, 3000, 3400, 4500, 8000, 18000, 36000),
}
JOBS = {
    "近戰": ("swordman", "knight", "rune_knight", "dragon_knight"),
    "弓箭": ("archer", "hunter", "ranger", "windhawk"),
    "魔法": ("mage", "wizard", "warlock", "arch_mage"),
}
RANGE = {"近戰": 1, "弓箭": 9, "魔法": 9}
#: The arrows that ro-agent buys by itself; and the bolts of a mage, who has all of them.
ARROWS = ("Neutral", "Fire", "Water", "Wind", "Earth", "Holy", "Poison", "Dark")
ELEMENTS = {"近戰": ("Neutral",), "弓箭": ARROWS, "魔法": ("Fire", "Water", "Wind")}


def job_at(who: str, level: int) -> str:
    return JOBS[who][(level >= 45) + (level >= 99) + (level >= 200)]


class Farm:
    def __init__(self, rathena: Path) -> None:
        self.judge = Judge(rathena, by="zeny_hour")
        self.world = self.judge.world
        self.weight: dict[str, int] = {}
        self.ids: dict[str, int] = {}
        for kind in ("etc", "equip", "usable"):
            for item in body(rathena / f"db/re/item_db_{kind}.yml"):
                self.ids[item["AegisName"]] = item["Id"]
                self.weight[item["AegisName"]] = item.get("Weight", 0)
                if (item.get("Trade") or {}).get("NoSell"):
                    self.world.sells[item["AegisName"]] = 0

    def best(self, place: str, who: str, levels: tuple[int, int], dps: float) -> tuple[Spot, str] | None:
        """With the element that brings most."""
        found = []
        for element in ELEMENTS[who]:
            fighter = Fighter(dps, RANGE[who], 1, element, who == "魔法", job_at(who, levels[0]))
            if (spot := self.judge.spot(place, fighter, levels)) is not None:
                found.append((spot, element))
        return max(found, key=lambda row: row[0].zeny_hour, default=None)

    def drops(self, spot: Spot, level: int) -> tuple[list[tuple[float, str, float]], float]:
        """(Zeny an hour, name, how many an hour), the best first; and the weight of all of it in an hour."""
        here = self.world.spawns[spot.map]
        hunted = [self.world.names[name] for name in spot.hunt]
        total = sum(here[mob][0] for mob in hunted)
        rows: dict[str, float] = {}
        for mob in hunted:
            row = self.world.mobs[mob]
            rate = self.world.rate("Drop", row.get("Level", 1) - level, spot.map)
            for drop in row.get("Drops") or []:
                many = min(1.0, drop["Rate"] / 10_000 * rate) * spot.kills_hour * here[mob][0] / total
                rows[drop["Item"]] = rows.get(drop["Item"], 0.0) + many
        paid = sorted(((many * self.world.sells.get(name, 0), name, many) for name, many in rows.items()), reverse=True)
        return paid, sum(many * self.weight.get(name, 0) / 10 for name, many in rows.items())

    def bosses(self, place: str) -> list[str]:
        return [self.world.mobs[mob]["AegisName"] for mob in self.world.spawns[place] if is_boss(self.world.mobs[mob])]


def show(farm: Farm, spot: Spot, element: str, level: int) -> None:
    drops, weight = farm.drops(spot, level)
    gross = sum(row[0] for row in drops)
    paying = ", ".join(f"{name} {zeny / 1000:.1f}k" for zeny, name, _ in drops[:5])
    print(
        f"  {spot.map:<11} {spot.zeny_hour / 1000:5.0f}k z/h (all {gross / 1000:.0f}k)"
        f"  base/h {spot.base_hour / 1000:7.0f}k  {spot.kills_hour:4.0f} kills  danger {spot.danger:.2f}"
        f"  lost {spot.lost_hour / 1000:.0f}k  weight {weight:.0f}  lv{spot.level:.0f} {element}  [{paying}]"
        f"  boss {'/'.join(farm.bosses(spot.map)) or '-'}"
    )


def by_item(farm: Farm, item: int, need: int) -> None:
    name = next(name for name, number in farm.ids.items() if number == item)
    print(f"{name} #{item}, pays {farm.world.sells.get(name, 0)}")
    rows: list[tuple[float, str]] = []
    for mob in farm.world.mobs.values():
        rate = sum(drop["Rate"] for drop in mob.get("Drops") or [] if drop["Item"] == name) / 100
        if not rate or is_plant(mob):
            continue
        for place, here in farm.world.spawns.items():
            if mob["Id"] in here and place in farm.world.by_warper:
                count, back = here[mob["Id"]]
                a_kill = rate / 100
                text = (
                    f"  {place:<11} {count:>3} x {mob['AegisName']} lv{mob.get('Level', 1)} HP {mob.get('Hp')}"
                    f" {mob.get('Element')}{mob.get('ElementLevel', 1)}  {rate:g} %"
                    f"  {need / a_kill:.0f} kills for {need}  back {back:.0f} s"
                )
                rows.append((count * a_kill, text))
    for _, text in sorted(rows, reverse=True)[:14]:
        print(text)


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--who", choices=list(DPS), action="append")
    parser.add_argument("--levels", help="one band, for example 60-80; without it all of them")
    parser.add_argument("--dps", type=float, help="instead of what is assumed")
    parser.add_argument("--map", action="append", help="only these, however hard")
    parser.add_argument("--most-danger", type=float, default=0.25)
    parser.add_argument("--top", type=int, default=8)
    parser.add_argument("--item", type=int, help="who drops this one, and where")
    parser.add_argument("--need", type=int, default=100, help="how many of the item")
    args = parser.parse_args()
    farm = Farm(args.rathena)
    if args.item:
        by_item(farm, args.item, args.need)
        return 0
    places = args.map or sorted(farm.world.by_warper & farm.world.spawns.keys())
    bands: list[tuple[int, int]] = list(pairwise(BANDS))
    if args.levels:
        low, high = (int(part) for part in args.levels.split("-"))
        bands = [(low, high)]
    for who in args.who or DPS:
        for low, high in bands:
            at = next(i for i, until in enumerate(BANDS[1:]) if low < until)
            dps = args.dps or DPS[who][at]
            found: list[Any] = []
            for place in places:
                if farm.world.least_level(place) <= low and (row := farm.best(place, who, (low, high), dps)):
                    found.append(row)
            if not args.map:
                found = [row for row in found if row[0].danger <= args.most_danger]
            found.sort(key=lambda row: -row[0].zeny_hour)
            print(f"## {who} {low}-{high}  dps {dps:.0f}")
            for spot, element in found[: args.top]:
                show(farm, spot, element, (low + high) // 2)
    return 0


if __name__ == "__main__":
    sys.exit(main())
