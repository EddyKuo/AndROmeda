"""Talking to the people of a quest. Unlike ``town.talk`` it takes the answers by what is asked, in any order, and goes
on with a talk that began by walking into somebody."""

from __future__ import annotations

import re
from collections.abc import Mapping, Sequence

from ro_agent.behavior import escape
from ro_agent.behavior.job_quest import cipher
from ro_agent.behavior.job_quest.state import QuestMemory, QuestTalk
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town.places import UNSEEN
from ro_agent.behavior.town.state import REFUSED, TALKING
from ro_agent.behavior.town.talk import last_words, plain
from ro_agent.config.job_quests import Answer, Input, QuestStep, Told
from ro_agent.engine.types import ActionKind, DialogState, Priority, Ticket, Unit, UnitKind
from ro_agent.rules.geometry import square_distance

# No window after we spoke to somebody; no next page. Some scripts let one wait for half a minute between pages.
OPEN_MS, PAGE_MS = 10_000, 35_000
MAX_TURNS = 150
# Whoever speaks up while we are farther than this from the people of the step is none of them.
NEAR_CELLS = 15
# So far from the place in the file an NPC may stand.
BESIDE_CELLS = 2
MAX_REFUSALS = 3


def is_open(s: Situation) -> bool:
    return s.frame.dialog is not None and s.frame.dialog.open


# To be typed: what we are called.
OWN_NAME = "<name>"


def begin(s: Situation, q: QuestMemory, npc: Unit, step: QuestStep, label: str) -> Outcome:
    """Speak to ``npc``; ``go_on`` takes over when the window is open."""
    # A scene without a window may have led to the next step, of the same person, before its time was over.
    led_on = q.talk is not None and not q.talk.opened and q.talk.about.silent_ms and q.talk.about != step
    if q.talk is None or q.talk.npc != npc.key or led_on:
        q.talk = QuestTalk(npc.key, s.now, s.now, step, label, ours=True)
        # Others were refused, not this one. Seen live: no rock answers whoever digs at it, and after the third the ring
        # of the wise king was given up for the day.
        for kind in TALKING:
            s.memory.town.failures.pop(kind, None)
    if s.waiting(*TALKING) is not None:
        return Hold(f"{label}：等 NPC 回應")
    if s.memory.town.failed(*TALKING) >= MAX_REFUSALS:
        q.talk = None
        return Halt("dialog_stuck", f"{label}：對話連續被拒絕（{_why_refused(s)}）")
    if _asked(s, q.talk) and s.now - q.talk.last_ms < OPEN_MS:
        return Hold(f"{label}：等 NPC 回應")
    if s.now - q.talk.since_ms >= OPEN_MS:
        q.talk = None
        if _is_mute(s, npc, step):
            return Hold(f"{label}：這個人沒有回應，換另一個")
        return Halt("dialog_stuck", f"{label}：NPC 沒有回應")
    return s.intent(ActionKind.DIALOG_TALK, {"target": npc.key}, Priority.SUPPORT, label, "開始對話", None)


def _is_mute(s: Situation, npc: Unit, step: QuestStep) -> bool:
    """Somebody else stands on his cell, or has yet to be called out, and has not been tried. Seen live: Skia Nerius in
    the palace, once as herself and once in the shape of her sister, and only one of the two is there for us."""
    mute = s.memory.town.mute
    here = [u for u in s.frame.units if u.kind is UnitKind.NPC and u.cell == npc.cell and u.class_id not in UNSEEN]
    others = {unit.key for unit in here} - {npc.key}
    if npc.key in mute or (others <= mute and step.comes_out is None):
        mute.clear()
        return False
    mute.add(npc.key)
    return True


def listen(s: Situation, q: QuestMemory, step: QuestStep, label: str) -> Outcome:
    """Something without words (``QuestStep.silent_ms``). None: nothing has been touched, or it is over, and that was
    a try. It may be gone from the map by then."""
    talk = q.talk
    if talk is None or talk.opened or not _asked(s, talk):
        return None
    if s.now - talk.since_ms < step.silent_ms:
        return Hold(f"{label}：等進度條跑完")
    q.talk, q.tries, q.said = None, q.tries + 1, "沒有說話"
    return None


def _is_stranger(s: Situation, step: QuestStep, dialog: DialogState) -> bool:
    """A window that opened by itself, and not of anybody of this step: we are nowhere near them, or whoever speaks can
    be seen to stand somewhere else. Seen live in the manor of Einbroch: the lord of the house scolds everybody who
    comes in, and with that the maid ten cells further on counted as asked."""
    me = s.me.cell
    if step.do != "talk" or step.touch or me is None:
        return False
    speaker = next((unit.cell for unit in s.frame.units if unit.key == dialog.npc and unit.cell is not None), None)
    where, near = (me, NEAR_CELLS) if speaker is None or step.roams is not None else (speaker, BESIDE_CELLS)
    return all(place != s.me.map or square_distance(where, (x, y)) > near for place, x, y in step.npcs)


def _asked(s: Situation, talk: QuestTalk) -> bool:
    """Our greeting has been taken; remembered as page -1, for its ticket is told of only once."""
    for ticket in (*s.context.open_tickets, *s.frame.tickets):
        ours = ticket.kind is ActionKind.DIALOG_TALK and ticket.created_ms >= talk.since_ms
        if ours and ticket.state not in REFUSED:
            talk.answered, talk.last_ms = -1, max(talk.last_ms, ticket.updated_ms)
    return talk.answered == -1


def _why_refused(s: Situation) -> str:
    failures = s.memory.town.failures
    return next((failures[kind][1] for kind in TALKING if kind in failures), "沒有說明")


def go_on(s: Situation, q: QuestMemory, step: QuestStep, label: str) -> Outcome:
    """A window is open: the next page, or the answer to what is asked."""
    dialog = s.frame.dialog
    assert dialog is not None
    talk = q.talk = q.talk or QuestTalk(dialog.npc, s.now, s.now, step, label, stranger=_is_stranger(s, step, dialog))
    talk.opened, talk.closed_ms, talk.called = True, None, False
    if dialog.step != talk.step:
        talk.step, talk.last_ms = dialog.step, s.now
    if dialog.text and dialog.text != talk.text:
        talk.text = dialog.text
        talk.heard += f"{plain(dialog.text)}\n{plain(dialog.server_text)}\n"
        q.heard = q.heard if talk.stranger else talk.heard
    talk.told = _told(talk.about.told, dialog) or talk.told
    _count(talk, (*s.context.open_tickets, *s.frame.tickets), dialog.step, s.now)
    if s.waiting(*TALKING) is not None:
        return Hold(f"{label}：等待對話回應")
    if s.memory.town.failed(*TALKING) >= MAX_REFUSALS:
        return Halt("dialog_stuck", f"{label}：對話連續被拒絕（{_why_refused(s)}）")
    if talk.answered == dialog.step or dialog.kind in (None, "waiting"):
        if talk.about.silent_ms and s.now - talk.last_ms >= talk.about.silent_ms:
            # Whoever is struck loses the bar, and the server leaves the window open for ever. Flying closes it. Seen
            # live: 35 s before a heap of soil, and then all the way from the town again.
            if (out := escape.wing_on(s, f"{label}：進度條被打斷，換下一個", 0)) is not None:
                return out
        if s.now - talk.last_ms < (talk.about.page_ms or PAGE_MS):
            return Hold(f"{label}：等下一頁")
        return Halt("dialog_stuck", f"{label}：對話停住沒有下一頁")
    if talk.turns >= (most := talk.about.pages or MAX_TURNS):
        return Halt("unknown_dialog", f"{label}：對話超過 {most} 頁還沒結束，交給玩家")
    return _answer(s, dialog, talk)


def _count(talk: QuestTalk, tickets: Sequence[Ticket], shown: int | None, now: int) -> None:
    """What we have answered, each page once. A quick server shows the next page before we have seen the ticket of the
    last one, so the page of the ticket is often no longer the one that is open."""
    for ticket in tickets:
        page = ticket.args.get("step")
        if ticket.kind not in TALKING or ticket.state in REFUSED or not isinstance(page, int):
            continue
        if ticket.created_ms < talk.since_ms or ticket.operation_id in talk.counted:
            continue
        talk.counted.add(ticket.operation_id)
        talk.turns, talk.last_ms = talk.turns + 1, now
        if page == shown:
            talk.answered = page
        if ticket.kind is ActionKind.DIALOG_CHOOSE:
            text = plain(str(ticket.args.get("text") or ""))
            talk.picked[text] = talk.picked.get(text, 0) + 1
        talk.typed += ticket.kind in (ActionKind.DIALOG_NUMBER, ActionKind.DIALOG_TEXT)


def _answer(s: Situation, dialog: DialogState, talk: QuestTalk) -> Outcome:
    out = _reply(s, dialog, talk)
    if isinstance(out, Halt) and not talk.ours and not talk.about.touch:
        # Seen live: a beggar called out ten cells before the friend whom we were going to. His window was closed, and
        # the talk with the friend counted as over.
        talk.stranger = True
    return out


def _reply(s: Situation, dialog: DialogState, talk: QuestTalk) -> Outcome:
    label, args = talk.label, {"step": dialog.step}
    match dialog.kind:
        case "next":
            return s.intent(ActionKind.DIALOG_NEXT, args, Priority.SUPPORT, label, "對話下一頁", None)
        case "close":
            return s.intent(ActionKind.DIALOG_CLOSE, args, Priority.SUPPORT, label, "結束對話", None)
        case "menu":
            learnt = {0, *(skill.skill_id for skill in s.frame.skills or () if skill.level)}
            index = None
            for answers in (talk.about.answers, *_of_before(s, talk.about)):
                fitting = [answer for answer in answers if answer.skill in learnt and _is_ours(s, answer)]
                index = pick(fitting, dialog, talk.picked)
                if index is not None:
                    break
            if index is None:
                shown = "／".join(plain(option) for option in dialog.options[:6])
                return Halt("unknown_dialog", f"{label}：不知道怎麼回答（{shown}），交給玩家")
            text = dialog.options[index]
            choice = args | {"option": index, "text": text}
            return s.intent(ActionKind.DIALOG_CHOOSE, choice, Priority.SUPPORT, label, f"選「{plain(text)}」", None)
        case "number" | "text" if (given := type_in(talk.about.inputs, dialog, talk.heard, talk.typed)) is not None:
            if isinstance(given, int):
                args = args | {"value": given}
                return s.intent(ActionKind.DIALOG_NUMBER, args, Priority.SUPPORT, label, f"輸入 {given}", None)
            written = args | {"text": s.me.name if given == OWN_NAME else given}
            return s.intent(ActionKind.DIALOG_TEXT, written, Priority.SUPPORT, label, "輸入文字", None)
    asked = last_words(dialog.text)
    return Halt("unknown_dialog", f"{label}：NPC 要求輸入（{asked}），交給玩家")


def _is_ours(s: Situation, answer: Answer) -> bool:
    if answer.jobs and s.me.job_id not in answer.jobs:
        return False
    if answer.has and not any(item.item_id == answer.has for item in s.frame.bag):
        return False
    return not answer.plain or any(item.item_id == answer.plain and not item.has_cards for item in s.frame.bag)


def _of_before(s: Situation, step: QuestStep) -> list[Sequence[Answer]]:
    """What the same people were told in the steps before this one. Seen live: the connection broke in the interview of
    the hunters, their log said that it had begun, and they asked from the first question on again."""
    quest = s.quest
    if quest is None or step not in quest.steps:
        return []
    before = quest.steps[: quest.steps.index(step)]
    return [known.answers for known in reversed(before) if set(known.npcs) & set(step.npcs)]


def pick(answers: Sequence[Answer], dialog: DialogState, picked: Mapping[str, int] | None = None) -> int | None:
    """The option that is the answer to what was asked last. The window keeps the pages before, and with them their
    questions; an answer without a question of its own holds when no other does."""
    options = [plain(option) for option in dialog.options]
    server = [plain(option) for option in dialog.server_options]
    text, original = plain(dialog.text), plain(dialog.server_text)
    best: tuple[float, int] | None = None
    for answer in answers:
        if answer.times and sum((picked or {}).get(text, 0) for text in {answer.zh, answer.en}) >= answer.times:
            continue
        index = _find(options, (answer.zh, answer.en), answer.nth)
        index = _find(server, (answer.en,), answer.nth) if index is None else index
        if index is None:
            continue
        where = max(_how_late(text, answer.ask), _how_late(text, answer.ask_en), _how_late(original, answer.ask_en))
        if (answer.ask or answer.ask_en) and where < 0:
            continue
        if best is None or where > best[0]:
            best = where, index
    if best is not None:
        return best[1]
    # No choice at all: often our own name.
    return 0 if len(options) == 1 else None


def type_in(inputs: Sequence[Input], dialog: DialogState, heard: str = "", typed: int = 0) -> int | str | None:
    """What to write, by what was asked last, as with the menus; else by what was said earlier in this talk (``heard``):
    a riddle may show its number on one page and ask for the answer some pages later. ``typed``: so many before it."""
    if dialog.kind == "number" and any(entry.value == cipher.GUESS for entry in inputs):
        return cipher.next_guess(heard)
    inputs = [entry for entry in inputs if entry.nth in (0, typed + 1)]
    now = _written(inputs, dialog.kind, dialog.text, dialog.server_text)
    return _written(inputs, dialog.kind, heard, "") if now is None else now


def _written(inputs: Sequence[Input], kind: str | None, shown: str, server: str) -> int | str | None:
    best: tuple[float, int | str] | None = None
    for entry in inputs:
        if isinstance(entry.value, int) is not (kind == "number"):
            continue
        # With a colour in it, the question is only where that colour is: a song shows all of its lines at once.
        read = str if plain(entry.ask_en) != entry.ask_en.strip() else plain
        text, original = read(shown), read(server)
        where = max(_how_late(text, entry.ask), _how_late(text, entry.ask_en), _how_late(original, entry.ask_en))
        if (entry.ask or entry.ask_en) and where < 0:
            continue
        value = _number_after(text, entry.ask) or _number_after(text, entry.ask_en) if entry.shown else entry.value
        if value is not None and (best is None or where > best[0]):
            best = where, value
    return None if best is None else best[1]


def _number_after(text: str, words: str) -> int | None:
    """He names it himself, and wants to see it again."""
    found = re.match(r"\D*(\d+)", text[text.rfind(words) + len(words) :]) if words and words in text else None
    return int(found[1]) if found else None


def _told(words: Sequence[Told], dialog: DialogState) -> int:
    text, original = plain(dialog.text), plain(dialog.server_text)
    late = [(max(_how_late(text, w.zh), _how_late(text, w.en), _how_late(original, w.en)), w.order) for w in words]
    where, order = max(late, default=(-1.0, 0))
    return order if where >= 0 else 0


def _find(options: Sequence[str], wanted: Sequence[str], nth: int = 0) -> int | None:
    found = [index for index, option in enumerate(options) if option in wanted]
    if len(found) > 1 and nth:
        return found[nth - 1] if nth <= len(found) else None
    return found[0] if len(found) == 1 else None


def _how_late(text: str, part: str) -> float:
    """0 to 1, the later the more; below 0: it is not there."""
    at = text.rfind(part) if part else -1
    return -1.0 if at < 0 else at / len(text)


def _next_in_order(q: QuestMemory, talk: QuestTalk) -> None:
    step = talk.about
    if step.told and not talk.told:
        # Whoever is asked where we are has not said it.
        return
    # Of a trial whose acts say themselves which talk leads on, a window that opens by itself does not.
    names = step.do == "trial" and not talk.ours and any("then" in act for act in step.trial.get("acts", ()))
    order = talk.told or (0 if names else step.then)
    if not order:
        return
    if talk.told and q.order and talk.told < max(q.order, step.then):
        q.sent_back += 1
    q.order = order
    q.tallied.clear()


def carried_off(q: QuestMemory) -> None:
    """Another map in the middle of a talk, or before its window was seen to close: that was the end of it."""
    if q.talk is not None and q.talk.opened:
        _next_in_order(q, q.talk)


def is_closing(s: Situation, q: QuestMemory) -> bool:
    return q.talk is not None and q.talk.opened and not is_open(s) and s.waiting(*TALKING) is not None


def resumes(s: Situation, q: QuestMemory) -> Outcome:
    """He closes his window for a scene and then goes on by himself (``QuestStep.resumes_ms``). Seen live: for five
    seconds after a window was closed the client takes the next one of the same NPC for the rest of it and sends that
    away as well, with the choice in it. To speak to him ends that, and the server does not listen while he goes on."""
    talk = q.talk
    if talk is None or not talk.opened or is_open(s) or not talk.about.resumes_ms or talk.npc is None:
        return None
    talk.closed_ms = s.now if talk.closed_ms is None else talk.closed_ms
    if s.now - talk.closed_ms >= talk.about.resumes_ms:
        return None
    if talk.called or s.waiting(*TALKING) is not None:
        return Hold(f"{talk.label}：等他接著說")
    click = s.intent(ActionKind.DIALOG_TALK, {"target": talk.npc}, Priority.SUPPORT, talk.label, "等他接著說", None)
    return s.once_sent(click, lambda _: _is_called(talk))


def _is_called(talk: QuestTalk) -> None:
    talk.called = True


def ended(s: Situation, q: QuestMemory) -> bool:
    """The window has closed since the last frame."""
    if q.talk is None or not q.talk.opened or is_open(s) or s.waiting(*TALKING) is not None:
        return False
    if q.talk.stranger:
        # Seen live: the landlord by the door of an inn was taken for one of the people whom an alchemist has to see one
        # after the other, so the right one was passed over.
        q.talk = None
        return False
    q.said = last_words(q.talk.text)
    _next_in_order(q, q.talk)
    q.talk, q.told_ms = None, s.now
    return True
