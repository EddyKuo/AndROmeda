"""The monsters and maps as rules/grounds.py of ro_agent wants them, read from rAthena: what a kind of monster takes and
gives, how hard it strikes with its skills counted in, and what a shop pays for what it drops.

Used by build_agent_grounds.py (which writes them down) and fit_agent_grounds.py (which holds them against recordings).
Only numbers are taken over.
"""

from __future__ import annotations

import functools
import json
from collections.abc import Mapping
from pathlib import Path
from typing import Any

import yaml
from agent_items import items, numbers, pays
from build_agent_exp_quests import CROWD
from build_agent_routes import BORN, LEAST_GROUND, SOURCE, TOP_LEVEL, Tables
from rank_hunting_spots import AGGRESSIVE, ROOT, is_boss, is_plant

from ro_agent.rules.grounds import Book, Foe, Ground

PRESETS = ROOT / "ro_agent" / "presets"
#: Kinds of monster AI that come to the help of their own (mob.hpp MD_ASSIST).
HELPERS = {"03", "07", "13"}
#: What falls less often than once in 200 kills is not named among the main things that are sold.
RARE = 50
#: Rarer than once in 2,000 kills: luck, and not reckoned.
LUCK = 5
#: Damage skills of monsters: one of our strength (a blow, or a spell) in percent at a level, and how many hits.
#: rathena src/map/skills/*, calculateSkillRatio; db/re/skill_db.yml HitCount. Read 2026-12-29.
BLOWS: dict[str, tuple[float, float, float]] = {
    # Name: percent at level 0, more for each level, hits.
    **{
        f"NPC_{name}ATTACK": (0, 100, 1)
        for name in ("WATER", "GROUND", "FIRE", "WIND", "POISON", "HOLY", "DARKNESS", "TELEKINESIS", "UNDEAD", "RANDOM")
    },
    **{
        f"NPC_{name}": (100, 0, 1)
        for name in (
            "STUNATTACK", "CURSEATTACK", "BLINDATTACK", "SILENCEATTACK", "SLEEPATTACK", "PETRIFYATTACK", "BLEEDING",
            "CRITICALWOUND", "GUIDEDATTACK", "RANGEATTACK", "SPLASHATTACK", "POISON", "MENTALBREAKER", "ARMORBRAKE",
            "SHIELDBRAKE", "HELMBRAKE", "WEAPONBRAKER",
        )
    },
    # A critical blow: nothing misses, and 40 % more.
    "NPC_CRITICALSLASH": (140, 0, 1),
    "NPC_PIERCINGATT": (75, 0, 1),
    "NPC_COMBOATTACK": (100, 25, 1),
    "NPC_BLOODDRAIN": (0, 100, 1),
    "NPC_PULSESTRIKE": (0, 100, 1),
    "NPC_HELLJUDGEMENT": (0, 100, 1),
    "NPC_VAMPIRE_GIFT": (0, 100, 1),
    "NPC_DARKBREATH": (0, 100, 1),
    "NPC_DARKCROSS": (100, 35, 1),
    "AS_SONICBLOW": (200, 100, 1),
    "SM_BASH": (100, 30, 1),
    "SM_MAGNUM": (100, 20, 1),
    "KN_BRANDISHSPEAR": (100, 20, 1),
    "KN_PIERCE": (100, 10, 2),
    "KN_SPEARSTAB": (100, 20, 1),
    "LK_SPIRALPIERCE": (150, 50, 1),
    "MC_MAMMONITE": (100, 50, 1),
    "AC_DOUBLE": (90, 10, 2),
    "AC_SHOWER": (75, 5, 1),
    "AC_CHARGEARROW": (150, 0, 1),
    "TF_SPRINKLESAND": (130, 0, 1),
    "CR_HOLYCROSS": (100, 35, 1),
    "CR_SHIELDCHARGE": (100, 20, 1),
    "AS_GRIMTOOTH": (100, 20, 1),
}  # fmt: skip
SPELLS: dict[str, tuple[float, float, float]] = {
    # Percent at level 0, more for each level; hits at level 1 more for each level: the third number says how many hits
    # a level brings, 0: one in all.
    "MG_FIREBOLT": (100, 0, 1),
    "MG_COLDBOLT": (100, 0, 1),
    "MG_LIGHTNINGBOLT": (100, 0, 1),
    "MG_SOULSTRIKE": (100, 0, 0.5),
    "NPC_DARKSTRIKE": (100, 0, 0.5),
    "MG_FIREBALL": (140, 20, 0),
    "MG_FROSTDIVER": (100, 10, 0),
    "MG_THUNDERSTORM": (80, 0, 1),
    "MG_NAPALMBEAT": (70, 10, 0),
    "AL_HOLYLIGHT": (125, 0, 0),
    "WZ_EARTHSPIKE": (100, 0, 1),
    "WZ_HEAVENDRIVE": (125, 0, 1),
    "WZ_FROSTNOVA": (67, 7, 0),
    "WZ_JUPITEL": (100, 0, 1.2),
    "WZ_WATERBALL": (300, 90, 0),
    "WZ_METEOR": (250, 0, 0.5),
    "WZ_STORMGUST": (100, 40, 0),
    "WZ_VERMILION": (100, 20, 0),
    "NPC_DARKTHUNDER": (100, 0, 1.2),
    "NPC_ENERGYDRAIN": (100, 100, 0),
    "NPC_EARTHQUAKE": (300, 100, 0),
    "NPC_GRANDDARKNESS": (100, 40, 0),
    "NPC_PSYCHIC_WAVE": (0, 500, 0),
}
#: So many blows a skill can take the place of.
MOST_IN_SKILLS = 0.8
#: Of the spells that a blow breaks off so many come to their end: we are at it, and hit it all the time. Without it the
#: otters' water balls were nearly all that a character of 99 lost there, and it lost a quarter of that (152i).
BROKEN_OFF = 0.3


class Nature:
    def __init__(self, rathena: Path, tables: Path) -> None:
        self.rathena, self.tables = rathena, Tables(rathena, tables)
        self.world = self.tables.world
        rows = items(rathena)
        ids = numbers(rows)
        self.pays = {name: pays(rows[number]) for name, number in ids.items()}
        self.weight = {name: int(rows[number].get("Weight", 0)) for name, number in ids.items()}
        self.ids = ids
        self.skills: dict[int, list[tuple[str, int, float, float]]] = {}
        self.broken: set[tuple[int, str]] = set()
        for line in (rathena / "db/re/mob_skill_db.txt").read_text(encoding="utf-8").splitlines():
            c = line.split(",")
            if line.startswith("//") or len(c) < 11 or not c[0].strip().isdigit():
                continue
            # What it does with little HP left, or when it is hurt, is left out.
            if c[2] in ("attack", "angry", "berserk") and c[10].strip() in ("always", ""):
                name = c[1].split("@")[-1]
                self.skills.setdefault(int(c[0]), []).append((name, int(c[4]), int(c[5]) / 10_000, int(c[7]) / 1000))
                if name in SPELLS and int(c[6]) >= 500 and c[8].strip() == "yes":
                    self.broken.add((int(c[0]), name))
        self.known = self.book()

    def name(self, mob: int) -> str:
        return self.tables.names.get(("mob", str(mob))) or str(self.world.mobs[mob]["Name"])

    def sold_on(self, place: str) -> list[list[Any]]:
        """What most of the money there comes from, with what a shop pays for one."""
        worth: dict[str, float] = {}
        for mob, count, _ in self.known.grounds[place].foes:
            for drop in self.world.mobs[mob].get("Drops") or []:
                if drop["Item"] in self.ids and drop["Rate"] >= RARE:
                    gain = count * min(1.0, drop["Rate"] / 10_000) * self.pays[drop["Item"]]
                    worth[drop["Item"]] = worth.get(drop["Item"], 0.0) + gain
        best = sorted(worth, key=lambda name: (-worth[name], name))[:3]
        return [[self.ids[name], self.item(self.ids[name]), self.pays[name]] for name in best]

    def title(self, place: str) -> str:
        return self.tables.names.get(("map", place)) or place

    def item(self, number: int) -> str:
        return self.tables.names.get(("item", str(number))) or str(number)

    def strikes(self, mob: Mapping[str, Any]) -> tuple[float, float]:
        """Of one attack of it, on the average: in plain blows, and in spells of its whole magic attack."""
        every = max(0.5, (mob.get("AttackDelay", 0) or 1500) / 1000)
        plain, blows, spells = 1.0, 0.0, 0.0
        for name, level, chance, pause in self.skills.get(mob["Id"], ()):
            if name not in BLOWS and name not in SPELLS:
                continue
            share = min(chance, every / max(every, pause), max(0.0, plain - (1 - MOST_IN_SKILLS)))
            plain -= share
            if name in BLOWS:
                base, more, hits = BLOWS[name]
                blows += share * (base + more * level) / 100 * hits
            else:
                base, more, each = SPELLS[name]
                ends = BROKEN_OFF if (mob["Id"], name) in self.broken else 1.0
                spells += share * ends * (base + more * level) / 100 * max(1.0, each * level)
        return plain + blows, spells

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def foe(self, number: int) -> Foe:
        mob = self.world.mobs[number]
        level, ai = mob.get("Level", 1), str(mob.get("Ai", 6)).zfill(2)
        blows, spells = self.strikes(mob)
        worth: dict[str, float] = {}
        weight = 0.0
        for drop in mob.get("Drops") or []:
            if drop["Rate"] < LUCK or drop["Item"] not in self.ids:
                continue
            chance = min(1.0, drop["Rate"] / 10_000)
            worth[drop["Item"]] = worth.get(drop["Item"], 0.0) + chance * self.pays[drop["Item"]]
            weight += chance * self.weight[drop["Item"]]
        return Foe(
            number, level, mob["Hp"], mob.get("Defense", 0), mob.get("MagicDefense", 0),
            mob.get("Element", "Neutral"), mob.get("ElementLevel", 1),
            mob.get("Attack", 0) + level + mob.get("Str", 1), mob.get("Attack2", 0) + level + mob.get("Int", 1),
            round(blows, 2), round(spells, 2), round(max(0.5, (mob.get("AttackDelay", 0) or 1500) / 1000), 2),
            round((mob.get("WalkSpeed", 0) or 200) / 1000, 2), level + mob.get("Dex", 1) + 150,
            mob.get("AttackRange", 1), ai in AGGRESSIVE, ai in HELPERS, mob.get("BaseExp", 0), mob.get("JobExp", 0),
            round(sum(worth.values()), 1), round(weight, 1),
        )  # fmt: skip

    def ground(self, name: str) -> Ground | None:
        world, land = self.world, self.tables.ground
        here = world.spawns.get(name, {})
        if name not in world.maps or name not in land.landing or (name not in BORN and land.part(name)[1] < LEAST_GROUND):
            # Of some maps the free warper reaches a corner only. The routes leave them out too.
            return None
        foes = [
            (i, count, back)
            for i, (count, back) in sorted(here.items())
            if count and "Hp" in world.mobs[i] and not alone(world.mobs[i], count) and not is_plant(world.mobs[i])
            and i not in self.tables.never
        ]  # fmt: skip
        if not foes:
            return None
        return Ground(
            name, world.maps[name][2], world.least_level(name), name in world.flat, tuple(foes),
            tuple(i for i, (count, _) in here.items() if alone(world.mobs[i], count)),
        )  # fmt: skip

    def book(self) -> Book:
        """Every map that ro-agent can get to by itself."""
        places = sorted((self.world.by_warper | {"lasa_fild01"}) & self.world.spawns.keys())
        grounds = {name: ground for name in places if (ground := self.ground(name)) is not None}
        kinds = sorted({mob for ground in grounds.values() for mob, _, _ in ground.foes})
        elements = {
            (attack, defence, level): int(rate)
            for level, row in self.world.elements.items()
            for attack, rates in row.items()
            if isinstance(rates, dict)
            for defence, rate in rates.items()
            if int(rate) != 100
        }
        penalty = {kind: tuple((int(d), int(r)) for d, r in self.world.penalty[name]) for kind, name in PENALTIES.items()}
        return Book(grounds, {mob: self.foe(mob) for mob in kinds}, elements, penalty)


PENALTIES = {"exp": "Exp", "drop": "Drop"}


def alone(mob: Any, count: int) -> bool:
    """A boss that one flees. Of the Owl Dukes there are eighty in the Thanatos Tower: those are met and fought as
    everything else is (seen live: eleven at once)."""
    return is_boss(mob) and ("MvpExp" in mob or count < CROWD)


@functools.cache
def solo_routes() -> list[dict[str, Any]]:
    """The routes for one alone, as they are written."""
    return [
        route
        for file in sorted(SOURCE.glob("*.yaml"))
        for route in yaml.safe_load(file.read_text(encoding="utf-8")).get("routes", ())
        if route["mode"] == "solo"
    ]


def presets(name: str) -> Any:
    return json.loads((PRESETS / name).read_text(encoding="utf-8"))


__all__ = ["TOP_LEVEL", "Nature", "presets", "solo_routes"]
