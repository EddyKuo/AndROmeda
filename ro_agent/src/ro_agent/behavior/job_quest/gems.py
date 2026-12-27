"""Things of a quest that cast a skill nobody of our job has yet: the rainbow rubies of the warlocks' chamber. The
client aims the skill where we tell it (``target`` or ``x``, ``y`` of ``use_item``, 266 §6), and the server takes the
thing as soon as the spell begins: a broken one is gone (seen live), so they are frozen first."""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from typing import Any

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest.state import Course
from ro_agent.behavior.memory import CASTS
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.engine.types import ActionKind, BagItem, Cell, JsonValue, Priority
from ro_agent.rules.geometry import square_distance

# As far as our own spells go in such a room; these reach 11 cells.
REACH = 9
# So long until the server has begun the spell. Another skill in between takes its place, and nothing comes of it.
BEGIN_MS = 1_200
# So often nothing came of it: a client that is too old to aim it, or a server that knows no such thing.
MAX_TRIES = 3
# Whoever has less than this is dead by the next spell of our own.
WORTH_PCT = 15


def watch(s: Situation, c: Course) -> None:
    """In each frame of the trial."""
    if s.me.casting and c.gem_ms is not None and not c.gem_begun and s.now - c.gem_ms < BEGIN_MS:
        c.gem_begun, c.gem_tries = True, 0


def cast(s: Situation, c: Course, room: Mapping[str, Any], prey: Sequence[Assessed], label: str) -> Outcome:
    """None: nothing of the kind here, or none worth it now."""
    gems, me = room.get("gems") or (), s.me.cell
    if not gems or me is None:
        return None
    c.met |= {m.unit.key for m in prey}
    if s.me.casting or s.waiting(*CASTS):
        return Hold(f"{label}，等技能放完")
    if c.gem_ms is not None and not c.gem_begun and s.now - c.gem_ms < BEGIN_MS:
        return Hold(f"{label}，等寶石的魔法開始")
    if c.gem_tries >= MAX_TRIES or s.waiting(ActionKind.USE_ITEM) is not None:
        return None
    # Those of the first wave count as met when the second one comes, so this says which one it is.
    wave = max(0, len(c.met) - 1) // room["wave"]
    walls = combat.walled(s)
    for gem in gems:
        keep = gem.get("keep") or [0]
        item = next((i for i in s.frame.bag if i.item_id == gem["item"] and i.amount > 0), None)
        if item is None or item.amount <= keep[min(wave, len(keep) - 1)]:
            continue
        if s.now - c.gems.get(gem["item"], -gem["every_ms"]) < gem["every_ms"]:
            continue
        ours = [m for m in prey if m.unit.class_id in gem["against"] and not _dying(m)]
        spread, spot = gem.get("spread", 0), gem.get("at")
        aims: dict[Cell, Assessed | None] = {(spot[0], spot[1]): None} if spot else {m.unit.cell: m for m in ours}
        # Seen live: the first of these broke our own ice, and all eight came in.
        near = [
            cell
            for cell in aims
            if square_distance(me, cell) <= REACH and all(square_distance(cell, ice) > spread for ice in walls)
        ]
        if not near:
            continue
        best = max(near, key=lambda cell: (_hits(cell, ours, spread), -square_distance(me, cell)))
        if (hits := _hits(best, ours, spread)) >= gem.get("hits", 1):
            return _use(s, c, item, best, None if gem.get("ground") else aims[best], hits, label)
    return None


def _use(s: Situation, c: Course, item: BagItem, at: Cell, unit: Assessed | None, hits: int, label: str) -> Outcome:
    c.gem_ms, c.gem_begun, c.gem_tries = s.now, False, c.gem_tries + 1
    c.gems[item.item_id] = s.now
    args: dict[str, JsonValue] = {
        "index": item.index,
        "item_id": item.item_id,
        "fingerprint": item.fingerprint,
        "amount": 1,
    }
    args |= {"x": at[0], "y": at[1]} if unit is None else {"target": unit.unit.key}
    why = f"用{item.name or '寶石'}的魔法，可命中 {hits} 隻，剩 {item.amount} 個"
    return s.intent(ActionKind.USE_ITEM, args, Priority.COMBAT, label, why, None, {f"item:{item.item_id}": 1})


def _hits(centre: Cell, prey: Sequence[Assessed], spread: int) -> int:
    return sum(square_distance(centre, m.unit.cell) <= spread for m in prey)


def _dying(m: Assessed) -> bool:
    hp, most = m.unit.hp, m.unit.max_hp
    return hp is not None and bool(most) and hp * 100 < WORTH_PCT * (most or 0)
