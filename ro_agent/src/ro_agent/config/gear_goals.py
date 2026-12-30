"""Which gear each career wants at which level, and how to come by it: presets/gear_goals.json, made by
tools/datagen/build_agent_gear_goals.py from ro_agent/gear_goals/*.yaml. ``items.gear.goals`` turns them on (265 §5.19).

Which goal is next, and which of its ways is taken, is for behavior/town/gear_goals.py.
"""

from __future__ import annotations

import json
from collections.abc import Container, Mapping
from dataclasses import dataclass, field, replace
from functools import lru_cache
from pathlib import Path
from typing import Any

from ro_agent.config.job_quests import JobQuest, Shop, from_data
from ro_agent.rules import job_tree

NAME = "gear_goals.json"
LABEL = f"presets/{NAME}"
# The places of gear as the bag has them (EQP_* of rAthena), by their name in the files.
SLOTS: Mapping[str, int] = {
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


@dataclass(frozen=True, slots=True)
class Prey:
    mob: int
    level: int
    hp: int
    # Before our defence.
    attack: int
    # So many live on the map.
    count: int
    # In so many of 10,000 kills it falls, at the rates of the original game.
    chance: float
    # The map gives it, not the monster: the drop rate of the server does not change that.
    fixed: bool = False


@dataclass(frozen=True, slots=True, kw_only=True)
class Hunt:
    map: str
    prey: tuple[Prey, ...]
    # Estimated by the generator, for somebody who kills each with a few blows.
    kills_h: int
    # Given up after so long. 0: the file of the goal says nothing about it.
    most_ms: int = 0
    # The difference of level cuts nothing there.
    flat: bool = False


@dataclass(frozen=True, slots=True, kw_only=True)
class Part:
    """A material."""

    item: int
    count: int
    # What a shop takes for one; 0: none has it.
    price: int = 0
    # The places to hunt for it, the best first.
    hunts: tuple[Hunt, ...] = ()
    # Neither sold nor found: the quests that give it (Chain.brings), what comes before one of them too.
    quests: tuple[str, ...] = ()


@dataclass(frozen=True, slots=True, kw_only=True)
class Needs:
    """What somebody makes it from."""

    # His fee, without the materials.
    zeny: int = 0
    parts: tuple[Part, ...] = ()
    # He does it only for these; empty: for everybody.
    jobs: frozenset[int] = frozenset()
    # Forged by ourselves: the skill and its level.
    skill: tuple[int, int] = (0, 0)


@dataclass(frozen=True, slots=True, kw_only=True)
class Way:
    # buy, drop, quest, craft, forge, barter
    kind: str
    # From this Base level on; 0: from where the goal begins.
    level: int = 0
    # Of buying: up to which price, and who sells it, the cheapest first.
    zeny: int = 0
    shops: tuple[Shop, ...] = ()
    # Of a hunt, and of what somebody makes: the name of what is done for it (GearGoals.pieces).
    piece: str = ""
    hunt: Hunt | None = None
    needs: Needs | None = None
    # The name of the course that gives it.
    quest: str = ""
    # Of a hunt for ore: what falls there, and how many of them the dealer takes for one of the ore.
    gives: tuple[int, int] | None = None


@dataclass(frozen=True, slots=True, kw_only=True)
class Goal:
    # From this Base level on it is wanted, and up to that one (0: until another one takes its place).
    level: int
    until: int = 0
    # The place that it is meant for, and all of those that it takes.
    slot: int
    slots: int
    item: int
    name: str
    # From which Base level on it can be worn, and up to which (0: no end), and by whom.
    worn_from: int = 0
    worn_until: int = 0
    jobs: frozenset[int] = frozenset()
    weapon: bool = False
    holes: int = 0
    refine: int = 0
    # Refined less than this it stays in the bag, and what was worn before stays on.
    wear_at: int = 0
    # Item and name.
    cards: tuple[tuple[int, str], ...] = ()
    # Only for these; empty: for all that the career has.
    styles: tuple[str, ...] = ()
    ways: tuple[Way, ...] = ()
    # Where the first of the cards is hunted for. Empty: it only goes in if we come by it.
    card_ways: tuple[Way, ...] = ()


@dataclass(frozen=True, slots=True, kw_only=True)
class Career:
    # The fourth job.
    name: str
    # Itself and all that comes before it, the novice too.
    ids: frozenset[int]
    styles: tuple[str, ...]
    goals: tuple[Goal, ...]
    # As read, for a snapshot.
    data: Mapping[str, Any] = field(default_factory=dict, repr=False, compare=False)

    def is_for(self, goal: Goal, style: str) -> bool:
        """``style`` empty: nobody has said how this one fights (no ``build``). Then what the whole list is for is taken
        for ours too, but not what is only for some of it."""
        if not style:
            return not goal.styles
        wanted = goal.styles or self.styles
        return not wanted or style in wanted


@dataclass(frozen=True, slots=True)
class GearGoals:
    careers: Mapping[str, Career] = field(default_factory=dict)
    # Hunts for a piece and the ways to have one made, by name: the engine of the job quests does them.
    pieces: Mapping[str, JobQuest] = field(default_factory=dict)
    # Level of the monster less ours, to what is left of the chance that something falls, in percent; the lowest first
    # (rathena db/re/level_penalty.yml).
    penalty: tuple[tuple[int, int], ...] = ()
    # Ore for the smith, to the hunts for it: for what is no good before it is refined.
    ores: Mapping[int, tuple[Way, ...]] = field(default_factory=dict)
    # As read, for a snapshot.
    ore_data: tuple[Mapping[str, Any], ...] = field(default=(), repr=False, compare=False)

    @property
    def courses(self) -> frozenset[str]:
        """Those that give a piece, or what one is paid with."""
        ways = [way for career in self.careers.values() for goal in career.goals for way in goal.ways]
        parts = (part for way in ways if way.needs is not None for part in way.needs.parts)
        return frozenset({*(way.quest for way in ways if way.quest), *(name for part in parts for name in part.quests)})

    def share(self, difference: int) -> float:
        """From 3 levels up the next lower step counts, below that the next higher (rathena mob.cpp)."""
        best = 100
        for step, rate in self.penalty:
            if 0 < step <= difference:
                best = rate
            elif difference <= step < 0:
                return rate / 100
        return best / 100

    def only(self, names: Container[str]) -> GearGoals:
        """These careers, and what is done for them."""
        careers = {name: career for name, career in self.careers.items() if name in names}
        goals = [goal for career in careers.values() for goal in career.goals]
        used = {way.piece for goal in goals for way in (*goal.ways, *goal.card_ways)}
        ores = self.ores if any(goal.wear_at for goal in goals) else {}
        used |= {way.piece for ways in ores.values() for way in ways}
        pieces = {name: piece for name, piece in self.pieces.items() if name in used}
        return replace(self, careers=careers, pieces=pieces, ores=ores, ore_data=self.ore_data if ores else ())

    def to_data(self) -> dict[str, Any]:
        return {
            "careers": [career.data for career in self.careers.values()],
            "pieces": [piece.data for piece in self.pieces.values()],
            "penalty": [list(row) for row in self.penalty],
            "ores": list(self.ore_data),
        }

    @classmethod
    def from_data(cls, data: Mapping[str, Any]) -> GearGoals:
        careers = (career_from(row) for row in data["careers"])
        return cls(
            {career.name: career for career in careers},
            {piece.name: piece for piece in map(from_data, data["pieces"])},
            tuple((a, b) for a, b in data["penalty"]),
            {row["item"]: tuple(map(_way, row["get"])) for row in data.get("ores", ())},
            tuple(data.get("ores", ())),
        )


@lru_cache(maxsize=4)
def read(presets: Path) -> GearGoals:
    file = presets / NAME
    return GearGoals.from_data(json.loads(file.read_text(encoding="utf-8"))) if file.is_file() else GearGoals()


def career_from(row: Mapping[str, Any]) -> Career:
    return Career(
        name=job_tree.official(row["name"]),
        ids=frozenset(row["ids"]),
        styles=tuple(row["styles"]),
        goals=tuple(_goal(goal) for goal in row["goals"]),
        data=row,
    )


def _goal(row: Mapping[str, Any]) -> Goal:
    return Goal(
        level=row["from"],
        until=row.get("until", 0),
        slot=row["slot"],
        slots=row["slots"],
        item=row["item"],
        name=row["name"],
        worn_from=row["level"],
        worn_until=row.get("top", 0),
        jobs=frozenset(row["jobs"]),
        weapon=row.get("weapon", False),
        holes=row.get("holes", 0),
        refine=row.get("refine", 0),
        wear_at=row.get("wear_at", 0),
        cards=tuple((card, name) for card, name in row.get("cards", ())),
        styles=tuple(row.get("styles", ())),
        ways=tuple(_way(way) for way in row["get"]),
        card_ways=tuple(_way(way) for way in row.get("card_from", ())),
    )


def _way(row: Mapping[str, Any]) -> Way:
    return Way(
        kind=row["kind"],
        level=row.get("from", 0),
        zeny=row.get("zeny", 0),
        shops=tuple(_shop(shop) for shop in row.get("shops", ())),
        piece=row.get("piece", ""),
        hunt=_hunt(row) if row["kind"] == "drop" else None,
        needs=_needs(row["needs"]) if "needs" in row else None,
        quest=row.get("quest", ""),
        gives=tuple(row["gives"]) if "gives" in row else None,
    )


def _shop(row: Mapping[str, Any]) -> Shop:
    place, x, y = row["at"]
    near = tuple(row["near"])
    return Shop(map=place, x=x, y=y, price=row["price"], town=row["town"], near=near, menu=row.get("menu", 0))


def _hunt(row: Mapping[str, Any]) -> Hunt:
    return Hunt(
        map=row["map"],
        prey=tuple(Prey(*prey) for prey in row["mobs"]),
        kills_h=row["kills_h"],
        most_ms=row.get("most_ms", 0),
        flat=row.get("flat", False),
    )


def _needs(row: Mapping[str, Any]) -> Needs:
    return Needs(
        zeny=row["zeny"],
        parts=tuple(
            Part(
                item=p["item"],
                count=p["count"],
                price=p.get("price", 0),
                hunts=tuple(map(_hunt, p["hunts"])),
                quests=tuple(p.get("quests", ())),
            )
            for p in row["parts"]
        ),
        jobs=frozenset(row.get("jobs", ())),
        skill=tuple(row.get("skill", (0, 0))),
    )
