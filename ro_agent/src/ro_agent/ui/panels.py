"""What each part of the console says for a DashboardView. No widgets here, so headless and tests can use it."""

from __future__ import annotations

from rich.text import Text

from ro_agent.engine.reasons import explain
from ro_agent.engine.types import Mode, PartyMember, RunState, SourceKind, Ticket, Unit
from ro_agent.engine.view import ConfigDiff, DashboardView, LogLine
from ro_agent.rules.permissions import named
from ro_agent.ui import labels
from ro_agent.ui.text import UNKNOWN, clean, duration, known, line, lines, pack

#: More log lines than this are not kept on the screen, whatever the controller hands over.
LOG_LINES = 200

LABEL = "dim"


def percent(current: int | None, maximum: int | None) -> str:
    """Rounded down: 44.9% must not read as 45% next to a rule that says "below 45%"."""
    if current is None or not maximum:
        return UNKNOWN
    return f"{current * 100 // maximum}%"


def _age(view: DashboardView) -> str:
    return UNKNOWN if view.data_age_ms is None else f"{view.data_age_ms} ms 前"


def header(view: DashboardView, width: int) -> Text:
    """The first line. What must always be seen comes first; the rest goes to a second line when narrow."""
    simulated = view.source is not SourceKind.LIVE
    state = (labels.STATES[view.run_state], labels.STATE_STYLES.get(view.run_state, "bold"))
    items = [
        line("RO Agent"),
        line((labels.SOURCES[view.source], "bold reverse" if simulated else "bold"), "｜", (labels.mode(view), "bold")),
        line(state),
        line(labels.connection(view)),
        line(f"租約 {view.lease}"),
        line(f"資料 {_age(view)}"),
        line(duration(view.stats.active_ms)),
        line(view.profile_name),
    ]
    if view.scenario:
        items.append(line(f"情境 {view.scenario}"))
    return pack(items, width)


def status(view: DashboardView, error: BaseException | None = None, ended: bool = False) -> Text:
    """Why nothing (or something) is going on. The last thing to be given up on a small screen."""
    if error is not None:
        return line(("錯誤　", "bold red"), f"{type(error).__name__}：{error}。已停止派送，按 Q 離開。")
    reason = view.state_reason or labels.STATES[view.run_state]
    # A replay says itself whether it was played to its end or stopped.
    if ended and view.source is not SourceKind.REPLAY:
        gone = "遊戲關掉了，或外掛在遊戲裡被停止" if view.source is SourceKind.LIVE else "資料來源已結束"
        reason = f"{gone}。按 Q 離開，再開始一次。{reason}"
    rows = [line(("狀態　", LABEL), (reason, labels.STATE_STYLES.get(view.run_state, "")))]
    if view.config_errors:
        more = f"（共 {len(view.config_errors)} 項，修好後按 F4）"
        rows.append(line(("設定有誤，沿用舊版　", "bold red"), view.config_errors[0], more))
    rows += _live_status(view)
    return lines(rows)


def _live_status(view: DashboardView) -> list[Text]:
    live = view.live
    if live is None:
        return []
    rows = []
    if live.login is not None:
        rows.append(line(("登入　", LABEL), (live.login, "bold red" if live.login_stopped else "bold yellow")))
    if view.lease == labels.LEASE_ASKED:
        rows.append(line(("請到遊戲視窗確認自動操作，確認前不會派送", "bold yellow")))
    if live.missing_permissions:
        names = named(live.missing_permissions)
        rows.append(line(("缺少權限　", "bold yellow"), names, "（看「設定.yaml」的 deny）"))
    if live.keeping:
        rows.append(line((live.keeping, "bold yellow")))
    return rows


def vitals(view: DashboardView) -> list[Text]:
    me = view.self
    return [
        line((f"{name}  ", LABEL), f"{known(now)} / {known(top)}  ", (percent(now, top), "bold"))
        for name, now, top in (("HP", me.hp, me.max_hp), ("SP", me.sp, me.max_sp))
    ]


def character(view: DashboardView) -> Text:
    me = view.self
    where = f"{known(me.map)} ({me.cell[0]}, {me.cell[1]})" if me.cell else f"地圖 {known(me.map)}"
    return lines(
        [
            line((known(me.job_name), "bold"), f"  Base {known(me.base_level)}  Job {known(me.job_level)}"),
            *vitals(view),
            line(("負重 ", LABEL), percent(me.weight, me.max_weight), ("  箭矢 ", LABEL), _ammo(view)),
            line(f"{'名字未知' if me.name is None else me.name}  ", (where, LABEL)),
        ]
    )


def _ammo(view: DashboardView) -> str:
    if view.self.ammo_item_id == 0:
        return "未裝備"
    return known(view.ammo_count)


def decision(view: DashboardView) -> Text:
    made = view.decision
    if made is None:
        return line("尚無決策")
    rows: list[Text] = []
    if made.intent is None:
        rows += [line(("建議　", LABEL), ("不動作", "bold")), line(("原因　", LABEL), made.reason)]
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
        rows.append(line(("來源　", LABEL), str(made.intent.source)))
    return lines(rows)


def trip(view: DashboardView) -> Text:
    stats = view.stats
    used = "、".join(f"{_item(view, item)} × {amount}" for item, amount in sorted(stats.items_used.items())) or "無"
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


def target(view: DashboardView) -> Text:
    rows = [line("沒有目標") if view.target is None else _unit(view, view.target)]
    if view.open_tickets:
        # The oldest is the one that is waited for.
        first, more = view.open_tickets[0], len(view.open_tickets) - 1
        rows.append(line(("票據  ", LABEL), _ticket(first), f"（另 {more} 張）" if more else ""))
        if first.reason:
            rows.append(line(("說明  ", LABEL), explain(first.reason) or ""))
    else:
        rows.append(line(("票據  ", LABEL), _no_ticket(view)))
    if (errand := labels.errand(view)) is not None:
        rows.append(line(("進度  ", LABEL), errand))
    return lines(rows)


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
        rows.append(line(name, f"　HP {member_health(member)}　{known(member.map)}"))
    return rows


def _no_ticket(view: DashboardView) -> str:
    if view.source is SourceKind.REPLAY:
        return "無（重播不派送）"
    return "無（觀察模式不派送）" if view.mode is Mode.OBSERVE else "無"


def _unit(view: DashboardView, unit: Unit) -> Text:
    here = view.self.cell
    far = f"{max(abs(here[0] - unit.cell[0]), abs(here[1] - unit.cell[1]))} 格" if here else UNKNOWN
    return line((known(unit.name), "bold"), f"  距離 {far}  HP {percent(unit.hp, unit.max_hp)}")


def _ticket(ticket: Ticket) -> str:
    return f"{labels.ACTIONS[ticket.kind]}　{labels.TICKETS[ticket.state]}"


def log(entries: tuple[LogLine, ...]) -> Text:
    return lines(
        line((duration(entry.at_ms, tenths=True), LABEL), f"  {entry.category}  {entry.text}")
        for entry in entries[-LOG_LINES:]
    )


def keys(view: DashboardView, width: int, read_only: bool) -> Text:
    """Stop comes first when there is little room."""
    replay = view.source is SourceKind.REPLAY
    start = "播放／暫停" if replay else "開始"
    entries = [("F1", start), ("F2", "暫停"), ("F3", "停止"), ("F4", "重載"), ("F5", "方案"), ("F6", "詳情")]
    if not replay and not read_only:
        other = "模擬執行" if view.source is SourceKind.MOCK else "自動操作"
        entries.append(("F7", "改為觀察" if view.mode is Mode.ACTIVE else other))
    if view.source is SourceKind.MOCK:
        entries.append(("F8", "情境"))
    entries.append(("Q", "離開"))
    if width < 65:
        entries.insert(0, entries.pop(2))
    return pack([line((key, "bold reverse"), f" {word}") for key, word in entries], width)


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
    place = f"　{change.source}" if change.source else ""
    return [line(f"  {change.path}{place}"), line("    舊　", old), line("    新　", (clean(new), "bold"))]


def details(view: DashboardView) -> Text:
    rows = [line(("候選", "bold"))]
    rows += _candidate(view)
    rows += [Text(""), line(("略過的規則", "bold"))]
    skipped = view.decision.skipped if view.decision else ()
    for rule in skipped:
        place = f"　{rule.source}" if rule.source else ""
        rows.append(line(f"  {rule.label}：{rule.reason}{place}"))
    if not skipped:
        rows.append(line("  無"))
    epochs = view.epochs
    rows += [
        Text(""),
        line(("世代與快照", "bold")),
        line(f"  快照修訂 {known(view.frame_index)}　資料時間 {_age(view)}"),
        line(f"  世代 {epochs.generation}　連線 {epochs.session}　地圖 {epochs.map}"),
        line(f"  控制 {epochs.control}　方案 {epochs.profile}　權限 {epochs.access}"),
        Text(""),
        line(("票據歷程", "bold")),
    ]
    shown = {ticket.operation_id: ticket for ticket in (*view.recent_tickets, *view.open_tickets)}
    for ticket in sorted(shown.values(), key=lambda t: t.created_ms, reverse=True):
        times = f"{duration(ticket.created_ms, tenths=True)} 至 {duration(ticket.updated_ms, tenths=True)}"
        rows.append(line(f"  {times}  {_ticket(ticket)}"))
        rows.append(line(f"    操作 {ticket.operation_id}　票據 {ticket.ticket_id}", _because(ticket.reason)))
    if not shown:
        rows.append(line("  無"))
    if view.live is not None:
        rows += [Text(""), line(("隊伍", "bold")), *_party(view.live.party)]
        if view.live.name_differences:
            rows += [Text(""), line(("名稱與隨附的表不同", "bold"))]
            rows += [line("  ", text) for text in view.live.name_differences]
    return lines(rows)


def _because(reason: str | None) -> str:
    return f"　{explain(reason)}" if reason else ""


def _candidate(view: DashboardView) -> list[Text]:
    made = view.decision
    if made is None:
        return [line("  尚無決策")]
    if made.intent is None:
        halted = f"（{labels.halt(made.halt)}）" if made.halt else ""
        return [line(f"  不動作：{made.reason}{halted}")]
    intent = made.intent
    cost = "、".join(_cost(view, what, amount) for what, amount in intent.cost.items()) or "無"
    return [
        line("  ", (intent.label, "bold"), f"　{labels.ACTIONS[intent.kind]}"),
        line(f"  原因　{intent.reason}"),
        line(f"  優先序　{labels.PRIORITIES[intent.priority]}　有效 {intent.ttl_ms} ms　消耗 {cost}"),
        line(f"  來源　{intent.source or '內建規則'}"),
    ]


def _cost(view: DashboardView, what: str, amount: int) -> str:
    kind, _, item = what.partition(":")
    return f"{_item(view, int(item))} × {amount}" if item.isdecimal() else f"{kind.upper()} {amount}"


def _item(view: DashboardView, item_id: int) -> str:
    return view.item_names.get(item_id) or f"道具 {item_id} 號"


def summary(view: DashboardView) -> Text:
    """The end of a headless run."""
    state = f"{labels.STATES[view.run_state]}　{view.state_reason}"
    return lines(
        [
            line(f"{labels.SOURCES[view.source]}｜{labels.mode(view)}　方案 {view.profile_name}"),
            line(f"狀態　{state}"),
            line(f"時間　{duration(view.stats.active_ms)}"),
            *vitals(view),
            trip(view),
            decision(view),
        ]
    )


def is_over(view: DashboardView) -> bool:
    """Nobody is there to press F1 in a headless run, so it ends when it no longer runs. READY: a goal was reached."""
    return view.run_state not in (RunState.RUNNING, RunState.RECOVERING)
