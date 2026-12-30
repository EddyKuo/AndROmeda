"""The hunt for a piece of the gear list, and having one made (config/gear_goals.py). Which one is done now, and when it
is left alone. Which way is worth it is for town/gear_goals.py to say.

They come after the quests for a job and for a skill, and before those of the Eden Group."""

from __future__ import annotations

from ro_agent.behavior.job_quest import offers
from ro_agent.behavior.job_quest.state import Pieces
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import gear_goals, goods
from ro_agent.config.gear_goals import Way
from ro_agent.config.job_quests import JobQuest
from ro_agent.config.plan_name import PlanName
from ro_agent.config.routes import MONEY

MINUTE = 60_000
# Frames farther apart than this are a pause.
PAUSE_MS = 5_000


def find(s: Situation) -> JobQuest | None:
    """The one to be done now. Asked once in each look (choice.py)."""
    if not s.profile.gear_goals.careers:
        return None
    p = s.memory.pieces
    gone, p.seen_ms = s.now - p.seen_ms, s.now
    if p.began is None and s.me.zeny is not None and "bag" not in s.frame.unread:
        p.began = goods.worth(s), s.context.counters.get("zeny_spent", 0), s.context.active_ms
    quest = s.profile.gear_goals.pieces.get(_find(s, p, gone if 0 <= gone <= PAUSE_MS else 0))
    return gear_goals.as_many_as_needed(s, quest) if quest is not None else None


def give_up(s: Situation) -> str:
    """The one we are at does not work out. Empty: we are at none."""
    if s.quest is None or not s.quest.piece:
        return ""
    s.memory.pieces.rests.put_off(s.quest.name, until_ms=s.now + s.profile.settings.items.gear.goal_again_min * MINUTE)
    s.memory.pieces.name = ""
    return s.quest.goal


def is_over(s: Situation) -> bool:
    """None of its steps fits: we have it."""
    return s.quest is not None and s.quest.piece > 0


def _find(s: Situation, p: Pieces, gone: int) -> str:
    if s.frame.quests is None or {"quests", "bag"} & set(s.frame.unread) or s.me.map is None:
        return ""
    ways = {plan.way.piece: plan.way for plan in gear_goals.plans(s) if plan.way is not None and plan.way.piece}
    _tell(s)
    if not ways or not _may_leave(s):
        p.name = p.name if ways else ""
        return ""
    if p.name not in ways:
        # After a restart the settings tell that we were at it.
        at_it = PlanName.parse(s.profile.name).sought
        name = next((name for name in ways if at_it.startswith(name)), "")
        if not name and ((s.memory.town.trip is None and not s.safe) or goods.is_poor(s)):
            p.name = ""
            return ""
        p.name, p.ms, p.deaths = name or next(iter(ways)), 0, s.context.counters.get("deaths", 0)
        p.made = 0
    else:
        p.ms += gone
    return "" if _is_too_much(s, p, ways[p.name]) else p.name


def _is_too_much(s: Situation, p: Pieces, way: Way) -> bool:
    died, goal = s.context.counters.get("deaths", 0) - p.deaths, s.profile.gear_goals.pieces[p.name].goal
    rule = s.profile.settings.items.gear
    if died < rule.goal_max_deaths and p.ms < gear_goals.most_ms(s, way):
        return False
    why = f"已經倒下 {died} 次" if died >= rule.goal_max_deaths else f"花了 {p.ms // MINUTE} 分鐘還沒拿到"
    later = f"升 {rule.goal_again_levels} 級再試"
    s.skip(goal, f"{why}，先回去練功，{later}")
    p.rests.put_off(p.name, level=(s.me.base_level or 0) + rule.goal_again_levels, why=f"{why}，{later}")
    p.name = ""
    return True


def _may_leave(s: Situation) -> bool:
    plan = s.profile.training
    if (plan.named or plan.aim) if plan is not None else s.config.lock_map.map is not None:
        # The player has named the maps, or wants a single one.
        return False
    saves = plan is not None and (plan.current or "").endswith(MONEY)
    return offers.can_leave(s) and not saves and not offers.is_saving(s) and not offers.is_new_to_the_job(s)


def _tell(s: Situation) -> None:
    """What is still missing, and why nothing is done for it."""
    for plan in gear_goals.plans(s):
        if plan.way is None:
            s.skip(f"裝備清單「{plan.goal.name}」", plan.why)
