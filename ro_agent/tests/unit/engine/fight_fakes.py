"""More builders: a party, hazards, casts."""

from __future__ import annotations

from dataclasses import replace
from typing import Any

from engine_fakes import frame, monster, ticket

from ro_agent.behavior.memory import Memory
from ro_agent.behavior.monsters import assess, is_safe
from ro_agent.behavior.situation import Situation
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Hazard,
    Mode,
    PartyMember,
    SkillState,
    SkillTarget,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)

HEAL, REVIVE, BLESSING = 28, 54, 34
PRIEST, KNIGHT, HUNTER = 8, 7, 11
WING, TELEPORT = 601, 26
QUAKE, LOKI = 653, 1040


def kind(decision: Decision) -> ActionKind | None:
    return decision.intent.kind if decision.intent else None


def args(decision: Decision) -> dict[str, Any]:
    assert decision.intent is not None, decision.reason
    return decision.intent.args


def reasons(decision: Decision) -> str:
    return "；".join(f"{s.label}：{s.reason}" for s in decision.skipped)


def member(name: str = "阿光", number: int = 1, **more: Any) -> PartyMember:
    values: dict[str, Any] = {
        "job_id": KNIGHT,
        "map": "prt_fild08",
        "hp": 1000,
        "max_hp": 1000,
        "online": True,
        "alive": True,
        "unit_key": f"9{number}:1",
        **more,
    }
    return PartyMember(str(number), name, **values)


def myself() -> PartyMember:
    return PartyMember("0", "自己", map="prt_fild08", online=True, alive=True, is_self=True)


def player(number: int = 1, cell: tuple[int, int] = (102, 100), **more: Any) -> Unit:
    values: dict[str, Any] = {"party_member": True, "statuses": (), **more}
    return Unit(f"9{number}:1", UnitKind.PLAYER, cell, **values)


def spell(skill_id: int = HEAL, target: SkillTarget = SkillTarget.FRIEND, **more: Any) -> SkillState:
    values: dict[str, Any] = {"sp_cost": 20, "hp_cost": 0, "ap_cost": 0, "range_cells": 9, "ready_at_ms": 0, **more}
    return SkillState(skill_id, values.pop("level", 5), target, **values)


def puddle(cell: tuple[int, int], hostile: bool | None = True, **more: Any) -> Hazard:
    return Hazard(f"h:{cell[0]}:{cell[1]}", cell, 670, hostile=hostile, **more)


def caster(key: str = "50:1", cell: tuple[int, int] = (102, 100), skill_id: int = QUAKE, **more: Any) -> Unit:
    values: dict[str, Any] = {"casting": True, "cast_skill": skill_id, "name": "巴風特", **more}
    return monster(key, cell, values.pop("class_id", 1039), **values)


def rejected(wanted: ActionKind, name: str, created_ms: int = 0, reason: str = "ServerRefused", **more: Any) -> Ticket:
    return replace(ticket(wanted, TicketState.REJECTED, name, created_ms, **more), reason=reason)


def situation(settings: LoadedProfile, *, open_tickets: tuple[Ticket, ...] = (), **more: Any) -> Situation:
    """What one step gets to see, for a step that is asked by itself."""
    seen = frame(**more)
    monsters = assess(seen, settings, {})
    on_us = frozenset(m.unit.key for m in monsters if m.unit.attacking_us)
    close = settings.settings.config.lock_map.close_cells
    context = PlanContext(seen, settings, open_tickets, Mode.ACTIVE, 0, {})
    return Situation(context, Memory(), monsters, None, is_safe(monsters, on_us, close), on_us)
