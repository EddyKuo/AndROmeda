"""An archer without a bow cannot fight, and no setting has to say so (265 §5.16): the best one in the bag goes on
(``weapons``). One that is better than the bow in hand is not sold either."""

from __future__ import annotations

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import next_job
from ro_agent.engine.types import BagItem
from ro_agent.rules import job_tree
from ro_agent.rules.bow_table import ARCHERS, BOWS


def is_missing(s: Situation) -> bool:
    """No bow in the hand of an archer. Where nothing puts arrows on we could not even strike with a bow alone."""
    shoots = s.config.combat.auto_ammo or s.me.ammo_item_id or s.profile.training is not None
    return bool(shoots) and _in_hand(s) is None


def is_better(s: Situation, item: BagItem) -> bool:
    """Than the bow in hand, for the job we have or are to get; the level for it may still be to come."""
    if item.item_id not in BOWS or BOWS[item.item_id].rank > _rank_to_come(s):
        return False
    held = _in_hand(s)
    return held is None or BOWS[item.item_id].attack > BOWS[held.item_id].attack


def _in_hand(s: Situation) -> BagItem | None:
    return next((item for item in s.frame.bag if item.equipped and item.item_id in BOWS), None)


def _rank_to_come(s: Situation) -> int:
    """How far an archer the settings make of us; -1: none."""
    ranks = [-1] if s.me.job_id is None else [ARCHERS.get(s.me.job_id, -1)]
    for entry in next_job.to_come(s):
        known = job_tree.find(entry.to)
        # A job's numbers include those of the jobs after it.
        ranks.append(min((ARCHERS[job] for job in known.ids if job in ARCHERS), default=-1) if known else -1)
    return max(ranks)


def fits_job(s: Situation, item: BagItem) -> bool:
    rank = ARCHERS.get(s.me.job_id) if s.me.job_id is not None else None
    return rank is not None and item.item_id in BOWS and BOWS[item.item_id].rank <= rank
