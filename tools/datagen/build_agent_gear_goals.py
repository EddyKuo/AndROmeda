#!/usr/bin/env python3
"""Builds ro_agent/presets/gear_goals.json: which gear each career wants at which level, and how to come by it.

  python tools/datagen/build_agent_gear_goals.py --rathena upstream/rathena --tables dist/data/tables [--check]
  python tools/datagen/build_agent_gear_goals.py --rathena upstream/rathena --tables dist/data/tables --show windhawk
  python tools/datagen/build_agent_gear_goals.py --rathena upstream/rathena --tables dist/data/tables --find windhawk right_hand 40 100 Bow

Source: ro_agent/gear_goals/<fourth job>.yaml, written by hand (its README.md has the format). They are checked here
against what the server has (rAthena and ro_server's import folder, read as data at build time), and completed from it:

* item_db: a piece can be worn in that place, by a job of that career, from that level on; how many cards it holds, and
  whether it can be refined.
* the shops of the scripts that ro_server loads: who sells it, for how much, and the town to go there from.
* npc files and mob_db.yml: the monster lives on that map and drops it; what one of them can take and deal; and how many
  of them fall in an hour, estimated from their number, the size of the map and how soon they are back.
* map_cache.dat and ro_server's warper_tw.txt: the free warper goes there, and points to walk round.
* presets/eden_quests.json: the quest gives that piece, or what it is paid with (gear_goals/exchanges).

What is the same for many careers stands once in gear_goals/shared, and a career names it (``shared``). Where the ore is
hunted for what has to be refined before it is worn stands in gear_goals/ores, for all of them.

A goal that breaks a rule is an error, and nothing is written. ``--show`` writes nothing either: it prints the goals of
one career with the prices, the chances and the hours that a hunt takes at the rates of the original game. ``--find`` lists
the gear that a career can wear in one place from one level to another and that somebody sells, drops or gives.
``--material 999 70`` says where a material can be had. What NPCs make is in gear_crafts.py.
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
from collections.abc import Iterator, Mapping
from functools import cached_property
from pathlib import Path
from typing import Any

import build_agent_towns as towns
import build_map_npcs as map_npcs
import gear_crafts as crafts
import yaml
from agent_items import IMPORT
from agent_stamps import finish, watch
from build_agent_exp_quests import CROWD, body_of
from build_agent_gear import LINES, classes, wearers
from build_agent_jobs import Sources
from build_agent_routes import PRESETS
from rank_hunting_spots import CELL_SEC, EXTRA_SEC, body, is_boss, search_sec

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from ro_agent.rules import job_tree
from ro_agent.rules.gear_table import LINE_OF

SOURCE = ROOT / "ro_agent" / "gear_goals"
CRAFTS, EXCHANGES, SHARED, ORES = (SOURCE / name for name in ("crafts", "exchanges", "shared", "ores"))
OUT = PRESETS / "gear_goals.json"
# The places, as the bag of the client has them (EQP_* of rAthena).
SLOTS = {
    "head_top": 256,
    "head_mid": 512,
    "head_low": 1,
    "armor": 16,
    "right_hand": 2,
    "left_hand": 32,
    "garment": 4,
    "shoes": 64,
    "accessory_right": 8,
    "accessory_left": 128,
}
WORN = {
    "Head_Low": 1,
    "Right_Hand": 2,
    "Garment": 4,
    "Right_Accessory": 8,
    "Armor": 16,
    "Left_Hand": 32,
    "Both_Hand": 34,
    "Shoes": 64,
    "Left_Accessory": 128,
    "Both_Accessory": 136,
    "Head_Top": 256,
    "Head_Mid": 512,
}
# What may be written.
FILE = {"career", "styles", "shared", "goals", "note"}
SHARED_FILE = {"goals", "note"}
ORE_FILE = {"ore", "rough", "get", "note"}
GOAL = {"from", "until", "slot", "item", "refine", "wear_at", "cards", "card_from", "styles", "get", "why", "note"}
WAYS = {
    "buy": {"buy", "zeny", "from"},
    "drop": {"drop", "map", "most_hours", "few", "from"},
    "quest": {"quest", "from"},
    "craft": {"craft", "from"},
    "forge": {"forge", "from"},
    "barter": {"barter", "from"},
}
TOP_LEVEL, TOP_REFINE = 275, 20
# So long a hunt when a file does not say.
MOST_HOURS = 2.0
# Who changes rough ore for the smith, and how much of it is wanted at the most: a weapon of level 3 is safe to +5.
DEALER, MOST_ORE = "barter_refine_1", 5
# One blow after the other until it is dead, and what of the walk an arrow or a spell saves: for the estimate alone.
FIGHT_SEC, REACH = 3.0, 6.0
# A place that is fit for hunting (build_agent_jobs.py): so many monsters where the warper's guests can walk to.
FEWEST, OPEN = 10, 90


class Ways:
    """What one file says of how to come by things."""

    def __init__(self, book: Book) -> None:
        self.book, self.src = book, book.src
        self.wrong: list[str] = []

    def bad(self, text: str) -> None:
        self.wrong.append(text)

    def fields(self, who: str, row: dict[str, Any], known: set[str]) -> None:
        if strange := sorted(str(key) for key in row if key not in known):
            self.bad(f"{who}: nobody reads {strange}")

    def drop(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        item, place = goal["item"], str(way.get("map", ""))
        mobs, hours = way["drop"] if isinstance(way["drop"], list) else [way["drop"]], way.get("most_hours", MOST_HOURS)
        world, ground, before = self.src.tables.world, self.src.tables.ground, len(self.wrong)
        here = world.spawns.get(place)
        if here is None:
            self.bad(f"{who}: nothing lives on {place!r}")
            return None
        if place not in ground.landing:
            self.bad(f"{who}: the free warper does not go to {place}")
            return None
        for mob in mobs:
            if mob not in here:
                self.bad(
                    f"{who}: {mob} does not live on {place}; it does on {', '.join(self.book.homes(mob)) or 'no map'}"
                )
            elif is_boss(world.mobs[mob]):
                self.bad(f"{who}: {mob} is a boss, and there is no hunting of one for its gear")
            elif not self.book.chance(mob, item, place):
                self.bad(f"{who}: {mob} does not drop it; {self.book.who_drops(item)}")
        if len(self.wrong) > before or not mobs:
            return None
        hunt = self.book.hunt(item, place, mobs)
        total = sum(row[4] for row in hunt["mobs"])
        open_to_us = ground.part(place)[1]
        if way.get("few"):
            if open_to_us < OPEN:
                self.bad(f"{who}: few, and only {open_to_us}% of {place} can be walked to")
        elif total * open_to_us < FEWEST * 100:
            self.bad(f"{who}: there are only {total} of them on {place}; say few: true, or another map")
        if not isinstance(hours, int | float) or hours <= 0:
            self.bad(f"{who}: most_hours {hours!r} is no time")
            return None
        number, count = self.number(goal), self.count(goal)
        wanted = {"item": item, "name": self.src.item(item), "count": count, "from": [self.book.ground(place, *mobs)]}
        step = {"when": {"lacks": {str(item): count}}, "do": "gather", "key": "1", "items": [wanted]}
        name = self.book.piece(item, number, self.src.map(place), [step])
        return {"piece": name, **hunt, "most_ms": round(hours * 3_600_000)}

    def number(self, goal: dict[str, Any]) -> int:
        """The how many-th of this item it is."""
        return 1

    def count(self, goal: dict[str, Any]) -> int:
        """How many of it have to be there in the end."""
        return self.number(goal)


class Ore(Ways):
    """One file of gear_goals/ores."""

    def build(self, name: str, data: dict[str, Any]) -> dict[str, Any]:
        self.fields(name, data, ORE_FILE)
        ore, rough, ways = data["ore"], data.get("rough"), []
        needs, zeny = self.book.barters[DEALER].get(ore, ({}, 0))
        if rough is not None and ({*needs}, zeny) != ({rough}, 0):
            self.bad(f"{name}: the dealer takes {needs} and {zeny} Zeny for {ore}, not {rough}")
        for n, way in enumerate(data["get"], 1):
            who = f"{name}, way {n}"
            self.fields(who, way, WAYS["drop"] | {"rough"})
            item, each = (rough, needs.get(rough, 0)) if way.get("rough") else (ore, 1)
            built = self.drop(who, {"item": item, "count": each * MOST_ORE}, way)
            if built is not None:
                first = {"from": way["from"]} if "from" in way else {}
                ways.append({"kind": "drop", **first, **built, **({"gives": [item, each]} if each > 1 else {})})
        return {"item": ore, "name": self.src.item(ore), "get": ways}

    def count(self, goal: dict[str, Any]) -> int:
        return int(goal["count"])


class Career(Ways):
    """One file."""

    def __init__(self, book: Book, name: str, data: dict[str, Any]) -> None:
        super().__init__(book)
        self.data = data
        self.job = job_tree.find(str(data.get("career", "")))
        if self.job is None or self.job.tier != job_tree.FOURTH:
            raise SystemExit(f"{name}.yaml: career {data.get('career')!r} is no fourth job")
        if self.job.constant.lower() != name:
            self.wrong.append(f"the file of {self.job.name} is called {self.job.constant.lower()}.yaml")
        self.data = data | {"goals": [*(data.get("goals") or ()), *self.shared()]}
        # Itself and all that it was before, and the novice.
        self.line = [*job_tree.line_of(min(self.job.ids))]
        self.styles = sorted(
            {style for job in self.line for number in job.every for style in book.styles.get(number, ())}
        )

    def shared(self) -> Iterator[dict[str, Any]]:
        """The goals that it has in common with others: ``name``, or ``{of: name, styles: [..]}``."""
        for entry in self.data.get("shared") or ():
            row = entry if isinstance(entry, dict) else {"of": entry}
            self.fields("shared", row, {"of", "styles"})
            if (found := self.book.shared.get(row.get("of"))) is None:
                self.bad(f"there is no gear_goals/shared/{row.get('of')}.yaml; there are {', '.join(self.book.shared)}")
                continue
            self.fields(f"shared/{row['of']}.yaml", found, SHARED_FILE)
            yield from (goal | ({"styles": row["styles"]} if "styles" in row else {}) for goal in found["goals"])

    def build(self) -> dict[str, Any]:
        self.fields("the file", self.data, FILE)
        assert self.job is not None
        for style in (styles := self.data.get("styles") or []):
            self.style("the file", style)
        goals = [built for n, goal in enumerate(self.data.get("goals") or (), 1) if (built := self.goal(n, goal))]
        ids = {0, 4001, 4023} | {number for job in self.line for number in job.every}
        return {
            "career": self.job.constant,
            "name": self.job.name,
            "ids": sorted(ids),
            "styles": styles,
            "goals": sorted(goals, key=lambda goal: goal["from"]),
        }

    def style(self, who: str, style: str) -> None:
        if style not in self.styles:
            self.bad(f"{who}: no style {style!r}; there are {'、'.join(self.styles)}")

    def goal(self, number: int, goal: dict[str, Any]) -> dict[str, Any] | None:
        item, slot = goal.get("item"), goal.get("slot")
        who = f"goal {number} ({item} {self.src.item(item) if isinstance(item, int) else ''})"
        self.fields(who, goal, GOAL)
        row = self.src.items.get(item) if isinstance(item, int) else None
        if row is None or row.get("Type") not in ("Weapon", "Armor"):
            self.bad(f"{who}: no such piece of gear")
            return None
        if slot not in SLOTS:
            self.bad(f"{who}: slot {slot!r} is none of {', '.join(SLOTS)}")
            return None
        places = _places(row)
        if not places & SLOTS[slot]:
            self.bad(f"{who}: it is not worn as {slot}")
        first, last = goal.get("from"), goal.get("until", 0)
        least, most = row.get("EquipLevelMin", 0), row.get("EquipLevelMax", 0)
        if not isinstance(first, int) or not 1 <= first <= TOP_LEVEL:
            self.bad(f"{who}: from {first!r} is no Base level")
            return None
        if first < least or (most and first > most):
            self.bad(f"{who}: from {first}, but it can be worn from {least} on{f' up to {most}' if most else ''}")
        if last and last <= first:
            self.bad(f"{who}: until {last} is before from {first}")
        jobs = self.jobs(row)
        if not jobs:
            self.bad(f"{who}: no job on the way to {self.data['career']} can wear it")
        elif first < (soon := min(self.begins(job) for job in jobs)):
            self.bad(f"{who}: from {first}, but nobody on this way has a job that can wear it before {soon}")
        styles = goal.get("styles") or []
        for style in styles:
            self.style(who, style)
        refine, cards = goal.get("refine", 0), goal.get("cards") or []
        if not isinstance(refine, int) or not 0 <= refine <= TOP_REFINE or (refine and not row.get("Refineable")):
            self.bad(f"{who}: it cannot be refined to {refine}")
        wear_at = goal.get("wear_at", 0)
        if not isinstance(wear_at, int) or not 0 <= wear_at <= (refine if isinstance(refine, int) else 0):
            self.bad(f"{who}: worn from +{wear_at} on, but it is to be refined to +{refine}")
        if not str(goal.get("why") or "").strip():
            self.bad(f"{who}: nobody says why")
        ways = [
            built for n, way in enumerate(goal.get("get") or (), 1) if (built := self.way(f"{who}, way {n}", goal, way))
        ]
        if not ways:
            self.bad(f"{who}: there is no way to get it")
        hunts = [
            built
            for n, way in enumerate(goal.get("card_from") or (), 1)
            if (built := self.card_from(f"{who}, card {n}", goal, way))
        ]
        return {
            "from": first,
            **({"until": last} if last else {}),
            "slot": SLOTS[slot],
            "slots": places,
            "item": item,
            "name": self.src.item(item),
            "level": least,
            **({"top": most} if most else {}),
            "jobs": sorted(
                {number for job in jobs for number in job.every if self.fits(row, number)} | self.young(row, first)
            ),
            **({"weapon": True} if row["Type"] == "Weapon" else {}),
            **({"holes": row["Slots"]} if row.get("Slots") else {}),
            **({"refine": refine} if refine else {}),
            **({"wear_at": wear_at} if wear_at else {}),
            **({"cards": self.cards(who, row, places, cards)} if cards else {}),
            **({"card_from": hunts} if hunts else {}),
            **({"styles": styles} if styles else {}),
            "get": ways,
        }

    def cards(self, who: str, row: dict[str, Any], places: int, cards: list[int]) -> list[list[Any]]:
        if len(cards) > row.get("Slots", 0):
            self.bad(f"{who}: {len(cards)} cards, and it has room for {row.get('Slots', 0)}")
        for card in cards:
            about = self.src.items.get(card) or {}
            if about.get("Type") != "Card" or about.get("SubType", "Normal") != "Normal":
                self.bad(f"{who}: {card} is no card")
            elif not _places(about) & places:
                self.bad(f"{who}: the card {self.src.item(card)} does not go into it")
        return [[card, self.src.item(card)] for card in cards]

    def card_from(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        """A hunt for the card that goes into it: one kind for all of its holes."""
        cards = {*(goal.get("cards") or ())}
        if len(cards) != 1 or "drop" not in way:
            self.bad(f"{who}: only a drop, and only for cards of one kind")
            return None
        return self.way(who, {"item": cards.pop()}, way)

    def fits(self, row: dict[str, Any], number: int) -> bool:
        """Whether this form of a job can wear it. For one sex alone: then only the careers of that sex are asked."""
        assert self.job is not None
        sex, line = self.job.sex, LINE_OF.get(number)
        if row.get("Gender", "Both") not in ("Both", sex.capitalize() if sex else "Both"):
            return False
        bits = wearers(row | {"Gender": "Both"}, True)
        return line in LINES and bool(bits >> [*LINES].index(line) & 1) and _form(number, classes(row))

    def jobs(self, row: dict[str, Any]) -> list[job_tree.Job]:
        return [job for job in self.line if any(self.fits(row, number) for number in job.every)]

    def young(self, row: dict[str, Any], first: int) -> set[int]:
        """The novice, where one stays it beyond the level at which the piece is wanted: a ninja until Base 50, which is
        eight hours at the rates of the game. The others leave it at some Base 12, and no way is worth it for them."""
        begins = self.book.late.get(self.line[-1].constant, 0)
        return {number for number in job_tree.YOUNG if first < begins and self.fits(row, number)}

    @staticmethod
    def begins(job: job_tree.Job) -> int:
        return job.base_level if job.tier >= job_tree.REBORN else 1

    def way(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        kinds = WAYS.keys() & way.keys()
        if len(kinds) != 1:
            self.bad(f"{who}: one of {', '.join(WAYS)} is wanted, not {sorted(map(str, way))}")
            return None
        (kind,) = kinds
        self.fields(who, way, WAYS[kind])
        built = getattr(self, kind)(who, goal, way)
        first = way.get("from", 0)
        return None if built is None else {"kind": kind, **({"from": first} if first else {}), **built}

    def buy(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        shops, most = self.book.sellers(goal["item"]), way.get("zeny", 0)
        if not shops:
            self.bad(f"{who}: no shop that can be come to sells it")
            return None
        if most and most < shops[0]["price"]:
            self.bad(f"{who}: {most} Zeny, but the cheapest shop asks {shops[0]['price']}")
        return {"zeny": most or shops[0]["price"], "shops": shops}

    def number(self, goal: dict[str, Any]) -> int:
        """The how many-th of this item it is: of a ring one goes on each side."""
        same = [other.get("slot") for other in self.data["goals"] if other.get("item") == goal["item"]]
        return [*dict.fromkeys(same)].index(goal["slot"]) + 1 if same else 1

    def quest(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        gifts = self.book.courses.get(way["quest"])
        if gifts is None:
            self.bad(f"{who}: no course is called {way['quest']!r}; there are {'、'.join(self.book.courses)}")
        elif goal["item"] not in gifts:
            self.bad(f"{who}: {way['quest']} does not give it")
        return {"quest": way["quest"]}

    def craft(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        made = self.book.crafts.get(way["craft"])
        if made is None:
            self.bad(
                f"{who}: nobody makes {way['craft']!r}; there are {'、'.join(self.book.crafts)} (gear_goals/crafts)"
            )
            return None
        if made["item"] != goal["item"]:
            self.bad(f"{who}: {way['craft']} is another piece, {made['item']} {self.src.item(made['item'])}")
            return None
        if goal["from"] < made["level"]:
            self.bad(f"{who}: {way['craft']} is for Base {made['level']} and up")
        return self.made(goal, way["craft"], made)

    def made(self, goal: dict[str, Any], by: str, made: dict[str, Any]) -> dict[str, Any]:
        return {
            "piece": self.book.piece(goal["item"], 1, by, made["steps"], made["needs"]["zeny"]),
            "needs": made["needs"],
        }

    def barter(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        exchange = self.book.exchanges.get(way["barter"])
        if exchange is None:
            there = "、".join(self.book.exchanges)
            self.bad(f"{who}: nobody exchanges {way['barter']!r}; there are {there} (gear_goals/exchanges)")
            return None
        made = exchange.made(goal["item"], [job.constant for job in self.line])
        if isinstance(made, str):
            self.bad(f"{who}: {made}")
            return None
        if goal["from"] < made["level"]:
            self.bad(f"{who}: {way['barter']} is for Base {made['level']} and up")
        return self.made(goal, way["barter"], made)

    def forge(self, who: str, goal: dict[str, Any], way: dict[str, Any]) -> dict[str, Any] | None:
        made = crafts.forged(self.book, goal["item"])
        if isinstance(made, str):
            self.bad(f"{who}: {made}")
            return None
        return self.made(goal, "自己打造", made)


def is_crowd(mob: Mapping[str, Any], count: int) -> bool:
    """A mini boss by name only. Seen live: a warlock of 173 flew from each of the 80 Owl Dukes of tha_t05, and never
    found the two that have the staff."""
    return "MvpExp" not in mob and count >= CROWD


def _places(row: Mapping[str, Any]) -> int:
    return sum(WORN.get(name, 0) for name, on in (row.get("Locations") or {}).items() if on)


def _form(number: int, mask: int) -> bool:
    """Whether this form of a job is one that the classes of an item (ITEMJ_*, as build_agent_gear.CLASSES) name."""
    if not mask:
        return True
    job = job_tree.of(number)
    if job is None:
        return bool(mask & (2 if number == job_tree.HIGH_NOVICE else 1))
    high = number in job.high
    if job.tier == job_tree.FOURTH:
        return bool(mask & 64)
    if job.tier == job_tree.THIRD:
        return bool(mask & (16 if high else 8 | 32))
    return bool(mask & (2 if high or job.tier == job_tree.TOP_SECOND else 1 | 4))


class Book:
    """What all of the files ask for."""

    def __init__(self, src: Sources) -> None:
        self.src = src
        # What is done like a quest: the hunts, and what somebody makes.
        self.pieces: dict[str, dict[str, Any]] = {}
        self.styles = {
            number: [style[1] for style in row["styles"]]
            for row in json.loads((PRESETS / "builds.json").read_text(encoding="utf-8"))["jobs"]
            for number in row["ids"]
        }
        quests = json.loads((PRESETS / "eden_quests.json").read_text(encoding="utf-8"))["quests"]
        self.courses = {row["name"]: set(row["chain"]["gifts"]) for row in quests if row["chain"].get("gifts")}
        # What a piece is paid with, to the quests that bring it, and what has to be done before one of them.
        self.earned: dict[int, list[str]] = {}
        for row in quests:
            if brings := row["chain"].get("brings"):
                names = self.earned.setdefault(brings[0], [])
                names += [name for name in (row["chain"].get("after"), row["name"]) if name and name not in names]
        self.shared = {f.stem: yaml.safe_load(f.read_text(encoding="utf-8")) for f in sorted(SHARED.glob("*.yaml"))}
        # The first jobs whose quest a novice begins only from a Base level on.
        jobs = json.loads((PRESETS / "job_quests.json").read_text(encoding="utf-8"))["jobs"]
        self.late = {row["job"]: row.get("base_level", 0) for row in jobs if 0 in row["from"]}
        self.wrong: list[str] = []
        flags = (src.rathena / "npc/re/mapflag/norenewalpenalty.txt").read_text(encoding="utf-8")
        self.flat = set(re.findall(r"(?m)^(\S+)\tmapflag\tnorenewaldroppenalty", flags))

    @cached_property
    def crafts(self) -> dict[str, dict[str, Any]]:
        """By the name that a goal calls it."""
        found: dict[str, dict[str, Any]] = {}
        for file, data, strange in crafts.files(CRAFTS):
            craft = crafts.Craft(self, data)
            if data["name"] in found:
                craft.bad(f"there are two {data['name']!r}")
            found[data["name"]] = craft.made() | {"item": data["item"]}
            self.wrong += [f"crafts/{file.name}: {text}" for text in (*strange, *craft.wrong, *craft.left_out)]
        return found

    @cached_property
    def exchanges(self) -> dict[str, crafts.Exchange]:
        """By the name that a goal calls it."""
        found: dict[str, crafts.Exchange] = {}
        for file, data, strange in crafts.files(EXCHANGES, "exchange"):
            found[data["name"]] = exchange = crafts.Exchange(self, data)
            self.wrong += [f"exchanges/{file.name}: {text}" for text in (*strange, *exchange.wrong)]
        return found

    @cached_property
    def barters(self) -> dict[str, dict[int, tuple[dict[int, int], int]]]:
        return crafts.barters(self.src.rathena)

    def grounds(self, item: int, level: int) -> list[dict[str, Any]]:
        """The best places to hunt for a material, one for each kind of monster."""
        found: dict[int, dict[str, Any]] = {}
        for _, mob, place in sorted(crafts.grounds(self, item, level), reverse=True):
            found.setdefault(mob, {"monster": mob, "map": place})
        return [*found.values()][: crafts.MOST_PLACES]

    def ground(self, place: str, *mobs: int) -> dict[str, Any]:
        """As one of ``from`` in what is gathered."""
        world, here = self.src.tables.world, self.src.tables.world.spawns[place]
        others = {i for i, (count, *_) in here.items() if is_boss(world.mobs[i]) and not is_crowd(world.mobs[i], count)}
        others |= self.src.champions.get(place, set()) - {*mobs}
        return {
            "map": place,
            "map_name": self.src.map(place),
            "hunt": [self.src.tables.monster(world.mobs[mob]["AegisName"]) for mob in mobs],
            "bosses": sorted(others),
            "waypoints": self.src.tables.ground.points(place),
        }

    def hunt(self, item: int, place: str, mobs: list[int]) -> dict[str, Any]:
        """What it is like there: number, level, HP, attack, how many live there, and in how many of 10,000 kills it
        falls."""
        world = self.src.tables.world
        about = ((mob, world.mobs[mob]) for mob in mobs)
        rows = [
            [mob, row.get("Level", 1), *body_of(row), world.spawns[place][mob][0], self.chance(mob, item, place)]
            for mob, row in about
        ]
        if any(self.of_the_map(mob, item, place) for mob in mobs):
            # No drop rate of a server changes what a map gives (mob.cpp mob_dead, "map_drops").
            rows = [[*row, True] for row in rows]
        flat = {"flat": True} if place in self.flat else {}
        return {"map": place, "mobs": rows, "kills_h": self.kills_an_hour(place, {*mobs})} | flat

    def part(self, item: dict[str, Any]) -> dict[str, Any]:
        """A material: how many, the price of one, and the hunts for it."""
        hunts = [self.hunt(item["item"], place["map"], [mob for mob, _ in place["hunt"]]) for place in item["from"]]
        price = {"price": item["shop"]["price"]} if "shop" in item else {}
        return {"item": item["item"], "count": item["count"], **price, "hunts": hunts}

    def piece(self, item: int, number: int, where: str, steps: list[dict[str, Any]], zeny: int = 0) -> str:
        """Its name. The same hunt for two careers is one; another one at the same place gets a number."""
        usual = f"{self.src.item(item)}{f'第{number}件' if number > 1 else ''}（{where}）"
        for n in range(1, 100):
            name = usual if n == 1 else f"{usual[:-1]}之{n}）"
            row = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": zeny, "quests": [], "keep": []}
            row |= {"weapon": None, "piece": item, "steps": steps}
            if self.pieces.setdefault(name, row) == row:
                return name
        raise SystemExit(f"{usual}: too many ways")

    @cached_property
    def stalls(self) -> dict[int, list[tuple[int, tuple[Any, ...]]]]:
        """Item to (price, where): of all the shops that the server has, those with a menu too."""
        found: dict[int, list[tuple[int, tuple[Any, ...]]]] = {}
        scripts = map_npcs.npc_files(str(self.src.rathena), str(IMPORT))
        for at, sold in towns.collect(scripts, self.src.prices)[0].items():
            for item, price in sold.items():
                found.setdefault(item, []).append((price, at))
        return found

    def sellers(self, item: int) -> list[dict[str, Any]]:
        """The cheapest first. Only where one can walk to from a town that the free warper goes to."""
        rows, landing = [], self.src.tables.ground.landing
        for price, at in sorted(self.stalls.get(item, ()), key=lambda row: (row[0], str(row[1]))):
            near = self.src.near(at[0])
            town = next((name for name in near if name in landing), "")
            if town and (at[0] in landing or len(near) > 1):
                row = {"at": list(at[:3]), "price": price, "town": town, "near": near}
                rows.append(row | ({"menu": at[3]} if len(at) > 3 else {}))
        return rows

    def homes(self, mob: int) -> list[str]:
        landing = self.src.tables.ground.landing
        return sorted(name for name, here in self.src.tables.world.spawns.items() if mob in here and name in landing)

    def chance(self, mob: int, item: int, place: str = "") -> float:
        """In 10,000 kills. ``place``: with what it drops on that map alone."""
        drops = self.src.tables.world.mobs[mob].get("Drops") or ()
        own = sum(drop["Rate"] for drop in drops if self.src.item_ids.get(drop["Item"]) == item)
        return own or self.of_the_map(mob, item, place)

    def of_the_map(self, mob: int, item: int, place: str) -> float:
        return self.on_maps.get((place, str(self.src.tables.world.mobs[mob]["AegisName"])), {}).get(item, 0.0)

    @cached_property
    def on_maps(self) -> dict[tuple[str, str], dict[int, float]]:
        """What a monster drops on one map beside its own: map_drops.yml, whose rates are of 100,000. That is where the
        weapons of the illusion maps come from. ro_server reads it since 2026-12-29."""
        found: dict[tuple[str, str], dict[int, float]] = {}
        for row in body(self.src.rathena / "db/re/map_drops.yml"):
            for own in row.get("SpecificDrops") or ():
                into = found.setdefault((str(row["Map"]), str(own["Monster"])), {})
                for drop in own.get("Drops") or ():
                    if (item := self.src.item_ids.get(drop["Item"])) is not None:
                        into[item] = into.get(item, 0.0) + drop["Rate"] / 10
        return found

    def who_drops(self, item: int) -> str:
        """For whoever writes a file."""
        found = []
        for mob, row in self.src.tables.world.mobs.items():
            if (chance := self.chance(mob, item)) and (homes := self.homes(mob)):
                boss = " (a boss)" if is_boss(row) else ""
                found.append(f"{mob} level {row.get('Level', 1)}{boss} {chance / 100:g}% on {', '.join(homes[:4])}")
        landing, ids = (
            self.src.tables.ground.landing,
            {r["AegisName"]: m for m, r in self.src.tables.world.mobs.items()},
        )
        for (place, name), drops in self.on_maps.items():
            if (
                (chance := drops.get(item, 0.0))
                and place in landing
                and (mob := ids.get(name)) in self.src.tables.world.spawns[place]
            ):
                row = self.src.tables.world.mobs[mob]
                boss = " (a boss)" if is_boss(row) else ""
                found.append(f"{mob} level {row.get('Level', 1)}{boss} {chance / 100:g}% on {place} alone")
        return f"these do: {'; '.join(found)}" if found else "nobody that lives where one can go does"

    def kills_an_hour(self, place: str, mobs: set[int]) -> int:
        """One after the other, and no faster than they come back (rank_hunting_spots.judge)."""
        here, cells = self.src.tables.world.spawns[place], self.src.tables.world.maps[place][2]
        total = sum(here[mob][0] for mob in mobs)
        walk = max(0.0, 0.65 * math.sqrt(cells / total) - REACH / 2) * CELL_SEC
        each = walk + EXTRA_SEC + FIGHT_SEC + search_sec(cells / total, self.src.tables.ground.part(place)[1])
        back = sum(here[mob][0] / max(1.0, here[mob][1]) for mob in mobs)
        return round(3600 * min(1 / each, back))


def files(only: str = "") -> Iterator[tuple[Path, dict[str, Any]]]:
    for file in sorted(SOURCE.glob("*.yaml")):
        if not only or file.stem == only:
            yield file, yaml.safe_load(file.read_text(encoding="utf-8"))


def build(rathena: Path, tables: Path, only: str = "") -> tuple[dict[str, Any], list[str]]:
    book, careers, wrong = Book(Sources(rathena, tables)), [], []
    for file, data in files(only):
        career = Career(book, file.stem, data)
        careers.append(career.build())
        wrong += [f"{file.name}: {text}" for text in career.wrong]
    ores = []
    for file in sorted(ORES.glob("*.yaml")):
        found = Ore(book)
        ores.append(found.build(file.name, yaml.safe_load(file.read_text(encoding="utf-8"))))
        wrong += [f"ores/{text}" for text in found.wrong]
    penalty = next(
        row["LevelDifferences"] for row in body(rathena / "db/re/level_penalty.yml") if row["Type"] == "Drop"
    )
    # Also those that no career asks for yet.
    book.crafts, book.exchanges  # noqa: B018 - looked up for what is wrong in them
    wrong += book.wrong
    made = {"careers": careers, "pieces": [book.pieces[name] for name in sorted(book.pieces)]}
    return made | {"penalty": sorted([row["Difference"], row["Rate"]] for row in penalty), "ores": ores}, wrong


def render(made: Mapping[str, Any]) -> str:
    """A line for each goal, so that a change shows what was changed."""

    def line(value: Any) -> str:
        return json.dumps(value, ensure_ascii=False, separators=(",", ":"))

    careers = []
    for career in made["careers"]:
        head = line({key: value for key, value in career.items() if key != "goals"})[:-1]
        careers.append(head + ',"goals":[\n' + ",\n".join(map(line, career["goals"])) + "\n]}")
    pieces = ",\n".join(map(line, made["pieces"]))
    return (
        '{"careers":[\n'
        + ",\n".join(careers)
        + '\n],\n"pieces":[\n'
        + pieces
        + '\n],\n"penalty":'
        + line(made["penalty"])
        + ',\n"ores":[\n'
        + ",\n".join(map(line, made["ores"]))
        + "\n]}\n"
    )


def show(career: dict[str, Any], pieces: Mapping[str, Any]) -> None:
    places = {bit: name for name, bit in SLOTS.items()}
    print(f"{career['name']}: {'、'.join(career['styles']) or 'all styles'}")
    for goal in career["goals"]:
        worn = f"+{goal['refine']} " if goal.get("refine") else ""
        print(f"  {goal['from']:>3} {places[goal['slot']]:<15} {worn}{goal['name']} #{goal['item']}")
        for way in goal["get"]:
            print(f"        {way['kind']}: {_told(way, pieces)}")
        for way in goal.get("card_from", ()):
            print(f"        {goal['cards'][0][1]} x{len(goal['cards'])}: {_told(way, pieces)}, for each")


def _told(way: dict[str, Any], pieces: Mapping[str, Any]) -> str:
    if way["kind"] == "buy":
        shop = way["shops"][0]
        at = " ".join(map(str, shop["at"]))
        return f"{shop['price']:,} Zeny at {at} by way of {shop['town']} (up to {way['zeny']:,})"
    if way["kind"] == "drop":
        ground = pieces[way["piece"]]["steps"][0]["items"][0]["from"][0]
        return f"{_hunt_told(way, ground)} on average at rate 1 (given up after {way['most_ms'] / 3_600_000:g} h)"
    if "needs" not in way:
        return str(way.get("quest") or "")
    grounds = {item["item"]: item for step in pieces[way["piece"]]["steps"] for item in step.get("items", ())}
    skill = "a smith with skill {} level {}, ".format(*way["needs"]["skill"]) if "skill" in way["needs"] else ""
    rows = [f"{way['piece']}, {skill}{way['needs']['zeny']:,} Zeny and"]
    for part in way["needs"]["parts"]:
        if "quests" in part:
            rows.append(f"            {part['count']} #{part['item']}, from {'、'.join(part['quests'])}")
            continue
        item = grounds[part["item"]]
        rows.append(f"            {part['count']} {item['name']} #{part['item']}")
        if "price" in part:
            rows[-1] += f", {part['price']:,} Zeny each at {' '.join(map(str, item['shop']['at']))}"
        for hunt, ground in zip(part["hunts"], item["from"], strict=True):
            rows.append(f"                {_hunt_told(hunt, ground, part['count'])}")
    return "\n".join(rows)


def _hunt_told(hunt: dict[str, Any], ground: dict[str, Any], count: int = 1) -> str:
    chance = sum(row[4] * row[5] for row in hunt["mobs"]) / sum(row[4] for row in hunt["mobs"]) / 10_000
    hours = count / (chance * hunt["kills_h"]) if hunt["kills_h"] else math.inf
    names = "、".join(f"{name} ({row[1]})" for (_, name), row in zip(ground["hunt"], hunt["mobs"], strict=True))
    return (
        f"{names} on {hunt['map']} {ground['map_name']}: {100 * chance:g}%, about {hunt['kills_h']} kills an hour,"
        f" so {hours:.1f} h"
    )


def show_material(book: Book, item: str, level: str = "100") -> None:
    """For whoever writes a file of crafts/: where it can be had by somebody who fights monsters up to that level."""
    print(f"{item} {book.src.item(int(item))}")
    for shop in book.sellers(int(item))[:3]:
        print(f"  {shop['price']:,} Zeny at {' '.join(map(str, shop['at']))} by way of {shop['town']}")
    for place in book.grounds(int(item), int(level)):
        ground = book.ground(place["map"], place["monster"])
        print(f"  {_hunt_told(book.hunt(int(item), place['map'], [place['monster']]), ground)} for one")
    if not book.sellers(int(item)) and not book.grounds(int(item), int(level)):
        print(f"  {book.who_drops(int(item))}")


def find(book: Book, name: str, slot: str, low: str, high: str, kind: str = "") -> None:
    career = Career(book, name.lower(), {"career": name})
    # What anybody can wear from the beginning has no level at all.
    low = "0" if low == "1" else low
    for item, row in book.src.items.items():
        level, places = row.get("EquipLevelMin", 0), _places(row)
        if row.get("Type") not in ("Weapon", "Armor") or not places & SLOTS[slot] or not int(low) <= level <= int(high):
            continue
        if (kind and row.get("SubType") != kind) or not career.jobs(row):
            continue
        ways = [f"{shop['price']:,} Zeny at {' '.join(map(str, shop['at']))}" for shop in book.sellers(item)[:1]]
        ways += [told] if (told := book.who_drops(item)).startswith("these") else []
        ways += [course for course, gifts in book.courses.items() if item in gifts][:1]
        if ways:
            power = f"attack {row.get('Attack', 0)}/{row.get('MagicAttack', 0)}" if row["Type"] == "Weapon" else ""
            power = power or f"defence {row.get('Defense', 0)}"
            print(
                f"{item} {book.src.item(item)}: from {level}, {power}, {row.get('Slots', 0)} holes; {'; '.join(ways)}"
            )


def main() -> int:
    watch()
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--tables", type=Path, required=True, help="the folder with agent_catalog.tsv")
    parser.add_argument("--check", action="store_true", help="write nothing; fail when the file is not up to date")
    parser.add_argument("--show", metavar="CAREER", help="print the goals of one file, and write nothing")
    parser.add_argument(
        "--find", nargs="+", metavar="WHAT", help="career, slot, from and to which level, kind of weapon"
    )
    parser.add_argument("--material", nargs="+", metavar="WHAT", help="item, and up to which level of monsters")
    args = parser.parse_args()
    if args.material:
        show_material(Book(Sources(args.rathena, args.tables)), *args.material)
        return 0
    if args.find:
        find(Book(Sources(args.rathena, args.tables)), *args.find)
        return 0
    made, wrong = build(args.rathena, args.tables, args.show or "")
    for line in wrong:
        print("wrong:", line, file=sys.stderr)
    if args.show:
        for career in made["careers"]:
            show(career, {piece["name"]: piece for piece in made["pieces"]})
    if wrong or args.show:
        return int(bool(wrong))
    text = render(made)
    goals = sum(len(career["goals"]) for career in made["careers"])
    done = f"{len(made['careers'])} careers, {goals} goals, {len(text.encode()) // 1024} KiB"
    return finish({OUT: text}, args.rathena, args.check, done)


if __name__ == "__main__":
    sys.exit(main())
