"""What was seen lately and is not in the frame any more: blows, casts, where the boss and the leader last were."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field

from ro_agent.behavior.monsters import map_key
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine import events
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import Cell, Frame, PartyMember, Unit, UnitKind
from ro_agent.rules.names import is_one
from ro_agent.rules.roles import role_of

# A blow or a cast says who fights whom for this long.
EVIDENCE_MS = 5_000
# Why a follower stops without its leader.
LEADER_LOST = "leader_lost"


@dataclass(slots=True)
class Boss:
    key: str
    cell: Cell
    # Since when it is out of sight; None: it is there.
    lost_ms: int | None = None


@dataclass(slots=True)
class Sights:
    # (who, whom) to when, unit keys or "self".
    blows: dict[tuple[str, str], int] = field(default_factory=dict)
    # Unit key to the skill it casts and when that was first seen.
    casts: dict[str, tuple[int | None, int]] = field(default_factory=dict)
    # Unit key to the map, where its cast comes down, how far that reaches and when it ends.
    landings: dict[str, tuple[str | None, tuple[Cell, int], int]] = field(default_factory=dict)
    boss: Boss | None = None
    # The healers of this fight fell, and none is back yet: one who rises at the save point is alive, but not here.
    healer_fell: bool = False
    leader_cell: Cell | None = None
    # Since when nobody can tell where the leader is.
    leader_lost_ms: int | None = None

    def observe(self, context: PlanContext) -> None:
        frame = context.frame
        now = frame.now_ms
        for event in frame.events:
            if (pair := events.blow(event)) is not None:
                self.blows[pair] = now
        self.blows = {pair: at for pair, at in self.blows.items() if now - at <= EVIDENCE_MS}
        casts = {}
        for unit in frame.units:
            if unit.casting and unit.alive:
                before = self.casts.get(unit.key)
                casts[unit.key] = before if before and before[0] == unit.cast_skill else (unit.cast_skill, now)
        self.casts = casts
        self._see_boss(frame, context.profile)
        self._see_healers(frame)
        self._see_leader(frame, context.profile)

    def _see_boss(self, frame: Frame, profile: LoadedProfile) -> None:
        present = bosses(frame, profile)
        if present:
            # Another key is another boss: nothing of the one before holds for it.
            unit = next((u for u in present if self.boss and u.key == self.boss.key), present[0])
            self.boss = Boss(unit.key, unit.cell)
        elif self.boss is not None:
            key = self.boss.key
            died = any(u.key == key and not u.alive for u in frame.units) or any(
                e.key == key and (e.type == events.DEATH or e.data.get("reason") == "died") for e in frame.events
            )
            if died:
                self.boss = None
            elif self.boss.lost_ms is None:
                self.boss.lost_ms = frame.now_ms

    def _see_healers(self, frame: Frame) -> None:
        here = [m for m in friends(frame) if role_of(m.job_id) == "healer" and not is_elsewhere(m, frame)]
        if here and all(is_dead(m, frame) for m in here):
            self.healer_fell = True
        elif any(m.unit_key is not None and not is_dead(m, frame) for m in here):
            # In sight again. The HP of one who rises at the save point comes before the map does.
            self.healer_fell = False

    def _see_leader(self, frame: Frame, profile: LoadedProfile) -> None:
        if not profile.settings.config.party_follow.enabled:
            return
        leader = leader_of(frame, profile)
        cell = None if leader is None else cell_of(leader, frame)
        if cell is not None:
            self.leader_cell, self.leader_lost_ms = cell, None
        elif leader is not None and is_elsewhere(leader, frame):
            self.leader_cell = self.leader_lost_ms = None
        elif self.leader_lost_ms is None:
            self.leader_lost_ms = frame.now_ms

    def hits(self, source: str, target: str) -> bool:
        return (source, target) in self.blows

    def on_us(self, frame: Frame) -> frozenset[str]:
        """The monsters that are at us and not at a friend: attacking_us alone means us or our party."""
        attacking = {u.key for u in frame.units if u.attacking_us and u.alive and u.kind is UnitKind.MONSTER}
        if not friends(frame):
            return frozenset(attacking)
        aimed = {u.key for u in frame.units if u.cast_target == events.SELF}
        return frozenset(key for key in attacking if key in aimed or self.hits(key, events.SELF))


def bosses(frame: Frame, profile: LoadedProfile) -> list[Unit]:
    encounter = profile.settings.config.encounter
    if encounter is None or encounter.boss is None:
        return []
    found = [
        unit
        for unit in frame.units
        if unit.kind is UnitKind.MONSTER
        and unit.alive
        and is_one(profile.names, "monster", encounter.boss, unit.class_id)
    ]
    return sorted(found, key=lambda unit: unit.key)


def friends(frame: Frame) -> Sequence[PartyMember]:
    return [m for m in frame.party or () if not m.is_self and m.online is not False]


def leader_of(frame: Frame, profile: LoadedProfile) -> PartyMember | None:
    wanted = profile.settings.config.party_follow.leader_name
    return next((m for m in friends(frame) if m.name == wanted), None)


@dataclass(frozen=True, slots=True)
class Leaderless:
    """How it was when we gave up on the leader: ``where`` is the map they were on then, if that was told."""

    where: str | None

    @classmethod
    def since(cls, frame: Frame, profile: LoadedProfile) -> Leaderless:
        leader = leader_of(frame, profile)
        return cls(None if leader is None else leader.map)

    def back(self, frame: Frame, profile: LoadedProfile) -> bool:
        """On our map with a cell, or on another one than the one we could not get to."""
        leader = leader_of(frame, profile)
        if leader is None or not leader.map or not frame.self.map or frame.ready is False:
            return False
        if is_elsewhere(leader, frame):
            return self.where is None or map_key(leader.map) != map_key(self.where)
        return cell_of(leader, frame) is not None


def is_elsewhere(member: PartyMember, frame: Frame) -> bool:
    return bool(member.map and frame.self.map) and map_key(member.map) != map_key(frame.self.map)


def on_the_way_back(frame: Frame) -> list[PartyMember]:
    """The healers of the party who are alive on another map."""
    return [
        m
        for m in friends(frame)
        if role_of(m.job_id) == "healer" and is_elsewhere(m, frame) and is_dead(m, frame) is not True
    ]


def unit_of(member: PartyMember, frame: Frame) -> Unit | None:
    return next((u for u in frame.units if member.unit_key is not None and u.key == member.unit_key), None)


def cell_of(member: PartyMember, frame: Frame) -> Cell | None:
    """Where a friend stands on our map, from sight or from the party's minimap."""
    if is_elsewhere(member, frame):
        return None
    unit = unit_of(member, frame)
    return unit.cell if unit is not None else member.cell


def is_dead(member: PartyMember, frame: Frame) -> bool | None:
    if member.alive is not None:
        return not member.alive
    unit = unit_of(member, frame)
    if unit is not None and not unit.alive:
        return True
    return None if member.hp is None else member.hp == 0
