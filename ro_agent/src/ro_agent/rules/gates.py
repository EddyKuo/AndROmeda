"""Maps that the free warper does not go to, one gate or two behind a map that he does go to: a portal that asks for a
Base level, or somebody who lets one in (rAthena npc/re, read 2026-12-26). The client's routes know none of them.

Everybody on the way takes the first entry of each menu for yes ("Let's go!", "Go", "Sure", "Okay, I'll be back.").
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass

Cell = tuple[int, int]

#: More menus than any of these talks has. One that comes after that is none that was read here.
MOST_MENUS = 14
#: Gein tells his story on 56 pages.
MOST_PAGES = 90
#: So many conversations one of them needs before he lets one in: the first ones tell why one is there.
MOST_TALKS = 5


@dataclass(frozen=True, slots=True)
class Gate:
    #: The map before it, and the gate on that map.
    map: str
    cell: Cell
    #: Where one comes out on the map behind it.
    lands: Cell
    #: Base level that it asks for.
    level: int
    #: False: a portal, one walks onto it.
    talks: bool = True
    #: Who to talk to first, once in the life of the character, in this order. Who has nothing to say any more does no
    #: harm. None of them wants anything but the talk.
    first: tuple[tuple[str, Cell], ...] = ()


GEIN, JERRYMON = ("izlude", (132, 49)), ("prt_elib", (57, 18))

GATES: dict[str, Gate] = {
    # npc/re/quests/quests_illusion_dungeons.txt
    "ice_d03_i": Gate("ice_dun02", (150, 11), (149, 24), 120, talks=False),
    "iz_d04_i": Gate("izlude", (132, 54), (130, 227), 140, first=(GEIN, JERRYMON, GEIN, JERRYMON)),
    "iz_d05_i": Gate("iz_d04_i", (129, 232), (141, 186), 180),
    # Father Grimm tells his story in four talks and lets one in at the fifth.
    "gef_d01_i": Gate("gef_dun01", (132, 223), (114, 216), 130),
    "tur_d03_i": Gate("alberta", (211, 28), (132, 187), 150),
    "tur_d04_i": Gate("tur_d03_i", (217, 73), (99, 186), 150, talks=False),
    "ant_d02_i": Gate("anthell02", (177, 190), (172, 185), 160),
    "com_d02_i": Gate("beach_dun2", (248, 254), (249, 243), 160),
    "ein_d02_i": Gate(
        "ein_dun01",
        (189, 87),
        (168, 197),
        150,
        first=(("einbroch", (149, 242)), ("ein_dun01", (198, 79)), ("ein_dun01", (189, 85))),
    ),
    # npc/re/warps/dungeons/mag_dun.txt, ein_dun.txt
    "mag_dun03": Gate("mag_dun02", (247, 68), (120, 120), 175, talks=False),
    "ein_dun03": Gate("ein_dun02", (16, 250), (268, 279), 180, talks=False),
    # npc/re/quests/quests_exp_175.txt, quests_dungeons_200.txt
    "gl_cas01_": Gate("glast_01", (191, 273), (200, 26), 175),
    "amicitia1": Gate("ein_fild08", (158, 96), (242, 244), 215),
    "amicitia2": Gate("amicitia1", (149, 19), (146, 274), 230, talks=False),
}


def on_the_way(here: str | None, goal: str) -> Gate | None:
    """The gate to go to next. None: there is none, or we are behind the last one already."""
    here, name = (here or "").casefold(), goal.casefold()
    if _behind(here, name):
        return None
    gate = GATES.get(name)
    while gate is not None and gate.map != here and not _behind(here, gate.map) and gate.map in GATES:
        gate = GATES[gate.map]
    return gate


def maps_before(goal: str) -> frozenset[str]:
    """The maps one stands on while on the way in: those of the gates and of who has to be talked to first."""
    maps: set[str] = set()
    gate = GATES.get(goal.casefold())
    while gate is not None:
        maps |= {gate.map, *(name for name, _ in gate.first)}
        gate = GATES.get(gate.map)
    return frozenset(maps)


def _behind(here: str, goal: str) -> bool:
    """Is one there, or further in? The client's routes lead back out."""
    while here != goal and here in GATES:
        here = GATES[here].map
    return here == goal


def yes(options: Sequence[str], menus: int) -> int | None:
    return 0 if options and menus < MOST_MENUS else None
