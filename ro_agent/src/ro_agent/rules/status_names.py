"""Chinese names for the states that the files of the game have no name for: the ones our own rules ask about.

They are called after the skill that gives them. 天地一陽 and 天地一月 go on to a further step each time they are cast
(rathena src/map/skills/taekwon/risingmoon.cpp), and 玄鹿五色角 gives another state at each level.
"""

from __future__ import annotations

from typing import Final

NAMES: Final[dict[str, str]] = {
    "EFST_RISING_SUN": "天地一陽第 1 段",
    "EFST_NOON_SUN": "天地一陽第 2 段",
    "EFST_SUNSET_SUN": "天地一陽第 3 段",
    "EFST_RISING_MOON": "天地一月第 1 段",
    "EFST_MIDNIGHT_MOON": "天地一月第 2 段",
    "EFST_DAWN_MOON": "天地一月第 3 段",
    "EFST_USE_SKILL_SP_SPA": "艾斯帕",
    **{f"EFST_COLORS_OF_HYUN_ROK_{level}": f"玄鹿五色角 {level} 級" for level in range(1, 7)},
}
