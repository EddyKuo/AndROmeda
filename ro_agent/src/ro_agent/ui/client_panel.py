"""What the panel inside the game says for a DashboardView: rows of plain data that the client draws (266 §11, §16).

The same view and the same words as the console. The buttons are not here; ipc/panel.py adds them.
"""

from __future__ import annotations

from typing import Literal

from rich.cells import cell_len

from ro_agent.engine.types import JsonValue, PartyMember, RunState
from ro_agent.engine.view import DashboardView
from ro_agent.engine.words import place
from ro_agent.rules import map_names
from ro_agent.rules.permissions import named
from ro_agent.ui import labels, panels, parts
from ro_agent.ui.text import clean, known, to_the_minute

Row = dict[str, JsonValue]
Tone = Literal["normal", "good", "warn", "bad", "dim"]

MAX_PARTY = 12
# The panel is small and stands over the game.
MAX_AIMS = 3
# The right column of the client is 180 pixels wide (plugin_ui_window.cpp), and half a letter of ours 4.7: measured on
# pictures of the game.
VALUE_CELLS = 38

_TONES: dict[RunState, Tone] = {
    RunState.RUNNING: "good",
    RunState.PAUSED: "warn",
    RunState.STOPPING: "warn",
    RunState.FAULTED: "bad",
}


def rows(view: DashboardView) -> list[Row]:
    return [*_state(view), *_self(view), *_doing(view), *_ahead(view), *_trip(view), *_party(view)]


def _text(text: object, tone: Tone = "normal") -> Row:
    return {"type": "text", "text": clean(text), "tone": tone}


def _told(label: str, value: str) -> Row:
    """In two columns, or over the whole width where the client would cut it short."""
    return _pair(label, value) if cell_len(clean(value)) <= VALUE_CELLS else _text(f"{label}　{value}")


def _pair(label: str, value: object, tone: Tone = "normal") -> Row:
    return {"type": "pair", "label": label, "value": clean(value), "tone": tone}


def _state(view: DashboardView) -> list[Row]:
    state = f"{labels.STATES[view.run_state]}｜{labels.mode(view)}"
    found = [
        _text(state, _TONES.get(view.run_state, "normal")),
        _told("方案", map_names.in_short(view.plan)),
        _pair("操作的是", view.hands, "warn" if view.lease == labels.LEASE_ASKED else "normal"),
    ]
    # Why it runs, 「開始」, is no news.
    if view.state_reason and view.run_state is not RunState.RUNNING:
        found.insert(1, _text(map_names.in_short(view.state_reason), "dim"))
    if view.config_errors:
        found.append(_text(f"設定有誤，沿用舊版：{view.config_errors[0]}", "bad"))
    if view.config_held:
        found.append(_text(view.config_held, "warn"))
    found += [_text(map_names.in_short(said), "warn") for said in view.to_do]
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
        now = labels.under_way(view) if intent is None else map_names.in_short(intent.label)
        found.append(_told("現在", now))
        found.append(_text(map_names.in_short(made.reason if intent is None else intent.reason), "dim"))
        if intent is not None and intent.source is not None:
            found.append(_text(f"規則：{place(intent.source)}", "dim"))
    if (errand := labels.errand(view)) is not None:
        found.append(_told("進度", map_names.in_short(errand)))
    if view.open_tickets and (made is None or made.intent is not None):
        first = view.open_tickets[0]
        found.append(_pair("等待結果", f"{labels.ACTIONS[first.kind]}　{labels.TICKETS[first.state]}"))
    return found


def _ahead(view: DashboardView) -> list[Row]:
    """What it is on the way to, in short: 「轉職｜騎士　Job 43 / 50」."""
    aims = () if view.play is None else view.play.survey.aims
    return [
        # There is no room for the word in front of numbers this long.
        _told(aim.name, f"{map_names.in_short(aim.text)}　{labels.far(aim).removeprefix('Zeny ')}".rstrip("　"))
        for aim in aims[:MAX_AIMS]
    ]


def _trip(view: DashboardView) -> list[Row]:
    stats = view.stats
    hourly = parts.zeny_an_hour(view)
    zeny = [] if hourly is None else [_pair("Zeny／時", f"{hourly:+,}")]
    return [
        # Without seconds: every changed row is sent to the client.
        _pair("這次", f"{to_the_minute(stats.active_ms)}　擊殺 {stats.kills}　死亡 {stats.deaths}"),
        _pair("Base 經驗／時", labels.per_hour(stats.base_exp_per_hour)),
        _pair("Job 經驗／時", labels.per_hour(stats.job_exp_per_hour)),
        *zeny,
    ]


def _party(view: DashboardView) -> list[Row]:
    party = view.live.party if view.live is not None else None
    if not party:
        return []
    return [{"type": "table", "columns": ["隊員", "HP", "地圖"], "rows": [_member(m) for m in party[:MAX_PARTY]]}]


def _member(member: PartyMember) -> list[str]:
    name = f"{member.name}（隊長）" if member.leader else member.name
    return [clean(name), panels.member_health(member), map_names.name(member.map) or known(member.map)]
