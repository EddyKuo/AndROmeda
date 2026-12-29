"""The centre of the console: where in the round it is, what it does now and why, and whom it fights."""

from __future__ import annotations

from rich.cells import cell_len
from textual.content import Content

from ro_agent.engine.play import ROUND, Stage
from ro_agent.engine.reasons import explain
from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import DashboardView
from ro_agent.rules import map_names
from ro_agent.ui import cells as console_cells
from ro_agent.ui import labels
from ro_agent.ui.draw import FOE, GOOD, INK, MAIN, SOFT, WARN, Part, bar, pad, percent, row, rows, short_time, spread
from ro_agent.ui.text import UNKNOWN, known

STAGES = {
    Stage.SUPPLY: "補給",
    Stage.TRAVEL: "出門",
    Stage.HUNT: "打怪撿物",
    Stage.RETURN: "回城",
    Stage.STORE: "存倉",
    Stage.SELL: "賣東西",
    Stage.REPAIR: "整理裝備",
    Stage.ERRAND: "辦事",
    Stage.REST: "休息",
}
STATES = {RunState.RUNNING: GOOD, RunState.FAULTED: "$error", RunState.READY: MAIN, RunState.DISABLED: SOFT}
MARKS = {RunState.RUNNING: "▶", RunState.PAUSED: "┃┃", RunState.FAULTED: "✕"}
#: From this width on the foe stands beside what is done to it, not below.
WIDE = 76
_LABEL = 6


def hero(view: DashboardView, width: int, height: int) -> Content:
    """``height``: how many rows there are; the way of the round takes three of them if it can."""
    room = width - 2
    what, why = doing(view)
    foe = target(view, 46 if width >= 130 else 42 if width >= 96 else 34) if width >= WIDE else None
    said = room - _LABEL - (foe.cell_length + 2 if foe else 0)
    first = Content.assemble(
        _label("現在"), what.truncate(said, ellipsis=True, pad=True), *(("  ", foe) if foe else ())
    )
    words = [first, Content.assemble(_label("原因"), (row(why or "沒有說明").plain, "$foreground 85%"))]
    if foe is None:
        words.append(Content.assemble(_label("目標"), target(view, room - _LABEL)))
    if about := labels.errand(view) or ("" if view.play is None else view.play.survey.doing):
        words.append(row(_label("進度"), about))
    elif limits := _home_when(view, room - _LABEL):
        words.append(row(_label("回城"), (limits, SOFT)))
    # One row is left for the way of the round, and a second one for what comes next only beside its plate.
    if (ahead := labels.ahead(view)) and (not height or len(words) + 2 <= height):
        many = 2 if height >= len(words) + 5 else 1
        told = _ahead(ahead, room - _LABEL, many)
        words += [row(_label("接著" if at == 0 else ""), each) for at, each in enumerate(told)]
    way = track(view, room, tall=height >= len(words) + 3)
    if height >= len(words) + len(way) + 1:
        way.append(Content(""))
    return rows(line.truncate(room, ellipsis=True).pad_left(1) for line in (*way, *words))


def _ahead(aims: tuple[tuple[str, str], ...], width: int, most: int) -> list[Content]:
    """In up to ``most`` rows. None is cut in two as long as there is another row for it."""
    found: list[Content] = []
    for text, far in aims:
        each = row(map_names.in_short(text), (f" {far}" if far else "", "bold"))
        longer = Content.assemble(found[-1], ("　｜　", SOFT), each) if found else each
        if found and (longer.cell_length <= width or len(found) == most):
            found[-1] = longer
        else:
            found.append(each)
    return found


def _label(text: str) -> Content:
    return row((pad(text, _LABEL), SOFT))


def track(view: DashboardView, width: int, *, tall: bool) -> list[Content]:
    """The parts of the round as stops on a way, and the one it is at as a filled plate."""
    play = view.play
    now = None if play is None else play.survey.stage
    stops = [*ROUND] if now is None or now in ROUND else [*ROUND, now]
    names = [STAGES[stage] for stage in stops]
    at = -1 if now is None else stops.index(now)
    if play is not None and at >= 0:
        names[at] = f"  {names[at]}  {short_time(play.stage_ms)}  "
    rounds = row(("第 ", SOFT), (f"{play.rounds + 1}", "bold"), (" 趟", SOFT)) if play and at >= 0 else row("")
    used = sum(row(name).cell_length for name in names)
    room = width - used - (rounds.cell_length + 2)
    if room < len(names) - 1:
        room, rounds = width - used, row("")
    gap = max(1, min(24, room // (len(names) - 1)))
    found: list[Part] = []
    before = cells = 0
    for number, name in enumerate(names):
        if number:
            line = ("━" if number <= at else "─") * max(1, gap - 2)
            style = f"{MAIN} 70%" if number <= at else "$track-line"
            found.append((f" {line} " if gap > 2 else line, style))
            cells += gap
        if number == at:
            before = cells
            found.append(Content.assemble((name, f"bold {INK} on {MAIN}")))
        else:
            found.append((name, "" if number < at else SOFT))
        cells += row(name).cell_length
    way = spread(row(*found), rounds, width) if rounds.cell_length else row(*found)
    if not tall:
        return [way]
    plate = row(names[at]).cell_length if at >= 0 else 0
    # An old console draws half blocks wider than their cells: there the plate is filled to its full height.
    halves = ((" ", f"on {MAIN}"),) * 2 if console_cells.draws_wide() else (("▄", MAIN), ("▀", MAIN))
    above, below = (Content.assemble(" " * before, (half * plate, style)) for half, style in halves)
    return [above, way, below]


def doing(view: DashboardView) -> tuple[Content, str]:
    """What it does at this moment, and why."""
    made, state = view.decision, view.run_state
    if state is not RunState.RUNNING:
        hint = "，按 F1 或「開始」" if state in (RunState.READY, RunState.PAUSED) else ""
        if view.lease == labels.LEASE_ASKED:
            hint = "，等你在遊戲裡按允許"
        elif view.coming_back:
            hint = "，等一下會自己繼續。不想等就按 F1"
        style = f"bold {STATES.get(state, WARN)}"
        return row((labels.STATES[state] + hint, style)), view.state_reason
    if made is None:
        return row(("還沒決定要做什麼", "bold")), "等待遊戲的第一份資料"
    if made.intent is None:
        if made.halt:
            return row((f"停下：{labels.halt(made.halt)}", f"bold {WARN}")), made.reason
        return row((labels.under_way(view), "bold")), made.reason
    acts = view.mode is Mode.ACTIVE and view.source is not SourceKind.REPLAY
    waits = ""
    if view.open_tickets:
        first = view.open_tickets[0]
        waits = f"（{labels.TICKETS[first.state]}）"
        if first.reason and (why := explain(first.reason)):
            waits = f"（{labels.TICKETS[first.state]}：{why}）"
    return row(("" if acts else "建議 ", SOFT), (made.intent.label, "bold"), (f"  {waits}", SOFT)), made.intent.reason


def target(view: DashboardView, width: int) -> Content:
    unit, here = view.target, view.self.cell
    if unit is None:
        return row((pad("沒有目標", width), SOFT))
    far = f"{max(abs(here[0] - unit.cell[0]), abs(here[1] - unit.cell[1]))} 格" if here else UNKNOWN
    share = percent(unit.hp, unit.max_hp)
    gauge = max(6, min(18, width // 3))
    name = known(unit.name)
    tail = 2 + 5 + gauge + 5
    return Content.assemble(
        (pad(name, max(8, width - tail)), f"bold {FOE}"),
        (pad(f"  {far}", 7), SOFT),
        bar(unit.hp, unit.max_hp, gauge, FOE),
        (f"{share:>5}" if share != UNKNOWN else f" {share}", "bold"),
    )


def _home_when(view: DashboardView, width: int) -> str:
    """While it hunts: what will send it home."""
    survey = None if view.play is None else view.play.survey
    if survey is None or survey.stage is not Stage.HUNT:
        return ""
    limits = [f"負重到 {survey.home_weight_pct}%"] if survey.home_weight_pct else []
    if survey.home_for_stock:
        limits += [f"{entry.name}低於 {entry.least:,}" for entry in survey.stocks if entry.least]
    text = "、".join(limits)
    for most in range(len(limits) - 1, 0, -1):
        if cell_len(text) <= width:
            break
        text = f"{'、'.join(limits[:most])}，另 {len(limits) - most} 項"
    return text
