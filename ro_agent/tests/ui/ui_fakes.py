"""A ControllerPort that does what it is told and remembers what it was asked."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace

from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    Intent,
    Mode,
    Priority,
    RunState,
    SelfState,
    Skipped,
    SourceKind,
    SourceRef,
    Ticket,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import DashboardView, LogLine, RunStats

RULE = SourceRef("設定.yaml", 23, 5)

POTION = Intent(
    ActionKind.USE_ITEM,
    {"itemId": 504},
    Priority.CRITICAL,
    "白色藥水 × 1",
    "42% < 45%，剩 12 瓶",
    Epochs(),
    source=RULE,
    cost={"item:504": 1},
)

TICKET = Ticket("op-1", "t-1", ActionKind.USE_ITEM, TicketState.SENT, created_ms=3000, updated_ms=3100)


def full_view(**changes: object) -> DashboardView:
    view = DashboardView(
        source=SourceKind.MOCK,
        mode=Mode.OBSERVE,
        run_state=RunState.RUNNING,
        state_reason="自動打怪中",
        profile_name="弓手練功",
        scenario="low-hp",
        connected=True,
        data_age_ms=80,
        self=SelfState(
            name="風鷹艾迪",
            job_name="獵人",
            base_level=78,
            job_level=42,
            hp=420,
            max_hp=1000,
            sp=210,
            max_sp=1000,
            weight=430,
            max_weight=1000,
            map="prt_fild08",
            cell=(120, 88),
            ammo_item_id=1750,
        ),
        ammo_count=120,
        target=Unit("50:79", UnitKind.MONSTER, (125, 86), class_id=1002, name="波利"),
        decision=Decision(
            30, 3000, POTION, "", (Skipped("二連矢", "施放後只剩 198 SP", RULE), Skipped("撿物", "先保命"))
        ),
        stats=RunStats(active_ms=492_000, kills=18, items_used={504: 1}),
        frame_index=30,
        epochs=Epochs(1, 2, 3, 4, 5, 6),
        log=(LogLine(3000, "狀態", "收到傷害，更新 HP"), LogLine(3000, "決策", "保命先於攻擊")),
    )
    return replace(view, **changes)  # type: ignore[arg-type]


class FakeController:
    def __init__(self, view: DashboardView | None = None, frames: int | None = None) -> None:
        self.now = view or full_view()
        self.frames = frames
        self.steps = 0
        self.started = 0
        self.shutdowns = 0
        self.commands: list[Command] = []
        # What happened, in order: commands by name, "step", "shutdown".
        self.calls: list[str] = []
        self.gate_open = True
        self.on_step: Callable[[FakeController], None] | None = None
        self.view_error: Exception | None = None
        self._queue: list[Command] = []

    def asked(self) -> list[tuple[str, str | None]]:
        return [(c.kind.value, c.arg) for c in self.commands]

    async def start(self) -> None:
        self.started += 1

    async def step(self) -> bool:
        self.calls.append("step")
        self.steps += 1
        queue, self._queue = self._queue, []
        for command in queue:
            self._apply(command)
        if self.on_step:
            self.on_step(self)
        return self.frames is None or self.steps < self.frames

    def _apply(self, command: Command) -> None:
        match command.kind:
            case CommandKind.START:
                self.now = replace(self.now, run_state=RunState.RUNNING, state_reason="開始")
            case CommandKind.PAUSE:
                self.now = replace(self.now, run_state=RunState.PAUSED, state_reason="玩家暫停")
            case CommandKind.STOP:
                self.now = replace(self.now, run_state=RunState.READY, state_reason="已停止")
            case CommandKind.SET_MODE:
                self.now = replace(self.now, mode=Mode(command.arg or ""))
            case CommandKind.SELECT_SCENARIO:
                self.now = replace(self.now, scenario=command.arg, scenario_text="缺箭")
            case CommandKind.SELECT_PROFILE:
                self.now = replace(self.now, profile_name=command.arg or "")
            case _:
                pass

    def post(self, command: Command) -> None:
        self.commands.append(command)
        self.calls.append(command.kind.value)
        if command.kind in (CommandKind.STOP, CommandKind.PAUSE):
            self.gate_open = False
        self._queue.append(command)

    def view(self) -> DashboardView:
        if self.view_error:
            raise self.view_error
        return self.now

    async def shutdown(self) -> None:
        self.calls.append("shutdown")
        self.shutdowns += 1
