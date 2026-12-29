"""The Chinese words for what is only on the screen. Those that the log needs as well are in engine/words.py."""

from __future__ import annotations

from ro_agent.engine.play import Aim
from ro_agent.engine.types import Mode, Priority, RunState, SourceKind
from ro_agent.engine.view import DashboardView
from ro_agent.engine.words import ACTIONS as ACTIONS
from ro_agent.engine.words import HALTS as HALTS
from ro_agent.engine.words import STATES as STATES
from ro_agent.engine.words import TICKETS as TICKETS

SOURCES = {SourceKind.MOCK: "模擬", SourceKind.REPLAY: "重播", SourceKind.LIVE: "連線遊戲"}

STATE_STYLES = {
    RunState.RUNNING: "bold green",
    RunState.PAUSED: "bold yellow",
    RunState.STOPPING: "bold yellow",
    RunState.FAULTED: "bold red",
}

PRIORITIES = {
    Priority.DANGER: "危險",
    Priority.CRITICAL: "緊急",
    Priority.RECOVERY: "恢復",
    Priority.SUPPORT: "支援",
    Priority.BUFF: "輔助",
    Priority.COMBAT: "戰鬥",
    Priority.LOOT: "撿物",
    Priority.MOVE: "移動",
}

# Units that stand behind the number.
COUNTED = ("個", "隻", "瓶", "次", "件")

# DashboardView.lease while the player has not answered in the game (ipc says it).
LEASE_ASKED = "等待授權"


def mode(view: DashboardView) -> str:
    if view.mode is Mode.OBSERVE:
        return "觀察中"
    return {
        SourceKind.MOCK: "模擬執行",
        SourceKind.REPLAY: "只比較決策",
        SourceKind.LIVE: "實際執行",
    }[view.source]


def per_hour(rate: int | None) -> str:
    return "計算中" if rate is None else f"{rate:,}"


def errand(view: DashboardView) -> str | None:
    """The planner knows its own step; what is open in the game is only a guess at it."""
    return view.errand or (None if view.live is None else view.live.errand)


def connection(view: DashboardView) -> str:
    """Mock and replay have no connection of their own: say whose it is."""
    word = "已連線" if view.connected else "未連線"
    return {SourceKind.MOCK: "模擬", SourceKind.REPLAY: "錄製時", SourceKind.LIVE: ""}[view.source] + word


def far(aim: Aim) -> str:
    """How far it is: 「Job 43 / 50」, 「120 / 300 個」."""
    if not aim.top:
        return ""
    numbers = f"{aim.now:,} / {aim.top:,}"
    return f"{numbers} {aim.unit}" if aim.unit in COUNTED else f"{aim.unit} {numbers}".strip()


def under_way(view: DashboardView) -> str:
    """When nothing new is wanted: what was asked for before may still be going on."""
    return ACTIONS[view.open_tickets[0].kind] if view.open_tickets else "不動作"


def ahead(view: DashboardView) -> tuple[tuple[str, str], ...]:
    """What the character is on the way to, each with how far it is."""
    aims = () if view.play is None else view.play.survey.aims
    return tuple((_aim(aim), far(aim)) for aim in aims)


def _aim(aim: Aim) -> str:
    return aim.text if aim.text.startswith(aim.name) else f"{aim.name}　{aim.text}"


def halt(code: str) -> str:
    return HALTS.get(code, code)
