"""The events the engine reads as evidence, and what their ``data`` holds.

A source leaves out what it cannot tell; nothing is guessed from a missing field.

DAMAGE    source, target: unit key or "self"; amount: int; miss: bool
DEATH     key: the unit that died, None or "self" for us; by: "self" when the last hit was ours
TAKEOVER  the player acted by hand; what: a short word for it
PLAYER_ACTED  the same while we do not control the game anyway: only a run that waits to go on needs to know
UNIT_LOST key: out of sight, which is no evidence of a death; reason: outOfSight, died, left, teleported
SKILL_USED source: unit key or "self"; skill_id: int; target
MAP_CHANGED map; expected: true when our own navigation or teleport brought it about
CONTROL_CHANGED control_epoch; reason: takeover, expired, released, revoked, emergency, session
EVENTS_LOST  made by the live source: something happened that nobody told us, so counts may be too low
"""

from __future__ import annotations

from typing import Final

from ro_agent.engine.types import GameEvent

SELF: Final = "self"

DAMAGE: Final = "DamageObserved"
DEATH: Final = "Death"
TAKEOVER: Final = "ManualTakeover"
PLAYER_ACTED: Final = "PlayerActed"
UNIT_SEEN: Final = "UnitSeen"
UNIT_LOST: Final = "UnitLost"
SKILL_USED: Final = "SkillUsed"
MAP_CHANGED: Final = "MapChanged"
DISCONNECTED: Final = "Disconnected"
DIALOG_OPENED: Final = "DialogOpened"
CONTROL_CHANGED: Final = "ControlChanged"
EVENTS_LOST: Final = "EventsLost"


def our_death(event: GameEvent) -> bool:
    return event.type == DEATH and event.key in (None, SELF)


def hit_on_us(event: GameEvent) -> int:
    """The damage we took, 0 when the event is something else."""
    if event.type != DAMAGE or event.data.get("target") != SELF:
        return 0
    amount = event.data.get("amount")
    return amount if isinstance(amount, int) else 0


def damage_done(event: GameEvent) -> tuple[str, int] | None:
    """The unit that was hurt, by whom ever, and how much."""
    if event.type != DAMAGE or event.data.get("miss", False):
        return None
    target, amount = event.data.get("target"), event.data.get("amount")
    return (
        (target, amount)
        if isinstance(target, str) and target != SELF and isinstance(amount, int) and amount > 0
        else None
    )


def damage_of_skill(event: GameEvent) -> tuple[int, int] | None:
    """A skill of ours that did something, and how much."""
    if event.type != DAMAGE or event.data.get("source") != SELF or event.data.get("target") == SELF:
        return None
    skill_id, amount = event.data.get("skill_id"), event.data.get("amount")
    return (skill_id, amount) if isinstance(skill_id, int) and isinstance(amount, int) and amount > 0 else None


def blow(event: GameEvent) -> tuple[str, str] | None:
    """Who struck at whom, whether or not it landed."""
    if event.type != DAMAGE:
        return None
    source, target = event.data.get("source"), event.data.get("target")
    return (source, target) if isinstance(source, str) and isinstance(target, str) else None


def our_skill(event: GameEvent) -> int | None:
    """The skill of ours that went off, also one that no ticket asked for."""
    if event.type != SKILL_USED or event.data.get("source") != SELF:
        return None
    skill_id = event.data.get("skill_id")
    return skill_id if isinstance(skill_id, int) else None


def our_hit(event: GameEvent) -> tuple[str, bool] | None:
    """The unit we struck at, and whether the blow did anything."""
    if event.type != DAMAGE or event.data.get("source") != SELF:
        return None
    target = event.data.get("target")
    if not isinstance(target, str):
        return None
    return target, not event.data.get("miss", False) and event.data.get("amount") != 0
