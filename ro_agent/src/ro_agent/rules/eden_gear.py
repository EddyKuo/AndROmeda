"""What the courses of the Eden Group give to wear (npc/re/quests/eden/eden_quests.txt; doc 565 §6.1, 566 §5.2).

It weighs nothing, no storage takes it and it cannot be dropped, and a shop pays 0 Zeny for it. Each course is done only
once, so it is worth keeping until the rebirth: a high novice wears the first of it from Base 7 on.
"""

from __future__ import annotations

from typing import Final

EDEN_GEAR: Final = frozenset(
    {
        *(2456, 2560, 5583, 15009),
        *(1192, 1650, 1699, 1747, 2457, 13050, 13112, 13423, 15010, 16004),
        *(1193, 1651, 1748, 2458, 13051, 13113, 13424, 15011, 16005, 26100),
        *(2473, 2571, 15031, 18514),
        *(1197, 1289, 1391, 1434, 1583, 1658, 1831, 1931, 1986, 13066, 13114, 13310, 13434, 16014, 18106, 26101),
    }
)
