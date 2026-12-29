#!/usr/bin/env python3
"""Which weapons a way to fight can get at a level, how much harder each hits than the one of its gear list, and what it
takes to get: for whoever writes ro_agent/gear_goals.

  python tools/datagen/weigh_weapons.py --rathena upstream/rathena --tables build bow 100 125 150 175

The damage is that of weapon_power.py at the highest refine level that cannot break it, the hours are those of a server
at x1 (listed_weapons.py): for a character that follows the route. What only bosses or instances give is not there.
"""

from __future__ import annotations

import argparse
import math
import sys
from collections.abc import Iterator
from pathlib import Path
from typing import Any

from build_agent_gear_goals import Book, Career, files
from build_agent_jobs import Sources
from ground_fighters import Normal
from ground_nature import Nature
from rank_hunting_spots import is_boss
from weapon_power import STYLES

#: Weaker ones than this share of what is on the list, and those that take longer, are not shown.
LEAST, MOST_HOURS = 0.8, 300.0


class Scales:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.nature = Nature(rathena, tables)
        self.normal, self.book = Normal(rathena, self.nature), Book(Sources(rathena, tables))
        self.armoury = self.normal.rack.armoury
        self.careers = [Career(self.book, path.stem, data) for path, data in files()]
        #: Weapon to the maps and to the monsters there: level, how many, in how many of 10,000 kills.
        self.falls: dict[int, dict[str, dict[int, tuple[int, int, float]]]] = {}
        world = self.nature.world
        for place in self.nature.known.grounds:
            for mob, (count, _) in world.spawns.get(place, {}).items():
                if is_boss(world.mobs[mob]):
                    continue
                for item in self._drops(mob, place) & self.armoury.rows.keys():
                    row = int(world.mobs[mob].get("Level", 1)), count, self.book.chance(mob, item, place)
                    self.falls.setdefault(item, {}).setdefault(place, {})[mob] = row

    def _drops(self, mob: int, place: str) -> set[int]:
        row = self.nature.world.mobs[mob]
        ours = {self.book.src.item_ids.get(drop["Item"]) for drop in row.get("Drops") or ()}
        return {item for item in ours if item} | {*self.book.on_maps.get((place, str(row["AegisName"])), {})}

    def table(self, key: str, level: int) -> Iterator[str]:
        normal, ways = self.normal, STYLES[key]
        route, who = normal.routes[key], normal.fighter(key, level)
        number, held = normal.number(route, level), normal.held(key, level)
        style = next((s for s in route["styles"] if (number, s) in normal.styles), "")
        stats = normal.stats(number, style, level)
        career = next(career for career in self.careers if any(number in job.every for job in career.line))

        def power(item: int, refine: int) -> float:
            shot = self.armoury.best_shot(item, level, stats, ways, refine)
            return self.armoury.power(item, refine, level, stats, ways, shot)

        usual = power(held.item, held.refine) if held is not None else 0.0
        rows = []
        for item, row in self.armoury.rows.items():
            top = row.get("EquipLevelMax") or level
            if row.get("SubType") not in ways.kinds or not row.get("EquipLevelMin", 0) <= level <= top:
                continue
            if not career.fits(row, number):
                continue
            how, hours = self.how(item, who)
            hits = power(item, self.armoury.safe(item))
            if hours <= MOST_HOURS and hits >= LEAST * usual:
                rows.append((hits, item, how))
        name = "nothing on the list" if held is None else f"{held.item} {self.book.src.item(held.item)} +{held.refine}"
        yield f"{route['name']} {level}: {name}"
        for hits, item, how in sorted(rows, reverse=True):
            row, share = self.armoury.rows[item], f"{hits / usual:.0%}" if usual else f"{hits:,.0f}"
            attack = f"{row.get('Attack', 0)}/{row.get('MagicAttack', 0)}"
            about = (
                f"Lv {row.get('EquipLevelMin', 1)}, {attack}, {row.get('Slots', 0)} holes, +{self.armoury.safe(item)}"
            )
            yield f"  {share:>6} {item} {self.book.src.item(item)} ({about}): {how}"

    def how(self, item: int, who: Any) -> tuple[str, float]:
        if shops := self.book.sellers(item):
            return f"{shops[0]['price']:,} Zeny", 0.0
        if course := next((name for name, gifts in self.book.courses.items() if item in gifts), ""):
            return course, 0.0
        grounds, best = self.nature.known.grounds, (math.inf, "")
        for place, prey in self.falls.get(item, {}).items():
            best = min(best, (self.normal.rack.hours(place, prey, who, flat=grounds[place].flat), place))
        return f"{best[0]:.1f} h at {best[1]}", best[0]


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True)
    parser.add_argument("route", choices=sorted(STYLES), help="key of the route")
    parser.add_argument("levels", type=int, nargs="+")
    args = parser.parse_args()
    scales = Scales(args.rathena, args.tables)
    for level in args.levels:
        print("\n".join(scales.table(args.route, level)), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
