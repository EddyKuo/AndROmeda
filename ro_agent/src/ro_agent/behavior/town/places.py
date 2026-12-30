"""Where things are, as the settings write it."""

from __future__ import annotations

from collections.abc import Collection
from dataclasses import dataclass

from ro_agent.config.profile import NameTable
from ro_agent.engine.types import Cell, Frame, Unit, UnitKind
from ro_agent.rules import map_names
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import map_key

# How far from the written place its NPC may stand: scripts of other versions are a cell or two off.
NPC_SLACK = 2


@dataclass(frozen=True, slots=True)
class Place:
    map: str
    cell: Cell

    def __str__(self) -> str:
        # 0, 0 stands for anywhere on the map.
        return map_names.told(self.map, None if self.cell == (0, 0) else self.cell)


def parse_place(text: str) -> Place | None:
    """ "prontera 151 29"; None when it is not written like that. A shop may have a fourth part (menu_entry)."""
    parts = text.split()
    if len(parts) not in (3, 4) or not all(p.isascii() and p.isdigit() for p in parts[1:]):
        return None
    return Place(parts[0], (int(parts[1]), int(parts[2])))


def menu_entry(text: str) -> int | None:
    """Of "prt_in 162 135 1": which entry of the NPC's menu opens the shop, from 0 on. None: there is no menu."""
    parts = text.split()
    return int(parts[3]) - 1 if len(parts) == 4 else None


def same_map(names: NameTable, seen: str | None, ref: str | None) -> bool:
    """``ref`` is a name from the settings, maybe the one that players know; ``seen`` is what the client gives."""
    if seen is None or ref is None:
        return False
    return map_key(seen) in (map_key(ref), map_key(names.label("map", ref)))


# WARPNPC and HIDDEN_WARP_NPC (rAthena src/map/npc.hpp): what stands there has no picture to click.
UNSEEN = frozenset({45, 139})


def npc_at(frame: Frame, place: Place, mute: Collection[str] = ()) -> Unit | None:
    """The NPC on that cell, else the nearest one close by. Of two on one cell not the one who only feels our steps.
    Seen live: five of us spoke to the invisible one below Jerrymon, who never answers, and walked off again. Nor one of
    those who have not answered (``mute``)."""
    near = [
        (square_distance(unit.cell, place.cell), unit.class_id in UNSEEN or unit.key in mute, unit.key, unit)
        for unit in frame.units
        if unit.kind is UnitKind.NPC and square_distance(unit.cell, place.cell) <= NPC_SLACK
    ]
    return min(near, key=lambda found: found[:3])[3] if near else None
