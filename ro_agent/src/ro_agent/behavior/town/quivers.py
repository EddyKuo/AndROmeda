"""Quivers: ammunition that weighs half as much until it is opened (263 §11). They count as what is in them."""

from __future__ import annotations

from collections.abc import Callable

from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town.state import count
from ro_agent.config.models import Supply
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority, StorageState
from ro_agent.rules.names import id_of
from ro_agent.rules.quiver_table import AMMUNITION, QUIVERS

# With fewer loose arrows than this the next quiver is opened, before the last one is shot.
LOW = 100
# In a row. After that it holds nothing for us until the next trip.
MAX_REFUSALS = 3
# From here on nobody can shoot. A bag has this many places.
OVERWEIGHT_PCT, BAG_SLOTS = 90, 100


def kinds(s: Situation) -> list[int]:
    """The ammunition that the settings use, what is shot first in front."""
    names = s.profile.names
    refs = [*s.config.combat.auto_ammo, *(r for r, x in s.profile.settings.items.supplies.items() if _asked(x))]
    found = [item_id for ref in refs if (item_id := id_of(names, "item", ref)) in AMMUNITION and item_id is not None]
    if s.me.ammo_item_id in AMMUNITION and s.me.ammo_item_id is not None:
        found.append(s.me.ammo_item_id)
    return list(dict.fromkeys(found))


def _asked(supply: Supply) -> bool:
    return bool(supply.min or supply.keep or supply.buy_to)


def in_use(s: Situation) -> set[int]:
    """Quivers that are neither sold nor put away."""
    used = set(kinds(s))
    return {item_id for item_id, quiver in QUIVERS.items() if quiver.ammo in used}


def _of(s: Situation, ammo: int) -> list[BagItem]:
    """In the bag, and not known to stay shut."""
    found = [b for b in s.frame.bag if b.item_id in QUIVERS and QUIVERS[b.item_id].ammo == ammo and b.amount > 0]
    return sorted((b for b in found if not _stuck(s, b.item_id)), key=lambda b: b.index)


def _stuck(s: Situation, item_id: int) -> bool:
    return s.memory.refused_times(f"item:{item_id}") >= MAX_REFUSALS


def held(s: Situation, ammo: int) -> int:
    """How much of it is in the quivers of the bag."""
    if ammo not in AMMUNITION:
        return 0
    return sum(QUIVERS[b.item_id].amount * b.amount for b in _of(s, ammo))


def to_come(s: Situation, ammo: int) -> int:
    """In quivers that the storage has, while we have still to go there: nothing is bought instead."""
    trip, town = s.memory.town.trip, s.config.town_service
    if not town.auto_storage or not town.storage_npc or (trip is not None and "storage" in trip.done):
        return 0
    return s.memory.town.quivers.get(ammo, 0)


def to_take(
    s: Situation,
    store: StorageState,
    ammo: int,
    missing: int,
    *,
    loose: bool,
    fits: Callable[[Situation, int, int], int | None],
) -> Intent | None:
    """Out of the storage, rather than loose arrows: they weigh half."""
    trip = s.memory.town.trip
    refused = trip.refused if trip is not None else {}
    for item in sorted(store.items, key=lambda i: i.index):
        quiver = QUIVERS.get(item.item_id)
        if quiver is None or quiver.ammo != ammo or item.amount <= 0 or item.item_id in refused:
            continue
        many = missing // quiver.amount if loose else -(-missing // quiver.amount)
        many = fits(s, item.item_id, min(many, item.amount)) or 0
        if many <= 0:
            continue
        args = {"index": item.index, "item_id": item.item_id, "fingerprint": item.fingerprint, "amount": many}
        label = f"領倉：{item.name or '箭筒'} × {many}"
        why = f"還差 {missing} 個{s.label('item', ammo)}，一筒 {quiver.amount} 個"
        source = s.profile.where("items", "supplies")
        return s.intent(ActionKind.STORAGE_TAKE, args, Priority.SUPPORT, label, why, source)
    return None


def open_one(s: Situation) -> Outcome:
    """The next quiver of what is being shot, before the last arrow is gone."""
    if s.config.lock_map.attack_mode == "none" or "bag" in s.frame.unread:
        return None
    ammo = _shooting(s)
    if ammo is None:
        return None
    left = count(s.frame.bag, ammo)
    boxes = _of(s, ammo) if left < LOW else []
    if not boxes:
        return None
    if any(t.args.get("item_id") in QUIVERS for t in s.context.open_tickets if t.kind is ActionKind.USE_ITEM):
        # What is left is shot meanwhile.
        return None if left else Hold("等箭筒打開")
    box, quiver = boxes[0], QUIVERS[boxes[0].item_id]
    label, source = f"打開{box.name or '箭筒'}", s.where("combat", "auto_ammo")
    if (refused := s.memory.why_suspended(f"item:{box.item_id}")) is not None:
        s.skip(label, refused, source)
        return None if left else Hold(f"{label}：{refused}，等一下再試")
    if s.waiting(ActionKind.USE_ITEM) is not None:
        return None if left else Hold(f"{label}：等上一個道具用完")
    after = (s.me.weight or 0) - quiver.weight + quiver.amount * quiver.each
    if after * 100 >= OVERWEIGHT_PCT * (s.me.max_weight or 0) or (not left and len(s.frame.bag) >= BAG_SLOTS):
        s.skip(label, "背包放不下裡面的彈藥", source)
        return None
    args = {"index": box.index, "item_id": box.item_id, "fingerprint": box.fingerprint, "amount": 1}
    why = f"{s.label('item', ammo)}剩 {left} 個，箭筒裡有 {quiver.amount} 個"
    return s.intent(ActionKind.USE_ITEM, args, Priority.SUPPORT, label, why, source, {f"item:{box.item_id}": 1})


def _shooting(s: Situation) -> int | None:
    """What is on, as long as there is any of it; after that the first kind that we have."""
    names = s.profile.names
    refs = s.config.combat.auto_ammo
    listed = [item_id for ref in refs if (item_id := id_of(names, "item", ref)) is not None]
    on = [s.me.ammo_item_id] if s.me.ammo_item_id in listed else []
    return next((a for a in (*on, *listed) if a is not None and (count(s.frame.bag, a) or held(s, a))), None)


def try_again(s: Situation) -> None:
    """A trip changes what the bag has room for."""
    for item_id in QUIVERS:
        s.memory.refusals.pop(f"item:{item_id}", None)
