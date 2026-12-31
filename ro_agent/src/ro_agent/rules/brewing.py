"""Potions that somebody of the alchemists makes from herbs (skill 228, 配藥), and how often it works out: rathena
skill_produce_mix, db/re/produce_db.txt. One use of the skill makes one, or none; the materials are gone either way.

Only what is worth it stands here. The others cost more than they bring, whatever the level (265 §5.34)."""

from __future__ import annotations

from dataclasses import dataclass

PHARMACY, LEARNING, OVERCHARGE = 228, 227, 38
# In the bag while it is done; a bowl and a bottle go with each one.
GUIDE, BOWL, BOTTLE = 7144, 7134, 1093
GUIDE_ZENY, BOWL_ZENY, BOTTLE_ZENY = 100_000, 8, 10
YELLOW, WHITE, BLUE = 503, 504, 505
# 雪勒結晶, beside the herb in a blue one.
SCELL = 911
# What a potion weighs. The things that it is made of weigh 80 to 100.
WEIGHT = 150


@dataclass(frozen=True, slots=True)
class Brew:
    makes: int
    # One of each.
    herbs: tuple[int, ...]
    # In 10,000, on the average: the easy ones get 2,000 and up to 1,000 more by chance.
    bonus: int


BREWS = (Brew(BLUE, (510, SCELL), 0), Brew(WHITE, (509,), 2_505), Brew(YELLOW, (508,), 2_505))
MAKES = frozenset(brew.makes for brew in BREWS)
HERBS = frozenset(herb for brew in BREWS for herb in brew.herbs)
TOOLS = frozenset({GUIDE, BOWL, BOTTLE})
NAMES = {
    GUIDE: "一般藥水製作說明書",
    BOWL: "藥缽",
    BOTTLE: "空藥瓶",
    YELLOW: "黃色藥水",
    WHITE: "白色藥水",
    BLUE: "藍色藥水",
}


def chance(brew: Brew, *, learning: int, pharmacy: int, job_level: int, int_: int, dex: int, luk: int) -> float:
    """0 to 1. A Vanilmirth that has learned Instruction Change adds to it; that is left out."""
    skilled = 50 * learning + 300 * pharmacy + 20 * job_level
    return min(1.0, max(0.0, (skilled + int_ // 2 * 10 + dex * 10 + luk * 10 + brew.bonus) / 10_000))


def overcharged(pays: int, level: int) -> int:
    """What a shop gives a merchant (rathena pc_modifysellvalue)."""
    return pays * (100 + (5 + 2 * level - (level == 10) if level else 0)) // 100
