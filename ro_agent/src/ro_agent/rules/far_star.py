"""The island where every Doram begins (rAthena npc/re/custom/lasagna/lasagna_npcs.txt, read 2026-12-26). No way leads
off it but the ship, and a new Doram has not the money for that."""

from __future__ import annotations

MAPS = frozenset({"lasagna", "lasa_fild01", "lasa_fild02", "lasa_in01"})
TOWN = "lasagna"
#: Whoever sells tickets on the pier, and the dealer with a menu before his shop.
SAILOR, DEALER = (205, 325), (165, 125)
#: What a Doram pays, and what everybody else does.
FARE_DORAM, FARE = 200, 2_000
#: As the menus have it here, on twRO's translation and in the script.
TO_IZLUDE = ("前往依斯魯得島", "To Izlude")
SELL = ("賣掉身上的東西", "Sell your belongings")
DORAM = 4218


def is_there(map_name: str | None) -> bool:
    return (map_name or "").casefold() in MAPS


def fare(job_id: int | None) -> int:
    return FARE_DORAM if job_id == DORAM else FARE
