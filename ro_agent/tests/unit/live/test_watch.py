"""設定.yaml is read again by itself when the player saves it."""

from __future__ import annotations

import asyncio
import os
import threading
from pathlib import Path

import pytest

from ro_agent import watch
from ro_agent.watch import SettingsWatch


class Desk:
    def __init__(self, root: Path) -> None:
        self.file = root / "設定.yaml"
        self.turns = 0
        self.told = 0
        self.save("mode: active\n")
        self.watch = SettingsWatch(self.file, lambda: "弓手", self._tell)

    def _tell(self) -> None:
        self.told += 1

    def save(self, text: str) -> None:
        self.turns += 1
        self.file.write_text(text, encoding="utf-8")
        # Two saves within one tick of the clock are told apart all the same.
        os.utime(self.file, ns=(self.turns * 10**9, self.turns * 10**9))


@pytest.fixture
def desk(tmp_path: Path) -> Desk:
    return Desk(tmp_path)


def test_one_change_is_told_once_and_only_when_the_file_has_settled(desk: Desk) -> None:
    assert not desk.watch.look()
    desk.save("mode: ")
    assert not desk.watch.look()
    # Still being written.
    desk.save("mode: observe\n")
    assert not desk.watch.look() and desk.watch.look() and not desk.watch.look()


def test_a_file_that_is_away_for_a_moment(desk: Desk) -> None:
    desk.file.unlink()
    assert not desk.watch.look() and not desk.watch.look()
    desk.save("mode: observe\n")
    assert not desk.watch.look() and desk.watch.look()


async def test_it_can_be_turned_off(desk: Desk) -> None:
    async def saved(text: str) -> int:
        desk.save(text)
        for _ in range(4):
            await desk.watch.check()
        return desk.told

    assert await saved("goal: { max_deaths: 3 }\n") == 1
    # A mistake is told too, by the one who reads it: once.
    assert await saved("goal: [\n") == 2
    assert await saved("plans: { 弓手: { auto_reload: false } }\n") == 2
    # Not to be read: as it was.
    assert await saved("plans: [\n") == 2
    assert await saved("mode: active\n") == 3


async def test_an_error_does_not_end_the_watching(desk: Desk, monkeypatch: pytest.MonkeyPatch) -> None:
    """After it no save took effect any more, and nobody said so."""
    monkeypatch.setattr(watch, "EVERY_SEC", 0)
    fails, said = [True] * 3, []

    def plan() -> str:
        assert threading.current_thread() is threading.main_thread(), "what it looks at changes there meanwhile"
        if fails:
            fails.pop()
            raise RuntimeError("deque mutated during iteration")
        return "弓手"

    looking = SettingsWatch(desk.file, plan, desk._tell, said.append)
    looking.start()
    async with asyncio.timeout(5):
        desk.save("goal: { max_deaths: 3 }\n")
        # The save is not forgotten either: it is looked at again.
        while desk.told == 0:  # noqa: ASYNC110 (nothing else tells)
            await asyncio.sleep(0)
    await looking.close()
    assert not fails and len(said) == 1 and "RuntimeError" in said[0]
