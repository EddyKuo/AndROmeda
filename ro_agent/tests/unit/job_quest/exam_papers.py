"""What the guilds ask in their written tests, with all of the options: ``exam_papers.json``, in English after
rathena's npc/jobs, and as the client shows it. ``right`` are those that give points."""

from __future__ import annotations

import json
from collections.abc import Generator
from pathlib import Path
from typing import Any

from ro_agent.behavior.job_quest.dialog import pick
from ro_agent.config.job_quests import Answer
from ro_agent.engine.types import DialogState
from ro_agent.sources.mock_town import Page

PAPERS = json.loads(Path(__file__).with_name("exam_papers.json").read_text(encoding="utf-8"))
SETS = (1, 2, 3)


def questions(job: str, number: int) -> list[dict[str, Any]]:
    return [row for row in PAPERS if (row["job"], row["set"]) == (job, number)]


def wrong(answers: tuple[Answer, ...], job: str, number: int, *, translated: bool) -> list[str]:
    """The questions of one paper that would not be answered rightly. The window keeps what was said before. Either
    language has to do alone."""
    text = ""
    missed = []
    for row in questions(job, number):
        text += (row["zh"] if translated else row["en"]) + "\n"
        shown = tuple(row["zh_options"] if translated else row["options"])
        window = DialogState(open=True, kind="menu", text=text, options=shown)
        if pick(answers, window) not in row["right"]:
            missed.append(row["en"])
    return missed


def sit(job: str, number: int) -> Generator[Page, int | None, int]:
    """The test as a conversation in Chinese; how many answers were right."""
    text, right = "", 0
    for row in questions(job, number):
        text += row["zh"] + "\n"
        yield Page("next", text)
        right += (yield Page("menu", text, tuple(row["zh_options"]))) in row["right"]
    return right
