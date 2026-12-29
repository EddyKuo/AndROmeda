"""How each job fights, as far as it matters for what it wears: which kinds of weapon, and whether their magic counts.

The kinds have the names of the item database (rathena db/re/item_db_equip.yml, SubType), the lines are those of
``gear_table.LINES``. Numbers of skills: rathena db/re/skill_db.yml.
"""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import dataclass
from typing import Final


@dataclass(frozen=True, slots=True)
class Style:
    name: str
    # The first one is what the style is about; the others do as well.
    kinds: tuple[str, ...]
    # The passive skill that makes these kinds better. 0: there is none.
    mastery: int = 0
    # Magic attack is what counts.
    magic: bool = False
    # What it lives by goes with each of these kinds, so a skill that wants one of them does not decide which.
    either: bool = False


_ANY = ("1hSword", "Mace", "1hAxe", "Dagger")
_BLADE = Style("單手劍和盾", ("1hSword", "Dagger"), 2)
_TWO_HANDS = Style("雙手劍", ("2hSword",), 3)
_SPEAR = Style("長矛", ("1hSpear", "2hSpear"), 55)
_DAGGER = Style("短劍", ("Dagger",), 48)
_ROD = Style("法術", ("Staff", "2hStaff"), magic=True)
_MACE = Style("打鬥", ("Mace",), 65)
_BOW = Style("弓", ("Bow",))
_AXE = Style("斧頭和其他武器", ("1hAxe", "2hAxe", "1hSword", "Mace", "Dagger"))

_GUNS = (
    Style("左輪手槍", ("Revolver",)),
    Style("步槍", ("Rifle",)),
    Style("霰彈槍", ("Shotgun",)),
    Style("格林機關槍", ("Gatling",)),
)
_NINJA = (Style("短劍", ("Dagger", "Huuma"), either=True), Style("風魔飛鏢", ("Huuma",)))

# By line; the first style is for who has nothing in the hand that tells, and no skill either.
STYLES: Final[Mapping[str, tuple[Style, ...]]] = {
    "Novice": (Style("打鬥", _ANY),),
    "SuperNovice": (Style("打鬥", _ANY), _ROD),
    "Swordman": (_BLADE, _TWO_HANDS),
    "Mage": (_ROD,),
    "Archer": (_BOW,),
    "Acolyte": (_MACE, _ROD),
    "Merchant": (_AXE,),
    "Thief": (_DAGGER, _BOW),
    "Taekwon": (),
    "Ninja": _NINJA,
    "KagerouOboro": _NINJA,
    "Gunslinger": _GUNS,
    "Rebellion": _GUNS,
    "Summoner": (_ROD,),
    "Spirit_Handler": (_ROD,),
    "Knight": (_BLADE, _TWO_HANDS, _SPEAR),
    "Crusader": (_BLADE, _TWO_HANDS, _SPEAR),
    "Wizard": (_ROD,),
    "Sage": (_ROD, Style("書", ("Book",), 274)),
    "Hunter": (_BOW,),
    "Bard": (Style("樂器", ("Musical",), 315), _BOW),
    "Dancer": (Style("鞭子", ("Whip",), 323), _BOW),
    "Priest": (_MACE, _ROD, Style("書", ("Book",))),
    "Monk": (Style("拳套", ("Knuckle",), 259), _MACE, _ROD),
    "Blacksmith": (_AXE,),
    "Alchemist": (Style("斧頭", ("1hAxe", "2hAxe"), 226), _AXE),
    "Assassin": (Style("拳刃", ("Katar",), 134), _DAGGER),
    "Rogue": (_DAGGER, _BOW),
    "SoulLinker": (_ROD,),
    "StarGladiator": (Style("書", ("Book",)),),
}

# The weapon that a build (ro_agent/builds/*.yaml) is about, by its name; those that say nothing about it are not here.
OF_BUILD: Final[Mapping[str, str]] = {
    "雙手劍": "雙手劍",
    "長矛": "長矛",
    "盾牌": "單手劍和盾",
    # A two-handed spear strikes twice as hard with the Holy Cross (rathena holycross.cpp).
    "聖十字": "長矛",
    # Hits with the mace, though it learns some magic.
    "戰牧": "打鬥",
    "拳刃": "拳刃",
    "爆發": "拳刃",
    "雙刀": "短劍",
    "匕首": "短劍",
    "手槍": "左輪手槍",
    "霰彈": "霰彈槍",
    "格林": "格林機關槍",
}
# Where a job of the line does it in another way, by the number of the job.
OF_BUILD_OF: Final[Mapping[int, Mapping[str, str]]] = {
    # An imperial guard: his Holy Shield and what follows need the shield, and his crosses are magic.
    4258: {"聖十字": "單手劍和盾"},
}


def weapon_of(build: str, job_id: int) -> str | None:
    """The name of the style that this build is about."""
    return OF_BUILD_OF.get(job_id, {}).get(build, OF_BUILD.get(build))


# The jobs one begins with and what they are called; the first table of the shops (presets/gear.json) is made for these.
FIRST: Final[Mapping[str, str]] = {
    "Novice": "初學者",
    "Swordman": "劍士",
    "Mage": "魔法師",
    "Archer": "弓箭手",
    "Acolyte": "服事",
    "Merchant": "商人",
    "Thief": "盜賊",
    "Taekwon": "跆拳少年",
    "Ninja": "忍者",
    "Gunslinger": "槍手",
    "SuperNovice": "超級初學者",
}
