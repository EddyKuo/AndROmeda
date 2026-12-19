# 328 喝藥水的特效與打死魔物後的血條

2026-12-14 使用者用 `ro_client` 連 ro_server 玩，回報兩個問題：

1. 喝藥水沒有特效。原版會有一圈治癒光和綠色數字。
2. 打死波利後 HP「往上跑」，使用者認為是畫面問題。

兩個都是 client 的問題，ro_server 送的封包和 rAthena 一樣。底下記錄查證經過、改了什麼和實測結果。

## 1. 喝藥水的特效

### 1.1 伺服器送什麼

rAthena 喝紅色藥水的路徑（`upstream/rathena`，commit `1c33058`）：

- `clif.cpp` `clif_useitemack`：用成功時送 `ZC_USE_ITEM_ACK`（0x01c8）給周圍（AREA），封包裡有物品 ID 和使用者 ID。
- 紅色藥水的腳本只有 `itemheal rand(45,65),0;`（`db/re/item_db_usable.yml`）。`script.cpp` `buildin_itemheal` → `pc.cpp` `pc_itemheal` → `status_heal(sd, hp, sp, 1)` → `pc_heal` type 1。type 沒有 `& 2`，所以只送 `clif_updatestatus(SP_HP)`（`ZC_PAR_CHANGE`），不送 `ZC_RECOVERY`（0x0a27，綠色數字），也不送任何特效封包。
- 只有腳本裡寫了 `specialeffect2` 的物品（例如 9610 `E_Mysterious_Water` 的 `EF_HEAL3`）才會由伺服器送 `ZC_NOTIFY_EFFECT2`（0x01f3）。

所以藥水的那圈光是 client 自己依物品 ID 挑的：roBrowserLegacy `src/Engine/MapEngine/Item.js` `onItemUseAnswer` 呼叫 `EffectManager.spamItem`，查 `src/DB/Items/ItemEffect.js`；rustnarok-client `src/events.rs` `MapEvent::ItemUsed` 查 `src/fx/effects.txt` 的 `item` 列；open-midgard `GameModePacket.cpp` `MakePotionEffect` 也是同樣做法。三者都對所有人的 ack 播，不只自己。

綠色數字：照 rAthena 的程式，喝藥水不會送 `ZC_RECOVERY`，roBrowserLegacy 收到 ack 時也不畫數字。這次沒有在 client 自己加綠色數字，因為找不到依據。官方伺服器是否另外送，手邊沒有封包紀錄可以確認（未查證）。

### 1.2 ro_server 的狀況

ro_server `ItemUsePort.cs` 的 `Ack` 和 `PlayerCommands.Heal` 跟 rAthena 一致：ack 送給周圍，HP 用 `ZC_PAR_CHANGE` 更新，不送 `ZC_RECOVERY`。物品腳本的 `specialeffect2` 走 `Commands/Specialeffect2.cs`，`ItemScriptStubs` 裡同名的替身因為指令已經接好，不會註冊。

實測兩邊封包相同。skilltest1 喝紅色藥水，client log 依序是 `-> 0x0439`、`<- 0x01c8`、`<- 0x00b0` ×2，rAthena 另外多一個 `0x080e`（rAthena 上的 skilltest1 有組隊，這是隊伍 HP）。兩邊都沒有 0x0a27。

伺服器端不用改，加了整合測試鎖住這個行為（§3）。

### 1.3 client 的問題與修正

`ro_client/src/net/online_items.cpp` `on_zc_use_item_ack` 原本只更新背包，不播特效，而且別人的 ack 一進來就直接 return。

修正：

- 新增 `ro_client/src/effects/item_use_effects.hpp`：物品 ID 對特效 ID 的表，二分搜尋。表在 `item_use_effects_table.inc`，由 `tools/datagen/gen_item_use_effects.py` 從 rustnarok-client `src/fx/effects.txt` 的 454 行 `item` 產生（MIT OR Apache-2.0，commit `a44ffce`）。`--check` 檢查表是否過期。
- `on_zc_use_item_ack`：ack 成功時，不管是誰用的，都在使用者身上播對應的特效（`effect_events`），trace 會印 `item effect 204 for item 501 on <id>`。背包數量還是只更新自己的。

幾個例子（特效名稱照 roBrowserLegacy `EffectConst.js`）：

| 物品 | 特效 |
| --- | --- |
| 501 紅色藥水 | 204 `EF_POTION1`（`빨간포션.str`） |
| 502 赤色藥水 | 205 `EF_POTION2` |
| 503 黃色藥水 | 206 `EF_POTION3` |
| 504 白色藥水 | 207 `EF_POTION4` |
| 505 藍色藥水 | 208 `EF_POTION5` |
| 656 覺醒藥水 | 219 `EF_POTION_`（`각성.str`） |
| 12043 STR 料理 | 593（`food_str.str`） |
| 601 蒼蠅翅膀 | 無 |

### 1.4 順手修的：`ZC_RECOVERY` 沒有加回 HP

`pc_heal` type `& 2`（例如坐下回復的技能部分，`status_natural_heal` 的 `status_heal(bl, sregen->hp, 0, 3)`）只送 `ZC_RECOVERY`，不送 `ZC_PAR_CHANGE`。roBrowserLegacy `Main.js` `onRecovery` 會把數字加進 HP，我們的 `on_zc_recovery` 只畫綠字不改 HP，畫面上的 HP 會停在舊值，直到下一個 `ZC_PAR_CHANGE` 才跳上去。現在收到時會加進 HP 或 SP，最多加到上限（`ro_client/src/net/online_character.cpp`）。

## 2. 打死魔物後 HP 往上跑

### 2.1 重現

ro_server（埠 7980）上用 skilltest1（初心者）在 prt_fild08 `@monster 1002 1`，點波利攻擊，每 0.1 秒截一張角色附近的圖。波利死掉的那一刻，它頭上的「波利」名字和灰色血條往上跳，停在畫面上方約 170 像素處，跟著淡出的屍體一起留 5 秒。使用者說的「HP 往上跑」就是這條血條。

角色自己的 HP 數值沒有問題：打完是 40/42，6 秒後自然回復到 42/42；升級時 40/42 變 47/47，是 rAthena 升級補滿的正常行為。封包裡也沒有 HP 異常（沒有 `SP_MAXHP` 當成 `SP_HP`、沒有重複回復）。

在 docker rAthena（6900）用舊版 client 做同一件事，血條一樣往上跳，所以問題在 client，跟伺服器無關。

### 2.2 原因

roBrowserLegacy `src/Renderer/Entity/Entity.js` `remove(VT.DEAD)`：非玩家的單位播死亡動作並淡出 5 秒，但同時呼叫 `clean()`，名字和血條馬上拿掉。玩家倒地時不 clean，名字和血條留著。

我們的 client 淡出期間照樣畫名字和血條。標籤的高度取自這一格精靈圖的頂端（`render_world.cpp` 的 `heights.push_back(drawn.origin_y)`）。死亡動作那幾格畫出來的範圍比身體高很多，標籤就被推到上面去（推論：從截圖看高度跟著死亡動作的格子變，沒有逐格量 ACT）。

### 2.3 修正

新增 `ro_client/src/world/unit_labels.hpp` 的 `unit_labels::shown(player, fading)`：淡出中的非玩家單位不畫名字和血條。`render_world.cpp` `collect_billboards()` 依這個判斷，把名字清空、HP 設成 0（`max_hp` 0 就不畫血條）。玩家倒地照舊顯示。

修正後在 ro_server 和 rAthena 各重打一次波利，死掉那一格起就沒有名字和血條了。

## 3. 測試

| 測試 | 內容 |
| --- | --- |
| `ro_server/tests/RoServer.Integration.Tests/ItemUseEffectTests.cs` | `RedPotionAckGoesToTheAreaWithHpButNoRecoveryOrEffect`：兩個角色站一起，A 喝紅色藥水，A 和 B 都收到帶 A 的 ID 和 501 的 `ZC_USE_ITEM_ACK`；A 收到 `SP_HP` 的 `ZC_PAR_CHANGE`，值是新的 HP；沒有 `ZC_RECOVERY`，也沒有 `ZC_NOTIFY_EFFECT2`。`ItemScriptSpecialEffect2ShowsOnTheUserToTheArea`：9610 的 `specialeffect2 EF_HEAL3` 讓兩人都收到效果 320、單位是 A |
| `ro_client/tests/item_use_effect_test.cpp`（ctest `ro_item_use_effect_test`） | 紅、橙、黃、白、藍藥水、集中藥水、覺醒藥水、加速藥水、STR 料理對到的特效 ID；蒼蠅翅膀、0、不存在的物品沒有特效；表依物品 ID 排序不重複；`unit_labels::shown` 的四種組合 |
| `tools/mcp/scenarios/item_use_case.py` | 線上實測（MCP 控制介面，見 [214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md) §5）：GM 帳號 `@item` 拿紅、橙、黃、白、藍藥水、覺醒藥水和 STR 料理，在背包上雙擊各用一個，等 `effect` 事件的 ID 和單位對上，截兩張角色附近的圖，最後 `@delitem` 收回並 `@heal`。不碰資料庫 |

`item_use_case.py` 的用法：

```sh
python tools/mcp/scenarios/item_use_case.py --client build/ro_client/Release/ro_client.exe --cwd . \
    --out <tmp>/item_use --host 127.0.0.1 --port 7980 --user skilltest1 [--blvl 40]
```

- 角色身上不能已經有這幾種物品，有的話腳本直接停止，不動背包。
- 覺醒藥水要基本等級 40（`EquipLevelMin: 40`）。`--blvl 40` 會先 `@blvl`，只用在可以丟的角色上。

## 4. 2026-12-14 實測

- ro_server：`<work>\itemfx` 的 Release 複本，埠 7980–7982，資料庫 `ro_itemfx`（自建，帳號 skilltest1、skilltest2）。`item_use_case.py --blvl 40`，7 項都通過，每項都記到正確的特效 ID，狀態 `scheduled`。截圖看得到紅、橙、黃、白、藍五色的光，覺醒藥水是綠光，STR 料理的光比較淡。
- docker rAthena：同一支腳本、skilltest1，7 項都通過，封包順序同 §1.2。跑完已 `@heal`，角色放回 prontera 156,191。
- 打死波利：§2.1 和 §2.3 的前後對照截圖在 `<work>\itemfx\run1\b11`（修正前，ro_server）、`ra1\c`（修正前，rAthena）、`run2\b1` 和 `ra2\c`（修正後）。
- `ctest` 106 項通過（1 項照舊略過），`--list-modules` 與 `--list-handlers` 檢查通過，client 已裝到 `dist/`。
