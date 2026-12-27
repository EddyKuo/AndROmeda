"""What the jobs are called. The game tells the number of a job, and for the newer ones no Chinese name; a player writes
the Chinese name, the English one or another one in use.

The names are those of twRO: up to the third jobs its message table, the later ones as its item texts have them
(System/iteminfo_new.lub). The same as ro_client/src/locale/job_titles.cpp, which the test compares them with.
"""

from __future__ import annotations

import re
from typing import Final

_FIRST = "初學者 劍士 魔法師 弓箭手 服事 商人 盜賊"
_SECOND = "騎士 祭司 巫師 鐵匠 獵人 刺客 騎士 十字軍 武道家 賢者 流氓 鍊金術師 吟遊詩人 舞孃 十字軍"
_REBORN = (
    "進階初學者 進階劍士 進階魔法師 進階弓箭手 進階服事 進階商人 進階盜賊 騎士領主 神官 超魔導師 神工匠 神射手 "
    "十字刺客 騎士領主 聖殿十字軍 武術宗師 智者 神行太保 創造者 搞笑藝人 冷豔舞姬 聖殿十字軍"
)
_THIRD = "盧恩騎士 咒術士 遊俠 大主教 機械工匠 十字斬首者"
_THIRD_TOO = "皇家禁衛隊 妖術師 宮廷樂師 浪姬舞者 修羅 基因學者 魅影追蹤者"
_MOUNTED = "盧恩騎士 盧恩騎士 皇家禁衛隊 皇家禁衛隊 遊俠 遊俠 機械工匠 機械工匠"
_FOURTH = (
    "盧恩龍爵 機甲神匠 十字影武 禁咒魔導士 樞機主教 風鷹狩獵者 帝國聖衛軍 生命締造者 深淵追跡者 元素支配者 聖裁者 "
    "天籟頌者 樂之舞靈"
)
_FOURTH_TOO = "天帝 契靈士 流浪忍者 疾風忍者 夜行使 終極初學者 魂靈師"


def _from(first: int, names: str) -> dict[int, str]:
    return dict(enumerate(names.split(), first))


NAMES: Final[dict[int, str]] = {
    **_from(0, f"{_FIRST} {_SECOND}"),
    **_from(23, "超級初學者 神槍手 忍者"),
    **_from(4001, _REBORN),
    **_from(4046, "跆拳少年少女 拳聖 拳聖 悟靈士"),
    **_from(4054, f"{_THIRD} {_THIRD} {_THIRD_TOO} {_THIRD_TOO} {_MOUNTED}"),
    4190: "擴充型超級初學者",
    **_from(4211, "日影忍者 月影忍者"),
    4215: "叛亂者",
    4218: "召喚師",
    **_from(4239, "拳皇 獵靈士"),
    4243: "拳皇",
    **_from(4252, _FOURTH),
    **_from(4278, "風鷹狩獵者 機甲神匠 盧恩龍爵 帝國聖衛軍"),
    **_from(4302, _FOURTH_TOO),
    4316: "天帝",
}
# Baby to what it will be (rathena src/common/mmo.hpp e_job).
_GROWN: Final[dict[int, int]] = {
    **{baby: baby - 4023 for baby in range(4023, 4045)},
    4045: 23,
    **dict(enumerate((*range(4054, 4060), *range(4066, 4073), 4080, 4082, 4084, 4086), 4096)),
    4191: 4190,
    4220: 4218,
    **dict(enumerate((25, 4211, 4212, 4046, 4047, 4049, 24, 4215), 4222)),
    4238: 4048,
    4241: 4239,
    4242: 4240,
    4244: 4243,
}
_ENGLISH_FIRST = "Novice,Swordman,Mage,Archer,Acolyte,Merchant,Thief,Knight,Priest,Wizard,Blacksmith,Hunter,Assassin"
_ENGLISH_REBORN = (
    "High Novice,High Swordman,High Mage,High Archer,High Acolyte,High Merchant,High Thief,Lord Knight,High Priest,"
    "High Wizard,Whitesmith,Sniper,Assassin Cross"
)
_ENGLISH_FOURTH = (
    "Dragon Knight,Meister,Shadow Cross,Arch Mage,Cardinal,Windhawk,Imperial Guard,Biolo,Abyss Chaser,Elemental Master,"
    "Inquisitor,Troubadour,Trouvere"
)
ENGLISH: Final[dict[int, str]] = {
    **dict(enumerate(_ENGLISH_FIRST.split(","))),
    **dict(enumerate("Crusader,Monk,Sage,Rogue,Alchemist,Bard,Dancer".split(","), 14)),
    **dict(enumerate("Super Novice,Gunslinger,Ninja".split(","), 23)),
    **dict(enumerate(_ENGLISH_REBORN.split(","), 4001)),
    **dict(enumerate("Paladin,Champion,Professor,Stalker,Creator,Clown,Gypsy".split(","), 4015)),
    **{4046: "Taekwon", 4047: "Star Gladiator", 4049: "Soul Linker"},
    **dict(enumerate("Rune Knight,Warlock,Ranger,Arch Bishop,Mechanic,Guillotine Cross".split(","), 4054)),
    **dict(enumerate("Royal Guard,Sorcerer,Minstrel,Wanderer,Sura,Genetic,Shadow Chaser".split(","), 4066)),
    **{4190: "Super Novice E", 4211: "Kagerou", 4212: "Oboro", 4215: "Rebellion", 4218: "Summoner"},
    **{4239: "Star Emperor", 4240: "Soul Reaper"},
    **dict(enumerate(_ENGLISH_FOURTH.split(","), 4252)),
    **dict(
        enumerate("Sky Emperor,Soul Ascetic,Shinkiro,Shiranui,Night Watch,Hyper Novice,Spirit Handler".split(","), 4302)
    ),
}
# Names of iRO and those players use here, and what the settings have called a job all along (first_jobs).
_ALSO: Final[dict[str, int]] = {
    "初心者": 0,
    "Swordsman": 1,
    "Magician": 2,
    "十字軍騎士": 14,
    "武僧": 15,
    "鍊金術士": 18,
    "煉金術師": 18,
    "煉金術士": 18,
    "詩人": 19,
    "舞娘": 20,
    "Super Novice Extended": 4190,
    "Expanded Super Novice": 4190,
    "擴充超級初學者": 4190,
    "超級初學者（擴充）": 4190,
    "進階初心者": 4001,
    "Mastersmith": 4011,
    "Master Smith": 4011,
    "Scholar": 4017,
    "Biochemist": 4019,
    "Taekwon Kid": 4046,
    "Taekwon Master": 4047,
    "Maestro": 4068,
    "Geneticist": 4071,
    "Doram": 4218,
    "貓族": 4218,
    "夜行者": 4306,
    "影狼": 4211,
    "朧": 4212,
    "星帝": 4239,
    "反叛者": 4215,
    "Wind Hawk": 4257,
}
# These two are written shorter in the settings and in the list of the first jobs.
_SHORT: Final[dict[str, str]] = {"神槍手": "槍手", "跆拳少年少女": "跆拳", "跆拳少年": "跆拳", "跆拳少女": "跆拳"}


def _plain(text: str) -> str:
    return re.sub(r"[\s_\-'．.]+", "", text).casefold()


_BY_NAME: Final[dict[str, str]] = {
    **{_plain(name): name for name in NAMES.values()},
    **{_plain(name): NAMES[job] for job, name in ENGLISH.items()},
    **{_plain(name): NAMES[job] for name, job in _ALSO.items()},
}


def name(job_id: int | None) -> str:
    """Empty: not known. A baby is called what it will be."""
    if job_id is None:
        return ""
    return NAMES.get(_GROWN.get(job_id, job_id), "")


def canonical(text: str) -> str:
    """The name a job goes by in the settings, the quests and the presets. What is not known stays as it is."""
    found = _BY_NAME.get(_plain(text), text.strip())
    return _SHORT.get(found, found)


def ids(text: str) -> frozenset[int]:
    """All numbers of the job: on its mount, reborn before or not, and as a baby."""
    wanted = canonical(text)
    return frozenset(job for job in (*NAMES, *_GROWN) if canonical(name(job)) == wanted)
