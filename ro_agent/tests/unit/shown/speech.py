"""What a text for the player may hold: Traditional Chinese as it is written in Taiwan, and very little else.

``faults`` names everything in a text that does not belong there. Both scanners use it: the one that reads the code
(test_words_in_code.py) and the one that reads the screen (test_words_on_screen.py).
"""

from __future__ import annotations

import re
from collections.abc import Collection
from functools import cache
from typing import Any, Literal, get_args, get_origin

from pydantic import BaseModel

from ro_agent.config import book, models
from ro_agent.rules import map_names

CJK = re.compile(r"[\u3400-\u9fff]")
_WORD = re.compile(r"[A-Za-z][A-Za-z0-9_']*(?:[./-][A-Za-z0-9_]+)*")

#: Words that stay as they are, and why.
WORDS: dict[str, str] = {
    **dict.fromkeys(("HP", "SP", "AP", "Zeny", "Base", "Job", "Lv", "NPC", "MVP", "GM", "PIN"), "the game says so"),
    **dict.fromkeys(("STR", "AGI", "VIT", "INT", "DEX", "LUK"), "the game says so"),
    **dict.fromkeys(("POW", "STA", "WIS", "SPL", "CON", "CRT"), "the game says so"),
    **dict.fromkeys(("RO", "Agent", "ro-agent"), "the name of the program"),
    **dict.fromkeys(("Windows", "Python"), "the name of a program"),
    **dict.fromkeys(("X", "Y"), "the two numbers of a cell, as the game has them"),
    **dict.fromkeys(("true", "false"), "what is typed in the file"),
    **dict.fromkeys(("KB", "MB", "GB"), "a unit"),
    **dict.fromkeys(("UTF-8", "BOM", "PID"), "what the editor and the task manager of Windows call it"),
}
#: The same, only where one is told how the settings are written.
IN_SETTINGS: dict[str, str] = {
    "others": '"@others" stands for all the rest',
    "AC_DOUBLE": "a skill may be written with the name that the game files have",
    **dict.fromkeys(("Dragon", "Knight"), "a job may be written with its English name"),
    **dict.fromkeys(("HH", "MM"), "how a time is written"),
}
#: Patterns for what stays as it is.
PATTERNS: dict[str, str] = {
    r"(?:[\w.*{}…-]+[/\\])*[\w*{}…-]+\.(?:yaml|cmd|md|txt|exe|json|jsonl|log|tsv|sqlite3?|svg)\b": "the name of a file",
    r"\bassets/twro\b|\b(?:jobs|encounters)/|「\.yaml」|\b[A-Z]:[\\/][^\s，。；：（）「」]*": "the name of a folder",
    r"(?<![\w-])--[a-z][a-z-]*(?: [A-Z]+\b)?": "a switch of the command line",
    r"(?<![\w/])/(?:where|navi|plugin(?: attach [\w-]+)?|agent(?: \w+)?)\b": "a command of the game",
    r"@zeny -": "a command of a GM, typed as it stands",
    r"\bF(?:1[0-2]|[1-9])\b|\b(?:Ctrl|Shift|Alt)(?:\+(?:Shift|F\d+|[A-Z]))+|\bEnter\b|\bEsc\b|\bEnd\b|\bTab\b": "a key",
    r"\A(?:NotFound|Timeout): ": "a code that engine.reasons.explain takes away",
    r"\b[A-Za-z_][A-Za-z0-9_]*(?:（[\u3400-\u9fff，]+）|＝)": "what is typed, with its meaning",
    r"\Amonsters\.rules\.": "a path of the settings, only looked up",
    r"# yaml-language-server: \S+": "a line for the editor, not for people",
    r"(?:按 |\A)[A-Z]\b": "a key",
    r"\[[A-Z]\]|\^P\b|\bQ(?=\s+(?:離開|停止並離開))": "a key",
    r"\bLv ?\d+": "the level of a skill, as the game writes it",
    r"\bEP\d+(?:\.\d+)?\b": "a chapter of the story, as twRO and its players write it: EP14.3",
    r"(?<![A-Za-z])P\.(?=[\u3400-\u9fff])": "a prize of the Eden Group, as twRO writes it: P.短劍",
    r"\bFAW(?=[\u3400-\u9fff])|\bP\.F\.I\b": "skills, as twRO writes them",
    r"例如 [a-z0-9_]+": "an example of what to type",
    r"位址:連接埠|1 到 65535": "how an address is typed",
    r"（EFST_[A-Z_0-9]+）": "the code that our files have for a state, behind its name",
    r"\{[a-z_]+\}": "a place that is filled in later",
    r"（[A-Z]\w*(?:Error|Exception|Exit|Interrupt|Group)(?:，[\w]+\.py|(?=[，）]))": "a fault, for a report",
}
_PATTERNS = re.compile("|".join(f"(?:{pattern})" for pattern in PATTERNS))
#: What stands behind its Chinese word in brackets, or what one is told to write.
_BESIDE = re.compile(r"(?<=[\u3400-\u9fff」])（([a-z][a-z0-9_@.]*)(?:：[^）]*)?）|「([a-z][a-z_]*)(?:: [^」]*)?」")

#: Words of the mainland, and what is said here. Only those that mean nothing else here.
MAINLAND: dict[str, str] = {
    "默認": "預設",
    "缺省": "預設",
    "信息": "訊息",
    "程序": "程式",
    "軟件": "軟體",
    "硬件": "硬體",
    "文件夾": "資料夾",
    "網絡": "網路",
    "數據": "資料",
    "服務器": "伺服器",
    "客戶端口": "連接埠",
    "菜單": "選單",
    "鼠標": "滑鼠",
    "點擊": "按",
    "屏幕": "螢幕",
    "打印": "印出",
    "用戶": "使用者",
    "賬號": "帳號",
    "加載": "載入",
    "激活": "啟用",
    "內存": "記憶體",
    "緩存": "快取",
    "進程": "程式",
    "線程": "執行緒",
    "隊列": "排隊",
    "調用": "呼叫",
    "字符": "字元",
    "窗口": "視窗",
    "視頻": "影片",
    "質量": "品質",
    "反饋": "回報",
    "實時": "即時",
    "刷怪": "練功",
    "組件": "元件",
    "帶寬": "頻寬",
    "登錄": "登入",
    "登陸": "登入",
    "退出登錄": "登出",
    "重啟": "重新啟動",
    "卸載": "移除",
    "設置": "設定",
    "配置": "設定",
    "接口": "介面",
    "字段": "欄位",
    "源碼": "原始碼",
    "日誌": "紀錄",
    "您": "你",
}
#: A sum has its separators (12,000), so this is a thing by its number, or a sum that is hard to read.
_NUMBER = re.compile(r"(?<![\w,.#:/-])\d{4,}(?![\w,.:/-])")
_HALF = re.compile(r"[\u3400-\u9fff」）][,;:!?](?:\s|[\u3400-\u9fff「（]|$)|[\u3400-\u9fff]\([^)]*[\u3400-\u9fff]")
#: In Big5 there are the characters of Taiwan and hardly any that are only used in the mainland. These are in it all the
#: same, and never right here.
_SIMPLE = frozenset("么个们从儿兑册冲几办动勋区协单卖卫厂厅历县叁双发变号叶听启呐员响哑团园围图圆场坏块")
#: Not in Big5, and right all the same.
_RARE = frozenset("㐀鿿")


@cache
def settings_words() -> frozenset[str]:
    """Every key of the settings and every value that is a word: what the player reads and types in the file."""
    found: set[str] = set()
    for module in (models, book):
        for kind in vars(module).values():
            if isinstance(kind, type) and issubclass(kind, BaseModel):
                for name, info in kind.model_fields.items():
                    found |= {name, *_values(info.annotation)}
    return frozenset(found | {"true", "false", "null"})


def _values(hint: Any) -> set[str]:
    if get_origin(hint) is Literal:
        return {value for value in get_args(hint) if isinstance(value, str)}
    return {value for part in get_args(hint) for value in _values(part)}


def faults(text: str, names: Collection[str] = (), *, settings: bool = False) -> list[str]:
    """``names``: what the game itself calls so. ``settings``: a text about how to write the file, where a key may stand
    without its Chinese word."""
    for name in sorted((name for name in names if name in text), key=len, reverse=True):
        text = text.replace(name, "　")
    found = [f"{word}（要說「{right}」）" for word, right in MAINLAND.items() if word in text]
    found += [f"簡體字 {letter}" for letter in dict.fromkeys(text) if _is_simplified(letter)]
    rest = _PATTERNS.sub("　", text)
    if not settings and (half := _HALF.search(rest)) is not None:
        found.append(f"半形標點 {half[0].strip()}")
    if not settings:
        found += [f"數字 {number}（要有名字，或寫成 {int(number):,}）" for number in _NUMBER.findall(rest)]
    rest = map_names.in_short(rest)
    keys = settings_words()
    rest = _BESIDE.sub(lambda match: "　" if (match[1] or match[2]) in keys else match[0], rest)
    for word in dict.fromkeys(_WORD.findall(rest)):
        if word not in WORDS and not (settings and _is_setting(word, keys)):
            found.append(f"英文 {word}")
    return found


def _is_setting(word: str, keys: Collection[str]) -> bool:
    if word in IN_SETTINGS or map_names.name(word) is not None:
        return True
    return all(part in keys for part in word.split("."))


def _is_simplified(letter: str) -> bool:
    if not CJK.match(letter) or letter in _RARE:
        return False
    if letter in _SIMPLE:
        return True
    try:
        letter.encode("cp950")
    except UnicodeEncodeError:
        return True
    return False
