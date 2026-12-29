"""What Python, Windows and the game tell in English reaches the player in Chinese."""

from __future__ import annotations

import errno
import json
import re
import sqlite3
from pathlib import Path

import pytest
from speech import faults

from ro_agent.engine import host_words, reasons
from ro_agent.rules.error_words import error_text, fault_text

HOST = Path(__file__).resolve().parents[4] / "ro_client" / "src"


def _raised(kind: type[BaseException], *args: object) -> BaseException:
    try:
        raise kind(*args)
    except BaseException as error:
        return error


def _own_fault() -> BaseException:
    from ro_agent.rules import levels

    try:
        levels.is_last("many")  # type: ignore[arg-type]
    except TypeError as error:
        return error
    raise AssertionError("it takes everything")


@pytest.mark.parametrize(
    ("error", "told"),
    [
        (FileNotFoundError(errno.ENOENT, "No such file or directory"), "找不到檔案或資料夾"),
        (PermissionError(errno.EACCES, "Access is denied"), "沒有權限，或檔案正被別的程式使用"),
        (OSError(9999, "Something new"), "系統拒絕了，代號 9999"),
        (TimeoutError(), "等太久沒有回應"),
        (ConnectionResetError(), "連線被切斷"),
        (sqlite3.OperationalError("database is locked"), "資料庫讀寫失敗"),
        (sqlite3.OperationalError("database or disk is full"), "磁碟空間不足"),
        (_raised(json.JSONDecodeError, "Expecting value", "", 0), "內容不完整或格式不對"),
        # Ours have their text already.
        (ValueError("設定有誤"), "設定有誤"),
    ],
)
def test_an_error_is_told_in_chinese(error: BaseException, told: str) -> None:
    assert error_text(error) == told


def test_a_fault_of_the_program_says_what_and_where_but_not_its_own_text() -> None:
    told = fault_text(_raised(KeyError, "password=1234"))
    assert told.startswith("程式內部的錯誤（KeyError") and "1234" not in told and not faults(told)


def test_a_fault_in_our_own_code_has_its_place() -> None:
    told = fault_text(_own_fault())
    assert re.fullmatch(r"程式內部的錯誤（TypeError，levels\.py 第 \d+ 行）", told), told
    assert not faults(told)


def _details() -> list[str]:
    """What the game can answer: the English texts behind a code in the sources of the client, "NoPath: no way"."""
    found: set[str] = set()
    for folder in ("plugins", "game_api"):
        for path in sorted((HOST / folder).glob("*.[ch]pp")):
            for line in path.read_text(encoding="utf-8").splitlines():
                # One that ends in a space or is followed by "+" is put together from parts. A question that we have
                # put wrong is a fault of ours: "參數不正確" is all that a player can do with it.
                if not line.lstrip().startswith("//"):
                    found |= set(re.findall(r'"(?!InvalidParams|Code)[A-Z][A-Za-z]+: ([^"]*[^" ])"(?!\s*\+)', line))
    return sorted(found)


@pytest.mark.skipif(not HOST.is_dir(), reason="the sources of the client are not here")
def test_every_answer_of_the_game_has_words() -> None:
    details = _details()
    assert len(details) > 50
    missing = [detail for detail in details if not host_words.told(detail)]
    assert not missing, "engine/host_words.py needs words for these:\n" + "\n".join(missing)


@pytest.mark.parametrize("told", sorted({*host_words.DETAILS.values()}))
def test_the_words_for_an_answer_are_chinese(told: str) -> None:
    assert not faults(told)


def test_an_answer_that_nobody_knows_still_says_what_went_wrong() -> None:
    told = reasons.explain("NoPath: the moon is in the way")
    assert told is not None and "moon" not in told and not faults(told)


def test_the_end_of_the_gps_is_told_once() -> None:
    told = reasons.explain("NoPath: GPS：走不到下一個地點，GPS 已停止")
    assert told is not None and told.endswith("：走不到下一個地點")
