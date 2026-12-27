"""Builders and stand-ins for the engine tests."""

from __future__ import annotations

from collections.abc import Callable, Iterable
from dataclasses import replace
from typing import Any

from ro_agent.behavior.planner import RulePlanner
from ro_agent.config.models import Settings
from ro_agent.config.profile import LoadedProfile, NameTable, Resolved
from ro_agent.engine.clock import ManualClock
from ro_agent.engine.ports import Command, CommandKind, PlanContext
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
    Decision,
    Epochs,
    Frame,
    GameEvent,
    GroundItem,
    Intent,
    Mode,
    Priority,
    RunState,
    SelfState,
    SkillState,
    SkillTarget,
    SourceKind,
    SourceRef,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)

WHITE, RED, BLUE, GREEN = 504, 501, 505, 506
ARROW, SILVER = 1750, 1751
PORING, LUNATIC, HORNET, PLANT, BAPHOMET = 1002, 1063, 1004, 1080, 1039
STRAFE, SHOWER, FOCUS, COMBO_A, COMBO_B = 46, 47, 45, 272, 273

NAMES: dict[tuple[str, int | str], int] = {
    ("item", "白色藥水"): WHITE,
    ("item", "紅色藥水"): RED,
    ("item", "藍色藥水"): BLUE,
    ("item", "綠色藥水"): GREEN,
    ("item", "箭矢"): ARROW,
    ("item", "銀箭"): SILVER,
    ("item", "傑勒比結晶"): 909,
    ("monster", "波利"): PORING,
    ("monster", "瘋兔"): LUNATIC,
    ("monster", "蜂兵"): HORNET,
    ("monster", "綠草"): PLANT,
    ("monster", "巴風特"): BAPHOMET,
    ("skill", "二連矢"): STRAFE,
    ("skill", "箭雨"): SHOWER,
    ("skill", "心神凝聚"): FOCUS,
    ("skill", "六合拳"): COMBO_A,
    ("skill", "連環全身掌"): COMBO_B,
    ("status", "心神凝聚"): 3,
    ("status", "中毒"): 883,
    ("status", "沉默"): 885,
}


def profile(config: dict[str, Any] | None = None, *, name: str = "測試", **files: Any) -> LoadedProfile:
    settings = {"config": config or {}, **files}
    sources: dict[str, SourceRef] = {}

    def mark(value: Any, path: str) -> None:
        # Every setting on a line of its own, so that a test can tell which one is named.
        sources[path] = SourceRef(f"control/{path.partition('.')[0]}.yaml", len(sources) + 1)
        items: Iterable[tuple[Any, Any]] = ()
        if isinstance(value, dict):
            items = value.items()
        elif isinstance(value, list):
            items = enumerate(value)
        for key, inner in items:
            mark(inner, f"{path}.{key}")

    for file, value in settings.items():
        mark(value, file)
    names = NameTable({key: Resolved("resolved", id_, str(key[1])) for key, id_ in NAMES.items()}, "test")
    return LoadedProfile(name, Settings.model_validate(settings), names, sources)


def me(**changes: Any) -> SelfState:
    base = SelfState(
        job_id=11,
        base_level=50,
        job_level=30,
        base_exp=1000,
        job_exp=500,
        hp=1000,
        max_hp=1000,
        sp=500,
        max_sp=1000,
        ap=0,
        max_ap=0,
        weight=1000,
        max_weight=10_000,
        zeny=0,
        map="prt_fild08",
        cell=(100, 100),
        alive=True,
        sitting=False,
        casting=False,
        spirits=0,
        statuses=(),
        mounts=(),
        weapon_broken=False,
        ammo_item_id=ARROW,
    )
    return replace(base, **changes)


def monster(key: str = "10:1", cell: tuple[int, int] = (103, 100), class_id: int | None = PORING, **more: Any) -> Unit:
    values: dict[str, Any] = {
        "name": {PORING: "波利", LUNATIC: "瘋兔", HORNET: "蜂兵", PLANT: "綠草", BAPHOMET: "巴風特"}.get(class_id or 0),
        "in_sight_line": True,
        "statuses": (),
        **more,
    }
    return Unit(key, UnitKind.MONSTER, cell, class_id, **values)


def item(item_id: int, amount: int = 10, index: int = 0, **more: Any) -> BagItem:
    more = {"identified": True, "refine": 0, "cards": (), "options": 0, **more}
    return BagItem(index or item_id, item_id, amount, f"{item_id}-0", **more)


def skill(skill_id: int = STRAFE, target: SkillTarget = SkillTarget.ENEMY, **more: Any) -> SkillState:
    values: dict[str, Any] = {
        "sp_cost": 12,
        "hp_cost": 0,
        "ap_cost": 0,
        "range_cells": 9,
        "cast_ms": 0,
        "ready_at_ms": 0,
        **more,
    }
    return SkillState(skill_id, values.pop("level", 5), target, **values)


def drop(key: str = "d:1", cell: tuple[int, int] = (101, 100), item_id: int = 909, **more: Any) -> GroundItem:
    values: dict[str, Any] = {"ours": True, "unit_weight": 10, "name": "傑勒比結晶", **more}
    return GroundItem(key, item_id, cell, **values)


def frame(index: int = 0, now_ms: int | None = None, *, own: SelfState | None = None, **more: Any) -> Frame:
    now = index * 100 if now_ms is None else now_ms
    values: dict[str, Any] = {
        "epochs": Epochs(session=1, map=1, control=1),
        "bag": (item(WHITE), item(ARROW, 100)),
        "observed_ms": now,
        **more,
    }
    return Frame(index=index, now_ms=now, self=own or me(), **values)


def ticket(
    kind: ActionKind = ActionKind.USE_ITEM,
    state: TicketState = TicketState.SENT,
    operation_id: str = "t-0001",
    created_ms: int = 0,
    updated_ms: int | None = None,
    **args: Any,
) -> Ticket:
    if kind is ActionKind.USE_ITEM and not args:
        args = {"item_id": WHITE, "index": WHITE, "fingerprint": "504-0", "amount": 1}
    updated = created_ms if updated_ms is None else updated_ms
    return Ticket(operation_id, "m1", kind, state, args, created_ms, updated)


def damage(source: str, target: str, amount: int = 10, at_ms: int = 0, seq: int = 1, miss: bool = False) -> GameEvent:
    return GameEvent(
        seq, "DamageObserved", at_ms, None, {"source": source, "target": target, "amount": amount, "miss": miss}
    )


class Plans:
    """Feeds a planner frame after frame, as the controller would."""

    def __init__(self, settings: LoadedProfile, counters: dict[str, int] | None = None, active_ms: int = 0) -> None:
        self.planner = RulePlanner()
        self.profile, self.counters, self.active_ms = settings, counters or {}, active_ms
        self.index = 0

    def see(self, *, now_ms: int | None = None, open_tickets: tuple[Ticket, ...] = (), **more: Any) -> Decision:
        seen = frame(self.index, now_ms, **more)
        self.index += 1
        return self.planner.plan(
            PlanContext(seen, self.profile, open_tickets, Mode.ACTIVE, self.active_ms, self.counters)
        )


def plan_once(settings: LoadedProfile, **more: Any) -> Decision:
    return Plans(settings).see(**more)


def skipped(decision: Decision, label: str) -> str:
    """The reasons given for one rule or monster, "" when it was not passed over."""
    return "；".join(s.reason for s in decision.skipped if s.label == label)


def potion_intent(epochs: Epochs | None = None) -> Intent:
    args = {"item_id": WHITE, "index": WHITE, "fingerprint": "504-0", "amount": 1}
    return Intent(ActionKind.USE_ITEM, args, Priority.RECOVERY, "白色藥水 × 1", "測試", epochs or Epochs())


class ScriptSource:
    """Hands out the frames it was given, then keeps repeating the last one or ends."""

    def __init__(self, frames: list[Frame], *, ends: bool = True, kind: SourceKind = SourceKind.LIVE) -> None:
        self.frames, self.ends, self.kind = frames, ends, kind
        self.clock = ManualClock()
        self.running = False
        self.closed = 0
        self.at = 0

    async def start(self) -> None: ...

    async def next_frame(self) -> Frame | None:
        if self.at >= len(self.frames):
            return None if self.ends or not self.frames else self.frames[-1]
        got = self.frames[self.at]
        self.at += 1
        self.clock.set(got.now_ms)
        return got

    def set_running(self, running: bool) -> None:
        self.running = running

    async def close(self) -> None:
        self.closed += 1


class FakeSink:
    def __init__(self, answer: Callable[[str, Intent], Ticket] | None = None, can_dispatch: bool = True) -> None:
        self.can_dispatch = can_dispatch
        self.given: list[tuple[str, Intent]] = []
        self.calls: list[str] = []
        self._answer = answer

    async def submit(self, operation_id: str, intent: Intent) -> Ticket:
        self.given.append((operation_id, intent))
        if self._answer is not None:
            return self._answer(operation_id, intent)
        return Ticket(operation_id, "m", intent.kind, TicketState.SENT, dict(intent.args))

    async def cancel_unsent(self) -> None:
        self.calls.append("cancel_unsent")

    async def release(self) -> None:
        self.calls.append("release")


class FixedPlanner:
    """Always wants the same thing, whatever is open: the controller has to hold it back."""

    def __init__(self, intent: Intent | None = None, halt: str | None = None) -> None:
        self.intent, self.halt = intent, halt
        self.contexts: list[PlanContext] = []
        self.resets: list[str] = []

    def plan(self, context: PlanContext) -> Decision:
        self.contexts.append(context)
        return Decision(context.frame.index, context.frame.now_ms, self.intent, "測試", halt=self.halt)

    def see(self, tickets: Any, now_ms: int) -> None: ...

    def reset(self, reason: str) -> None:
        self.resets.append(reason)


class ListRecorder:
    def __init__(self) -> None:
        self.seen: list[tuple[Any, ...]] = []
        self.closed = 0

    def profile(self, profile: LoadedProfile, epoch: int) -> None:
        self.seen.append(("profile", profile.name, epoch))

    def command(self, command: Command, before_frame: int) -> None:
        self.seen.append(("command", command.kind, command.arg, before_frame))

    def frame(self, frame: Frame) -> None:
        self.seen.append(("frame", frame))

    def decision(self, decision: Decision) -> None:
        self.seen.append(("decision", decision))

    def submitted(self, operation_id: str, intent: Intent, ticket: Ticket) -> None:
        self.seen.append(("submitted", operation_id, ticket))

    def state(self, state: RunState, reason: str, now_ms: int) -> None:
        self.seen.append(("state", state))

    async def close(self) -> None:
        self.closed += 1

    def kinds(self) -> list[str]:
        return [entry[0] for entry in self.seen]


def command(kind: CommandKind, arg: str | None = None) -> Command:
    return Command(kind, arg)
