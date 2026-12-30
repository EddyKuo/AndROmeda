"""Herbs, mushrooms, ore and some others, like the two of a quest in blocks of ice: every hit takes one HP of them,
whatever it is, and they harm nobody.

The ids of rAthena's renewal monster list that stand on ordinary maps and let through one of a blow, of a shot and of a
spell alike. Another server may differ (inference).
"""

from typing import Final

ONE_A_BLOW: Final = frozenset(
    {1078, 1079, 1080, 1081, 1082, 1083, 1084, 1085, 3026, 3028, 3061, 3742, 3743, 3797, 3798}
)
