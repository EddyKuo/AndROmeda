# 263 RO Client 自動遊玩外掛設計與實作規格

各階段如何選技能、切換流派及覆寫預設行為，見 [264 職業成長打法與可設定戰鬥策略](264-agent-job-profiles.md)；人類可直接閱讀與修改的外部 YAML 設定檔規格與範本，見 [265 Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本](265-agent-control-files.md)。

`ro-agent` 是運行在 [262 Client 外掛平台](262-client-plugin-platform.md) 之上的**獨立外部外掛程序（方案 B：Out-of-Process Plugin）**。唯讀快照、事件、地形／名稱查詢、操作仲裁與票據由 `ro_client` 內建的 [261 Client Game API](261-client-game-api.md) 透過本機 `127.0.0.1` NDJSON IPC 統一提供。日常修改 Agent 邏輯或編輯 `.yaml` 設定檔皆**不需修改或重編 `ro_client`**。

2026-12-23 · 第一階段已實作（外部程序 Plugin ＋ YAML 設定檔），程式在 `ro_agent/src/ro_agent/behavior/` · 適用自研或明確允許自動遊玩的伺服器。

玩家選擇角色方案（`profile`）、地圖、目標與資源預算後，外掛可完成「準備 → 搜尋 → 接敵 → 戰鬥 → 拾取 → 整補 → 繼續或收隊」。第一個可交付版本要能在單張地圖完成一趟練功，玩家隨時能按鍵接管。第二個版本加入有機制的 MVP 戰，再擴充跨圖、城鎮與隊伍。

§1～§15 是動工前的設計，保留各項取捨的理由。現在做到哪裡、為什麼會停、有哪些限制，看 [§16](#16-目前的行為停止原因與已知限制) 和 [267](267-python-agent-implementation.md)；設定欄位看 [265](265-agent-control-files.md)。範例參數須按伺服器規則與職業校正。本文參考上游 [558 OpenKore](../../5-research/55-upstream/558-openkore/README.md)（`upstream/openkore/`）的分檔控制模型，將系統拆成**「`ro_client` 薄 IPC 宿主」＋「獨立外部 `ro-agent` 執行程序」＋「人類可讀可改的 YAML 設定檔（附 JSON Schema 防呆）」**（詳見 [265](265-agent-control-files.md)）。

## 1. 現有程式與接入位置

| `ro_client` 宿主既有入口 | `ro_client` 薄宿主轉接方式（版本化封裝，供外部 `ro-agent` 經 IPC 呼叫） |
| --- | --- |
| [ClientApp 主迴圈](../../../ro_client/src/app/client_app.cpp) 有 `update_session`、`update_online`、`run_control`、`handle_events` | 主迴圈在收到網路更新並完成實體輸入仲裁後，非阻塞處理 `PluginIpcServer` 佇列與更新增量快照。外部 `ro-agent` 透過 `api.poll_tick` 喚醒決策，送回的 `action.submit` 在派送前再驗場景、對話與 `controlEpoch` |
| [Online::request_move](../../../ro_client/src/net/online.hpp#L395)、`attack`、`stop_attack`、`use_skill`、`use_skill_ground`、`pick_up`、`use_item`、`skills` | 宿主轉接層只呼叫公開入口。`request_move(goal, hero)` 會清除撿物與待放地面技、必要時起身及停止普攻；私有 `move_to` 不對外暴露 |
| [ClientApp::run_gps](../../../ro_client/src/app/client_gps.cpp)、[Gps](../../../ro_client/src/windows/gps.cpp) 與 `Navigator` | 宿主將 [351 GPS](../../3-features/35-movement/351-gps.md) 封裝為 `Navigation` IPC 模組。移動、對話與付費傳送共用同一份控制租約 |
| [212 程式目錄](../21-client/212-source-layout.md) 的 `world`、`net`、`skills`、`windows`、`ui` | 宿主在主執行緒將角色、可見單位、背包與視窗狀態序列化為帶修訂號的唯讀分區快照；由單一 `PluginUiModule` 代繪 `ro-agent` 推送的宣告式面板與地面標記 |
| [214 MCP 控制](../21-client/214-mcp-control.md) 與 215 實作清單（未公開） | 擴充 `src/control/` 為多連線 `PluginIpcServer`（[262 §1](262-client-plugin-platform.md)）。`ro-agent` 以專屬 `pluginToken` 本機連線運作，不要求開啟外部 MCP 轉接器 |
| [259 測試工具](../25-programs/259-server-test-tools-design.md) 的 `ro_bot` | 保留其直接連 Server 的無頭壓測用途。`ro-agent` 是連在 `ro_client` 旁邊的玩家輔助外掛，另用錄製的 JSON 快照序列做純決策重播測試 |

先在宿主盤點所有人工操作入口及回應處理點。若使用條件寫死在 UI 按鈕內，先抽出共用檢查函式再掛上 `game_api` 轉接層。特別注意 `Online` 方法多回傳 `void`，轉接層不得在函式返回時直接標為伺服器已接受。

## 2. 獨立外掛專案結構與模組分工

`ro-agent` **不編入 `ro_client`**，而是放在獨立外掛專案目錄（安裝至 `dist/ro-agent/`），透過 `127.0.0.1` NDJSON IPC 與 `ro_client` 通訊。這帶來三個直接好處：
1. **分離交付**：既有能力範圍內可獨立更新策略與 YAML。新增觀測或操作仍需宿主轉接與版本協商。
2. **程序隔離與熱重啟**：開發時可用 [262 §4](262-client-plugin-platform.md) 的 Attach 模式。每次重連重新握手、同步快照並對帳，通過後才允許申請新租約。
3. **首版選用 Python**。依 [267 Python 實作與 Console](267-python-agent-implementation.md) 使用 asyncio、Textual 與 YAML。下列為原始碼及發布位置，協定仍允許其他語言實作。

```text
ro_agent/                              # repo 根目錄的 Python 專案
  src/ro_agent/                        # ipc、sources、engine、behavior、rules、config、ui、telemetry
  presets/、schemas/、tests/

dist/ro-agent/                         # 安裝結構，玩家的檔案也在裡面（265 §2.1）
  開始.cmd、設定.yaml                  # 設定.yaml 是全部的設定，包括方案和帳號
  範本/、紀錄/
  program/ro-agent/                    # 程式（ro_client 由 --plugin-dir 找到這裡）
    plugin.json                        # 外掛描述檔與權限清單（262 §2）
    ro_agent(.exe)                     # 獨立外掛執行檔
    schemas/                           # 供 VS Code 自動補全與紅線檢查的 JSON Schema
      settings.schema.json, plan.schema.json, config.schema.json, job.schema.json, monsters.schema.json,
      items.schema.json, encounter.schema.json
    presets/                           # 唯讀預設 YAML 範本（含完整繁中教學註解，見 265）
      control/    config.yaml, monsters.yaml, items.yaml, timeouts.yaml
      jobs/       20 條職業流派打法範本（*.yaml）
      encounters/ MVP 首領戰機制範本（*.yaml）
      profiles/   四個現成的方案（*.yaml）
```

```mermaid
flowchart LR
  subgraph Client["ro_client 宿主程序（穩定不常改）"]
    W["World / Online / GPS"] --> S["增量快照與事件"]
    P["玩家實體鍵鼠 / MCP"] --> A["控制權與票據仲裁"]
    A --> V["前提驗證與防誤賣護欄"]
    V --> W
    U["PluginUiModule"]
  end
  subgraph Agent["外部 ro-agent 程序（獨立開發與重啟）"]
    Y["人類編輯的 YAML<br/>config / jobs / monsters / items"] --> D["決策引擎與任務樹"]
    D --> T["重播紀錄與統計 (state/)"]
  end
  S -->|"api.poll_tick (NDJSON)"| D
  D -->|"action.submit (Intent)"| A
  D -->|"ui.update_panel / overlay"| U
```

`ro-agent` 決策核心只依賴 IPC 協定模型、YAML 設定模型與注入的單調時鐘。地圖可走格尋路與射線計算透過 IPC `query.path`／`query.los` 委由已載入 GAT 的 `ro_client` 宿主執行（避免外掛重複解包龐大的 GRF），回傳結果皆綁定 `mapEpoch`。

## 3. 宿主、載入與控制權

| 狀態 | 進入與退出條件 |
| --- | --- |
| Disabled | 未建置、未授權或關閉。沒有訂閱、排程或操作 |
| Ready | 已登入、資料齊備、設定驗證通過。顯示預計活動區、技能與預算，等待玩家開始 |
| Running | 可提出一般任務操作。觀察模式在所有狀態下都只記錄建議，不控制 GPS、夥伴或角色 |
| Paused | 人工接管、未知對話、切圖或目標資料失效。清除尚未送出的動作，保留統計 |
| Recovering | 只允許已核准的脫困、撤退或復活流程。耗盡重試額度即暫停 |
| Stopping | 禁止新任務，取消計時器、路徑及訂閱，結束自己發起的持續攻擊，再回 Ready |
| Faulted | 設定不相容、重複錯誤或狀態矛盾。交回控制權，保留最近決策，需明確重置 |

控制權順序為緊急停止、玩家、已取得控制權的 MCP、Agent。每次換手遞增 controlEpoch。人工移動、攻擊、技能、道具或 NPC 互動在派送前先撤銷 Agent 權限，當幀不得追加動作。相機旋轉與查詢面板不打斷。聊天輸入期間停送新操作。區分 MCP 注入與實體輸入，無法辨識來源時一律讓出。手動接管後預設等待玩家按繼續。

停止時只取消自己的操作。已送出的藥水或交易不能撤回，遲到的回覆仍更新宿主世界與 `SessionLedger` 帳本，不能喚醒舊任務。移動若沒有可靠取消介面，面板顯示「已停派，等待目前移動結束」。不要在玩家剛選新目標後補發停止攻擊。

**獨立程序與熱替換（方案 B）。** `ro_client` 依 [262 §2～§4](262-client-plugin-platform.md) 掃描外掛資料夾的 `ro-agent/plugin.json`，以單次 `pluginToken` 啟動外部 `ro_agent` 子程序（或於開發模式 `--plugin-attach` 等待 IDE 內的 `ro_agent` 連入）。雙方僅交換 UTF-8 NDJSON 訊息，零跨模組記憶體共用。日常修改 `.yaml` 設定檔透過 `/agent reload` 在 `ro-agent` 程序內秒級熱重載；修改 `ro-agent` 程式碼重編後，透過 `/plugin restart ro-agent` 在不關閉 `ro_client`、不重登角色的情況下熱重啟外掛程序。

### 3.1 既有自動操作的仲裁

- [client_update.cpp](../../../ro_client/src/app/client_update.cpp#L1098) 在更新時呼叫 run_gps()，早於本幀 agent_tick。故須在 GPS 命令出口也檢查導航擁有者與 controlEpoch。啟動時若手動 /gps 正在走，預設拒絕啟動並提供停止 GPS 的選項。手動 /gps 接管則暫停 Agent。委派 GPS 時只有它能推進移動、對話及付款。若要求人工輸入當幀優先，必須將自動命令暫存至 handle_events 後統一派送，單靠事後暫停無法撤回已送封包。
- [ClientApp](../../../ro_client/src/app/client_app.cpp) 還會執行 update_companions()。[HomunAi](../../../ro_client/src/skills/homun_ai.hpp) 的 aggressive_reach 為以夥伴為中心的 32 格。生命體及傭兵各自保存原本模式，代理期間在目標出口共用禁打與歸屬規則。撤退時停止主動接敵，無法過濾則要求改為 off 或拒絕啟動。停用後只還原由 Agent 改過且玩家未再變動的設定。生命體、寵物餵食分開核對飢餓、飼料及已啟用的自動餵食，訊號不足只提醒。傭兵死亡或到期立即移除相關任務。
- 重連或重新登入重建 Online 時先使舊 sessionEpoch 失效，丟棄舊指標、路徑與待送操作。重新綁定後核對角色、背包、技能及未決交易，再繼續。Client 的自動重連不代表 Agent 自動續跑，要看 `safety.keep_going` 和 `safety.login_again`（§16.1）。

## 4. 觀測、事件與操作契約

每次決策讀取同一份 Snapshot。識別碼以 sessionEpoch、mapEpoch、unitId、首次出現序號組合，防止切圖或 ID 重用後攻擊錯誤對象。每個可缺省欄位附來源、觀測時間與有效性，未知 HP 不得視為 0，未知冷卻也不得視為可用。

| 區塊 | 最少欄位 |
| --- | --- |
| Session | 角色、地圖、世代、連線狀態、單調時間、快照序號、控制權、阻擋中的視窗 |
| Self | 位置、朝向、存活、HP/SP 與上限、重量、金錢、Base／Job 等級與經驗、移動與詠唱狀態 |
| VisibleUnits | 單位鍵、種類、位置、上次看見、可觀察的目標與動作、隊伍關係、可見血量與狀態 |
| Bag | 背包修訂號、欄位索引、物品 ID、數量、重量、裝備、鎖定、綁定、精煉與卡片資訊 |
| Skills | 技能 ID、已學等級、作用型態、已知射程、消耗、前置狀態、技能與共用冷卻 |
| Terrain | 可走格、已知障礙、傳送點、禁入區、觀察到的危險範圍與有效期限 |
| Task | 目標、路線、上次進展、未決操作、資源預留、失敗次數、暫時略過名單 |

宿主將遊戲更新正規化成 MapChanged、UnitSeen、UnitLost、DamageObserved、CastStarted、CastEnded、StatusChanged、BagChanged、LootGone、DialogOpened、Death、Disconnected 等事件。這些名稱是內部提案，並非既有封包名稱。事件帶單調序號，先套用事件再產生快照。若事件缺漏，重建快照並將未能確認的結果標為 Unknown。

```python
# 摘自 ro_agent/src/ro_agent/engine/types.py 與 ports.py
@dataclass(frozen=True, slots=True)
class Intent:
    kind: ActionKind           # move_to, attack, cast_unit, cast_ground, use_item, pick_up ...
    args: dict[str, JsonValue]
    priority: Priority
    label: str                 # 畫面文字，例如「白色藥水 × 1」
    reason: str                # 附數字的原因
    epochs: Epochs             # generation, session, map, control, profile, access
    ttl_ms: int = 500
    source: SourceRef | None = None  # 命中的 YAML 檔名與行號
    cost: dict[str, int] = field(default_factory=dict)

class Planner(Protocol):
    def plan(self, context: PlanContext) -> Decision: ...
    def reset(self, reason: str) -> None: ...
```

### 4.1 派送與結果核對

每幀更新人工接管與回覆。一般決策先以 100 ms 一次為起點，死亡、斷線、危險提示與手動停止立即處理。使用單調時鐘，卡頓後不補送累積指令。第一版每次最多派一個新操作，持續攻擊與走路以觀測狀態追蹤，避免每次 tick 重發。

| 意圖 | Online 轉接 | 成功依據 | 失敗與不確定結果 |
| --- | --- | --- | --- |
| Move | request_move(goal, hero) | 伺服器位置抵達當段容許格才繼續 | 無進展先重讀位置，再局部改道 |
| Attack／Stop | attack／stop_attack | 攻擊看對應目標的動作，停止鎖定只記 Dispatched | 目標消失先取消，不能推定擊殺或因沒有停止回覆就重送 |
| CastUnit／CastCell | use_skill／use_skill_ground | 對應技能的施放、命中或效果回覆 | 分辨未學、距離、冷卻、資源不足、詠唱中斷 |
| UseItem | use_item | 對應使用回覆或核對物品數量異動 | HP 上升也可能來自隊友。回覆不明時鎖住該次消耗並重新對帳 |
| PickUp | pick_up | 取得回覆或相符的背包增加 | 地上物消失可能被他人取得，不能直接記收入 |
| Equip／Ammo | equip(index) | 指定裝備欄已穿上對應實例，彈藥類型及數量符合 | 換武器、耗盡或背包重排即重查。只消耗不裝備的材料走庫存檢查 |
| Sit／Stand | toggle_sit(hero)，必要時由 Online 內部起身 | 觀測坐姿已達目標 | toggle 不是冪等操作，未確認前禁止再切一次 |
| Talk／Dialog | talk、dialog_next／choose／number／text／close | 核對 NPC、步驟及下一頁、結束或切圖 | 對話改變就暫停，GPS 擁有對話時不得插入 |
| Shop | shop_choose、shop_buy、shop_sell | 交易結果與背包、金錢差額一致 | 未知結果先對帳，不重送 |
| Storage | storage_put、storage_take、storage_close | 倉庫與背包雙邊變動或關閉確認 | 資料未收齊、種類不符或索引過期即停止 |

**自動接近只交給一方。** [Online 技能入口](../../../ro_client/src/net/online.hpp#L1215) 已處理超距走位。單體技走自己的接近與送技流程，地面技可保留 pending_ground_，撿物另有 pickup_。不要一律假設存在同一個待施法欄位。宿主送出一次後進入 Approaching，期間禁止普通 Move、Attack 或第二個技能覆蓋原請求。地面技讀 ground_skill_pending()，其他動作在 Phase 0 補唯讀進度與取消入口。若需自行選安全站位，先完成移動再提交技能。目標失效、接管或撤退時取消舊請求，含 [Online 更新](../../../ro_client/src/net/online.cpp) 會續送的動作。超距可能無失敗回覆，分開設定接近進度與施法確認期限，超時核對位置、消耗和狀態後才決定下一步。

票據狀態及三種結案方式以 [261 §5](261-client-game-api.md) 為準。派送前核對世代、目標、角色狀態、TTL、背包修訂與欄位指紋。內部 id 只用於本機追蹤。協定沒有關聯 ID 時，同類消耗只留一筆未決操作，依角色、物品、數量及回覆順序比對。購買、販售、領獎與傳送付款逾時後先對帳，無法確認就暫停，禁止盲目重送。

## 5. 決策、任務與擬人操作

硬性限制先於評分。先判斷能否操作，再由任務樹決定當下步驟，用評分選擇同類目標，最後由狀態機等待動作結果。第一版不需要腳本 VM 或語言模型。

```text
每次更新
  取得輸入來源，處理停止、換圖、斷線及失效世代
  核對已送出的操作，更新資源預留與任務進度
  若沒有控制權或資料不完整，記錄原因並返回
  若死亡，依復活策略處理，禁止其他操作
  若有即將命中的可見危險，評估閃避或保命
  若血量危急，選擇可生效的回復方式或撤退
  若正在施放或等待交易，僅允許合法中斷
  若達到停機或補給門檻，結束接敵並安全撤離
  否則執行目前任務的一步
  驗證候選操作，記錄選擇及拒絕原因，再交由宿主仲裁
```

**像玩家的判斷方式。** 只根據玩家可見的怪物、技能提示、隊伍資訊與已探索路線決策。怪物離開視野後最多走到最後看見的位置查看一次。看不到王的血量時用已觀察技能辨識階段，沒有證據就維持未知。視野外的怪物不列入即時威脅計算。使用穩定目標、保留退路、合理等待動作完成及分工來呈現不同玩法。禁止讀取伺服器隱藏狀態或假裝知道下一次隨機結果。

**注意力與節奏。** 同一時間維持一個主要目的。近戰先靠近再攻擊，弓手先找射線與退路，法師在安全位置才開始長詠唱，補師保留緊急治療資源。一般轉火要求新目標分數高出原目標 15 分且持續兩次觀測。原目標死亡、失效或隊友遭受立即威脅可直接改選。個性由風險、資源、路線及隊伍偏好表達，不加入偽造輸入、規避偵測或自動回答驗證碼的功能。

## 6. 自動打怪與升級

### 6.1 練功計畫

玩家為每個練功區指定允許地圖、狩獵多邊形、禁入區、路點、怪物優先級、預期戰力、最低補給、撤退點與備用區。目標可設 Base／Job 等級、指定怪物數、任務材料、時間或藥費上限。多個停止上限取最先達到者。未知經驗表時只用已確認的等級與經驗差，不跨級猜算。

0. **進場與自動創角（選配 `--launch` 全自動開局）**　在 `scene: "login"` 核對目標角色是否已存在；若不存在且 `character.create_if_missing: true` 並獲 `act.char.create` 授權，依設定種族（人類初學者 `0`／喵族召喚師 `4218`）、性別與髮型髮色建立新角色（遇重名依 `fallback_names` 嘗試，無空槽或全重名則暫停通知，絕不刪除既有角色）後選角進圖。剛創角尚在初學者階段時，`jobs/*.yaml` 內尚未學會的一轉以上技能自動休眠，先以普攻與基礎補品開局，待轉職後同一份職業策略檔內的技能即自動解鎖生效。
1. **整備**　確認地圖、裝備、彈藥、技能、負重與回城手段。缺必要條件時列清單，不離城。
2. **巡邏**　依可達路點輪替，優先前往最近未探索且安全的路段。長時間無目標先換區，超過搜尋預算即回報。
3. **接敵**　排除禁打、死亡、友方、不可達、超出活動半徑及已被其他隊伍接戰的單位。歸屬不明時依保守規則略過。遭攻擊時可依設定自保。
4. **交戰**　估算可承受敵數與逃生空間。先處理直接威脅，避免追擊穿越危險區。連續無命中時檢查射線、距離、抗性及彈藥。
5. **收尾**　確認擊殺歸屬、經驗及掉落，先檢查周圍再撿物。無明確歸屬時只記觀察到的死亡。
6. **升級**　等能力值與上限刷新後重算比例。達目標則收隊。自動配點預設停用，若開放需明列逐級計畫、先決條件及逐筆確認，不會自行洗點。只有玩家在 `job_change` 寫了要轉的職業，才會自動去轉職（[265 §5.8](265-agent-control-files.md)）。

**接戰證據。** 不假設可取得魔物的即時 target_id。仿照 HomunAi::on_hit，記錄近期可見攻擊與技能事件的來源、受擊者、隊伍關係及時間。敵我雙向傷害是強證據，接近方向僅是弱證據。其他隊伍正在交戰或歸屬不明時略過，單位消失、過期或換圖就移除紀錄。不得把治療與範圍擦傷直接視為鎖定。

**屬性與雷達。** [mob_elements](../../../ro_client/src/world/mob_elements.hpp) 只提供靜態初始屬性與等級。資料缺漏、轉屬性或觀察衝突時降為未知。[boss_radar](../../../ro_client/src/ui/boss_radar.hpp) 的伺服器標記預設不供 Agent 使用。雙方明確允許時僅供搜尋路線參考，攻擊仍須視野內的有效單位。

### 6.2 選怪與換區範例

先做硬性過濾，再將偏好、威脅、路程與引怪風險正規化至 0～1。起始分數為 40 × 偏好 + 30 × 對本隊威脅 + 15 × 任務需求 + 15 × 可快速擊倒程度 − 25 × 路程成本 − 35 × 額外引怪風險。先用距離估算，僅對前幾名計算實際路徑。平手保留目前目標，再按穩定單位鍵排序以利重播。

換區需同時滿足最短停留時間、備用路線可達與補給充足。以最近數段有效戰鬥時間的經驗、藥費、死亡及找怪時間比較。升級動畫、讀圖、補給與暫停另計，面板同時提供含補給的總效率。樣本不足不自動換區。

## 7. 喝水、保命與狀態管理

| 策略 | 起始條件示例 | 執行細節 |
| --- | --- | --- |
| 緊急 HP | HP ≤ 25% 或近期傷害顯示下一擊可能致死 | 選最快可用的合法回復。若已無安全窗口，優先脫離危險區並停止接新怪 |
| 一般 HP | HP ≤ 55%，回到 75% 退出補血狀態 | 依缺口、預估回復與價格挑選，保留應急藥。每次回覆後重新計算，不連續排一串 |
| SP | SP ≤ 20% 或低於保命技能預留 | 暫停非必要技能，安全時可坐下恢復。敵人接近先站起並確認狀態 |
| 解異常 | 可觀測且有對應解法 | 核對物品或技能是否可在該狀態使用，觀察解除後再決定下一步 |
| Buff | 確認缺少或剩餘時間小於施放時間加安全餘裕 | 未知到期時間時等待圖示消失或明確結果。同類效果按優先級覆蓋 |

以實際 HP 上限計算比例，上限為零或未知時禁止除法並停止危險任務。將物品共用延遲、技能獨立冷卻與詠唱後延遲分開追蹤。喝水後若同時承受傷害，背包扣量與使用結果仍要入帳。藥水用盡、超出藥費或無法解除致命狀態時改走撤退策略。

### 7.1 操作限制與逃生順序

每次重新評估能否移動、普攻、施法、用物及換裝。伺服器規則只供建立版本設定，Client 未必能直接讀到所有狀態。

| 條件 | 處置 |
| --- | --- |
| all_riding(self()) | 區分商城坐騎、職業坐騎、騎狼與機甲。商城坐騎先阻擋戰鬥，僅在允許且確認道具對應時用韁繩（候選 12622）一次，等狀態解除 |
| 禁用物品或混亂 | 依 [ItemUsePort](../../../ro_server/src/RoServer.Core/Items/ItemUsePort.cs#L110) 的 NoConsumeItem 及版本狀態表判斷。禁用時連藥、翅膀與解藥都不排。混亂時停止精確追路，僅使用已確認有效的解除方式，不能假定綠水能解所有狀態 |
| 損壞或脫裝 | 核對武器欄、物品種類與損壞標記，停用依賴該裝備的技能。脫武期間禁止重穿，解除後再換備品，無備品則回修 |
| 共通後延遲 | Online::cooldowns 之外另建全域可施放時間，優先使用可確認的後延遲訊號。未確認 SC_POSTDELAY 是否可讀時以施放紀錄及保守等待處理，分開計算連技例外 |

受擊硬直、被圍或無安全路徑時，不反覆要求走路。先選可生效的防護或回復，再按任務選 escapeRandom（蒼蠅翅膀 601 或 AL_TELEPORT 的隨機選項）或 returnSave（蝴蝶翅膀 602 或可用的回存點選項）。逐項核對道具、技能等級、SP、選單、冷卻、禁用狀態、地圖及副本限制。依 [ScriptUnits.Actions](../../../ro_server/src/RoServer.Core/Units/ScriptUnits.Actions.cs#L287) 區分 NoTeleport、NoReturn 與個別腳本，不能共用單一旗標。未知限制不當成保證可用，拒絕後不連發。隨機傳送可能仍在同圖，依位置重置或傳送結果清除舊目標；回城需確認實際落點。消耗不明時先對帳。

## 8. 自動技能、連技與裝備

每條技能規則需指定技能 ID、等級、施放對象、自身條件、敵方條件、最少命中數、必須保留的 SP、消耗材料、失敗後備動作及可中斷性。資料以角色已學清單和伺服器回覆為準。設定要求的等級超過已學等級時，預設拒絕該規則並提示。

| 類型 | 選擇方式 | 常見失敗處理 |
| --- | --- | --- |
| 自身／友方 | 確認存活、距離、隊伍、效果是否可疊加 | 目標離隊即取消，缺 SP 保留救命額度 |
| 指向攻擊 | 射程、可見性、抗性證據、預期傷害與耗魔 | 超距離先移動，免疫則切換經允許的替代技能 |
| 地面範圍 | 列舉可施放格，按命中敵人、禁打單位、落點安全及延遲評分 | 目標群散開即放棄，禁止對不可見區域盲放 |
| 連技 | 依已確認的前置技能與有效窗口推進 | 窗口過期回到一般循環，不補送過時指令 |
| 引導／長詠唱 | 比較完成前的可見危險與可承受傷害 | 僅在遊戲允許時中斷，否則等待結果並預備撤離 |

範例循環為「缺防禦 Buff 且安全 → 補 Buff；三隻以上可安全命中 → 範圍技；單體高威脅 → 主攻技；SP 不足 → 普攻或拉開」。不要讓規則重複插入普攻，破壞 Online 既有連技窗口。裝備切換以明確套裝及物品實例為準，確認卸裝限制、切換成功、彈藥及新射程後再施放。無法辨識同名裝備時暫停換裝。

## 9. MVP 與首領戰

每隻王配置 EncounterProfile，包含怪物種類、允許地圖、搜尋路線、開戰前檢查、角色分工、階段觸發、危險提示、應對技能、撤退條件及結束依據。怪物種類用於辨識，攻擊鎖定當前可見的單位鍵。不能用種類 ID 代替單位 ID。

| 階段 | 進入條件 | 動作及退出條件 |
| --- | --- | --- |
| 搜尋 | 玩家選擇王與區域 | 使用玩家提供的路線與可見公告。歷史擊殺時間只顯示估計範圍，搜尋逾時收隊 |
| 集合 | 已看見目標 | 檢查隊員、站位、退路、藥量、裝備與他隊接戰狀態。任何必要條件不符則等待或放棄 |
| 開戰 | 隊伍就緒 | 坦職接敵，輸出等待可觀察的目標穩定訊號，輔助留在可治療範圍 |
| 一般循環 | 目標有效 | 維持射程、持續輸出、觀察小怪與施法。保留指定保命技 |
| 機制處理 | 看見詠唱、地面提示、召喚或狀態變化 | 移出危險、清小怪、分散或集合。提示結束後重新定位，不沿用舊落點 |
| 撤退／重整 | 補給不足、隊友倒地、退路中斷或失去目標 | 停止追擊，前往安全集合點。超出重整次數即結束 |
| 結算 | 確認死亡與歸屬 | 記錄耗時、藥費、隊員死亡與可確認掉落。單純離開視野只進入重新搜尋 |

**範例機制（假想測試王）。** 王開始可見的圓形範圍詠唱時，取提示區外一圈可達格。淘汰穿越更早生效危險區的路徑，依到達時間、與隊友距離及後續輸出位置排序。剩餘窗口小於移動時間加延遲餘裕時，改用可用的防禦技能。若沒有可靠半徑或讀條，保守拉開並提示不確定。小怪鎖定補師時，副輸出轉火，坦職避免將王帶往後排。這些規則需以每個伺服器可見的實際提示建立，不能套用成所有王的固定時間表。

## 10. 移動、卡點與跨地圖

地圖內先復用 Client 現有可走格與移動規則。缺少策略查詢時新增 IPathQuery，回傳可達性、格子序列、代價與阻擋原因。以可攻擊的站位格作終點，近戰找鄰近格，遠程需保留射線與撤退方向。路徑成本加入危險格、擁擠、額外引怪與地圖邊界。對角線須符合實際通行規則。

卡點以伺服器確認位置和剩餘路徑判斷，排除詠唱、擊退、定身、負重與讀圖。連續無進展時依序重讀座標、改鄰格、重新尋路、短暫略過目標、回安全點。單一任務最多兩次重規劃，找不到安全路線就暫停。不得在失敗時無限重送 request_move。

**分段與射線。** 用 [PathRules::rathena](../../../ro_core/include/ro/gat.hpp) 規劃相容路徑，沿用 [GPS 分段](../../../ro_client/src/windows/gps.hpp) 每段最多 14 步，失敗縮至 7、3、1，再側移或重算。若伺服器上限更低取較小值。[MapInstance](../../../ro_server/src/RoServer.Core/World/MapInstance.cs#L245) 的 max_walk_path 預設 17，超過 14 步另有直線通行限制。按路徑步數切段，不能只看起終點距離。

依 [skill_reach::in_range](../../../ro_client/src/skills/skill_reach.hpp) 判斷技能距離，使用 max(0, int(sqrt(dx²+dy²) − 0.1))，射程 0 包含自身格與正交相鄰格，排除斜角。另補 has_line_of_sight，對齊 [Combat.BattleCheckRange 與 PathSearchLong](../../../ro_server/src/RoServer.Core/Battle/Combat.cs#L69) 的短距離、端點與逐格規則。[GatTile::walkable](../../../ro_core/src/gat.cpp#L41) 與 [CellShootable](../../../ro_server/src/RoServer.Core/Data/MapCache.cs#L62) 不同。靜態地形 1 阻射，5 不可走但可穿射，另計可觀察的動態障礙。遠攻前分別檢查站位可達、射程及射線。

**跨圖委派。** 由 Gps／Navigator 規劃步行傳點、卡普拉、船班、伊甸園與飛空艇服務，沿用選單比對、失效連結排除與重算。普通追擊、撿物和撤步的整條路徑避開已知 Warp NPC 觸發範圍，只有當前導航指定出口可例外。抵達後等待新地圖與角色位置，清掉舊路徑、目標和地面效果。付費結果不明時暫停重算並先對帳。非預期切圖停止自動折返。

## 11. 撿物、販售、存倉與補給

拾取規則依序套用掉落歸屬、禁撿清單、任務需求、剩餘格數、重量、行走危險與價值。物品名稱只供顯示，規則用 ID。稀有品不凌駕生存與歸屬限制。地上物消失、距離過遠或拾取失敗即重新評估，最多一次改位。

城鎮流程為停止接敵、脫戰、回城、確認地圖與 NPC、存倉、販售、購買、核對清單、返回原區。[WeightStatus](../../../ro_server/src/RoServer.Core/Status/WeightStatus.cs) 依 natural_heal_weight_rate 與 major_overweight_rate 判定，本專案預設 70%／90%。需自然回復時預設提前 5 個百分點回城（70 → 65，50 → 45），失去自然回復後不再坐等。純耗材流可設 75%，仍須低於重大超重線。回程後低於回城門檻至少 10 個百分點且物資足夠才離城。重大超重時停用依賴普攻或技能的計畫，另查可用道具及減重途徑。

拾取、購買與領倉前，以相同重量單位計算「現重＋未決增量＋單重 × 數量」。不得超過重大超重線減 1 個百分點（預設 89%），自然回復流另以回復線減 1 為上限。未知重量先略過，另查空格與堆疊限制。自動取得物品無法事前排除，需另留餘量並在入包後立即重算。

| 操作 | 保護規則 |
| --- | --- |
| 販售 | 預設關閉，僅允許明確 ID 與超過保留量的部分。裝備中、綁定、精煉、插卡、隨機屬性、任務物品及資訊不全者一律排除 |
| 購買 | 按目標存量減現有量計算，限制單價、單次總額、整趟預算、預留回程費及重量 |
| 存取倉庫 | 辨識倉庫種類與開啟狀態，每次異動核對背包及倉庫兩側。預設禁止公會倉庫 |
| 對話 | 依 NPC 身分、地圖與實際選項比對，選單變動就交給玩家。不得對未知對話連按確認 |

已實作的買法：第一家沒賣的，依 `town_service.more_shops` 去下一家。缺的東西加起來太重時，每一樣照比例少買。補血藥水買哪種、買幾瓶由程式算（[265 §5.13](265-agent-control-files.md#513-補血藥水自動選哪種買幾瓶)）。

沒鑑定的裝備在存倉和販售之前先鑑定，倉庫裡的也會分批拿出來做（[265 §5.14](265-agent-control-files.md#514-鑑定裝備)）。順序是買放大鏡、鑑定、存倉、取出倉庫裡沒鑑定的、買賣。每一步都有次數上限，做不下去就跳過，不會卡住整趟。箭筒當作裡面的彈藥計算，快用完時才打開（[265 §5.15](265-agent-control-files.md#515-箭筒)）。

弓箭手系存倉以後、買賣以前，先用材料做箭（`behavior/town/arrows.py` 決定做哪些，`fletching.py` 去做）。放技能後伺服器送來清單，選一樣就做一份，清單沒出現就再放一次，三次都沒有就改用買的（[265 §5.26](265-agent-control-files.md#526-itemscraft_arrows用材料做箭)）。

每筆操作記錄前後數量、角色、店家、價格與結果。斷線後只恢復已確認的任務檢查點，先對帳再繼續。第一版不自動進行玩家交易、郵件、商城或不可逆裝備處理。

## 12. 組隊、任務、死亡與例外

- **跟隨與分工**　指定可信隊長與角色。保持跟隨距離上下限，避免反覆前後走。隊長消失時回最後集合點，超時暫停。只接受隊伍狀態可驗證的指示。
- **輔助**　依隊友剩餘血量、近期受傷、距離及救援可行性排序。復活前確認區域安全、隊友仍倒地、技能可用與物資預算。隊員離開可見範圍時不可遠端假設位置。
- **任務**　以先決條件、NPC、對話條件、擊殺／蒐集目標、交付、完成證據及檢查點描述。獎勵選擇未設定時等待玩家。完成狀態不明時禁止重交。
- **死亡**　立即清除戰鬥與拾取目標。預設暫停。若明確允許回存點，確認復活與新位置後先在存檔點回血，再重新整備並出發（順序見 [265](265-agent-control-files.md)）。限制單趟死亡次數，連續死亡停止返回危險區。
- **斷線或驗證提示**　停止派送、保留紀錄。斷線會自己重新登入（`safety.login_again`，§16.1），要確認是同一個角色。驗證提示交還玩家。禁止在設定檔儲存密碼、PIN 或控制 token。

## 13. YAML 設定檔與策略擴充（參考 OpenKore 分檔模型）

為了讓使用者**不用背數字 ID、不用數欄位、不用改程式碼就能看懂並修改打法**，外部 `ro-agent` 程序採用**「OpenKore 分檔結構 ＋ 標準 YAML 具名語法 ＋ JSON Schema 編輯器自動補全」**（完整目錄、覆寫順序、Schema 與可直接複製的中文註解範本見 [265 Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本](265-agent-control-files.md)）。隨附的預設值照下表分檔，玩家的方案則是 `設定.yaml` 裡的一章：`config.yaml` 和 `jobs/*.yaml` 的欄位寫在最上層，其他檔案的內容寫在同名的 `monsters:`、`items:`、`routing:`、`timeouts:` 底下（[265 §2.3](265-agent-control-files.md)）。

| YAML 檔案 | 對應 OpenKore 概念 | 用途（玩家以 VS Code 或任意文字編輯器直接修改） |
| --- | --- | --- |
| `control/config.yaml` | `config.txt` | 主設定（`mode: observe\|active`、停機目標、練功地圖與路點、`recovery_items` 喝水、`sit_auto`、`teleport_auto`、`town_service` 回城門檻，並以 `includes: [jobs/<職業>.yaml]` 引入打法） |
| `jobs/*.yaml` | `config.txt` 技能區塊 | 20 條職業流派範本（`combat` 維距與彈藥、`buffs` 常駐狀態、`attack_skills` 範圍與單體技能、`combo_skills` 連段、`party_skills` 隊伍支援，陣列由上往下依序匹配） |
| `control/monsters.yaml` | `mon_control.txt`＋`priority.txt` | 具名設定每種怪的 `policy`（`ignore`／`retaliate`／`attack`／`aggressive_first`）、`teleport`（`on_sight` 撞見 MVP 秒飛）、`threat_weight` 圍毆權重與 `priority_order` 優先順序 |
| `control/items.yaml` | `pickupitems.txt`＋`items_control.txt` | 具名設定 `pickup` 撿物、`supplies` 隨身保留與自動買滿、`default_excess: store`（預設一律存倉不賣）與 `sell_whitelist` 賣店白名單 |
| `control/timeouts.yaml` | `timeouts.txt` | AI 節奏與卡點重試秒數。路線由客戶端決定，沒有對應 `routeweights.txt` 的檔案 |
| `設定.yaml` 的 `plans.<方案名>` | `plugins/profiles` | 玩家的方案，一個方案一章，只寫有改動的欄位，其餘沿用 `設定.yaml` 最上層和上面的預設值 |

```yaml
# yaml-language-server: $schema=../../schemas/config.schema.json
# config.yaml 最小可讀片段示意（12 大類可設定功能總表與完整範本見 265 §3、§5.1）
mode: observe
includes:
  - jobs/swordman_melee.yaml

goal:
  base_level: 30
  max_minutes: 45
  max_deaths: 1

lock_map:
  map: prt_fild08
  waypoints: [[155, 190], [165, 185]]
  max_hostiles: 2
  respect_other_parties: true

recovery_items:
  - item: 紅色藥水
    hp_below: 55%
    cooldown_sec: 0.5

town_service:
  enabled: false
  return_weight_pct: 65
  resume_weight_pct: 55
```

依 [265 §2、§6](265-agent-control-files.md) 合併與驗證設定。按 [266 §8](266-plugin-ipc-protocol.md) 分批解析名稱，區分未知名稱、尚未學習與缺少授權。若目標需要的功能無法使用，顯示阻擋原因，禁止默默略過必要的逃生或補給條件。由宿主確認換版後才派送新設定操作。

自訂規則只能透過 IPC 提交候選 `Intent`，不能繞過 `ro_client` 宿主的權限、硬性防誤賣護欄（穿戴中／精煉／插卡裝一律拒賣）、資源與控制租約檢查。

### 13.1 伺服器能力

standard 預設不依賴專屬服務。ro_server 預設檔只提供候選能力，仍按實際權限與觀測結果啟用。autoLoot 要區分未知、關閉、部分及完整，確認涵蓋的物品才略過地面拾取，不自動發送 @autoloot。twWarper 由 [南門免費傳送師](../../../ro_server/data/import/npc/README.md) 提供，驗證 NPC、當期選單及目的地後才加入 GPS 候選，不硬編地圖數量。[MaxStorage](../../../ro_server/conf/ro_server.json) 的 32767 是此設定檔上限，實際容量及清單以當次開倉資料為準。切服後清除全部能力快取。

## 14. 操作介面、統計與 MCP

日常修改打法與清單以「編輯外部 `.yaml` 設定檔（享 VS Code Schema 提示）＋一鍵重載（`/agent reload`）」為主，外部 `ro-agent` 透過宿主 IPC `ui.update_panel` 與 `ui.publish_overlay` 更新遊戲內宣告式面板，無須在 `ro_client` 內做複雜的 GUI 規則編輯器。面板頂端固定顯示模式、目前方案（`profile`）、角色、當前目標、控制權、「打開設定檔」與「重載設定」。HP 和 SP 不重複顯示，遊戲左上角的視窗就有，面板只留負重。開始前提供「只觀察（`mode: observe`）」預覽，直接指出下一步命中了哪個 `.yaml` 第幾行的規則及略過其他規則的原因。停止快捷鍵由宿主直接攔截。切換角色時不可沿用上一角色的執行狀態。

| 分頁 | 玩家能檢查與調整的內容 |
| --- | --- |
| 總覽 | 開始、暫停、繼續、緊急停止、單步預覽、目前任務、下一步、無法操作原因 |
| 地圖 | 畫巡邏區、禁入區、路點和撤退點，疊加可走範圍、射程、危險區與目前路線 |
| 戰鬥／MVP | 怪物清單、轉火門檻、技能規則排序、保留 SP、王的階段與隊伍分工 |
| 補給 | 藥水門檻、預算、保留清單、預計存取與販售明細、對帳異常 |
| 紀錄 | 最近決策、候選分數、被拒原因、未決操作、耗時、錯誤與可匯出的重播資料 |

每趟記錄初始與結束快照、有效遊玩時間、Base／Job 經驗、擊殺、死亡、藥耗、淨 Zeny、撿物、卡點及技能失敗原因。未知收入與估價分開。決策紀錄使用有界環形緩衝區，輸出 JSONL 時排除聊天、憑證與不必要的角色識別資訊。

建議新增 agent_status、agent_explain、agent_stats、agent_trace 唯讀工具，以及 agent_start、agent_pause、agent_resume、agent_stop、agent_set_goal 控制工具。沿用 [214](../21-client/214-mcp-control.md) 的認證與模式限制，observe 不可變更狀態，input 仍需本機允許。所有命令經主執行緒排隊，附 requestId、期限及預期角色。模型只能選擇核准目標，不能直接送封包、修改預算或繞過停止。MCP 斷線時依控制租約暫停，純本機任務不依賴 MCP。

## 15. 開發順序與驗收

Agent 交付階段 A0～A7 對應 [262 §7](262-client-plugin-platform.md)。P3 穩定單圖核心，P4 交付單圖流程，P6 補 Client 的導航與交易轉接，再整合 A4 的隊伍與 MVP 流程。

| 階段 | 實作與交付 | 完成條件 |
| --- | --- | --- |
| 0 | 盤點 `Online`／`World`／`UI` 可讀欄位與回覆，建立宿主增量快照、IPC `poll_tick` 及錄製器 | 外部測試程序能連上 IPC 觀察一次移動、普攻、受傷、用藥與拾取並錄成重播檔 |
| 1 | 宿主多連線 `PluginIpcServer`、子程序啟停／Attach 模式、控制租約、宣告式面板、緊急停止 | `--no-plugins` 時原 Client 行為不變；`observe` 零派送；實體按鍵當幀撤銷租約；強制殺掉 `ro-agent` 程序時 Client 零閃退零殘留 |
| 2 | 外部 `ro-agent` 程序、YAML＋Schema 載入器、`NameResolver`、單圖巡邏／普攻／喝水／撿物 | 修改方案後 `/agent reload` 即生效；完成單圖指定怪物練功，達成目標或缺藥安全停機 |
| 3 | 20 條職業 `jobs/*.yaml` 範本、技能、Buff、連段、風箏維距與規則行號追蹤 | 近戰、遠程、法系與輔助各有成功和失敗重播案例，無冷卻重送 |
| 4 | MVP `encounters/*.yaml` 階段、危險格閃避、隊伍分工與撤退 | 可重播閃避、清小怪、失去目標、重整、隊友死亡和勝利結算 |
| 5 | 跨圖 GPS 委派、回城存倉、買藥、`items.yaml` 白名單賣店與 `SessionLedger` 斷線對帳 | 斷線、切角或 `ro-agent` 重啟不造成重買、重賣或誤賣裝備，原路返回後重建目標 |
| 6 | 多方案切換、完整地圖標記覆蓋、設定錯誤行號提示完善 | 無效 YAML 保留舊版並顯示精確行號；切換角色、地圖、版本後舊操作均失效 |
| 7 | MCP 代理整合、離線批次快照回歸測試集 | 同一錄製快照序列與 YAML 產生完全一致決策，不需啟動遊戲視窗即可在 CI 跑完回歸 |

### 最小回歸案例

| 測試輸入 | 必須成立的結果 |
| --- | --- |
| HP 降至 24%，同幀有拾取和攻擊候選 | 先處理致命風險。用藥回覆延遲時不重複消耗，收到拒絕後選替代動作 |
| 玩家按移動，同幀 Agent 準備施法 | 玩家取得控制權，舊施法不得派送 |
| 換圖後出現相同 unitId，背包完成排序 | 舊目標與道具索引失效，重新解析後才可動作 |
| 兩隻怪物分數交替領先，第三隻威脅補師 | 一般情況不反覆轉火，緊急保護可中斷原目標 |
| 王離開視野，稍後另一隻同類出現 | 不記擊殺、不假定重生，不沿用舊王階段 |
| 詠唱途中出現地面危險，最近格無法通行 | 比較可達路徑與剩餘時間，沒有安全格時改用保命策略 |
| 商店扣款後斷線，重新登入 | 不自動重買，先比對背包與金錢，不一致時暫停 |
| 未知對話、死亡、超重、缺彈藥、無路可走 | 各自有明確原因、有限重試及可見退出狀態 |
| 手動 GPS、待放地面技能、夥伴主動攻擊與撤退同時出現 | 撤銷舊操作後僅一方可派送，下一幀不續送原目標，接管後不重啟舊 GPS |
| 同距離隔地形 1 與 5、射程 0 正交與斜角、追擊路徑穿過傳點 | 分別驗證射線、距離與可走性，普通追擊避開傳點 |
| 重量預估從 74% 跳到 91%、坐下時已超過自然回復線 | 拒絕拾取，不再坐等回復，改走可用補給或撤退路徑 |
| 禁止隨機傳送但允許回存點、同圖傳送、重連替換 Online | 各動作分別判定，核對實際落點，舊世代回呼不再派送 |

第一次開發只做階段 0～2。以「看得見為何選怪、何時喝水、為何停止」作為驗收核心。每次擴充先加入失敗與接管案例，再開放新操作。連線驗證前依 [106 版本矩陣](../../1-guide/106-version-matrix.md) 核對 Client／Server PACKETVER，測試結果另記於 docs/4-status/43-testing/。

## 16. 目前的行為、停止原因與已知限制

2026-12-25 依程式整理。各版本完成與實測的情況見 [267「目前做到哪裡」](267-python-agent-implementation.md)。

### 16.1 開始、暫停與回城

- `--launch` 會自動開始，而且一次執行只自動開始一次。用 `--attach` 指令或從遊戲裡啟動時，要玩家按「開始」。從啟動選單接回已經開著的遊戲時，`設定.yaml` 的 `ask_in_game` 是 `false`（預設）就自己開始，是 `true` 就等玩家按。
- 從 `開始.cmd` 開的遊戲，要不要先問由 `ask_in_game` 決定，預設不問（[262 §3.1](262-client-plugin-platform.md)）。其他開法會跳出詢問視窗，玩家按「允許」才會動，用 `--allow-active` 啟動的那一次例外。按過緊急停止後，兩種都要重新按「允許」。
- 玩家按下會操作角色的鍵或滑鼠，當下就停。
- 控制權因為電腦太忙而逾時的時候，會自己重新申請並繼續。10 分鐘內超過 5 次時，每次先等 5 秒（`ro_agent/src/ro_agent/engine/controller.py` 的 `ASK_AGAIN_LIMIT`）。`keep_going` 開著時，申請被拒絕也會隔 5 秒再問，每次加倍，最長 5 分鐘。玩家接管、緊急停止，或玩家自己拒絕，都不會這樣。
- 隨附設定的 `safety.keep_going` 是 `true`：重新連上遊戲、被傳到別張地圖、在存檔點復活後，約 3 秒就自己接著做；玩家碰過鍵盤或滑鼠時，等 `resume_after_sec`（30 秒）沒再動才繼續；其他原因停下來的，30 秒後再試（`engine/comeback.py`）。程式自己出錯時 10 秒後繼續，一小時內超過 3 次就改成 5 分鐘（`engine/controller.py` 的 `MEND_LIMIT`）。玩家按的暫停和停止、緊急停止、達到停機目標不會自己恢復。設成 `false` 就都要玩家按開始。
- `safety.login_again` 是 `true`（預設）時，斷線、伺服器重開或遊戲當掉後會自己重新登入。連不上就隔 15、30、60、120、300 秒再試，之後每 5 分鐘一次（`behavior/login.py` 的 `AGAIN_MS`、`starter.py` 的 `AGAIN_SEC`）。密碼或 PIN 錯、帳號被封鎖、帳號在別處登入時不再登入，被 GM 踢下線就不再繼續。只管從 ro-agent 啟動的遊戲。
- ro-agent 和 client 之間的連線中斷時，會用新的權杖重新連上並核對舊的操作，但仍要重新取得控制權。
- **掛機循環**：打怪、撿完、負重到 `return_weight_pct` 或補給低於 `min` 就回城，存倉、賣、買，再回去打，一直重複。`safety.retry_times` 大於 0（隨附設定是 20）時，下面幾種情況不會暫停：
  - 整補沒有辦齊（太重、買不到、背包滿）：先回去練功。同一個原因隔 5 分鐘才再回城，每一種補給分開算（買不到銀箭矢，不會擋住去買藥水），之後每次加倍，最多 30 分鐘（`behavior/town/trip.py` 的 `UNMENDED_MS`）。只有武器壞了，或重到 90% 不能攻擊時才停。防具壞了、錢不夠修，照樣出去打，之後再回來修。
  - 放不下也賣不掉的東西太重：箭仍然會買，至少買到 `min`，但不會重到 70%（沒開坐下休息時是 90%）。之後又多撿了 15% 的重量才再回城。
  - 箭或子彈一支都沒有時不出城。先從倉庫拿 `auto_ammo` 裡的任何一種；連買的錢都沒有，就賣設定准許賣的東西，倉庫裡的也算；再不夠就賣掉身上一半的藥水和翅膀，下次重試再賣剩下的一半。武器壞了而錢不夠修時也這樣籌錢，修好以前不買別的，也不為了開倉庫付手續費。負重到 90%、連倉庫手續費都付不出來時，同樣先賣一半藥水和翅膀。都沒有時留在城裡，畫面會寫缺什麼，把東西交給角色就自己繼續（`behavior/town/goods.py` 的 `stranded`）。
  - `設定.yaml` 的 `spending` 不夠付倉庫手續費（剩不到 100 Zeny）：不開倉庫，其他照辦。玩家調高上限後馬上再去買。
  - 倉庫或商店辦不成（NPC 不在、打不開、走不到）：重試一次，再不行就跳過，辦下一件。
  - 走不動、找不到路、沒有目標這類問題：等 5、15、30、60、120、300 秒後再試，等待時被打會還手。連續 `retry_times` 次才暫停，打倒怪物或辦完一趟就重新計算（`behavior/setbacks.py`）。
  - 花到 `max_zeny_spent`：不再買東西，繼續打。
- `keep_going` 開著時，練功不會為了下面幾件事停下來（怎麼測的見[連續掛機](../28-agent-testing/results/stay.md)）：
  - 轉職任務試 4 次（約 2 分鐘）沒進展：放下 30 分鐘先練功，再卡住就放 60、120 分鐘（`behavior/job_quest/run.py` 的 `put_off`）。
  - 練功地圖連續 4 次走不到：改去別張，升一級後再考慮原本那張（`behavior/routes.py` 的 `elsewhere`）。
  - 下一段路線的方案讀不到，或這個等級沒有路線：用現在的設定繼續打，方案隔 30 分鐘再試。
  - 不認得的選單、公會不讓轉職、基本技能不夠：同一件試兩次就跳過，5 到 30 分鐘後再試。
  - 對話的結果不明：可能已經付了錢，當場跳過，不試第二次。前一筆付款結果不明時，走路只走免費的路。
- HP 低時先喝水，沒水就回城買。買不起時繼續打，低於 `sit_auto.hp_enter` 才坐下（`sit_auto.only_when_needed`，[265 §5.13](265-agent-control-files.md#513-補血藥水自動選哪種買幾瓶)）。
- 方案有 `route` 時，等級到了下一段就先回城整補，賣完東西、出門前才換地圖；回不了城就留在原地繼續打（[265 §5.12](265-agent-control-files.md#512-route練功路線)）。
- `retry_times: 0` 是舊的做法，遇到上面任何一種都直接暫停。同一個原因 60 秒內也不會回城兩次（`behavior/town/departure.py` 的 `AGAIN_MS`）。
- 不認得的對話、付款結果不明、死亡設定為暫停、玩家自己操作，都會先停下來，之後會不會自己繼續看 `keep_going`。
- 先撿再打：剛打倒的怪掉的東西撿完，才找下一隻。被別的怪打時，只撿離屍體 4 格內的。已經開打的怪會打完，不換目標，除非它沒在打我們，而另一隻更危險的在打。
- 回城順序是修裝、存倉、賣、買、修裝（剛才沒錢修的話）、換裝、回報任務、回獵場。身上不到 100 Zeny 時先賣再存倉，因為倉庫要手續費。買賣後以背包的變化確認，看不出結果就停在 `unknown_result`，不會再買一次。

### 16.2 停止原因

`stuck`、`no_route`、`npc_missing`、`shop_missing`、`storage_refused`、`dialog_stuck`、`npc_refused`、`window_stuck`、`overweight`、`no_supply`、`bag_full`、`no_target`、`danger` 會先自動重試（§16.1），重試用完才停。`keep_going` 開著時不會用完，下表大部分的原因都會自己恢復，逐項的處理見[連續掛機 §3](../28-agent-testing/results/stay.md#3-每一種停止原因練功時會怎樣)。

畫面、紀錄和遊戲內面板會寫中文；紀錄和重播檔裡的代碼如下（`ro_agent/src/ro_agent/ui/labels.py` 的 `HALTS`）。

| 代碼 | 顯示 | 什麼時候 |
| --- | --- | --- |
| `goal_reached` | 達成目標 | `goal` 任何一項達到，或進入休息時段。`goal.then` 有寫方案時，等級、時間、擊殺和蒐集的目標達到後會改用那個方案，不停（[265 §5.1](265-agent-control-files.md)） |
| `manual_takeover` | 交回控制權 | 玩家自己操作了角色，或遊戲暫停了外掛、收回權限 |
| `control_expired` | 控制權逾時 | 電腦太忙，沒趕上續約。會自己重新申請（§16.1） |
| `death` | 角色死亡 | 死亡後設定為暫停、達到次數上限，或短時間內連續死亡 |
| `disconnected` | 連線中斷 | 和伺服器的連線中斷，或回到登入畫面 |
| `elsewhere` | 帳號在別處登入 | 同一個帳號在別的地方登入，把這裡擠掉了。不會自己再登入 |
| `kicked` | 被 GM 踢下線 | GM 把角色踢下線。不會自己繼續 |
| `no_supply` | 補給用完 | 低於 `min`，而且不能回城或剛補過 |
| `overweight` | 負重過高 | 太重，而且沒有能減重的回城設定 |
| `bag_full` | 背包滿了 | 背包格數快滿，而且沒有能清出空間的回城設定 |
| `weapon_broken` | 武器損壞 | 武器壞了，不能修也沒有備用 |
| `armour_broken` | 防具損壞 | 防具壞了又不能修，而且 `keep_going` 和 `retry_times` 都沒開。開著就照樣出去打 |
| `mounted` | 坐騎狀態不符 | 騎著商城坐騎，不允許或無法下騎 |
| `no_target` | 沒有目標 | 找太久都沒有可打的怪，也沒有別區可去 |
| `no_training_map` | 沒有適合的練功路線 | 方案寫了 `route`，但沒有適合目前職業和等級的一段。自己在方案裡寫 `lock_map` |
| `no_route` | 沒有路可走 | 找不到免費的路 |
| `wrong_map` | 地圖不對 | 不在練功地圖，也不知道怎麼回去；或在存檔點復活，但沒有開回城整補 |
| `bad_place` | 地點不能用 | 設定的地點走不到或不存在 |
| `stuck` | 走不動 | 重試後仍沒有前進 |
| `danger` | 太危險 | 需要逃走，但不能瞬移，也沒有撤退點可去。正被攻擊時會先還手 |
| `leader_lost` | 找不到隊長 | 等超過 `lost_leader_wait_sec`。隊長回來就自動繼續，除非你在這期間按過按鈕或動過角色 |
| `healer_dead` | 補師倒下 | 首領戰設定了 `retreat_on_healer_dead` |
| `unknown_result` | 操作結果不明 | 已送出，但看不出有沒有成功。先自己看背包和 Zeny |
| `unknown_dialog` | 不認得的對話 | NPC 說了設定裡沒有的內容 |
| `dialog_stuck` | 對話沒有回應 | NPC 一直沒有下一步 |
| `npc_refused` | NPC 不接受 | 選了以後又回到同一個選單，例如錢不夠或條件不符 |
| `npc_missing` | 找不到 NPC | 到了設定的座標，附近沒有 NPC |
| `shop_missing` | 找不到商店 | NPC 沒有開商店 |
| `storage_refused` | 倉庫打不開 | 選了使用倉庫，倉庫沒有開 |
| `wrong_storage` | 開錯倉庫 | 開的不是個人倉庫 |
| `window_stuck` | 視窗關不掉 | 商店或倉庫關不掉 |
| `quest_complete` | 任務完成 | 完成了，但沒有設定自動回報 |
| `quest_unconfirmed` | 任務無法確認 | 回報後看不出任務有沒有交出去 |
| `job_not_ready` | 還不能轉職 | 要轉內建的一轉、槍手或超級初學者，但基本技能不到 9 級；或要做轉職任務，但還有技能點沒用完。照畫面上的說明點完，再按開始 |
| `quest_stuck` | 轉職任務卡住 | 看不出任務做到哪裡，或和同一個 NPC 說了好幾次都沒有進展。看任務視窗和 NPC 說了什麼 |
| `quest_failed` | 轉職試煉一直沒過 | 考場連續 10 次沒過。先看等級、裝備和補品 |
| `quest_by_hand` | 這一步要玩家做 | 轉職任務有一步或一樣材料 agent 弄不到。做完再按開始 |
| `job_unchanged` | 沒有轉職成功 | 和 NPC 說完了，5 秒後職業還是沒變。看畫面上 NPC 說了什麼 |
| `profile_not_loaded` | 方案換不過去 | 已經轉職或達到目標，但 60 秒內沒有換成 `then` 寫的方案，原因在紀錄裡 |

### 16.3 已知限制

限制都寫在這裡，其他文件連過來。哪些功能還沒實測，見 [284 §10](../28-agent-testing/284-agent-live-results.md#10-還沒實測的)。

| 限制 | 說明 |
| --- | --- |
| 拿掉的設定 | `routing.weights`、`avoid_maps`、`boss_radar`、`move_retry_sec`、`server_features.preset` 等。舊檔案寫了會提醒，不會報錯（[265 §5.9](265-agent-control-files.md)） |
| 付費的路只有卡普拉傳送 | `town_service.max_fare` 大於 0 才付，而且至少要少走 2 張地圖。`ro_server` 的南門免費傳送師可以用（`tw_warper`） |
| 不會自動接任務 | 只追蹤和回報已經接到的任務（[265 §5.7](265-agent-control-files.md)） |
| 沒有轉職任務檔的職業 | 從一轉、二轉、轉生到三轉、四轉都有任務檔，會自己跑。測到哪裡、哪幾種過不了，見[二轉](../28-agent-testing/results/second-jobs.md)、[轉生](../28-agent-testing/results/rebirth.md)、[三轉](../28-agent-testing/results/third-jobs.md)、[四轉](../28-agent-testing/results/fourthlive.md)。沒有轉生的騎士和刺客，三轉任務目前過不了。說一次話就轉好的 NPC 可以自己寫 `npc` 和 `options`（[265 §5.8](265-agent-control-files.md)） |
| 走不到的公會 | 沒有免費傳送師時，盜賊走不到夢羅克，商人的路上會被打死，要自己坐卡普拉過去（[282 §9.10](../28-agent-testing/282-agent-lessons-combat.md)） |
| 不比較角色和地圖的等級 | 自己寫 `lock_map` 時，角色轉生變回 1 級後照樣在原本的地圖打，要自己改。寫 `route` 會照等級換（[282 §9.8](../28-agent-testing/282-agent-lessons-combat.md)） |
| 修好的裝備有一瞬間會漏穿 | 剛付完修理費、還沒穿上就被強制關掉，重開後不會自動穿回，要自己穿。推論：那件裝備可能被當成多餘的存進倉庫 |
| 撤退點離怪群太近 | 會在撤退點和怪群之間來回跑，實測約 40 秒。`retreat_point` 要離怪群遠一點 |
| 不還手的補師走回隊伍 | `attack_mode: none` 的補師落單或從存檔點走回來時，被怪打也不還手，只會補血並繼續走 |
| 滿級後的目標等級 | `goal.base_level`、`goal.job_level` 設得比上限高時不會提醒，也永遠達不到 |
| 武器不能用的技能 | 送出前不知道，每種武器會先試一次，被拒絕後到換武器之前不再試（[282 §4.7](../28-agent-testing/282-agent-lessons-combat.md)） |
| 暫停後不自保 | 暫停時不喝水、不還手，也不逃跑。旁邊有怪就自己先處理 |
| 地上東西很多時遊戲很慢 | 這是 `ro_client` 畫地上物品慢，和 agent 無關，未修。385 件時每格 137 ms；五、六千件時 ro-agent 會因為遊戲太久沒回應而結束（[284 §7.2](../28-agent-testing/284-agent-live-results.md)） |
| 大量掉寶時 server 卡住 | 這是 `ro_server` 的問題，未修。100 倍掉寶、連續召喚又清掉 200 隻時，那張地圖最久停 30.8 秒（[283 §6.5](../28-agent-testing/283-agent-lessons-town-and-host.md)） |
| 坐下回血沒有時間上限 | 買不起藥水時才會坐下。HP 上限高的角色可能要坐好幾分鐘 |
| 練功路線是估算的 | 地圖、每秒傷害和建議等級多半依伺服器資料推估，沒有逐張實測（[265 §5.12](265-agent-control-files.md#512-route練功路線)） |
| 打王不看重生時間 | 到了王的地圖就一直巡邏找牠，不知道牠什麼時候重生，也不會換抗性鎧甲 |
| 隊伍要自己組 | 不會建立隊伍、設定經驗分配，也不會等隊友到齊。隊長不看隊友的 HP，帶隊時也不能用飛的找怪 |
| 陷阱不能放在怪腳下 | 伺服器拒絕，要放在旁邊的格子 |
| 判斷不了的條件 | 看不到怪身上的狀態，也不能用「有沒有獵鷹」當條件。一段路線只用一種武器 |
| 補給只買城裡有賣的 | 苦無、符咒、強酸瓶、手榴彈這類商店沒賣的，要自己先放進倉庫。SP 藥水不會自動買 |
| `cmd_fild05` | renewal 沒有進出的傳點，走路到不了也出不來（[282 §1.7](../28-agent-testing/282-agent-lessons-combat.md)） |
| 讀條很短的首領招式 | 巴風特的怒雷強擊只讀 0.5 秒，來不及走出範圍 |
| 一秒重啟 | 沒達成，按下開始後要 1.4 到 4.3 秒。60 FPS 在電腦閒置時達成，同時開很多個遊戲時不到（[284 §7.1](../28-agent-testing/284-agent-live-results.md#71-效能)） |
| 倉庫 NPC 的用字 | 只認得「使用倉庫」和「Use Storage」這兩種選項文字。其他文字會停在 `unknown_dialog` |
| 取消走路後會多走一段 | 已經向伺服器要求的那一段最多 14 格，角色會走完 |
| 玩家自己的 GPS | 外掛拿到控制權時，玩家正在跑的 GPS 會停止 |
| 掉落物歸誰是推得的 | 伺服器沒有說東西歸誰，client 依我們有沒有打過那隻怪推算（[266 §13](266-plugin-ipc-protocol.md)），少數情況會判斷成「不知道」 |
| 怪物在打誰也是推得的 | 伺服器沒有送怪物的目標，只能看最近的攻擊 |
| 錄製 | 連接遊戲時預設不錄，要加 `--record-live`。一個角色每小時約 190 MB，磁碟剩不到 5 GB 就停止錄製，練功照常。舊的錄製檔不會自動刪 |
| 帳密 | 沒有接系統鑰匙圈，只有環境變數和 `設定.yaml` 的 `account`，沒有加密（[265 §5.6](265-agent-control-files.md)） |
| 直接開的遊戲看不到 ro-agent | 點 `ro_client.exe` 開的遊戲，`/plugin` 不會列出 ro-agent，`--attach` 也找不到它。要從 `開始.cmd` 開（[262 §2.2](262-client-plugin-platform.md)） |
| MCP 代理命令 | 沒有做（[262 §7](262-client-plugin-platform.md)） |
| 作業系統 | 只有 Windows 能從遊戲裡啟動外掛，其他系統要自己執行 ro-agent 再附掛。macOS 與 Linux 沒有實測 |
| 分不出模擬按鍵 | 別的程式用 `SendInput` 送出的按鍵，看起來和真人按的一樣，會被當成玩家接管，也能按下同意框 |
| 斷線後的登入 | 回到登入畫面時，要有設定帳號，而且 `safety.login_again` 是 `true`，才會自己登入。登入後會不會繼續看 `safety.keep_going` |
| 安息召回生命體 | HP 要在 80% 以上才放得出來，所以不能拿來救血少的生命體（[265 §5.1](265-agent-control-files.md)） |
| 伺服器 | 只在 `ro_server` 實測。rAthena 沒有測過 |
