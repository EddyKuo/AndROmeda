"""The normal character of a route at a level: status points as its build spends them, what the shops sell to wear, HP as
rathena reckons them, and the damage a second that the route assumes (ro_agent/routes: ``dps``).

Used by build_agent_grounds.py and fit_agent_grounds.py.
"""

from __future__ import annotations

import functools
import math
from dataclasses import replace
from pathlib import Path
from typing import Any

from build_agent_builds import jobs_of
from compare_agent_routes import FOURTH, THIRD, Life, fits
from ground_nature import PRESETS, Nature, presets, solo_routes
from listed_weapons import Held, Rack
from rank_hunting_spots import body

from ro_agent.rules.gear_table import GEAR, LINE_OF
from ro_agent.rules.grounds import Fighter, attack_of
from ro_agent.rules.potions import FEEBLE, KINDS, Drinker

#: Styles whose damage is magic.
MAGIC = ("火", "冰雷", "念力", "元素", "魔法", "忍術", "驅魔", "soul_", "summoner_support")
#: Those that have a spell for each of the elements.
CHOOSES = {"火": ("Fire", "Water", "Wind"), "冰雷": ("Water", "Wind"), "元素": ("Fire", "Water", "Wind", "Earth")}
#: Levels at which a new job brings new skills: the second, the third, the fourth.
CHANGES = (1, 45, 99, 200)
ARROWS = ("Neutral", "Fire", "Water", "Wind", "Earth", "Holy", "Poison", "Dark")
#: Defence of what one wears, as a share of the best that shops have for the line, by level: money comes slowly. Held
#: against what the well equipped ones of the recordings wore (152 §3).
WORN_SHARE = ((1, 0.10), (12, 0.25), (30, 0.40), (60, 0.50), (80, 0.60), (99, 0.75), (130, 0.90), (200, 1.0))
#: The refine level of the four pieces: +0, from 60 on +4 (safe), from 99 on +7 (docs/1-guide/12-agent-leveling).
REFINED = ((1, 0), (60, 4), (99, 7))
#: Which line of presets/gear.json dresses a family of routes.
LINES = {
    "Swordman": "劍士", "Mage": "魔法師", "Archer": "弓箭手", "Acolyte": "服事", "Merchant": "商人", "Thief": "盜賊",
    "Taekwon": "跆拳少年", "Ninja": "忍者", "Gunslinger": "槍手", "SuperNovice": "超級初學者", "Novice": "初學者",
    "Summoner": "初學者", "Knight": "劍士", "Crusader": "劍士", "Wizard": "魔法師", "Sage": "魔法師", "Priest": "服事",
    "Monk": "服事", "Blacksmith": "商人", "Alchemist": "商人", "Assassin": "盜賊", "Rogue": "盜賊", "Hunter": "弓箭手",
    "Bard": "弓箭手", "Dancer": "弓箭手", "SoulLinker": "跆拳少年", "StarGladiator": "跆拳少年",
    "KagerouOboro": "忍者", "Rebellion": "槍手", "Spirit_Handler": "初學者",
}  # fmt: skip


#: Shots a second while fighting.
SHOTS_SEC = 1.5
#: Of what one can carry so much is potions on the way out, and so much is free for loot until 65 % are full
#: (models.py return_weight_pct); the rest is arrows and what one wears.
IN_BOTTLES, FOR_LOOT = 0.15, 0.40
#: Part of the time that one stands still: HP come back only then.
STANDS = 0.5
#: What a death takes of the experience that the next Base level needs (rathena conf/battle/exp.conf
#: death_penalty_base); novices lose nothing.
DEATH_TAKES = 0.01
#: Overcharge 10: 24 % (rathena pc.cpp pc_modifysellvalue).
OVERCHARGE = 1.24
#: The damage that was measured, as a share of what the routes assume, by level (fit_agent_grounds.py; 152 §4). From 190 on
#: a monster has 400,000 HP and more, and it is the SP that end: there it is reckoned back from how many fell on a map
#: (docs/2-dev/28-agent-testing/results/careers-final.md §4.2, §4.3), the middle one of all that were seen.
MEASURED = ((1, 1.5), (45, 1.0), (90, 0.6), (130, 1.9), (190, 1.8), (200, 1.8), (210, 3.7))
#: Routes whose skills have Steal in them: a second roll of the drops, once for each monster. Live, 2026-12-29 at
#: pay_dun00 with 40 DEX: 9 of 19 tries, up to three for each monster.
STEAL, STOLEN = {"katar", "burst", "dual", "breaker", "rogue_dagger"}, 1.4
#: Those with Turn Undead: a second to cast, three until the next skill goes.
TURN, TURN_SEC = {"acolyte_battle", "acolyte_exorcist"}, 4.0
#: Routes with four stays and more in one band; from 190 on those that were seen for five minutes. Who was seen at 200 only
#: has the same share from 210 on, for nobody knows better; from 190 on only where it is a low one, for without the skills
#: of the fourth job nobody was stronger.
MEASURED_OF: dict[str, dict[int, float]] = {
    "acolyte_battle": {130: 0.65, 190: 0.65, 200: 1.1, 210: 1.1},
    "acolyte_exorcist": {45: 1.75, 90: 0.85},
    "bow": {45: 0.75, 90: 0.22, 190: 0.7, 200: 0.7, 210: 1.1},
    "bow_shower": {200: 11.6, 210: 11.6},
    "burst": {190: 0.49, 200: 0.49, 210: 0.49},
    "crusader_spear": {90: 0.5},
    "dual": {190: 0.19, 200: 0.19, 210: 0.19},
    "falcon": {190: 0.12, 200: 0.12, 210: 0.12},
    "gunslinger_gatling": {200: 30.9, 210: 30.9},
    "gunslinger_revolver": {130: 5.0, 190: 5.0, 200: 18.3, 210: 18.3},
    "katar": {90: 0.18, 190: 0.32, 200: 0.32, 210: 0.32},
    "knight_spear": {90: 0.34},
    "knight_twohand": {45: 0.72, 90: 0.55, 130: 2.0, 190: 2.0, 200: 3.5, 210: 25.0},
    "mage_fire": {45: 0.5, 90: 0.17, 210: 3.6},
    "mage_soul": {210: 5.7},
    "monk_combo": {90: 1.45, 130: 4.7, 190: 1.8, 200: 1.8, 210: 1.8},
    "ninja_melee": {200: 12.3, 210: 12.3},
    "ninja_throw": {90: 0.35, 130: 0.85},
    "ninja_throw_4th": {200: 6.8, 210: 6.8},
    "novice": {1: 1.2, 45: 0.87},
    "rogue_bow": {190: 1.5, 200: 1.5, 210: 1.5},
    "rogue_dagger": {90: 0.63, 200: 4.8, 210: 4.8},
    "rogue_magic": {200: 2.4, 210: 2.4},
    "sage_elemental": {90: 0.4, 210: 2.0},
    "sage_fist": {210: 3.7},
    "smith_axe": {45: 1.2, 90: 1.3, 130: 3.5},
    "song": {90: 0.72, 130: 1.0, 210: 9.6},
    "song_sonic": {200: 41.0, 210: 41.0},
    "song_support": {210: 0.38},
    "soul_magic": {130: 2.2},
    "summoner_magic": {130: 2.2},
    "super_novice_melee": {130: 2.15},
    "taekwon_sun": {130: 2.0},
    "trap": {210: 4.7},
}


def measured(key: str, level: int) -> float:
    low, share = [row for row in MEASURED if row[0] <= level][-1]
    return MEASURED_OF.get(key, {}).get(low, share)


def between(table: tuple[tuple[int, float], ...], level: int) -> float:
    """What the table says at the level, straight lines between its rows."""
    if level <= table[0][0]:
        return table[0][1]
    for (low, a), (high, b) in zip(table, table[1:], strict=False):
        if level <= high:
            return a + (b - a) * (level - low) / (high - low)
    return table[-1][1]


def reached(table: tuple[tuple[int, int], ...], level: int) -> int:
    return [value for low, value in table if low <= level][-1]


def turned(level: int, stats: dict[str, int]) -> float:
    """rathena battle.cpp PR_TURNUNDEAD at level 10: the chance that one cast ends an undead with half of its HP."""
    return min(0.7, (100 + stats["luk"] + stats["int"] + level) / 1000 + 0.15)


def is_magic(route: dict[str, Any]) -> bool:
    text = str(route["styles"]) + route["key"]
    return any(word in text for word in MAGIC)


def step_at(route: dict[str, Any], level: int) -> dict[str, Any]:
    steps = route["steps"]
    if level < steps[0]["levels"][0]:
        return dict(steps[0])
    return dict(next((s for s in steps if s["levels"][0] <= level < s["levels"][1]), steps[-1]))


def dps_at(route: dict[str, Any], level: int) -> float:
    """The routes say one number for a step: here it grows evenly in between, but never into the next job."""
    low = max(at for at in CHANGES if at <= level)
    high = min((at for at in CHANGES if at > level), default=1000)
    points = [
        ((max(low, s["levels"][0]) + min(high, s["levels"][1], s["levels"][0] + 40)) / 2, float(s["dps"]))
        for s in route["steps"]
        if s["levels"][0] < high and s["levels"][1] > low
    ]
    if not points:
        return float(step_at(route, level)["dps"])
    if level <= points[0][0]:
        return points[0][1]
    for (at, a), (then, b) in zip(points, points[1:], strict=False):
        if level <= then:
            return math.exp(math.log(a) + (math.log(b) - math.log(a)) * (level - at) / (then - at))
    return points[-1][1]


class Normal:
    """Who follows a route as it is meant."""

    def __init__(self, rathena: Path, nature: Nature) -> None:
        self.life, self.numbers, self.nature = Life(rathena), jobs_of(rathena), nature
        self.asks: dict[int, int] = {}
        for town in presets("towns.json").values():
            for shop in town["shops"].values():
                self.asks |= {int(item): price for item, price in shop.items()}
        self.carries: dict[str, int] = {}
        for row in body(rathena / "db/re/job_stats.yml"):
            if "MaxWeight" in row:
                self.carries |= {job.lower(): row["MaxWeight"] for job in row["Jobs"]}
        self.needs: dict[str, dict[int, int]] = {}
        for row in body(rathena / "db/re/job_exp.yml"):
            if "BaseExp" in row:
                needs = {entry["Level"]: entry["Exp"] for entry in row["BaseExp"]}
                self.needs |= {job.lower(): needs for job in row["Jobs"]}
        self.points = {row["Level"]: int(row["Points"]) for row in body(rathena / "db/re/statpoint.yml")}
        self.routes = {route["key"]: route for route in solo_routes()}
        self.by_name = {route["name"]: route for route in self.routes.values()}
        self.styles: dict[tuple[int, str], list[list[Any]]] = {}
        self.first: dict[int, list[list[Any]]] = {}
        for row in presets("builds.json")["jobs"]:
            for style in row["styles"]:
                for job in row["ids"]:
                    self.styles[job, style[1]] = style[4]
                    self.first.setdefault(job, style[4])
        self.gear = presets("gear.json")
        self.rows = {row["key"]: row for row in presets("routes.json")["routes"]}
        self.rack = Rack(rathena, nature, PRESETS)

    def job(self, route: dict[str, Any], level: int) -> str:
        """The name of the job that is on this route at the level."""
        jobs = [job for job in route["jobs"] if not job.endswith("_t")]
        found = [job for job in jobs if fits(job, level)]
        if not found and level < 99:
            found = [job for job in jobs if job not in FOURTH | THIRD]
        return found[0] if found else jobs[0 if level < 45 else -1]

    def number(self, route: dict[str, Any], level: int) -> int:
        return self.numbers[self.job(route, level)]

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def stats(self, job: int, style: str, level: int) -> dict[str, int]:
        """The points of the level, spent in the order of the build."""
        plan = self.styles.get((job, style)) or self.first.get(job) or [["str", 60], ["vit", 60], ["dex", 40]]
        left = self.points[min(level, max(self.points))] + (100 - 48 if level > 99 else 0)
        have = dict.fromkeys(("str", "agi", "vit", "int", "dex", "luk"), 1)
        for name, until in plan:
            while name in have and have[name] < until:
                cost = (have[name] - 1) // 10 + 2 if have[name] < 100 else 4 * ((have[name] - 100) // 5) + 16
                if cost > left:
                    return have
                left -= cost
                have[name] += 1
        return have

    def sold(self, line: str, *, two: str, level: int) -> list[int]:
        """The weapons that the shops have for us."""
        lists = self.gear["jobs"].get(LINES.get(line, ""), {}).get("weapons", {})
        items = lists.get(two) or [item for row in lists.values() for item in row]
        return [i for i in items if i in GEAR and GEAR[i].level <= level]

    def weapon(self, line: str, *, magic: bool, two: str, level: int) -> int:
        """The strongest from a shop: as the routes assume it, without refining."""
        fit = [GEAR[i] for i in self.sold(line, two=two, level=level)]
        return max((g.magic if magic else g.power for g in fit), default=0)

    def defence(self, line: str, level: int) -> int:
        lists, items = self.gear["jobs"].get(LINES.get(line, ""), {}), self.gear["items"]
        best = 0
        for place in ("shield", "head", "body", "garment", "shoes"):
            best += max((int(items[str(i)].get("defence") or 0) for i in lists.get(place, ())), default=0)
        refine = reached(REFINED, level)
        return round(best * between(WORN_SHARE, level)) + 4 * (refine if refine <= 4 else 4 + 2 * (refine - 4))

    def hp(self, job: str, vit: int, level: int) -> int:
        table = self.life.base.get(job) or self.life.base[self.life.BEFORE[job]]
        top = max(table)
        base = table.get(level) or table[top] + max(0, level - top) * 200
        return round(base * (1 + vit / 100) * (1.25 if level > 99 or job in FOURTH | THIRD else 1.0))

    def goods(self, key: str, level: int, kind: str) -> list[list[Any]]:
        """What the step has bought: potions as [item, name, Zeny], ammunition as [item, name, weight]."""
        steps = self.rows[key]["steps"]
        at = next((s for s in steps if s["levels"][0] <= level < s["levels"][1]), steps[0 if level < 10 else -1])
        found: list[list[Any]] = at[kind]
        return found

    def bottle(self, key: str, who: Drinker) -> tuple[int, float]:
        """Of the potions that the step names the one whose HP cost least and that is strong enough: item, Zeny a HP."""
        rows = [row for row in self.goods(key, who.level, "potions") if row[0] in KINDS] or [[501, "", 10]]
        found = [(price / who.gets(item), item) for item, _, price in rows]
        strong = [row for row in found if who.gets(row[1]) >= FEEBLE * who.max_hp]
        cost, item = min(strong or sorted(found, key=lambda row: -who.gets(row[1]))[:1])
        return item, cost

    def shots(self, key: str, level: int) -> float:
        """Zeny for each second of shooting. The first that a step names is what is shot, the others stand in for it."""
        price = next((self.asks.get(row[0], 0) for row in self.goods(key, level, "ammo")), 0)
        return round(price * SHOTS_SEC, 2)

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def held(self, key: str, level: int) -> Held | None:
        """The weapon of the gear list. None: what the shops have is all that is reckoned with at this level."""
        route, number = self.routes[key], self.number(self.routes[key], level)
        style = next((s for s in route["styles"] if (number, s) in self.styles), "")
        sold = self.sold(LINE_OF.get(number, "Novice"), two=style, level=level)
        stats, young = self.stats(number, style, level), functools.partial(self._plain, key)
        return self.rack.held(route, number, style, stats, sold, level, young)

    def fighter(self, key: str, level: int) -> Fighter:
        """At ``level``, as the route has it; the damage as it was measured (MEASURED), with the weapon that the gear
        list of the career has by then."""
        plain, held = self._plain(key, level), self.held(key, level)
        if held is None:
            return plain
        route, number = self.routes[key], self.number(self.routes[key], level)
        style = next((s for s in route["styles"] if (number, s) in self.styles), "")
        shoots = plain.range >= 5 and not plain.magic
        attack = attack_of(level, self.stats(number, style, level), held.attack, magic=plain.magic, shoots=shoots)
        return replace(plain, dps=round(plain.dps * held.harder, 1), attack=round(attack, 1))

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def _plain(self, key: str, level: int) -> Fighter:
        """With the best weapon of the shops."""
        route = self.routes[key]
        step, number, job = step_at(route, level), self.number(route, level), self.job(route, level)
        style = next((s for s in route["styles"] if (number, s) in self.styles), "")
        stats, magic, line = self.stats(number, style, level), is_magic(route), LINE_OF.get(number, "Novice")
        shoots = step["range"] >= 5 and not magic
        elements = {str(step.get("element", "Neutral"))}
        ammo = [str(name).partition(" #")[0] for name in step.get("ammo") or ()]
        if shoots and "箭矢" in ammo:
            elements |= set(ARROWS)
        for name, more in CHOOSES.items():
            if magic and name in route["styles"]:
                elements |= set(more)
        weapon = self.weapon(line, magic=magic, two=style, level=level)
        hp, defence = self.hp(job, stats["vit"], level), self.defence(line, level)
        recovery = 10 if line in ("Swordman", "Knight", "Crusader") and level >= 25 else 0
        drinker = Drinker(hp, level, stats["vit"], recovery)
        item, zeny = self.bottle(key, drinker)
        # config.routes.EARNER_LEVEL: with these it goes where only the money counts.
        cheap = min((row[2] / drinker.gets(row[0]) for row in self.goods(key, 50, "potions") if row[0] in KINDS), default=zeny)
        carries = self.carries.get(job) or self.carries.get(Life.BEFORE.get(job, ""), 20_000)
        room = carries + 300 * stats["str"]
        # By themselves (status.cpp status_calc_regen) and by the skill, both only while one stands still.
        regen = (1 + stats["vit"] / 5 + hp / 200) / 6 + (recovery * (5 + hp / 500) / 10 if recovery else 0.0)
        return Fighter(
            level=level,
            hp=hp,
            dps=round(dps_at(route, level) * measured(key, level), 1),
            attack=round(attack_of(level, stats, weapon, magic=magic, shoots=shoots), 1),
            range=step["range"],
            targets=step["targets"],
            elements=tuple(sorted(elements)),
            magic=magic,
            defence=defence,
            soft=(level + stats["vit"]) // 2 + stats["agi"] // 5,
            magic_soft=stats["int"] + level // 4 + (stats["dex"] + stats["vit"]) // 5,
            flee=100 + level + stats["agi"] + stats["luk"] // 5,
            heals=round(regen * STANDS, 1),
            zeny_for_hp=round(zeny, 3),
            sip=round(drinker.gets(item)),
            bottles=round(room * IN_BOTTLES / KINDS[item].weight * drinker.gets(item)),
            zeny_for_shots=self.shots(key, level),
            cheap_hp=round(cheap, 3),
            cheap_shots=self.shots(key, 50),
            room=round(room * FOR_LOOT),
            exp_a_death=round(DEATH_TAKES * self.needs.get(job, {}).get(level, 0)) if line != "Novice" else 0,
            overcharge=OVERCHARGE
            if line in ("Merchant", "Blacksmith", "Alchemist") and level >= 20
            else STOLEN
            if key in STEAL and level >= 40
            else 1.0,
            turns_sec=round(TURN_SEC / turned(level, stats), 1) if key in TURN and level >= 60 else 0.0,
        )


__all__ = ["Normal", "between", "dps_at", "is_magic", "step_at"]
