"""The English codes a ticket or a refusal carries (266 §10, §15), in words for the player."""

from __future__ import annotations

import re
from collections.abc import Callable
from typing import Final

from ro_agent.engine import host_words

CODES: Final[dict[str, str]] = {
    # 266 §10
    "AuthFailed": "連線憑證無效或已經用過",
    "VersionMismatch": "遊戲和 RO Agent 的版本不相容",
    "Forbidden": "沒有這項權限，請看「設定.yaml」的不准清單（deny）",
    "Unsupported": "這個版本的遊戲不支援",
    "InvalidParams": "參數不正確",
    "RecordTooLarge": "資料太大，無法傳送",
    "RateLimited": "要求太頻繁，稍後再試",
    "BudgetExceeded": "超過「設定.yaml」的花費上限（spending）",
    "Gap": "資料有缺口，重新同步",
    "StaleRevision": "資料已經更新，重新同步",
    "PageExpired": "分頁已過期，重新同步",
    "StaleEpoch": "狀況已改變，作廢",
    "LeaseLost": "沒有控制權",
    "OperationConflict": "和另一個進行中的操作衝突",
    "PendingReconciliation": "前一筆消耗還沒對帳",
    "NotFound": "查無此操作",
    # 266 §15
    "OutOfRange": "超出射程",
    "NoPath": "走不到",
    "NotEnoughSp": "SP 不足",
    "NotEnoughHp": "HP 不足",
    "NotEnoughAp": "AP 不足",
    "NotEnoughZeny": "Zeny 不足",
    "Cooldown": "冷卻中",
    "TargetLost": "目標不見了",
    "NotLearned": "還沒學這個技能",
    "Overweight": "負重過高",
    "ProtectedItem": "這是受保護的物品",
    "StaleFingerprint": "物品已經變動",
    "StaleStep": "對話已經換頁",
    "Dead": "角色已倒下",
    "ServerRefused": "伺服器拒絕",
    "Superseded": "被新的操作取代",
    "Timeout": "等不到回覆",
    # What the host adds to them
    "NotReady": "現在還不能這樣做",
    "Sitting": "正坐著",
    "Casting": "正在詠唱",
    "Busy": "正在做別的事",
    "ManualInput": "玩家正在操作",
    "Stuck": "卡住了，走不過去",
    "InvalidTarget": "不能對這個目標使用",
    "NotEnoughPoints": "點數不足",
    "BagFull": "放不下了",
    "Damaged": "裝備已損壞",
    "MissingItem": "缺少需要的道具",
    "WrongWeapon": "武器不符合需求",
    "Interrupted": "被打斷",
    "SessionLost": "連線中斷，不知道有沒有成功",
    "SessionChanged": "登入狀態已改變",
    "MapChanged": "已經換了地圖",
    "Disconnected": "連線中斷",
    "NotDead": "角色沒有倒下",
    "Refused": "遊戲拒絕",
    "Cancelled": "已取消",
    "ClosedByPlayer": "玩家說不用再等",
    "Reconciled": "對帳後確認有發生",
    "NoEffect": "對帳後確認沒有發生",
    "NoEvidence": "沒有發生的跡象",
    "NoOp": "本來就是這樣",
    # of a party
    "InParty": "已經在隊伍裡",
    "NotInParty": "沒有隊伍",
    "NotPartyLeader": "不是隊長",
    "NameTaken": "隊名已經有人用了",
    "PartyFull": "隊伍滿了",
    "Declined": "拒絕了邀請",
    "Offline": "不在線上，或沒有這個角色",
    "LevelsTooFar": "隊員等級差太多，不能平均分配經驗值",
    # ours
    "NotSent": "沒有送出",
    "LinkLost": "和遊戲的連線中斷",
    "ProtocolError": "遊戲送來的內容不符合協定",
}

#: Why the server did not cast a skill: the cause in its answer (rathena's useskill_fail_cause). "ServerRefused:
#: cause 6" is what the host makes of it.
CAUSES: Final[dict[int, str]] = {
    0: "現在不能用這個技能",
    2: "HP 不足",
    3: "材料不足",
    5: "Zeny 不足",
    6: "手上的武器不能用這個技能",
    7: "缺少紅色魔力礦石",
    8: "缺少藍色魔力礦石",
    11: "這個目標不能用",
    13: "缺少聖水",
    15: "同一個地方已經有了",
    16: "要先用別的技能",
    17: "旁邊需要幫手",
    22: "已經有相同的效果",
    23: "條件不符",
    25: "要騎龍才能用",
    26: "這個位置不能用",
    31: "要先用武器抵禦擋下攻擊",
    32: "武器還沒塗毒",
    33: "要開魔導機甲",
    34: "沒有裝備飛刀",
    35: "不能對玩家用",
    36: "體型不符",
    37: "沒有裝備砲彈",
    57: "沒有手推車",
    71: "缺少需要的道具",
    72: "沒有穿戴需要的裝備",
    73: "不在連段裡，還不能用",
    74: "氣球或硬幣不夠",
    75: "要先開爆氣",
    76: "HP 太多",
    77: "要有禁衛隊的隊伍陣型",
    78: "手上的武器種類不對",
    83: "附近有 NPC",
    84: "子彈不夠",
    85: "硬幣不夠",
    87: "這張地圖不能用",
    90: "沒有裝備子彈",
    91: "沒有裝備箭矢",
    92: "要組隊才能用",
    93: "要當隊長才能用",
    95: "沒有拿需要的武器",
    96: "氣球不夠",
    97: "要先有武器抵禦的狀態",
    98: "陷阱數量已滿",
    100: "AP 不足",
    101: "要先有死侍武器",
    103: "靈魂能量不足",
    104: "缺少符咒",
    105: "要拿格林機關槍或霰彈槍",
    106: "要拿來福槍或左輪手槍",
    107: "要拿榴彈砲或來福槍",
    108: "要拿格林機關槍或左輪手槍",
    109: "要拿霰彈槍或榴彈砲",
    110: "沒有裝備盾牌",
}
_CAUSE = re.compile(r"cause (\d+)(?: item (\d+))?")


def code_of(reason: str | None) -> str | None:
    """ "NoPath: cell is a wall" → "NoPath"; None when the text does not begin with a known code."""
    code = (reason or "").partition(":")[0].strip()
    return code if code in CODES else None


def cause_of(reason: str | None) -> int | None:
    """The number of the server's own cause (CAUSES), if that is what the reason tells."""
    found = _CAUSE.fullmatch((reason or "").partition(":")[2].strip())
    return int(found[1]) if found is not None else None


#: Of whatever was open when the game was started anew: that game knows nothing of it, and holds nothing back for it.
GAME_GONE = "NotFound: 遊戲已重新啟動，結果無法查證"
#: Of one that had ended there, while we could not hear how: the game keeps what has ended for ten minutes.
FORGOTTEN = "NotFound: 遊戲已經沒有這筆操作的紀錄，結果無法查證"


def has_no_answer(reason: str | None) -> bool:
    """Nobody will ever tell what became of it. What the character has now does."""
    return reason in (GAME_GONE, FORGOTTEN)


def explain(reason: str | None) -> str | None:
    """For the screen. A text that is not a code is one of ours, and is given back as it is."""
    code = code_of(reason)
    if reason is None or code is None:
        return reason
    detail = reason.partition(":")[2].strip()
    if code == "InvalidParams" and code_of(detail) is not None:
        # A step on the login screens: its own code is in the text (login_steps.cpp).
        return explain(detail)
    if code == "LeaseLost" and detail in host_words.DETAILS:
        return host_words.DETAILS[detail]  # says it all; "no control" is what the caller is telling already
    if (cause := _CAUSE.fullmatch(detail)) is not None:
        known = CAUSES.get(int(cause[1]), f"伺服器的代碼 {cause[1]}")
        told = known + (f"（物品 #{cause[2]}）" if cause[2] else "")
    else:
        told = host_words.told(detail) if detail else ""
    return CODES[code] + (f"：{told}" if told else "")


_ITEM = re.compile(r"物品 #(\d+)")


def with_names(text: str, item: Callable[[int], str]) -> str:
    """The items that ``explain`` only has the number of. ``item`` gives "#501" for one without a name."""
    return _ITEM.sub(lambda found: item(int(found[1])).replace("#", "物品 #"), text)
