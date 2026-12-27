"""How far the skills reach that a boss should not be stood next to."""

from __future__ import annotations

from typing import Final

# As far as a unit is seen.
FULL_SIGHT: Final = 14
# When nothing is known about the skill.
UNKNOWN_REACH: Final = 9

#: Skill id to the cells around its centre, at the highest level: splash, or layout and range of the ground unit, in
#: rAthena's renewal skill list. A lower level may reach less far; another server may differ (inference).
BLAST_CELLS: Final[dict[int, int]] = {
    83: 6,  # Meteor Storm: falls within 3 cells, each hits 3 around
    85: 8,  # Lord of Vermilion
    89: 5,  # Storm Gust
    174: 3,
    539: 3,
    541: 3,
    653: 13,  # Earthquake
    **dict.fromkeys(range(654, 659), 3),  # the breaths, around their target
    661: 7,
    662: FULL_SIGHT,  # Hell's Judgement
    **dict.fromkeys(range(663, 669), FULL_SIGHT),  # wide-area ailments
    670: 14,
    677: FULL_SIGHT,
    678: FULL_SIGHT,
    679: 13,
    680: 13,
    708: 9,
    712: 5,
    720: 9,
    721: 7,
    724: 3,
    725: 2,
    731: 4,
    733: 3,
    736: 5,
    737: 13,
    739: 3,
    768: FULL_SIGHT,
    770: 2,
    2213: 6,
}


def reach_of(skill_id: int) -> int:
    return BLAST_CELLS.get(skill_id, UNKNOWN_REACH)
