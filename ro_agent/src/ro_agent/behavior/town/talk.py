"""One conversation at a time, page by page. A menu is answered only when it has exactly the entry we came for."""

from __future__ import annotations

import re
from collections.abc import Callable, Sequence

from ro_agent.behavior.memory import WAITING
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.state import HOSTED, TALKING, WINDOWS, Talk
from ro_agent.engine import events
from ro_agent.engine.types import ActionKind, DialogState, Priority, SourceRef, Ticket, Unit
from ro_agent.rules.names import visible

# No new page and no window for this long after our answer.
ANSWER_MS = 10_000
MAX_TURNS = 30
# So many answers of one talk may never have been given. After that the player looks at it.
MAX_UNHEARD = 2
LAST_MS = 5_000
# The client's own talks (repair, paid routes) may leave their window for a moment.
HOSTED_MS = 3_000
# A window that has refused so often to close stays open.
MOST_REFUSALS = 3

_COLOR = re.compile(r"\^[0-9A-Fa-f]{6}")

#: Which entry to pick: the options as shown and the number of menus answered before, to an index or None.
Chooser = Callable[[Sequence[str], int], int | None]


def plain(text: str) -> str:
    return _COLOR.sub("", text).strip()


def last_words(text: str) -> str:
    """What was said last. The window keeps the pages before, each under the name of who speaks."""
    lines: list[str] = []
    for line in map(plain, text.splitlines()):
        if re.fullmatch(r"\[.+\]", line):
            lines = []
        elif line:
            lines.append(line)
    return "".join(lines)[:80]


def close_windows(s: Situation) -> Outcome:
    """Nothing else goes while a shop or the storage is open."""
    if s.waiting(*WINDOWS):
        return Hold("等待視窗開關的結果")
    for kind, state, name in (
        (ActionKind.SHOP_CLOSE, s.frame.shop, "商店"),
        (ActionKind.STORAGE_CLOSE, s.frame.storage, "倉庫"),
        (ActionKind.REFINE_CLOSE, s.frame.refine, "精煉視窗"),
    ):
        if state is not None and state.open:
            if s.memory.town.failed(kind) >= MOST_REFUSALS:
                return Halt("window_stuck", f"{name}關不掉（{s.memory.town.failures[kind][1]}）")
            return s.intent(kind, {}, Priority.SUPPORT, f"關閉{name}", "這裡的事辦完了", None)
    return None


def pick(texts: Sequence[str]) -> Chooser:
    """The one entry that reads exactly like one of ``texts``."""

    def choose(options: Sequence[str], menus: int) -> int | None:
        found = [i for i, option in enumerate(options) if plain(option) in texts]
        return found[0] if len(found) == 1 else None

    return choose


def by_words(s: Situation, wanted: Sequence[Sequence[str]]) -> Chooser:
    """One menu after the other, by the words on the screen or by those that the server has sent."""

    def choose(options: Sequence[str], menus: int) -> int | None:
        sent = s.frame.dialog.server_options if s.frame.dialog is not None else ()
        for shown in (options, sent) if menus < len(wanted) else ():
            found = [i for i, option in enumerate(shown) if plain(option) in wanted[menus]]
            if len(found) == 1:
                return found[0]
        return None

    return choose


def entry(index: int) -> Chooser:
    """That one of the first menu; another menu is not expected."""

    def choose(options: Sequence[str], menus: int) -> int | None:
        return index if menus == 0 and index < len(options) else None

    return choose


def nothing(options: Sequence[str], menus: int) -> int | None:
    return None


def stranger(s: Situation) -> Outcome:
    """A dialog that nobody asked for: the player's. Only on the way to another job, one
    that asks for nothing is closed: some people call out to everybody who comes near."""
    dialog = s.frame.dialog
    if not _is_open(s) and not any(event.type == events.DIALOG_OPENED for event in s.frame.events):
        return None
    town = s.memory.town
    if s.waiting(*HOSTED) or _just_hosted(s):
        return None
    if town.talk is not None and (dialog is None or not dialog.open or _is_with(dialog, town.talk)):
        return None
    who = visible(dialog.npc_name or "") if dialog is not None else ""
    who = f"（{who}）" if who else ""
    # The guards of a guild do so again when a trip leads past them while its quest goes on (behavior.job_quest).
    changing = town.job is not None or (town.trip is not None and bool(s.memory.quest.job))
    if changing and dialog is not None and dialog.open and dialog.kind == "close":
        if s.waiting(ActionKind.DIALOG_CLOSE) is not None:
            return Hold("等對話關閉")
        if not town.failed(ActionKind.DIALOG_CLOSE) and s.locked(ActionKind.DIALOG_CLOSE) is None:
            args = {"step": dialog.step}
            why = f"路上有人搭話{who}，沒有要選的"
            return s.intent(ActionKind.DIALOG_CLOSE, args, Priority.SUPPORT, "關閉對話", why, None)
    return Halt("unknown_dialog", f"出現對話視窗{who}，交給玩家")


def in_the_way(s: Situation) -> bool:
    """A dialog that may still be the client's own, so stranger() does not speak up yet. No route starts meanwhile."""
    return _is_open(s) and _just_hosted(s)


def with_ours(s: Situation) -> bool:
    """The window is of the one whom town.talk has spoken to: the warper, on the way to somebody else."""
    town, dialog = s.memory.town, s.frame.dialog
    return town.talk is not None and dialog is not None and _is_with(dialog, town.talk)


def _is_open(s: Situation) -> bool:
    dialog = s.frame.dialog
    return dialog.open if dialog is not None else s.frame.blocking_window == "npc_dialog"


def _just_hosted(s: Situation) -> bool:
    hosted_ms = s.memory.town.hosted_ms
    return hosted_ms is not None and s.now - hosted_ms < HOSTED_MS


def _is_with(dialog: DialogState, talk: Talk) -> bool:
    return dialog.npc is not None and dialog.npc == talk.npc


def _lost(s: Situation, talk: Talk) -> Ticket | None:
    """The first of this talk whose end nobody knows, and that has not been dealt with."""
    return next(
        (
            ticket
            for ticket in s.context.open_tickets
            if ticket.kind in TALKING
            and ticket.state not in WAITING
            and ticket.created_ms >= talk.since_ms
            and ticket.operation_id not in talk.heard
        ),
        None,
    )


def _went_on(dialog: DialogState | None, talk: Talk, lost: Ticket) -> bool:
    """The page shows it."""
    if dialog is None or not dialog.open:
        return talk.opened
    if lost.kind is ActionKind.DIALOG_TALK:
        return _is_with(dialog, talk)
    return dialog.step != lost.args.get("step")


def converse(
    s: Situation,
    npc: Unit,
    about: str,
    choose: Chooser,
    label: str,
    source: SourceRef | None,
    pages: int = MAX_TURNS,
    number: int | None = None,
    word: str | None = None,
) -> Outcome:
    """None: the conversation has taken place and is over. ``number``: the answer when he asks how many. ``word``: when
    he asks for a name."""
    town, dialog = s.memory.town, s.frame.dialog
    if town.talk is None or (town.talk.about, town.talk.npc) != (about, npc.key):
        town.talk = Talk(npc.key, about, s.now, last_ms=s.now)
    talk = town.talk
    if (waiting := s.waiting(*TALKING)) is not None:
        return Hold(f"{label}：等待對話回應" if waiting.kind is not ActionKind.DIALOG_TALK else f"{label}：等 NPC 回應")
    if (lost := _lost(s, talk)) is not None:
        if _went_on(dialog, talk, lost):
            town.count_talk(talk, lost, s.now)
        else:
            # The client shows another page as soon as it has sent an answer, and takes none for a page that has gone
            # (its dialog_next and answered()). So if this page stays until the ticket is let go of (ticket_book.py
            # ANSWER_MS), it was never answered, and what comes below cannot do it twice.
            talk.unheard.add(lost.operation_id)
            if len(talk.unheard) > MAX_UNHEARD and s.now - lost.updated_ms >= LAST_MS:
                return Halt("unknown_result", f"{label}：對話操作的結果一直不明，請看畫面上的對話")
            return Hold(f"{label}：等對話回應")
    if town.failed(*TALKING) >= 3:
        why = next(town.failures[kind][1] for kind in TALKING if kind in town.failures)
        return Halt("dialog_stuck", f"{label}：對話連續被拒絕（{why}）")
    late = s.now - talk.last_ms >= ANSWER_MS
    if talk.refusal is not None:
        if dialog is None or not dialog.open or town.failed(ActionKind.DIALOG_CLOSE) or late:
            return Halt("npc_refused", talk.refusal)
        if talk.answered == dialog.step:
            return Hold(f"{label}：等對話關閉")
        return s.intent(
            ActionKind.DIALOG_CLOSE, {"step": dialog.step}, Priority.SUPPORT, label, "NPC 不接受，結束對話", source
        )
    if dialog is None or not dialog.open:
        if talk.opened:
            return None
        if talk.tries == 0:
            return s.intent(ActionKind.DIALOG_TALK, {"target": npc.key}, Priority.SUPPORT, label, "開始對話", source)
        return Halt("dialog_stuck", f"{label}：NPC 沒有回應") if late else Hold(f"{label}：等 NPC 回應")
    if not _is_with(dialog, talk):
        return Halt("unknown_dialog", f"{label}：和我們說話的不是要找的 NPC，交給玩家")
    if talk.turns >= pages:
        return Halt("unknown_dialog", f"{label}：對話超過 {pages} 頁還沒結束，交給玩家")
    if talk.answered == dialog.step or dialog.kind == "waiting":
        return Halt("dialog_stuck", f"{label}：對話停住沒有下一頁") if late else Hold(f"{label}：等下一頁")
    match dialog.kind:
        case "next":
            return s.intent(
                ActionKind.DIALOG_NEXT, {"step": dialog.step}, Priority.SUPPORT, label, "對話下一頁", source
            )
        case "close":
            return s.intent(ActionKind.DIALOG_CLOSE, {"step": dialog.step}, Priority.SUPPORT, label, "結束對話", source)
        case "menu":
            index = choose(dialog.options, talk.menus)
            if index is None:
                shown = "／".join(plain(option) for option in dialog.options[:6])
                return Halt("unknown_dialog", f"{label}：選單和預期不同（{shown}），交給玩家")
            if talk.menus and talk.asked == (talk.menus - 1, dialog.options, index):
                # Chosen once already, and here is the same menu again: the NPC will not do it.
                chosen, answer = plain(dialog.options[index]), last_words(talk.said)
                talk.refusal = f"{label}：NPC 不接受「{chosen}」" + (f"，說「{answer}」" if answer else "")
                return converse(s, npc, about, choose, label, source, pages, number, word)
            talk.asked = (talk.menus, dialog.options, index)
            text = dialog.options[index]
            args = {"step": dialog.step, "option": index, "text": text}
            return s.intent(ActionKind.DIALOG_CHOOSE, args, Priority.SUPPORT, label, f"選「{plain(text)}」", source)
        case "number" if number is not None:
            args = {"step": dialog.step, "value": number}
            return s.intent(ActionKind.DIALOG_NUMBER, args, Priority.SUPPORT, label, f"輸入 {number}", source)
        case "text" if word is not None:
            args = {"step": dialog.step, "text": word}
            return s.intent(ActionKind.DIALOG_TEXT, args, Priority.SUPPORT, label, f"輸入「{word}」", source)
    return Halt("unknown_dialog", f"{label}：NPC 要求輸入，交給玩家")
