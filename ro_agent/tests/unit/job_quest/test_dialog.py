"""What the talks of a job quest remember of our own answers."""

from __future__ import annotations

from ro_agent.behavior.job_quest import dialog
from ro_agent.behavior.job_quest.state import QuestTalk
from ro_agent.config.job_quests import Answer, QuestStep, When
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
