"""What is written down for the next start (behavior/keeping.py): one file for each character."""

from __future__ import annotations

import json
import os
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Any

import pytest
from engine_fakes import frame, me

from ro_agent.behavior.keeping import AGAIN_MS, PATIENCE_MS, Keeping, Kept
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.town.bank import Transfer
from ro_agent.telemetry.characters import FOLDER, NAMELESS_MS, CharacterFiles

HERE = "127.0.0.1:7900"


def files(folder: Path, server: str | None = HERE, wall: int = 1_000_000) -> CharacterFiles:
    return CharacterFiles(folder, lambda: server, lambda: wall)


class Start:
    """One run of the program."""

    def __init__(self, book: CharacterFiles | None) -> None:
        self.memory, self.keeping = Memory(), Keeping(book)

    def look(self, name: str = "甲", level: int = 99, now: int = 0, to_go: int = 1_000) -> bool:
        seen = frame(now // 100, now_ms=now, own=me(name=name, base_level=level, base_exp_next=to_go))
        self.keeping.recall(self.memory, seen)
        return self.keeping.write(self.memory, seen)


def once(real: Callable[..., Any], error: OSError) -> Callable[..., Any]:
    """As when a virus scanner has the file open for a moment."""
    left = [error]

    def call(*args: Any, **more: Any) -> Any:
        if left:
            raise left.pop()
        return real(*args, **more)

    return call


def test_everything_comes_back(tmp_path: Path) -> None:
    first = Start(files(tmp_path))
    assert first.look(now=500)
    memory = first.memory
    memory.town.bank.ours, memory.paid = 60_000, {"Novice_High": 2}
    memory.town.bank.begin(Transfer(-500, 7_000), 500)
    memory.chains.finished = {"沙漠"}
    memory.chains.rested.put_off("蜂膠", until_ms=500 + 60_000)
    assert first.look(now=500)
    # Twenty seconds later, by a clock that has begun anew.
    again = Start(files(tmp_path, wall=1_020_000))
    assert again.look(now=7)
    memory = again.memory
    assert memory.town.bank.ours == 60_000 and memory.town.bank.moving == Transfer(-500, 7_000)
    assert memory.paid == {"Novice_High": 2}
    assert memory.chains.finished == {"沙漠"} and memory.chains.rested.ends() == {"蜂膠": 7 + 40_000}


def test_a_course_that_was_too_hard_is_not_gone_to_after_a_new_start(tmp_path: Path) -> None:
    run = Start(files(tmp_path))
    run.look(level=12)
    run.memory.chains.rests.put_off("沙漠", level=15)
    run.look(level=12)
    for level, kept in ((14, {"沙漠": 15}), (15, {})):
        again = Start(files(tmp_path))
        again.look(level=level)
        assert again.memory.chains.rests.levels() == kept
    # What is found out now is newer.
    late = Start(files(tmp_path))
    late.memory.chains.rests.put_off("沙漠", level=17)
    late.look(level=14)
    assert late.memory.chains.rests.levels() == {"沙漠": 17}
    late.look("乙", level=14)
    assert not late.memory.chains.rests.levels()


def test_on_the_last_level_a_new_start_is_a_new_try(tmp_path: Path) -> None:
    """No level will come that would let us go there again."""
    run = Start(files(tmp_path))
    run.look(level=99)
    run.memory.chains.rests.put_off("沙漠", level=102)
    run.look(level=99)
    again = Start(files(tmp_path))
    again.look(level=99, to_go=0)
    assert not again.memory.chains.rests.levels()


def test_servers_and_characters_are_kept_apart(tmp_path: Path) -> None:
    here, there = files(tmp_path), files(tmp_path, "b:1")
    assert here.save("甲", {"banked": 500}) and here.save("乙", {"banked": 7})
    assert [(book.load(name) or {}).get("banked") for book, name in ((here, "甲"), (here, "乙"), (there, "甲"))] == [
        500,
        7,
        None,
    ]
    # These would be one name for a folder.
    assert here.save("a?", {"banked": 1}) and here.save("a*", {"banked": 2})
    assert (here.load("a?") or {})["banked"] == 1


def test_another_character_has_none_of_it(tmp_path: Path) -> None:
    run = Start(files(tmp_path))
    run.look()
    run.memory.town.bank.ours, run.memory.paid, run.memory.chains.finished = 500, {"Novice_High": 2}, {"沙漠"}
    run.look()
    run.look("乙")
    assert run.memory.town.bank.ours == 0 and not run.memory.paid and not run.memory.chains.finished
    run.look("甲")
    assert run.memory.town.bank.ours == 500


def test_whoever_is_born_anew_keeps_only_the_money(tmp_path: Path) -> None:
    run = Start(files(tmp_path))
    run.look()
    run.memory.town.bank.ours, run.memory.paid, run.memory.chains.finished = 500, {"Novice_High": 2}, {"沙漠"}
    run.look()
    for level in (1, 99):
        # Nor does it come back with the levels.
        again = Start(files(tmp_path))
        again.look(level=level)
        assert again.memory.town.bank.ours == 500 and not again.memory.paid and not again.memory.chains.finished


def test_a_file_that_is_busy_is_not_written_over(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    files(tmp_path).save("甲", {"banked": 500})
    run = Start(files(tmp_path))
    monkeypatch.setattr(Path, "read_text", once(Path.read_text, PermissionError()))
    assert not run.look()
    assert (files(tmp_path).load("甲") or {})["banked"] == 500
    assert run.look(now=AGAIN_MS)
    assert run.memory.town.bank.ours == 500


def test_what_could_not_be_written_is_written_later(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    run = Start(files(tmp_path))
    run.look()
    run.memory.town.bank.ours = 500
    monkeypatch.setattr(os, "replace", once(os.replace, PermissionError()))
    assert not run.look(now=100)
    assert not list(tmp_path.rglob("*.new"))
    assert run.look(now=100 + AGAIN_MS)
    assert (files(tmp_path).load("甲") or {})["banked"] == 500


def test_a_broken_file_is_put_aside(tmp_path: Path) -> None:
    book = files(tmp_path)
    path = book.path(HERE, "甲")
    for broken in ("{half", "[]", "\udcff"):
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(broken.encode("utf-8", "surrogateescape"))
        assert book.load("甲") == {}
        assert path.with_name(f"{path.name}.bad").read_bytes() == broken.encode("utf-8", "surrogateescape")
        assert not path.exists()


def test_numbers_that_make_no_sense_are_left_out() -> None:
    row = {
        "level": "x",
        "banked": -5,
        "moving": {"zeny": "all"},
        "paid": [1],
        "finished": [1, "a"],
        "rested": {"b": None},
    }
    assert Kept.read(row, 0) == Kept(finished=frozenset({"a"}))


def test_the_name_of_the_server_is_waited_for(tmp_path: Path) -> None:
    known: list[str] = []
    wall = [0]
    book = CharacterFiles(tmp_path, lambda: known[0] if known else None, lambda: wall[0])
    files(tmp_path).save("甲", {"banked": 500})
    run = Start(book)
    assert not run.look() and not book.save("甲", {"banked": 0})
    known.append(HERE)
    assert run.look(now=AGAIN_MS) and run.memory.town.bank.ours == 500
    # An old client never tells. Then that is a name as well, and the same one after each start.
    for _ in range(2):
        nameless = CharacterFiles(tmp_path, lambda: None, lambda: wall[0])
        assert nameless.load("甲") is None
        wall[0] += NAMELESS_MS
        before = nameless.load("甲")
        assert before is not None and nameless.save("甲", {"banked": 9})
    assert before["banked"] == 9 and (files(tmp_path).load("甲") or {})["banked"] == 500


def test_the_old_files_are_read_and_left_alone(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    old = {f"{HERE}/甲": 1_285_000, f"{HERE}/乙": 7}
    deeds = {f"{HERE}/甲": {"level": 90, "finished": ["沙漠"], "rested": {"蜂膠": 1_060_000}}}
    (tmp_path / "bank.json").write_text(json.dumps(old), encoding="utf-8")
    (tmp_path / "eden.json").write_text(json.dumps(deeds), encoding="utf-8")
    monkeypatch.setattr(Path, "read_text", once(Path.read_text, FileNotFoundError()))
    run = Start(files(tmp_path))
    assert run.look()
    assert run.memory.town.bank.ours == 1_285_000 and run.memory.chains.finished == {"沙漠"}
    assert run.memory.chains.rested.ends() == {"蜂膠": 60_000}
    run.memory.town.bank.ours = 0
    assert run.look()
    # From then on the new one counts.
    again = Start(files(tmp_path))
    again.look()
    assert again.memory.town.bank.ours == 0 and again.memory.chains.finished == {"沙漠"}
    assert json.loads((tmp_path / "bank.json").read_text(encoding="utf-8")) == old


def test_nothing_is_written_when_there_is_nothing_new(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    run = Start(files(tmp_path))
    for level in (1, 2, 3):
        assert run.look(level=level)
    assert not (tmp_path / FOLDER).exists()
    run.memory.town.bank.ours = 500
    run.look(level=3)
    monkeypatch.setattr(CharacterFiles, "save", lambda *_: pytest.fail("written again"))
    for now in range(0, 1_000, 100):
        assert run.look(level=3, now=now)


def test_many_windows_at_once_lose_nothing(tmp_path: Path) -> None:
    def play(name: str) -> None:
        run = Start(files(tmp_path))
        run.look(name)
        for zeny in range(1, 61):
            run.memory.town.bank.ours = zeny
            # Windows may refuse for a moment, so as in a run it is tried again.
            assert any(run.look(name, now=zeny * 100_000 + again * AGAIN_MS) for again in range(20))

    names = [f"角色{n}" for n in range(6)]
    files(tmp_path).save("第七個", {"banked": 1_285_000})
    with ThreadPoolExecutor(6) as windows:
        list(windows.map(play, names))
    assert [(files(tmp_path).load(name) or {}).get("banked") for name in names] == [60] * 6
    assert (files(tmp_path).load("第七個") or {})["banked"] == 1_285_000


def test_without_a_folder_nothing_is_kept_and_nothing_waits() -> None:
    assert Start(None).look()
    assert PATIENCE_MS > AGAIN_MS
