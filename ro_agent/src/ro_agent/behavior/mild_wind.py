"""Mild Wind (TK_SEVENWIND, 溫暖的風): each of its levels puts another element on what we strike with, kicks and the
magic of the soul linkers included (rathena src/map/skills/taekwon/sevenwind.cpp, battle.cpp battle_get_magic_element).
Against the right monster that is half as much again and more, against the wrong one next to nothing. So a rule for it
without a level takes the one for the target, and does it again when the next target wants another one."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Final

from ro_agent.behavior.situation import Situation

WIND = 425
# By level: the element, and the state that shows it is on (EFST_PROPERTYGROUND and so on, 17: EFST_ASPERSIO).
WINDS: Final = {
    1: ("地", 93),
    2: ("風", 92),
    3: ("水", 91),
    4: ("火", 90),
    5: ("念", 148),
    6: ("暗", 146),
    7: ("聖", 17),
}
# Per cent by the element of the monster (rathena db/re/attr_fix.yml, level 2: most of what is hunted). What is not
# here is 100.
_HITS: Final[Mapping[str, Mapping[str, int]]] = {
    "無": {"念": 70},
    "水": {"風": 175, "火": 80, "水": 0},
    "地": {"火": 175, "風": 80, "地": 0},
    "火": {"水": 175, "地": 80, "火": 0},
    "風": {"地": 175, "水": 80, "風": 0},
    "毒": {"地": 150, "風": 150, "水": 150, "火": 150, "念": 75, "暗": 75, "聖": 75},
    "聖": {"暗": 150, "念": 80, "聖": 0},
    "暗": {"聖": 150, "念": 80, "暗": 0},
    "念": {"念": 150, "無": 70},
    "不死": {"火": 150, "聖": 150, "念": 125, "暗": 0},
}
# A change costs up to 50 SP and a moment: worth it from so many times the damage on.
WORTH_IT = 1.2


def level_for(s: Situation, learned: int) -> int | None:
    """The level the target wants. None: no target, its element is not known, or what is on will do."""
    foe = None if s.target is None else s.target.unit.element
    if foe is None:
        return None
    states = s.me.statuses or ()
    on = next((element for element, state in WINDS.values() if state in states), "無")
    hits = _HITS.get(foe, {})
    # Of two that do as much the lower one, for from the fifth on it costs 50 SP instead of 20.
    best = max(range(1, min(learned, len(WINDS)) + 1), key=lambda level: (hits.get(WINDS[level][0], 100), -level))
    return best if hits.get(WINDS[best][0], 100) >= WORTH_IT * hits.get(on, 100) else None
