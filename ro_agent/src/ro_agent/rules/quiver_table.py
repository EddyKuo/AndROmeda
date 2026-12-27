"""Made by tools/datagen/build_agent_quivers.py from the item database. Not to be changed by hand."""

from __future__ import annotations

from collections.abc import Mapping
from typing import NamedTuple


class Quiver(NamedTuple):
    ammo: int
    amount: int
    # In tenths, as in the bag: of the quiver, and of one piece of what is in it.
    weight: int
    each: int


QUIVERS: Mapping[int, Quiver] = {
    12004: Quiver(1750, 500, 250, 1),
    12005: Quiver(1770, 500, 250, 1),
    12006: Quiver(1753, 500, 250, 1),
    12007: Quiver(1765, 500, 250, 1),
    12008: Quiver(1752, 500, 250, 1),
    12009: Quiver(1751, 500, 250, 1),
    12010: Quiver(1755, 500, 250, 1),
    12011: Quiver(1756, 500, 250, 1),
    12012: Quiver(1754, 500, 250, 1),
    12013: Quiver(1767, 500, 250, 1),
    12014: Quiver(1757, 500, 250, 1),
    12015: Quiver(1762, 500, 250, 1),
    12144: Quiver(13204, 500, 350, 5),
    12145: Quiver(13206, 500, 350, 5),
    12146: Quiver(13205, 500, 350, 5),
    12147: Quiver(13207, 500, 350, 5),
    12148: Quiver(13203, 500, 350, 5),
    12149: Quiver(13200, 500, 250, 1),
    12150: Quiver(13202, 500, 250, 2),
    12151: Quiver(13201, 500, 250, 2),
    12183: Quiver(1772, 500, 250, 1),
    12575: Quiver(1773, 500, 250, 1),
    12576: Quiver(1774, 500, 250, 1),
    12637: Quiver(13208, 200, 500, 5),
    12638: Quiver(13292, 200, 2000, 20),
    12639: Quiver(13293, 200, 2000, 20),
    12640: Quiver(13291, 200, 500, 5),
    12677: Quiver(1775, 500, 100, 1),
    12678: Quiver(1776, 500, 100, 1),
    22737: Quiver(13222, 500, 250, 1),
    22738: Quiver(13221, 500, 250, 1),
    22739: Quiver(13224, 500, 350, 5),
    22740: Quiver(13226, 500, 350, 5),
    22741: Quiver(13225, 500, 350, 5),
    22742: Quiver(13227, 500, 350, 5),
    22743: Quiver(13223, 500, 350, 5),
    22744: Quiver(13215, 500, 250, 1),
    22745: Quiver(13216, 500, 250, 1),
    22746: Quiver(13217, 500, 250, 1),
    22747: Quiver(13218, 500, 250, 1),
    22748: Quiver(13219, 500, 250, 1),
    22749: Quiver(13220, 500, 250, 1),
    23061: Quiver(1764, 500, 250, 1),
    23123: Quiver(13228, 500, 250, 1),
    23124: Quiver(13229, 500, 250, 1),
    23125: Quiver(13230, 500, 250, 1),
    23126: Quiver(13231, 500, 250, 1),
    23127: Quiver(13232, 500, 250, 1),
    100174: Quiver(1763, 500, 250, 1),
}
AMMUNITION = frozenset(quiver.ammo for quiver in QUIVERS.values())
