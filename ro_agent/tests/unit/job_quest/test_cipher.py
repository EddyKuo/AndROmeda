"""The locks with three digits: in the laboratory of Einbroch, and in Thanatos Tower."""

from __future__ import annotations

import pytest

from ro_agent.behavior.job_quest.cipher import ALL, GUESS, LAST_TRY, compare, next_guess, tries
from ro_agent.behavior.job_quest.dialog import type_in
from ro_agent.behavior.town.talk import plain
from ro_agent.config.job_quests import Input
from ro_agent.engine.types import DialogState

# Both languages, with the colours that the client takes out (npc/quests/quests_airship.txt:3245-3335).
TYPED = (
    "[保全系統]\n^ff0000Ann 7^000000\n輸入了以下密碼：\n"
    "^0000ff{}^000000 - ^0000ff{}^000000 - ^0000ff{}^000000。\n請等待驗證完成。",
    "[Security System]\n^ff0000Ann 7^000000\nhas entered the following:\n"
    "^0000ff{}^000000 - ^0000ff{}^000000 - ^0000ff{}^000000.\nPlease wait for authorization to complete.",
)
SAID = (
    "[密碼檢查器]\n \n^333333數字與位置都正確的個數：^ff0000{}^333333\n數字正確但位置錯誤的個數：^ff0000{}^333333。\n"
    "請利用這些結果\n做出更準確的猜測。^000000\n[保全系統]\n嗶——！\n密碼錯誤。\n開始第2次嘗試……",
    "[Password Checker]\n \n^333333Total of correct numbers\nin correct sequence: ^ff0000{}^333333\n"
    "Total of correct numbers misplaced: ^ff0000{}^333333.\nPlease use these results\nto make a more accurate guess."
    "^000000\nInitialing 2nd attempt...",
)


# The screen on the fourth floor of Thanatos Tower asks for the same and says it in other words
# (npc/quests/thana_quest.txt:1060-1140).
SCREEN_TYPED = (
    "[螢幕]\n你輸入的是……\n^0000ff{}^000000、^0000ff{}^000000、^0000ff{}^000000\n \n正在計算結果……\n請稍候……",
    "[Screen]\nYou have input...\n^0000ff{}^000000, ^0000ff{}^000000, ^0000ff{}^000000\n \nCalculating Results...\n"
    "Please wait a moment...",
)
SCREEN_SAID = (
    "[螢幕]\n數字與位置皆正確的數量：^FF0000{}^000000\n \n數字正確的數量：^FF0000{}^000000",
    "[Screen]\nCorrect number\nin correct place\nin sequence total: ^FF0000{}^000000\n \nCorrect number total: "
    "^FF0000{}^000000",
)
BOTH = [(TYPED, SAID), (SCREEN_TYPED, SCREEN_SAID)]
Words = tuple[tuple[str, ...], tuple[str, ...]]


def pages(guess: tuple[int, ...], code: tuple[int, ...], words: Words = (TYPED, SAID)) -> str:
    shown = [page.format(*guess) for page in words[0]] + [page.format(*compare(code, guess)) for page in words[1]]
    return plain("\n".join(shown)) + "\n"


def opened_after(code: tuple[int, ...], words: Words) -> int:
    heard = "[Security System]\nEnter the 3 digit password.\nYou will be allowed 5 tries\nwithin 3 minutes to enter\n"
    for turn in range(1, 20):
        guess = tuple(int(digit) for digit in str(next_guess(heard)))
        if guess == code:
            return turn
        heard += pages(guess, code, words)
    raise AssertionError(f"{code} is never found")


@pytest.mark.parametrize("words", BOTH)
def test_what_the_lock_says_is_read_in_both_languages(words: Words) -> None:
    heard = pages((1, 2, 3), (3, 2, 9), words) + pages((4, 5, 6), (3, 2, 9), words)
    assert tries(heard) == {(1, 2, 3): (1, 1), (4, 5, 6): (0, 0)}


@pytest.mark.parametrize("words", BOTH)
def test_most_locks_open_within_the_five_tries(words: Words) -> None:
    turns = [opened_after(code, words) for code in ALL[::7]]
    assert sum(turn <= LAST_TRY for turn in turns) > 0.8 * len(turns)


@pytest.mark.parametrize(("heard", "value"), [("", 123), (pages((1, 2, 3), (7, 8, 9)), 456)])
def test_the_step_types_the_guess(heard: str, value: int) -> None:
    window = DialogState(True, "1:1", "保全系統", 9, "number", "")
    typed = type_in([Input(GUESS)], window, heard)
    assert isinstance(typed, int)
    assert typed == value or not {*str(typed)} & {*"123"}
