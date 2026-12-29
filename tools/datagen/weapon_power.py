"""How hard each style hits with a weapon: attack, refining, and what the script of the weapon adds to the skills that the
style lives by from the third job on.

Used by build_agent_gear_goals.py (``--weigh``) and by ground_fighters.py, whose normal character carries what the gear
list of its career says.

What is reckoned is one blow against a monster without defence, so only the share of two results means something. The
formulas are those of rathena (battle.cpp, status.cpp, Renewal), read for what they do:

* physical: twice the attack of the status points, and the attack of the weapon with its refining, which grows by 1/200
  for each point of the main one (DEX for whatever shoots, STR for the rest); then the flat attack of scripts, the
  ammunition, and the percentages one after the other.
* magic: the magic attack of the status points, that of the weapon with its refining, that of scripts, and percentages.

What counts against some races, elements or sizes is reckoned for the monsters that one fights at that level (GROUNDS).

Left out: autocasts and what is only there for some seconds, holes that nobody says a card for (``--weigh`` tells how
many a weapon has), and the speed of plain blows with another kind of weapon.
"""

from __future__ import annotations

import functools
import sys
from collections.abc import Iterable, Mapping
from pathlib import Path
from typing import Any, NamedTuple

from agent_items import items
from rank_hunting_spots import World, body, is_boss

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "twro_text"))
sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from item_script import Parser, Run, State, Unknown

from ro_agent.rules.refining import adds, safe_limit

BLOW = ""
#: Whatever is shot, plucked or cracked grows with DEX (status.cpp status_base_atk).
BY_DEX = {"Bow", "Musical", "Whip", "Revolver", "Rifle", "Gatling", "Shotgun", "Grenade"}
#: The size table of Renewal has these alone below 100 % against big ones (db/re/size_fix.yml).
CLUMSY = {"Knuckle", "Whip"}
#: Where most of the routes hunt from this level on (152j).
GROUNDS = (
    (1, ("ein_fild06", "ve_fild03", "thor_v02")),
    (130, ("ve_fild03", "moc_prydn1")),
    (145, ("pay_d03_i", "ice_d03_i")),
)
#: What one shoots makes the rest of the damage too: attack of a common piece of it, when no pair is known.
AMMUNITION = {"Bow": 30, "Revolver": 40, "Rifle": 40, "Gatling": 40, "Shotgun": 40, "Grenade": 50}


class Style(NamedTuple):
    #: The kinds of weapon that it can live with, as item_db calls them.
    kinds: tuple[str, ...]
    #: Skill to its share of the damage from the third job on. ``BLOW``: plain blows. The shares are a judgement, made
    #: from the order of the skills in presets/jobs and the damage that each does in a second.
    skills: Mapping[str, float]
    #: Share of the damage that no weapon changes: falcons, traps, dragon breath, golems.
    fixed: float = 0.0


_SWORDS = ("2hSword",)
_SPEARS = ("1hSpear", "2hSpear")
_AXES = ("2hAxe", "1hAxe")
_RODS = ("Staff", "2hStaff")
_HAMMERS = ("Mace", "1hAxe", "1hSword", "Dagger")
_WIZARD = ("Staff", "2hStaff", "Dagger")
_BOLTS = {"MG_FIREBOLT": 0.34, "MG_COLDBOLT": 0.33, "MG_LIGHTNINGBOLT": 0.33}

#: By the key of the route.
STYLES: dict[str, Style] = {
    "bow": Style(("Bow",), {"RA_AIMEDBOLT": 0.6, "RA_ARROWSTORM": 0.25, "SN_SHARPSHOOTING": 0.15}),
    "bow_shower": Style(("Bow",), {"RA_ARROWSTORM": 0.85, "RA_AIMEDBOLT": 0.15}),
    "falcon": Style(("Bow",), {BLOW: 0.45, "RA_WUGSTRIKE": 0.25, "RA_ARROWSTORM": 0.1}, fixed=0.2),
    "trap": Style(("Bow",), {"RA_ARROWSTORM": 0.2}, fixed=0.8),
    "song": Style(("Bow",), {"WM_SEVERE_RAINSTORM_MELEE": 0.6, "AC_DOUBLE": 0.4}),
    "song_sonic": Style(("Bow", "Musical", "Whip"), {"WM_REVERBERATION": 0.7, "WM_SEVERE_RAINSTORM_MELEE": 0.3}),
    "song_support": Style(("Musical", "Whip"), {"CG_ARROWVULCAN": 0.7, "BA_MUSICALSTRIKE": 0.3}),
    "katar": Style(("Katar",), {"GC_ROLLINGCUTTER": 0.6, "GC_CROSSIMPACT": 0.4}),
    "burst": Style(("Katar",), {"GC_CROSSIMPACT": 0.8, "ASC_METEORASSAULT": 0.2}),
    "dual": Style(("Dagger", "1hSword"), {"GC_CROSSIMPACT": 0.8, "ASC_METEORASSAULT": 0.2}),
    "breaker": Style(("Dagger", "1hSword", "Katar"), {"ASC_BREAKER": 1.0}),
    "rogue_dagger": Style(("Dagger",), {"SC_FATALMENACE": 0.6, "RG_BACKSTAP": 0.4}),
    "rogue_bow": Style(("Bow",), {"SC_TRIANGLESHOT": 0.7, "AC_DOUBLE": 0.3}),
    "rogue_magic": Style(("Bow",), {"SC_TRIANGLESHOT": 0.7, "AC_DOUBLE": 0.3}),
    "super_novice_melee": Style(("Dagger",), {"RG_BACKSTAP": 0.8, "SM_BASH": 0.2}),
    "super_novice_magic": Style(("Staff", "Dagger"), {"WZ_HEAVENDRIVE": 0.3, "MG_THUNDERSTORM": 0.2, **{k: v / 2 for k, v in _BOLTS.items()}}),
    "taekwon_sun": Style(("Book",), {"SJ_SOLARBURST": 0.6, "SJ_PROMINENCEKICK": 0.4}),
    "taekwon_moon": Style(("Book",), {"SJ_FULLMOONKICK": 0.7, "SJ_NEWMOONKICK": 0.3}),
    "soul_magic": Style(("Staff", "2hStaff"), {"SP_CURSEEXPLOSION": 0.6, "SP_SPA": 0.4}),
    "soul_spirit": Style(("Staff", "2hStaff"), {"SP_SPA": 0.5, "SP_SHA": 0.3, "SP_SWHOO": 0.2}),
    "soul_support": Style(("Staff", "2hStaff"), {"SP_CURSEEXPLOSION": 0.6, "SP_SPA": 0.4}),
    "ninja_throw": Style(("Huuma", "Dagger"), {"NJ_KUNAI": 0.4, "KO_HAPPOKUNAI": 0.3, "KO_HUUMARANKA": 0.3}),
    "ninja_throw_4th": Style(("Huuma", "Dagger"), {"NJ_KUNAI": 0.4, "KO_HAPPOKUNAI": 0.3, "KO_HUUMARANKA": 0.3}),
    "ninja_magic": Style(("Dagger", "Huuma"), {"NJ_BAKUENRYU": 0.4, "NJ_RAIGEKISAI": 0.3, "NJ_HYOUSENSOU": 0.3}),
    "ninja_melee": Style(("Dagger",), {"KO_JYUMONJIKIRI": 0.8, "NJ_KUNAI": 0.2}),
    "gunslinger_revolver": Style(("Revolver",), {"GS_DESPERADO": 0.4, "RL_FIREDANCE": 0.4, "GS_RAPIDSHOWER": 0.2}),
    "gunslinger_gatling": Style(("Gatling",), {"RL_FIRE_RAIN": 0.6, "GS_RAPIDSHOWER": 0.4}),
    "gunslinger_shotgun": Style(("Shotgun",), {"RL_S_STORM": 0.4, "RL_BANISHING_BUSTER": 0.3, "GS_SPREADATTACK": 0.3}),
    "summoner_physical": Style(("Staff",), {"SU_PICKYPECK": 0.5, "SU_LUNATICCARROTBEAT": 0.5}),
    "summoner_magic": Style(("Staff",), {"SU_SV_STEMSPEAR": 0.6, "SU_CN_METEOR": 0.4}),
    "summoner_support": Style(("Staff",), {"SU_SV_STEMSPEAR": 0.6, "SU_CN_METEOR": 0.4}),
    "mage_fire": Style(_WIZARD, {"WL_SOULEXPANSION": 0.6, "WL_CRIMSONROCK": 0.4}),
    "mage_ice": Style(_WIZARD, {"WL_JACKFROST": 0.35, "WL_CHAINLIGHTNING": 0.35, "WL_SOULEXPANSION": 0.3}),
    "mage_soul": Style(_WIZARD, {"WL_SOULEXPANSION": 0.8, "WL_CRIMSONROCK": 0.2}),
    "sage_elemental": Style(
        (*_RODS, "Book"), {"SO_VARETYR_SPEAR": 0.35, "SO_DIAMONDDUST": 0.35, "SO_EARTHGRAVE": 0.2, "SO_PSYCHIC_WAVE": 0.1}
    ),
    "sage_fist": Style((*_RODS, "Book"), _BOLTS),
    "acolyte_exorcist": Style(_RODS, {"AB_JUDEX": 0.6, "AB_ADORAMUS": 0.4}),
    "acolyte_battle": Style(("Mace",), {BLOW: 0.6, "AB_DUPLELIGHT_MELEE": 0.25, "AB_DUPLELIGHT_MAGIC": 0.15}),
    "monk_combo": Style(("Knuckle", "Mace"), {"SR_RAMPAGEBLASTER": 0.3, "SR_TIGERCANNON": 0.4, "MO_FINGEROFFENSIVE": 0.3}),
    "monk_asura": Style(("Knuckle", "Mace"), {"SR_KNUCKLEARROW": 0.4, "SR_TIGERCANNON": 0.4, "SR_RAMPAGEBLASTER": 0.2}),
    "knight_twohand": Style(_SWORDS, {"RK_WINDCUTTER": 0.4, "RK_SONICWAVE": 0.35, "KN_BOWLINGBASH": 0.25}),
    "knight_bowling": Style(_SWORDS, {"RK_WINDCUTTER": 0.4, "RK_SONICWAVE": 0.3, "KN_BOWLINGBASH": 0.3}),
    "knight_spear": Style(_SPEARS, {"RK_HUNDREDSPEAR": 0.7, "LK_SPIRALPIERCE": 0.3}),
    "knight_breath": Style(_SPEARS, {"RK_HUNDREDSPEAR": 0.1}, fixed=0.9),
    "crusader_spear": Style(_SPEARS, {"LG_OVERBRAND": 0.4, "LG_BANISHINGPOINT": 0.3, "LG_CANNONSPEAR": 0.3}),
    "crusader_cross": Style(
        (*_SPEARS, "1hSword"), {"LG_RAYOFGENESIS": 0.4, "CR_HOLYCROSS": 0.3, "LG_BANISHINGPOINT": 0.3}
    ),
    "crusader_shield": Style(("1hSword", "Dagger", "1hSpear"), {"PA_SHIELDCHAIN": 0.4, "LG_SHIELDPRESS": 0.3, "LG_EARTHDRIVE": 0.3}),
    "smith_axe": Style(_AXES, {"NC_AXETORNADO": 0.6, "NC_POWERSWING": 0.2, "NC_AXEBOOMERANG": 0.2}),
    "smith_cart": Style(_AXES, {"NC_AXETORNADO": 0.6, "NC_POWERSWING": 0.2, "MC_CARTREVOLUTION": 0.2}),
    "smith_mech": Style((*_AXES, "Mace"), {"NC_VULCANARM": 0.4, "NC_ARMSCANNON": 0.4, "NC_BOOSTKNUCKLE": 0.2}),
    "alchemist_cart": Style((*_AXES, "1hSword", "Mace"), {"GN_CART_TORNADO": 1.0}),
    "alchemist_cannon": Style((*_AXES, "1hSword", "Mace"), {"GN_CARTCANNON": 0.7, "GN_CART_TORNADO": 0.3}),
    "alchemist_acid": Style((*_AXES, "1hSword", "Mace"), {"CR_ACIDDEMONSTRATION": 0.8, "GN_CART_TORNADO": 0.2}),
}  # fmt: skip


class Skill(NamedTuple):
    magic: bool
    far: bool
    crits: bool
    element: str
    #: Seconds until it can be used again.
    rests: float


class Foes(NamedTuple):
    """Shares of the HP that one has to beat down."""

    #: As scripts call them: RC_Undead, Ele_Dark, Size_Large.
    kinds: Mapping[str, float]
    #: What an attack of an element does to them, 1: as neutral.
    takes: Mapping[str, float]


def foes_of(world: World, places: Iterable[str]) -> Foes:
    kinds: dict[str, float] = {"RC_All": 1.0, "Ele_All": 1.0, "Size_All": 1.0, "Class_All": 1.0, "Class_Normal": 1.0}
    takes: dict[str, float] = {}
    found = []
    for place in places:
        here = [
            (world.mobs[mob], count) for mob, (count, _) in world.spawns[place].items() if not is_boss(world.mobs[mob])
        ]
        total = sum(mob.get("Hp", 1) * count for mob, count in here)
        found += [(mob, mob.get("Hp", 1) * count / total) for mob, count in here]
    whole = sum(share for _, share in found)
    for mob, share in found:
        for name in (
            f"RC_{mob.get('Race', 'Formless')}",
            f"Ele_{mob.get('Element', 'Neutral')}",
            f"Size_{mob.get('Size', 'Small')}",
        ):
            kinds[name] = kinds.get(name, 0.0) + share / whole
        for element in ("Neutral", "Water", "Earth", "Fire", "Wind", "Poison", "Holy", "Dark", "Ghost", "Undead"):
            takes[element] = takes.get(element, 0.0) + share / whole * world.element(element, mob) / 100
    return Foes(kinds, {element: value / takes["Neutral"] for element, value in takes.items()})


class Armoury:
    """The weapons of the item database, and what the skills are like."""

    def __init__(self, rathena: Path, world: World) -> None:
        self.foes = [(low, foes_of(world, places)) for low, places in GROUNDS]
        self.rows = {number: row for number, row in items(rathena, "equip").items() if row.get("Type") == "Weapon"}
        self.names = {str(row["AegisName"]): number for number, row in items(rathena).items()}
        self.skills = {str(row["Name"]): _skill(row) for row in body(rathena / "db/re/skill_db.yml")}
        self.skills["AB_DUPLELIGHT_MELEE"] = Skill(False, False, False, "Holy", 0.0)
        self.skills["AB_DUPLELIGHT_MAGIC"] = Skill(True, True, False, "Holy", 0.0)
        #: Weapon to the ammunition that it makes a pair with, and what the two do together.
        self.pairs: dict[int, list[tuple[int, str]]] = {}
        shots = {number: row for number, row in items(rathena).items() if row.get("Type") == "Ammo"}
        self.shots = {number: int(row.get("Attack") or 0) for number, row in shots.items()}
        #: What a card does in a weapon.
        self.cards = {
            number: str(row.get("Script") or "")
            for number, row in items(rathena).items()
            if row.get("Type") == "Card" and "Right_Hand" in (row.get("Locations") or {})
        }
        for combo in body(rathena / "db/re/item_combos.yml"):
            for one in combo.get("Combos") or ():
                both = [self.names.get(str(name), 0) for name in one["Combo"]]
                ammunition = [number for number in both if number in self.shots]
                held = [number for number in both if number in self.rows]
                if len(both) == 2 and ammunition and held:
                    self.pairs.setdefault(held[0], []).append((ammunition[0], str(combo.get("Script") or "")))

    @functools.lru_cache(maxsize=None)  # noqa: B019 - one for the whole run
    def _program(self, script: str) -> tuple[Any, ...] | None:
        try:
            return Parser(script).program()
        except Unknown:
            return None

    def bonuses(self, script: str, refine: int, level: int, stats: Mapping[str, int]) -> dict[tuple[Any, ...], float]:
        program = self._program(script)
        if program is None:
            return {}
        points = {"b" + name.capitalize(): value for name, value in stats.items()}
        run = Run(State(refine=refine, level=level, job_level=60, stats=points, advanced=level >= 99))
        run.run(program)
        return run.found

    def power(
        self,
        weapon: int,
        refine: int,
        level: int,
        stats: Mapping[str, int],
        style: Style,
        shot: int = 0,
        cards: Iterable[int] = (),
    ) -> float:
        """What a second of this style comes to with the weapon in the hand. ``shot``: the ammunition of a pair; 0: the
        one that everybody has. ``cards``: what is in its holes."""
        row, main = self.rows[weapon], dict(stats)
        found = self.bonuses(str(row.get("Script") or ""), refine, level, stats)
        if shot:
            pair = next((script for ammo, script in self.pairs.get(weapon, ()) if ammo == shot), "")
            _add(found, self.bonuses(pair, refine, level, stats))
        for card in cards:
            _add(found, self.bonuses(self.cards.get(card, ""), refine, level, stats))
        plain = {str(key[1]): value for key, value in found.items() if key[0] == "bonus" and len(key) == 2}
        double = {
            (str(key[1]), str(key[2])): value for key, value in found.items() if key[0] == "bonus2" and len(key) == 3
        }
        for name in main:
            main[name] += int(plain.get("b" + name.capitalize(), 0) + plain.get("bAllStats", 0))
        refined = adds(weapon, refine)
        kind, total = str(row.get("SubType")), style.fixed * self._usual(level, stats)
        foes = [foes for low, foes in self.foes if low <= level][-1]
        arrow = self.shots.get(shot, 0) if shot else AMMUNITION.get(kind, 0)
        own = next((value for key, value in found.items() if key[:2] == ("bonus", "bAtkEle") and len(key) == 3), 0)
        element = (
            next((str(key[2]) for key in found if key[:2] == ("bonus", "bAtkEle") and len(key) == 3), "") if own else ""
        )
        takes = 1.0 if kind in BY_DEX else foes.takes.get(element.removeprefix("Ele_"), 1.0)
        by_hand = _by_hand(row, kind, level, main, refined, arrow, plain, takes) * _on_the_whole(kind, double, foes)
        by_magic = _by_magic(row, level, main, refined, plain)
        by_magic *= _part(double, "bMagicAddRace", foes.kinds) * _part(double, "bMagicAddSize", foes.kinds)
        for name, share in style.skills.items():
            skill = self.skills.get(name) or Skill(False, kind in BY_DEX, True, "Weapon", 0.0)
            if skill.magic:
                hits = by_magic * _part(double, "bMagicAtkEle", {"Ele_All": 1.0, f"Ele_{skill.element}": 1.0})
            else:
                far = kind in BY_DEX or skill.far
                hits = by_hand * (1 + plain.get("bLongAtkRate" if far else "bShortAtkRate", 0) / 100)
                if skill.crits:
                    hits *= 1 + 0.4 * plain.get("bCritAtkRate", 0) / 100
            hits *= 1 + double.get(("bSkillAtk", name), 0) / 100
            if name == BLOW:
                hits *= 1 + (0.5 * plain.get("bAspdRate", 0) + 3 * plain.get("bAspd", 0)) / 100
            if (
                skill.rests >= 2
                and (sooner := -double.get(("bSkillCooldown", name.removesuffix("_MELEE")), 0) / 1000) > 0
            ):
                # The others fill the time: half of what a shorter rest gives is new.
                hits *= 1 + 0.5 * (skill.rests / max(0.5, skill.rests - sooner) - 1)
            total += share * hits
        return total

    @staticmethod
    def _usual(level: int, stats: Mapping[str, int]) -> float:
        """What the part that no weapon changes is held against: a blow with a weapon of 150."""
        return 2 * (level / 4 + max(stats.get("str", 1), stats.get("dex", 1))) + 250

    def best_shot(self, weapon: int, level: int, stats: Mapping[str, int], style: Style, refine: int) -> int:
        """Of the pairs of this weapon the one that hits hardest; 0: none is better than what everybody shoots."""
        found = [
            (self.power(weapon, refine, level, stats, style, shot), shot) for shot, _ in self.pairs.get(weapon, ())
        ]
        top = max(found, default=(0.0, 0))
        return top[1] if top[0] > self.power(weapon, refine, level, stats, style) else 0

    def safe(self, weapon: int) -> int:
        return safe_limit(weapon)

    def adds(self, weapon: int, refine: int) -> int:
        """Attack that the refining gives."""
        return round(adds(weapon, refine))


def _add(found: dict[tuple[Any, ...], float], more: Mapping[tuple[Any, ...], float]) -> None:
    for key, value in more.items():
        found[key] = found.get(key, 0) + value


def _skill(row: Mapping[str, Any]) -> Skill:
    reach, rests, element = _last(row.get("Range")), _last(row.get("Cooldown")), row.get("Element")
    # skill.cpp skill_get_range2: a negative one is that of the weapon; five cells and more are far.
    return Skill(
        magic=row.get("Type") == "Magic",
        far=reach >= 5,
        crits=bool((row.get("DamageFlags") or {}).get("Critical")),
        element=element if isinstance(element, str) else "Weapon",
        rests=rests / 1000,
    )


def _last(value: Any) -> float:
    """Of a row that differs with the level of the skill the last one."""
    if isinstance(value, list):
        return float([*value[-1].values()][-1]) if value else 0.0
    return float(value or 0)


def _part(double: Mapping[tuple[str, str], float], name: str, of: Mapping[str, float]) -> float:
    return 1 + sum(double.get((name, one), 0) * share for one, share in of.items()) / 100


def _on_the_whole(kind: str, double: Mapping[tuple[str, str], float], foes: Foes) -> float:
    """What counts against sizes, races, elements and classes, and what the script gives to its own kind of weapon."""
    clumsy = 1 - 0.25 * foes.kinds.get("Size_Large", 0) if kind in CLUMSY else 1.0
    for name in ("bAddSize", "bAddRace", "bAddEle", "bAddClass"):
        clumsy *= _part(double, name, foes.kinds)
    # battle.cpp weapon_damage_rate: W_BOW, W_2HSWORD and so on.
    return clumsy * (1 + sum(value for (name, _), value in double.items() if name == "bWeaponDamageRate") / 100)


def _by_hand(
    row: Mapping[str, Any], kind: str, level: int, stats: Mapping[str, int], refined: float, arrow: int, plain: Mapping[str, float],
    takes: float,
) -> float:  # fmt: skip
    """``takes``: what the element of the weapon does to the foes. It is only for the part of the weapon."""
    strength, dex = stats.get("str", 1), stats.get("dex", 1)
    main, other = (dex, strength) if kind in BY_DEX else (strength, dex)
    status = 2 * (level // 4 + main + other // 5 + stats.get("luk", 1) // 3)
    weapon = (int(row.get("Attack") or 0) + refined) * (1 + main / 200)
    flat = arrow + plain.get("bBaseAtk", 0) + plain.get("bAtk", 0)
    return float((status + (weapon + flat) * takes) * (1 + plain.get("bAtkRate", 0) / 100))


def _by_magic(
    row: Mapping[str, Any], level: int, stats: Mapping[str, int], refined: float, plain: Mapping[str, float]
) -> float:
    mind, dex = stats.get("int", 1), stats.get("dex", 1)
    status = level / 4 + mind * 1.5 + dex / 5 + stats.get("luk", 1) / 3
    held = int(row.get("MagicAttack") or 0)
    return float(
        (status + held + (refined if held else 0) + plain.get("bMatk", 0)) * (1 + plain.get("bMatkRate", 0) / 100)
    )


__all__ = ["BLOW", "STYLES", "Armoury", "Style"]
