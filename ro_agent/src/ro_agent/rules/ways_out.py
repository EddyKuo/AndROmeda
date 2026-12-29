"""Who takes one away for nothing from the maps that no portal leads home from (rAthena npc/, read 2026-12-26). The
client's routes know the portals only, and of the ships only those that name their price.

From the other side of the rift (mid_camp, Manuk, Splendide) nobody leads home: the guard there leads to moc_fild20, and
out of that only a quest does. But the cats take one to Mora, for much money, and a dealer there has wings.

Nearly everybody here takes the first entry of each menu for yes ("Back to Alberta", "Yes.", "Escape.", "Leave"), as at
the gates; for the others there is ``says``.
"""

from __future__ import annotations

from collections.abc import Iterable, Mapping
from dataclasses import dataclass
from functools import lru_cache

from ro_agent.rules.one_way_table import ONE_WAY, PORTALS

Cell = tuple[int, int]


@dataclass(frozen=True, slots=True)
class Exit:
    map: str
    cell: Cell
    #: The map where one is set down.
    to: str
    #: False: one walks onto it.
    talks: bool = True
    #: What it costs.
    fare: int = 0
    #: What the entry of each menu holds, in the client's words or the server's. Empty: it is the first one.
    says: tuple[str, ...] = ()


def _paid(name: str, spoken: str, zeny: str) -> tuple[str, ...]:
    """The cats name each place twice: once for canned food, once for money. The client shows
    「史波浪壯麗附近（10,000 Zeny）」 (seen live)."""
    return (f"{name} ({zeny} Zeny", f"{spoken}（{zeny} Zeny")


EXITS = (
    # The ships back: npc/cities, npc/re/cities, npc/quests/quests_alberta.txt, npc/re/quests/quests_rockridge.txt
    Exit("amatsu", (194, 79), "alberta"),
    Exit("ayothaya", (152, 68), "alberta"),
    Exit("brasilis", (316, 57), "alberta"),
    Exit("dewata", (229, 49), "alberta"),
    Exit("gon_fild01", (255, 79), "alberta"),
    Exit("lou_fild01", (190, 100), "alberta"),
    Exit("malaya", (276, 55), "alberta"),
    Exit("moscovia", (166, 53), "alberta"),
    Exit("tur_dun01", (165, 29), "alberta"),
    Exit("harboro1", (60, 215), "alberta"),
    Exit("izlu2dun", (108, 27), "izlude"),
    Exit("odin_tem01", (93, 146), "hugel"),
    # Out of a dungeon: npc/quests/quests_amatsu.txt, quests_ayothaya.txt, quests_niflheim.txt,
    # npc/re/quests/quests_dewata.txt, npc/re/warps/dungeons/iz_dun.txt
    Exit("ama_dun01", (229, 7), "ama_in02"),
    Exit("ayo_fild02", (25, 154), "ayo_fild01"),
    Exit("nif_in", (188, 168), "umbala"),
    Exit("dew_dun01", (292, 164), "dewata"),
    Exit("iz_dun05", (142, 190), "iz_dun04"),
    # npc/re/quests/quests_morocc.txt: the cat in the first hall of the pyramid's bad dream
    Exit("moc_prydn1", (94, 98), "moc_prydb1"),
    # npc/re/quests/quests_illusion_dungeons.txt. Jerrymon on iz_d04_i lets nobody out who has not done his quest.
    Exit("pay_d03_i", (140, 46), "pay_dun03"),
    Exit("tur_d03_i", (132, 194), "alberta"),
    Exit("ein_d02_i", (161, 189), "ein_dun01"),
    Exit("gef_d01_i", (112, 228), "gef_dun01"),
    Exit("iz_d05_i", (141, 188), "iz_d04_i"),
    Exit("ice_d03_i", (149, 19), "ice_dun02", talks=False),
    # npc/re/quests/eden/eden_common.txt: back to the town where one came in, else to Prontera.
    Exit("moc_para01", (30, 10), "prontera", talks=False),
    # The halls of the third jobs, that nobody walks out of (behavior/job_quest has the way out at the end of the quest,
    # but not for whoever starts anew there): npc/kafras/functions_kafras.txt and npc/re/jobs/3-1/ranger.txt
    Exit("job3_rune01", (92, 62), "izlude", fare=600, says=("使用傳送服務", "Use Teleport Service", "-> 600")),
    Exit("job3_arch02", (273, 235), "job3_arch01"),
    # A warp of the server's, but not one that the client knows.
    Exit("job3_arch01", (29, 24), "odin_tem02", talks=False),
    # To Splendide, from where nobody gets home on foot: but there are monsters before the town.
    Exit("spl_in02", (78, 110), "splendide"),
    Exit("job3_rang01", (90, 43), "alberta", says=("Please let me be out",)),
    # Beyond the rift. npc/re/warps/other/dimensional_gap.txt: for nothing, to where there are monsters to earn the fare
    # from; npc/re/quests/quests_eclage.txt: the cats; npc/re/warps/fields/bif_fild.txt: a hole that asks first.
    Exit("mid_camp", (210, 292), "dali"),
    Exit("mid_camp", (207, 234), "spl_fild02", fare=10_000, says=_paid("Near Splendide", "史波浪壯麗附近", "10,000")),
    Exit("spl_fild02", (53, 242), "bif_fild02", fare=55_000, says=_paid("Entrance to Mora", "穆拉入口", "55,000")),
    Exit("bif_fild02", (285, 332), "mora"),
)
#: To be set down in another land is not to be at home: so many portals more than a wing.
ON_FOOT = 6


@dataclass(frozen=True, slots=True)
class Way:
    #: What to go to first: somebody who lets us out, or the dealer in wings.
    first: Exit | None
    #: The map of that dealer, when no exit comes before him.
    dealer: str | None
    #: Portals and exits to the end of it.
    far: int


def is_one_way(name: str) -> bool:
    return name in ONE_WAY or name in _MAPS


def exits_at(here: str, closed: Iterable[Exit] = (), zeny: int = 0) -> list[Exit]:
    shut = frozenset(closed)
    return [e for e in EXITS if e.map == here and e not in shut and e.fare <= zeny]


@lru_cache(maxsize=32)
def portals_from(here: str) -> Mapping[str, int]:
    """The maps that one gets to on foot, and through how many portals."""
    found, todo = {here: 0}, [here]
    for name in todo:
        for to in PORTALS.get(name, ()):
            if to not in found:
                found[to] = found[name] + 1
                todo.append(to)
    return found


def find(
    here: str, dealers: Iterable[str], closed: Iterable[Exit] = (), home: Iterable[str] = (), zeny: int = 0
) -> Way | None:
    """The shortest way to a wing, or to where home can be walked to (``home``: these maps count as such).

    ``dealers``: those whom we have the money for. ``zeny``: for the fares."""
    sells, shut, near = frozenset(dealers), frozenset(closed), frozenset(home)
    out: Mapping[str, list[Exit]] = {name: exits_at(name, shut, zeny) for name in _MAPS}
    firsts: dict[str, Exit | None] = {here: None}
    found, todo, best = {here: 0}, [here], None
    for name in todo:
        far, first = found[name], firsts[name]
        if name in sells:
            way = Way(first, None if first is not None else name, far)
        elif not is_one_way(name) or name in near:
            way = Way(first, None, far + ON_FOOT)
        else:
            way = None
        if way is not None and (first is not None or way.dealer is not None) and (best is None or way.far < best.far):
            best = way
        if way is not None and name not in sells:
            # From here the client's own routes go on.
            continue
        steps = [(to, first) for to in PORTALS.get(name, ())]
        steps += [(e.to, first or e) for e in out.get(name, ())]
        for to, by in steps:
            if to not in found:
                found[to], firsts[to] = far + 1, by
                todo.append(to)
    return best


_MAPS = frozenset(e.map for e in EXITS)
