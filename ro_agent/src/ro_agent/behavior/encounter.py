"""A boss fight: is it on, what if the healer falls, and where did the boss go (263 §9)."""

from __future__ import annotations

from ro_agent.behavior.escape import get_away
from ro_agent.behavior.memory import near
from ro_agent.behavior.monsters import on_fight_map
from ro_agent.behavior.movement import crosses_avoid_zone, on_the_way, text, walk
from ro_agent.behavior.sights import on_the_way_back
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.engine.leader import friends, is_dead, is_elsewhere
from ro_agent.engine.types import PartyMember, Priority
from ro_agent.rules.roles import role_of

# How long a boss that left our sight is looked for, and how near we go to where it was.
LOOK_MS = 30_000
LOOK_CELLS = 3


def is_on(s: Situation) -> bool:
    """The rules of the fight hold: right map, and the boss there or only just out of sight."""
    encounter = s.config.encounter
    if encounter is None:
        return False
    here = not encounter.allow_maps or on_fight_map(s.me.map, s.profile)
    return here and (encounter.boss is None or s.memory.sights.boss is not None)


def healers(s: Situation) -> list[PartyMember]:
    return [m for m in friends(s.frame) if role_of(m.job_id) == "healer" and not is_elsewhere(m, s.frame)]


def healer_down(s: Situation) -> Outcome:
    encounter = s.config.encounter
    if encounter is None or not encounter.retreat_on_healer_dead or not is_on(s) or s.me.casting is not False:
        return None
    if role_of(s.me.job_id) == "healer":
        # We are the one who can raise the others.
        return None
    all_of_them = healers(s)
    dead = [m for m in all_of_them if is_dead(m, s.frame)]
    if len(dead) < len(all_of_them):
        return None
    if dead:
        why = f"補師{'、'.join(m.name for m in dead)}倒下"
    elif s.memory.sights.healer_fell and (away := on_the_way_back(s.frame)):
        why = f"補師{'、'.join(m.name for m in away)}復活後還沒走回來"
    else:
        return None
    source = s.where("encounter", "retreat_on_healer_dead")
    return on_the_way(get_away(s, "healer_dead", why, source, fly=False))


def look_for_boss(s: Situation) -> Outcome:
    """Out of sight is not dead. Go and look once where it was; what is found under another key is another boss."""
    boss = s.memory.sights.boss
    if boss is None or boss.lost_ms is None or not is_on(s) or s.config.party_follow.enabled:
        return None
    if s.memory.sights.landings and crosses_avoid_zone(s, boss.cell):
        # Its cast is not over yet.
        return None
    if s.now - boss.lost_ms > LOOK_MS or near(s.me.cell, boss.cell, LOOK_CELLS) or crosses_avoid_zone(s, boss.cell):
        s.memory.sights.boss = None
        return None
    reason = f"王離開視線 {(s.now - boss.lost_ms) // 1000} 秒，沒有看到倒下，去最後的位置看一次"
    return walk(s, boss.cell, Priority.MOVE, f"找王 {text(boss.cell)}", reason, s.where("encounter", "boss"))
