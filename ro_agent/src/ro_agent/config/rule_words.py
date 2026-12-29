"""A rule of ``auto_use`` as a sentence: 「HP 低於 55% → 用白色藥水」. The notation itself is told by ``in_force``."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any, Final

#: What has to hold. Those without {} are only ever true.
WHEN: Final[dict[str, str]] = {
    "hp_below": "HP 低於 {}",
    "hp_above": "HP 高於 {}",
    "sp_below": "SP 低於 {}",
    "sp_above": "SP 高於 {}",
    "ap_below": "AP 低於 {}",
    "ap_above": "AP 高於 {}",
    "status": "身上有「{}」",
    "missing": "沒有「{}」的效果",
    "min_aggressives": "{} 隻以上的怪在打你",
    "monsters": "打你的是{}",
    "friend_hp_below": "隊友 HP 低於 {}",
    "friend_dead": "隊友倒下",
    "friend_missing": "隊友沒有「{}」的效果",
    "friend_roles": "只對{}",
    "spirits_at_least": "氣球有 {} 顆以上",
    "spirits_below": "氣球不到 {} 顆",
    "only_when_safe": "沒有怪貼身",
    "only_when_fighting": "正在打怪",
    "require_mount": "騎著{}",
    "forbid_mount": "沒有騎{}",
    "min_hp_after": "放完 HP 還有 {}",
    "min_sp_after": "放完 SP 還有 {}",
    "min_ap_after": "放完 AP 還有 {}",
    "max_cast_sec": "詠唱不超過 {} 秒",
}
#: What is done, and what is said of it behind.
DO: Final[dict[str, str]] = {
    "use": "用{}",
    "cast": "放{}",
    "do": "{}",
    "never_use": "不用{}",
    "never_cast": "不放{}",
    "never_do": "不要自動{}",
}
MORE: Final[dict[str, str]] = {
    "level": "第 {} 級",
    "until": "休息到 {}",
    "keep_at_least": "每種留 {} 個",
    "cooldown_sec": "隔 {} 秒才再用",
    "off": "這條停用中",
}


def sentence(words: Mapping[str, Any]) -> str:
    """``words``: those of ``auto_use`` that are written, the main one first."""
    when, done, more = (
        [part[key].format(_told(value)) for key, value in words.items() if key in part] for part in (WHEN, DO, MORE)
    )
    behind = f"（{'，'.join(more)}）" if more else ""
    return f"{'，'.join(when)}{' → ' if when else ''}{'，'.join(done)}{behind}"


def _told(value: Any) -> str:
    if not isinstance(value, list):
        # The number of an item ("白色纖細藥水 #547") and the mark of a group ("@食物") are for the file.
        return f"{value:,}" if type(value) is int else str(value).partition(" #")[0].removeprefix("@")
    names = [_told(each) for each in value]
    return "、".join(names[:-1]) + "或" + names[-1] if len(names) > 1 else "".join(names)
