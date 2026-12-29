"""Whether the gear that a course of the Eden Group gives is any better than what is on. A plain look at the numbers,
once before the way there; whether each piece then goes on is for ``behavior.outfit`` to say, which knows more."""

from __future__ import annotations

from collections.abc import Collection
from typing import Final

from ro_agent.behavior.situation import Situation, places_of
from ro_agent.engine.types import BagItem
from ro_agent.rules.gear_styles import STYLES
from ro_agent.rules.gear_table import GEAR, LINE_OF, LINES, Gear

# What one refinement adds, by the level of the weapon; 0 stands for armour (rathena db/re/refine.yml).
REFINEMENT: Final = (1, 2, 3, 5, 7, 8)
# A card counts for so much, for its numbers are not known here.
CARD = 15
# A weapon that is better is worth the way; of the rest so many pieces have to be.
PIECES = 2


def are_better(s: Situation, gifts: Collection[int]) -> bool:
    """Of ``gifts`` we get what our line can wear. Nothing known of us or of them: let him go."""
    line = LINE_OF.get(s.me.job_id) if s.me.job_id is not None else None
    if line is None or not gifts:
        return True
    # An archer may well hold the dagger, too.
    kinds = {"", *(kind for style in STYLES.get(line, ()) for kind in style.kinds)}
    known = [gear for item in gifts if (gear := GEAR.get(item)) is not None and gear.kind in kinds]
    ours = [gear for gear in known if gear.wearers >> LINES.index(line) & 1]
    # Its own weapon in the hand is no reason to stay away: a later course makes that one stronger (566 §5.4).
    arms = {item for item in gifts if item in GEAR and GEAR[item].kind}
    worn = [item for item in s.frame.bag if item.equipped and item.item_id not in arms]
    better = [
        gear for gear in ours if _strength(gear) > sum(_value(item) for item in worn if places_of(item) & gear.slots)
    ]
    return any(gear.kind for gear in better) or len(better) >= PIECES


def _strength(gear: Gear, refine: int = 0) -> int:
    return max(gear.power, gear.magic) + refine * REFINEMENT[gear.weapon_level]


def _value(item: BagItem) -> int:
    gear = GEAR.get(item.item_id)
    if gear is None:
        # Nobody has written down what it is, so somebody has chosen it for something.
        return CARD * 100
    return _strength(gear, item.refine or 0) + CARD * (bool(item.has_cards) + bool(item.options))
