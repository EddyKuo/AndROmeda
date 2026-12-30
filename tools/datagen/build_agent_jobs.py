#!/usr/bin/env python3
"""Builds ro_agent/presets/job_quests.json: the official quests for the second jobs, and for the first ones that
want more than a talk, as ro-agent does them itself when ``job_change`` names such a job (docs/2-dev/26-agent/265 §5.8).

  python tools/datagen/build_agent_jobs.py --rathena upstream/rathena --tables dist/data/tables
  python tools/datagen/build_agent_jobs.py --rathena upstream/rathena --tables dist/data/tables --check

Source: ro_agent/job_quests/*.yaml, read out of the scripts by hand (its README.md has the format). They are checked
here against what the server has (rAthena, read as data at build time), and completed from it:

* quest_db.yml: every quest id.
* the job's script and the warps: an NPC stands where the file says, and from which maps one can walk to it.
* the script again: the English text of every answer. twro_text.tsv: its Chinese one, as the client shows it.
* npc files and mob_db.yml: a material's monsters live on that map and drop it.
* map_cache.dat and ro_server's warper_tw.txt: points to walk round there, and the floor of an arena with its traps.

A quest that breaks a rule is an error, and nothing is written. So is a field that nobody reads (quest_files.py). Where a
material cannot be hunted, for want of a way or of monsters, is said and left out.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import zlib
from collections import deque
from collections.abc import Callable, Sequence
from functools import cached_property
from pathlib import Path
from typing import Any

import build_agent_towns as towns
import build_map_npcs as map_npcs
import yaml
from agent_items import IMPORT, asks, items
from agent_stamps import finish, watch
from build_agent_routes import APART, PRESETS, Tables
from maze import Maze, doors_of
from prey_spots import MANY, where_most_are
from quest_files import strange
from rank_hunting_spots import WALKABLE, body, is_boss, is_plant

from ro_agent.rules.gates import maps_before

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "job_quests"
OUT = PRESETS / "job_quests.json"
# What a quest is said to count that counts whatever lives on its map.
ANY = "怪物"
# Quests that begin at this level are for a third job, or a fourth.
THIRD_JOB_LEVEL = 99
# The places of gear, as the bag of the client names them.
PLACES = {"Head_Low": 1, "Garment": 4, "Right_Accessory": 8, "Armor": 16, "Left_Hand": 32, "Shoes": 64}
PLACES |= {"Left_Accessory": 128, "Both_Accessory": 136, "Head_Top": 256, "Head_Mid": 512}
# So many warps away the NPC is still walked to; from farther off by way of the free warper.
NEAR_WARPS = 3
# A map, and what can be walked of it without a warp.
Room = tuple[str, str]
# An NPC may stand this far from the cell in the file (one that is walked into has its own cell).
SLACK = 1
# Whoever stands further than this from any floor stands behind a counter; and nobody speaks over a wider one.
BESIDE, MOST_BEHIND = 2, 8
# So many of a boss without a reward for it on one map are no bosses to flee.
CROWD = 10
# As in the program (arena.OFF_CELLS).
STEP_OFF = 4
# A place that is fit for hunting has at least this many of the monster where the warper's guests can walk to (a source
# that says ``few: true``: any number, if they can walk nearly everywhere); how many places to keep for one thing.
FEWEST, OPEN, MOST_PLACES = 10, 90, 3
# The market of the Eden Group (npc/re/merchants/eden_market.txt): dear, a limited stock a day, closed on Wednesdays. Only
# who bears the mark of the group is let through the door, and this one takes us from there.
MARKET: dict[str, Any] = {
    "script": "npc/re/merchants/eden_market.txt",
    "eden": "npc/re/quests/eden/eden_common.txt",
    "town": "prontera",
    "step": {
        "when": {},
        "do": "talk",
        "npc": {"map": "moc_para01", "x": 106, "y": 38},
        "nearest_town": "prontera",
        "answers": [{"zh": "前往伊甸園市集！", "en": "Move to Eden Market Group!"}],
    },
}
# What an answer is that cannot be written down: the only entry of its menu, with the character's name.
OWN_NAME = re.compile(r"^[<{].*[>}]$")
# So near to somebody one can speak to him in a trial.
REACH = 3
# Cells of an arena: may be stood on, sets off a trap, stops arrows too, stops only the feet.
FLOOR, TRAP, WALL, PIT = ".", "x", "#", "~"
CELL_WALL, CELL_WATER, CELL_PIT = 1, 3, 5
# The hall of the Eden Group. The client's own data knows a door to it (morocc 204,287) that is not on the server, and
# its GPS would choose that one: so no way there begins in Morocc.
EDEN, NO_DOOR = "moc_para01", "morocc"
# Where nobody can walk away from: who carries one out, and to which towns by which entries of the menu. The first is for
# those whose home is not among them. ``leave`` in a file names one of these.
LEAVE: dict[str, tuple[list[Any], dict[str, str]]] = {
    "valhalla": (
        ["valkyrie", 44, 33],
        {
            "prontera": "Prontera",
            "morocc": "Morocc",
            "payon": "Payon",
            "geffen": "Geffen",
            "alberta": "Alberta",
            "izlude": "Izlude",
            "aldebaran": "Al De Baran",
            "comodo": "Comodo",
            "yuno": "Juno",
        },
    ),
    "rangers": (["job3_rang01", 90, 43], {"alberta": "Please let me be out"}),
    "minstrels": (["prt_in", 94, 172], {"prontera": "Leave."}),
    # Who trains the Suras keeps a door to the fields before Juno.
    "sura": (["sword_1-1", 222, 169], {"yuno_fild07": "Go outside."}),
}
COLOR = re.compile(r"\^[0-9A-Fa-f]{6}")


class Sources:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.rathena = rathena
        self.tables = Tables(rathena, tables)
        # Quest to what it has one kill.
        quests = body(rathena / "db/re/quest_db.yml")
        self.quests = {row["Id"]: row.get("Targets") or () for row in quests}
        # Quest to what falls only while it is in the log: the names of a monster and an item.
        self.quest_drops = {
            row["Id"]: {(drop.get("Mob"), drop["Item"]) for drop in drops}
            for row in quests
            if (drops := row.get("Drops"))
        }
        self.item_ids: dict[str, int] = {}
        # Kind, attack, and whether that is all there is to it.
        self.weapons: dict[int, tuple[str, int, bool]] = {}
        # From which level on it is worn, and where.
        self.armor: dict[int, tuple[int, int]] = {}
        self.prices: dict[int, int] = {}
        self.items = items(rathena)
        for number, row in self.items.items():
            self.item_ids[row["AegisName"]] = number
            self.prices[number] = asks(row)
            if row.get("Type") == "Weapon":
                plain = not row.get("Script") and not row.get("EquipScript")
                self.weapons[number] = row.get("SubType", ""), row.get("Attack", 0), plain
            elif row.get("Type") == "Armor":
                places = sum(PLACES.get(name, 0) for name, on in row["Locations"].items() if on)
                self.armor[number] = row.get("EquipLevelMin", 0), places
        texts: dict[str, dict[str, str]] = {"menu": {}, "say": {}}
        for line in (tables / "twro_text.tsv").read_text(encoding="utf-8").splitlines():
            cells = line.split("\t")
            if len(cells) >= 3 and cells[0] in texts:
                texts[cells[0]][cells[1].strip()] = cells[2]
        # As the client looks an option up: among the menus first, the last line of the file wins.
        self.menu = texts["say"] | texts["menu"]
        # What is asked, without its colours: Chinese to English.
        self.said = [(COLOR.sub("", zh), COLOR.sub("", en)) for en, zh in texts["say"].items()]
        self.shops = self._shops()
        self.ways_in = self._warps(tables)

    def _shops(self) -> dict[tuple[str, int, int], dict[int, int]]:
        """Where a dealer stands, to what is sold there and its price (-1: the usual one)."""
        wares: dict[str, dict[int, int]] = {}
        places: list[tuple[tuple[str, int, int], str]] = []
        for file in (self.rathena / "npc").rglob("*.txt"):
            if "pre-re" in file.parts:
                # The same dealer stands in both, with other goods.
                continue
            for line in file.read_text(encoding="utf-8", errors="replace").splitlines():
                cells = line.split("\t")
                if len(cells) < 4 or line.startswith("//"):
                    continue
                name = cells[2].strip()
                if cells[1] == "shop":
                    pairs = (ware.split(":") for ware in cells[3].split(",")[1:] if ":" in ware)
                    wares[name] = {self.number(item.strip()): int(price) for item, price, *_ in pairs}
                elif cells[1].startswith("duplicate("):
                    name = cells[1][len("duplicate(") : -1]
                else:
                    continue
                at = cells[0].split(",")
                if len(at) >= 3 and at[1].strip().isdecimal() and at[2].strip().isdecimal():
                    places.append(((at[0], int(at[1]), int(at[2])), name))
        return {place: wares[name] for place, name in places if name in wares}

    def walkable_from(self, place: str, start: tuple[int, int]) -> set[tuple[int, int]]:
        """All cells that can be walked to from ``start`` itself, slanting steps too."""
        width, height, packed = self.tables.ground.packed[place]
        cells, seen, new = zlib.decompress(packed), {start}, [start]
        while new:
            x, y = new.pop()
            for to in ((x + a, y + b) for a in (-1, 0, 1) for b in (-1, 0, 1)):
                inside = 0 <= to[0] < width and 0 <= to[1] < height
                if inside and to not in seen and cells[to[1] * width + to[0]] in WALKABLE:
                    seen.add(to)
                    new.append(to)
        return seen

    def off(self, place: str, at: tuple[int, int]) -> list[int]:
        """Where to step off to from somebody one walks into, when nothing happens. Nothing: a little to the south, as
        everybody does; the program knows no walls."""
        width, height, packed = self.tables.ground.packed[place]
        cells = zlib.decompress(packed)

        def is_floor(x: int, y: int) -> bool:
            return 0 <= x < width and 0 <= y < height and cells[y * width + x] in WALKABLE

        seen, todo = {at}, [at]
        if is_floor(at[0], at[1] - STEP_OFF):
            return []
        for x, y in todo:
            if max(abs(x - at[0]), abs(y - at[1])) == STEP_OFF:
                return [x, y]
            for to in ((x + a, y + b) for a in (-1, 0, 1) for b in (-1, 0, 1)):
                if to not in seen and is_floor(*to):
                    seen.add(to)
                    todo.append(to)
        return []

    def is_floor(self, place: str, x: int, y: int) -> bool:
        """True as well where we have no floor plan, as inside of an instance."""
        width, _, packed = self.tables.ground.packed.get(place, (0, 0, b""))
        return not width or zlib.decompress(packed)[y * width + x] in WALKABLE

    def stand(self, place: str, x: int, y: int) -> list[Any]:
        """For somebody behind a counter the nearest cell to stand on, else nothing."""
        width, height, packed = self.tables.ground.packed[place]
        cells = zlib.decompress(packed)
        for far in range(MOST_BEHIND + 1):
            ring = [(x + a, y + b) for a in range(-far, far + 1) for b in range(-far, far + 1)]
            free = [(a, b) for a, b in ring if 0 <= a < width and 0 <= b < height and cells[b * width + a] in WALKABLE]
            if free:
                a, b = min(free, key=lambda at: ((at[0] - x) ** 2 + (at[1] - y) ** 2, at))
                return [] if far <= BESIDE else [place, x, y, a, b]
        return []

    @cached_property
    def timed(self) -> set[int]:
        """The quests with a time of their own."""
        return {row["Id"] for row in body(self.rathena / "db/re/quest_db.yml") if row.get("TimeLimit")}

    @cached_property
    def last_levels(self) -> dict[str, int]:
        """The highest job level of each job, by its name in small letters."""
        found: dict[str, int] = {}
        for row in body(self.rathena / "db/re/job_exp.yml"):
            if level := row.get("MaxJobLevel"):
                found |= {name.lower(): level for name, on in row["Jobs"].items() if on}
        return found

    @cached_property
    def kills(self) -> dict[int, set[tuple[int, int]]]:
        """Quest to the monsters it counts, and how many of each. 0: any that lives on its map."""
        mobs = {row["AegisName"]: mob for mob, row in self.tables.world.mobs.items()}
        found = {
            quest: {(mobs.get(t.get("Mob"), 0), t.get("Count", 1)) for t in rows if "Mob" not in t or t["Mob"] in mobs}
            for quest, rows in self.quests.items()
        }
        return {quest: rows for quest, rows in found.items() if rows}

    def is_fled(self, mob: int, many: int) -> bool:
        """A boss, but no crowd without a reward for them. Seen live in the Flaming Basin: sixty Incarnations of Morocc,
        with half the HP of what is hunted beside them, cost a fly wing every second and nothing was found."""
        row = self.tables.world.mobs[mob]
        return is_boss(row) and ("MvpExp" in row or many < CROWD)

    @cached_property
    def champions(self) -> dict[str, set[int]]:
        """Map to the stronger kin of its monsters, with ten times their HP and rarely more than one of a kind."""
        found: dict[str, set[int]] = {}
        text = (self.rathena / "npc/re/mobs/championmobs.txt").read_text(encoding="utf-8", errors="replace")
        for place, mob in re.findall(r"^(\w+),\d+,\d+[^\t]*\tmonster\t[^\t]*\t(\d+),", text, flags=re.MULTILINE):
            found.setdefault(place, set()).add(int(mob))
        return found

    @cached_property
    def called(self) -> dict[int, set[int]]:
        """Monster to those that it lets out when it dies."""
        found: dict[int, set[int]] = {}
        text = (self.rathena / "db/re/mob_skill_db.txt").read_text(encoding="utf-8", errors="replace")
        for mob, more in re.findall(r"^(\d+),[^,]*@NPC_DEATHSUMMON,(.*)", text, flags=re.MULTILINE):
            found.setdefault(int(mob), set()).update(int(who) for who in more.split(",")[10:15] if who.strip().isdigit())
        return found

    @cached_property
    def skills(self) -> set[int]:
        return {row["Id"] for row in body(self.rathena / "db/re/skill_db.yml")}

    @cached_property
    def menus(self) -> dict[tuple, dict[int, int]]:
        """The same for a dealer with a menu, by place and entry: as presets/towns.json has it."""
        files = map_npcs.npc_files(str(self.rathena), str(IMPORT))
        return {at: sold for at, sold in towns.collect(files, self.prices)[0].items() if len(at) == 4}

    @cached_property
    def market(self) -> dict[tuple[str, int, int, int], dict[int, int]]:
        """The dealers of the Eden market: place and entry of the menu, to what is sold there every day but on their day
        off. Those that open only at the weekend are none of ours."""
        script = (self.rathena / MARKET["script"]).read_text(encoding="utf-8", errors="replace")
        wares = {
            name: {int(item): int(price) for item, price in re.findall(r"[,:]?(\d+):(\d+):\d+", sold)}
            for name, sold in re.findall(r"^-\tmarketshop\t(\w+)\tFAKE_NPC,(.*)$", script, flags=re.MULTILINE)
        }
        found = {}
        for talk in re.split(r"^(?=paramk,)", script, flags=re.MULTILINE):
            place, x, y = [*talk.split("\t")[0].split(","), "", "", ""][:3]
            if "if ($event_paramk > 0)" not in talk:
                continue
            for entry, name in enumerate(re.findall(r'callshop "(\w+)"', talk), start=1):
                if name in wares:
                    found[place, int(x), int(y), entry] = wares[name]
        return found

    @cached_property
    def market_way(self) -> list[dict[str, Any]]:
        """The steps into it: who has no mark of the Eden Group is given one, then the door, then whoever takes us on."""
        before = yaml.safe_load((ROOT / "ro_agent/exp_quests/eden.yaml").read_text(encoding="utf-8"))["before"]
        rows = [*({key: value for key, value in row.items() if key != "door"} for row in before), MARKET["step"]]
        job = Job(self, {"script": [MARKET["script"], MARKET["eden"]]})
        # Of the joining any word will do, so nobody has to ask for it.
        job.inputs = lambda _who, step: [[row["value"], "", ""] for row in step.get("inputs") or ()]  # type: ignore[method-assign]
        steps = [job.step(number, row) for number, row in enumerate(rows)]
        if job.wrong:
            raise SystemExit(f"the way into the market: {job.wrong}")
        return steps

    def number(self, item: str) -> int:
        return int(item) if item.isdecimal() else self.item_ids.get(item, 0)

    def asked(self, zh: str) -> str:
        """The server's own words for a part of a question; empty when they are not clear."""
        found = {en for shown, en in self.said if zh in shown}
        return found.pop() if len(found) == 1 else ""

    def _warps(self, tables: Path) -> dict[Room, set[Room]]:
        """Each room to those with a way into it: a map is not one room, and the workshop between four towns joins none
        of them (world_info.tsv, links of type 200, which are walked; the last two fields are the rooms). NPCs that
        carry one on when walked into are not among them."""
        found: dict[Room, set[Room]] = {}
        self.doors: dict[str, dict[str, list[tuple[int, int]]]] = {}
        for line in (tables / "world_info.tsv").read_text(encoding="utf-8").splitlines():
            c = line.split("\t")
            if c[0] == "link" and c[3] == "200":
                found.setdefault((c[9], c[13]), set()).add((c[1], c[12]))
                for name, x, y, room in ((c[1], *c[7:9], c[12]), (c[9], *c[10:12], c[13])):
                    self.doors.setdefault(name, {}).setdefault(room, []).append((int(x), int(y)))
        return found

    def room_around(self, place: str, cell: tuple[int, int]) -> set[tuple[int, int]]:
        """All cells of the room that ``cell`` is in, or is nearest to: somebody may stand behind a counter."""
        width, height, packed = self.tables.ground.packed[place]
        cells = zlib.decompress(packed)
        x, y = cell
        around = [
            (a, b) for a in range(x - 4, x + 5) for b in range(y - 4, y + 5) if 0 <= a < width and 0 <= b < height
        ]
        floor = [(a, b) for a, b in around if cells[b * width + a] in WALKABLE]
        if not floor:
            return set()
        todo = deque([min(floor, key=lambda at: ((at[0] - x) ** 2 + (at[1] - y) ** 2, at))])
        found = set(todo)
        while todo:
            a, b = todo.popleft()
            for to in ((a - 1, b), (a + 1, b), (a, b - 1), (a, b + 1)):
                inside = 0 <= to[0] < width and 0 <= to[1] < height
                if inside and to not in found and cells[to[1] * width + to[0]] in WALKABLE:
                    found.add(to)
                    todo.append(to)
        return found

    def rooms(self, place: str, cell: tuple[int, int]) -> set[str]:
        """Those of the map that ``cell`` can be walked to from without a warp. Empty: not known."""
        doors = self.doors.get(place, {})
        if len(doors) < 2:
            return set(doors)
        floor = self.room_around(place, cell)
        beside = [(a, b) for a in (-2, -1, 0, 1, 2) for b in (-2, -1, 0, 1, 2)]
        return {room for room, at in doors.items() if any((x + a, y + b) in floor for x, y in at for a, b in beside)}

    def near(self, place: str, cell: tuple[int, int] | None = None, warps: int = NEAR_WARPS) -> list[str]:
        """The nearest first."""
        if place == EDEN:
            return [place, *self.officers]
        return list(dict.fromkeys([place, *(name for name, _ in self._hops(place, cell, warps))]))

    @cached_property
    def officers(self) -> list[str]:
        """The towns where an Eden Teleport Officer stands."""
        text = (self.rathena / "npc/re/quests/eden/eden_common.txt").read_text(encoding="utf-8", errors="replace")
        towns = re.findall(r"^(\w+),\d+,\d+,\d+\tduplicate\(eto\)", text, re.MULTILINE)
        return [town for town in dict.fromkeys(towns) if town != NO_DOOR]

    def boxes(self, place: str, cell: tuple[int, int]) -> list[list[int]]:
        """The rooms of this very map that lead to ``cell``, when others belong to another town: the workshop of the
        shadow chasers is four houses in four towns."""
        doors, hops = self.doors.get(place, {}), self._hops(place, cell)
        ours = [room for room in doors if (place, room) in hops]
        landing = self.tables.ground.landing
        towns = {
            room: {before[0] for before in self.ways_in.get((place, room), ()) if before[0] in landing}
            for room in doors
        }
        home = set().union(*(towns[room] for room in ours))
        if not home or not any(towns[room] - home for room in doors if room not in ours):
            return []
        found = [self.room_around(place, cell), *(self.room_around(place, doors[room][0]) for room in ours)]
        boxes = [
            [min(x for x, _ in f), min(y for _, y in f), max(x for x, _ in f), max(y for _, y in f)] for f in found
        ]
        return sorted(box for at, box in enumerate(boxes) if box not in boxes[:at])

    def _hops(self, place: str, cell: tuple[int, int] | None, warps: int = NEAR_WARPS) -> dict[Room, int]:
        begin = set() if cell is None else self.rooms(place, cell)
        hops = {room: 0 for room in sorted(self.ways_in) if room[0] == place and (not begin or room[1] in begin)}
        todo = deque(hops)
        while todo:
            here = todo.popleft()
            for before in sorted(self.ways_in.get(here, ())):
                if hops[here] < warps and before not in hops:
                    hops[before] = hops[here] + 1
                    todo.append(before)
        return hops

    def drops(self, mob: int, item: int, quests: Sequence[int] = ()) -> bool:
        """``quests``: those in the log then. What falls for one of them only goes straight into the bag."""
        row = self.tables.world.mobs.get(mob) or {}
        # Without a monster it falls from all of them.
        for_us = {
            name
            for quest in quests
            for who, name in self.quest_drops.get(quest, ())
            if who in (None, row.get("AegisName"))
        }
        return any(
            self.item_ids.get(name) == item for name in (*for_us, *(drop["Item"] for drop in row.get("Drops") or []))
        )

    def gives(self, ring: int, mob: int, item: int) -> bool:
        name = next((name for name, number in self.item_ids.items() if number == item), "?")
        script = str(self.items.get(ring, {}).get("Script"))
        return bool(re.search(rf"bAddMonsterIdDropItem,\s*({item}|{name}),\s*{mob},", script))

    def weaker(self, weapon: int) -> list[int]:
        """Weapons of the same kind that hit less hard, and have nothing else to be said for them."""
        kind, attack, _ = self.weapons[weapon]
        rows = self.weapons.items()
        return sorted(item for item, (same, less, plain) in rows if plain and same == kind and less < attack)

    def item(self, number: int) -> str:
        return self.tables.names.get(("item", str(number))) or f"#{number}"

    def map(self, name: str) -> str:
        return self.tables.names.get(("map", name)) or name


class Job:
    """One file."""

    def __init__(self, sources: Sources, data: dict[str, Any]) -> None:
        self.src, self.data, self.wrong = sources, data, []  # type: Sources, dict[str, Any], list[str]
        # Places that the file names for a material, and why nobody is sent there.
        self.left_out: list[str] = []
        # Renewal moves people about in a file of its own, with duplicate() of those in the old one.
        files = [*data["script"]] if isinstance(data["script"], list) else [data["script"]]
        files += data.get("more_scripts", ())
        # ro_server/...: an NPC of our own server, where rAthena has none.
        roots = [ROOT if f.startswith("ro_server/") else sources.rathena for f in files]
        self.script = "\n".join((r / f).read_text(encoding="utf-8", errors="replace") for r, f in zip(roots, files))
        # The sign for a degree is written in Korean letters (A1 C6) in quests_18.txt; the tables have it as we do.
        self.spoken = COLOR.sub("", self.script.replace("\ufffd\ufffd", "°")).replace('\\"', '"')
        self.keys: set[str] = set()
        # What is said on one page, without its colours.
        self.lines = _pages(self.spoken)

    def bad(self, text: str) -> None:
        self.wrong.append(text)

    @property
    def in_the_log(self) -> Sequence[int]:
        """The quests that we may have while we hunt for something."""
        return self.data["quest_ids"]

    def build(self) -> dict[str, Any]:
        d, jobs = self.data, self.src.tables.jobs
        # Several: a third job takes the plain second job and the reborn one.
        before = [name.lower() for name in ([d["from"]] if isinstance(d["from"], str) else d["from"])]
        level = int((d.get("pre") or {}).get("job_level") or 0)
        for quest in d["quest_ids"]:
            if quest not in self.src.quests:
                self.bad(f"no quest {quest}")
        steps = [built for number, step in enumerate(d["steps"]) if (built := self.step(number, step))]
        # What is brought along is kept by the step that asks for it, the rest by the whole quest.
        brought = {item["item"] for step in steps for item in step.get("items", ())}
        # And what has to be used up is no loss.
        brought |= {item for step in steps for item in step.get("use", ())}
        kept = {int(item) for step in steps for item in step["when"].get("has", {})} - brought
        sex = (d.get("pre") or {}).get("sex")
        return {
            "job": d["job"],
            "name": d["name"],
            **({"sex": sex} if sex in ("male", "female") else {}),
            "ids": self.src.tables.ids_of([n.lower() for n in (d["job"], *d.get("also", ()))], self.wrong),
            "from": self.src.tables.ids_of(before, self.wrong),
            "from_id": jobs.get(before[0]),
            "zeny": int((d.get("pre") or {}).get("zeny") or 0),
            **({"fare_home": fare} if (fare := int((d.get("pre") or {}).get("fare_home") or 0)) else {}),
            **{name: pre[name] for name in ("slow", "not_reborn") if (pre := d.get("pre") or {}).get(name)},
            "awaits": self.awaits(steps),
            "base_level": int((d.get("pre") or {}).get("base_level") or 0),
            **({"job_level": level} if level else {}),
            **({"last_levels": last} if (last := self.last_levels(before)) else {}),
            "quests": d["quest_ids"],
            "keep": sorted({*kept, *d.get("never_sell", ())}),
            "weapon": self.weapon(),
            "steps": steps,
            **({"leave": self.leave()} if d.get("leave") else {}),
            **({"gifts": gifts} if (gifts := self.gifts()) else {}),
        }

    def is_third(self) -> bool:
        return int((self.data.get("pre") or {}).get("base_level") or 0) >= THIRD_JOB_LEVEL

    def gifts(self) -> list[list[int]]:
        """What the guild of a third job gives to wear: item, level, places. Its numbers do not say what it is good
        for (all stats +6 at Job 1), so the agent has to be told to put it on."""
        given = [row.get("item") for row in self.data.get("reward") or ()] if self.is_third() else []
        return [[item, *self.src.armor[item]] for item in given if item in self.src.armor]

    def last_levels(self, before: list[str]) -> dict[str, int]:
        """Whoever goes on from a second job keeps its skills, but earns no more points for them: so it is left at its
        last level, 50 for the plain one and 70 for the reborn one."""
        if not self.is_third():
            return {}
        jobs, last = self.src.tables.jobs, self.src.last_levels
        return {str(jobs[name]): last[name] for name in before if name in jobs and name in last}

    def leave(self) -> dict[str, Any]:
        (place, x, y), towns = LEAVE[self.data["leave"]]
        self.stands("leave", {"map": place, "x": x, "y": y})
        if wrong := [en for en in towns.values() if en not in self.spoken or en not in self.src.menu]:
            self.bad(f"leave: no entries {wrong}")
        return {"npc": [place, x, y], "towns": [[to, self.src.menu.get(en, en), en] for to, en in towns.items()]}

    def awaits(self, steps: list[dict[str, Any]]) -> list[dict[str, Any]]:
        """What the player has to bring, for no monster drops it and no shop has it."""
        rows = [{"item": i["item"], "count": i["count"]} for i in (self.data.get("pre") or {}).get("awaits") or ()]
        found = {item["item"] for step in steps for item in step.get("items", ()) if "text" in item}
        for row in rows:
            row["name"] = self.src.item(row["item"])
            if row["item"] not in found:
                self.bad(f"awaits {row['item']}, but no step gathers it by hand")
        return rows

    def by_hand(self) -> dict[str, Any]:
        """What to tell a player who has to do it: whom to see first, where, and what to bring."""
        d, first = self.data, self.data["steps"][0]
        way = d.get("via") or first
        npc = way["npc"]
        self.stands("first", npc)
        if not d.get("player"):
            self.bad("no line for the player")
        return {
            "name": d["name"],
            "npc": npc["name"],
            "place": f"{npc['map']} {npc['x']} {npc['y']}",
            # The map names of towns begin with the country and "capital".
            "town": self.src.map(way["nearest_town"]).split()[-1].split("首都")[-1],
            "bring": str(d.get("player") or "").strip(),
        }

    def weapon(self) -> dict[str, Any] | None:
        """The one that whoever changes at Job 50 is given."""
        for given in self.data.get("reward") or ():
            if given.get("if") == "Job 50" and given.get("item") in self.src.weapons:
                return {"item": given["item"], "weaker": self.src.weaker(given["item"])}
        return None

    def step(self, number: int, step: dict[str, Any]) -> dict[str, Any]:
        who = f"step {number}"
        if step["do"] == "instance":
            step = instance(step)
        out: dict[str, Any] = {"when": self.when(step["when"]), "do": step["do"]}
        if step.get("order"):
            out["order"] = step["order"]
        if then := (step.get("next") or {}).get("order"):
            out["then"] = then
        if told := self.told(who, step):
            out["told"] = told
        if step.get("retry"):
            out["tries"] = step["retry"] if isinstance(step["retry"], int) else 5
        if step.get("wait_s"):
            out["wait_ms"] = step["wait_s"] * 1000
        if step.get("hint"):
            out["text"] = step["hint"]
        if step.get("signs"):
            out["signs"] = self.signs(who, step["npc"]["map"], step["signs"])
        for name in ("pages", "gear_up"):
            if step.get(name):
                out[name] = step[name]
        for flag in ("in_turn", "nearest", "fight_back", "on_foot", "strips", "stock_up", "passed", "hurry", "party"):
            if step.get(flag):
                out[flag] = True
        for name in ("wear", "take_off"):
            if step.get(name):
                out[name] = step[name]
                for item in step[name]:
                    if item not in self.src.prices:
                        self.bad(f"{who}: no item {item} to {name}")
        if level := step.get("weapon_level"):
            out["weapon_level"] = level
            if step["do"] != "talk" or f"getequipweaponlv(EQI_HAND_R) == {level}" not in self.script:
                self.bad(f"{who}: the script does not look for a weapon of level {level}")
        if step.get("well_pct"):
            out["well_pct"] = step["well_pct"]
        if step.get("silent"):
            # Longer than its bar takes (rathena progressbar), or than he speaks over his head (npctalk).
            out["silent_ms"] = step["silent"] * 1000
            if step["do"] != "talk" or not re.search(r"\b(progressbar(?:_npc)?|npctalk)\b", self.script):
                self.bad(f"{who}: silent is for talks with what only has a bar, or only speaks over its head")
        if step.get("away_s"):
            out["away_ms"] = step["away_s"] * 1000
        if step.get("page_s"):
            out["page_ms"] = step["page_s"] * 1000
        if step.get("resumes_s"):
            out["resumes_ms"] = step["resumes_s"] * 1000
        if step["do"] == "wait" and out["when"].get("timer") != "running" and "map" not in (step.get("next") or {}):
            self.bad(f"{who}: nothing to wait for")
        if step.get("back"):
            out["back"] = step["back"]
        if step.get("light"):
            out["light"] = True
        if bare := step.get("bare"):
            out["bare"] = bare is True or self.bare(who, bare)
        out |= {name: True for name in ("unburdened", "penniless") if step.get(name)}
        if step.get("cost"):
            out["cost"] = int(step["cost"])
        if stand := step.get("stand"):
            if not self.src.room_around(step["npc"]["map"], (stand[0], stand[1])):
                self.bad(f"{who}: nobody can stand at {stand}")
            out["stand"] = stand
        if arms := step.get("arms"):
            out["arms"] = arms
            for item in arms:
                if item not in self.src.prices:
                    self.bad(f"{who}: no arrows {item}")
        npc = step.get("npc")
        if room := step.get("needs_room"):
            # The game counts tenths of what a player reads.
            out["room"] = [room.get("slots", 0), 10 * room.get("weight", 0)]
        if step["do"] == "cast":
            out |= self.cast(who, step)
        if npc and npc.get("map"):
            if "comes_out" in npc:
                out["comes_out"] = npc["comes_out"]
                self.stands(who, npc | dict(zip("xy", npc["comes_out"], strict=True)))
            if "roams" in npc:
                out["roams"] = self.roams(who, npc)
            out |= self.npc(who, npc, step.get("nearest_town")) | ({"back": step["back"]} if step.get("back") else {})
            for other in step.get("also") or []:
                out["npcs"] += self.npc(who, other, None)["npcs"]
            # ``reach``: spoken to from where one is set down, whatever the floor says.
            self.stands_on(who, step)
            if not npc.get("touch") and "stand" not in step and "reach" not in step:
                stands = [row for one in out["npcs"] if (row := self.src.stand(*one))]
                out |= {"stands": stands} if stands else {}
                if step["do"] == "talk":
                    self.beside_portals(who, out["npcs"])
        if step.get("stops"):
            # Seen live: the free warper was not asked, for the town stood beside the stops, where nobody reads it.
            # (Of a ``do: instance`` they have been handed on already.)
            if (own := sorted({"npc", "also", "nearest_town", "stand"} & {*step})) and not step.get("party"):
                self.bad(f"{who}: {own} belongs to each of the stops")
            out["stops"] = [self.stop(f"{who}, stop {n}", stop) for n, stop in enumerate(step["stops"])]
            if "then" in out:
                # With the last of them the round is done, where neither the log nor the bag shows it.
                out["stops"][-1]["then"] = out["then"]
        out["answers"] = self.answers(who, step)
        if step["do"] == "gather":
            out |= self.gather(who, step)
        if step["do"] == "smash":
            out |= self.smash(who, step)
        if inputs := self.inputs(who, step):
            out["inputs"] = inputs
        if step["do"] == "warp" and "npcs" in out and not step.get("by_hand"):
            out["reach"] = step.get("reach", 1)
        elif step["do"] == "talk" and "reach" in step:
            out["reach"] = step["reach"]
        elif step["do"] == "use" and not step.get("by_hand"):
            out["use"] = [entry["item"] for entry in step["use"]]
            if missing := [item for item in out["use"] if str(item) not in out["when"].get("has", {})]:
                self.bad(f"{who}: to use up {missing}, but ``when`` does not ask whether we have it")
        elif step["do"] in ("trial", "warp") or step.get("by_hand"):
            build = TRIALS.get((step.get("trial_data") or {}).get("kind", ""))
            if build is not None:
                out |= build(self, step)
            else:
                out |= {"do": "by_hand", "text": step.get("by_hand") or "這一關還不會自己過，請自己過，過了再繼續"}
        return out

    def stands_on(self, who: str, step: dict[str, Any]) -> None:
        """Whoever speaks up when he is walked into can be in the wall himself, with floor round him."""
        npc = step["npc"]
        if npc.get("touch") and "stand" not in step and not self.src.is_floor(npc["map"], npc["x"], npc["y"]):
            self.bad(f"{who}: the cell of {npc['map']} {npc['x']}, {npc['y']} is no floor: write ``stand``")

    def bare(self, who: str, told: dict[str, Any]) -> dict[str, Any]:
        """``{hands: true, weight: 390, kafra: {map: job3_rune01, x: 92, y: 62}, keep: [11624]}``"""
        out: dict[str, Any] = {"hands": bool(told.get("hands")), "weight": 10 * told.get("weight", 0)}
        if keep := told.get("keep"):
            out["keep"] = keep
        if "bottles" in told:
            out["bottles"] = told["bottles"]
        if at := told.get("kafra"):
            self.stands(who, at | {"elsewhere": True})
            out["kafra"] = [at["map"], at["x"], at["y"]]
        return out

    def cast(self, who: str, step: dict[str, Any]) -> dict[str, Any]:
        """A skill of our own on one cell: ``{skill: 31, at: {map: umbala, x: 136, y: 197}, water: true}``."""
        at, ground = step["at"], self.src.tables.ground
        width, _, packed = ground.packed[at["map"]]
        kind = zlib.decompress(packed)[at["y"] * width + at["x"]]
        if kind != CELL_WATER if step.get("water") else kind not in WALKABLE:
            self.bad(f"{who}: {at} is not such a cell")
        if step["skill"] not in self.src.skills:
            self.bad(f"{who}: no skill {step['skill']}")
        return self.npc(who, at | {"elsewhere": True}, step.get("nearest_town")) | {"skill": step["skill"]}

    def stop(self, who: str, stop: dict[str, Any]) -> dict[str, Any]:
        """One of several people to see one after the other."""
        out = self.npc(who, stop["npc"], stop.get("nearest_town")) | {"answers": self.answers(who, stop)}
        for other in stop.get("also") or []:
            out["npcs"] += self.npc(who, other, None)["npcs"]
        if "pages" in stop:
            out["pages"] = stop["pages"]
        if stand := stop.get("stand"):
            if not self.src.room_around(stop["npc"]["map"], (stand[0], stand[1])):
                self.bad(f"{who}: nobody can stand at {stand}")
            out["stand"] = stand
        return out | ({"inputs": inputs} if (inputs := self.inputs(who, stop)) else {})

    def when(self, when: dict[str, Any]) -> dict[str, Any]:
        out: dict[str, Any] = {}
        if when.get("no_quest"):
            out["no_quest"] = True
        if quests := [*([when["quest"]] if "quest" in when else []), *when.get("quest_any", ())]:
            out["quests"] = quests
        for name in ("has", "has_any", "lacks", "refined"):
            if name in when:
                out[name] = {str(item): count for item, count in when[name].items()}
        if "order" in when:
            out["orders"] = when["order"] if isinstance(when["order"], list) else [when["order"]]
        for name in ("map", "not_map", "zeny", "guess", "status", "not_status", "sold_out"):
            if name in when:
                out[name] = when[name]
        areas = [*([when["area"]] if "area" in when else []), *when.get("areas", ())]
        if region := when.get("region"):
            out["map"] = region["map"]
            areas.append([region["x"][0], region["y"][0], region["x"][1], region["y"][1]])
        if areas:
            out["areas"] = areas
        if timer := when.get("timer"):
            out["timer"] = timer
            if timer not in ("running", "over") or not any(quest in self.src.timed for quest in out.get("quests", ())):
                self.bad(f"timer {timer!r}, but none of {out.get('quests')} has a time")
        if when.get("hunted"):
            out["hunted"] = True
            if not any(quest in self.src.kills for quest in out.get("quests", ())):
                self.bad(f"hunted, but none of {out.get('quests')} counts kills")
        if heard := when.get("heard"):
            out["heard"] = [heard["zh"], heard["en"]]
            if not any(heard["zh"] in zh and heard["en"] in en and en in self.lines for zh, en in self.src.said):
                self.bad(f"nobody in the script says {heard['zh']!r}, {heard['en']!r}")
        return out

    def roams(self, who: str, npc: dict[str, Any]) -> list[int]:
        """``roams: 11``: he walks about, so many cells from his place at most. He is known by his looks."""
        at = rf"^{re.escape(npc['map'])},{npc['x']},{npc['y']},\d+\tscript[^\t]*\t[^\t]*\t(\w+)"
        found = re.search(at, self.script, flags=re.MULTILINE)
        if found is None or not found[1].isdigit():
            self.bad(f"{who}: roams: no NPC with the number of a sprite at {npc['map']} {npc['x']} {npc['y']}")
            return [0, npc["roams"]]
        return [int(found[1]), npc["roams"]]

    def stands(self, who: str, npc: dict[str, Any]) -> None:
        place, x, y = npc["map"], npc["x"], npc["y"]
        lines = re.findall(rf"^{re.escape(place)},(\d+),(\d+),\d+\t", self.script, flags=re.MULTILINE)
        if not npc.get("elsewhere") and not any(max(abs(int(a) - x), abs(int(b) - y)) <= SLACK for a, b in lines):
            self.bad(f"{who}: the script has no NPC at {place} {x} {y}")

    def npc(self, who: str, npc: dict[str, Any], town: str | None) -> dict[str, Any]:
        place, x, y = npc["map"], npc["x"], npc["y"]
        self.stands(who, npc)
        ground = self.src.tables.ground
        doors = npc.get("warps", NEAR_WARPS)
        boxes, near = self.src.boxes(place, (x, y)), self.src.near(place, (x, y), doors)
        if not boxes or (town and town not in near):
            # One house, though perhaps with many stairs.
            boxes, near = [], self.src.near(place, None, doors)
        if only := npc.get("on_foot_from"):
            # The other ways there are shut before some quest is done, and the client does not know that.
            if unknown := set(only) - {*near}:
                self.bad(f"{who}: on_foot_from: no way of {doors} warps from {sorted(unknown)} to {place}")
            near = [name for name in near if name in only]
        if town and town not in ground.landing:
            town = next((name for name in near if name in ground.landing), None)
        if town and town not in near and town not in maps_before(place):
            self.bad(f"{who}: {place} is more than {doors} warps from {town}")
        found = {"npcs": [[place, x, y]], "town": town or "", "near": near, "touch": bool(npc.get("touch"))}
        if npc.get("touch") and (off := self.src.off(place, (x, y))):
            found["back"] = off
        if town == place:
            # From there the warper is the safer way for whoever has a wing.
            hops: dict[str, int] = {}
            for (name, _), warps in self.src._hops(place, (x, y) if boxes else None).items():
                hops[name] = min(warps, hops.get(name, warps))
            if far := sorted(name for name, warps in hops.items() if warps > 1 and "_fild" in name):
                found["far"] = far
        if npc.get("far"):
            # Even from the other end of his own map it is safer by way of ``town``, for whoever has a wing.
            found["far"] = [place]
        return found | ({"rooms_near": boxes} if boxes else {})

    def beside_portals(self, who: str, people: list[list[Any]]) -> None:
        """Whoever walks up to them is carried off. Seen live: into a portal in Verus and back, for ever, with nothing in
        the log but that he was on his way."""
        for place, x, y in people:
            for at_x, at_y, half_x, half_y in self.src.tables.ground.warps.get(place, ()):
                if abs(x - at_x) <= half_x + 1 and abs(y - at_y) <= half_y + 1:
                    self.bad(f"{who}: {place} {x} {y} is beside the portal {at_x} {at_y}: say where to ``stand``")

    def signs(self, who: str, place: str, signs: list[list[int]]) -> list[list[int]]:
        """The room of each: all that can be walked to from its sign. And where to step off the sign (it reaches one
        cell around), since some speak up only once more after that."""
        width, _, packed = self.src.tables.ground.packed[place]
        cells, rows = zlib.decompress(packed), []
        for x, y in signs:
            seen, todo = {(x, y)}, [(x, y)]
            while todo:
                at = todo.pop()
                for cell in ((at[0] + dx, at[1] + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)):
                    if cell not in seen and cells[cell[1] * width + cell[0]] in WALKABLE:
                        seen.add(cell)
                        todo.append(cell)
            xs, ys = [cell[0] for cell in seen], [cell[1] for cell in seen]
            off = min(
                (c for c in seen if max(abs(c[0] - x), abs(c[1] - y)) >= 2),
                key=lambda c: ((c[0] - x) ** 2 + (c[1] - y) ** 2, c),
                default=(x, y),
            )
            if off == (x, y):
                self.bad(f"{who}: nowhere to step off the sign {x} {y}")
            rows.append([min(xs), min(ys), max(xs), max(ys), x, y, *off])
        for n, a in enumerate(rows):
            for b in rows[:n]:
                if a[0] <= b[2] and b[0] <= a[2] and a[1] <= b[3] and b[1] <= a[3]:
                    self.bad(f"{who}: the rooms of the signs {a[4:6]} and {b[4:6]} are not apart")
        return rows

    def answers(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        rows: list[list[Any]] = []
        for answer in by_turns(step.get("answers") or []):
            zh, en = str(answer["zh"]).strip(), str(answer["en"]).strip()
            if OWN_NAME.match(en) or OWN_NAME.match(zh):
                continue
            ask, ask_en = str(answer.get("ask") or ""), str(answer.get("ask_en") or "")
            # A number may have been put before it.
            if "made" in answer:
                self.pieced(who, en, answer["made"])
            elif en not in self.spoken and en.lstrip("0123456789") not in self.spoken:
                self.bad(f"{who}: the script does not say {en!r}")
            shown = self.src.menu.get(en)
            if shown is not None and COLOR.sub("", shown).strip() != zh:
                self.bad(f"{who}: {en!r} is shown as {shown!r}, not {zh!r}")
            if ask and not ask_en and (found := self.src.asked(ask)) in self.spoken:
                ask_en = found
            if ask and not any(ask in shown for shown, _ in self.src.said):
                self.bad(f"{who}: nobody asks {ask!r}")
            if ask_en and ask_en not in self.spoken:
                self.bad(f"{who}: the script does not ask {ask_en!r}")
            row = [zh, en, ask.strip(), ask_en.strip()]
            more = [answer.get("nth") or 0, int(answer.get("skill") or 0), answer.get("times") or 0]
            while more and not more[-1]:
                more.pop()
            row += more
            if row not in rows:
                rows.append(row)
        return rows

    def pieced(self, who: str, en: str, parts: list[str | dict[str, int]]) -> None:
        """An entry that the script puts together as it runs: ``"Kill Deep Sea Creatures" + " - Done"``. ``parts``: what
        it says each time, and ``{item: 25899}`` or ``{mob: 3803}`` for a name out of the tables."""
        mobs, items, words = self.src.tables.world.mobs, self.src.items, []
        for part in parts:
            if isinstance(part, dict):
                [(kind, number)] = part.items()
                words.append(str((mobs if kind == "mob" else items).get(number, {}).get("Name")))
                continue
            words.append(str(part))
            if str(part) not in self.spoken:
                self.bad(f"{who}: the script does not say {part!r}")
        if "".join(words).strip() != en:
            self.bad(f"{who}: {''.join(words)!r} is not {en!r}")

    def inputs(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        """Numbers and words to type: ``{kind: number, value: 114, ask: 12 + 23, ask_en: 12 + 23}``.
        ``free``: whatever is typed will do. ``own_name``: what we are called. ``shown``: the number after ``ask``.
        ``guess``: three digits that are narrowed down by what is said to each try (ro_agent behavior/job_quest/cipher.py).
        ``in_turn``: several, one after the other with no word between them (``quests_lighthalzen.txt:920``)."""
        rows: list[list[Any]] = []
        for entry in step.get("inputs") or []:
            if entry.get("own_name"):
                rows.append(["<name>", "", ""])
                continue
            if entry.get("guess"):
                rows.append(["<guess>", "", ""])
                continue
            if entry.get("shown"):
                entry = entry | {"value": 0}
                if not entry.get("ask") or not entry.get("ask_en"):
                    self.bad(f"{who}: after which words the number is shown, in both languages")
            if "value" not in entry and not entry.get("in_turn"):
                self.bad(f"{who}: nothing to type in {entry}")
                continue
            ask, ask_en = (str(entry.get(key) or "").strip() for key in ("ask", "ask_en"))
            # With a colour in it: where that colour ends shows which line of a song is meant.
            if ask_en and ask_en not in (self.script if COLOR.search(ask_en) else self.spoken):
                self.bad(f"{who}: the script does not ask {ask_en!r}")
            if in_turn := entry.get("in_turn"):
                if ",".join(map(str, in_turn)) not in self.script:
                    self.bad(f"{who}: the script does not wait for {in_turn}")
                rows += [[value, ask, ask_en, False, n] for n, value in enumerate(in_turn, 1)]
                continue
            if isinstance(entry["value"], str) and not entry.get("free") and f'"{entry["value"]}"' not in self.script:
                self.bad(f"{who}: the script does not wait for {entry['value']!r}")
            rows.append([entry["value"], ask, ask_en, *([True] if entry.get("shown") else [])])
        return rows

    def told(self, who: str, step: dict[str, Any]) -> list[list[Any]]:
        """Words that show which step is next: ``{zh: 你見過杜芙了, en: "So you've met Duffle?", order: 4}``."""
        rows = []
        for entry in step.get("told") or []:
            zh, en = str(entry["zh"]).strip(), str(entry["en"]).strip()
            if en not in self.spoken:
                self.bad(f"{who}: the script does not say {en!r}")
            if not any(zh in shown and en in said for shown, said in self.src.said):
                self.bad(f"{who}: {en!r} is not shown as {zh!r}")
            rows.append([zh, en, entry["order"]])
        return rows

    def gather(self, who: str, step: dict[str, Any]) -> dict[str, Any]:
        when = step["when"]
        key = str(when.get("quest") or when.get("quest_any", ["0"])[0])
        while key in self.keys:
            key += "b"
        self.keys.add(key)
        items = []
        for item in step["items"]:
            if "kill" in item:
                items.append(self.kill(who, item))
                continue
            if "item" not in item:
                self.bad(f"{who}: no item id in {item}")
                continue
            number = item["item"]
            row: dict[str, Any] = {"item": number, "name": self.src.item(number), "count": item["count"]}
            sources = item.get("from") or []
            row["from"] = [
                place
                for source in sources
                if (place := self.place(who, number, source, sources, step.get("wear") or ()))
            ]
            row["from"] = together(row["from"])[:MOST_PLACES]
            if shop := item.get("shop"):
                row["shop"] = self.shop(who, number, shop)
            if item.get("save_up"):
                row["save_up"] = True
                if "shop" not in row or not row["from"]:
                    self.bad(f"{who}: {row['name']} has to have a shop and monsters to choose from")
            if not row["from"] and "shop" not in row:
                if item.get("from") and not item.get("by_hand"):
                    self.bad(f"{who}: {row['name']} can be had in none of the places of the file")
                row["text"] = item.get("by_hand") or f"{row['name']}打不到也買不到，要自己準備 {row['count']} 個"
            items.append(row)
        if any(row.get("tally") for row in items) and not (step.get("next") or {}).get("order"):
            self.bad(f"{who}: nothing says what comes after the kills that we count ourselves")
        return {"key": key, "items": items} | ({"zeny": step["zeny"]} if step.get("zeny") else {})

    def smash(self, who: str, step: dict[str, Any]) -> dict[str, Any]:
        """Something to break for what is in it: ``{do: smash, smash: 3455, when: {.., lacks: {6935: 15}}, at: {map: ..,
        x: .., y: ..}}``. ``at``: from where all of them are in sight."""
        mob, at, world = step["smash"], step["at"], self.src.tables.world
        if mob not in world.spawns.get(at["map"], {}):
            self.bad(f"{who}: {mob} is not on {at['map']}")
        if not step["when"].get("lacks"):
            self.bad(f"{who}: nothing says when there are enough")
        label = self.src.tables.monster(world.mobs[mob]["AegisName"])[1]
        return self.npc(who, at | {"elsewhere": True}, step.get("nearest_town")) | {"smash": mob, "text": label}

    def kill(self, who: str, item: dict[str, Any]) -> dict[str, Any]:
        """So many of a monster, counted by a quest: ``{kill: 2076, quest: 7164, count: 1, from: [{map: tur_dun03}]}``.
        One alone on a whole map will do, for the search is made by flying. ``kill: 0``: any on the map of the quest.
        ``tally``: the script calls them, and no quest counts them: ``{kill: 1051, quest: 8246, tally: true, count: 10,
        from: [{map: spl_fild02, x: 27, y: 218}]}``. ``quest``: the one in the log meanwhile. ``x``, ``y``: all of them
        come there. ``start: [38, 195]``: on a map where the free warper does not go, the cell where one comes in.
        ``calls_by: [3765]``: those that have to fall before it comes, so they are hunted too."""
        mob, quest, count, world = item["kill"], item["quest"], item["count"], self.src.tables.world
        tally, counted = bool(item.get("tally")), self.src.kills.get(quest, set())
        if tally == bool(counted) or (counted and (mob, count) not in counted):
            self.bad(f"{who}: quest {quest} does not count {count} of {mob}")
        if not mob:
            return {"item": 0, "name": ANY, "count": count, "quest": quest, "from": self.anywhere(who, quest, item["from"])}
        places, callers = [], []
        for source in item["from"]:
            name = source["map"]
            spawn = rf"^{re.escape(name)},\d+,\d+[^\t]*\tmonster\t[^\t]*\t{mob},"
            called = rf"\bmonster \"{re.escape(name)}\",.*\b{mob}\b"
            here = world.spawns.get(name, {})
            if mob not in here and not re.search(called if tally else f"{spawn}|{called}", self.script, flags=re.MULTILINE):
                self.bad(f"{who}: {mob} does not live on {name}")
            start = tuple(source["start"]) if "start" in source else None
            if (name in self.src.tables.ground.landing) == bool(start):
                self.bad(f"{who}: the free warper does {'' if start else 'not '}go to {name}")
                continue
            if start and not re.search(rf'\bwarp "{re.escape(name)}", ?{start[0]}, ?{start[1]};', self.script):
                self.bad(f"{who}: nobody sets us down on {name} at {start}")
                continue
            places.append(self.ground(name, mob, here, start))
            for caller in source.get("calls_by", ()):
                if caller not in here:
                    self.bad(f"{who}: {caller} does not live on {name}")
                    continue
                callers.append(caller)
                places[-1]["hunt"].append(self.src.tables.monster(world.mobs[caller]["AegisName"]))
            if count >= MANY:
                spots = world.spots.get(name, {}).get(mob, [])
                places[-1]["waypoints"] = where_most_are(places[-1]["waypoints"], spots, APART)
            # Seen live: two and a half minutes and fifty potions went into one of these, with whom we looked for beside us.
            others = self.src.champions.get(name, set()) - {mob}
            places[-1]["bosses"] = sorted({*places[-1]["bosses"], *others})
            if "x" in source:
                places[-1]["waypoints"] = [[source["x"], source["y"]]]
        label = self.src.tables.monster(world.mobs[mob]["AegisName"])[1]
        row = {"item": mob, "name": label, "count": count, "quest": quest, "from": places}
        # Without its HP it is no fight of its own, for which all others are left alone.
        return row | ({} if callers else {"hp": world.mobs[mob]["Hp"]}) | ({"tally": True} if tally else {})

    def anywhere(self, who: str, quest: int, sources: list[dict[str, Any]]) -> list[dict[str, Any]]:
        """The one map on which a quest counts them all, or those that it names for it."""
        world, targets, name = self.src.tables.world, self.src.quests[quest], sources[0]["map"]
        if [source["map"] for source in sources] != [target.get("Location") for target in targets]:
            self.bad(f"{who}: quest {quest} counts on {[target.get('Location') for target in targets]}")
        if name not in self.src.tables.ground.landing:
            self.bad(f"{who}: the free warper does not go to {name}")
            return []
        named = targets[0].get("MapMobTargets") or ()
        here = {mob: spawn for mob, spawn in world.spawns.get(name, {}).items() if not is_boss(world.mobs[mob])}
        hunt = [mob for mob in here if world.mobs[mob]["AegisName"] in named or (not named and not is_plant(world.mobs[mob]))]
        if not hunt:
            self.bad(f"{who}: nothing of it lives on {name}")
            return []
        monsters = [self.src.tables.monster(world.mobs[mob]["AegisName"]) for mob in hunt]
        return [self.ground(name, hunt[0], world.spawns[name]) | {"hunt": monsters}]

    def ground(
        self, place: str, mob: int, here: dict[int, Any], start: tuple[int, int] | None = None
    ) -> dict[str, Any]:
        world = self.src.tables.world
        return {
            "map": place,
            "map_name": self.src.map(place),
            "hunt": [self.src.tables.monster(world.mobs[mob]["AegisName"])],
            "bosses": sorted(i for i in here if i != mob and self.src.is_fled(i, here[i][0])),
            "waypoints": self.src.tables.ground.points(place, start),
        }

    def shop(self, who: str, item: int, shop: dict[str, Any]) -> dict[str, Any]:
        at = shop["map"], shop["x"], shop["y"]
        if shop.get("market"):
            price = self.src.market.get((*at, shop["menu"]), {}).get(item, 0)
            if not price:
                self.bad(f"{who}: {item} is not sold every day at {at}, entry {shop['menu']}")
            row = {"at": list(at), "price": price, "town": MARKET["town"], "near": [at[0]], "menu": shop["menu"]}
            return row | {"way_in": self.src.market_way}
        wares = self.src.menus.get((*at, shop["menu"]), {}) if "menu" in shop else self.src.shops.get(at, {})
        if item not in wares:
            self.bad(f"{who}: {item} is not sold at {at}")
        price = wares.get(item, -1)
        near, landing = self.src.near(shop["map"]), self.src.tables.ground.landing
        town = shop.get("town") or next((name for name in near if name in landing), "")
        price = price if price > 0 else self.src.prices.get(item, 0)
        row = {"at": list(at), "price": price, "town": town, "near": near}
        return row | ({"menu": shop["menu"]} if "menu" in shop else {})

    def place(
        self,
        who: str,
        item: int,
        source: dict[str, Any],
        sources: Sequence[dict[str, Any]],
        step_wears: Sequence[int] = (),
    ) -> dict[str, Any] | None:
        """``sources``: all of this item, for the monsters of one map are hunted together, and count together."""
        mob, place, world = source["monster"], source["map"], self.src.tables.world
        here = world.spawns.get(place, {})
        if mob not in here:
            self.bad(f"{who}: {mob} does not live on {place}")
            return None
        if ring := source.get("wearing"):
            # It drops only for who wears this: ``{monster: 2047, map: spl_fild02, wearing: 2796}``.
            if not self.src.gives(ring, mob, item) or ring not in step_wears:
                self.bad(f"{who}: {ring} does not make {mob} drop {item}, or it is not worn")
                return None
        elif not self.src.drops(mob, item, self.in_the_log):
            self.bad(f"{who}: {mob} does not drop {item}")
            return None
        ground = self.src.tables.ground
        if place not in ground.landing:
            self.left_out.append(f"{who}: {self.src.item(item)} on {place}, where the free warper does not go")
            return None
        # Some maps are many rooms, and the warper sets one down in one of them.
        open_to_us = ground.part(place)[1]
        together_here = {other["monster"] for other in sources if other["map"] == place}
        many = sum(here[other][0] for other in together_here if other in here)
        if source.get("few"):
            if open_to_us < OPEN:
                self.bad(f"{who}: few, and only {open_to_us}% of {place} can be walked to")
                return None
        elif many * open_to_us < FEWEST * 100:
            few = f"{many} of {mob} and its like, and {open_to_us}% of the map can be walked to"
            self.left_out.append(f"{who}: {self.src.item(item)} on {place}, with only {few}")
            return None
        found = self.ground(place, mob, here) | ({"fly": True} if source.get("fly") else {})
        for other in source.get("also", ()):
            # Struck as well, for it calls ours: ``{monster: 3027, map: moro_vol, also: [3026]}``.
            if other not in here or mob not in self.src.called.get(other, ()):
                self.bad(f"{who}: {other} does not call {mob}, or does not live on {place}")
                continue
            found["hunt"].append(self.src.tables.monster(world.mobs[other]["AegisName"]))
        return found

    def floor(self, place: str, box: list[int], traps: list[list[int]]) -> dict[str, Any]:
        """The cells of ``box`` as rows of FLOOR, TRAP, WALL and PIT, the lowest y first. ``traps``: x1, y1, x2, y2."""
        width, _, packed = self.src.tables.ground.packed[place]
        cells = zlib.decompress(packed)
        rows = []
        for y in range(box[1], box[3] + 1):
            row = ""
            for x in range(box[0], box[2] + 1):
                kind = cells[y * width + x]
                if any(a <= x <= c and b <= y <= d for a, b, c, d in traps):
                    row += TRAP
                elif kind in WALKABLE:
                    row += FLOOR
                else:
                    row += PIT if kind == CELL_PIT else WALL
            rows.append(row)
        return {"at": box[:2], "rows": rows}


def _pages(script: str) -> set[str]:
    """The lines of each run of ``mes``, joined as twro_text.tsv has them."""
    pages, page = set(), []
    for line in script.splitlines():
        if said := re.fullmatch(r'\s*mes\s*\(?\s*"(.*)"\s*\)?;.*', line):
            page.append(said[1])
        elif page:
            pages.add("\\n".join(page))
            page = []
    return pages


def together(places: list[dict[str, Any]]) -> list[dict[str, Any]]:
    """Two monsters of one map that drop it are hunted at once."""
    found: dict[str, dict[str, Any]] = {}
    for place in places:
        known = found.setdefault(place["map"], place)
        if known is not place:
            known["hunt"] += place["hunt"]
    return list(found.values())


def arena(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """Traps, and monsters of one name to be killed. ``traps``: x, y and how far to each side. ``trap_boxes``:
    x1, y1, x2, y2, with a trap of its own on every cell. Without ``switch`` the way out opens by itself."""
    d, room = step["trial_data"], step["chat_room"]
    places = [trap for row in d.get("traps") or () for trap in row]
    places += [
        [x, y, 0, 0] for a, b, c, e in d.get("trap_boxes") or () for x in range(a, c + 1) for y in range(b, e + 1)
    ]
    traps = [[x - a, y - b, x + a, y + b] for x, y, a, b in places]
    traps += [[x, y, x, y] for x, y in d.get("also_avoid") or ()]
    for x, y, *_ in places:
        if not re.search(rf"^{room['map']},{x},{y},", job.script, flags=re.MULTILINE):
            job.bad(f"no trap at {x} {y}")
    box = d["arena"]["box"]
    titles = [room["name"], room.get("name_en", "Waiting Room")]
    wait = {"box": d["waiting"]["box"], "stand": room["stand"], "room": titles}
    switch = [[*d["switch"]["at"], 1]] if "switch" in d else []
    return {
        "kind": "arena",
        "map": room["map"],
        "wait": wait if d["waiting"].get("saves", True) else wait | {"saves": False},
        "arena": {
            "box": box,
            "floor": job.floor(room["map"], box, traps),
            "limit_ms": d["arena"]["limit_ms"],
            "kill": [d["kill"]["name_zh"], d["kill"]["name_en"]],
            "count": d["kill"]["count"],
            "seen_at": [target["at"] for target in d["targets"]],
            # Where to walk once enough have fallen, one after the other: a switch to answer, the way out.
            "then": [*switch, [*d["exit"]["at"], d["exit"].get("near", 2)]],
        },
    }


def course(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """A way from room to room. In the file:

    trial_data:
      kind: course
      map: job_knt
      waits:                    where to wait for one's turn; left out when there is no waiting room
        - {box: [x1, y1, x2, y2], stand: [x, y], room: [等候室, Waiting Room]}
                                with ``map: sword_1-1`` when that is not the map of the rooms; and the map in ``when``
                                must be left out then, or there must be a step for each of them
      rooms:                    told apart by their boxes
        - box: [x1, y1, x2, y2]
          start: [x, y]         where one is set down
          limit_s: 180          only for people to read
          saves: true           whoever is here has it as the save point
          save_s: 264           so long only the last ones count, which come then: we stay at ``start``, hit whoever is at
                                us without skills, and sit down for the SP
          avoid: [[x1, y1, x2, y2]]  cells never to be trodden on. The legs then go straight or slantwise, and end
                                exactly where they say
          spawns: [[mob, x, y]] what the test world puts there (tests/unit/job_quest/course_world.py)
          waves: [[[mob, x, y]]] and there once those are dead, one list after the other
          round: true           after the last leg comes the first again, until one is carried on or thrown out
          prefer:               skills to try before those of the settings, the first that can be cast
            - {skill: 17, hits: 3, level: 5, against: [1063]}   what has not been learned is passed over; ``hits``: only
                                on so many at once; ``level``: at most; ``against``: only on these (left out: on all);
                                ``alone``: who has learned it casts nothing else of this list, and in the nook nothing
                                else at all
          nook: {to: [x, y], ice: [x, y], cells: [[x, y]], from: [2047]}  as long as one of these lives we stand on
                                ``to`` and cast Ice Wall on ``ice``, which shuts ``cells``, all the ways in, and Fire
                                Wall on each of ``fire``, against those that strike over the ice. ``ring``: more ice
                                further out, ``{at: [x, y], cells: [[x, y]]}`` each, laid when that stands and nobody
                                is within it
          far: {cells: 8, from: [1068]}  these never move: who fights with magic stands so far from all of them
          shields: {item: 12390, below: 75, against: [2040]}  what the quest has given against the blows: used every few
                                seconds as long as one of these is on us and the HP is below so many percent
          mana: {item: 11624, below: 60}  drunk with less SP than that
          buffs: true           those of the settings are cast here, before anybody comes
          gems:                 things the quest gives that cast a skill (gems.py), the first that is worth it now
            - {item: 12385, against: [2047], spread: 3, hits: 2, every_s: 6, keep: [3, 1], ground: true}
                                on so many of these at once within ``spread`` cells; ``every_s``: the skill's cooldown;
                                ``keep``: so many are left alone in the first wave, the second, and so on; ``ground``:
                                it is cast on a cell, the one of a monster, or always on ``at: [x, y]``. Never where it
                                would reach our own Ice Wall, which it breaks
          hides: [1179]         these go out of sight: then it is Sight's turn, and round again
          legs:                 one after the other, each a straight line that can be walked on every cell
            - to: [x, y]
              near: 1           so many cells beside it will do (left out: 1)
              clear: all        what to kill before and while we go there: all, or the numbers of the monsters.
                                Left out: none, we run past them and never strike
              hold_s: 60        stand there for so long, still killing what ``clear`` names
              guard: 1          strike only whoever comes this near to the end of the leg, and never leave it for others

    The last leg ends where one is carried on, or at any cell when the end comes by itself; give it a long ``hold_s``
    then. A dialog on the way is answered by the step's ``answers``."""
    d = step["trial_data"]
    ground = job.src.tables.ground
    width, height, packed = ground.packed[d["map"]]
    cells = zlib.decompress(packed)
    rooms = []
    for number, room in enumerate(d["rooms"], start=1):
        legs, at, avoid = [], room["start"], room.get("avoid") or []
        ways = [*zip([at, *(leg["to"] for leg in room["legs"])], (leg["to"] for leg in room["legs"]))]
        if room.get("round"):
            ways.append((room["legs"][-1]["to"], room["legs"][0]["to"]))
        for at, to in ways:
            across, along = abs(to[0] - at[0]), abs(to[1] - at[1])
            length = max(1, across, along)
            if avoid and across and along and across != along:
                job.bad(f"room {number}: from {at} to {to} is neither straight nor slantwise")
            for i in range(length + 1):
                x, y = (round(at[k] + (to[k] - at[k]) * i / length) for k in (0, 1))
                if not (0 <= x < width and 0 <= y < height) or cells[y * width + x] not in WALKABLE:
                    job.bad(f"room {number}: {x} {y} on the way from {at} to {to} is no floor")
                    break
                if any(a <= x <= c and b <= y <= d for a, b, c, d in avoid):
                    job.bad(f"room {number}: {x} {y} on the way from {at} to {to} is to be avoided")
                    break
        for leg in room["legs"]:
            to = leg["to"]
            x1, y1, x2, y2 = room["box"]
            if not (x1 <= to[0] <= x2 and y1 <= to[1] <= y2):
                job.bad(f"room {number}: {to} is outside of its box")
            clear = leg.get("clear") or []
            for mob in clear if isinstance(clear, list) else ():
                if mob not in job.src.tables.world.mobs:
                    job.bad(f"room {number}: no monster {mob}")
            row = {"to": to, "near": leg.get("near", 0 if avoid else 1), "clear": clear}
            row |= {"hold_ms": leg["hold_s"] * 1000} if "hold_s" in leg else {}
            legs.append(row | ({"guard": leg["guard"]} if "guard" in leg else {}))
        built = {"box": room["box"], "start": room["start"], "legs": legs}
        for name in ("round", "prefer", "far", "hides", "nook", "shields", "mana", "buffs"):
            if name in room:
                built[name] = room[name]
        for x, y in [
            cell for ring in (room.get("nook") or {}).get("ring") or () for cell in (ring["at"], *ring["cells"])
        ]:
            if cells[y * width + x] not in WALKABLE:
                job.bad(f"room {number}: {[x, y]} is no floor for ice")
        for wish in room.get("prefer") or ():
            if wish.get("skill") not in job.src.skills:
                job.bad(f"room {number}: no skill {wish.get('skill')}")
        for gem in room.get("gems") or ():
            if gem["item"] not in job.src.prices:
                job.bad(f"room {number}: no item {gem['item']}")
            if (spot := gem.get("at")) and cells[spot[1] * width + spot[0]] not in WALKABLE:
                job.bad(f"room {number}: {spot} is no floor to cast on")
            row = {key: value for key, value in gem.items() if key != "every_s"}
            built.setdefault("gems", []).append(row | {"every_ms": gem["every_s"] * 1000})
        if "gems" in built:
            built["wave"] = len(room["spawns"])
        here = {mob for mob, *_ in (*(room.get("spawns") or ()), *(m for w in room.get("waves") or () for m in w))}
        meant = {mob for wish in room.get("prefer") or () for mob in wish.get("against") or ()}
        meant |= {mob for gem in room.get("gems") or () for mob in gem["against"]}
        meant |= {
            *(room.get("shields") or {}).get("against", ()),
            *(room.get("hides") or ()),
            *(room.get("far") or {}).get("from", ()),
        }
        for mob in sorted((meant | here) - (job.src.tables.world.mobs.keys() & here)):
            job.bad(f"room {number}: no monster {mob} comes up there")
        if "far" in room:
            traps = [[a, b, c, d] for a, b, c, d in avoid]
            built["floor"] = job.floor(d["map"], room["box"], traps)
        for thing in filter(None, (room.get("shields"), room.get("mana"))):
            if thing["item"] not in job.src.prices:
                job.bad(f"room {number}: no item {thing['item']}")
        built |= {"saves": True} if room.get("saves") else {}
        built |= {"save_ms": room["save_s"] * 1000} if "save_s" in room else {}
        rooms.append(built | ({"limit_ms": room["limit_s"] * 1000} if "limit_s" in room else {}))
    return {"kind": "course", "map": d["map"], "waits": d.get("waits") or [], "rooms": rooms}


def dance(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """Squares to stand on at the right time. In the file:

    trial_data:
      kind: dance
      map: job_duncer
      waits: [{box: .., stand: .., room: ..}]   as in a course. saves: false when nobody makes it the save point there
      stage: [[x1, y1, x2, y2]]   all of the stage, in as many boxes as it takes
      start: [x, y]               where one is set down, and the clock begins
      squares: {up: [x, y]}       the middle of each square; half: so many cells more to each side
      pass: [x1, y1, x2, y2]      where to stand at the end
      out: [map, x, y]            where one is taken then, and after a mistake
      dance:                      milliseconds since the start
        - {say: 5000, zh: 上！, go: up, before: 7000, until: 8000}   be there before .., stay until .."""
    d = step["trial_data"]
    width, _, packed = job.src.tables.ground.packed[d["map"]]
    cells, half, squares = zlib.decompress(packed), d["half"], d["squares"]
    for name, (x, y) in {**squares, "start": d["start"]}.items():
        around = [(x + a, y + b) for a in range(-half, half + 1) for b in range(-half, half + 1)]
        if any(cells[b * width + a] not in WALKABLE for a, b in around):
            job.bad(f"dance: no floor at {name}")
        if not any(all(p <= a <= r and q <= b <= t for a, b in around) for p, q, r, t in d["stage"]):
            job.bad(f"dance: {name} is outside of the stage")
        if name != "start" and not re.search(rf"^{d['map']},{x},{y},0\t", job.script, flags=re.MULTILINE):
            job.bad(f"dance: the script has no square at {x} {y}")
    beats, at, free = [], tuple(d["start"]), 0
    for beat in d["dance"]:
        to = tuple(squares[beat["go"]])
        apart = max(abs(to[0] - at[0]), abs(to[1] - at[1]))
        # One cell takes 150 ms, and as much again is left for the network.
        if to != at and beat["before"] - free < 2 * 150 * apart:
            job.bad(f"dance: no time to walk from {at} to {to} before {beat['before']}")
        if f"OnTimer{beat['before']}:" not in job.script or f"OnTimer{beat['until']}:" not in job.script:
            job.bad(f"dance: nothing happens at {beat['before']} or {beat['until']}")
        beats.append({"at": list(to), "say": beat["zh"], "before": beat["before"], "until": beat["until"]})
        at, free = to, beat["until"]
    x1, y1, x2, y2 = d["pass"]
    if not (x1 <= at[0] <= x2 and y1 <= at[1] <= y2):
        job.bad(f"dance: it ends at {at}, not in {d['pass']}")
    return {"kind": "dance", "map": d["map"], "waits": d["waits"], "stage": d["stage"], "dance": beats}


def harvest(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """Things that somebody, or a machine, throws about, to be picked up in time. The step's ``npc`` starts it, with the
    step's ``answers``. In the file:

    trial_data:
      kind: harvest
      map: job_gun
      box: [x1, y1, x2, y2]     the room
      item: 6747                what to pick up; everything else is left lying
      enough: 5                 without so many nothing can be done
      want: 15                  with so many we go on at once
      again_s: 42               so long after it was started it can be started again
      stand: [x, y]             where to wait for the next piece
      door: [x, y]              the way on, by walking into it
      status: 621               lasts as long as this status (EFST id) does ..
      leave_s: 60               .. so with so little of it left we go with what we have, if that is enough"""
    d = step["trial_data"]
    width, _, packed = job.src.tables.ground.packed[d["map"]]
    cells = zlib.decompress(packed)
    x1, y1, x2, y2 = d["box"]
    for name in ("stand", "door"):
        x, y = d[name]
        if not (x1 <= x <= x2 and y1 <= y <= y2) or cells[y * width + x] not in WALKABLE:
            job.bad(f"harvest: {name} {x} {y} is no floor of the room")
    if d["item"] not in job.src.prices:
        job.bad(f"harvest: no item {d['item']}")
    kept = ("box", "item", "enough", "want", "stand", "door", "status")
    built = {name: d[name] for name in kept} | {"name": job.src.item(d["item"])}
    built |= {"again_ms": d["again_s"] * 1000, "leave_ms": d["leave_s"] * 1000}
    return {"kind": "harvest", "map": d["map"], "harvest": built}


def seek(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """One monster among many that only its name sets apart. When it is dead ``next.order`` holds. In the file:

    trial_data:
      kind: seek
      map: job_ko
      box: [x1, y1, x2, y2]     where it is
      kill: {name_zh: .., name_en: ..}
      places: [[x, y]]          where to go and look, one after the other, and again from the first"""
    d = step["trial_data"]
    width, _, packed = job.src.tables.ground.packed[d["map"]]
    cells = zlib.decompress(packed)
    for x, y in d["places"]:
        if cells[y * width + x] not in WALKABLE:
            job.bad(f"seek: {x} {y} is no floor")
    if f'"{d["kill"]["name_en"]}"' not in job.script:
        job.bad(f"seek: nobody is called {d['kill']['name_en']}")
    if not (step.get("next") or {}).get("order"):
        job.bad("seek: no next.order")
    names = [d["kill"]["name_zh"], d["kill"]["name_en"]]
    return {"kind": "seek", "map": d["map"], "seek": {"box": d["box"], "names": names, "places": d["places"]}}


def ranger(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """The tests of the rangers (behavior/job_quest/ranger.py). In the file:

    trial_data:
      kind: ranger
      map: job3_rang02
      waits: [{box: .., stand: .., room: ..}]   as in a course
      rooms:                      told apart by their boxes
        - {test: name, box: .., stand: [x, y], kill: [波利, Poring]}    shoot whoever has this very name
        - test: bombs             run past plants, with bombs to be got rid of and papers that make us heavy
          box: ..
          staff: [x, y]           who gives them out; errand_s: when to be back with that one at the latest
          bombs: 12258
          papers: 6156
          potion: 569
          way: [[x, y]]           the corners of the way, the last one is where to hand them in
          plants: [[mob, x, y]]   they never move
          shoot: [[x, y]]         these are shot, one after the other, while there is time
          limit_s: 210
        - {test: wolf, box: .., staff: [x, y], flute: 12380, eggs: [1047]}    a mercenary hits them for us"""
    d, rooms = step["trial_data"], []
    for number, room in enumerate(d.get("rooms") or (), start=1):
        built = {key: value for key, value in room.items() if key not in ("limit_s", "errand_s", "way", "plants")}
        built["map"] = d["map"]
        if staff := room.get("staff"):
            job.stands(f"room {number}", {"map": d["map"], "x": staff[0], "y": staff[1]})
        for item in (room[key] for key in ("bombs", "papers", "potion", "flute") if key in room):
            if f"getitem {item}," not in job.script:
                job.bad(f"room {number}: nobody gives {item}")
        if room["test"] == "bombs":
            built["floor"] = job.floor(d["map"], room["box"], [])
            plants = []
            for mob, x, y in room["plants"]:
                if not re.search(rf'monster "{d["map"]}",{x},{y},"[^"]*",{mob},', job.script):
                    job.bad(f"room {number}: no {mob} at {x} {y}")
                plants.append([mob, x, y, job.src.tables.world.mobs[mob].get("AttackRange", 1)])
            if unknown := {tuple(cell) for cell in room["shoot"]} - {(x, y) for _, x, y, _ in plants}:
                job.bad(f"room {number}: no plant stands at {sorted(unknown)}")
            built |= {
                "way": room["way"],
                "goal": room["way"][-1],
                "plants": plants,
                "limit_ms": room["limit_s"] * 1000,
                "errand_ms": room["errand_s"] * 1000,
            }
        rooms.append(built)
    return {"kind": "ranger", "map": d["map"], "waits": d.get("waits") or [], "rooms": rooms}


def errand(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """Things to do in one place, one after the other. In the file:

    trial_data:
      kind: errand
      map: job3_arch02
      start: [x, y]             where one is set down
      limit_s: 600              only for people to read
      acts:                     each with a ``text`` for people, and one of
        - use: 12381            an item that calls a mercenary; done when he is there
        - dismiss: true         the mercenary goes; done when he is gone
        - {kill: [2036], to: [x, y], near: 6, then: [x, y]}  done when somebody has come out at ``then``;
                                without ``then``: when it has fallen. ``prefer``: as in a course
        - {to: [x, y], gives: 12382}  speak to whoever stands there; done when we have what he gives
        - {to: [x, y], speaks: true}  the same, for somebody who gives nothing
        - {to: [x, y], near: 1, treads: true}  something there speaks up when it is stepped on
          (both: ``calls: 2031`` done when this monster is there, ``carries: [x, y]`` when we are set down there)
        - {to: [x, y], near: 3} go there; ``last: true``: what happens there ends the trial
        ``cloaked: true``: whoever has learned Cloaking goes there with it, and fights only who ``sees`` the hidden
      guards: [1866]            who runs after us, and is fought first; never in the last act
      sees: [1866]              who of them sees the hidden; needed for ``cloaked``
      ``begun: 12382`` at any of them: whoever has this in the bag after a restart goes on here."""
    d = step["trial_data"]
    ground, acts, at = job.src.tables.ground, [], tuple(d["start"])
    width, _, packed = ground.packed[d["map"]]
    cells = zlib.decompress(packed)
    floor = job.src.walkable_from(d["map"], at)
    kinds = ("use", "dismiss", "kill", "gives", "speaks", "treads")
    guards, sees = d.get("guards", []), d.get("sees", [])
    if any(act.get("cloaked") for act in d["acts"]) and not sees:
        job.bad("cloaked, but nothing says who ``sees`` the hidden")
    for number, act in enumerate(d["acts"], start=1):
        who = f"act {number}"
        if not act.get("text") or sum(kind in act for kind in kinds) + ("to" in act) < 1:
            job.bad(f"{who}: nothing to do, or no text")
        if act.get("last", False) is not (number == len(d["acts"])):
            job.bad(f"{who}: the last one, and no other, is ``last``")
        for item in (act.get(name) for name in ("use", "gives", "begun") if name in act):
            if item not in job.src.prices:
                job.bad(f"{who}: no item {item}")
        for mob in (*act.get("kill", ()), *guards, *sees, *([act["calls"]] if "calls" in act else ())):
            if mob not in job.src.tables.world.mobs:
                job.bad(f"{who}: no monster {mob}")
        if "carries" in act:
            # Beyond is another floor.
            if tuple(act["to"]) not in floor:
                job.bad(f"{who}: {act['to']} cannot be walked to from {at}")
            floor = job.src.walkable_from(d["map"], tuple(act["carries"]))
        for x, y in (act[name] for name in ("to", "then") if name in act and "carries" not in act):
            if cells[y * width + x] not in WALKABLE or (x, y) not in floor:
                job.bad(f"{who}: {x} {y} cannot be walked to from {at}")
        for name in ("then", *(("to",) if "gives" in act or act.get("speaks") else ())):
            if name in act:
                job.stands(who, {"map": d["map"], "x": act[name][0], "y": act[name][1]})
        acts.append(act | ({"near": act.get("near", 2)} if "to" in act else {}))
    return {
        "kind": "errand",
        "map": d["map"],
        "start": d["start"],
        "acts": acts,
        **({"guards": guards} if guards else {}),
        **({"sees": sees} if sees else {}),
        **({"limit_ms": d["limit_s"] * 1000} if "limit_s" in d else {}),
    }


# ``unitwalk getnpcid(0), 124,97, …``, ``unitwalk 'guide,245,248, …`` and ``npcwalkto 136,46;``
WALKED = re.compile(r"\b(?:unitwalk\s(?:[^;\n]*?\)|\s*['.@$\w]+)\s*,|npcwalkto)\s*(\d+)\s*,\s*(\d+)")

TOUR_ACTS = ("speaks", "round", "treads", "picks", "waits")


def tour(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """A whole private instance (behavior/job_quest/tour.py). In the file:

    trial_data:
      kind: tour
      map: 1@rgsr
      start: [x, y]             where one is set down
      kills: [3627]             who is looked for on a round; without it: every monster. Whoever is on us is always fought
      never: [20344]            who cannot be hurt
      acts:                     one after the other, each with a ``text`` for people, and one of
        - speaks: [[x, y]]      somebody; several: whoever of them is there. Nobody there: it is behind us
          answers: [..]         as in a step, and these go first. ``order``: as ``next.order`` of a step.
          silent: true          he opens no window; ``wait_s`` is how long the scene after it may last
          back: [x, y]          where to stand meanwhile, when a door opens at his feet
        - round: [[x, y]]       walk there, one after the other, and kill all that comes in sight
          strays: [[x, y]]      the corners beside it, looked into after the round as long as ``until`` has not come
        - treads: [x, y]        step on it: a door, or whatever speaks up
          back: [x, y]          where to step off to when nothing happens
        - picks: [x, y]         one ``item: 25154`` that lies about there. Over when it is in the bag
        - waits: [x, y]         beside a chat room, ``chat: [zh, en]``, whose owner lets one in after the other
        ``until``: how to see that it is over, and else it is done once more:
          {out: [[x, y]]}       somebody has come out there (one of them), or a door has opened
          {at: [x, y, cells]}   we have been set down there
          {log: 16355}, {no_log: 16354}    a quest that is in the log, or no longer
          {count: 40}           so many of ``kills`` of this act have fallen
          {after_s: 30}         so long after the talk: until then he goes on speaking over his head. Or: so long
                                have we stood on what we stepped on
          {gone: [[x, y]]}      whom we have spoken to there is no longer there: he goes ahead of us
          {leaves: true}        never as long as we are on this map
          Without it: one talk, one round, one step.
        ``wait_s``: how long to wait for that before it is tried again
        ``resumes_s``: his window closes in the middle, and the next one opens by itself within this time
        On a round without ``until``: how long is talked over our head when the last of them has fallen
        ``resumes_s``: his window closes in the middle, and the next one opens by itself within this time
        ``comes_s``: so long after the act before whoever is meant may take to come: people walk there, monsters are
        called out
        ``near``: so near to a point of a round, or to a door
        ``carries: [x, y]``: from here on we are on the floor of this cell (else on that of ``until: {at: …}``)
        ``room: [x1, y1, x2, y2]``: whoever stands in there after a restart goes on with this act
    Beside ``acts``, ``shuns: [[x1, y1, x2, y2]]``: in a fight nobody walks in there, for something watches it.
    ``stays: 60``: with 60 % of the HP and more a shooter takes no step back. For an instance whose hour is short"""
    d = step["trial_data"]
    floor, acts = job.src.walkable_from(d["map"], tuple(d["start"])), []
    mobs = {*d.get("kills", ()), *d.get("never", ()), *(mob for act in d["acts"] for mob in act.get("kills", ()))}
    for mob in sorted(mobs - job.src.tables.world.mobs.keys()):
        job.bad(f"tour: no monster {mob}")
    # In an instance people go ahead of us: they stand where the script sends them as well as where it puts them.
    walked = {(int(x), int(y)) for x, y in WALKED.findall(job.script)}
    for number, act in enumerate(d["acts"], start=1):
        who, until = f"act {number}", act.get("until") or {}
        if "on" in act:
            floor = {(x, y) for y, first, last in d["floors"][act["on"]] for x in range(first, last + 1)}
        if not act.get("text") or sum(kind in act for kind in TOUR_ACTS) != 1:
            job.bad(f"{who}: one of {', '.join(TOUR_ACTS)}, and a text")
        if ("waits" in act) != ("chat" in act):
            job.bad(f"{who}: waits, and for which chat room")
        if ("picks" in act) != ("item" in act) or act.get("item", 501) not in job.src.items:
            job.bad(f"{who}: picks, and which item")
        if "strays" in act and not ("round" in act and until):
            job.bad(f"{who}: strays belong to a round with an ``until``")
        if len(until) > 1 or ("count" in until and not act.get("kills")):
            job.bad(f"{who}: one sign of its end; a ``count`` needs ``kills``")
        for x, y in (*act.get("speaks", ()), *until.get("out", ()), *until.get("gone", ())):
            if (x, y) not in walked:
                job.stands(who, {"map": d["map"], "x": x, "y": y})
        points = [act[kind] for kind in ("treads", "picks", "waits") if kind in act]
        for x, y in (*act.get("speaks", ()), *act.get("round", ()), *act.get("strays", ()), *points):
            if not any((x + a, y + b) in floor for a in range(-REACH, REACH + 1) for b in range(-REACH, REACH + 1)):
                job.bad(f"{who}: {x} {y} cannot be walked to")
        if "treads" in act and not act.get("near") and tuple(act["treads"]) not in floor:
            job.bad(f"{who}: {act['treads']} is a wall, step on a cell beside it")
        if to := act.get("carries") or until.get("at", ())[:2]:
            floor = job.src.walkable_from(d["map"], tuple(to))
        built = {key: value for key, value in act.items() if key not in ("answers", "carries", "order", "wait_s", "comes_s", "resumes_s")}
        if "answers" in act:
            built["answers"] = job.answers(who, act)
        if "after_s" in until:
            built["until"] = {"after_ms": until["after_s"] * 1000}
        if "order" in act:
            built["then"] = act["order"]
        if "wait_s" in act:
            built["wait_ms"] = act["wait_s"] * 1000
        if "comes_s" in act:
            built["comes_ms"] = act["comes_s"] * 1000
        if "resumes_s" in act:
            built["resumes_ms"] = act["resumes_s"] * 1000
        acts.append(built)
    more = {name: d[name] for name in ("kills", "never", "floors", "shuns", "stays") if name in d}
    return {"kind": "tour", "map": d["map"], "acts": acts, **more}


def maze(job: Job, step: dict[str, Any]) -> dict[str, Any]:
    """A ``tour`` through a map of many small floors (maze.py). The file says what is to be done, in that order, and the
    doors between are looked up:

    trial_data:
      kind: maze
      map: 1@mist
      script: npc/re/instances/HazyForest.txt     the doors, and who keeps the shut ones
      start: [x, y]
      links: [[x, y, to_x, to_y]]                 doors that a script of their own makes
      text: 穿過迷宮                               for all that is not in ``acts``
      opens: [{zh: .., en: ..}]                   what to answer the tree that shuts a door
      acts: as in ``tour``, but ``round: all`` with ``cell: [x, y]`` walks all of the floor of that cell"""
    d, place = step["trial_data"], step["trial_data"]["map"]
    script = (job.src.rathena / d["script"]).read_text(encoding="utf-8", errors="replace")
    for x, y, to_x, to_y in d.get("links", ()):
        if f"{place},{x},{y}," not in script or f"{to_x},{to_y};" not in script:
            job.bad(f"maze: no door from {x} {y} to {to_x} {to_y}")
    here = Maze(doors_of(script, place, d.get("links", ())), lambda cell: job.src.room_around(place, cell))
    acts, wrong = here.acts(d)
    job.wrong += [f"maze: {text}" for text in wrong]
    if wrong:
        return {"kind": "tour", "map": place, "acts": []}
    walked = {name: value for name, value in d.items() if name not in ("script", "links", "opens", "text")}
    return tour(job, step | {"trial_data": walked | {"acts": acts, "floors": here.all_rows()}})


MORE = {"harvest": harvest, "maze": maze, "seek": seek, "tour": tour}
TRIALS = {"arena": arena, "course": course, "dance": dance, "errand": errand, "ranger": ranger, **MORE}


def instance(step: dict[str, Any]) -> dict[str, Any]:
    """The door of a private instance: ``{do: instance, npc: …, create: [answers], enter: [answers]}``. A party is made
    when there is none; one talk has the instance opened, the next one goes in. When it is open already the first talk
    changes nothing, and the second lets us in once more. ``through: {map, x, y}``: another one lets us in, a door."""
    who = {key: step[key] for key in ("npc", "nearest_town") if key in step}
    rest = {key: value for key, value in step.items() if key not in ("create", "enter", "through")}
    door = who | ({"npc": step["through"]} if "through" in step else {})
    stops = [who | {"answers": step["create"]}, door | {"answers": step["enter"]}]
    return {"stock_up": True, **rest, "do": "talk", "party": True, "stops": stops}


def by_turns(answers: list[dict[str, Any]]) -> list[dict[str, Any]]:
    """``{by_turns: [{zh, en}, {zh, en}], times: 3}``: the one, the other, the one again, three times each."""
    rows = []
    for answer in answers:
        if "by_turns" in answer:
            rows += [one | {"times": n} for n in range(1, answer["times"] + 1) for one in answer["by_turns"]]
        else:
            rows.append(answer)
    return rows


def _of_part(folder: Path, data: dict[str, Any], step: dict[str, Any]) -> list[dict[str, Any]]:
    """``{part: holy_water, when: {quest: 2062}}``: the steps of ``parts/holy_water.yaml``, each only under that
    condition too."""
    if "part" not in step:
        return [step]
    part = yaml.safe_load((folder / "parts" / f"{step['part']}.yaml").read_text(encoding="utf-8"))
    data["more_scripts"] = [*data.get("more_scripts", ()), *part["script"]]
    return [each | {"when": step["when"] | each["when"]} for each in part["steps"]]


def read_file(file: Path) -> dict[str, Any]:
    """``like: kagerou``: all that this file does not say is as in that one (the same quest for the other sex)."""
    data: dict[str, Any] = yaml.safe_load(file.read_text(encoding="utf-8"))
    if "steps" in data:
        data["steps"] = [each for step in data["steps"] for each in _of_part(file.parent, data, step)]
    if "like" not in data:
        return data
    base = read_file(file.with_name(f"{data['like']}.yaml"))
    for step in base["steps"]:
        if (step.get("next") or {}).get("job") == base["job"]:
            step["next"] = {"job": data["job"]}
    return base | data | {"pre": base.get("pre", {}) | data.get("pre", {})}


def build(rathena: Path, tables: Path, only: set[str]) -> tuple[str, list[str], list[str]]:
    """The text of the file, what is wrong, and the places that were left out."""
    sources, wrong, rows, others, left_out = Sources(rathena, tables), [], [], [], []
    for file in sorted(SOURCE.glob("*.yaml")):
        if only and file.stem not in only:
            continue
        job = Job(sources, read_file(file))
        if only or job.data.get("ready"):
            # The agent can do this one from beginning to end. The other files are research so far.
            rows.append(job.build())
        else:
            others.append(job.by_hand())
        wrong += [f"{file.name}: {text}" for text in (*strange("job", job.data), *job.wrong)]
        left_out += [f"{file.name}: {text}" for text in job.left_out]
    if wrong:
        return "", wrong, left_out
    lines, more = (
        ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in table)
        for table in (rows, others)
    )
    return '{"jobs":[\n' + lines + '\n],"by_hand":[\n' + more + "\n]}\n", [], left_out


def generate(
    about: str | None, out: Path, build: Callable[..., tuple[str, list[str], list[str]]], kind: str, alone: bool = False
) -> int:
    """``main`` of the four generators of quests. ``alone``: a few files may be looked at by themselves."""
    watch()
    parser = argparse.ArgumentParser(description=about, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    if alone:
        parser.add_argument(
            "--only", nargs="*", default=[], help="names of files, to look at one alone; writes nothing"
        )
    parser.add_argument("--check", action="store_true", help="write nothing; fail when the file is not up to date")
    args = parser.parse_args()
    only = set(args.only) if alone else set()
    text, wrong, left_out = build(args.rathena, args.tables, *([only] if alone else []))
    for line in left_out:
        print("left out:", line, file=sys.stderr)
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if wrong:
        return 1
    if only:
        print(text)
        return 0
    done = f"{len(json.loads(text)[kind])} {kind}, {len(text.encode()) // 1024} KiB"
    return finish({out: text}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(generate(__doc__, OUT, build, "jobs", alone=True))
