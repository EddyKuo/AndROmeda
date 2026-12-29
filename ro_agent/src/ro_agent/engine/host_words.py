"""What the game says after the code of a refusal ("NoPath: too far round"), in words for the player.

The sentences are those of ro_client/src/plugins and ro_client/src/game_api; a test reads them there. What is wrong with
a request is a mistake of this program and not of the player: such a sentence is only told as far as it helps.
"""

from __future__ import annotations

import re
from collections.abc import Callable
from typing import Final

from ro_agent.engine.types import ActionKind
from ro_agent.engine.words import ACTIONS

DETAILS: Final[dict[str, str]] = {
    # Money and the permissions: the player has to do something about it.
    "over the player's limit for one payment": "每次最多花費",
    "over the player's limit in total": "全部最多花費",
    "too little zeny would be left": "買了會少於至少保留的 Zeny",
    "the price is not known": "問不到價錢",
    "the NPC named no price": "NPC 沒有說價錢",
    "the player has paused this plugin": "遊戲暫停了 RO Agent，原因寫在 RO Agent 面板，處理好按「繼續」",
    "the player is using the login screens": "你碰了登入畫面，或按了緊急停止",
    "the mode is observe": "現在是只看不操作的模式",
    "the mode is observe; the player has to confirm active first": "現在是只看不操作的模式，要先在遊戲裡允許操作",
    "another plugin has control": "另一個外掛正在操作",
    "control has ended": "控制權已經結束",
    "control.acquire is not permitted": "沒有允許自動操作",
    "permissions changed": "授權改變了",
    "the plugin is being stopped": "外掛正在停止",
    # The way
    "the server does not walk there": "伺服器不走那裡",
    "too far round": "要繞太遠的路",
    "none that is free": "找不到不用花 Zeny 的路線",
    "navigating": "正在導航",
    "approaching": "正在走向目標",
    "the player's GPS is running": "玩家自己開了導航",
    "no teleport on this map": "這張地圖不能瞬移",
    "no menu came": "沒有出現瞬移選單",
    "no such place in the menu": "選單裡沒有那個地方",
    "no map is loaded": "地圖還沒載入",
    "no map links are installed": "遊戲少了地圖連接的資料",
    "the map has changed": "已經換了地圖",
    "no character is in the game": "角色不在遊戲裡",
    "not in the game": "角色不在遊戲裡",
    "not dead": "角色沒有倒下",
    # Skills
    "the server did not cast it": "伺服器沒有放出來",
    "no ammunition": "沒有裝備這招要用的彈藥",
    "ammunition": "那是彈藥",
    "not ammunition": "那不是彈藥",
    "a passive skill": "那是被動技能",
    "a ground skill": "那是對地面放的技能",
    "not a ground skill": "那不是對地面放的技能",
    "it cannot be raised": "不能再升級",
    "basic skill 3": "基本技能要 3 級才能坐下",
    "basic skill 7": "基本技能要 7 級才能建立隊伍",
    "asked for already": "已經要求過了",
    "only the mount's own item ends it": "只有那個坐騎用的道具能下來",
    # Things
    "it is somebody else's": "那是別人的，現在還不能撿",
    "not equipment": "那不是裝備",
    "not a usable item": "那不是能使用的道具",
    "not identified": "還沒鑑定",
    "wearing it would bind it": "穿上就會綁定，不能再交易",
    "no list of unidentified things is open": "沒有開著鑑定的清單",
    "no list of things to make is open": "沒有開著製作的清單",
    "not in the list": "清單裡沒有",
    "the list changed": "清單變了",
    "a slot is listed twice": "同一格寫了兩次",
    "opens cards": "會用掉卡片",
    "a card": "那是卡片",
    "a card or a pet's": "那是卡片，或寵物的東西",
    "a favourite": "放在常用道具裡",
    "bound": "綁定的東西",
    "rented": "租來的東西",
    "refined": "精煉過的裝備",
    "graded": "升過階的裝備",
    "cards or a maker's name": "插了卡片，或有製作者的名字",
    "random options": "有隨機屬性",
    "a quest needs it": "任務要用",
    "nothing is known about it": "沒有這個物品的資料",
    "worn": "正穿在身上",
    "the shop does not take it": "商店不收",
    # Refining and cards
    "the refining window is open": "精煉視窗開著",
    "no refining window is open": "精煉視窗沒有開著",
    "the window was closed": "精煉視窗關了",
    "refining": "上一次精煉還沒有結果",
    "another thing lies in the window": "精煉視窗裡放的是別的東西",
    "not one of the materials": "那不是精煉的材料",
    "no blessing helps at this level": "這一級不能用鐵匠的祝福",
    "it cannot be refined any further": "不能再精煉了",
    "it is worn": "正穿在身上",
    "it is not identified": "還沒鑑定",
    "not a weapon or armour": "那不是武器或防具",
    "no free slot": "沒有空洞可以插",
    "the card": "卡片",
    "the card does not go there": "這張卡片不能插在那裡",
    # Shops, the storage, the cart and the bank
    "a barter shop is open": "交換道具的商店開著",
    "out of stock": "店裡賣完了",
    "another shop, or none": "開著的不是那家商店",
    "the shop shows something else": "商店的內容變了",
    "the shop has changed": "商店的內容變了",
    "the shop closed": "商店關了",
    "the shop asks to buy or to sell first": "要先選購買或販售",
    "trading": "正在交易",
    "the storage is closed": "倉庫沒有開著",
    "the storage closed": "倉庫關了",
    "the storage": "倉庫",
    "not the character's own storage": "那不是自己的倉庫",
    "no cart": "沒有手推車",
    "the cart": "手推車",
    "the bank": "銀行",
    "the balance is not known, look first": "還不知道餘額，要先查一次",
    # Talking
    "a dialog is open": "有對話、商店或倉庫視窗開著",
    "another dialog": "開了別的對話",
    "not an NPC": "那不是 NPC",
    "no next button": "沒有下一頁",
    "the NPC has not finished": "NPC 還沒說完",
    "the NPC says nothing": "NPC 沒有回應",
    "the NPC stopped talking": "NPC 說到一半就沒有回應",
    "no number is asked for": "現在不是要輸入數字",
    "no text is asked for": "現在不是要輸入文字",
    "no menu": "沒有選單",
    "no such option": "沒有那個選項",
    "the option reads differently": "選項的文字變了",
    "a question this client does not know": "不認得 NPC 的問題",
    "a menu this client does not know": "不認得 NPC 的選單",
    # Rooms and the party
    "in a chat room": "人在聊天室裡，不能做別的事",
    "the room is full": "聊天室滿了",
    "the room asks for a password": "聊天室有密碼",
    "no NPC in sight keeps this room": "附近看不到這個等候室",
    "in another party": "在別的隊伍裡",
    "in another party, or not answered another invitation yet": "對方在別的隊伍，或還沒答覆別人的邀請",
    "takes no invitations": "對方不接受組隊邀請",
    "a character of the same account is in the party": "同帳號的角色已經在隊伍裡",
    "not on this map": "這張地圖不能組隊",
    "another invitation is not answered yet": "上一個邀請還沒答覆",
    "no invitation to this party": "沒有這個隊伍的邀請",
    # Companions
    "it is dead": "牠倒下了",
    "it is not out": "牠沒有在外面",
    "its HP is below 80%": "牠的 HP 不到 80%",
    # The connection
    "Reconnected": "重新連上了",
    "no record of this ticket": "遊戲沒有這筆操作的紀錄",
    "unknown operation": "遊戲沒有這筆操作的紀錄",
    "events were lost": "漏掉了一些事件",
    "the stream has ended": "資料流已經結束",
    "replaced by a new snapshot": "已經有新的資料",
    "take a new snapshot": "要重新讀取",
    "the answer does not fit; ask for less": "一次要的太多",
    "too many open operations": "同時進行的操作太多",
    "too many operations in the last minutes": "這幾分鐘的操作太多",
    "too many requests without an answer": "等待回答的要求太多",
    "the token is not valid or was used before": "請從選單重新開始",
    "this client cannot do that action": "請更新遊戲",
    "this client speaks protocolVersion 1": "請更新 RO Agent",
    "no such query in this client": "請更新遊戲",
    "no such command": "請更新遊戲",
    "a section is not known": "請更新遊戲",
    "the login screens are closed": "登入畫面已經關了",
    "agent_catalog.tsv is not installed": "遊戲少了 RO Agent 要用的資料表（agent_catalog.tsv）",
    "before": "伺服器剛才已經拒絕過一次",
    "maxNodes": "要找的路太長",
}


def _busy(kind: str) -> str | None:
    return f"正在{ACTIONS[ActionKind(kind)]}" if kind in {k.value for k in ActionKind} else None


def _item(found: re.Match[str], text: str) -> str:
    return f"{text}（物品 #{found[1]}）"


#: Those with a number or a name in them.
_PATTERNS: Final[tuple[tuple[re.Pattern[str], Callable[[re.Match[str]], str | None]], ...]] = (
    (re.compile(r"(\d+) ms"), lambda m: f"還要 {max(1, round(int(m[1]) / 1000))} 秒"),
    (re.compile(r"(?:it costs )?(\d+)"), lambda m: f"要 {int(m[1]):,} Zeny"),
    (re.compile(r"item (\d+) costs (\d+)"), lambda m: _item(m, f"漲到 {int(m[2]):,} Zeny")),
    (re.compile(r"item (\d+) is not sold here"), lambda m: _item(m, "這家店沒有賣")),
    (re.compile(r"not in this shop: .*"), lambda m: "這家店沒有賣"),
    (re.compile(r"more than there are: .*"), lambda m: "店裡沒有那麼多"),
    (re.compile(r"only (\d+) left"), lambda m: f"只剩 {int(m[1]):,} 個"),
    (re.compile(r"the bank has (\d+)"), lambda m: f"銀行只有 {int(m[1]):,} Zeny"),
    (re.compile(r"(?:code|result) (\d+)"), lambda m: f"伺服器的代碼 {m[1]}"),
    (re.compile(r"navigation \S+ owns movement and dialogs"), lambda m: "正在導航"),
    (re.compile(r"dialog step \S+ is still open"), lambda m: "上一步對話還沒有結果"),
    (re.compile(r"(?:operation \S+ is still open|the result of \S+ is not known)"), lambda m: "還不知道結果"),
    (re.compile(r"section \S+ is not (?:permitted|available in this client)"), lambda m: "這種資料看不到"),
    (re.compile(r"pin must be 4 digits"), lambda m: "PIN 碼要 4 個數字"),
    (re.compile(r"([a-z]+(?:_[a-z]+)*)"), lambda m: _busy(m[1])),
)
_CHINESE = re.compile(r"[㐀-鿿]")
_GPS = re.compile(r"GPS：(.*?)(?:，GPS 已停止)?")


def told(detail: str) -> str:
    """Empty for what we have no words for: the code before it is told all the same."""
    # The GPS puts its name before what it says and its end behind, and the code has told the end.
    if (gps := _GPS.fullmatch(detail)) is not None:
        detail = gps[1]
    if (known := DETAILS.get(detail)) is not None:
        return known
    for pattern, words in _PATTERNS:
        if (found := pattern.fullmatch(detail)) is not None:
            return words(found) or ""
    return detail if _CHINESE.search(detail) else ""
