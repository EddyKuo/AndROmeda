"""The party as the frame has it: who is with us, where they are, and whether the leader is one we can go to."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import Cell, Frame, PartyMember, Unit
from ro_agent.rules.names import map_key

# Why a follower stops without its leader.
LEADER_LOST = "leader_lost"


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
