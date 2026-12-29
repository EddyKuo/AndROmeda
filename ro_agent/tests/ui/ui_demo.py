"""A run as a player has it after an hour, for pictures and for tests of the layout."""

from __future__ import annotations

from dataclasses import replace

from ui_fakes import RULE, full_view

from ro_agent.engine.play import Aim, Fate, Killed, Minute, Moved, Planned, Play, SettingRow, Stage, Stock, Survey
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    Intent,
    Mode,
    PartyMember,
    Priority,
    SelfState,
    Skipped,
    SourceKind,
    SourceRef,
    TicketState,
    Unit,
    UnitKind,
)
from ro_agent.engine.view import DashboardView, Deed, LiveStatus, LogLine, RunStats

SHOOT = Intent(
    ActionKind.CAST_UNIT,
    {},
    Priority.COMBAT,
    "二連矢 Lv10 → 長老樹精",
    "距離 7 格，射得到；SP 還有 61%",
    Epochs(),
    source=RULE,
)
STOCKS = (
    Stock(1750, "箭矢", 1240, 300, 3000),
    Stock(1752, "火箭矢", 180, 200, 1000),
    Stock(503, "黃色藥水", 38, 10, 60),
    Stock(505, "藍色藥水", 9, 0, 20),
    Stock(601, "蒼蠅翅膀", 64, 20, 150),
    Stock(602, "蝴蝶翅膀", 3, 1, 3),
    Stock(611, "放大鏡", 12, 0, 20),
)
BAG = (
    Planned(1, "原木", 214, Fate.SELL, 214, "設定為可以賣"),
    Planned(2, "樹根", 96, Fate.SELL, 96, "設定為可以賣"),
    Planned(3, "未鑑定的弓", 1, Fate.STORE, 1, "沒穿的裝備設定為存倉"),
    Planned(4, "長老樹精卡片", 1, Fate.STORE, 1, "卡片一律不賣"),
    Planned(5, "箭矢", 1240, Fate.KEEP, 0, "補給，要帶 3,000 個"),
    Planned(6, "黃色藥水", 38, Fate.KEEP, 0, "補給，要帶 60 個"),
    Planned(7, "+4 獵弓", 1, Fate.WORN, 0, "正在用；插著海葵卡片；還要精煉到 +7"),
)
AIMS = (
    Aim("轉職", "轉職成獵人", 43, 50, "Job"),
    Aim("下張地圖", "龜之洞穴 1樓（tur_dun01）", 78, 82, "Base"),
    Aim("存錢", "買 +4 獵弓［1］", 230_000, 300_000, "Zeny"),
)
LOG = (
    LogLine(3_012_000, "狀態", "進行中：繼續"),
    LogLine(3_340_000, "事件", "受到 214 傷害，HP 3,120"),
    LogLine(4_120_000, "設定", "已套用「弓手練功」，第 3 版"),
    LogLine(4_300_000, "決策", "負重 69%，已達回城門檻 69%"),
    LogLine(4_610_000, "事件", "玩家手動操作"),
    LogLine(4_640_000, "狀態", "自動繼續"),
)


_STATES = {TicketState.SENT: "已送出", TicketState.CONFIRMED: "已確認"}


def _action(at: int, number: int, label: str, why: str, kind: ActionKind, *ends: TicketState) -> tuple[LogLine, ...]:
    """All that the controller writes about one action."""
    name = f"r-{number:04}"
    return (
        LogLine(at, "決策", f"決定{label}：{why}", Deed(label, kind, why=why)),
        *(
            LogLine(at + 100 * i, "動作", f"{label}：{_STATES[state]}", Deed(label, kind, name, state))
            for i, state in enumerate(ends, 1)
        ),
    )


for _i in range(14):
    _at = 4_985_000 + _i * 2_800
    LOG += _action(_at, 413 + _i * 2, SHOOT.label, SHOOT.reason, SHOOT.kind, TicketState.SENT, TicketState.CONFIRMED)
    if _i % 3 == 2:
        LOG += (LogLine(_at + 900, "事件", f"受到 {190 + _i * 7} 傷害，HP {3120 - _i * 9:,}"),)
        LOG += _action(
            _at + 1_500,
            414 + _i * 2,
            "撿起 原木",
            "身邊沒有怪",
            ActionKind.PICK_UP,
            TicketState.SENT,
            TicketState.CONFIRMED,
        )
SETTINGS = (
    SettingRow(("執行方式（mode）",), "active（正式操作）", SourceRef("設定.yaml", 12, 5)),
    SettingRow(
        ("練功地圖（lock_map）", "地圖（map）"),
        "pay_dun02（斐揚洞穴 3樓）",
        SourceRef("設定.yaml", 31, 7),
        "只在這張地圖打怪。",
    ),
    SettingRow(("練功地圖（lock_map）", "接戰方式（attack_mode）"), "active（主動找怪）"),
    SettingRow(
        ("回城整補（town_service）", "回城的負重（return_weight_pct）"),
        "69",
        SourceRef("設定.yaml", 44, 7),
        "負重到幾 % 就回城。",
    ),
    SettingRow(
        ("物品（items）", "隨身補給（supplies）", "箭矢", "少於幾個就補（min）"),
        "300",
        SourceRef("設定.yaml", 52, 9),
        "身上少於幾個就回城補。",
    ),
)


def minutes(count: int = 58) -> tuple[Minute, ...]:
    # A trip to town every 19 minutes brings nothing.
    return tuple(
        Minute(
            0 if i % 19 > 16 else 21_000 + i * 7919 % 9_000,
            0 if i % 19 > 16 else 14_000 + i * 104729 % 7_000,
            i % 7,
            223_000 + i * 1_000,
        )
        for i in range(count)
    )


def party(friends: int) -> tuple[PartyMember, ...]:
    """Ourselves and so many others: one lies there, one is not online, one is on another map."""
    found = [PartyMember("0", "小弓箭手", 11, 78, "pay_dun02", (120, 88), 3120, 4860, True, False, True, is_self=True)]
    for n in range(1, friends + 1):
        found.append(
            PartyMember(
                str(n),
                f"隊友{n}",
                (8, 7, 9, 19, 12)[n % 5],
                60 + n,
                "payon" if n == 4 else "pay_dun02",
                (120 + n, 88),
                0 if n == 2 else 5200 * n // 12,
                5200,
                n != 3,
                n == 1,
                n != 2,
            )
        )
    return tuple(found)


def demo_view(**changes: object) -> DashboardView:
    view = full_view(
        source=SourceKind.LIVE,
        mode=Mode.ACTIVE,
        lease="持有",
        scenario=None,
        state_reason="繼續",
        self=SelfState(
            name="小弓箭手",
            job_name="獵人",
            base_level=78,
            job_level=42,
            base_exp=1_862_000,
            base_exp_next=4_310_000,
            job_exp=402_000,
            job_exp_next=1_020_000,
            hp=3120,
            max_hp=4860,
            sp=214,
            max_sp=350,
            weight=1720,
            max_weight=4100,
            zeny=284_310,
            map="pay_dun02",
            cell=(120, 88),
            ammo_item_id=1750,
        ),
        ammo_count=1240,
        target=Unit("50:79", UnitKind.MONSTER, (125, 81), class_id=1033, name="長老樹精", hp=610, max_hp=1000),
        decision=Decision(30, 4_980_000, SHOOT, "", (Skipped("撿物", "先打完眼前的怪"),)),
        stats=RunStats(
            active_ms=4_985_000,
            kills=412,
            deaths=1,
            base_exp_gained=1_740_000,
            job_exp_gained=1_120_000,
            base_exp_per_hour=1_256_800,
            job_exp_per_hour=808_900,
            zeny_spent=18_400,
            items_used={503: 41, 601: 86},
        ),
        epochs=Epochs(1, 2, 3, 4, 3, 6),
        log=LOG,
        item_names={503: "黃色藥水", 601: "蒼蠅翅膀", 907: "樹脂", 1019: "原木", 1750: "箭矢"},
        live=LiveStatus(
            party=(PartyMember("1", "補師", hp=4000, max_hp=5200), PartyMember("2", "小弓箭手", is_self=True))
        ),
        play=Play(
            Survey(Stage.HUNT, "", STOCKS, BAG, 69, aims=AIMS),
            stage_ms=723_000,
            rounds=3,
            minutes=minutes(),
            moved=(
                Moved(1019, "picked", 640),
                Moved(907, "picked", 122),
                Moved(1019, "sold", 426),
                Moved(907, "stored", 122),
                Moved(1750, "bought", 4000),
            ),
            zeny_change=61_200,
            killed=(Killed(1033, "長老樹精", 300), Killed(1015, "殭屍", 112)),
        ),
        settings=SETTINGS,
    )
    return replace(view, **changes)  # type: ignore[arg-type]


def busy(ms: int) -> DashboardView:
    """For measuring: as much moves as in a real fight."""
    return demo_view(open_tickets=())
