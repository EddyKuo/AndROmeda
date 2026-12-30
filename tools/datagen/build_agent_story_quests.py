#!/usr/bin/env python3
"""Builds ro_agent/presets/story_quests.json: the stories of the episodes, piece by piece, which open maps and dailies.

  python tools/datagen/build_agent_story_quests.py --rathena upstream/rathena --tables dist/data/tables [--check]
  The same with ``--only ep14_3_01_rift`` checks one draft and writes nothing.

Source: ro_agent/story_quests/*.yaml (README.md there). A file is a piece of a chapter, of the same shape as a course of
the Eden Group, so what that generator checks and makes is used here (build_agent_eden_quests.py, Course). On top of it:

* the name of the file says where the piece stands: <chapter>_<two digits>_<word>. The chapters are done by the level of
  their first piece, and the pieces of one by their number.
* ``after`` is the name of another piece, and nobody waits for himself.
* A client is not told of quests that are over. So what only a later piece brings into the log shows that all before it
  are done: this is worked out here, and so is what the piece before leaves in the log for this one to begin with.
"""

from __future__ import annotations

import json
import re
import sys
from functools import cached_property
from pathlib import Path
from typing import Any

import yaml
from build_agent_eden_quests import Course, names_in
from build_agent_jobs import COLOR, Sources, generate
from build_agent_routes import PRESETS
from quest_files import strange

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ro_agent" / "story_quests"
OUT = PRESETS / "story_quests.json"
FILE = re.compile(r"(?P<chapter>[a-z][a-z0-9_]*)_(?P<number>\d\d)_[a-z0-9_]+")
# As in ro_agent/config/job_quests.py, which needs more than the Python that runs this has.
STORY, CHAPTER, DAILY, FINISHED = "story", "chapter", "daily", 99
# They divide the name of the settings that the hunt of a quest is done with (ro_agent/config/plan_name.py).
MARKS = "：＋＠"


class Book:
    """All the files as they are written, also those that are not looked at now."""

    def __init__(self, folder: Path) -> None:
        files = sorted(folder.glob("*.yaml"))
        self.files = {file.stem: yaml.safe_load(file.read_text(encoding="utf-8")) for file in files}
        self.by_name = {data["name"]: data for data in self.files.values()}

    @cached_property
    def chapters(self) -> dict[str, int]:
        """The word at the beginning of the names, and from which level on that chapter begins."""
        found: dict[str, int] = {}
        for stem, data in self.files.items():
            if match := FILE.fullmatch(stem):
                found.setdefault(match["chapter"], data["levels"][0])
        return found

    def before(self, name: str) -> set[str]:
        """All that has to be done first."""
        found: set[str] = set()
        todo = [name]
        while todo:
            new = {*names_in(self.by_name.get(todo.pop(), {}).get("after"))} - found
            found |= new
            todo += new
        return found

    def quests(self, *names: str) -> set[int]:
        return {quest for name in names if name in self.by_name for quest in self.by_name[name]["quest_ids"]}

    def shown_later(self, name: str) -> set[int]:
        """Quests that nobody has in the log who has not finished this piece."""
        # Handed out long before the end. Seen live: the first of eight prisoners gave an errand of his own.
        return self.of_later(name) - {*self.by_name[name].get("gives", ())}

    def of_later(self, name: str) -> set[int]:
        return {
            quest
            for other in self.by_name
            if name in self.before(other)
            # What the pieces between them have as well belongs to those.
            for quest in self.quests(other) - self.quests(name, *self.before(name))
        }

    def wrong(self) -> list[str]:
        rows, titles = [], {}
        for stem, data in self.files.items():
            match = FILE.fullmatch(stem)
            if match is None:
                rows.append(f"{stem}.yaml: the name has to be <chapter>_<two digits>_<word>")
            elif titles.setdefault(match["chapter"], data.get("chapter")) != data.get("chapter"):
                rows.append(f"{stem}.yaml: the other files of {match['chapter']} are of {titles[match['chapter']]!r}")
            for after in names_in(data.get("after")):
                if after not in self.by_name:
                    rows.append(f"{stem}.yaml: there is no piece {after!r}")
            if strangers := {*data.get("gives", ())} - self.of_later(data["name"]):
                rows.append(f"{stem}.yaml: gives {sorted(strangers)}, and no later piece has that")
            if data["name"] in self.before(data["name"]):
                rows.append(f"{stem}.yaml: waits for itself")
        if len(self.by_name) < len(self.files):
            rows.append("two pieces have the same name")
        if len({*titles.values()}) < len(titles):
            rows.append("two chapters have the same title")
        return rows


def kept_for_ever(steps: list[dict[str, Any]], brought: dict[int, int] | None = None) -> list[int]:
    """Steps that gather and come first again with all of it in the bag: nobody is told to take it. Seen live: the
    character stood in the town with ten of each and waited. ``brought``: what is in the bag before the first word."""
    found = []
    for number, step in enumerate(steps):
        if step["do"] != "gather" or step.get("then"):
            continue
        bag = {str(item): count for item, count in (brought or {}).items()}
        bag |= {str(row["item"]): row["count"] for row in step["items"] if not row.get("quest")}
        bag |= step["when"].get("has", {})

        def fits(when: dict[str, Any], quest: int | None, bag: dict[str, int] = bag) -> bool:
            if (quest not in when["quests"]) if when.get("quests") else (when.get("no_quest") and quest is not None):
                return False
            if any(bag.get(item, 0) < count for item, count in when.get("has", {}).items()):
                return False
            return not any(bag.get(item, 0) >= count for item, count in when.get("lacks", {}).items())

        for quest in step["when"].get("quests") or [None]:
            if next((n for n, other in enumerate(steps) if fits(other["when"], quest)), number) == number:
                found.append(number)
                break
    return found


class Piece(Course):
    family = STORY
    kinds = (CHAPTER, DAILY)

    def __init__(self, sources: Sources, data: dict[str, Any], book: Book) -> None:
        super().__init__(sources, data, CHAPTER)
        self.book = book

    def build_piece(self) -> dict[str, Any]:
        d = self.data
        row = self.build_course()
        opens = d.get("opens") or []
        for name in ("chapter", "name"):
            if not d.get(name) or any(mark in str(d[name]) for mark in MARKS):
                self.bad(f"{name}: there has to be one, and none of {MARKS} in it")
        if str(d["name"])[-1:].isdigit():
            # The hunt of quest 7579 is called after both: <name>7579.
            self.bad("name: a digit at the end")
        ends = {*row["chain"].get("logged", ())}
        if early := ends & {quest for step in row["steps"] for quest in step["when"].get("quests", ())}:
            self.bad(f"done: {sorted(early)} shows that it is over, and a step waits for it")
        for number in kept_for_ever(row["steps"], d.get("needs")):
            self.bad(f"step {number + 1}: no step takes what it gathers")
        if (self.kind == DAILY) != bool(d.get("again")):
            self.bad("``kind: daily`` and ``again``, the quest that is in the log until it can be had once more, go together")
        if self.kind == DAILY and (row["chain"].get("logged") or row["chain"].get("proof")):
            self.bad("``done`` ends an errand of every day for good: leave it out")
        if self.kind == DAILY and d.get("again") in d["quest_ids"]:
            self.bad("``again`` is not in ``quest_ids``: it would be under way as long as it rests")
        # What is done every day is never over.
        later = self.book.shown_later(d["name"]) - ends if self.kind == CHAPTER else set()
        more = {
            "logged": [*row["chain"].get("logged", ()), *sorted(later)],
            "left": sorted(self.book.quests(d["name"]) & self.book.quests(*self.book.before(d["name"]))),
            "chapter": d.get("chapter", ""),
            "opens": [opens] if isinstance(opens, str) else opens,
        }
        row["chain"] |= {key: value for key, value in more.items() if value}
        self.only_afterwards()
        self.orders_go_on(row["steps"])
        row["keep"] = sorted({*row["keep"], *self.given(row["steps"])})
        return row

    def only_afterwards(self) -> None:
        """What he says when it is over must not be heard on the way there. Seen live: the botanist begins with the same
        sentence, and the piece was over after its first talk."""
        script, lines = self.data["script"], self.script.splitlines()
        own = (script if isinstance(script, str) else script[0]).rsplit("/", 1)[-1]
        talks = [re.fullmatch(rf"{re.escape(own)}:(\d+)-(\d+)", str(step.get("source", ""))) for step in self.data["steps"]]
        heard = "\n".join(line for talk in talks if talk for line in lines[int(talk[1]) - 1 : int(talk[2])])
        for entry in self.data.get("finished") or ():
            # Once: in the lines of a step that name all that this NPC says.
            en = str(entry["en"]).strip()
            if self.spoken.count(en) > 1 and en in COLOR.sub("", heard).replace('\\"', '"'):
                self.bad(f"finished: {en!r} is said in one of the steps too")

    def orders_go_on(self, steps: list[dict[str, Any]]) -> None:
        """How far a piece has come is kept from quest to quest and over a new start (``progress.keep_receipt``). Seen live:
        the second quest with an order of its own began with ``order: 0`` once more, and no step fitted."""
        place = {quest: at for at, quest in enumerate(self.data["quest_ids"])}

        def where(step: dict[str, Any]) -> list[int]:
            return [place.get(quest, -1) for quest in step["when"].get("quests", ())] or [-1]

        given = [(max(where(step)), step["then"]) for step in steps if 0 < step.get("then", 0) < FINISHED]
        for step in steps:
            orders = step["when"].get("orders", ())
            last = max((row for row in given if row[0] < min(where(step))), default=None)
            if 0 not in orders or last is None:
                continue
            same = [other["when"].get("orders") for other in steps if set(where(other)) & set(where(step))]
            if not any(fits is None or last[1] in fits for fits in same):
                self.bad(f"{step['when']}: order {last[1]} is still kept from the quest before, write [0, {last[1]}]")

    @staticmethod
    def given(steps: list[dict[str, Any]]) -> set[int]:
        """What a step asks for and none can fetch: a talk before it has given that. Put away at the next stop in a town, it
        would be missing when its step comes. Seen live: eight samples of energy in the storage, and nobody has more."""
        asked = {int(item) for step in steps for key in ("has", "has_any") for item in step["when"].get(key, ())}
        return asked - {item["item"] for step in steps for item in step.get("items", ()) if not item.get("quest")}

    def tells(self, steps: list[dict[str, Any]]) -> bool:
        """The last talk itself (``next: {order: 99}``), for that is written down; or a piece that comes after it."""
        told = {row[2] for step in steps for row in step.get("told", ())} | {step.get("then", 0) for step in steps}
        return FINISHED in told or bool(self.book.shown_later(self.data["name"]))


def build(rathena: Path, tables: Path, only: set[str]) -> tuple[str, list[str], list[str]]:
    sources, book, rows, left_out = Sources(rathena, tables), Book(SOURCE), [], []
    wrong = [] if only else book.wrong()
    if missing := only - book.files.keys():
        return "", [f"there is no file {', '.join(sorted(missing))}"], []

    def place(stem: str) -> tuple[bool, int, str]:
        """The stories first, and then what is there every day."""
        match = FILE.fullmatch(stem)
        return book.files[stem].get("kind") == DAILY, (book.chapters[match["chapter"]] if match else 0), stem

    for stem in sorted(only or book.files, key=place):
        data = book.files[stem]
        wrong += [f"{stem}.yaml: {text}" for text in strange(STORY, data)]
        piece = Piece(sources, data, book)
        rows.append(piece.build_piece())
        wrong += [f"{stem}.yaml: {text}" for text in piece.wrong]
        left_out += [f"{stem}.yaml: {text}" for text in piece.left_out]
    if only:
        wrong += [text for text in book.wrong() if text.split(".yaml")[0] in only]
    lines = ",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in rows)
    return '{"quests":[\n' + lines + "\n]}\n", wrong, left_out


if __name__ == "__main__":
    sys.exit(generate(__doc__, OUT, build, "quests", alone=True))
