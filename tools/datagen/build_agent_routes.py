#!/usr/bin/env python3
"""Builds ro_agent/presets/routes.json: for each job and style where to train at which level. ro-agent's setting
``route: 自動`` follows it (docs/2-dev/26-agent/265).

  python tools/datagen/build_agent_routes.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_routes.py --rathena upstream/rathena --tables dist/data/tables --check

Source: ro_agent/routes/*.yaml, written by hand with the help of rank_hunting_spots.py and players' guides. They are
checked here against what the server has (rAthena, read as data at build time), and completed from it:

* what lives on a map (npc files): what is hunted must live there, and every MVP and mini boss must be named.
* map_cache.dat, ro_server's warper_tw.txt and the gates behind his maps (ro_agent gates.py): points to walk round, on ground that can be walked to from where the
  free warper sets one down. That must be half of the map or more, but for the place of a boss.
* presets/towns.json: the town must sell the potions and at least one kind of the ammunition.
* attr_fix.yml: a step whose first ammunition is the silver arrow gets the arrow that kills what lives there
  fastest.
* agent_catalog.tsv, skill_tree.yml, mmo.hpp: names and numbers.

Each MVP of routes/bosses.yaml that has a script (presets/encounters) becomes a route of one step, for every job.

A route that breaks a rule is an error, and nothing is written.
"""

from __future__ import annotations

import argparse
import collections
import functools
import json
import re
import struct
import sys
import textwrap
import zlib
from collections import deque
from pathlib import Path
from typing import Any

import yaml
from agent_stamps import finish, watch
from build_agent_builds import DOUBLES, jobs_of
from rank_hunting_spots import WALKABLE, World, is_boss

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ro_agent" / "src"))
from ro_agent.rules.gates import GATES  # noqa: E402

AGENT = ROOT / "ro_agent"
SOURCE, PRESETS = AGENT / "routes", AGENT / "presets"
OUT = PRESETS / "routes.json"
FAR = AGENT / "src" / "ro_agent" / "rules" / "one_way_table.py"
WIDE = AGENT / "src" / "ro_agent" / "rules" / "wide_portals_table.py"
HOME = "prontera"
# So many portals to it can be walked: Payon and Orc Dungeon are seven away, Juno ten.
LONG = 8
BOSSES = "bosses.yaml"
#: Where some begin their life, on an island the free warper does not go to (rathena conf/char_athena.conf).
BORN = {"lasa_fild01": (48, 297)}
WARPER = ROOT / "ro_server" / "data" / "import" / "npc" / "warper_tw.txt"
TOP_LEVEL = 276
# Cells between two points to walk to, and how near to one its cell may lie.
APART = 40
# So far from the edge of a portal: nobody means to walk into one on the round.
WARP_CELLS = 6
# What the agent keeps from around each portal it sees (behavior.movement: PORTAL_CELLS), so wider ones are listed.
SEEN_CELLS = 3
# Of less of a map (percent) nothing comes: the monsters are spread over all of it.
LEAST_GROUND = 50
# The ammunition of the dealers that hits about as hard as each other, by element. The cheapest one first.
ARROWS = {
    1770: "Neutral",
    1751: "Holy",
    1752: "Fire",
    1754: "Water",
    1755: "Wind",
    1756: "Earth",
    1757: "Ghost",
    1767: "Dark",
    1762: "Poison",
}
KUNAI = {
    1220001: "Neutral",
    1220004: "Holy",
    13258: "Fire",
    13255: "Water",
    13257: "Wind",
    13256: "Earth",
    1220002: "Ghost",
    1220003: "Dark",
    13259: "Poison",
}
BULLETS = {
    13200: "Neutral",
    13221: "Holy",
    13228: "Fire",
    13230: "Water",
    13229: "Wind",
    13232: "Dark",
    13231: "Poison",
}
BULLETS_100 = {
    13215: "Neutral",
    13220: "Holy",
    13216: "Fire",
    13217: "Water",
    13218: "Wind",
    13219: "Earth",
}
BALLS = {
    18000: "Neutral",
    18004: "Neutral",
    18001: "Holy",
    18008: "Fire",
    18005: "Water",
    18006: "Wind",
    18007: "Earth",
    18003: "Ghost",
    18002: "Dark",
}
# Balls differ in attack as well (rAthena item_db_etc.yml, read 2026-12-29), and only the part of the weapon and the
# ball has the element (battle.cpp battle_calc_attack): what a third job has besides, about, of its own and in hand.
FORCE = {18000: 100, 18004: 250} | dict.fromkeys((18001, 18002, 18003, 18005, 18006, 18007, 18008), 120)
OF_ITS_OWN, IN_HAND = 330, 350
# What a step calls by the first name stands for the best of its kind: from which Base level on, and which.
KINDS = {
    "銀箭矢": {1: ARROWS},
    "飛刀": {1: KUNAI},
    # Below that the plain ones: five times the price is much for a beginner.
    "子彈 #13200": {40: BULLETS, 100: BULLETS_100},
    "加農砲彈": {99: BALLS},
}


def warps_of(rathena: Path) -> dict[str, list[tuple[int, int, int, int]]]:
    """Map to its portals: the middle, and how far each reaches to the sides."""
    found: dict[str, list[tuple[int, int, int, int]]] = {}
    for path in sorted(
        [
            *(rathena / "npc/warps").rglob("*.txt"),
            *(rathena / "npc/re/warps").rglob("*.txt"),
        ]
    ):
        for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
            cells = line.split("\t")
            if (
                line.startswith("//")
                or len(cells) < 4
                or cells[1].strip() not in ("warp", "warp2")
            ):
                continue
            place, span = cells[0].split(","), cells[3].split(",")
            found.setdefault(place[0], []).append(
                (int(place[1]), int(place[2]), int(span[0]), int(span[1]))
            )
    return found


class Ground:
    """The cells of the maps, and where the free warper sets one down."""

    def __init__(self, rathena: Path) -> None:
        self.packed: dict[str, tuple[int, int, bytes]] = {}
        for path in ("db/map_cache.dat", "db/re/map_cache.dat"):
            data = (rathena / path).read_bytes()
            count, at = struct.unpack_from("<H", data, 4)[0], 8
            for _ in range(count):
                name, width, height, size = struct.unpack_from("<12shhi", data, at)
                at += 20
                self.packed[name.split(b"\0")[0].decode()] = (
                    width,
                    height,
                    data[at : at + size],
                )
                at += size
        self.warps = warps_of(rathena)
        self.landing: dict[str, tuple[int, int]] = {}
        text = WARPER.read_text(encoding="utf-8")
        for block in re.findall(
            r"setarray \.@m\$, (.*?);.*?setarray \.@x, (.*?);\s*setarray \.@y, (.*?);",
            text,
            flags=re.DOTALL,
        ):
            maps, xs, ys = ([v.strip(' "') for v in part.split(",")] for part in block)
            self.landing |= {
                m: (int(x), int(y)) for m, x, y in zip(maps, xs, ys, strict=True)
            }
        self.landing |= {name: gate.lands for name, gate in GATES.items()} | BORN

    @functools.lru_cache(maxsize=1)  # noqa: B019 - one for the whole run
    def part(
        self, name: str, start: tuple[int, int] | None = None
    ) -> tuple[bytes, int]:
        """1 for each cell that one can walk to from where the warper sets one down (or from ``start``), and that part
        in percent of all ground. Links cut some maps into parts."""
        width, _, packed = self.packed[name]
        cells = zlib.decompress(packed)
        start = start or self.landing[name]
        home = start[1] * width + start[0]
        reached = bytearray(len(cells))
        reached[home] = 1
        todo = deque([home])
        while todo:
            at = todo.popleft()
            x = at % width
            for step in (-1, 1, -width, width):
                to = at + step
                if (
                    (step == -1 and x == 0)
                    or (step == 1 and x == width - 1)
                    or not 0 <= to < len(cells)
                ):
                    continue
                if not reached[to] and cells[to] in WALKABLE:
                    reached[to] = 1
                    todo.append(to)
        return bytes(reached), 100 * sum(reached) // max(
            1, len(cells) - len(cells.translate(None, WALKABLE))
        )

    def points(
        self, name: str, start: tuple[int, int] | None = None
    ) -> list[list[int]]:
        width, height, _ = self.packed[name]
        start, (reached, _) = start or self.landing[name], self.part(name, start)
        found = []
        warps = self.warps.get(name, [])

        def carried_off(x: int, y: int) -> bool:
            return any(
                abs(x - wx) <= sx + WARP_CELLS and abs(y - wy) <= sy + WARP_CELLS
                for wx, wy, sx, sy in warps
            )

        half = APART // 2
        for cy in range(half, height, APART):
            for cx in range(half, width, APART):
                best = None
                for y in range(max(2, cy - half + 5), min(height - 2, cy + half - 5)):
                    for x in range(
                        max(2, cx - half + 5), min(width - 2, cx + half - 5)
                    ):
                        if reached[y * width + x] and all(
                            reached[(y + dy) * width + x + dx]
                            for dx in (-2, 0, 2)
                            for dy in (-2, 0, 2)
                        ):
                            off = (x - cx) ** 2 + (y - cy) ** 2
                            if (best is None or off < best[0]) and not carried_off(
                                x, y
                            ):
                                best = off, x, y
                if best is not None:
                    found.append((best[1], best[2]))
        # From where the warper sets one down always on to the nearest that is left.
        order, here = [], start
        while found:
            here = min(
                found, key=lambda p: ((p[0] - here[0]) ** 2 + (p[1] - here[1]) ** 2, p)
            )
            found.remove(here)
            order.append(list(here))
        return order or [list(start)]


class Tables:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.world, self.ground = World(rathena), Ground(rathena)
        self.jobs = jobs_of(rathena)
        self.names: dict[tuple[str, str], str] = {}
        self.items: dict[str, list[tuple[int, int]]] = {}
        for line in (
            (tables / "agent_catalog.tsv").read_text(encoding="utf-8").splitlines()
        ):
            c = line.split("\t")
            if len(c) > 2 and c[0] == "map":
                self.names["map", c[1]] = c[2].strip()
            elif len(c) > 3 and c[0] == "mob":
                self.names["mob", c[1]] = c[3].strip()
            elif len(c) > 5 and c[0] == "item":
                self.names["item", c[1]] = c[3].strip() or c[2]
                for name in {c[2], c[3].strip()} - {""}:
                    self.items.setdefault(name, []).append((int(c[1]), int(c[5] or 0)))
        # What no plan ever hunts: eggs, plants.
        never = yaml.safe_load(
            (PRESETS / "control" / "monsters.yaml").read_text(encoding="utf-8")
        )["ignore_list"]
        self.never = {
            number
            for (kind, number), name in self.names.items()
            if kind == "mob" and name in never
        }
        self.towns = json.loads((PRESETS / "towns.json").read_text(encoding="utf-8"))
        self.styles = {
            job: {style[1] for style in row["styles"]}
            for row in json.loads(
                (PRESETS / "builds.json").read_text(encoding="utf-8")
            )["jobs"]
            for job in row["ids"]
        }

    def ids_of(self, jobs: list[str], wrong: list[str]) -> list[int]:
        """With the mounted, dressed and baby forms of each job, unless they are named themselves."""
        found = set()
        for job in jobs:
            if job not in self.jobs:
                wrong.append(f"no such job: {job}")
                continue
            found.add(self.jobs[job])
            for name, number in self.jobs.items():
                double = DOUBLES.match(name)
                if re.sub(r"^baby_", "", double[1] if double else name) == job:
                    found.add(number)
        return sorted(found)

    def monster(self, name: str) -> list[Any]:
        number = self.world.names[name]
        return [
            number,
            self.names.get(("mob", str(number))) or self.world.mobs[number]["Name"],
        ]


# What the list of bosses calls them.
MEMBERS = {"tank": "坦克", "healer": "補師", "support": "輔助", "damage": "輸出"}
ROLES = {
    "tank": "坦克",
    "heal": "補師",
    "area": "範圍輸出",
    "ranged": "遠程輸出",
    "melee": "近戰輸出",
    "support": "輔助",
}


def party_of(step: dict[str, Any], wrong: list[str]) -> list[str]:
    """Who goes along, in words for the player."""
    found = []
    for member in step.get("party") or []:
        if member["role"] not in ROLES:
            wrong.append(f"no such role: {member['role']}")
            continue
        found.append(f"{ROLES[member['role']]}（{member['style']}）：{member['why']}")
    return found


def best_ammo(
    tables: Tables,
    place: str,
    hunt: list[str],
    prices: dict[int, int],
    kinds: dict[int, str],
) -> int | None:
    """The one that takes the least time for all that is hunted there: how many there are, and how much HP they have."""
    world = tables.world
    here = world.spawns[place]

    def hits(ammo: int, mob: dict[str, Any]) -> float:
        helps = world.element(kinds[ammo], mob)
        return OF_ITS_OWN + (IN_HAND + FORCE[ammo]) * helps if ammo in FORCE else max(0.01, helps)

    def time(ammo: int) -> float:
        total = 0.0
        for name in hunt:
            mob = world.mobs[world.names[name]]
            total += (
                here[world.names[name]][0]
                * mob["Hp"]
                / hits(ammo, mob)
            )
        return total

    return min((ammo for ammo in kinds if ammo in prices), key=time, default=None)


def build_step(
    tables: Tables, step: dict[str, Any], wrong: list[str], *, boss_place: bool = False
) -> dict[str, Any]:
    world, place = tables.world, step["map"]
    here = world.spawns.get(place, {})
    if place not in tables.ground.landing or place not in world.by_warper | BORN.keys():
        wrong.append("the free warper does not go there")
        return {}
    if step["levels"][0] < world.least_level(place):
        wrong.append(f"one gets in there only from Base {world.least_level(place)} on")
    if (
        not boss_place
        and place not in BORN
        and (share := tables.ground.part(place)[1]) < LEAST_GROUND
    ):
        wrong.append(
            f"only {share} % of the map can be walked to from where the warper sets one down"
        )
    hunt, avoid = step["hunt"], step.get("avoid") or []
    for mob in [*hunt, *avoid]:
        if world.names.get(mob) not in here:
            wrong.append(f"{mob} does not live there")
    hunt = [mob for mob in hunt if str(world.names.get(mob)) not in tables.never]
    if not hunt:
        wrong.append("nothing to hunt")
    if wrong:
        return {}
    bosses = [
        i
        for i in here
        if is_boss(world.mobs[i]) and world.mobs[i]["AegisName"] not in hunt
    ]
    for boss in bosses:
        if world.mobs[boss]["AegisName"] not in avoid:
            wrong.append(
                f"boss {world.mobs[boss]['AegisName']} is neither in hunt nor in avoid"
            )
    town = tables.towns.get(step["home"])
    if town is None:
        wrong.append(f"{step['home']} is no town of towns.json")
        return {}
    prices = {
        int(item): price
        for shop in town["shops"].values()
        for item, price in shop.items()
    }
    goods: dict[str, list[list[Any]]] = {}
    for kind in ("ammo", "potions"):
        goods[kind] = []
        for label in step.get(kind) or []:
            name, _, number = label.partition(" #")
            known = [
                row for row in tables.items.get(name, []) if number in ("", str(row[0]))
            ]
            sold = [(item, weight) for item, weight in known if item in prices]
            if not sold:
                wrong.append(
                    f"{label}: {step['home']} does not sell it"
                    if known
                    else f"no such item: {label}"
                )
                continue
            item, weight = sold[0]
            by_level = KINDS.get(label, {}) if kind == "ammo" else {}
            fit = [kinds for low, kinds in by_level.items() if low <= step["levels"][0]]
            if fit and (best := best_ammo(tables, place, hunt, prices, fit[-1])):
                item, name = best, tables.names["item", str(best)]
            row = [item, name, weight if kind == "ammo" else prices[item]]
            if row not in goods[kind]:
                goods[kind].append(row)
    return {
        "levels": step["levels"],
        "map": place,
        "map_name": tables.names.get(("map", place)) or place,
        "home": step["home"],
        "hunt": [tables.monster(mob) for mob in hunt],
        "avoid": [
            tables.monster(mob) for mob in avoid if world.names[mob] not in bosses
        ],
        "bosses": bosses,
        **goods,
        "waypoints": tables.ground.points(place),
        "note": " ".join(str(step.get("note") or "").split()),
        **({"party": party} if (party := party_of(step, wrong)) else {}),
    }


def build_boss(
    tables: Tables, boss: dict[str, Any], jobs: list[int], wrong: list[str]
) -> dict[str, Any]:
    """Whoever asks for it by name goes there from the level on that it takes with a party."""
    world = tables.world
    for member in boss["party"]["members"]:
        wrong += [
            f"no such job: {job}" for job in member["jobs"] if job not in tables.jobs
        ]
    others = [
        world.mobs[mob]["AegisName"]
        for mob in world.spawns.get(boss["map"], {})
        if is_boss(world.mobs[mob]) and world.mobs[mob]["AegisName"] != boss["mob"]
    ]
    solo = boss["solo"]
    alone = (
        f"一個人打建議 {solo['level']} 級以上（{solo['style']}）。"
        if solo
        else "不建議一個人打。"
    )
    step = {
        "levels": [boss["party"]["level"], TOP_LEVEL],
        "map": boss["map"],
        "home": "prontera",
        "hunt": [boss["mob"]],
        "avoid": others,
        "note": alone + str(boss["note"] or ""),
    }
    if not (PRESETS / boss["encounter"]).is_file():
        wrong.append(f"no file {boss['encounter']}")
    built = build_step(tables, step, wrong, boss_place=True) | {
        "encounter": boss["encounter"]
    }
    built["party"] = [
        f"{MEMBERS[member['role']]}：{member['why']}"
        for member in boss["party"]["members"]
    ]
    row = {
        "key": boss["mob"].lower(),
        "name": boss["name"],
        "mode": "boss",
        "jobs": jobs,
        "styles": [],
    }
    return row | {"script": "", "steps": [built]}


def build(rathena: Path, tables_dir: Path) -> tuple[str, list[str]]:
    tables, wrong, rows = Tables(rathena, tables_dir), [], []
    seen: set[str] = set()
    for file in sorted(SOURCE.glob("*.yaml")):
        if file.name == BOSSES:
            continue
        for route in yaml.safe_load(file.read_text(encoding="utf-8"))["routes"]:
            who = f"{file.name} {route['key']}"
            mine: list[str] = []
            if route["key"] in seen or route["name"] in seen:
                mine.append("key or name twice")
            seen |= {route["key"], route["name"]}
            jobs = tables.ids_of(route["jobs"], mine)
            for style in route["styles"]:
                if not any(style in tables.styles.get(job, ()) for job in jobs):
                    mine.append(f"no build has the style {style}")
            if not (PRESETS / route["script"]).is_file():
                mine.append(f"no file {route['script']}")
            end, steps = None, []
            for step in route["steps"]:
                bad: list[str] = []
                low, high = step["levels"]
                if low >= high or (end is not None and low != end):
                    bad.append(f"levels {low}..{high} after {end}")
                end = high
                steps.append(build_step(tables, step, bad))
                mine += [f"{low}-{high} {step['map']}: {text}" for text in bad]
            wrong += [f"{who}: {text}" for text in mine]
            rows.append(
                {k: route[k] for k in ("key", "name", "mode")}
                | {"jobs": jobs, "styles": route["styles"]}
            )
            rows[-1] |= {"script": route["script"], "steps": steps}
    everybody = sorted({job for row in rows for job in row["jobs"]})
    for boss in yaml.safe_load((SOURCE / BOSSES).read_text(encoding="utf-8"))["bosses"]:
        if boss["encounter"]:
            mine = (
                ["key or name twice"]
                if {boss["mob"].lower(), boss["name"]} & seen
                else []
            )
            rows.append(build_boss(tables, boss, everybody, mine))
            wrong += [f"{BOSSES} {boss['mob']}: {text}" for text in mine]
    if wrong:
        return "", wrong
    lines = ",\n".join(
        json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows
    )
    return '{"routes":[\n' + lines + "\n]}\n", []


def one_way(tables: Path) -> str:
    """The maps one gets to and has no free way home from: only links that are walked count (world_info.tsv, type 200),
    between the parts of a map that they lead to. Of them those from where the ground of the castaways can be reached."""
    links: dict[str, list[tuple[str, int, int]]] = {}
    maps = set()
    for line in (tables / "world_info.tsv").read_text(encoding="utf-8").splitlines():
        c = line.split("\t")
        if c[0] == "map":
            maps.add(c[1])
        elif c[0] == "link" and c[3] == "200":
            links.setdefault(c[1], []).append((c[9], int(c[12]), int(c[13])))

    def reaches(start: str) -> dict[str, int]:
        """With the number of portals on the way."""
        # Leniently: whoever is on a map may be in any part of it, but goes on from the part he came in at.
        seen, todo, found = {(start, -1)}, collections.deque([(start, -1, 0)]), {}
        while todo:
            name, part, far = todo.popleft()
            found.setdefault(name, far)
            for to, leaves, comes in links.get(name, ()):
                if part >= 0 and leaves >= 0 and leaves != part:
                    continue
                if (to, comes) not in seen:
                    seen.add((to, comes))
                    todo.append((to, comes, far + 1))
        return found

    ground = next(
        r["steps"][0]["map"]
        for file in sorted(SOURCE.glob("*.yaml"))
        for r in yaml.safe_load(file.read_text(encoding="utf-8")).get("routes", ())
        if r["key"] == "castaway"
    )
    from_here = {name: reaches(name) for name in maps}
    none = sorted(name for name, there in from_here.items() if HOME not in there)
    near = sorted(name for name in none if ground in from_here[name])
    long = sorted(
        name for name, there in from_here.items() if there.get(HOME, 0) > LONG
    )

    ways = [
        f"{name.lower()}:{','.join(sorted({to.lower() for to, _, _ in out}))}"
        for name, out in sorted(links.items())
    ]

    def table(names: list[str]) -> str:
        return "\n".join(
            textwrap.wrap(
                " ".join(names),
                112,
                initial_indent="    ",
                subsequent_indent="    ",
                break_on_hyphens=False,
                break_long_words=False,
            )
        )

    return f'''"""Maps from where no way that is free leads to Prontera. Made by tools/datagen/build_agent_routes.py."""

ONE_WAY = frozenset(
    """
{table(none)}
    """.split()
)
# From these one can walk to where the money for the way home is earned (ro_agent/routes: castaway).
NEAR_MOROCC = frozenset(
    """
{table(near)}
    """.split()
)
# More than {LONG} portals away from Prontera: a quarter of an hour on foot, and more.
LONG_WALK = frozenset(
    """
{table(long)}
    """.split()
)
# Where the portals of each map lead to, whatever lies between them.
PORTALS = {{
    name: tuple(to.split(","))
    for name, _, to in (
        line.partition(":")
        for line in """
{table(ways)}
        """.split()
    )
}}
'''


def wide_portals(rathena: Path) -> str:
    """The portals that reach further than is seen of them, as cells that lie SEEN_CELLS apart all over each."""

    def along(middle: int, span: int) -> list[int]:
        return (
            sorted(
                {*range(middle - span, middle + span + 1, SEEN_CELLS), middle + span}
            )
            if span
            else [middle]
        )

    rows = []
    for name, warps in sorted(warps_of(rathena).items()):
        cells = {
            (x, y)
            for wx, wy, sx, sy in warps
            if max(sx, sy) > SEEN_CELLS
            for x in along(wx, sx)
            for y in along(wy, sy)
        }
        if cells:
            rows.append(f"{name} " + " ".join(f"{x},{y}" for x, y in sorted(cells)))
    lines = "\n".join(
        line
        for row in rows
        for line in textwrap.wrap(
            row, 116, subsequent_indent=" ", break_on_hyphens=False
        )
    )
    return f'''"""Portals wider than what is seen of them: the map, then cells all over them. Made by
tools/datagen/build_agent_routes.py."""

_CELLS = """
{lines}
"""


def _read() -> dict[str, tuple[tuple[int, int], ...]]:
    found: dict[str, list[tuple[int, int]]] = {{}}
    name = ""
    for line in _CELLS.strip().splitlines():
        words = line.split()
        if not line.startswith(" "):
            name, *words = words
        for word in words:
            x, y = word.split(",")
            found.setdefault(name.casefold(), []).append((int(x), int(y)))
    return {{name: tuple(cells) for name, cells in found.items()}}


WIDE_PORTALS = _read()
'''


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument(
        "--tables", type=Path, required=True, help="the folder with agent_catalog.tsv"
    )
    parser.add_argument(
        "--check",
        action="store_true",
        help="write nothing; fail when routes.json is not up to date",
    )
    args = parser.parse_args()
    text, wrong = build(args.rathena, args.tables)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    made = {OUT: text, FAR: one_way(args.tables), WIDE: wide_portals(args.rathena)}
    done = f"{len(json.loads(text)['routes'])} routes, {len(text.encode()) // 1024} KiB"
    return finish(made, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
