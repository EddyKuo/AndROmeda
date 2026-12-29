"""What the cards and the lines of the console say for a view. Nothing here is a widget.

The centre of the overview is in ui.hero, the party in ui.members, the strokes they are drawn with in ui.draw.
"""

from __future__ import annotations

from collections.abc import Iterable, Mapping, Sequence

from rich.cells import cell_len
from rich.text import Text
from textual.content import Content

from ro_agent.engine.play import Fate, Minute, Moved, Planned, SettingRow, Stock
from ro_agent.engine.types import Mode, RunState, SourceKind
from ro_agent.engine.view import DashboardView
from ro_agent.engine.words import place
from ro_agent.rules import levels, map_names
from ro_agent.rules.bag import OVERWEIGHT_PCT
from ro_agent.rules.error_words import error_text
from ro_agent.rules.permissions import named
from ro_agent.ui import labels
from ro_agent.ui.digest import Told
from ro_agent.ui.draw import (
    BAD,
    EXP,
    GOOD,
    INK,
    MAIN,
    SOFT,
    SP,
    WARN,
    ZENY,
    bar,
    chart,
    fit,
    head,
    number,
    pack,
    pad,
    percent,
    right,
    row,
    rows,
    span,
    spread,
    trend,
    warning,
    wrap,
)
from ro_agent.ui.hero import MARKS, STATES, doing
from ro_agent.ui.members import health
from ro_agent.ui.news import Happening, Kind
from ro_agent.ui.text import clean, duration, known, line, lines, to_the_minute

#: Older than this the data is worth a word.
STALE_MS = 2_000
#: The rate of the last minutes, next to that of the whole run.
LATELY = 10
#: No sooner is there a rate of what was earned: one sale would make a fortune of it.
HOUR_FROM_MS = 300_000
FATES = {Fate.SELL: "賣掉", Fate.STORE: "存倉", Fate.KEEP: "留著", Fate.WORN: "穿著"}


# --- the lines on top of every page ----------------------------------------------------------------


def header(view: DashboardView, width: int) -> Content:
    """What must always be seen comes first; the rest goes to a second line when narrow."""
    simulated = view.source is not SourceKind.LIVE
    state = f" {MARKS.get(view.run_state, '●')} {labels.STATES[view.run_state]} "
    colour = STATES.get(view.run_state, WARN)
    colour = "$foreground" if colour == SOFT else colour
    items = [
        Content.assemble((state, f"bold {INK} on {colour}")),
        row((labels.SOURCES[view.source], f"bold {WARN}" if simulated else "bold"), "｜", (labels.mode(view), "bold")),
        row((labels.connection(view), SOFT if view.connected else f"bold {WARN}")),
        row(("方案 ", SOFT), map_names.in_short(view.plan)),
    ]
    if view.data_age_ms is None:
        items.append(row(("資料 未知", SOFT)))
    elif view.data_age_ms >= STALE_MS:
        # In whole seconds: a number that moves with every frame draws the line anew each time.
        items.append(row((f"資料是 {view.data_age_ms // 1000} 秒前的", f"bold {WARN}")))
    if view.source is SourceKind.LIVE and view.mode is Mode.ACTIVE:
        items.append(row(("操作的是 ", SOFT), view.hands))
    if view.scenario_text:
        items.append(row(("情境 ", SOFT), view.scenario_text))
    time = row((duration(view.stats.active_ms), "bold"))
    first, *more = pack(items, width - time.cell_length - 2).split("\n")
    return rows([spread(first, time, width), *more])


def status(view: DashboardView, width: int, error: BaseException | None, ended: bool, *, brief: bool) -> Content:
    """What keeps it from going on, and what the player has to do. ``brief``: the page itself tells what goes on."""
    if error is not None:
        return warning("錯誤　", f"bold {BAD}", f"{error_text(error)}。已停止操作，按 Q 離開。", width)
    style = f"bold {STATES.get(view.run_state, WARN)}"
    reason = view.state_reason or labels.STATES[view.run_state]
    found = []
    # A replay says itself whether it was played to its end or stopped.
    if ended and view.source is not SourceKind.REPLAY:
        gone = "遊戲關掉了，或外掛在遊戲裡被停止" if view.source is SourceKind.LIVE else "資料來源已結束"
        found.append(warning("結束　", f"bold {WARN}", f"{gone}。按 Q 離開，再開始一次。{reason}", width))
    elif view.run_state is not RunState.RUNNING:
        if not brief:
            found.append(row(("狀態　", SOFT), (reason, style)))
    elif not brief:
        what, why = doing(view)
        found.append(row(("現在　", SOFT), what, (f"　{why}", SOFT)).truncate(width, ellipsis=True))
    if view.config_errors:
        more = f"（共 {len(view.config_errors)} 項，修好後按 F4）"
        found.append(warning("設定有誤，沿用舊版　", f"bold {BAD}", view.config_errors[0] + more, width))
    found += [warning("要你處理　", f"bold {WARN}", said, width) for said in view.to_do]
    return rows([*found, *_live_status(view, width)])


def alarms(view: DashboardView, error: BaseException | None, ended: bool) -> bool:
    """Whether one of these lines wants something of the player."""
    return error is not None or ended or bool(view.config_errors or view.to_do) or bool(_live_status(view, 80))


def _live_status(view: DashboardView, width: int) -> list[Content]:
    live, strong = view.live, f"bold {WARN}"
    if live is None:
        return []
    found = []
    if live.login is not None:
        found.append(row(("登入　", SOFT), (live.login, f"bold {BAD}" if live.login_stopped else strong)))
    if view.lease == labels.LEASE_ASKED:
        found.append(row(("請到遊戲視窗確認自動操作，確認前不會操作", strong)))
    if live.missing_permissions:
        names = named(live.missing_permissions)
        found.append(warning("缺少權限　", strong, f"{names}，看「設定.yaml」的不准清單（deny）", width))
    if live.keeping:
        found += [row((line, strong)) for line in wrap(live.keeping, width)]
    return found


# --- the character ---------------------------------------------------------------------------------


def meter(name: str, now: int | None, top: int | None, told: str, about: str, width: int, colour: str) -> Content:
    """A name, a gauge and the numbers, each in its own column."""
    left, tail = 8, 16
    gauge = max(6, width - 2 - left - 5 - tail)
    return Content.assemble(
        (f" {pad(name, left)}", SOFT),
        bar(now, top, gauge, colour),
        (right(told, 5), "bold"),
        (f"  {clean(about)}", SOFT),
    )


def character(view: DashboardView, width: int) -> Content:
    me = view.self
    where = map_names.told(me.map, me.cell)
    name = "名字未知" if me.name is None else me.name
    title = clean(f"{known(me.job_name)}　{name}")
    if cell_len(title) + cell_len(where) > width - 5:
        where = map_names.told(me.map)
    if cell_len(title) + cell_len(where) > width - 5:
        where = map_names.in_short(where)
    found = [head(title, width, where), *vitals(view, width)]
    for word, level, exp, takes, rate in (
        ("Base", me.base_level, me.base_exp, me.base_exp_next, view.stats.base_exp_per_hour),
        ("Job", me.job_level, me.job_exp, me.job_exp_next, view.stats.job_exp_per_hour),
    ):
        about = f"{span((takes - exp) * 3_600_000 // rate)}升級" if exp is not None and takes and rate else ""
        name = word if level is None else f"{word} {level}"
        if levels.is_last(takes):
            found.append(meter(name, 1, 1, "", "已滿級", width, EXP))
        else:
            found.append(meter(name, exp, takes, percent(exp, takes), about, width, EXP))
    if me.max_ap:
        # Only the fourth jobs have them. The last, where there may be no room.
        told = f"{number(me.ap)} / {number(me.max_ap)}"
        found.append(meter("AP", me.ap, me.max_ap, percent(me.ap, me.max_ap), told, width, MAIN))
    return rows(found)


def vitals(view: DashboardView, width: int) -> list[Content]:
    me = view.self
    found = [
        meter(name, now, top, percent(now, top), f"{number(now)} / {number(top)}", width, colour)
        for name, now, top, colour in (("HP", me.hp, me.max_hp, health(me.hp, me.max_hp)), ("SP", me.sp, me.max_sp, SP))
    ]
    home = None if view.play is None else view.play.survey.home_weight_pct
    share = 0 if me.weight is None or not me.max_weight else me.weight * 100 // me.max_weight
    heavy = BAD if share >= OVERWEIGHT_PCT else WARN if share >= (home or 70) - 10 else GOOD
    limit = "" if home is None else f"到 {home}% 回城"
    found.append(meter("負重", me.weight, me.max_weight, percent(me.weight, me.max_weight), limit, width, heavy))
    return found


# --- what it earns ---------------------------------------------------------------------------------


def lately(minutes: tuple[Minute, ...], what: str) -> int | None:
    """Per hour, from the last whole minutes."""
    whole = minutes[:-1][-LATELY:]
    return sum(getattr(minute, what) for minute in whole) * 60 // len(whole) if len(whole) >= 3 else None


def zeny_an_hour(view: DashboardView) -> int | None:
    """What the purse wins or loses. None: nobody knows, or it is too early to say."""
    change, active = None if view.play is None else view.play.zeny_change, view.stats.active_ms
    return None if change is None or active < HOUR_FROM_MS else change * 3_600_000 // active


def income(view: DashboardView, width: int, height: int) -> Content:
    """The rates and the purse, each with its curve over the minutes. The rows left over make the curves taller."""
    stats, play = view.stats, view.play
    minutes = () if play is None else play.minutes
    room = width - 2
    left = max(0, height - 4)
    tall = [min(4, left // 3 + (at < left % 3)) for at in range(3)]
    found = [head("收益", width, f"擊殺 {number(stats.kills)}　死亡 {number(stats.deaths)}")]
    for word, what, rate, deep in (
        ("Base", "base_exp", stats.base_exp_per_hour, tall[0]),
        ("Job", "job_exp", stats.job_exp_per_hour, tall[1]),
    ):
        recent = lately(minutes, what)
        told = [
            row((f"{pad(word, 5)}經驗／時　", SOFT), (labels.per_hour(rate), "bold")),
            row("" if recent is None else (f"　近 {LATELY} 分 {recent:,}", SOFT)),
        ]
        found += [fit(room, *told), *chart([getattr(minute, what) for minute in minutes], room, deep, EXP)]
    change = None if play is None else play.zeny_change
    hourly = zeny_an_hour(view)
    found.append(
        fit(
            room,
            row(("Zeny　", SOFT), (number(view.self.zeny), "bold")),
            row("" if change is None else ("　這次 ", SOFT), "" if change is None else f"{change:+,}"),
            row("" if hourly is None else (f"　每小時 {hourly:+,}", SOFT)),
            row((f"　花掉 {stats.zeny_spent:,}", SOFT)),
        )
    )
    purse = [minute.zeny for minute in minutes]
    if any(value is not None for value in purse):
        found += chart(trend(purse), room, tall[2], ZENY)
    return rows([found[0], *(each.pad_left(1) for each in found[1:])])


# --- what it carries -------------------------------------------------------------------------------


def stock(entry: Stock, width: int, goes_home: bool) -> Content:
    low = entry.have < entry.least
    top = max(entry.wanted, entry.least, 1)
    colour = BAD if low or not entry.have else WARN if entry.have * 2 < entry.wanted else GOOD
    told = f"{entry.have:,} / {entry.wanted:,}" if entry.wanted else f"{entry.have:,}"
    # A word for it, not only the colour.
    limit = f"低於 {entry.least:,} 回城" if entry.least and goes_home else ""
    note = limit if not low else "不夠，要補" if goes_home else "不夠，自己補"
    name, numbers, tail = 11, max(14, cell_len(told) + 1), 18
    if width - 2 - name - numbers - tail < 8:
        note, tail = "要補" if low else "", 5
    gauge = max(4, width - 2 - name - numbers - tail)
    return Content.assemble(
        f" {pad(clean(entry.name), name - 1)} ",
        bar(entry.have, top, gauge, colour),
        (right(told, numbers), "bold"),
        (f" {note}", f"bold {BAD}" if low else SOFT),
    )


def stocks(view: DashboardView, width: int, height: int) -> Content:
    found = () if view.play is None else view.play.survey.stocks
    if not found:
        unknown = view.play is None or view.play.survey.bag is None
        return rows([head("補給", width), row((" 還沒讀到背包" if unknown else " 設定裡沒有要帶的補給", SOFT))])
    # What is short comes first; the rest as the settings have it.
    ordered = sorted(found, key=lambda entry: entry.have >= entry.least)
    short = sum(1 for entry in found if entry.have < entry.least)
    most = max(1, height - 1)
    shown = ordered if len(ordered) <= most else ordered[: most - 1]
    more = [row((f" 另 {len(ordered) - len(shown)} 種，看「物品」", SOFT))] if len(shown) < len(ordered) else []
    if not more and len(shown) < most and (used := _used(view)):
        more = [row((f" 用掉 {'、'.join(used)}", SOFT))]
    about = (f"{short} 種要補", f"bold {BAD}") if short else "還不用補"
    goes_home = view.play is not None and view.play.survey.home_for_stock
    return rows([head("補給", width, about), *(stock(entry, width, goes_home) for entry in shown), *more])


def _used(view: DashboardView) -> list[str]:
    used = sorted(view.stats.items_used.items())
    return [f"{view.item_names.get(item) or f'道具 {item} 號'} × {amount:,}" for item, amount in used]


def _in_rows(word: str, things: Iterable[str], width: int) -> list[Content]:
    """Behind their word, and below each other where there are too many for one row."""
    packed = pack((row(thing) for thing in things), width - 7).split("\n")
    return [row((f" {pad(word if at == 0 else '', 6)}", SOFT), each) for at, each in enumerate(packed)]


def every_stock(view: DashboardView, width: int) -> Content:
    """All of them in few rows, also those of which the bag holds none."""
    found = () if view.play is None else view.play.survey.stocks
    if not found:
        return stocks(view, width, 2)
    told = pack((_brief(entry) for entry in found), width - 2).split("\n")
    used = _used(view)
    return rows(
        [
            head("補給", width),
            *(each.pad_left(1) for each in told),
            *(_in_rows("用掉", used, width) if used else ()),
        ]
    )


def _brief(entry: Stock) -> Content:
    low = entry.have < entry.least
    told = f"{entry.have:,} / {entry.wanted:,}" if entry.wanted else f"{entry.have:,}"
    return row(clean(entry.name), " ", (told, "bold"), (" 要補" if low else "", f"bold {BAD}"))


# --- what comes of it ------------------------------------------------------------------------------

NEWS = {
    Kind.KILL: ("▼", BAD),
    Kind.LOOT: ("+", GOOD),
    Kind.PRIZE: ("★", MAIN),
    Kind.LEVEL: ("▲", EXP),
    Kind.JOB: ("▲", EXP),
    Kind.DEATH: ("×", BAD),
    Kind.TOWN: ("«", SP),
    Kind.OUT: ("»", SP),
}


HAUL = (("picked", "撿到"), ("sold", "賣掉"), ("stored", "存倉"))


def haul(view: DashboardView, happened: Sequence[Happening], width: int, height: int) -> Content:
    """Kills and loot as they come, the newest last."""
    moved = () if view.play is None else view.play.moved
    sums = [(word, sum(each.amount for each in moved if each.how == how)) for how, word in HAUL]
    title = head("戰果", width, "　".join(f"{word} {amount:,} 件" for word, amount in sums if amount))
    if not happened:
        return rows([title, row((" 打倒怪、撿到東西會列在這裡", SOFT))])
    return rows([title, *(_happening(each) for each in [*happened][-max(1, height - 1) :])])


def _happening(told: Happening) -> Content:
    mark, colour = NEWS[told.kind]
    loud = told.kind not in (Kind.KILL, Kind.LOOT)
    return row(
        (f" {to_the_minute(told.at_ms)}  ", SOFT),
        (f"{mark} {told.kind.value}  ", f"bold {colour}" if loud else colour),
        (told.text, "bold" if loud else ""),
        (f" × {told.amount:,}" if told.amount > 1 else "", "bold"),
    )


# --- the log ---------------------------------------------------------------------------------------

CATEGORIES = {
    "錯誤": BAD,
    "事件": "",
    "狀態": GOOD,
    "連線": WARN,
    "登入": SP,
    "設定": SP,
    "決策": "",
    "動作": SOFT,
}


def recent(found: Iterable[Told], width: int, height: int) -> Content:
    """The last things that matter, newest last."""
    title, found = head("最近的事", width, "全部在「紀錄」"), [*found]
    if not found:
        return rows([title, row((" 還沒有事情發生", SOFT))])
    return rows([title, *(entry(told, width - 1) for told in found[-max(1, height - 1) :])])


def entry(told: Told, width: int) -> Content:
    often = f"（{told.times} 次）" if told.times > 1 else ""
    text = row(
        (f" {duration(told.at_ms)}  ", SOFT), (told.category, CATEGORIES.get(told.category, "")), f"  {told.text}"
    )
    return text.truncate(max(1, width - cell_len(often)), ellipsis=True) + row((often, SOFT))


# --- the bag ---------------------------------------------------------------------------------------


_FATES = {Fate.SELL: "yellow", Fate.STORE: "cyan", Fate.KEEP: "", Fate.WORN: "dim"}


def bag_head(bag: tuple[Planned, ...] | None) -> Content:
    if bag is None:
        return row(("還沒讀到背包", SOFT))
    count = {fate: sum(1 for thing in bag if thing.fate is fate) for fate in Fate}
    told = "　".join(f"{word} {count[fate]} 種" for fate, word in FATES.items() if count[fate])
    return row((f"背包 {len(bag)} 種", "bold"), (f"　下次回城：{told}" if told else "", SOFT))


def bag_row(thing: Planned) -> tuple[Text, ...]:
    moves = f"{thing.moves:,}／{thing.amount:,}" if 0 < thing.moves < thing.amount else f"{thing.amount:,}"
    amount = line(moves)
    amount.justify = "right"
    return line(thing.name), amount, line((FATES[thing.fate], _FATES[thing.fate])), line(thing.why)


def moved(found: tuple[Moved, ...], ways: Iterable[tuple[str, str]], names: Mapping[int, str], width: int) -> Content:
    told: list[Content] = []
    for how, word in ways:
        things = [f"{names.get(m.item_id) or f'道具 {m.item_id} 號'} × {m.amount:,}" for m in found if m.how == how]
        if things:
            told += _in_rows(word, things, width)
    return rows(told) if told else row((" 還沒有東西進出", SOFT))


# --- the settings ----------------------------------------------------------------------------------


def plan_head(view: DashboardView) -> Content:
    return row(
        ("方案　", SOFT),
        (view.plan, "bold"),
        (f"　第 {view.epochs.profile} 版" if view.epochs.profile else "", SOFT),
        ("　改好檔案後存檔，一兩秒後生效；沒有生效就按 F4", SOFT),
    )


def plan_news(view: DashboardView) -> Text:
    """What there is to say of the settings before anybody asked for a reload."""
    found = [line((f"設定有誤，沿用舊版：{error}", "bold red")) for error in view.config_errors]
    if view.config_held:
        found.append(line((view.config_held, "bold yellow")))
    found += [
        line(("提醒　", "bold yellow"), warning) for warning in view.config_warnings if warning != view.config_held
    ]
    return lines(found)


def setting(told: SettingRow) -> Text:
    where = f"　{place(told.source)}" if told.source else "　預設"
    return line(f"{told.path[-1]}：", (told.value, "bold"), (where, "dim"))


def about_setting(told: SettingRow) -> Content:
    where = place(told.source) if told.source else "沒有寫，用預設值"
    return row((" › ".join(told.path), "bold"), (f"　{where}", SOFT), f"　{told.about}" if told.about else "")
