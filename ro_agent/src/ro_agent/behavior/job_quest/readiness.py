"""Fit for a trial that is won with good gear only (``gear_up``): what is missing is reckoned from the shops, earned on
the ground for that, and bought, before we go in. Seen live: a lord knight of level 99 went into the first trial of the
Rune Knights with the scimitar of a novice, a cotton shirt and 15,000 Zeny, died within a minute, and tried again every
ten minutes."""

from __future__ import annotations

from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town import departure, outfitting, potions
from ro_agent.config.job_quests import QuestStep

LOOK_MS = 5_000
# So many trips for the gear. Who has bought nothing by then goes in as they are.
MAX_TRIPS = 4


def look(s: Situation, step: QuestStep) -> None:
    town = s.memory.town
    if not step.gear_up:
        if step.do != "wait":
            town.trial_gear = town.trial_zeny = 0
        return
    if s.now < town.trial_ms or "bag" in s.frame.unread:
        return
    gear = outfitting.for_a_trial(s, step.gear_up)
    town.trial_ms, town.trial_gear = s.now + LOOK_MS, gear
    cost = gear + potions.price_for_a_trial(s)
    town.trial_zeny = cost + s.config.town_service.repair_zeny + s.config.town_service.min_zeny_reserve if cost else 0


def too_poor(s: Situation, q: QuestMemory) -> bool:
    """The money for it is to be earned first: until then the quest does not lead."""
    return s.memory.town.trial_zeny > (s.me.zeny or 0) and q.geared < MAX_TRIPS


def saves(s: Situation, q: QuestMemory, name: str) -> bool:
    """The others hunt until there is enough."""
    if not too_poor(s, q):
        return False
    wanted = s.memory.town.trial_zeny
    q.label = f"{name}：下一關要好的裝備和藥水，先存到 {wanted:,} Zeny，現在有 {s.me.zeny or 0:,}"
    return True


def shop(s: Situation, q: QuestMemory, name: str) -> Outcome:
    """None: we have it, or it cannot be had."""
    if not s.memory.town.trial_gear or q.geared >= MAX_TRIPS or not s.safe:
        return None
    if not departure.can_request(s, outfitting.ERRAND):
        return None
    q.geared += 1
    return departure.start(s, outfitting.ERRAND, f"{name}：下一關要好的裝備，先去買")
