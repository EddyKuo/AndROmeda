# 261 Client Game API 設計與實作契約

2026-12-23 · v1 已實作（方案 B：本機 IPC 外部外掛架構），程式在 `ro_client/src/game_api/` 與 `ro_client/src/plugins/` · 供 [262 外掛平台](262-client-plugin-platform.md)、[263 自動遊玩外掛](263-client-agent.md)、[264 職業策略](264-agent-job-profiles.md)、[265 YAML 可修改設定檔](265-agent-control-files.md) 與 [214 MCP](../21-client/214-mcp-control.md) 共用。

## 1. 架構決策

為避免每次調整 Agent 決策、職業打法或設定檔解析器都要修改並重編 `ro_client`，系統採**「Client 內建薄宿主與語意化 Game API ＋ 獨立外部外掛程序（Out-of-Process Plugin，方案 B）」**：

1. **`ro_client` 端以版本化介面封裝**：在 C++ 主迴圈內整理唯讀快照、事件游標、地形尋路／射線查詢、輸入來源仲裁與操作票據追蹤，並擴充既有 [ro_client/src/control/](../../../ro_client/src/control/control_server.hpp) 的 `127.0.0.1` 本機 Loopback NDJSON Socket 為多連線 **Plugin IPC**。`ro_client` 本體**不包含**任何 Agent 決策程式碼，也**不引入** YAML 解析器等外掛專屬相依。
2. **Agent 與其他外掛作為獨立子程序連入**：`ro-agent`、DPS 統計等外掛是獨立於 `ro_client` 之外的可執行檔，透過本機 IPC 訂閱增量快照與事件、呼叫語意化操作（如 `move_to`、`cast_unit`、`use_item`，而非模擬滑鼠點擊像素），並推送宣告式面板資料由 `ro_client` 代繪。程序故障時，宿主須撤銷控制與待派動作，實際延遲依 [266 §12](266-plugin-ipc-protocol.md) 量測。
3. **伺服器協定路徑不變**：`ro_client` 維持既有 rAthena 標準封包路徑，連到 rAthena 或自研 `ro_server` 皆走同一套 `Online` 出口。C# `RoServer.GameApi` 留在伺服器內執行權威規則與交易，兩端無須共用執行期或資料庫。

本文是動工前的設計，保留各項取捨的理由。實際的方法名稱、欄位、事件與錯誤碼以 [266 §13～§15](266-plugin-ipc-protocol.md) 和程式為準；和下文不同時，看 266。程式直接放在 `ro_client/src/game_api/`，沒有分成下文列的子資料夾。

```mermaid
flowchart TD
  U["玩家實體鍵鼠"] --> C["ro_client 控制權與來源仲裁"]
  B["外部 Agent 程序 (ro-agent)<br/>讀取 YAML 設定檔"] <-->|"127.0.0.1 NDJSON IPC"| H["ro_client Plugin IPC 宿主<br/>(多連線 Token / 權限 / 代繪 UI)"]
  X["其他唯讀外掛程序<br/>(DPS / 掉落紀錄)"] <-->|"127.0.0.1 NDJSON IPC"| H
  M["Client MCP (ro_client_mcp.py)"] <-->|"既有 --control"| H
  H --> C
  C --> A["本機前提驗證與票據追蹤"]
  A --> O["Online / GPS"]
  O <--> P["ro_core 標準封包"]
  P <--> R["rAthena 或自研 ro_server"]
  R --> S["伺服器權威規則 / RoServer.GameApi"]
  O --> Q["增量快照區段與事件流"]
  Q --> H
```

| 責任 | Server Game API | Client Game API（`ro_client` 宿主側） | 外部外掛程序（如 `ro-agent`） |
| --- | --- | --- | --- |
| 真實狀態 | 管理權威世界與交易 | 回報本機已觀察資料，標註已知、過期與未知 | 讀取授權快照投影，維護任務記憶與策略狀態 |
| 動作 | 執行規則並決定是否成立 | 驗證本機前提與控制權，經 `Online` 送包並追蹤票據 | 解析人類編輯的 `.yaml` 規則，提交語意化 `Intent` |
| 失敗隔離 | 拒絕、取消或依交易回滾 | 記錄本機／伺服器拒絕或結果不明；外掛斷線立即撤銷租約 | 程序崩潰或重啟不影響 Client 畫面，重連後對帳續作 |
| 擴充成本 | 伺服器內容、GM、伺服器外掛 | **穩定核心、按能力擴充**，不隨個別外掛邏輯變動而重編 | **獨立建置與熱重啟**，不限語言（C++／C#／Python） |

## 2. `ro_client` 程式邊界與主迴圈接線

依 [212 原始碼配置](../21-client/212-source-layout.md)，`ro_client` 內部僅新增薄宿主與轉接層，不放入 `src/agent/`：

- `ro_client/src/game_api/`（原本的分法，實際上檔案都放在同一層）：`contracts/`（值型別與協定版本）、`snapshot/`（分區修訂號與增量序列化）、`actions/`（控制權仲裁、前提驗證、票據追蹤）、`events/`（事件分送）、`capabilities/`（能力與名稱查表）及 `adapters/`（`Online`／`World`／`Gps` 轉接）。
- `ro_client/src/plugins/`：讀取外掛目錄 `plugin.json` 清單、管理外部子程序生命週期、擴充 `src/control/` 為多連線 `PluginIpcServer`，以及單一宣告式 `PluginUiModule`（詳見 [262 §1～§2](262-client-plugin-platform.md)）。
- `app/client_game_api.cpp`：`PluginIpcServer`、`SessionLedger` 與世代分配器提升至 [main.cpp](../../../ro_client/src/app/main.cpp#L54) 外層迴圈常駐，**跨「登入／選服／PIN／選角／創角（[login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L1506)，`scene: "login"`）」與「進入地圖後的 `ClientApp`（`scene: "map"`）」維持同一條 TCP IPC 連線不斷開**（改良既有 [client_run.cpp](../../../ro_client/src/app/client_run.cpp#L234-L249) 進圖時關閉 `login_control` 重開 Socket 的做法）。`ro_core` 維持檔案格式、地形與封包編解碼。

[ClientApp](../../../ro_client/src/app/client_app.cpp) 先更新連線與遊戲狀態，既有 [run_control](../21-client/214-mcp-control.md) 在 `handle_events` 之前處理單一控制連線。整合時依下列順序一次性調整主迴圈：

1. **接收網路更新與核對上幀票據**：將遊戲事件加上接收序號，核對在途票據。既有 `run_gps()`、待放地面技與夥伴 AI 的續送出口統一納入控制權檢查。
2. **區分實體玩家輸入與外部注入輸入**：既有 [client_control.cpp](../../../ro_client/src/app/client_control.cpp) 會把 MCP 鍵鼠操作推入 SDL 佇列，[handle_events](../../../ro_client/src/app/client_events.cpp#L37) 用 `SDL_PollEvent` 取出時無法單靠按鍵內容分辨來源。提案為 MCP 與 UI 測試各用宿主登記的 SDL 自訂事件，攜帶一次性索引指向宿主擁有的輸入副本、來源、租約與世代；取出後核對並沿用共用輸入處理函式，過期事件丟棄。一般實體鍵鼠與無法辨識的遊戲操作永遠優先交給玩家，當幀立即遞增 `controlEpoch` 撤銷外掛控制租約，並向已連線外掛推送 `ControlChanged` 事件。
3. **收攏延後命令與長按續走**：[ClientApp::frame](../../../ro_client/src/app/client_app.cpp) 在 `handle_events` 後還有 `send_window_commands()`。視窗點擊時保存來源，商店、倉庫及快捷列等延後命令在實際送出前再驗世代。按住滑鼠移動的 [mouse_walk](../../../ro_client/src/app/mouse_walk.hpp) 每次續走沿用按下時的來源，直到放開、失焦或取消。將更新後段的 `update_companions()` 拆出行動候選，在統一派送前仲裁，繪圖後不得另送未受控封包。
4. **批次處理 IPC 佇列與非阻塞派送**：socket 執行緒負責收送 NDJSON 與驗證每條連線的 `pluginToken`，透過每個外掛獨立的有界佇列與主執行緒交換資料（解除既有 [control_server.hpp](../../../ro_client/src/control/control_server.hpp#L30) 單一連線與每幀 `take()` 僅取 1 筆的限制）。主執行緒每幀按固定時間與筆數預算處理查詢與最多 1 筆新動作提交，重新核對世代、權限、資源與期限後交給 `Online` 轉接層；絕不阻塞等待外部外掛程序回應。

### 2.1 事件游標、增量快照與無訂閱零成本

既有 [control::EventLog](../../../ro_client/src/control/control_events.hpp#L50) 預設保留 4096 筆，`control_state()` 與輸入回覆使用 `event_seq`。保留既有 MCP 游標和 `wait_event` 語意。共用事件在 `EventLog::add` 成功時只分配一次序號，`GameEvent` 帶可空的 `controlSeq` 對應該筆 `event_seq`。內部專用事件、未開 MCP 的事件及依外掛讀權遮蔽後的訂閱流不保證一對一，外掛以 `GameEvent.sequence` 追蹤順序，僅在環形緩衝區實際覆寫時回報 `gap`。跨 `ClientApp` 另用 `sessionEpoch` 區分游標。

**零閒置成本與增量傳輸**：
- 沒有任何已連線外掛或 MCP 訂閱時，不掃描背包、可見單位或地上物，也不序列化任何 JSON；保留 `online->control_log` 的空指標快路徑。
- 依訂閱分區與修訂號傳輸。只在同一角色、地圖、權限及有效基準下用增量。缺口、移除、分頁與重新同步以 [266 §4～5](266-plugin-ipc-protocol.md) 為準。小型增量數 KB 與本機往返低於 0.3 ms 是評估目標，等待事件的時間另計，量測結果見 [284 §7.1](../28-agent-testing/284-agent-live-results.md#71-效能)。

## 3. 20 個模組與首版範圍

下表為 Client Game API 暴露給外部外掛的語意契約。`A` 為第一批唯讀與查詢能力，`B` 為單圖練功操作，`C` 為後續跨圖、城鎮補給與隊伍專項。缺少能力或未授權時明確回傳 `Unsupported` 或 `Forbidden`（錯誤碼以 [266 §10](266-plugin-ipc-protocol.md) 為準）。

| 模組 | 批次 | 主要 IPC／API 能力與資料來源 |
| --- | --- | --- |
| Session & CharManage | A/C | 連線場景（`login`／`map`）、登入階段（`login`／`servers`／`pin_pad`／`chars`／`create`）、伺服器與角色槽清單、`sessionEpoch`、`mapEpoch`；選配支援全自動開局的登入、選服、PIN、選角與依規格創角（[char_manage_ui.hpp](../../../ro_client/src/login/char_manage_ui.hpp#L10) 人類 `0`／喵族 `4218`、髮型與髮色），**宿主硬性封鎖任何刪除角色接口** |
| Player | A | HP、SP、AP、經驗、等級、座標、朝向、負重、金錢與坐姿。未知上限禁止計算百分比 |
| World | A | 可見單位、地面掉落物、可見危險區與已知傳點，附 `mapEpoch` |
| Monster | A | 怪物種類、可見動作、靜態初始屬性與本機觀察到的交戰證據，不推定隱藏仇恨或精確重生 |
| Movement | B | `move_to` 對應公開 `Online::request_move(goal, hero)`；`set_sitting` 先核對目前坐姿再用 `toggle_sit` |
| Navigation | C | `navigate`、`cancel`、`progress` 委派 [Gps／Navigator](../../3-features/35-movement/351-gps.md)，獨占移動與服務對話 |
| Combat | B | `attack`、`stop_attack`、`current_target`。只停止本控制者發起的持續攻擊 |
| Skill | A/B | 已學清單、`can_cast`、冷卻、`cast_unit`、`cast_ground`，保留 `Online` 連技窗口與自動接近 |
| Status | A | 自身與可見狀態效果、剩餘時間（已知時）及禁止操作原因，區分獨立冷卻、共通後延遲與狀態限制 |
| Inventory | A/B | `list`、`count`、`use_item`、`pick_up`。以 `(sessionEpoch, bagRevision, slotIndex, fingerprint)` 防呆 |
| Equipment | C | `equipped`、`equip`、`ammo`、`broken`。核對武器、彈藥與換裝結果，保護穿戴／精煉／插卡裝 |
| Dialog | C | `talk`、`next`、`choose`、`number`、`text`、`close`，綁定 NPC 鍵與對話步驟序號 |
| Shop | C | `list`、`quote`、`buy`、`sell`。綁定店家、報價修訂、數量與單趟預算 |
| Storage | C | `contents`、`put`、`take`、`close`。辨識倉庫類型並核對雙邊數量變動 |
| Party | C | `roster`、`visible_members`、`leader`，隊員離開視野時標示位置未知 |
| Companion | C | 生命體、傭兵及寵物狀態，協調既有 `HomunAi` 模式、禁打名單與自動餵食 |
| Quest | C | 已接任務、可見擊殺／蒐集進度與完成證據，未知獎勵選項交還玩家 |
| Events | A | `poll_events`、`poll_tick`（長輪詢喚醒）、`sequence`、`gap`，依外掛讀權遮蔽未授權欄位 |
| Control | B | `acquire`、`heartbeat`、`pause`、`release`、`emergency_stop`，實體玩家在輸入處理當幀優先接管 |
| Capabilities | A | 查詢支援的方法、伺服器選項、`resolve_name`（中文名／Aegis 符號／ID 解析）與地形／射線查詢 |

## 4. 宿主內部 C++ 契約與本機 NDJSON IPC 協定映射

`ro_client` 內部以型別化 C++ 結構執行驗證與仲裁；外部外掛透過 `127.0.0.1` Loopback TCP 以「一行一筆 UTF-8 JSON（NDJSON）」呼叫對應方法，雙方不共享記憶體或 C++ ABI。

```cpp
// ro_client 宿主內部核心型別（ro::client::game_api）
struct Epoch {
    uint64_t generation, session, map, control, profile, access; // 266 §4
};
struct UnitKey {
    uint64_t session, map, first_seen;
    uint32_t unit_id;
};
struct TicketKey {
    uint64_t session, owner_generation, sequence;
};
enum class ActionState {
    Proposed, Queued, Approaching, Sent, Confirmed,
    Dispatched, NoOp, Rejected, Cancelled, TimedOut, Unknown
};
struct ActionTicket {
    TicketKey key;
    Epoch epoch;
    ActionState state;
    uint64_t created_ms, expires_ms;
    Reason reason;
};
```

**線上契約**由 [266 Plugin IPC 協定](266-plugin-ipc-protocol.md) 統一定義。唯一握手為 `plugin.hello`。外掛以 `api.poll_tick` 一次取得同一影格的事件、快照分區與票據，依 `operationId` 對帳。下表描述功能，不另定義線上欄位。

| 宿主端帶參數查詢（IPC `query.*`） | 回傳與權限／預算限制 |
| --- | --- |
| `query.resolve_name` | 一律用 requests 陣列，按 [266 §8](266-plugin-ipc-protocol.md) 分批查繁中、Aegis 或 ID。歧義回候選，查無名稱與角色未學分開處理 |
| `query.catalog`（`monsters`、`skills`、`items` 批次 ID） | 版本化靜態目錄資料（射程、目標型態、屬性、單重、插槽數）；不回傳未觀測的場上實例狀態 |
| `query.path`（`from`, `to`, `rules`, `maxNodes`）、`query.los`（`from`, `to`, `range`） | 直接在 `ro_client` 內呼叫 `ro_core` 的 `PathRules::rathena`、[skill_reach](../../../ro_client/src/skills/skill_reach.hpp) 與 `line_of_sight`，回傳分段路徑、步數成本、可穿射性或 `BudgetExceeded`；綁定 `mapEpoch`，外部 Agent 無須自己解析 GRF／GAT 地圖檔 |
| `query.shop_quote`（`shopKey`, `items`） | 依當前開啟商店報價試算總價與負重並附有效修訂，不送購買封包；需 `read.bag` 與商店視窗開啟 |

所有查詢、`action.check` 與 `action.submit` 均**先驗外掛授權再查內容**（例如未授予 `read.bag` 的外掛無法從拒絕理由反推背包內容）。每外掛每幀限制查詢次數、A* 展開節點數與最大 JSON 行長（請求預設 `64 KiB`，增量快照回應上限 `1 MiB`）。

**背包物品防呆指紋**：物品引用使用 `(sessionEpoch, bagRevision, slotIndex, fingerprint)`。指紋依 [InventoryItem](../../../ro_core/include/ro/protocol.hpp#L1574) 取 `item_id`、`type`、`refine`、`grade`、`cards`、有效 `options`、`bind_on_equip`、`damaged`、`identified` 與期限欄位計算。派送前若修訂、欄位索引或指紋已變即拒絕舊意圖；藥水等消耗品可由外掛重選合法堆疊，換裝與販售若有歧義一律停止。宿主在 `action.submit(shop.sell)` 層面另設**硬性安全攔截**：穿戴中、`refine > 0`、已插卡、具隨機詞條或鎖定標記的物品，即使外部外掛誤送販售請求，宿主也直接回傳 `Rejected(ProtectedItem)`。

## 5. 操作票據與事件結案

票據 ID 只在 `ro_client` 與外掛之間的本機 IPC 使用，不變更任何標準 RO 封包。[Online](../../../ro_client/src/net/online.hpp) 的 `void` 方法可能提前返回，也可能只啟動超距接近；轉接層必須在實際封包寫入點與伺服器回覆點更新票據，不能在方法呼叫返回時直接當作伺服器已接受。

| 票據狀態 | 進入與離開條件 |
| --- | --- |
| `Proposed → Queued` | `action.submit` 通過權限、租約、`Epoch`、資源與背包指紋檢查後排入本幀待派佇列，否則 `Rejected` |
| `Approaching` | `Online` 正在自動接近超距目標。期間追蹤位置進展，阻擋普通 `move_to` 意外清掉待放地面技或撿物 |
| `Sent` | 主請求封包已寫入傳輸層，等待相符的伺服器證據（接近途中送出的走路封包不算施法已送） |
| `Dispatched` | 僅用於協定無回覆的操作終態（如 [停止普攻鎖定](../../../ro_server/src/RoServer.Core/Battle/Combat.cs#L324)），代表本機已送出，不代表伺服器狀態 |
| `Confirmed`／`Rejected` | 取得明確成功證據或拒絕回覆（不能單憑頭上冒出傷害或補血數字推論扣藥或拾取成功） |
| `Cancelled` | 確定主請求尚未送出且已由外掛取消或因玩家接管撤銷 |
| `TimedOut`／`Unknown` | 逾時記錄 `TimedOut`；確認未送出者直接結案，已送出但結果不明者轉 `Unknown` 並寫入宿主 `SessionLedger` 待對帳 |

每種操作固定三種結案模式之一：`ServerAck`（等明確回覆封包）、`StateDelta`（等對應狀態變化，如伺服器座標抵達目標容許格）、`FireAndForget`（送出即 `Dispatched`，若本機原已處於目標狀態未送包則回 `NoOp`）。可能靜默失敗的施法、消耗品與商店／倉庫交易一律禁止使用 `FireAndForget`。

### 三個端到端 IPC 案例

1. **喝水（`inventory.use_item`）**：外部 `ro-agent` 從 `api.poll_tick` 見 HP 低於 `config.yaml` 門檻，核對無同類未決藥水票據後送出 `action.submit(use_item, slot, fingerprint)`。宿主驗證指紋相符後呼叫 `Online::use_item`，待收到使用回覆與背包扣量才標為 `Confirmed`（隊友幫忙補血使 HP 上升不會誤結案）。若逾時轉 `Unknown`，同類消耗暫時鎖定直到下次背包快照對帳完成。
2. **超距技能（`skill.cast_unit`／`cast_ground`）**：`ro-agent` 先以 `query.los` 確認距離與射線，或直接提交一次 `cast_unit` 交由 `Online` 自動接近（票據進入 `Approaching` → 進入射程送包轉 `Sent` → 見施放／扣 SP／冷卻證據轉 `Confirmed`）。若途中玩家按鍵走位接管，宿主立即取消 `Approaching` 並遞增 `controlEpoch`。
3. **交易中斷或 Agent 子程序重啟**：`action.submit(shop.buy)` 送出前，`ro_client` 宿主先將店家、物品、單價、數量與交易前金錢／背包數量寫入宿主記憶體的 `SessionLedger`。即使此時網路斷線、退回選角，甚至外部 `ro-agent` 程序崩潰重開，重新連上同一角色時 `plugin.hello` 會附帶該筆 `Unknown` 待對帳紀錄，核對金錢與背包差額無誤前禁止重買。

## 6. 相容性、測試與交付

執行期分開判斷三件事：`ro_client` 宿主是否已實作該 API、目標伺服器是否允許、角色當下狀態能否使用。標準模式連一般 rAthena 不需要任何 Server Game API 端點；自研便利功能依 [263 §13.1](263-client-agent.md) 按實際觀測啟用。IPC `protocolVersion` 與 RO `PACKETVER` 分開管理，連線前依 [106 版本矩陣](../../1-guide/106-version-matrix.md) 核對版本。

| 驗收層 | 方法與通過條件 |
| --- | --- |
| 宿主 IPC 與轉接測試 | 在 `ro_client/tests/` 以假傳輸層與模擬 Socket 客戶端測試：驗證多連線權限隔離、Token 拒絕、每幀預算上限、一次 `Intent` 最多送一次主封包、實體輸入當幀撤銷租約，以及子程序斷線零殘留 |
| 外掛純決策與 YAML 測試 | 在獨立的 `ro-agent` 測試集內餵入錄製好的 JSON 快照序列與 `.yaml` 設定檔，完全不需啟動 `ro_client` 或 OpenGL 視窗，即可高速驗證 20 條職業規則、選怪與保命決策逐幀一致 |
| 標準相容測試 | 關閉所有自研伺服器專屬旗標，實測移動、打怪、喝水、撿物與手動接管 |
| 雙端整合驗證 | 由 Server MCP 佈置怪物與血量情境、啟動外部 `ro-agent` 程序實跑，比對伺服器真值、背包扣量與宿主票據終態一致 |

[262 §7](262-client-plugin-platform.md) 的 P3 凍結 v1 核心訊息及單圖子集。後續新增轉接與能力仍需更新 Client，舊外掛可繼續使用原有子集。
