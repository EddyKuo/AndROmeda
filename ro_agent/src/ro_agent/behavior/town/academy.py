"""克里圖拉學院: registering there gives a novice, once, 300 potions, a knife and a set of armour for nothing. That is
enough for the way to the first job and well beyond it, so it comes before the first fight."""

from __future__ import annotations

from collections.abc import Sequence

from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town import talk, travel
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip
from ro_agent.engine.types import Unit
from ro_agent.rules.first_jobs import ACADEMY_GEAR, JOB_LEVEL

ERRAND, LABEL = "academy", "學院註冊"
# rathena npc/re/jobs/novice/academy.txt, Academy Receptionist#1. She takes only real novices (Class == Job_Novice).
PLACE, NOVICE = Place("iz_ac01", (100, 39)), 0
REGISTER = ("註冊入學", "Register for the Academy")
# In the menu of whoever is registered already ("End Coversation." as the script has it).
LEAVE = ("結束對話。", "End Coversation.")


def due(s: Situation) -> bool:
    """Asked once in a run: nothing in the game tells who is registered but her own menu, and what she gave."""
    if not s.config.server_features.novice_academy or s.memory.town.academy or "bag" in s.frame.unread:
        return False
    if s.me.job_id != NOVICE or (s.me.job_level or JOB_LEVEL) >= JOB_LEVEL or not s.safe:
        return False
    return not any(item.item_id in ACADEMY_GEAR for item in s.frame.bag)


def register(s: Situation, trip: Trip) -> Outcome:
    source = s.where("server_features", "novice_academy")
    if s.memory.town.talk is None and (closing := talk.close_windows(s)) is not None:
        return closing
    npc = travel.to_npc(s, PLACE, LABEL, source)
    if not isinstance(npc, Unit):
        return npc
    out = talk.converse(s, npc, ERRAND, _choose, LABEL, source)
    if out is None:
        s.memory.town.talk = None
    return out


def _choose(options: Sequence[str], menus: int) -> int | None:
    """Who is registered already is not asked again, and takes leave."""
    found = talk.pick(REGISTER)(options, menus)
    return talk.pick(LEAVE)(options, menus) if found is None and menus == 0 else found
