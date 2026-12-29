# ro_client/src/net

連上 map server 之後的狀態和封包處理。`Online`（`online.hpp`）是一次連線的全部狀態：角色、附近單位、地上物品、背包、技能、狀態、聊天，以及各功能模組的資料。

## 內容

### 連線狀態與分派

| 檔案 | 實作的功能 |
| --- | --- |
| `online.hpp`、`online.cpp` | `Online` 本體：每格的 `update()`、`handle()`，沒登記的封包交給模組的 `handle_unclaimed()`，以及 `apply_fx()` |
| `packet_dispatcher.hpp` | 封包 ID 對處理函式的表，重複登記會記進 `conflicts()` |
| `online_dispatch.hpp`、`online_dispatch.cpp` | 建立 `Online::dispatcher()`、彙整封包長度、`--list-handlers` 檢查 |
| `server_clock.*` | 推估伺服器時間，讓走到一半才看見的單位從正確位置接著走 |
| `login_channel.hpp` | 登入工作執行緒和畫面共用的 log 與 PIN 請求 |

### 封包處理

每個檔案處理一個主題；除了最後兩個，各有自己的 `register_*_handlers()`。

| 檔案 | 處理的內容 |
| --- | --- |
| `online_session.cpp` | 進入地圖伺服器、換地圖、對時、被拒絕或踢下線 |
| `online_units.cpp` | 單位出現、移動、停下、消失，普通攻擊、外觀、表情、復活，名字與血量，召喚物血條、影痕、全圖 BOSS 標記 |
| `online_character.cpp` | 主角的數值、能力值、狀態增減、HP／SP 回復、快捷列內容 |
| `online_localize.hpp`、`online_localize.cpp` | 把任務目標、副本、代理公會、系統信件裡的英文換成中文，在相關封包處理完後呼叫 |
| `online_items.cpp` | 地上物品、撿取與丟棄、背包清單、使用道具、穿脫裝備、裝箭 |
| `online_storage.cpp` | 手推車和倉庫的存取 |
| `online_vending.cpp` | 露天商店、收購商店、攤販搜尋 |
| `online_party.cpp` | 隊伍的建立、邀請、成員、位置、HP、隊伍聊天 |
| `online_guild.cpp` | 公會的資訊、成員、職位、公告、徽章、同盟與敵對、邀請與退出、公會技能、公會聊天 |
| `online_friends.cpp` | 好友清單、上下線、加好友邀請 |
| `online_chat.cpp` | 附近聊天、密語、系統訊息、聊天室 |
| `online_trade.cpp` | 玩家交易的請求、放入物品、確定、取消 |
| `online_skills.cpp` | 技能清單、詠唱、傷害與輔助技能、地面技能、中斷、冷卻、失敗訊息 |
| `online_npc.cpp` | NPC 對話、NPC 商店、NPC 音樂與圖片、小地圖標記 |
| `online_motion.cpp` | 攻擊、受擊、倒地動作的排程 |
| `online_control.cpp` | 把技能請求和結果寫進控制介面的事件紀錄 |

## 從哪裡開始看

`online.hpp` 的 `RO_ONLINE_HANDLER` 宣告 → `online_dispatch.cpp` 的 `dispatcher()`（13 組 `register_*_handlers()`）→ 想看的主題的 `online_*.cpp`。沒有登記的封包會依順序交給 `ClientModule`，見 `../app/client_module.hpp`。

## 怎麼修改

處理一個新封包：

1. 封包結構在 `protocol/packets.yaml` 的，改表後執行 `python tools/datagen/gen_packets.py`，不要手改 `ro/packets_gen.*`。
2. 在 `online.hpp` 用 `RO_ONLINE_HANDLER(on_zc_...)` 宣告，函式寫在對應的 `online_*.cpp`，並在該檔的 `register_*_handlers()` 登記。
3. 更新 `../../tests/packet_handlers_expected.txt`，跑 CTest `ro_packet_dispatch`、`ro_packet_lengths_builtin`。

封包欄位與長度以 rAthena 在 `PACKETVER` 20260219 的定義為準。新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。

```powershell
ctest --test-dir build -C Release -R "^ro_packet"
```

## 相關文件

- [253 ro_client 設計 §3.3、§4.2](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [213 封包表與產生的編解碼](../../../docs/2-dev/21-client/213-packet-table.md)
- [211 Client 開發指南 §4.1](../../../docs/2-dev/21-client/211-client-development.md)
- [106 Server／Client 版本對照表](../../../docs/1-guide/106-version-matrix.md)
