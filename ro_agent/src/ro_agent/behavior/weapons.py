"""Nobody sells the only weapon and fights with bare hands (265 §5.16). Seen live: a ninja came with the dagger from the
change of job in the bag, sold it as gear nobody wears, and hit a zombie with its fists. What a job can hold goes on
when the right hand is empty; an archer's bows are in ``bows``."""

from __future__ import annotations

from ro_agent.behavior import bows
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules.weapon_table import HOLDERS, WEAPONS

LEFT_HAND = 32
# EFST_NOEQUIPWEAPON, SHIELD, ARMOR and HELM (rathena status.hpp): a monster has taken it off, and for a while the
# server lets nothing be put on there.
STRIPPED = {50: RIGHT_HAND, 51: LEFT_HAND, 52: 16, 53: 256}


def hold_one(s: Situation) -> Outcome:
    """None: we hold one, fight without, or have none that can be put on."""
    if s.me.job_id not in HOLDERS or "bag" in s.frame.unread or not _is_bare(s) or bows.is_told(s):
        return None
    if s.me.weapon_broken or s.memory.town.broken:
        # It is repaired and then worn again.
        return None
    if progress.is_bare(s):
        return None
    if is_stripped(s, RIGHT_HAND):
        # Three refusals, and it counted as a thing that cannot be worn. Seen live: a merchant whose axe a metaling had
        # taken off put it into the storage and went at sea otters with bare hands.
        s.skip("換上武器", "被怪卸下武器，還不能再拿")
        return None
    if s.waiting(ActionKind.EQUIP) is not None:
        return Hold("等待換上武器的結果")
    if bows.is_busy(s):
        return None
    # What a quest asks for has to be handed over, and what is worn cannot be.
    fit = [item for item in s.frame.bag if _can_wear(s, item) and item.item_id not in progress.keeps(s)]
    if not fit:
        return None
    best = max(fit, key=lambda item: (*_worth(s, item), item.refine or 0, -item.index))
    args = {"index": best.index, "item_id": best.item_id, "fingerprint": best.fingerprint}
    label = f"換上{best.name or s.label('item', best.item_id)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "手上沒有武器", None)


def is_stripped(s: Situation, slots: int) -> bool:
    return any(STRIPPED.get(status, 0) & slots for status in s.me.statuses or ())


def is_the_one(s: Situation, item: BagItem) -> bool:
    """The best we have for an empty hand; the level for it may still be to come."""
    if not _fits_job(s, item) or not _is_bare(s):
        return False
    ours = [other for other in s.frame.bag if _fits_job(s, other)]
    return all(_worth(s, item) >= _worth(s, other) for other in ours)


def _is_bare(s: Situation) -> bool:
    worn = [item for item in s.frame.bag if item.equipped and item.category == "equipment"]
    # Without a place it may be the weapon.
    return not any(_slots(item) & RIGHT_HAND or not _slots(item) for item in worn)


def _slots(item: BagItem) -> int:
    return item.equip_slots or item.wear_slots or 0


def _worth(s: Situation, item: BagItem) -> tuple[bool, int]:
    """One for both hands would take the shield off."""
    weapon = WEAPONS[item.item_id]
    shield = any(other.equipped and _slots(other) & LEFT_HAND for other in s.frame.bag)
    return not (shield and weapon.both_hands), weapon.attack


def _fits_job(s: Situation, item: BagItem) -> bool:
    bit = HOLDERS.get(s.me.job_id) if s.me.job_id is not None else None
    return bit is not None and item.item_id in WEAPONS and bool(WEAPONS[item.item_id].holders >> bit & 1)


def _can_wear(s: Situation, item: BagItem) -> bool:
    return (
        _fits_job(s, item)
        and item.amount > 0
        and not item.damaged
        and item.identified is not False
        and WEAPONS[item.item_id].level <= (s.me.base_level or 0)
        and s.memory.why_suspended(f"equip:{item.item_id}") is None
    )
