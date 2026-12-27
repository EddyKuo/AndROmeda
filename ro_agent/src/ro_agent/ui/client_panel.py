"""What the panel inside the game says for a DashboardView: rows of plain data that the client draws (266 §11, §16).

The same view and the same words as the console. The buttons are not here; ipc/panel.py adds them.
"""

from __future__ import annotations

from typing import Literal

from ro_agent.engine.types import JsonValue, PartyMember, RunState
from ro_agent.engine.view import DashboardView
from ro_agent.rules.permissions import named
from ro_agent.ui import labels, panels
from ro_agent.ui.text import clean, duration, known

Row = dict[str, JsonValue]
Tone = Literal["normal", "good", "warn", "bad", "dim"]

MAX_PARTY = 12

_TONES: dict[RunState, Tone] = {
    RunState.RUNNING: "good",
    RunState.PAUSED: "warn",
    RunState.RECOVERING: "warn",
    RunState.STOPPING: "warn",
    RunState.FAULTED: "bad",
}


def rows(view: DashboardView) -> list[Row]:
    return [*_state(view), *_self(view), *_doing(view), *_trip(view), *_party(view)]


def _text(text: object, tone: Tone = "normal") -> Row:
    return {"type": "text", "text": clean(text), "tone": tone}


def _pair(label: str, value: object, tone: Tone = "normal") -> Row:
    return {"type": "pair", "label": label, "value": clean(value), "tone": tone}


def _state(view: DashboardView) -> list[Row]:
    state = f"{labels.STATES[view.run_state]}｜{labels.mode(view)}"
    found = [
        _text(state, _TONES.get(view.run_state, "normal")),
        _pair("方案", view.profile_name),
        _pair("控制權", view.lease, "warn" if view.lease == labels.LEASE_ASKED else "normal"),
    ]
    if view.state_reason:
        found.insert(1, _text(view.state_reason, "dim"))
    if view.config_errors:
        found.append(_text(f"設定有誤，沿用舊版：{view.config_errors[0]}", "bad"))
    if view.config_held:
        found.append(_text(view.config_held, "warn"))
    live = view.live
    if live is not None:
        if live.login is not None:
            found.append(_text(live.login, "bad" if live.login_stopped else "warn"))
        if live.missing_permissions:
            found.append(_text(f"缺少權限：{named(live.missing_permissions)}", "warn"))
        if live.keeping:
            found.append(_text(live.keeping, "warn"))
    return found


def _self(view: DashboardView) -> list[Row]:
    # HP and SP are in the game's own window. The weight decides about the next way to town.
    return [_pair("負重", panels.percent(view.self.weight, view.self.max_weight))]


def _doing(view: DashboardView) -> list[Row]:
    found = [_pair("目標", "沒有" if view.target is None else known(view.target.name))]
    made = view.decision
    if made is not None:
        intent = made.intent
        found.append(_pair("決定", "不動作" if intent is None else intent.label))
        found.append(_text(made.reason if intent is None else intent.reason, "dim"))
        if intent is not None and intent.source is not None:
            found.append(_text(intent.source, "dim"))
    if (errand := labels.errand(view)) is not None:
        found.append(_pair("進度", errand))
    if view.open_tickets:
        first = view.open_tickets[0]
        found.append(_pair("等待結果", f"{labels.ACTIONS[first.kind]}　{labels.TICKETS[first.state]}"))
    return found


def _trip(view: DashboardView) -> list[Row]:
    stats = view.stats
    return [
        # Without seconds: every changed row is sent to the client.
        _pair("本趟", f"{duration(stats.active_ms)[:5]}　擊殺 {stats.kills}　死亡 {stats.deaths}"),
        _pair("Base 經驗／時", labels.per_hour(stats.base_exp_per_hour)),
        _pair("Job 經驗／時", labels.per_hour(stats.job_exp_per_hour)),
    ]


def _party(view: DashboardView) -> list[Row]:
    party = view.live.party if view.live is not None else None
    if not party:
        return []
    return [{"type": "table", "columns": ["隊員", "HP", "地圖"], "rows": [_member(m) for m in party[:MAX_PARTY]]}]


def _member(member: PartyMember) -> list[str]:
    name = f"{member.name}（隊長）" if member.leader else member.name
    return [clean(name), panels.member_health(member), known(member.map)]
