#!/usr/bin/env python3
"""Builds ro_agent/presets/maps.json: what ro-agent has to know to stay on one map. The setting ``route: pay_fild02``,
or a list of maps, uses it, and so does ``lock_map: { map: ... }`` without places (docs/2-dev/26-agent/265).

  python tools/datagen/build_agent_maps.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_maps.py --rathena upstream/rathena --tables dist/data/tables --check

Two kinds of maps:

* those of ro_agent/maps/maps.yaml, written by hand: what to hunt there, at which level, what is sold. Checked here:
  the monsters live there, every MVP and mini boss is named or found, what is to be sold is dropped there and has a
  price, half of the map or more can be walked to.
* every other one that the free warper goes to and where monsters live. For these all of it is worked out: attack
  everything but MVPs and mini bosses, the levels from those of the monsters.

For both, from the same sources as build_agent_routes.py:

* points to walk round in the part that the warper sets one down in, and in every other room of a map without portals.
  From where to where these rooms go stands in ro_agent/src/ro_agent/rules/tables/room.json.
* the arrows from the best to the worst (attr_fix.yml, by the HP of what is hunted).
* the plain things that drop there and that a shop pays for, without metals, ores, gems and what skills use up.
* the town to buy and sell in: Prontera, where the free warper stands, for every map that he goes to. For the others the
  one with the shortest way there and back that sells potions and arrows and from where one can walk to Prontera; a way
  back of more than WING maps counts as that many: then a butterfly wing is cheaper.

A script that breaks a rule is an error, and nothing is written.
"""

from __future__ import annotations

import argparse
import json
import sys
import zlib
from collections import deque
from pathlib import Path
from typing import Any

import yaml
from agent_items import items, numbers, pays
from agent_stamps import finish, watch
from agent_tables import TABLES, table
from build_agent_routes import AGENT, ARROWS, LEAST_GROUND, PRESETS, WALKABLE, Tables
from rank_hunting_spots import body, is_boss, is_plant

SOURCE, OUT, ROOMS = AGENT / "maps" / "maps.yaml", PRESETS / "maps.json", TABLES / "room.json"
PURPOSES, WHO = ("打寶", "練功", "卡片"), ("近戰", "弓箭", "魔法")
HOME = "prontera"
# Maps to walk from Prontera to the warper's map, and how many maps of way home a wing is worth.
TO_WARPER, WING = 2, 6
# What every town needs that is chosen here: arrows and a potion for HP.
ARROW, POTIONS = 1750, {501, 502, 503, 504}
# Metals, ores and gems: a shop only gets them when a script names them. The same as PRECIOUS in ro_agent's
# behavior/town/goods.py; tests/unit/config/test_maps.py looks after that.
PRECIOUS = frozenset(
    {714, 756, 757, 969, 984, 985, 1010, 1011, 6090, 6223, 6224, 6240, 6241, 7444, 7619, 7620}
    | {*range(718, 731), *range(990, 1004), *range(7289, 7298)}
)
# Around the level of the monsters, where they give full experience and do not hit too hard.
BELOW, ABOVE = 5, 15
# Of a map in rooms: with less of it in reach, in percent, the other rooms count (config.maps.LITTLE). Nobody comes down
# within so many cells of its rim (map.cpp, map_search_freecell), and a room of fewer cells is a corner.
LITTLE, EDGE, ROOM = 50, 15, 60


def corners(room: bytes, width: int) -> list[int]:
    """The lower left and the upper right cell."""
    cells = [at for at, inside in enumerate(room) if inside]
    across = [at % width for at in cells]
    return [min(across), cells[0] // width, max(across), cells[-1] // width]


def cross(one: list[int], other: list[int]) -> bool:
    return one[0] <= other[2] and other[0] <= one[2] and one[1] <= other[3] and other[1] <= one[3]


class Loot:
    """What the monsters drop, and what a shop pays for it."""

    def __init__(self, tables: Tables, rathena: Path) -> None:
        self._names, self._mobs = tables.items, tables.world.mobs
        rows = items(rathena)
        self._ids = numbers(rows)
        self._pays = {number: pays(row) for number, row in rows.items()}
        # Plain things that are only there to be sold or for quests. Food, potions and tools are not.
        self._plain = {number for number, row in rows.items() if row.get("Type", "Etc") == "Etc"}
        # What a skill uses up, such as the gemstones of the mages.
        for skill in body(rathena / "db/re/skill_db.yml"):
            costs = (skill.get("Requires") or {}).get("ItemCost") or ()
            self._plain -= {self._ids[cost["Item"]] for cost in costs if cost["Item"] in self._ids}
        self._plain -= PRECIOUS

    def of(self, mobs: list[int]) -> set[int]:
        drops = (drop["Item"] for mob in mobs for drop in self._mobs[mob].get("Drops") or [])
        return {self._ids[name] for name in drops if name in self._ids}

    def plain(self, dropped: set[int]) -> list[int]:
        return sorted(item for item in dropped & self._plain if self._pays.get(item))

    def sold(self, names: list[str], mobs: list[int], wrong: list[str]) -> list[list[Any]]:
        dropped, found = self.of(mobs), []
        for name in names:
            some = [item for item, _ in self._names.get(name, []) if item in dropped]
            if not some:
                wrong.append(f"{name} is not dropped there")
            elif not self._pays.get(some[0]):
                wrong.append(f"no shop pays for {name}")
            else:
                found.append([some[0], name])
        return found


class Ways:
    """How many maps one walks from one to another (world_info.tsv, links of type 200, between parts of maps)."""

    def __init__(self, tables: Path) -> None:
        self._links: dict[str, list[tuple[str, int, int]]] = {}
        for line in (tables / "world_info.tsv").read_text(encoding="utf-8").splitlines():
            c = line.split("\t")
            if c[0] == "link" and c[3] == "200":
                self._links.setdefault(c[1], []).append((c[9], int(c[12]), int(c[13])))

    def far(self, start: str) -> dict[str, int]:
        seen, todo, found = {(start, -1)}, deque([(start, -1, 0)]), {start: 0}
        while todo:
            name, part, steps = todo.popleft()
            for to, leaves, comes in self._links.get(name, ()):
                if (part >= 0 and leaves >= 0 and leaves != part) or (to, comes) in seen:
                    continue
                seen.add((to, comes))
                found.setdefault(to, steps + 1)
                todo.append((to, comes, steps + 1))
        return found


class Builder:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.tables, self.ways = Tables(rathena, tables), Ways(tables)
        self.loot = Loot(self.tables, rathena)
        # Map to the boxes of its rooms, where only a wing leads from one to the other.
        self.rooms: dict[str, list[list[int]]] = {}
        self.sold = {
            town: {int(item) for goods in row["shops"].values() for item in goods}
            for town, row in self.tables.towns.items()
        }
        complete = (town for town, goods in self.sold.items() if ARROW in goods and goods & POTIONS)
        # Who saves in a town with no free way to Prontera cannot get to the next map with the warper.
        self.out = {town: far for town in complete if HOME in (far := self.ways.far(town))}
        self.towns = list(self.out)
        # What no shop should get, wherever it is found (presets/player.yaml).
        player = yaml.safe_load((PRESETS / "player.yaml").read_text(encoding="utf-8"))
        names = player["items"]["pickup"]["priority_items"]
        self.kept = {name: {item for item, _ in self.tables.items.get(name.partition(" #")[0], [])} for name in names}

    def home(self, place: str) -> str:
        if place in self.tables.world.by_warper:
            # Seen live with Juno as the town of yuno_fild07: seven minutes on foot through three maps, and most of 390
            # potions drunk on the way. From Prontera he sets one down there within a minute.
            return HOME
        back = self.ways.far(place)

        def far(town: str) -> tuple[int, int, bool]:
            there = TO_WARPER if town == HOME else self.out[town].get(place, 99)
            return there + min(WING, back.get(town, 99)), back.get(town, 99), town != HOME

        return min(self.towns, key=far)

    def arrows(self, place: str, hunt: list[int]) -> list[int]:
        world, here = self.tables.world, self.tables.world.spawns[place]

        def time(arrow: int) -> float:
            return sum(
                here[mob][0] * world.mobs[mob]["Hp"] / max(0.01, world.element(ARROWS[arrow], world.mobs[mob]))
                for mob in hunt
            )

        return sorted(ARROWS, key=time)

    def row(self, place: str, hunt: list[int], more: dict[str, Any]) -> dict[str, Any]:
        """What is worked out for every map."""
        world = self.tables.world
        here = world.spawns[place]
        bosses = sorted(mob for mob in here if is_boss(world.mobs[mob]) and mob not in hunt)
        count = sum(here[mob][0] for mob in hunt)
        level = round(sum(here[mob][0] * world.mobs[mob].get("Level", 1) for mob in hunt) / count)
        dropped = self.loot.of([*hunt, *(mob for mob in here if mob not in hunt)])
        usual = {
            "map": place,
            "name": self.tables.names.get(("map", place)) or place,
            "levels": [max(1, level - BELOW), level + ABOVE],
            "home": self.home(place),
            "bosses": bosses,
            "arrows": self.arrows(place, hunt),
            "keep": [[min(ids), name.partition(" #")[0]] for name, ids in self.kept.items() if ids & dropped],
            "loot": self.loot.plain(dropped - set().union(*self.kept.values())),
            "ground": self.tables.ground.part(place)[1],
            "waypoints": self.points(place),
        }
        return usual | more

    def points(self, place: str) -> list[list[int]]:
        """To walk round. Where the server has no portal from one room to the next only a wing leads there, and one comes
        down in any of them: so each has points of its own. The round goes on with the nearest."""
        ground = self.tables.ground
        reached, share = ground.part(place)
        found = ground.points(place)
        if share >= LITTLE or ground.warps.get(place):
            return found
        boxes = [corners(reached, ground.packed[place][0])]
        width, height, packed = ground.packed[place]
        cells, seen = zlib.decompress(packed), bytearray(reached)
        for y in range(EDGE, height - EDGE):
            for x in range(EDGE, width - EDGE):
                if cells[y * width + x] in WALKABLE and not seen[y * width + x]:
                    room = ground.part(place, (x, y))[0]
                    seen = bytearray(map(max, seen, room))
                    if sum(room) >= ROOM:
                        found += ground.points(place, (x, y))
                        boxes.append(corners(room, width))
        # A box is as good as a list of cells, but only where no room reaches into the box of another.
        if not any(cross(one, other) for at, one in enumerate(boxes) for other in boxes[:at]):
            self.rooms[place] = boxes
        return found

    def script(self, step: dict[str, Any], wrong: list[str]) -> dict[str, Any]:
        """One of maps.yaml."""
        world, place = self.tables.world, step["map"]
        here = world.spawns.get(place, {})
        if place not in self.tables.ground.landing or place not in world.by_warper:
            wrong.append("the free warper does not go there")
            return {}
        for mob in [*step["hunt"], *step.get("avoid", ())]:
            if world.names.get(mob) not in here:
                wrong.append(f"{mob} does not live there")
        if step["purpose"] not in PURPOSES or not set(step["who"]) <= set(WHO):
            wrong.append("purpose or who is none of those that are known")
        low, high = step["levels"]
        if not 0 < low < high:
            wrong.append(f"levels {low}..{high}")
        if step["home"] not in self.towns:
            wrong.append(f"{step['home']} is no town with potions and arrows that one can walk to Prontera from")
        if wrong:
            return {}
        hunt = [world.names[mob] for mob in step["hunt"]]
        others = (world.names[mob] for mob in step.get("avoid", ()))
        avoid = [mob for mob in others if not is_boss(world.mobs[mob])]
        if (share := self.tables.ground.part(place)[1]) < LEAST_GROUND:
            wrong.append(f"only {share} % of the map can be walked to from where the warper sets one down")
        monster = self.tables.monster
        return self.row(
            place,
            hunt,
            {
                "title": step["title"],
                "purpose": step["purpose"],
                "who": step["who"],
                "element": step["element"],
                "levels": step["levels"],
                "home": step["home"],
                "hunt": [monster(world.mobs[mob]["AegisName"]) for mob in hunt],
                "avoid": [monster(world.mobs[mob]["AegisName"]) for mob in avoid],
                "sell": self.loot.sold(step["sell"], hunt, wrong),
                "note": step["note"],
            },
        )

    def others(self, done: set[str]) -> tuple[list[dict[str, Any]], dict[str, str]]:
        """All other maps with monsters, and why not for those that cannot be had."""
        world, found, without = self.tables.world, [], {}
        for place in sorted(world.spawns.keys() - done):
            if place not in world.maps or "@" in place:
                continue
            mobs = [mob for mob in world.spawns[place] if world.mobs[mob].get("Hp") and not is_plant(world.mobs[mob])]
            hunt = [mob for mob in mobs if not is_boss(world.mobs[mob]) and str(mob) not in self.tables.never]
            if not hunt:
                without[place] = "boss" if mobs else "empty"
            elif place not in self.tables.ground.landing or place not in world.by_warper:
                without[place] = "far"
            else:
                found.append(self.row(place, hunt, {}))
        return found, without


def build(rathena: Path, tables: Path) -> tuple[str, str, list[str]]:
    """maps.json, room.json, and what is wrong."""
    builder, wrong, rows = Builder(rathena, tables), [], []
    scripts = yaml.safe_load(SOURCE.read_text(encoding="utf-8"))["maps"]
    for step in scripts:
        mine: list[str] = []
        rows.append(builder.script(step, mine))
        wrong += [f"{step['map']}: {text}" for text in mine]
    for name in ("map", "title"):
        if len({step[name] for step in scripts}) < len(scripts):
            wrong.append(f"one {name} twice")
    if wrong:
        return "", "", wrong
    others, without = builder.others({step["map"] for step in scripts})
    names = {arrow: builder.tables.names["item", str(arrow)] for arrow in ARROWS}
    weights = {item: weight for some in builder.tables.items.values() for item, weight in some}

    def text(row: Any) -> str:
        return json.dumps(row, ensure_ascii=False, separators=(",", ":"))

    arrows = text({arrow: [name, weights[arrow]] for arrow, name in names.items()})
    lines = ",\n".join(text(row) for row in [*rows, *others])
    rooms = table(__file__, {"rooms": builder.rooms})
    return f'{{"arrows":{arrows},\n"without":{text(without)},\n"maps":[\n{lines}\n]}}\n', rooms, []


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="write nothing; fail when maps.json is not up to date")
    args = parser.parse_args()
    text, rooms, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    done = f"{len(json.loads(text)['maps'])} maps, {len(text.encode()) // 1024} KiB"
    return finish({OUT: text, ROOMS: rooms}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
