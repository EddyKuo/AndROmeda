"""The words for the values that the log and the screen both tell of: one table for each, or they would call the same
thing by two names."""

from __future__ import annotations

from ro_agent.engine.types import ActionKind, RunState, SourceRef, TicketState

#: How the files begin that come with the program. All others are the player's own.
SHIPPED = "presets/"


def place(source: SourceRef | None) -> str:
    """Where a rule was written. In a file of the player's own that is the line to change."""
    if source is None or source.file.startswith(SHIPPED):
        return "內建規則"
    return f"{source.file} 第 {source.line} 行"


STATES = {
    RunState.DISABLED: "未啟用",
    RunState.READY: "待命",
    RunState.RUNNING: "進行中",
    RunState.PAUSED: "已暫停",
    RunState.STOPPING: "停止中",
    RunState.FAULTED: "故障",
}

TICKETS = {
    TicketState.PROPOSED: "已提出",
    TicketState.QUEUED: "排隊中",
    TicketState.APPROACHING: "接近中",
    TicketState.SENT: "已送出，等待結果",
    TicketState.CONFIRMED: "已確認",
    TicketState.DISPATCHED: "已送出",
    TicketState.NO_OP: "沒有變化",
    TicketState.REJECTED: "被拒絕",
    TicketState.CANCELLED: "已取消",
    TicketState.TIMED_OUT: "等太久，待確認",
    TicketState.UNKNOWN: "結果不明，待確認",
}

ACTIONS = {
    ActionKind.MOVE_TO: "移動",
    ActionKind.ATTACK: "攻擊",
    ActionKind.STOP_ATTACK: "停止攻擊",
    ActionKind.CAST_UNIT: "對目標施放",
    ActionKind.CAST_GROUND: "對地面施放",
    ActionKind.USE_ITEM: "使用道具",
    ActionKind.PICK_UP: "撿取",
    ActionKind.SET_SITTING: "坐下或起身",
    ActionKind.EQUIP_AMMO: "換彈藥",
    ActionKind.EQUIP: "穿上裝備",
    ActionKind.UNEQUIP: "脫下裝備",
    ActionKind.DISMOUNT: "下坐騎",
    ActionKind.IDENTIFY: "鑑定",
    ActionKind.PICK_CANCEL: "關閉選物品的清單",
    ActionKind.MAKE: "製作",
    ActionKind.MAKE_CANCEL: "關閉製作的清單",
    ActionKind.REFINE_PUT: "放進要精煉的裝備",
    ActionKind.REFINE_DO: "精煉",
    ActionKind.REFINE_CLOSE: "關閉精煉視窗",
    ActionKind.CARD_INSERT: "插卡",
    ActionKind.TELEPORT: "瞬間移動",
    ActionKind.RESPAWN: "回存檔點復活",
    ActionKind.NAVIGATE: "導航",
    ActionKind.CANCEL_NAVIGATION: "取消導航",
    ActionKind.DIALOG_TALK: "和 NPC 說話",
    ActionKind.DIALOG_NEXT: "對話下一頁",
    ActionKind.DIALOG_CLOSE: "關閉對話",
    ActionKind.DIALOG_CHOOSE: "選擇對話選項",
    ActionKind.DIALOG_NUMBER: "輸入數字",
    ActionKind.DIALOG_TEXT: "輸入文字",
    ActionKind.ROOM_ENTER: "進入等候室",
    ActionKind.ROOM_LEAVE: "離開聊天室",
    ActionKind.PARTY_CREATE: "建立隊伍",
    ActionKind.PARTY_SHARE: "設定分配方式",
    ActionKind.PARTY_INVITE: "邀請加入隊伍",
    ActionKind.PARTY_ANSWER: "答覆組隊邀請",
    ActionKind.PARTY_LEAVE: "離開隊伍",
    ActionKind.SHOP_OPEN: "開啟商店",
    ActionKind.SHOP_BUY: "購買",
    ActionKind.SHOP_SELL: "販售",
    ActionKind.SHOP_CLOSE: "關閉商店",
    ActionKind.BARTER_BUY: "以物易物",
    ActionKind.REPAIR: "修理裝備",
    ActionKind.STORAGE_PUT: "存倉",
    ActionKind.STORAGE_TAKE: "領倉",
    ActionKind.STORAGE_CLOSE: "關閉倉庫",
    ActionKind.BANK_LOOK: "查銀行存款",
    ActionKind.BANK_DEPOSIT: "存進銀行",
    ActionKind.BANK_WITHDRAW: "從銀行領錢",
    ActionKind.CART_PUT: "放進手推車",
    ActionKind.CART_TAKE: "從手推車拿",
    ActionKind.CART_TO_STORAGE: "手推車存倉",
    ActionKind.STORAGE_TO_CART: "倉庫放手推車",
    ActionKind.ALLOCATE_STAT: "配素質點",
    ActionKind.ALLOCATE_SKILL: "配技能點",
    ActionKind.PET_FEED: "餵寵物",
    ActionKind.HOMUNCULUS_FEED: "餵生命體",
    ActionKind.HOMUNCULUS_REST: "收回生命體",
    ActionKind.MERCENARY_DISMISS: "解除傭兵契約",
    ActionKind.COMPANION_ATTACK: "指揮夥伴攻擊",
}

# Why a run has stopped, in short. The whole reason stands beside it.
HALTS = {
    "death": "角色死亡",
    "manual_takeover": "交回控制權",
    "host_paused": "遊戲暫停",
    "emergency": "緊急停止",
    "control_expired": "控制權逾時",
    "access_changed": "授權範圍改變",
    "session_changed": "重新登入",
    "map_changed": "換了地圖",
    "reconnected": "重新連上遊戲",
    "goal_reached": "達成目標",
    "no_supply": "補給用完",
    "healer_dead": "補師倒下",
    "no_target": "沒有目標",
    "no_route": "沒有路可走",
    "no_fare": "船票錢不夠",
    "wrong_map": "地圖不對",
    "bad_place": "地點不能用",
    "stuck": "走不動",
    "danger": "太危險",
    "leader_lost": "找不到隊長",
    "overweight": "負重過高",
    "bag_full": "背包滿了",
    "storage_full": "倉庫滿了",
    "weapon_broken": "武器損壞",
    "armour_broken": "防具損壞",
    "mounted": "坐騎狀態不符",
    "unknown_result": "操作結果不明",
    "disconnected": "連線中斷",
    "elsewhere": "帳號在別處登入",
    "kicked": "被 GM 踢下線",
    "unknown_dialog": "不認得的對話",
    "dialog_stuck": "對話沒有回應",
    "window_stuck": "視窗關不掉",
    "npc_refused": "NPC 不接受",
    "npc_missing": "找不到 NPC",
    "shop_missing": "找不到商店",
    "not_sold": "商店沒有賣",
    "refused": "對方不接受",
    "storage_refused": "倉庫打不開",
    "wrong_storage": "開錯倉庫",
    "unsettled": "交易待對帳",
    "quest_complete": "任務完成",
    "quest_unconfirmed": "任務無法確認",
    "job_not_ready": "還不能轉職",
    "no_training_map": "沒有適合的練功路線",
    "cannot_stay": "這張地圖撐不下去",
    "job_unchanged": "沒有轉職成功",
    "quest_stuck": "轉職任務沒有進展",
    "quest_swings": "任務的設定換來換去",
    "quest_failed": "轉職試煉沒有過",
    "quest_by_hand": "轉職任務要自己做一步",
    "profile_not_loaded": "方案換不過去",
}

# Why the control of the game is gone (ControlChanged.reason, 266 §14).
CONTROL_LOST = {
    "expired": "控制權逾時，已停止操作",
    # In the middle of a run only our own link gives it back: when no decision came for too long (ipc/control.py).
    "released": "決策停頓太久，已交回控制權",
    # The host does not say which: over the spending limit, paused in its window, or a permission taken away.
    "revoked": "遊戲暫停了 RO Agent 或收回權限，原因寫在 RO Agent 面板",
    "emergency": "玩家按了緊急停止",
    "session": "登入狀態已改變，控制權已收回",
    "takeover": "玩家手動操作，交回控制權",
}
