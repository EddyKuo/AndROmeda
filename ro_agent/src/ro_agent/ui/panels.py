"""What is told in plain lines: the log and the end of a headless run, and the pages behind F4 and F6.

No widgets here, so a run without a screen can use it. The screen itself is in ui.parts, ui.hero and ui.members.
"""

from __future__ import annotations

from itertools import groupby

from rich.text import Text

from ro_agent.engine.reasons import explain
from ro_agent.engine.types import Mode, PartyMember, RunState, SourceKind, Ticket
from ro_agent.engine.view import ConfigDiff, DashboardView, LogLine
from ro_agent.engine.words import place
from ro_agent.rules import map_names
from ro_agent.ui import labels
from ro_agent.ui.text import UNKNOWN, clean, duration, known, line, lines

#: More log lines than this are not kept on the screen, whatever the controller hands over.
LOG_LINES = 200

LABEL = "dim"
#: An answer of the game that took longer than this is told.
SLOW_MS = 1_000
# Intent.cost, where it is no item. The others are HP, SP and AP.
COSTS = {"zeny": "Zeny"}


def percent(current: int | None, maximum: int | None) -> str:
    """Rounded down: 44.9% must not read as 45% next to a rule that says "below 45%"."""
    if current is None or not maximum:
        return UNKNOWN
    return f"{current * 100 // maximum}%"


def _age(view: DashboardView) -> str:
    if view.data_age_ms is None:
        return UNKNOWN
    return "剛剛" if view.data_age_ms < 1_000 else f"{view.data_age_ms // 1000} 秒前"


def _vitals(view: DashboardView) -> list[Text]:
    me = view.self
    return [
        line((f"{name}  ", LABEL), f"{known(now)} / {known(top)}  ", (percent(now, top), "bold"))
        for name, now, top in (("HP", me.hp, me.max_hp), ("SP", me.sp, me.max_sp))
    ]


def _decision(view: DashboardView) -> Text:
    made = view.decision
    if made is None:
        return line("還沒決定要做什麼")
    rows: list[Text] = []
    if made.intent is None:
        rows += [line(("建議　", LABEL), (labels.under_way(view), "bold")), line(("原因　", LABEL), made.reason)]
    else:
        title = "動作　" if view.mode is Mode.ACTIVE and view.source is not SourceKind.REPLAY else "建議　"
        rows += [
            line((title, LABEL), (made.intent.label, "bold")),
            line(("原因　", LABEL), made.intent.reason),
        ]
    if made.halt:
        rows.append(line(("停止　", LABEL), (labels.halt(made.halt), "bold yellow")))
    if made.skipped:
        first, more = made.skipped[0], len(made.skipped) - 1
        rows.append(
            line(("略過　", LABEL), f"{first.label}：{first.reason}", f"（另 {more} 項，見 F6）" if more else "")
        )
    if made.intent is not None and made.intent.source is not None:
        rows.append(line(("規則　", LABEL), place(made.intent.source)))
    return lines(rows)


def _trip(view: DashboardView) -> Text:
    stats = view.stats
    used = "、".join(f"{_item(view, item)} × {amount:,}" for item, amount in sorted(stats.items_used.items())) or "無"
    return lines(
        [
            line(("擊殺 ", LABEL), str(stats.kills), ("  死亡 ", LABEL), str(stats.deaths)),
            line(
                ("經驗／時  Base ", LABEL),
                labels.per_hour(stats.base_exp_per_hour),
                ("  Job ", LABEL),
                labels.per_hour(stats.job_exp_per_hour),
            ),
            line(("消耗道具  ", LABEL), used),
        ]
    )


def member_health(member: PartyMember) -> str:
    if member.online is False:
        return "離線"
    return "倒地" if member.alive is False else percent(member.hp, member.max_hp)


def _party(members: tuple[PartyMember, ...] | None) -> list[Text]:
    if not members:
        return [line("  資料未知" if members is None else "  沒有隊伍")]
    rows = []
    for member in members:
        marks = "、".join(word for word, on in (("隊長", member.leader), ("自己", member.is_self)) if on)
        name = f"  {member.name}{f'（{marks}）' if marks else ''}"
        rows.append(line(name, f"　HP {member_health(member)}　{map_names.told(member.map)}"))
    return rows


def _ticket(ticket: Ticket) -> str:
    return f"{labels.ACTIONS[ticket.kind]}　{labels.TICKETS[ticket.state]}"


def log(entries: tuple[LogLine, ...]) -> Text:
    return lines(
        line((duration(entry.at_ms, tenths=True), LABEL), f"  {entry.category}  {entry.text}")
        for entry in entries[-LOG_LINES:]
    )


# --- the pages behind F4 and F6 ----------------------------------------------------------------


def reload_result(view: DashboardView, done: bool) -> Text:
    if not done:
        return line("讀取設定中…")
    rows: list[Text] = []
    if view.config_errors:
        rows.append(line(("設定有誤，沒有換版，沿用舊設定：", "bold red")))
        rows += [line("  ", row) for error in view.config_errors for row in error.splitlines()]
    elif view.config_held:
        rows.append(line((view.config_held, "bold yellow")))
    elif view.config_diff:
        rows.append(line((f"已換用新設定，{len(view.config_diff)} 項不同：", "bold green")))
        for change in view.config_diff:
            rows += _change(change)
    else:
        rows.append(line("設定與之前相同。"))
    if view.config_warnings:
        rows += [Text(""), line(("提醒：", "bold yellow"))]
        rows += [line("  ", warning) for warning in view.config_warnings]
    return lines(rows)


def _change(change: ConfigDiff) -> list[Text]:
    old = "（沒有設定）" if change.old is None else change.old
    new = "（拿掉）" if change.new is None else change.new
    where = f"　{place(change.source)}" if change.source else ""
    return [
        line(f"  {change.text or change.path}{where}"),
        line("    舊　", old),
        line("    新　", (clean(new), "bold")),
    ]


def details(view: DashboardView) -> Text:
    """What goes on inside, for whoever asks why: the rule at work, those that had to wait, and the last actions."""
    rows = [line(("這一刻的決定", "bold")), *_candidate(view)]
    rows += [Text(""), line(("這一刻不做的事", "bold"))]
    skipped = view.decision.skipped if view.decision else ()
    for rule in skipped:
        where = f"　{place(rule.source)}" if rule.source else ""
        rows.append(line(f"  {rule.label}：{rule.reason}", (where, LABEL)))
    if not skipped:
        rows.append(line("  沒有"))
    if ahead := labels.ahead(view):
        rows += [Text(""), line(("接著", "bold")), *(line(f"  {text}　", (far, "bold")) for text, far in ahead)]
    rows += [Text(""), line(("最近的動作", "bold"))]
    shown = {ticket.operation_id: ticket for ticket in (*view.recent_tickets, *view.open_tickets)}
    newest = sorted(shown.values(), key=lambda t: t.created_ms, reverse=True)
    # A talk is a dozen times 「對話下一頁」: once is enough, with how often.
    for (text, why), alike in groupby(newest, key=lambda t: (_ticket(t), _because(t.reason))):
        last, *others = alike
        note = (f"（{len(others) + 1} 次）", LABEL) if others else _took(last)
        rows.append(line((f"  {duration(last.created_ms)}  ", LABEL), text, why, note))
    if not shown:
        rows.append(line("  沒有"))
    if view.live is not None:
        rows += [Text(""), line(("隊伍", "bold")), *_party(view.live.party)]
        if view.live.name_differences:
            rows += [Text(""), line(("和遊戲不一樣的名稱", "bold"))]
            rows += [line("  ", text) for text in view.live.name_differences]
    return lines([*rows, Text(""), line(("程式狀況", "bold")), *_epochs(view)])


def _epochs(view: DashboardView) -> list[Text]:
    epochs = view.epochs
    return [
        line(f"  遊戲的資料　{_age(view)}收到"),
        line(f"  這次連線　　第 {epochs.session} 次登入，換過 {max(0, epochs.map - 1)} 次地圖"),
        line(f"  用的設定　　第 {epochs.profile} 版"),
    ]


def _took(ticket: Ticket) -> tuple[str, str]:
    """How long the game took, where that is worth a word."""
    ms = ticket.updated_ms - ticket.created_ms
    return (f"　花了 {ms / 1000:.1f} 秒", LABEL) if ms >= SLOW_MS else ("", LABEL)


def _because(reason: str | None) -> str:
    return f"　{explain(reason)}" if reason else ""


def _candidate(view: DashboardView) -> list[Text]:
    made = view.decision
    if made is None:
        return [line("  還沒決定要做什麼")]
    if made.intent is None:
        halted = f"（{labels.halt(made.halt)}）" if made.halt else ""
        return [line(f"  不動作：{made.reason}{halted}")]
    intent = made.intent
    found = [
        line("  ", (intent.label, "bold"), f"　{labels.ACTIONS[intent.kind]}"),
        line(("  原因　", LABEL), intent.reason),
        line(("  類別　", LABEL), labels.PRIORITIES[intent.priority]),
        line(("  規則　", LABEL), place(intent.source)),
    ]
    if intent.cost:
        found.insert(3, line(("  消耗　", LABEL), "、".join(_cost(view, *each) for each in intent.cost.items())))
    return found


def _cost(view: DashboardView, what: str, amount: int) -> str:
    kind, _, item = what.partition(":")
    return (
        f"{_item(view, int(item))} × {amount:,}" if item.isdecimal() else f"{COSTS.get(kind, kind.upper())} {amount:,}"
    )


def _item(view: DashboardView, item_id: int) -> str:
    return view.item_names.get(item_id) or f"道具 {item_id} 號"


def summary(view: DashboardView) -> Text:
    """The end of a headless run."""
    state = f"{labels.STATES[view.run_state]}　{view.state_reason}"
    return lines(
        [
            line(f"{labels.SOURCES[view.source]}｜{labels.mode(view)}　方案 {view.plan}"),
            line(f"狀態　{state}"),
            line(f"時間　{duration(view.stats.active_ms)}"),
            *_vitals(view),
            _trip(view),
            _decision(view),
        ]
    )


def is_over(view: DashboardView) -> bool:
    """Nobody is there to press F1 in a headless run, so it ends when it no longer runs. READY: a goal was reached."""
    return view.run_state is not RunState.RUNNING
