"""Maps that the free warper does not go to, one gate or two behind a map that he does go to: a portal that asks for a
Base level, or somebody who lets one in (rAthena npc/re, read 2026-12-26). The client's routes know none of them.

Everybody on the way takes the first entry of each menu for yes ("Let's go!", "Go", "Sure", "Okay, I'll be back.").
"""

from __future__ import annotations

from collections.abc import Callable, Sequence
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
    #: Only the quests of exp_quests lead there. Nobody has hunted there without one yet, so no route picks the map.
    for_quests: bool = False
    #: A door is given up after so many talks. More of them for a guard who only looks away now and then.
    tries: int = 2
    #: The entry of his menu that opens it, counted from 0.
    entry: int = 0
    #: What is typed when he asks for a name.
    word: str | None = None

    @property
    def patient(self) -> bool:
        """His no costs nothing: he is asked again at once."""
        return self.tries > 2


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
    # The Dimensional Gap (npc/re/warps/other/dimensional_gap.txt), and under a heap of sand the hole to the Flaming
    # Basin, for whoever has been led there once (story_quests/ep14_3_01_rift.yaml).
    "dali": Gate("mid_camp", (210, 292), (141, 82), 1, for_quests=True),
    "dali02": Gate("dali", (64, 129), (66, 101), 1, talks=False, for_quests=True),
    "moro_vol": Gate("dali02", (90, 62), (136, 135), 140, for_quests=True),
    "moro_cav": Gate("moro_vol", (198, 179), (40, 50), 140, for_quests=True),
    # These let nobody in before the first talks of exp_quests/rudus.yaml and niflheim.yaml.
    "sp_rudus4": Gate("sp_rudus3", (380, 42), (370, 156), 200, for_quests=True),
    "nif_dun01": Gate("niflheim", (149, 124), (145, 85), 200, talks=False, for_quests=True),
    "nif_dun02": Gate("nif_dun01", (146, 36), (149, 23), 240, talks=False, for_quests=True),
    # npc/re/quests/garden_of_time.txt: both seals must have been opened (story_quests/garden_01_seals.yaml).
    "t_garden": Gate("xmas_fild01", (158, 246), (116, 47), 250, talks=False, for_quests=True),
    "for_dun01": Gate("t_garden", (78, 92), (159, 35), 250, for_quests=True),
    "for_dun02": Gate("t_garden", (157, 92), (33, 55), 250, for_quests=True),
    # The camp of the Rebellion and the laboratory behind it (npc/re/quests/quests_16_2.txt, npc/re/warps/dungeons/
    # slabw01.txt). He lets one in from the middle of the story on (story_quests/ep16_2_04_star.yaml).
    "que_swat": Gate("ein_fild04", (284, 332), (155, 50), 100, for_quests=True),
    "slabw01": Gate("que_swat", (155, 61), (14, 88), 100, talks=False, for_quests=True),
    # Behind the village of the grey wolves, npc/re/warps/fields/gw_fild.txt, npc/re/quests/quests_18.txt. The rope is
    # there for whoever has come so far in the story that the dailies ask for (story_quests/ep18_03_oz.yaml).
    "gw_fild01": Gate("wolfvill", (276, 25), (25, 101), 170, talks=False, for_quests=True),
    "gw_fild02": Gate("gw_fild01", (135, 9), (122, 385), 170, talks=False, for_quests=True),
    "oz_dun01": Gate("gw_fild01", (279, 335), (27, 188), 170, for_quests=True),
    "oz_dun02": Gate("oz_dun01", (112, 30), (142, 279), 170, talks=False, for_quests=True),
}


#: Doors between two floors of one and the same map: nobody walks through, somebody has to be asked, and opens at one
#: entry of his menu, mostly the first. The client's routes know the ways of the map, but not these.
DOORS: dict[str, tuple[Gate, ...]] = {
    # npc/re/quests/quests_17_1.txt: out over the fence for everybody, in for whoever has seen the four places outside.
    "sp_rudus": (Gate("sp_rudus", (197, 272), (197, 288), 130), Gate("sp_rudus", (197, 282), (197, 267), 130)),
    # The back room of the bar, once the quest 7859 is over.
    "pub_cat": (Gate("pub_cat", (104, 106), (150, 105), 130),),
    # npc/re/quests/quests_16_2.txt: behind the shop of the Nemieri, from terra_gloria_main 15 on.
    "rebel_in": (Gate("rebel_in", (24, 45), (40, 43), 110),),
    # npc/quests/quests_lighthalzen.txt: into the slum and out of it. Without the pass (story_quests/
    # lighthalzen_01_friends.yaml) the guards look away once in six talks, and sleep from 22 to 2 o'clock.
    "lighthalzen": (
        Gate("lighthalzen", (267, 200), (303, 229), 1, tries=110),
        Gate("lighthalzen", (294, 223), (260, 199), 1, tries=110),
    ),
    # npc/re/quests/quests_eclage.txt: the prison in the palace. The guard lets in who works for the king (after
    # story_quests/eclage_01_king.yaml), the one inside lets everybody out who has 1,000 of his weight to spare.
    # Whoever has gone past him once is asked whom he visits, and any name but Clever's brings the same menu.
    "ecl_in02": (
        Gate("ecl_in02", (98, 32), (126, 115), 120),
        Gate("ecl_in02", (133, 115), (98, 29), 1, entry=1, word="吳虎路"),
    ),
    # npc/re/quests/quests_17_2.txt: a rebel before the room of Elena, from ep17_2_main 28 on. The way out is a warp.
    "ba_in01": (Gate("ba_in01", (35, 142), (28, 144), 130),),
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


def is_behind(here: str, goal: str) -> bool:
    """Further in than that: whoever has no way back from the client has to fly home."""
    return here != goal.casefold() and _behind(here, goal.casefold())


def yes(options: Sequence[str], menus: int) -> int | None:
    return 0 if options and menus < MOST_MENUS else None


def opens(gate: Gate) -> Callable[[Sequence[str], int], int | None]:
    """Seen in the script of the prison of Eclage: the first entry of the guard inside is only a look around."""
    return lambda options, menus: gate.entry if len(options) > gate.entry and menus < MOST_MENUS else None
