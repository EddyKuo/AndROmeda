"""One blow of the healer at each monster that the party fights. mob.cpp mob_dead gives a quarter more experience for
every further member who has hit it, and nothing for healing."""

from __future__ import annotations

from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.situation import Hold, Outcome, Situation
from ro_agent.config.routes import HEAL
from ro_agent.engine.leader import friends, is_dead
from ro_agent.engine.types import ActionKind, Priority
from ro_agent.rules.geometry import square_distance

LABEL = "補師補一下"
REACH_CELLS = 6
TRIES = 3


def one_blow_each(s: Situation) -> Outcome:
    memory = s.memory
    if memory.company.part != HEAL or s.by_hand:
        return None
    done = memory.attacking is not None and _has_hit(s, memory.attacking)
    if memory.attacking is not None and (done or not _safe(s)):
        # The client goes on hitting by itself.
        if s.waiting(ActionKind.STOP_ATTACK):
            return Hold("等待停止攻擊")
        why = "打到了，剩下交給隊友" if done else "有人要照顧"
        return s.intent(ActionKind.STOP_ATTACK, {}, Priority.COMBAT, "停止攻擊", why, s.where("party"))
    if not _safe(s):
        return None
    target = min((m for m in s.monsters if _is_due(s, m)), key=lambda m: (m.distance or 0, m.unit.key), default=None)
    if target is None:
        return None
    key = target.unit.key
    if memory.attack_goes_on(key, s.now):
        return Hold(f"打{target.label}一下，全隊多拿經驗")
    why = "每多一個隊友打過，經驗多 25%"
    return s.intent(ActionKind.ATTACK, {"target": key}, Priority.COMBAT, f"打{target.label}一下", why, s.where("party"))


def _safe(s: Situation) -> bool:
    """Nobody is to need us in the meantime."""
    pct = s.config.party.tag_hp_pct if s.config.party is not None else 70
    if s.attackers or not _is_well(s.me.hp, s.me.max_hp, pct):
        return False
    beside = [m for m in friends(s.frame) if m.unit_key is not None]
    return all(is_dead(m, s.frame) is not True and _is_well(m.hp, m.max_hp, pct) for m in beside)


def _is_well(hp: int | None, most: int | None, pct: int) -> bool:
    return hp is None or not most or hp * 100 >= most * pct


def _has_hit(s: Situation, key: str) -> bool:
    """A miss does not count, but who misses again and again leaves it at that."""
    missed = s.memory.misses.get(key, 0)
    return key in s.memory.struck_ms and (missed == 0 or missed >= TRIES)


def _is_due(s: Situation, monster: Assessed) -> bool:
    """One of ours is at it, we are not, and it may be hit."""
    key, me = monster.unit.key, s.me.cell
    if not monster.wanted or _has_hit(s, key) or me is None:
        return False
    if square_distance(me, monster.unit.cell) > REACH_CELLS:
        return False
    ours = {m.unit_key for m in friends(s.frame)}
    return any(whom == key and who in ours for who, whom in s.memory.sights.blows)
