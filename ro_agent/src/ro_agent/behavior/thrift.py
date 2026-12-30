"""When there are not SP enough for everything, they go into the skill that does most with them.

A list of attacks begins with the best one, and each skill has a share of the SP under which it is left alone. Where a
weak skill further down had the lower share, it took every point that came back, and the strong one above it never had
its turn again. Seen live: a wind hawk of Base 200 between 20 and 25 % for five minutes, 188 Double Strafes of 3,000
and not one Crescive Bolt, which does 365,000 for five times the SP; three monsters fell. So for as long as the weak one
would be cast, the strong one may be as well, and it goes first.

How strong a skill is nobody has to write down: it is what ours did here (Memory.power). What the player wrote in the
settings stays as it is.
"""

from __future__ import annotations

from collections.abc import Iterator

from ro_agent.behavior.situation import Situation
from ro_agent.behavior.steal import THEFTS
from ro_agent.config.models import RecoveryItem, SkillRule
from ro_agent.config.values import Amount
from ro_agent.engine.types import SkillState
from ro_agent.rules.names import id_of

# SP come back once in so many seconds, twice as many for who sits (rathena conf/battle/player.conf,
# natural_healsp_interval; status.cpp status_calc_regen).
REGEN_SEC = 8


def is_built_in(s: Situation, *path: str | int) -> bool:
    source = s.profile.where(*path)
    return source is not None and source.file.startswith("presets/")


def is_held_back(s: Situation, rule: SkillRule, skill: SkillState) -> bool:
    """The SP are what keeps it from us, whatever else does."""
    have = s.me.sp
    return have is not None and have < _least(s, rule, skill)


def _least(s: Situation, rule: SkillRule, skill: SkillState) -> int:
    """With so many SP the rule lets it be cast."""
    cost, most = skill.sp_cost or 0, s.me.max_sp
    above = 0 if rule.sp_above is None else (_floor(rule.sp_above, most) + 1)
    after = 0 if rule.min_sp_after is None else (rule.min_sp_after.reserve(most) or 0)
    return max(above, after + cost)


def _floor(limit: Amount, most: int | None) -> int:
    return limit.value * (most or 0) // 100 if limit.percent else limit.value


def does_more(s: Situation, strong: SkillState, weak: SkillState, hp: int | None) -> bool:
    """For the same SP, against something that has ``hp`` left. One of ours that was not seen yet is tried once: the
    weak one first, for it is allowed, then the strong one, for the list has it above."""
    if not strong.sp_cost or not weak.sp_cost:
        return False
    blow, small = s.memory.per_cast(strong.skill_id), s.memory.per_cast(weak.skill_id)
    if small is None:
        return False
    if blow is None:
        return hp is None or hp > small
    if blow <= small:
        return False
    # More for the same SP by a margin, for skills are not alike from blow to blow.
    margin = s.config.combat.sp_saving_times
    if hp is not None and hp > 0:
        return small == 0 or strong.sp_cost * _casts(hp, blow) * margin <= weak.sp_cost * _casts(hp, small)
    return small * strong.sp_cost * margin <= blow * weak.sp_cost


def _casts(hp: int, blow: int) -> int:
    return -(-hp // blow)


def comes_soon(s: Situation, cost: int) -> bool:
    """So many SP are there before long, without a bottle. A weak skill waits for that; plain blows go on meanwhile."""
    have, most = s.me.sp, s.me.max_sp
    if have is None or most is None or cost > most or s.no_regen:
        return False
    base, more, _ = (s.me.stats or {}).get("int", (0, 0, 0))
    each = 1 + (base + more) // 6 + most // 100
    return (cost - have) * REGEN_SEC <= each * s.config.combat.sp_wait_sec


def sooner(s: Situation, rule: RecoveryItem, index: int) -> Amount | None:
    """A limit of the settings for a bottle that lies under what the last of our attacks asks for: it would never be
    opened, for with fewer SP nothing is cast that uses any. None: it is good as it is."""
    if s.target is None or rule.sp_below is None or rule.mine or rule.hp_below is not None:
        return None
    if not is_built_in(s, "config", "recovery_items", index):
        return None
    least = min(_wanted(s), default=0)
    # Under a higher limit SP are kept for something else, a heal mostly, and no bottle is opened for an attack.
    if least * 100 > s.config.combat.sp_drink_at_most_pct * (s.me.max_sp or 0) or least <= (
        rule.sp_below.reserve(s.me.max_sp) or 0
    ):
        return None
    return Amount(least)


def _wanted(s: Situation) -> Iterator[int]:
    for rule in s.config.attack_skills:
        skill_id = id_of(s.profile.names, "skill", rule.skill)
        skill = s.learned(skill_id)
        if (
            skill is not None
            and skill.sp_cost
            and skill_id not in THEFTS
            and skill.level >= (rule.learned_at_least or 1)
        ):
            yield _least(s, rule, skill)
