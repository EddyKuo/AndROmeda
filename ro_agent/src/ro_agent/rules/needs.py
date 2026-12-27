"""What a skill needs before the server casts it, besides what the skill database says (rules/needs_table.py): the
conditions that stand in the code of single skills (rathena src/map/skill.cpp, skill_check_condition_castbegin; the
same in ro_server, RoServer.Core/Skills). Numbers of states: EFST_* in rathena src/map/status.hpp.
"""

from __future__ import annotations

from collections.abc import Mapping
from typing import Final

from ro_agent.rules.needs_table import NEEDS, Need

_SKY_ENCHANT = 1392
_FAITH, _JUDGE, _EXOR = 1234, 1232, 1233

#: One of these states of ours, for skills that say nothing of it in the database.
STEPS: Final[Mapping[int, tuple[int, ...]]] = {
    # Sky Emperor: the sun and the moon rise step by step.
    5466: (1385, 1386, _SKY_ENCHANT),
    5467: (1387, 1386, _SKY_ENCHANT),
    5469: (1388, 1389, _SKY_ENCHANT),
    5470: (1390, 1389, _SKY_ENCHANT),
    # Full Moon Kick follows New Moon Kick.
    2576: (1042,),
    # Inquisitor: the second and the third step of the faith.
    5249: (_FAITH, _JUDGE, _EXOR),
    5251: (_FAITH, _JUDGE, _EXOR),
    5250: (_JUDGE, _EXOR),
    5253: (_JUDGE, _EXOR),
    5248: (_EXOR,),
    5252: (_EXOR,),
    # Soul Ascetic: Soul Collect; the talisman of the fourth or the fifth god.
    5421: (1052,),
    5431: (1363, 1364),
    # Soul Reaper: Espa comes first.
    2604: (1061,),
}

_FELT = "要先用「太陽和月亮和星星的感覺」記下這張地圖，練功時不會去記"
_WAR = "只能在對戰地圖用"

#: The agent never brings about what these need, so no preset may count on them.
OUT_OF_REACH: Final[Mapping[int, str]] = {
    **dict.fromkeys((428, 429, 430, 431, 432, 433), _FELT),
    **dict.fromkeys((2581, 2582, 2585, 2586, 2587, 2606, 2610), _WAR),
    69: "要兩個服事系站在旁邊",
}

#: Fewer spheres than the database says will do: at least one. Raging bursts and combos take what is there.
ANY_SPHERES: Final = frozenset({267, 271, 2518, 5204, 5205})
#: With a state of ours these take none, or the count is looked at elsewhere.
FREE_SPHERES: Final = frozenset({264, 512})
#: Sura skills that a step of the faith makes free: the states.
FREED_BY: Final[Mapping[int, tuple[int, ...]]] = {
    2329: (_FAITH, _JUDGE, _EXOR),
    2330: (_EXOR,),
    5009: (_JUDGE, _EXOR),
}
#: One of the gear has to be worn; for the other skills one of it in the bag is enough.
WORN: Final = frozenset({2257, 2563})

GEMSTONES: Final = frozenset({715, 716, 717})
TRAP, ALLOY_TRAP = 1065, 7940
#: The hunter's traps: a ranger may lay them with the other kind too.
HUNTER_TRAPS: Final = frozenset(range(115, 126))

#: The kinds of weapon, ammunition and state, as we call them.
KINDS: Final[Mapping[str, str]] = {
    "Fist": "空手",
    "Dagger": "短劍",
    "1hSword": "單手劍",
    "2hSword": "雙手劍",
    "1hSpear": "單手矛",
    "2hSpear": "雙手矛",
    "1hAxe": "單手斧",
    "2hAxe": "雙手斧",
    "Mace": "鈍器",
    "2hMace": "雙手鈍器",
    "Staff": "單手杖",
    "2hStaff": "雙手杖",
    "Bow": "弓",
    "Knuckle": "拳套",
    "Musical": "樂器",
    "Whip": "鞭子",
    "Book": "書",
    "Katar": "拳刃",
    "Revolver": "左輪手槍",
    "Rifle": "來福槍",
    "Gatling": "格林機關槍",
    "Shotgun": "霰彈槍",
    "Grenade": "榴彈發射器",
    "Huuma": "風魔飛鏢",
}
AMMO_KINDS: Final[Mapping[str, str]] = {
    "Arrow": "箭矢",
    "Bullet": "子彈",
    "Shell": "霰彈",
    "Grenade": "榴彈",
    "Shuriken": "飛鏢",
    "Kunai": "苦無",
    "Cannonball": "加農砲彈",
    "Dagger": "投擲用短劍",
    "Throwweapon": "投擲道具",
}
STATES: Final[Mapping[str, str]] = {
    "Shield": "盾牌",
    "Cart": "手推車",
    "Falcon": "獵鷹",
    "Wug": "戰狼",
    "Riding": "坐騎",
    "Ridingdragon": "龍",
    "Mado": "魔導機甲",
}

NOTHING: Final = Need()
#: What costs more than this is a tool of the trade and not used up: a cooler, a repair kit.
DEAREST: Final = 1_500


def of(skill_id: int) -> Need:
    return NEEDS.get(skill_id, NOTHING)


def at(level: int, levels: tuple[int, ...]) -> int:
    return levels[min(max(level, 1), len(levels)) - 1]


def used_by(skill_id: int) -> set[int]:
    """All that it may take from the bag, at one level or another."""
    return {item_id for level in of(skill_id).items for item_id, _ in level}


def items_at(skill_id: int, level: int) -> tuple[tuple[int, int], ...]:
    """What a cast takes from the bag."""
    levels = of(skill_id).items
    return levels[min(max(level, 1), len(levels)) - 1]
