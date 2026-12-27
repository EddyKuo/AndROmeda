"""Which monster to fight: first what cannot wait, then the points (263 §6.2, §9)."""

from __future__ import annotations

from collections.abc import Mapping

from ro_agent.behavior import encounter
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.sights import friends, leader_of, unit_of
from ro_agent.behavior.situation import Situation
from ro_agent.config.routes import FIGHT, LEAD
from ro_agent.engine import events
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.names import is_any
from ro_agent.rules.roles import role_of

INTERRUPT, SUMMON, PROTECT, ASSIST = 4, 3, 2, 1
# So many at once take a tenth of our FLEE for each beyond the second (rathena, agi_penalty_type).
CROWD = 3
# A summoned monster this near a healer threatens the healer.
THREAT_CELLS = 2


def tiers(s: Situation) -> Mapping[str, int]:
    """Unit key to how urgent it is; 0 or missing: as the points say."""
    found: dict[str, int] = {}
    guarded = _guarded(s)
    leaders = _leaders_targets(s)
    summons = _summons(s)
    crowd = _around_the_foe(s)
    for monster in s.monsters:
        key = monster.unit.key
        if monster.rule is not None and monster.rule.interrupt_cast and monster.unit.casting:
            found[key] = INTERRUPT
        elif key in summons:
            found[key] = SUMMON
        elif any(_is_at(s, monster, friend) for friend in guarded):
            found[key] = PROTECT
        elif key in leaders or key in crowd:
            found[key] = ASSIST
    return found


def _around_the_foe(s: Situation) -> frozenset[str]:
    """The small ones beside the one with 200,000 HP. Seen live: alone it hit one time in five, with three others
    around us nearly always, at 1,080 a blow.

    With wings to get away it goes the other way round: a few blows for the big one each time, for its damage stays
    (escape.from_the_crowd_around_the_foe). Seen live: seven times found among turtles, and not one blow at it."""
    foe = s.memory.quest.foe
    if foe is None or len(s.attackers) < CROWD or all(m.unit.class_id != foe for m in s.attackers):
        return frozenset()
    if s.can_fly_off:
        return frozenset(m.unit.key for m in s.monsters if m.unit.class_id == foe)
    return frozenset(m.unit.key for m in s.attackers if m.unit.class_id != foe)


def _is_at(s: Situation, monster: Assessed, friend: str) -> bool:
    return monster.unit.cast_target == friend or s.memory.sights.hits(monster.unit.key, friend)


def _guarded(s: Situation) -> list[str]:
    follow, part = s.config.party_follow, s.memory.company.part
    if part == LEAD:
        # The tank takes everything on itself: whatever is at one of the others is hit next.
        return [m.unit_key for m in friends(s.frame) if m.unit_key is not None]
    if part == FIGHT:
        # The healer keeps all of us alive.
        return [m.unit_key for m in friends(s.frame) if m.unit_key is not None and role_of(m.job_id) == "healer"]
    if not follow.enabled:
        return []
    return [m.unit_key for m in friends(s.frame) if m.unit_key is not None and m.name in follow.protect_members]


def _leaders_targets(s: Situation) -> frozenset[str]:
    follow = s.config.party_follow
    leader = leader_of(s.frame, s.profile) if follow.enabled and follow.assist_leader else None
    if leader is None or leader.unit_key is None:
        return frozenset()
    blows = {whom for who, whom in s.memory.sights.blows if who == leader.unit_key}
    unit = unit_of(leader, s.frame)
    if unit is not None and unit.casting and unit.cast_target is not None:
        blows.add(unit.cast_target)
    return frozenset(blows - {events.SELF})


def _summons(s: Situation) -> frozenset[str]:
    rules = [rule for rule in s.config.summon_rules if rule.override_priority == "highest"]
    if not rules or (s.config.encounter is not None and not encounter.is_on(s)):
        return frozenset()
    healers = [m for m in encounter.healers(s) if m.unit_key is not None]
    cells = [unit.cell for m in healers if (unit := unit_of(m, s.frame)) is not None]

    def threatens(monster: Assessed) -> bool:
        if any(_is_at(s, monster, m.unit_key or "") for m in healers):
            return True
        return any(square_distance(monster.unit.cell, cell) <= THREAT_CELLS for cell in cells)

    return frozenset(
        m.unit.key
        for m in s.monsters
        for rule in rules
        if is_any(s.profile.names, "monster", rule.monsters, m.unit.class_id)
        and (not rule.when_threatening_support or threatens(m))
    )
