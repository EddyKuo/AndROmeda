#!/usr/bin/env python3
"""Which map pays a mage, wizard or sage best, by what it casts: fire, ice and lightning, or soul strike.

  python tools/datagen/rank_mage_grounds.py --rathena upstream/rathena --who fire82
  python tools/datagen/rank_mage_grounds.py --rathena upstream/rathena --who ice82 --map cmd_fild04 --map gef_dun01

rank_farm_maps.py takes one number for the damage a second. Here a fight is played through with the skills of the build
(ro_agent/builds/mage_acolyte.yaml): cast time by DEX and INT, delay, element, magic defence, and the monster that walks
up meanwhile and breaks off every cast that takes longer than the time between two of its blows. Then the same estimate
of walking and looking as in rank_hunting_spots.py, the drops at that level, and what the potions cost.

An estimate for comparing maps. What came of it live: docs/2-dev/28-agent-testing/results/mages.md.
"""

from __future__ import annotations

import argparse
import math
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from compare_agent_routes import MOST_AT_ONCE, NOTICED, Judge
from rank_hunting_spots import AGGRESSIVE, CELL_SEC, EXTRA_SEC, is_boss, search_sec

#: Id: element, percent of MATK a hit, hits, variable cast ms, fixed cast ms, delay ms, SP, by level
#: (db/re/skill_db.yml,
#: src/map/skills/mage/*.cpp, read 2026-12-26).
Row = tuple[str, float, int, int, int, int, int]
SKILLS: dict[str, dict[int, Row]] = {
    "fire ball": {10: ("Fire", 340, 1, 800, 200, 700, 25)},
    "fire bolt": {n: ("Fire", 100, n, 200 + 300 * n, 200 + 100 * n, 1400, 10 + 2 * n) for n in range(1, 11)},
    "cold bolt": {n: ("Water", 100, n, 200 + 300 * n, 200 + 100 * n, 1400, 10 + 2 * n) for n in range(1, 11)},
    "lightning bolt": {n: ("Wind", 100, n, 200 + 300 * n, 200 + 100 * n, 1400, 10 + 2 * n) for n in range(1, 11)},
    "soul strike": {10: ("Ghost", 100, 5, 400, 100, 1400, 38)},
    "napalm beat": {7: ("Ghost", 140, 1, 400, 100, 500, 15)},
    "jupitel": {n: ("Wind", 100, n + 2, 1800 + 200 * n, 500, 0, 17 + 3 * n) for n in range(1, 11)},
    "heaven's drive": {5: ("Earth", 125, 5, 1900, 800, 500, 44)},
}
HOLDS = {"jupitel": lambda level: 2 + level // 2}
#: So long a blow, the answer of the server and the next decision take.
THINKS_SEC = 0.3
#: HP for a Zeny: a red or orange potion with some VIT.
ZENY_FOR_HP = 0.3


@dataclass(frozen=True)
class Mage:
    job: str
    level: int
    int_: int
    dex: int
    vit: int
    weapon: int
    skills: dict[str, int]
    #: Fire Wall: how many times one cell of it burns, and its cast.
    wall: int = 0

    @property
    def matk(self) -> float:
        return self.int_ * 1.5 + self.dex / 5 + self.level / 4 + self.weapon

    def cast(self, variable: int, fixed: int) -> float:
        return (variable * max(0.0, 1 - math.sqrt((self.dex * 2 + self.int_) / 530)) + fixed) / 1000


WHO = {
    "fire45": Mage("mage", 45, 62, 32, 10, 45, {"fire ball": 10, "fire bolt": 10, "lightning bolt": 4}),
    "ice45": Mage("mage", 45, 62, 32, 10, 45, {"cold bolt": 10, "lightning bolt": 10}),
    "soul45": Mage("mage", 45, 62, 32, 10, 45, {"soul strike": 10, "napalm beat": 7}),
    "fire62": Mage("wizard", 62, 72, 51, 20, 70, {"fire ball": 10, "fire bolt": 10, "heaven's drive": 5}),
    "ice62": Mage("wizard", 62, 72, 60, 10, 70, {"cold bolt": 10, "lightning bolt": 10, "jupitel": 5}),
    "soul62": Mage("wizard", 62, 72, 46, 20, 70, {"soul strike": 10, "napalm beat": 7, "jupitel": 5}),
    "fire82": Mage(
        "wizard", 82, 87, 66, 40, 70, {"fire ball": 10, "fire bolt": 10, "heaven's drive": 5, "jupitel": 5}, 9
    ),
    "ice82": Mage(
        "wizard", 82, 82, 81, 30, 70, {"cold bolt": 10, "lightning bolt": 10, "heaven's drive": 5, "jupitel": 10}
    ),
    "soul82": Mage("wizard", 82, 92, 61, 40, 70, {"soul strike": 10, "napalm beat": 7, "jupitel": 10}),
}


@dataclass(frozen=True)
class Fight:
    sec: float
    lost: float
    sp: float
    how: str


class Play(Judge):
    def blow(self, who: Mage, mob: dict[str, Any]) -> float:
        guard = self.life.defence(who.level)
        blow = (mob.get("Attack", 0) + mob.get("Level", 1)) * (4000 + guard) / (4000 + guard * 10)
        return max(1.0, blow - who.level / 2 - who.vit / 2)

    def fight(self, who: Mage, mob: dict[str, Any], walls: bool) -> Fight | None:
        """The best of: one skill from afar, another once it has come; with a wall of fire before that or without."""
        guard = mob.get("MagicDefense", 0)
        taken = (1000 + guard) / (1000 + guard * 10)
        soft = (mob.get("Level", 1) + mob.get("Int", 0)) / 4
        shots = []
        for name, most in who.skills.items():
            for level, (element, ratio, hits, variable, fixed, delay, sp) in SKILLS[name].items():
                if level > most:
                    continue
                factor = max(0.0, self.world.element(element, mob))
                hit = max(1.0, who.matk * ratio / 100 * taken - soft) * factor * hits
                back = HOLDS[name](level) if name in HOLDS else 0
                shots.append((f"{name} {level}", hit, who.cast(variable, fixed), delay / 1000, sp, back))
        shots = [shot for shot in shots if shot[1] > 0]
        if not shots:
            return None
        found = [self._play(who, mob, far, near, walls and who.wall > 0) for far in shots for near in shots]
        return min((f for f in found if f is not None), key=lambda f: f.sec + f.lost / 200, default=None)

    def _play(self, who: Mage, mob: dict[str, Any], far: Any, near: Any, walls: bool) -> Fight | None:
        step, gap = mob.get("WalkSpeed", 200) / 1000, max(0.5, (mob.get("AttackDelay") or 1500) / 1000)
        reach = max(1, mob.get("AttackRange", 1))
        hp, now, sp, lost = float(mob["Hp"]), 0.0, 0.0, 0.0
        # It stands nine cells off, and comes at once when it attacks first, else when it is hit.
        first = str(mob.get("Ai", 6)).zfill(2) in AGGRESSIVE
        away, comes, stands, how = 9.0, 0.0 if first else None, step >= 1.0, far[0]
        if walls and not stands:
            factor = max(0.0, self.world.element("Fire", mob))
            fire = max(1.0, who.matk * 0.5 - mob.get("Level", 1) / 4) * factor * who.wall
            pushed = mob.get("Element") not in ("Fire", "Undead")
            now, sp, how = who.cast(960, 240) + THINKS_SEC, 40.0, f"wall, {how}"
        else:
            fire, pushed = 0.0, False
        while hp > 0 and now < 90:
            if comes is not None and not stands:
                left = away - (now - comes) / step
                if fire and left <= 3:
                    hp, comes = hp - fire, now + (who.wall * 2 * step if pushed else 0.0)
                    away, fire = 3.0, 0.0
                    continue
            else:
                left = away if stands else 9.0
            beside = left <= reach
            name, damage, cast, delay, cost, back = near if beside else far
            if beside:
                if cast > gap - THINKS_SEC / 2:
                    return None  # Broken off every time.
                how = f"{how} / {name}" if "/" not in how else how
                blows = max(1.0, (cast + max(delay, 0.0) + THINKS_SEC) / gap)
                lost += blows * self.blow(who, mob)
            elif comes is not None and not stands and now + cast - comes > (away - reach) * step:
                # It arrives while we cast: broken off.
                now = comes + (away - reach) * step + THINKS_SEC
                away, comes = float(reach), now
                lost += self.blow(who, mob)
                continue
            now += cast
            hp, sp = hp - damage, sp + cost
            if comes is None:
                comes = now
            elif back and not stands:
                here = max(float(reach), away - (now - comes) / step)
                away, comes = here + back, now
            now += (delay if hp > 0 else 0.0) + THINKS_SEC
        return Fight(now, lost, sp, how) if hp <= 0 else None

    def ground(self, name: str, who: Mage, walls: bool) -> tuple[float, ...] | None:
        rows = []
        for mob, count, back in self.prey(name):
            fight = self.fight(who, mob, walls)
            first = str(mob.get("Ai", 6)).zfill(2) in AGGRESSIVE
            if fight is None:
                if first:
                    return None
                continue
            rows.append((mob, count, back, fight, first, self.sold(mob, who.level, name)))
        rows.sort(key=lambda r: -(r[5] - r[3].lost * ZENY_FOR_HP) / (r[3].sec + EXTRA_SEC))
        must, may = [r for r in rows if r[4]], [r for r in rows if not r[4]]
        cells, best = self.world.maps[name][2], None
        for some in range(len(may) + 1):
            chosen = [*must, *may[:some]]
            total = sum(r[1] for r in chosen)
            if not total:
                continue
            walk = max(0.0, 0.65 * math.sqrt(cells / total) - 4) * CELL_SEC
            fight = sum(r[1] * r[3].sec for r in chosen) / total
            each = fight + walk + EXTRA_SEC + search_sec(cells / total)
            back = sum(r[1] / max(1.0, r[2]) for r in chosen)
            kills = 3600 * min(1 / each, back)
            crowd = min(MOST_AT_ONCE, 1 + NOTICED * sum(r[1] for r in chosen if r[4]) / cells)
            lost = sum(r[1] * r[3].lost for r in chosen) / total * crowd
            sp = sum(r[1] * r[3].sp for r in chosen) / total
            loot = sum(r[1] * r[5] for r in chosen) / total
            zeny = kills * (loot - lost * ZENY_FOR_HP)
            base = kills * sum(
                r[1] * r[0].get("BaseExp", 0) * self.world.rate("Exp", r[0].get("Level", 1) - who.level, name)
                for r in chosen
            ) / total  # fmt: skip
            if best is None or zeny > best[0]:
                best = (zeny, kills, loot, lost, sp, base, chosen)
        return best


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[union-attr]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--who", choices=list(WHO), action="append")
    parser.add_argument("--map", action="append", help="only these")
    parser.add_argument("--top", type=int, default=12)
    parser.add_argument("--no-wall", action="store_true", help="as if nobody used Fire Wall")
    args = parser.parse_args()
    play = Play(args.rathena)
    for who in args.who or WHO:
        mage = WHO[who]
        print(f"## {who} {mage.job} MATK {mage.matk:.0f}")
        places = args.map or sorted(play.world.by_warper & play.world.spawns.keys())
        found = []
        for name in places:
            if play.world.least_level(name) <= mage.level and name in play.world.maps:
                row = play.ground(name, mage, not args.no_wall)
                if row is not None:
                    found.append((name, row))
        found.sort(key=lambda f: -f[1][0])
        for name, (zeny, kills, loot, lost, sp, base, chosen) in found[: args.top]:
            bosses = [m["AegisName"] for i in play.world.spawns[name] if is_boss(m := play.world.mobs[i])]
            print(
                f"  {name:<11} {zeny / 1000:5.1f}k z/h  {kills:4.0f} kills  loot {loot:4.0f}"
                f"  HP {lost:4.0f}  SP {sp:3.0f}  base/h {base / 1000:.0f}k  boss {'/'.join(bosses) or '-'}"
            )
            for mob, count, _, fight, first, sold in sorted(chosen, key=lambda r: -r[1])[:4]:
                what = f"{mob['AegisName']} lv{mob['Level']} {mob.get('Element')}{mob.get('ElementLevel', 1)}"
                print(
                    f"      {count:>3} {what} HP {mob['Hp']}{' first' if first else ''}"
                    f"  {fight.sec:.1f}s {fight.how}  -{fight.lost:.0f}  {sold:.0f}z"
                )
    return 0


if __name__ == "__main__":
    sys.exit(main())
