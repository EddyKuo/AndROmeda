"""Nobody sells the only weapon and fights with bare hands (265 §5.16). Seen live: a ninja came with the dagger from the
change of job in the bag, sold it as gear nobody wears, and hit a zombie with its fists. What a job can hold goes on
when the right hand is empty. An archer cannot fight without a bow, whatever else is in the hand: see ``bows``."""

from __future__ import annotations

from ro_agent.behavior import bows
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import LEFT_HAND, Hold, Outcome, Situation, places_of
from ro_agent.behavior.town import state
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.engine.types import ActionKind, BagItem, Priority
from ro_agent.rules.bow_table import ARCHERS, BOWS
from ro_agent.rules.weapon_table import HOLDERS, WEAPONS

ANSWER_MS = 1_000


def hold_one(s: Situation) -> Outcome:
    """None: we hold one, fight without, or have none that can be put on."""
    archer = s.me.job_id in ARCHERS
    if "bag" in s.frame.unread or _is_told(s) or not (bows.is_missing(s) if archer else _is_missing(s)):
        return None
    if s.me.weapon_broken or s.memory.town.broken:
        # It is repaired and then worn again.
        return None
    if progress.is_bare(s) or s.memory.town.undressing:
        return None
    what, why = ("弓", "手上沒有弓，不能射箭") if archer else ("武器", "手上沒有武器")
    if _is_stripped(s, what):
        return None
    if s.waiting(ActionKind.EQUIP) is not None:
        return _wait_for_it(s, what)
    if is_busy(s):
        return None
    best = _best_bow(s) if archer else _best_weapon(s)
    if best is None:
        return None
    args = best.args()
    label = f"換上{best.name or s.label('item', best.item_id)}"
    return s.intent(ActionKind.EQUIP, args, Priority.SUPPORT, label, why, None)


def _best_bow(s: Situation) -> BagItem | None:
    fit = [item for item in s.frame.bag if bows.fits_job(s, item) and _can_wear(s, item, BOWS[item.item_id].level)]
    return max(fit, key=lambda item: (BOWS[item.item_id].attack, item.refine or 0, -item.index), default=None)


def _best_weapon(s: Situation) -> BagItem | None:
    # What a quest asks for has to be handed over, and what is worn cannot be.
    fit = [
        item
        for item in s.frame.bag
        if _fits_job(s, item)
        and _can_wear(s, item, WEAPONS[item.item_id].level)
        and item.item_id not in progress.asks_for(s)
    ]
    return max(fit, key=lambda item: (*_worth(s, item), item.refine or 0, -item.index), default=None)


def _can_wear(s: Situation, item: BagItem, level: int) -> bool:
    return (
        item.amount > 0
        and not item.damaged
        and item.identified is not False
        and level <= (s.me.base_level or 0)
        and s.memory.why_suspended(f"equip:{item.item_id}") is None
    )


def _is_told(s: Situation) -> bool:
    """The player has said what to hold."""
    return any(rule.right_hand is not None and not rule.when_weapon_broken for rule in s.config.equip_rules)


def _is_stripped(s: Situation, what: str) -> bool:
    """Three refusals, and it counted as a thing that cannot be worn. Seen live: a merchant whose axe a metaling had
    taken off put it into the storage and went at sea otters with bare hands."""
    if not s.is_stripped(RIGHT_HAND):
        return False
    s.skip(f"換上{what}", "被怪卸下武器，還不能再拿")
    return True


def _wait_for_it(s: Situation, what: str) -> Outcome:
    """The answer comes at once or not at all. Whoever is struck meanwhile goes on without it after a second: a quest or
    a trip may have something better to do than to stand there for ten."""
    since = max(ticket.created_ms for ticket in s.context.open_tickets if ticket.kind is ActionKind.EQUIP)
    return None if s.on_us and s.now - since >= ANSWER_MS else Hold(f"等待換上{what}的結果", yields=True)


def is_busy(s: Situation) -> bool:
    """No time to change what we wear."""
    if any(w is not None and w.open for w in (s.frame.dialog, s.frame.shop, s.frame.storage, s.frame.refine)):
        return True
    return s.waiting(*state.TALKING, *state.WINDOWS, *state.TRADES) is not None or bool(s.me.casting)


def is_the_one(s: Situation, item: BagItem) -> bool:
    """The best we have for an empty hand; the level for it may still be to come."""
    if not _fits_job(s, item) or not _is_bare(s):
        return False
    ours = [other for other in s.frame.bag if _fits_job(s, other)]
    return all(_worth(s, item) >= _worth(s, other) for other in ours)


def _is_missing(s: Situation) -> bool:
    return s.me.job_id in HOLDERS and _is_bare(s)


def _is_bare(s: Situation) -> bool:
    worn = [item for item in s.frame.bag if item.equipped and item.category == "equipment"]
    # Without a place it may be the weapon.
    return not any(places_of(item) & RIGHT_HAND or not places_of(item) for item in worn)


def _worth(s: Situation, item: BagItem) -> tuple[bool, int]:
    """One for both hands would take the shield off."""
    weapon = WEAPONS[item.item_id]
    shield = any(other.equipped and places_of(other) & LEFT_HAND for other in s.frame.bag)
    return not (shield and weapon.both_hands), weapon.attack


def _fits_job(s: Situation, item: BagItem) -> bool:
    bit = HOLDERS.get(s.me.job_id) if s.me.job_id is not None else None
    return bit is not None and item.item_id in WEAPONS and bool(WEAPONS[item.item_id].holders >> bit & 1)
