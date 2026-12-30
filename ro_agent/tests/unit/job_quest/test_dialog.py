"""What the talks of a job quest remember of our own answers."""

from __future__ import annotations

from types import SimpleNamespace
from typing import Any, cast

import pytest

from ro_agent.behavior.job_quest import dialog
from ro_agent.behavior.job_quest.state import QuestMemory, QuestTalk
from ro_agent.behavior.situation import Halt, Hold
from ro_agent.config.job_quests import Answer, Input, QuestStep, When
from ro_agent.engine.types import ActionKind, DialogState, Ticket, TicketState


def test_an_answer_counts_though_the_next_page_was_quicker() -> None:
    """Live, the leader of the ninja was asked about the same trial for ever: page 5 had come before the ticket of 4."""
    talk = QuestTalk(None, 0, 0, QuestStep(when=When(), do="talk"), "")
    chosen = Ticket("one", "", ActionKind.DIALOG_CHOOSE, TicketState.CONFIRMED, {"step": 4, "text": "Knowledge"}, 10)
    for _ in range(3):
        dialog._count(talk, (chosen,), shown=5, now=20)
    assert (talk.turns, talk.picked, talk.answered) == (1, {"Knowledge": 1}, None)
    asked = DialogState(open=True, step=9, kind="menu", options=("Knowledge", "Survival"))
    answers = [Answer(name, name, times=1) for name in ("Knowledge", "Survival")]
    assert dialog.pick(answers, asked, talk.picked) == 1


@pytest.mark.parametrize(
    ("page_ms", "after_ms", "waits"), [(0, 30_000, True), (0, 60_000, False), (90_000, 60_000, True)]
)
def test_somebody_who_speaks_slowly_is_waited_for(page_ms: int, after_ms: int, waits: bool) -> None:
    """The record player in Verus keeps its window open and says what is on the record over its head for 64 seconds."""
    step = QuestStep(when=When(), do="talk", page_ms=page_ms)
    talk = QuestTalk("player", 0, 0, step, "", step=3, answered=3, opened=True)
    shown = DialogState(open=True, step=3, kind="waiting", npc="player")
    s = SimpleNamespace(
        frame=SimpleNamespace(dialog=shown, tickets=()),
        context=SimpleNamespace(open_tickets=()),
        memory=SimpleNamespace(town=SimpleNamespace(failed=lambda *_kinds: 0)),
        waiting=lambda *_kinds: None,
        now=after_ms,
    )
    out = dialog.go_on(cast(Any, s), QuestMemory(talk=talk), step, "")
    assert isinstance(out, Hold if waits else Halt)


@pytest.mark.parametrize(
    ("silent_ms", "after_ms", "flies"), [(9_000, 6_000, False), (9_000, 9_500, True), (0, 9_500, False)]
)
def test_a_bar_that_was_cut_is_left_by_wing(
    monkeypatch: pytest.MonkeyPatch, silent_ms: int, after_ms: int, flies: bool
) -> None:
    """Seen live: a blow ends the bar over a heap of soil, but the server never closes its window, and no way leads on
    from an open window. After 35 seconds the errand was given up, and the way began again in the town."""
    monkeypatch.setattr(dialog.escape, "wing_on", lambda s, why, keep: ("wing", why, keep))
    step = QuestStep(when=When(), do="talk", silent_ms=silent_ms)
    talk = QuestTalk("heap", 0, 0, step, "樹枝", step=2, answered=2, opened=True)
    shown = DialogState(open=True, step=2, kind="waiting", npc="heap")
    s = SimpleNamespace(
        frame=SimpleNamespace(dialog=shown, tickets=()),
        context=SimpleNamespace(open_tickets=()),
        memory=SimpleNamespace(town=SimpleNamespace(failed=lambda *_kinds: 0)),
        waiting=lambda *_kinds: None,
        now=after_ms,
    )
    out = dialog.go_on(cast(Any, s), QuestMemory(talk=talk), step, "樹枝")
    assert out == ("wing", "樹枝：進度條被打斷，換下一個", 0) if flies else isinstance(out, Hold)


@pytest.mark.parametrize(
    ("ours", "touch", "order"), [(False, False, 1), (True, False, 2), (False, True, 2)], ids=["beggar", "asked", "trap"]
)
def test_a_beggar_on_the_way_is_not_the_friend_whom_we_are_going_to(ours: bool, touch: bool, order: int) -> None:
    """Seen live in the slum of Lighthalzen: he calls out ten cells before Maku, his window was closed, and the talk
    with Maku counted as over: the message that he was to hear line by line was never told."""
    step = QuestStep(when=When(), do="talk", npcs=(("lighthalzen", 337, 232),), touch=touch, then=2)
    q = QuestMemory(talk=QuestTalk("beggar", 0, 0, step, "", ours=ours), order=1)
    frame = SimpleNamespace(tickets=(), skills=(), bag=(), units=())
    frame.dialog = DialogState(open=True, step=3, kind="menu", npc="beggar", options=("Give him money", "Ignore him"))
    s: Any = SimpleNamespace(
        frame=frame,
        me=SimpleNamespace(map="lighthalzen", cell=(327, 232), job_id=0),
        context=SimpleNamespace(open_tickets=()),
        memory=SimpleNamespace(town=SimpleNamespace(failed=lambda *_kinds: 0)),
        waiting=lambda *_kinds: None,
        quest=None,
        now=10,
    )
    assert isinstance(dialog.go_on(s, q, step, ""), Halt)
    frame.dialog = None
    assert dialog.ended(s, q) is (order == 2)
    assert (q.order, q.talk) == (order, None)


@pytest.mark.parametrize(
    ("lord", "roams", "stranger"), [(True, None, True), (False, None, False), (True, (10, 10), False)]
)
def test_whoever_speaks_from_elsewhere_is_not_the_maid(
    lord: bool, roams: tuple[int, int] | None, stranger: bool
) -> None:
    """Seen live in the manor of Einbroch: its lord scolds everybody who comes in, eleven cells from the maid. His words
    counted as hers, and Sinokas went on asking for them."""
    step = QuestStep(when=When(), do="talk", npcs=(("ein_in01", 32, 133),), roams=roams, then=1)
    speaker = SimpleNamespace(key="speaker", cell=(21, 147) if lord else (32, 133))
    s: Any = SimpleNamespace(
        frame=SimpleNamespace(units=(speaker,)), me=SimpleNamespace(map="ein_in01", cell=(25, 141), job_id=0)
    )
    assert dialog._is_stranger(s, step, DialogState(open=True, npc="speaker")) is stranger


def test_a_lock_is_given_its_numbers_one_after_the_other() -> None:
    """The lock in the barrel under Lighthalzen asks nine times for a digit, and says nothing in between."""
    code = [4, 3, 2, 9, 1, 6, 8, 2, 7]
    step = QuestStep(when=When(), do="talk", inputs=tuple(Input(digit, nth=n) for n, digit in enumerate(code, 1)))
    talk, typed = QuestTalk("barrel", 0, 0, step, ""), []
    for page in range(2, 11):
        asked = DialogState(open=True, step=page, kind="number", text="你決定用鍵盤輸入數字。")
        value = dialog.type_in(step.inputs, asked, talk.heard, talk.typed)
        typed.append(value)
        args = {"step": page, "value": value}
        ticket = Ticket(f"{page}", "", ActionKind.DIALOG_NUMBER, TicketState.CONFIRMED, args, page)
        # The same ticket is told of more than once.
        dialog._count(talk, (ticket, ticket), shown=page + 1, now=page)
    assert typed == code
    assert dialog.type_in(step.inputs, asked, talk.heard, talk.typed) is None


@pytest.mark.parametrize(("own", "ours", "order"), [(True, False, 19), (True, True, 20), (False, False, 20)])
def test_the_last_words_of_a_thug_are_not_the_talk_after_the_fight(own: bool, ours: bool, order: int) -> None:
    """Seen live aboard the airship: whoever strikes the last thug down gets a window with what he says. It counted as
    the talk with Lyozien after it, and she went to Izlude where nobody was waiting for her yet."""
    act: dict[str, Any] = {"speaks": [[96, 48]], **({"then": 20} if own else {})}
    trial = {"kind": "tour", "map": "airplane_01", "acts": [{"round": [[96, 52]], "kills": [1592]}, act]}
    step = QuestStep(when=When(), do="trial", kind="tour", trial=trial, then=20)
    q = QuestMemory(talk=QuestTalk("thug", 0, 0, step, "", ours=ours, opened=True, text="Next time..."), order=19)
    s: Any = SimpleNamespace(frame=SimpleNamespace(dialog=None), waiting=lambda *_kinds: None, now=10)
    assert dialog.ended(s, q)
    assert q.order == order
