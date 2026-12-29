"""Hiring something that is no item: a pushcart, a Peco Peco, a falcon. The frame shows whether we have it."""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass

from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import goods, talk
from ro_agent.behavior.town.money import For
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import Unit

LEAVE = ("取消", "離開", "結束", "Cancel", "Quit")
# What somebody has once refused they will refuse in a moment, too.
AGAIN_MS = 1_800_000
SETTLE_MS = 3_000


@dataclass(frozen=True, slots=True)
class Rental:
    errand: str
    thing: str
    fee: int
    options: tuple[str, ...]


def put_off(s: Situation, rental: Rental) -> bool:
    return bool(s.memory.town.unrented.why_not(rental.errand, s.now))


def hire(s: Situation, trip: Trip, npc: Unit, rental: Rental, has: Callable[[], bool]) -> Outcome:
    """None: we have it, or will not get it now."""
    town, left, label = s.memory.town, goods.budget(s, For.FEE), f"租{rental.thing}"
    if town.talk is None and left < min(rental.fee, s.me.zeny or 0):
        trip.note(f"設定.yaml 的花費上限只剩 {left:,} Zeny 可以花，不夠{label}")
        town.unrented.put_off(rental.errand, until_ms=s.now + AGAIN_MS)
        return None

    def choose(options: Sequence[str], menus: int) -> int | None:
        # The Kafra comes back to her first menu, also after a refusal: twice is the service and yes to the fee.
        found = None if has() or menus >= 4 else talk.pick(rental.options)(options, menus)
        return talk.pick(LEAVE)(options, menus) if found is None else found

    out = talk.converse(s, npc, rental.errand, choose, label, None)
    if out is not None and not isinstance(out, Halt):
        return out
    said = town.talk
    if out is None and not has() and said is not None and s.now - said.last_ms < SETTLE_MS:
        return Hold(f"{label}：等{rental.thing}出現")
    if not has():
        words = talk.last_words(said.text) if said is not None else ""
        trip.note(f"沒有租到{rental.thing}" + (f"，NPC 說「{words}」" if words else ""))
        town.unrented.put_off(rental.errand, until_ms=s.now + AGAIN_MS)
    town.talk = None
    return None
