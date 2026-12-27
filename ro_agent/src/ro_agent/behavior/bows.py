"""An archer without a bow cannot fight, and no setting has to say so (265 §5.16): the best one in the bag goes on. One
that is better than the bow in hand is not sold either."""

from __future__ import annotations

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.behavior.town import jobs, state
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules import job_tree
from ro_agent.rules.bow_table import ARCHERS, BOWS


def hold_one(s: Situation) -> Outcome:
    """None: we hold one, are no archer, or have none that can be put on."""
    if s.me.job_id not in ARCHERS or "bag" in s.frame.unread or _in_hand(s) is not None or is_told(s):
        return None
    if progress.is_bare(s):
        return None
    if not s.config.combat.auto_ammo and not s.me.ammo_item_id and s.profile.training is None:
        # Nothing puts arrows on, and with a bow alone we could not even strike.
        return None
    if s.me.weapon_broken or s.memory.town.broken:
        # It is repaired and then worn again.
        return None
    if s.waiting(ActionKind.EQUIP) is not None:
        return Hold("等待換上弓的結果")
    if is_busy(s):
        return None
    fit = [item for item in s.frame.bag if _can_wear(s, item)]
    if not fit:
        return None
    best = max(fit, key=lambda item: (BOWS[item.item_id].attack, item.refine or 0, -item.index))
    args = {"index": best.index, "item_id": best.item_id, "fingerprint": best.fingerprint}
    label = f"換上{best.name or s.label('item', best.item_id)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, "手上沒有弓，不能射箭", None)


def is_busy(s: Situation) -> bool:
    """No time to change what we wear."""
    if any(w is not None and w.open for w in (s.frame.dialog, s.frame.shop, s.frame.storage)):
        return True
    return s.waiting(*state.TALKING, *state.WINDOWS, *state.TRADES) is not None or bool(s.me.casting)


def is_better(s: Situation, item: BagItem) -> bool:
    """Than the bow in hand, for the job we have or are to get; the level for it may still be to come."""
    if item.item_id not in BOWS or BOWS[item.item_id].rank > _rank_to_come(s):
        return False
    held = _in_hand(s)
    return held is None or BOWS[item.item_id].attack > BOWS[held.item_id].attack


def _in_hand(s: Situation) -> BagItem | None:
    return next((item for item in s.frame.bag if item.equipped and item.item_id in BOWS), None)


def is_told(s: Situation) -> bool:
    """The player has said what to hold."""
    return any(rule.right_hand is not None and not rule.when_weapon_broken for rule in s.config.equip_rules)


def _rank_to_come(s: Situation) -> int:
    """How far an archer the settings make of us; -1: none."""
    ranks = [-1] if s.me.job_id is None else [ARCHERS.get(s.me.job_id, -1)]
    for entry in jobs.to_come(s):
        known = job_tree.find(entry.to)
        # A job's numbers include those of the jobs after it.
        ranks.append(min((ARCHERS[job] for job in known.ids if job in ARCHERS), default=-1) if known else -1)
    return max(ranks)


def _fits_job(s: Situation, item: BagItem) -> bool:
    rank = ARCHERS.get(s.me.job_id) if s.me.job_id is not None else None
    return rank is not None and BOWS[item.item_id].rank <= rank


def _can_wear(s: Situation, item: BagItem) -> bool:
    return (
        item.item_id in BOWS
        and item.amount > 0
        and not item.damaged
        and item.identified is not False
        and _fits_job(s, item)
        and BOWS[item.item_id].level <= (s.me.base_level or 0)
        and s.memory.why_suspended(f"equip:{item.item_id}") is None
    )
