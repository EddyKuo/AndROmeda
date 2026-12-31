"""Every weapon, shield, headgear, body armour, garment and shoes, with what it is worth and who can wear it; and which
weapons a skill can be used with (tables/gear.json)."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple

from ro_agent.rules.tables import read


class Gear(NamedTuple):
    # Bits of the places it takes, all of them at once.
    slots: int
    # Attack of a weapon, defence of the rest.
    power: int
    magic: int
    # For cards.
    holes: int
    # 1 to 5; 0: no weapon.
    weapon_level: int
    # Base level from which, and up to which (0: no end), it can be worn.
    level: int
    until: int
    # 0: it has only its numbers. 1: it does something besides. 2: it changes an element.
    own: int
    # As in gear_styles; empty: no weapon.
    kind: str
    # In tenths, as the game counts.
    weight: int
    # The bit at the place of a line in LINES is set: it can wear this.
    wearers: int
    # Which forms of a job can, as ITEMJ_* of rAthena; 0: all.
    classes: int = 0


_TABLE = read("gear")

# A job and those after it, by the name of the first. In the order of the bits of Gear.wearers.
LINES: tuple[str, ...] = tuple(_TABLE["lines"])
# Job id to its line.
LINE_OF: Mapping[int, str] = {int(job): line for job, line in _TABLE["line_of"].items()}
GEAR: Mapping[int, Gear] = {int(item): Gear(*row) for item, row in _TABLE["gear"].items()}
# What the shops of the towns have, by its name.
SOLD: Mapping[int, str] = {int(item): name for item, name in _TABLE["sold"].items()}
# Skills that ask for a weapon, and the kinds that will do.
SKILL_KINDS: Mapping[int, tuple[str, ...]] = {
    int(skill): tuple(kinds) for skill, kinds in _TABLE["skill_kinds"].items()
}
MAGIC_SKILLS: frozenset[int] = frozenset(_TABLE["magic_skills"])
