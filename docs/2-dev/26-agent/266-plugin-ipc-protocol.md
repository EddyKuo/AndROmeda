# 266 Client 外掛 IPC 協定與驗收案例

2026-12-23 · v1 定稿，§13～§16 是雙端實作共用的欄位表，實作進度見 [267](267-python-agent-implementation.md)。適用 [261 Game API](261-client-game-api.md)、[262 外掛平台](262-client-plugin-platform.md)、[263 Agent](263-client-agent.md)、[264 職業策略](264-agent-job-profiles.md) 與 [265 YAML](265-agent-control-files.md)。

**本文件統一定義外掛與宿主之間的訊息、欄位名稱、失敗語意與版本規則。** 261 負責 Client 內部轉接，262 負責程序管理，263～265 負責策略。既有 [214 MCP](../21-client/214-mcp-control.md) 繼續使用自己的連線、憑證與游標。外掛不得直接送出 RO 封包。

## 1. 傳輸與版本

首版使用 127.0.0.1 隨機埠、UTF-8 NDJSON，每行一個 JSON 物件，以 LF 結束。禁止 BOM、重複鍵、非有限數及多行 JSON。範例各行為獨立訊息，為方便閱讀省略部分回覆。長度按 UTF-8 位元組計算，不含 LF。請求上限 65,536，回覆上限 1,048,576，超過限制不得截斷 JSON。超長輸入中止該連線，遊戲送來的字串被切在半個字中間時，壞掉的位元組換成 U+FFFD，過大的合法回覆依 §5 分頁。

protocolVersion 是傳輸主版，clientApi.major／minor 是服務版本，catalogVersion 是資料表版本，皆獨立於 PACKETVER。v1 僅可新增選配欄位、命令及能力。接收端略過未知回覆欄位，宿主拒絕未知命令與不支援的操作參數，尤其不能丟掉消耗限制後照常執行。破壞性變更升主版。時間用宿主單調毫秒，期限由宿主計算。數字計數器使用 0～2^53−1 的整數，接近上限時切換世代並全量同步。票據、操作與跨程序識別字為不透明字串。

## 2. 啟動與唯一握手

宿主按 [262 §2](262-client-plugin-platform.md) 讀取 plugin.json。每次啟動或 Attach 建立新的 generation 與一次性權杖。第一行只能是 plugin.hello，認證前不查詢遊戲狀態。權杖只經啟動通道傳入，不記錄於追蹤檔。下例為唯讀測試外掛，權杖是占位值。

```json
{"id":1,"cmd":"plugin.hello","protocolVersion":1,"pluginId":"sample-meter","token":"<single-use-token>"}
{"id":1,"ok":true,"result":{"protocolVersion":1,"clientApi":{"major":1,"minor":0},"hostPid":48210,"pluginId":"sample-meter","generation":3,"sessionEpoch":12,"mapEpoch":4,"controlEpoch":6,"profileEpoch":0,"accessEpoch":1,"mode":"observe","grantedPermissions":["read.self"],"capabilities":["api.snapshot","api.poll_tick"],"catalogVersion":"demo-1","pendingOperations":[],"limits":{"requestBytes":65536,"responseBytes":1048576,"maxPending":16,"maxBatch":128,"maxWaitMs":100,"leaseMs":1000,"dedupWindowMs":600000}}}
```

重新啟動需新憑證；不得再呼叫 api.hello。授予 store.own 時另回 presetDir、readOnlyStorage 與可用的 configDir、stateDir。--no-prefs 僅提供唯讀範本目錄。pendingOperations 僅含同一外掛、伺服器、帳號及角色可見的未決摘要。角色未確定時先回空，角色就緒後透過 action.pending 重新查詢，不得據空陣列判定沒有舊帳。

### 2.1 連線資訊與連線檔

宿主把連線資訊寫成一行 JSON（`ro_client/src/plugins/plugin_process.cpp` 的 `connect_line`）。由遊戲啟動的外掛從標準輸入讀，自己啟動的程式從連線檔讀，兩邊內容相同：

```json
{"port":52113,"token":"<single-use-token>","instanceId":"<instance>","pluginId":"ro-agent","clientVersion":"0.1.0","assetVersion":"<version>"}
```

| 檔案 | 位置 | 內容 |
| --- | --- | --- |
| 連線檔 | `--plugin-attach FILE` 指定的檔案；沒指定時是 `<設定根目錄>/runtime/instances/<hostPid>.connect` | 上面那一行，含權杖 |
| 視窗資訊檔 | `<設定根目錄>/runtime/instances/<hostPid>.json` | `hostPid`、`instanceId`、`instanceTag`、`server`、`characterName`、`job`、`level`、`map`、`attached`、`ownPlugins`、`connectFile`、`updatedAtMs`，不含權杖 |
| 接手請求 | `<設定根目錄>/runtime/instances/<hostPid>.attach` | `{"plugin":"ro-agent"}`，由外面的程式寫入，宿主讀過就刪 |

- 設定根目錄是 `preferences.ini` 所在的資料夾，Windows 預設為 `%APPDATA%\ro-research\ro_client`。環境變數 `RO_CLIENT_DATA_DIR` 可以換掉它，client 和 ro-agent 都認得。
- 兩個檔案都用改名的方式整份換上，讀的人不會讀到一半。Windows 上只有目前的使用者能開啟（`ro_client/src/plugins/private_file.cpp`）。
- 權杖用過以後連線檔就刪掉。這條連線結束後，宿主用新的 generation 和權杖重寫同一個檔案，所以每次連線前都要重新讀檔。
- 玩家在登入畫面拒絕這個外掛時，`--plugin-attach` 的檔案會變成 `{"refused":true,"pluginId":"ro-agent"}`。等待中的程式看到 `refused` 就該結束，不要再等。
- `ownPlugins` 列出這個 client 自己啟動、正在執行的外掛。
- 宿主每秒看一次接手請求，只在兩種情況照做：這個外掛由 client 自己啟動，就先請它結束，再寫出連線檔；client 是用 `--plugin-attach` 或 `--plugin-ipc-file` 開的，而外掛已停止，就重新寫出連線檔。已經有外面的程式連著，或玩家沒有讓這個外掛執行過，請求會直接丟掉。
- 用 `--plugin-attach` 或 `--plugin-ipc-file` 開的 client，玩家在遊戲按「開始」是重新等外面的程式，不會另外啟動一份。
- 外面的程式收到 `plugin.shutdown` 後可以留著等下一個權杖。ro-agent 會等到遊戲關閉為止，沒有次數上限。
- Client 當掉留下的檔案，由下一個啟動的 client 清掉。

## 3. 權限與能力

按連線身分檢查權限，不採信請求自報的 ownerId。grantedPermissions 表示核准範圍，capabilities 列出本宿主可供該外掛呼叫的方法與動作種類。兩者均滿足才檢查模式、租約及當前遊戲前提。observe 只允許讀取、面板、預覽及設定準備。撤權立即遞增 accessEpoch，清除相關快取、未送動作、已排隊的敏感回覆與訂閱，要求重新同步。

| 方法或資料 | 最低條件 |
| --- | --- |
| session、版本、游標、login_state | 已握手，只回不含憑證的必要資料（`scene: "login"` 時含 `stage`、伺服器清單與現有角色槽摘要） |
| session.login／select_server／submit_pin、char.select／create | 僅於 `scene: "login"` 有效，依序要求 `act.session.login`、`act.char.select`、`act.char.create`（**協定永久不提供任何刪除角色命令**） |
| self、status／units、ground_items／bag、equip／skills／party | 各組依序要求 read.self、read.world、read.bag、read.skills、read.party |
| dialog、商店及倉庫明細 | 對應 act.dialog、act.shop.*（buy／sell／repair）、act.refine、act.storage.*（deposit／withdraw），另按資料內容查 read.bag 或 read.self |
| query.resolve_name、query.catalog／query.path、query.los | 分別要求 query.catalog／query.path。地圖查詢另查 read.world |
| action.check、action.submit | 檢查相應細分 act.*（含 act.allocate.stat／skill）與所需讀權。check 不保留資源、不派送。submit 另需 active 及當前控制租約 |
| action.lookup、action.pending、action.cancel | 限自己的操作並按當前讀權遮蔽。cancel 不能撤回已送出的交易 |

配點、買入、出售、修裝、精煉、付款、存倉與領倉均依連線已授予的細分 `act.*` 權限把關，不得靠 YAML 或外掛自報擴權。宿主不解析玩家 YAML，但在宿主授權頁維護**通用支出安全上限**（單筆支出上限、本次授權累計支出上限、最低剩餘金額；購買、修裝、精煉與付費導航共用，於同一臨界區檢查、查重與預留，重載 YAML 或重啟外掛不重置額度）以及**硬性貴重品護欄**（穿戴中、精煉 `> 0`、已插卡、含隨機詞條、綁定與鎖定物品一律拒賣）。在已授權限與支出上限內調整 YAML 數量或雜物清單免彈窗；放寬宿主上限才需重新確認。缺必要證據拒絕派送。用 `--plugin-policy` 開的遊戲，權限和上限來自那個檔案，由宿主讀取，不經過 IPC（[262 §3.1](262-client-plugin-platform.md)）。外掛無權限時先回 Forbidden，不透過錯誤內容透露物品、角色或價格。

## 4. 一致性邊界

| 欄位 | 何時改變 | 失效範圍 |
| --- | --- | --- |
| generation | 程序重啟或重新 Attach | 舊連線、UI、待派命令與租約 |
| sessionEpoch | 登入選角進入地圖、退回選角或重建 Online | 全部遊戲物件與快照，同一條 TCP IPC 連線保持不斷開，待對帳摘要由宿主另存 |
| mapEpoch | 換圖、地圖重建 | 單位、地上物、路線、對話及地圖查詢 |
| controlEpoch | 接管、撤銷、重新授租 | 所有舊控制請求與待續動作 |
| profileEpoch | 宿主接受 profile.commit | 舊規則產生的尚未送出動作 |
| accessEpoch | 權限或可讀範圍改變 | 所有舊授權投影與訂閱 |

宿主給每條已授權資料流一個 streamId。連線、角色、地圖、授權或訂閱分區改變就換流，revision 與 eventSeq 不跨流比較。單位鍵為 sessionEpoch、mapEpoch、unitId、firstSeenSeq。相同 unitId 再出現須分配新鍵。動作在排隊與真正送出時各核對一次相關世代；換世代不等於已送交易失敗。

## 5. 快照、事件與復原

先用 api.snapshot 取得完整授權分區與 eventSeq，再以 api.poll_tick 帶上前次**已完整套用**的游標與修訂號。每連線只許一筆未完成的長輪詢，waitMs 介於 0 與協商上限。重大事件提前喚醒。不得在主執行緒等待。以下示例使用另有 read.world 權限的連線。units 鍵縮寫為「unitId:firstSeenSeq」，session 與 map 由回覆提供。

```json
{"id":2,"cmd":"api.snapshot","params":{"sections":["self","units"]}}
{"id":2,"ok":true,"result":{"streamId":"s1","sessionEpoch":12,"mapEpoch":4,"accessEpoch":1,"frame":300,"eventSeq":80,"sections":{"self":{"mode":"full","revision":7,"data":{"hp":240,"maxHp":300}},"units":{"mode":"full","revision":15,"data":{"50:79":{"x":8,"y":4}}}}}}
{"id":3,"cmd":"api.poll_tick","params":{"streamId":"s1","afterEventSeq":80,"waitMs":100,"sections":["self","units"],"knownRevisions":{"self":7,"units":15}}}
{"id":3,"ok":true,"result":{"streamId":"s1","sessionEpoch":12,"mapEpoch":4,"accessEpoch":1,"frame":306,"eventSeq":82,"events":[{"seq":81,"type":"UnitLost","key":"50:79"},{"seq":82,"type":"UnitSeen","key":"50:82"}],"sections":{"self":{"mode":"unchanged","revision":7},"units":{"mode":"delta","baseRevision":15,"revision":18,"removed":["50:79"],"upsert":{"50:82":{"x":10,"y":5}}}},"tickets":[]}}
```

- full 整區替換，空集合也覆蓋舊資料。delta 只在 baseRevision 等於本機值時可用，先 removed 後 upsert，單筆值完整替換。unchanged 必須與本機修訂相等。無舊基準的分區直接 full。
- 所有分區、事件與票據對齊同一影格終點。事件區間為 (afterEventSeq, eventSeq]，用來說明變化，不再次套用到已更新的數值。stream 內序號連續，控制端關聯另附可空 controlSeq。MCP 的 event_seq 不充當外掛游標。
- 回覆超限時固定同一 snapshotId、世代、影格與終點，以 api.page(snapshotId, cursor) 取得後續頁，回覆帶 nextCursor，末頁為 null。分頁以完整記錄為單位，暫存至末頁才一次替換快照並推進游標。僅續約與緊急停止不受同步等待限制。單筆仍超限回 RecordTooLarge，不可靜默省略。
- 遺失事件、基準不符、舊流、頁面過期或跨世代時丟棄暫存，暫停派送，重新 api.snapshot 並查 action.pending。全量恢復當前值，遺失的歷史擊殺與收益標成不完整，不臆補。

## 6. 請求與回覆

握手後統一用 {id, cmd, params}，id 是連線內遞增的正整數。成功回 {id, ok:true, result}，失敗回 {id, ok:false, error:{code,message,retryAfterMs?}}。允許不同請求回覆順序不同，依 id 對應。注意宿主 Socket 執行緒不得沿用既有 [control_server.cpp](../../../ro_client/src/control/control_server.cpp#L275) `Server::wait_event` 單一阻塞佔住整條讀取迴圈的做法：`api.poll_tick` 必須掛為非阻塞待喚醒請求，使同一連線在等待或分頁期間仍可並發收發 `control.heartbeat`、`control.release` 或 `action.cancel`（既有 MCP 連線行為保持不變）。遊戲與 UI 事件由輪詢取得，只有宿主關機通知可使用無 id 的 {"cmd":"plugin.shutdown","params":{"graceMs":1500}}。每連線獨立佇列，另設整體每幀工作上限，輪流服務，停止與撤權優先。

## 7. 票據、重試與換版

下例均為獨立測試向量，假設已取得相應授權、同步完成且持有有效租約。

```json
{"id":41,"cmd":"action.submit","params":{"operationId":"trip7-0042","generation":3,"sessionEpoch":12,"mapEpoch":4,"controlEpoch":8,"profileEpoch":2,"accessEpoch":1,"ttlMs":500,"kind":"move_to","args":{"x":42,"y":39}}}
{"id":41,"ok":true,"result":{"operationId":"trip7-0042","ticketId":"t91","state":"Queued","duplicate":false}}
```

1. id 只配對一次 IPC；operationId 由外掛在第一次提交前產生，重試沿用；ticketId 由宿主配置。耗材、交易及配點應在提交前保存操作識別與意圖摘要，無法保存時不得假設重啟後能自動重試。
2. 宿主在同一臨界區查重、登記票據及預留資源，再排隊。查重鍵為伺服器、帳號、角色、外掛 ID、operationId，不含 generation。相同鍵與相同語意回原票據並標 duplicate=true，不再派送。不同種類、目標、數量、價格或指紋回 OperationConflict。過期授權只能走授權後的查詢流程。
3. 已送主封包後才進 Sent。ServerAck 等明確回覆，StateDelta 等對應狀態差異，FireAndForget 只結案為 Dispatched。未送且已達目的回 NoOp。完整狀態見 [261 §5](261-client-game-api.md)。ttlMs 從宿主第一次收件計算，重試不能延長。
4. 遺失回覆先以 action.lookup 傳 operationId 或 ticketId。Unknown 不得自動重送，也不能換新 ID 繞過同類未決鎖。宿主保留未決摘要跨外掛重啟與選角，結案記錄至少保留握手回報的 dedupWindowMs，超窗或宿主重啟後先對帳。這是有限期本機防重，無法保證 RO 伺服器恰好執行一次。
5. profile.commit 帶 expectedProfileEpoch、candidateId、mode 與所需權限清單，分開處理授權、執行模式與控制租約：(a) **同模式修改**（門檻、技能順序或宿主限額內的補給／雜物清單）只要權限已在 grantedPermissions 內且無未決消耗票據，宿主免彈窗直接在影格邊界遞增 profileEpoch 並取消舊世代待派操作（有未決消耗時保留舊版待對帳後重驗）；(b) **`observe → active`** 即使權限齊全仍須玩家明確確認（綁定角色、generation、candidateId），確認後仍須另呼叫 `control.acquire` 取得租約；(c) **`active → observe`、撤權或緊急停止** 立即先執行降權停派、撤銷租約並遞增 controlEpoch，未決票據留於 `SessionLedger` 待對帳，不得等對帳完才停手，且設定驗證失敗不得恢復舊的 `active` 狀態；(d) 請求未授予的新權限或提高支出上限回 Forbidden，引導玩家至宿主管理頁。相同 candidateId 重試回原結果，遺失回覆以 profile.status 查目前版本。

## 8. 名稱與查詢

```json
{"id":5,"cmd":"query.resolve_name","params":{"requests":[{"key":"r1","domain":"item","query":501},{"key":"r2","domain":"skill","query":"AC_DOUBLE"}]}}
{"id":5,"ok":true,"result":{"catalogVersion":"demo-1","results":[{"key":"r1","status":"resolved","id":501,"name":"紅色藥水"},{"key":"r2","status":"resolved","id":46}]}}
```

每筆 key 在該次載入唯一，外掛保有 key 到 YAML 檔案、行及欄的對照。domain 為 item、monster、skill、status 或 map，query 為數字 ID、繁中名或 Aegis 字串。map 可回傳正規地圖鍵。逐筆回 resolved、ambiguous（附 candidates 與 ids）、not_found 或 unsupported。candidates 是給人看的文字，例如 `"波利 #1002"（PORING）`，ids 是同一順序的編號，程式只能用 ids。名稱歧義不自動選擇，但 monster 例外：只寫名稱代表所有同名的怪，candidates 要列全並附編號（[265 §4.1](265-agent-control-files.md)）。已解析但尚未學會的技能保留休眠。遇到目錄版本變更須整批重驗，不能混用不同版本。

按編碼後整行位元組及 maxBatch 雙重切批，預設每批最多 128 筆。query.catalog 依 domain 與 ids 查靜態資料。query.path、query.los 帶 mapEpoch、from、to 與適用的 maxNodes 或 range。query.shop_quote 帶 shopKey、商店修訂與 items，試算不保留庫存。查詢參數與來源見 [261 §4](261-client-game-api.md)。

## 9. 控制租約

control.acquire 成功回 controlEpoch 與 leaseMs，未授權、非 active 或已有持有者時拒絕。持有者以 control.heartbeat 或帶當前 controlEpoch 的 api.poll_tick 續約，預設期限 3000 ms（原本 1000 ms，電腦忙的時候會誤判成控制權逾時）。建議每三分之一租期前續約，長輪詢與分頁不能阻塞心跳。逾期的請求不能復活租約。control.release、人工接管、斷線及關機立即撤銷。取消未送主操作、導航與續動作，已送票據留待對帳。重新取得租約必須明確申請。

撤銷租約時，client 會把外掛讓伺服器打開的四種視窗關掉：選擇清單（鑑定等）、製作清單、精煉視窗、以物易物商店。清單開著時伺服器不受理其他技能，精煉視窗和以物易物商店開著時連走路、攻擊、換裝都不受理（§15），所以不能留給不知情的玩家。規則如下：

- 人工接管不關，這時視窗留給玩家。玩家自己打開的，任何情況都不關。
- 還有買賣、兌換或精煉沒收到回覆時，先等回覆再關。
- 撤銷後 5 秒內才打開的也會關。每個視窗只送一次關閉。
- 外掛重新取得租約並送出操作後，視窗由外掛自己處理。
- 一般商店、倉庫和 NPC 對話不會自動關。

control.acquire 和 control.heartbeat 的回覆另外帶兩個數字，都扣掉了已花的、保留中的和最低留存：`payLeft` 是玩家的上限總共還讓外掛花多少 Zeny，`payOnce` 是單筆最多多少。對話裡付的錢沒辦法事先擋下，外掛要在開始對話前自己看 `payLeft`。舊的 client 不帶這兩個欄位，外掛要當成不知道。

## 10. 錯誤處理

| code | 外掛處置 |
| --- | --- |
| AuthFailed、VersionMismatch | 結束握手，重新取得憑證或更新版本 |
| Forbidden、Unsupported | 停用相關功能並說明原因，必要能力缺失時保持觀察 |
| InvalidParams、RecordTooLarge | 指出欄位或縮小批次，不重送原內容 |
| RateLimited、BudgetExceeded | 按 retryAfterMs 等待或縮小工作，不能重複提交未決消耗。未結束的操作超過 `maxPending`，或同一個外掛還留著的操作（含已結束的，保留 10 分鐘）達到 8192 筆，都會回 RateLimited |
| Gap、StaleRevision、PageExpired | 停派、丟棄半批資料並全量同步 |
| StaleEpoch、LeaseLost | 清空過期意圖並等候明確接管 |
| OperationConflict、PendingReconciliation | 查原票據、核對資源，禁止自行換 ID 重送 |
| NotFound | 宿主沒有這筆記錄：`action.lookup`、`action.cancel` 找不到票據，或 `profile.status` 找不到候選版本。查不到不代表操作沒有發生，先核對背包與 Zeny |

## 11. 面板與本機命令

ui.register_panel 登記 panelId 與控制項 ID，ui.update_panel 帶 panelId、revision 和純資料模型，ui.publish_overlay 帶 mapEpoch 與格子標記。宿主拒絕舊修訂、未知控制項與其他外掛的 ID。UiControlTriggered 事件附 generation、panelId、controlId 和畫面修訂，舊畫面事件不可套用。cmd.register 與 input.register_action 由宿主檢查名稱、鍵位衝突及保留鍵。所有登記隨 generation 釋放。按鈕與快捷鍵不直接取得交易權。

## 12. 相容性、測試向量與量測

| 案例 | 預期結果 |
| --- | --- |
| v1 舊外掛遇到新版宿主缺少某選配動作 | 可握手並顯示能力差異，核心觀察仍可用 |
| §5 範例連續套用、再重播同一 delta | 第一次只留 50:82，再次基準不符不得重複計數 |
| 分頁中途撤權或切圖 | 丟棄未完成頁，不發布部分背包 |
| 同一 operationId 同時送兩次，再以原 ID 改數量 | 前兩次只派一次主操作，第三次回 OperationConflict |
| Agent 在買入送出後退出，重啟再選回同角色 | 可查原 Unknown，對帳前拒絕重買 |
| 等待首領期間只輪詢，之後停止心跳 | 正常續租，逾時撤權。人工接管後舊心跳無效 |
| 換版成功但回覆遺失 | 查 profile.status 復原，不重複遞增版本 |
| 129 筆名稱或多位元組名稱使整行超限 | 切批保留 key 與來源；批次間換目錄則整批重驗 |

效能量過兩次，閒置和忙碌時各一次，數字見 [284 §7.1](../28-agent-testing/284-agent-live-results.md#71-效能)。0.3 ms 往返達成。60 FPS 在電腦閒置時達成（自動操作 131.5 FPS），同時開 7 個遊戲時不開外掛也不到 60 FPS。一秒重啟沒達成。重跑只要一個指令，見 [measure.py 的說明](../../../ro_agent/tests/manual/README.md)。完整的量測方式：固定機器、編譯模式、場景、單位與背包數量，對照停用、單代理及多觀察者。記錄 IPC 空往返與含排隊處理的 p50／p95／p99、長輪詢等待、完整與增量位元組、主執行緒快照成本、影格時間、記憶體、YAML 載入與外掛重啟各階段。另測慢讀者、佇列飽和及強制退出。其中慢讀者、佇列飽和和多觀察者已有短測，見 [284 §7.2](../28-agent-testing/284-agent-live-results.md#72-地上很多東西慢讀者與佇列飽和)；YAML 載入還沒量。0.3 ms、60 FPS 與一秒重啟均為評估目標，不得列為保證。

## 13. 分區欄位（v1.0 定稿）

欄位一律 camelCase。**未知一律回 `null` 或省略該鍵，不得補 0。** `*AtMs` 都是宿主單調毫秒，快照與輪詢回覆另帶 `nowMs` 供換算。「逐筆」分區的 `data` 是 key → 記錄的物件，可用 delta；其餘分區只有 full 與 unchanged。宿主做不到的分區不列入握手 `capabilities`（寫成 `section:<名稱>`），硬要求時回 Unsupported。

| 分區 | 權限 | 逐筆 | 欄位 |
| --- | --- | --- | --- |
| `session` | 無 | 否 | `scene`（`login`／`map`）、`connected`、`ready`、`map`、`blockingWindow`（`npc_dialog`／`shop`／`storage`／`trade`／`item_pick`／`make_list`／`refine`／`other`／null）、`itemPick`（選物品的清單，`{kind,indexes}`；`kind` 是 `identify`／`egg`／`card`／`refine`／`repair`，`indexes` 是可選的背包格；沒開是 null）、`makeList`（製作的清單，`{kind,items}`；`kind` 是 `arrow`／`produce`／`cooking`，`items` 是可選的物品編號；沒開是 null，沒有 `read.bag` 就沒有這個欄位）、`controller`（`none`／`self`／`other`）、`mode`、`gmFrozen`。有 `read.world` 時另有 `room`（自己坐在哪個聊天室：`title`、`users`、`limit`，沒有是 null）和 `rooms:[{id,title,users,limit,locked,npc}]`（畫面上 NPC 開的等候室；開房間的 NPC 可能看不見，所以不放在 `units`） |
| `login` | 無 | 否 | `stage`（`login`／`servers`／`pin_pad`／`chars`／`create`／`busy`／`entering`）、`servers:[{index,name,users}]`、`slots:[{slot,name,jobId,baseLevel,jobLevel,map}]`、`maxSlots`、`error`、`pinAction`（`enter`／`create`／null） |
| `self` | `read.self` | 否 | `key`、`name`、`sex`（`male`／`female`）、`jobId`、`jobName`、`baseLevel`、`jobLevel`、`baseExp`、`baseExpNext`、`jobExp`、`jobExpNext`、`hp`、`maxHp`、`sp`、`maxSp`、`ap`、`maxAp`、`weight`、`maxWeight`、`zeny`、`bank`（銀行存款；問過伺服器以前是 `null`）、`map`、`x`、`y`、`moving`、`alive`、`sitting`、`casting`、`castSkill`、`castEndsAtMs`、`attackTarget`（單位鍵）、`spirits`、`mounts:[]`、`falcon`（有沒有帶獵鷹）、`warg`（戰狼有沒有跟在旁邊；騎著牠時看 `mounts`）、`weaponBroken`、`ammoItemId`（0＝沒裝）、`attackRange`、`statusPoints`、`skillPoints`、`traitPoints`（四轉前是 `null`）、`stats:{str:{base,bonus,cost}…}`（四轉後多 `pow`、`sta`、`wis`、`spl`、`con`、`crt`）、`globalReadyAtMs` |
| `status` | `read.self` | 是（EFST 編號） | `id`、`name`、`endsAtMs`、`totalMs` |
| `units` | `read.world` | 是（`unitId:firstSeenSeq`） | `kind`（`monster`／`player`／`npc`／`warp`／`companion`／`other`）、`own`、`classId`、`name`、`x`、`y`、`toX`、`toY`、`hp`、`maxHp`、`alive`、`sitting`（只有玩家有）、`casting`、`castSkill`、`castEndsAtMs`、`castTarget`、`castX`、`castY`、`element`、`race`、`size`、`level`、`boss`、`partyMember`、`statuses:[]`、`attackingUs`、`engagedByOthers` |
| `ground_items` | `read.world` | 是 | `itemId`、`name`、`x`、`y`、`amount`、`category`、`unitWeight`、`ours` |
| `hazards` | `read.world` | 是 | 地面技能格：`skillId`、`unitType`、`x`、`y`、`owner`、`hostile` |
| `bag` | `read.bag` | 是（欄位索引） | `index`、`itemId`、`name`、`amount`、`category`、`unitWeight`、`equipped`、`equipSlots`（可以穿在哪些位置，位元值）、`wearSlots`（目前穿在哪些位置，0 是沒穿）、`fingerprint`、`identified`、`damaged`、`refine`、`grade`、`cards:[]`、`options`（個數）、`bound`、`favorite`、`expiresAt`、`slots`（總共有幾個卡片洞，`cards` 是已經插上的；查不到是 null）、`readyAtMs` |
| `cart` | `read.bag` | 是（欄位索引） | 同 `bag`；`session.hasCart` 表示有沒有手推車 |
| `skills` | `read.skills` | 是（技能編號） | `skillId`、`aegis`、`name`、`level`、`maxLevel`、`target`（`passive`／`self`／`enemy`／`friend`／`ground`）、`spCost`、`hpCost`、`apCost`、`rangeCells`、`splashCells`、`castMs`、`readyAtMs`、`upgradable` |
| `party` | `read.party` | 是（帳號不外露，鍵為角色編號） | `name`、`jobId`、`level`、`map`、`x`、`y`、`hp`、`maxHp`、`online`、`leader`、`alive`、`unitKey`、`self` |
| `party_info` | `read.party` | 否 | `name`（沒有隊伍是 null）、`exp`（`even` 平均分配／`each` 各自取得，還不知道是 null）、`items`（撿到的東西，`even` 輪流分／`each` 誰撿到是誰的；舊版沒有這一欄）、`invitation:{party,from}`（還沒答覆的邀請，沒有就是 null）。伺服器的邀請封包只有隊伍名稱，`from` 目前一律是 null |
| `companions` | `read.self` | 否 | `pet:{name,hunger,intimacy,foodItemId}`、`homunculus:{key,name,hunger,hp,maxHp,sp,maxSp,alive,vaporized,mode,foodItemId}`、`mercenary:{key,name,hp,maxHp,mode}`，沒有就是 null |
| `quests` | `read.self` | 是（任務編號） | `title`、`complete`、`endsAt`、`objectives:[{monsterId,itemId,name,count,need}]`。目標不是特定怪物時（某張地圖、某個種族的任何怪），`monsterId` 是 null，`name` 是翻好的條件，伺服器沒寫就是 null（[344 §5](../../3-features/34-text/344-client-text.md#5-伺服器給視窗的字)） |
| `nav` | `read.world` | 否 | `active`、`phase`、`status`、`map`、`x`、`y`、`legs`、`leg`、`cells`、`legCells`、`message` |
| `dialog` | `act.dialog` | 否 | `open`、`npc`（單位鍵）、`npcName`、`step`（每次內容改變加一）、`kind`（`next`／`close`／`menu`／`number`／`text`／`waiting`）、`text`、`options:[]`、`serverText`、`serverOptions:[]`（伺服器原文，還沒換成畫面上的中文；`serverOptions` 只有選單才有，順序和 `options` 相同） |
| `shop` | `act.shop.*` 任一 | 否 | `open`、`shopKey`、`revision`、`mode`（`choose`／`buy`／`sell`／`barter`）、`rows:[{itemId,name,price,stock,unitWeight}]`（買，`stock` 是 null 代表沒有上限或 server 沒說）、`sellRows:[{index,itemId,price}]`（賣）。`marketshop` 開的店（有庫存的視窗）也在這裡，`mode` 直接是 `buy`，買完就關。以物易物商店的 `mode` 是 `barter`，每一列多出 `row`（列的編號，買的時候要用，不一定從 0 連續）、`refine`（買到的東西是幾精）、`cost:[{itemId,name,amount,refine}]`（換一個要交出的東西；`refine` 大於 0 時至少要那個精煉值，0 是沒有規定或要 +0，伺服器的封包分不出來），`price` 是另外要付的 Zeny。2026-12-29 以前的 client 開了這種店只會說 `blockingWindow` 是 `other` |
| `refine` | `act.refine` | 否 | 精煉視窗。`open`、`revision`（每收到一次材料清單加一）、`index`（放在視窗裡的背包格，還沒放或已經爆掉是 null）、`itemId`、`cannotRefine`（伺服器說這件不能再精煉）、`materials:[{itemId,name,chance,zeny}]`（可用的材料，`chance` 是百分比，`zeny` 是精煉一次的手續費）、`blessing`（保護一次要幾個鐵匠的祝福 6635，0 代表這個精煉值不能用）。失敗會損壞還是降級，伺服器不會說，只能查 rAthena 的 `db/re/refine.yml`（`BreakingRate`、`DowngradeAmount`）。2026-12-29 加，舊版 client 沒有這一區 |
| `storage` | `act.storage.*` 任一 | 是（欄位索引） | 同 `bag`；`session.storage` 是 `{open,kind,name,used,max}`，`kind` 為 `personal`／`guild`／`other`，依 server 開倉庫時給的名稱判斷（`Storage`、`Guild Storage`、其他）。只有 `personal` 能存取，其他回 `ProtectedItem` |

- `target`、`key` 等單位鍵一律用 `units` 的鍵，自己寫成 `"self"`。`category` 用 [265](265-agent-control-files.md) 的物品種類：`card`、`equipment`、`healing`、`ammo`、`material`、`usable`、`other`。
- `element`：`neutral`、`water`、`earth`、`fire`、`wind`、`poison`、`holy`、`dark`、`ghost`、`undead`。`race`：`formless`、`undead`、`brute`、`plant`、`insect`、`fish`、`demon`、`demihuman`、`angel`、`dragon`。`size`：`small`、`medium`、`large`。
- `mounts`：`riding`、`warg`、`mado`、`cash`。生命體與傭兵的 `mode`：`follow`、`standby`。
- `expiresAt`、`endsAt` 是 Unix 秒；`weight`、`maxWeight`、`unitWeight` 以 0.1 為單位（和伺服器相同）。
- 列舉值和代碼一律是英文，照表裡的寫法比對；中文只出現在 `name`、`title`、`text`、`status`、`message` 這類給人看的欄位。`self.stats` 的鍵是 `str`、`agi`、`vit`、`int`、`dex`、`luk`。`nav.phase` 為 `off`、`walking`、`kafra_walk`、`talking`、`warping`。
- `nav.cells` 是從現在站的地方走到終點還有幾格，`nav.legCells` 是其中這張地圖要走的部分（2026-12-26 加）。GPS 沒在走、或算不出來時是 null，舊版 client 沒有這兩欄，兩種情況外掛都要當成「不知道」。迷宮地圖會把圖內傳點算進去；讀不到 `.gat` 的地圖用直線距離代替。其他地圖的部分每換一段路線才重算，這張地圖的部分每走 14 格、或被瞬移到別處時重算。實作是 `Navigator::cells_left`（`ro_client/src/windows/navigation.cpp`）與 `Impl::cells_on_foot`（`ro_client/src/game_api/snapshot_sections.cpp`）。
- `session.storage.kind` 目前只會是 `personal` 或 `other`：倉庫沒有名稱，或名稱是「Storage」「倉庫」時算 `personal`，其餘都是 `other`（推論，`ro_client/src/game_api/snapshot_sections.cpp`）。`guild` 保留給以後使用。
- `attackingUs`、`engagedByOthers` 是依近期看見的攻擊推得的證據（[263 §6.1](263-client-agent.md)），判斷不了就是 null。
- `ground_items.ours` 也是推得的。`ZC_ITEM_FALL_ENTRY` 沒有寫這件東西歸誰，所以宿主拿它和附近的死亡比對：相差 2 格、前後 2000 毫秒以內（推論），我們打過那隻怪而且沒看到別人打，就是 true。rAthena 在怪物死後 500 毫秒才掉東西，`ro_server` 先送掉落再送死亡，兩種順序都算。旁邊兩隻怪的死亡說法不同，或東西在我們看到之前就在地上，則為 null。撿取被伺服器拒絕後改成 false。實作在 `ro_client/src/game_api/drop_owners.hpp`。

`login.error` 是代碼，後面可接 `: 細節`（`ro_client/src/game_api/login_view.cpp`）。外掛不得自動重試被拒絕的密碼或 PIN。

| 代碼 | 意思 |
| --- | --- |
| `BadCredentials` | 帳號或密碼被拒絕 |
| `PinRejected` | PIN 被拒絕 |
| `NameTaken` | 角色名稱已經有人用。這是唯一可以換下一個名稱再試的情況 |
| `CreateDenied` | 伺服器不允許建立這個角色 |
| `ServerRefused` | 其他拒絕，例如 `code 5`、`no character server`、`the map server is not available` |
| `Disconnected` | 連不上（`no connection`）或等不到回覆（`no answer`） |

## 14. 事件（v1.0 定稿）

每筆為 `{seq, type, atMs, key?, data}`。接收端略過不認得的 `type`。

| type | 權限 | `key` 與 `data` |
| --- | --- | --- |
| `SessionChanged`、`MapChanged`（由宿主在換世代時發出） | 無 | `sessionEpoch`／`mapEpoch`、`map`、`expected`（宿主自己發起的導航或傳送為 true） |
| `UnitSeen`、`UnitLost` | `read.world` | 單位鍵；`UnitLost.reason` 為 `outOfSight`／`died`／`left`／`teleported` |
| `Death` | `read.world`（自己的死亡改查 `read.self`） | 單位鍵或 `"self"`；`by`＝`"self"` 表示最後一擊是我們 |
| `DamageObserved` | `read.world` | `source`、`target`、`amount`、`miss`、`critical`、`skillId`、`area`（範圍攻擊） |
| `CastStarted`、`CastEnded` | `read.world` | `source`、`skillId`、`target` 或 `x`／`y`、`castMs`；`CastEnded.ok` |
| `SkillUsed`、`SkillFailed` | `read.world`／`read.self` | `source`、`skillId`、`target`；失敗帶 `reason` |
| `StatusChanged` | `read.self` | `id`、`on` |
| `BagChanged`、`ItemUsed` | `read.bag` | `itemId`、`delta`／`ok`、`left` |
| `ExpGained`、`LevelUp`、`ZenyChanged` | `read.self` | `base`、`job`／`kind`、`level`／`delta` |
| `DialogOpened`、`DialogClosed` | `act.dialog` | `npc` |
| `Disconnected`、`Reconnected` | 無 | `reason` |
| `ManualTakeover` | 無 | `what`：`move`／`attack`／`skill`／`item`／`dialog`／`other`。`held` 是 `false` 時，外掛那時本來就沒有控制權（登入畫面、已經讓給玩家），每秒最多送一次。這種事件不是搶走控制權，不能拿來停止登入或自動開始；只用來知道玩家還在操作，`safety.keep_going` 的倒數要重新算 |
| `ControlChanged`、`ModeChanged`、`AccessChanged` | 無 | 新世代與 `reason`（`takeover`／`expired`／`released`／`revoked`／`emergency`／`session`）。`AccessChanged` 另外帶 `grantedPermissions`，是變動後的完整權限清單；2026-12-28 以前的 client 沒有這一欄，外掛要當成不知道 |
| `Resumed` | 無 | 玩家在外掛視窗或面板上方那一列按了「繼續」，或因超過花費上限而暫停後，新的上限已經夠用（先前的「暫停」已收回控制權），外掛可以重新要控制權 |
| `UiControlTriggered` | `ui.panel` | `panelId`、`controlId`、`revision`、`value` |
| `LocalCommand`、`HotkeyTriggered` | `command.local`／`input.binding` | `name`、`args:[]`／`actionId` |

不提供聊天內容。

## 15. 動作種類（v1.0 定稿）

`action.submit` 的 `args` 未列出的鍵一律回 InvalidParams。結案方式：A＝ServerAck，D＝StateDelta，F＝FireAndForget（[261 §5](261-client-game-api.md)）。背包類一律帶 `index`、`itemId`、`fingerprint`。

| kind | 權限 | args | 結案 |
| --- | --- | --- | --- |
| `move_to` | `act.move` | `x`、`y`、`maxSteps`（可省略或填 0，表示不限；路比這個格數長就回 `NoPath: too far round`，不會出發） | D：抵達容許格；被新的 `move_to` 取代時舊票據 Cancelled |
| `set_sitting` | `act.move` | `sitting` | D；已是該姿勢回 NoOp |
| `attack` | `act.attack` | `target` | D：看到我們打出第一下；之後持續攻擊看 `self.attackTarget` |
| `stop_attack` | `act.attack` | 無 | F |
| `cast_unit`、`cast_ground` | `act.skill` | `skillId`、`level`、`target`／`skillId`、`level`、`x`、`y` | A：施放、詠唱開始後完成，或失敗回覆 |
| `use_item` | `act.item` | 背包鍵、`amount`＝1。用了會放魔法的道具可以再寫 `target`（對誰）或 `x`＋`y`（放在哪一格），兩種只能寫一種；沒寫就和以前一樣，要玩家自己點 | A：使用回覆＋扣量 |
| `pick_up` | `act.pickup` | `key` | A |
| `equip_ammo`、`equip`、`unequip` | `act.equip` | 背包鍵；`unequip` 同 | A |
| `dismount` | `act.equip` | `all`（可省略）。沒寫只下坐騎；`true` 連獵鷹和手推車一起卸下，手推車裡的東西還在 | D：要卸的都不見了；本來就沒有回 `NoOp` |
| `identify` | `act.item` | 背包鍵。回答開著的鑑定清單，要先用放大鏡或鑑定技能把清單打開 | A：鑑定結果 |
| `pick_cancel` | `act.item` | 無。不選，把清單關掉；哪一種清單都可以 | F；沒有清單回 NoOp |
| `make` | `act.item` | `item`：物品編號，要在 `makeList.items` 裡。回答開著的製作清單，要先用技能或道具把清單打開 | A：`kind` 是 `arrow` 時看背包少了那個材料，其他種類看製作結果。`{itemId,made}` |
| `make_cancel` | `act.item` | 無。不做，把製作清單關掉 | F；沒有清單回 NoOp |
| `refine_put` | `act.refine` | 背包鍵。把一件沒穿著的裝備放進開著的精煉視窗，可以直接換下一件 | D：收到這件的材料清單。已經放著同一件回 `NoOp` |
| `refine_do` | `act.refine` | 背包鍵、`material`（物品編號，要在 `refine.materials` 裡）、`blessing`（可省略，預設 `false`；`true` 會用掉 `refine.blessing` 那麼多個鐵匠的祝福）、`maxTotal`（手續費最多多少）。只精煉一次 | A：`{result,refine,spent}`。`result` 是 `success`／`downgraded`（降級）／`broken`（損壞，裝備消失）／`failed`（失敗但沒有損失精煉值），`refine` 是現在的精煉值，損壞時是 null。四種都是 `Confirmed`，不管哪一種，錢和材料都用掉了 |
| `refine_close` | `act.refine` | 無 | F；視窗沒開回 NoOp |
| `card_insert` | `act.refine` | 背包鍵（要插卡的裝備）、`cardIndex`、`cardItemId`（卡片）。不用先打開清單，也不用找 NPC。插上去就拿不下來，所以和精煉用同一項權限 | A：插卡結果 |
| `teleport` | `act.skill` | `choice`（`random`／`save`），用已學的瞬間移動並回答選單 | A：同圖位置重置或換圖 |
| `respawn` | `act.move` | 無，只在死亡時 | D：復活 |
| `navigate` | `act.navigate` | `map`、`x`、`y`、`maxZeny`（預設 0＝只走免費路線；大於 0 時，付費路線至少少走 2 張地圖，或沒有免費路線，才會付，見 `Gps::fare`）。`x`、`y` 都是 0 表示到那張圖就好，不能是負數 | D：抵達；期間獨占移動與對話 |
| `cancel_navigation` | `act.navigate` | 無 | F |
| `dialog_talk` | `act.dialog` | `target`（單位鍵） | D：對話、商店或倉庫開啟 |
| `dialog_next`、`dialog_close`、`dialog_choose`、`dialog_number`、`dialog_text` | `act.dialog` | `step`，另依序帶 `option`（0 起）與 `text`（須與選項文字相同）、`value`、`text` | D：`step` 前進或關閉。`dialog_close` 之後 5 秒內，同一個 NPC 再送來的頁也會跟著關掉，選單當作取消；關的那一頁只剩「關閉」按鈕時就不會，因為腳本可能馬上再開一個新的視窗（`client_hands.cpp`） |
| `room_enter` | `act.dialog`，還要 `read.world` | `room`（`session.rooms` 的 `id`） | D：人進了那個聊天室，或人數一滿就被傳走。只限 NPC 開的等候室；滿了或條件不合回 `ServerRefused` |
| `room_leave` | `act.dialog` | 無 | D：送出離開。不在聊天室裡回 `NoOp` |
| `shop_open` | `act.shop.buy`／`act.shop.sell` | `shopKey`、`mode`（`buy`／`sell`） | D |
| `shop_buy` | `act.shop.buy` | `shopKey`、`revision`、`items:[{itemId,amount,unitPrice}]`、`maxTotal` | A＋金錢與背包差額 |
| `shop_sell` | `act.shop.sell` | `shopKey`、`revision`、`items:[{index,itemId,fingerprint,amount}]` | A＋差額；貴重品一律 `ProtectedItem`。有製作者名字的也算，只有自己這個角色做的藥水可以賣 |
| `shop_close` | 任一 `act.shop.*` | 無 | F |
| `barter_buy` | `act.shop.buy`，還要 `read.bag` | `shopKey`、`revision`、`rows:[{row,itemId,amount}]`、`maxTotal`（Zeny 最多多少，全部用東西換就填 0）。同一列、同一種物品在一次購買裡只能出現一次。只會交出沒穿戴的東西 | A＋金錢與背包差額：`{spent}`。伺服器回答以後店就關了，要再買得重新打開 |
| `repair` | `act.shop.repair` | `target`（NPC 單位鍵）、`maxTotal` | D：損壞標記消失 |
| `storage_put`、`cart_to_storage` | `act.storage.deposit` | 背包鍵、`amount` | D：兩側數量 |
| `storage_take`、`storage_to_cart` | `act.storage.withdraw` | 倉庫鍵、`amount` | D |
| `storage_close` | 任一 `act.storage.*` | 無 | D |
| `bank_look` | 任一 `act.storage.*` | 無。問伺服器銀行裡有多少，結果在 `self.bank`。不用開銀行視窗，也不用找 NPC | D |
| `bank_deposit`、`bank_withdraw` | `act.storage.deposit`／`act.storage.withdraw` | `zeny`。銀行是整個帳號共用的。領錢前要先用 `bank_look` 問過，沒問過回 `NotReady`；錢不夠回 `NotEnoughZeny`。不算花費，不扣花費上限 | D：伺服器對存款、提款的回覆。2026-12-28 以前的 client 會把 `bank_look` 的回答也算進來（[283 §4.77](../28-agent-testing/283-agent-lessons-town-and-host.md)） |
| `cart_put`、`cart_take` | `act.item` | 背包鍵、`amount` | D |
| `allocate_stat`、`allocate_skill` | `act.allocate.stat`／`skill` | `stat`、`amount`／`skillId` | A |
| `pet_feed`、`homunculus_feed`、`homunculus_rest`、`mercenary_dismiss`、`companion_attack` | `act.companion` | 無；`mercenary_dismiss` 直接解除傭兵契約，不再詢問；`companion_attack` 帶 `which`（`homunculus`／`mercenary`）、`target` | A／D |
| `party_create` | `act.party` | `name`（最多 23 位元組）。已有隊伍回 `InParty`，隊名有人用回 `NameTaken` | D：伺服器回覆建立成功 |
| `party_share` | `act.party` | `exp`（`even`／`each`）、選填 `items`（`even`／`each`，不寫就不動；沒有 `party_info.items` 的舊版不能寫）。只有隊長能改；等級差超過 15 回 `LevelsTooFar` | D：伺服器送來新的分配方式 |
| `party_leave` | `act.party` | `party`（要離開的隊名，和現在的不同回 `StaleStep`；不在隊伍裡就是 no-op）。隊長離開，整隊解散 | D：伺服器送來自己離隊 |
| `party_invite` | `act.party` | `name`（角色名稱）。只有隊長能用 | D：對方答應。拒絕回 `Declined`。伺服器不會通知對方一直沒答覆，等 20 秒後結案 |
| `party_answer` | `act.party` | `party`（邀請上的隊伍名稱，不同就回 `StaleStep`）、`accept` | D：答應時要看到自己進了那個隊伍；婉拒時送出就算完成 |

**鑑定。** 流程是 `use_item`（放大鏡 611、新手放大鏡 12325）或對自己 `cast_unit` 技能 40 → 伺服器送來清單 → `identify` 選一件 → 伺服器回覆結果。一個放大鏡只鑑定一件，清單出現時才扣掉；沒有未鑑定的東西就不會有清單，放大鏡也不扣。用鑑定技能時，清單出現就算那筆施放完成。清單開著時伺服器不受理其他技能（`upstream/rathena/src/map/clif.cpp` 的 `menuskill_id`），所以一定要回答或用 `pick_cancel` 關掉。換地圖或倒下時，伺服器和客戶端都會把清單收掉，還沒答完的 `identify` 遇到換地圖以 `MapChanged` 結案，遇到倒下則等不到回覆，照逾時處理。`identify` 的拒絕：清單沒開是 `NotReady`，東西不在清單裡是 `StaleStep`，伺服器說鑑定失敗是 `ServerRefused`；已經鑑定過的回 `NoOp`。

**製作。** 製箭（技能 147）、製藥、打鐵和料理都會送來一份物品清單，用 `make` 選一樣，不做就 `make_cancel`。流程是對自己 `cast_unit` → 清單出現，那筆施放就算完成 → `make`。伺服器一次施放只收一次回答，答完清單就關，要再做得重新施放（`upstream/rathena/src/map/clif.cpp` 的 `clif_parse_SelectArrow`）。製箭清單裡列的是材料，不是箭：伺服器只列背包裡沒穿戴、鑑定過的材料，選了就用掉一個，給的箭看配方。伺服器不回製箭的成敗，所以改看背包；製藥和打鐵有結果封包（0x018f），`made` 是 `false` 代表做失敗，材料照樣沒了。清單開著時不能放其他技能。換地圖或倒下時，伺服器和客戶端都會收掉清單，還沒答完的 `make` 遇到換地圖以 `MapChanged` 結案。`make` 的拒絕：清單沒開是 `NotReady`，東西不在清單裡是 `StaleStep`。打鐵時可以多放的屬性石和星星碎片沒有開放，外掛做出來的一律不加。

**精煉。** 走到精煉 NPC 旁邊 `dialog_talk`，把對話按完，精煉視窗就會打開（`refine.open`）。之後 `refine_put` 放裝備 → 看 `refine.materials` 挑材料 → `refine_do` → 要再精煉就用新的 `fingerprint` 再送一次 `refine_do`，不用重新放。視窗開著時伺服器不受理走路、攻擊、換裝和用技能（rAthena `pc_cant_act2`），所以要精煉的裝備得先脫下來再去找 NPC，做完一定要 `refine_close`。換地圖時視窗會自己關掉。`refine_do` 會花錢也可能弄壞裝備，照付款的規矩：結果不明的那一筆不會重送，會先比對材料有沒有少，對帳前也不接受下一筆交易；手續費算進玩家的花費上限。伺服器不收的請求不會有任何回覆，所以送出前 client 會先檢查，拒絕的代碼：視窗沒開、裝備穿著或沒鑑定是 `NotReady`；裝備標成最愛，或要用的材料、祝福有一堆標成最愛，是 `ProtectedItem`；裝備是壞的是 `Damaged`；視窗裡放的是別件、材料不在清單裡是 `StaleStep`；材料或祝福不夠是 `MissingItem`；這件不能再精煉、這個精煉值不能用祝福是 `InvalidTarget`；錢不夠是 `NotEnoughZeny`，超過 `maxTotal` 或玩家的上限是 `BudgetExceeded`。

**插卡。** 裝備要先脫下來，也要鑑定過。`InvalidTarget` 代表沒有空的洞，或卡片不能插在這個部位；卡片不見了是 `StaleFingerprint`，裝備或卡片標成最愛是 `ProtectedItem`。卡片能插在哪裡看它的 `equipSlots`，但剛撿到的卡片要等下次進遊戲才有這個值，之前是 0，client 也就沒辦法先擋。這時伺服器不會回答。client 和等不到回覆的交易一樣，送出滿 10 秒後再等一次對時的回覆，卡片還在原來那一格就以 `NoEffect` 結案，不在就是 `Unknown`。卡片插上去拿不下來，所以不像存倉，15 秒沒動靜還不能當作沒發生。

**以物易物。** 和打開一般商店一樣用 `dialog_talk`，有些 NPC 要先選選單。`shop.mode` 是 `barter` 時用 `barter_buy`，不想買就 `shop_close`。`barter_buy` 的拒絕：不是這種店或列對不上是 `StaleStep`，要交出的東西不夠是 `MissingItem`，其他和 `shop_buy` 相同。代價是裝備時，伺服器自己挑一件，不看有沒有插卡；背包裡同一種裝備只要有一件插了卡、精煉過、有附加能力或標成最愛，client 就回 `ProtectedItem`，先把那件存倉再換。材料這類可以疊的東西也看最愛：那一種有一格標成最愛，就不拿它去換。身上任務的說明提到的物品也不換，判斷方式和賣東西時相同（`action_plans.cpp` 的 `cost_refusal`）。

**只能用對話做的。** 八個城鎮的精煉 NPC 都會開視窗，HD 材料也在視窗裡選。馬蘭多的 Clink、Holink 和影子裝備的改造只有對話，沒有對應的動作，要用就照一般對話用 `dialog_choose` 一步一步選。NPC 在哪裡、伺服器的規則見 [53b](../../5-research/53-server/53b-refine-card-barter-server.md)。

`action.submit` 另可帶 `reason`（給人看的短文字，顯示在宿主面板，不影響語意與查重）。票據摘要為 `{operationId,ticketId,kind,args,state,reason,createdMs,updatedMs,expiresMs,result}`。`result` 是遊戲對結果的說明，也就是上表結案欄裡大括號的內容，例如 `{"result":"broken","refine":null,"spent":2000}`；沒有就省略。對帳後才結案的票據、2026-12-29 以前的 client 都沒有這一欄。`state` 為 `Queued`、`Approaching`、`Sent`、`Confirmed`、`Dispatched`、`NoOp`、`Rejected`、`Cancelled`、`TimedOut`、`Unknown`。已送出後逾時：先標 `TimedOut`，經下一次對帳仍不明轉 `Unknown`；對帳得到證據時改為 `Confirmed` 或 `Rejected`。

**等不到回覆的交易。** 買賣、兌換和精煉的回覆沒有寫是哪一筆，有些請求伺服器根本不回。還有一筆在等回覆時，下一筆會被拒絕，代碼是 `Busy: trading` 或 `Busy: refining`，以免晚到的回覆算到別筆頭上。送出滿 10 秒後，client 改等伺服器回答下一次對時（`CZ_REQUEST_TIME2`，每 10 秒送一次）。rAthena 依序處理同一條連線的請求，收到這次對時的回覆，就表示前面那筆不會再有回覆，client 從此可以送新的交易。整段最多約 20 秒。這和票據是兩回事：票據仍是 `Unknown`，同一組操作照樣鎖住，等對帳看到證據、重新登入或玩家確認才結案，程式不會再付一次。`ro_server` 的對時不必排隊，買賣要等地圖處理；地圖卡住超過 10 秒，玩家又在這段時間按了確認並再買一次時，晚到的回覆仍可能算到新的那筆。

`reason` 是英文代碼，後面可接 `: 細節`，例如 `Busy: a dialog is open`。程式只比對冒號前的代碼，細節給人看，用字可能會改。接收端遇到不認得的代碼照原文顯示。`action.check` 的 `reason` 用同一套代碼，已經達到目的時回 `NoOp`。

| 代碼 | 什麼時候 |
| --- | --- |
| `NotReady` | 還沒進遊戲，或這件事的前提不成立：倉庫沒開、沒有手推車、沒有寵物或生命體、角色沒死卻要復活、生命體 HP 低於 80% 不能安息 |
| `ManualInput` | 玩家正在操作。只有 `stop_attack`、`cancel_navigation`、`shop_close`、`storage_close`、`pick_cancel`、`make_cancel`、`refine_close` 不受影響 |
| `Dead`、`Sitting`、`Casting` | 角色倒下、坐著、正在詠唱 |
| `Busy` | 被另一件事占住：導航、修理、瞬移、走近目標、對話開著、交易中、玩家自己的 GPS 在跑，或同一件事已經要求過；人坐在聊天室裡時，走路、攻擊、施法都會回這個 |
| `Stuck` | `move_to` 連續 12 秒沒有前進一格，或導航走不動 |
| `MapChanged`、`SessionLost` | 換了地圖；連線重建過，查不到這筆的下落 |
| `OutOfRange`、`NoPath` | 超出距離；走不到。`maxZeny` 為 0 而只有付費路線時，也回 `NoPath: none that is free` |
| `TargetLost`、`InvalidTarget` | 目標不見了；目標不能打，或不是 NPC |
| `NotEnoughSp`、`NotEnoughZeny`、`NotEnoughPoints` | SP、Zeny、素質點或技能點不夠 |
| `NotLearned`、`Cooldown`、`Interrupted` | 還沒學；冷卻中；詠唱被打斷 |
| `BagFull`、`Overweight` | 格子滿了；太重。細節會寫是背包、倉庫還是手推車 |
| `MissingItem`、`Damaged` | 缺少要用的東西，例如飼料；裝備是壞的，穿不上 |
| `ProtectedItem` | 受保護的物品，不賣或不用（[262 §3](262-client-plugin-platform.md)） |
| `StaleFingerprint`、`StaleStep` | 物品換了；對話已經換頁 |
| `BudgetExceeded` | 超過玩家設定的支出上限。從 `開始.cmd` 開的遊戲是 `設定.yaml` 的 `spending` |
| `ServerRefused` | 伺服器拒絕，沒有更細的原因 |
| `InParty`、`NotInParty`、`NotPartyLeader` | 自己或對方已經在隊伍裡，或對方還有沒答覆的邀請；沒有隊伍；不是隊長 |
| `NameTaken`、`PartyFull`、`Declined`、`Offline`、`LevelsTooFar` | 隊名有人用了；隊伍滿了；對方拒絕，或設定成不收邀請；對方不在線上或沒有這個角色；等級差太多，不能平均分配經驗值 |
| `Superseded`、`Cancelled` | 被新的操作取代；已取消 |
| `LeaseLost`、`StaleEpoch` | 還沒送出就失去控制權，或世代改變 |
| `Disconnected`、`SessionChanged`、`Timeout` | 斷線；登入狀態改變；等不到回覆 |
| `Reconciled`、`NoEffect` | 對帳後確認有發生；確認沒發生 |
| `NoEvidence` | 對帳後仍看不出來，但不涉及金錢，當成沒發生 |
| `ClosedByPlayer` | 玩家在外掛視窗把結果不明的操作結案 |
| `Unsupported`、`InvalidParams` | 這個版本做不到；參數不對 |

`SkillFailed.reason` 沿用這些代碼，另外會有 `NotEnoughHp`、`NotEnoughAp`、`WrongWeapon`，細節附伺服器的 cause 編號（`ro_client/src/game_api/feed_writer.cpp` 的 `skill_failure_reason`）。

取消 `move_to` 只會停止送下一段。已經向伺服器要求的那一段最多 14 格，角色仍會走完。

## 16. 其餘方法的參數（v1.0 定稿）

| 方法 | params → result |
| --- | --- |
| `api.subscribe` 不存在 | 要哪些分區由每次 `api.snapshot`／`api.poll_tick` 的 `sections` 決定，分區集合改變即換流 |
| `api.page` | `{snapshotId,cursor}` → 同快照回覆，`sections.*.data` 為部分記錄，帶 `nextCursor` |
| `query.catalog` | `{domain,ids}` → `{catalogVersion,rows:[{id,aegis,name,…}]}`；monster 另有 `element`、`race`、`size`、`level`、`boss`，item 另有 `category`、`unitWeight`、`slots`、`price`，skill 另有 `target`、`rangeCells`、`maxLevel` |
| `query.path` | `{mapEpoch,from:[x,y],to:[x,y],maxNodes,avoidWarps}` → `{reachable,cells:[[x,y]…],cost}` |
| `query.los` | `{mapEpoch,from,to,range}` → `{clear,inRange}` |
| `query.shop_quote` | `{shopKey,revision,mode,items:[{itemId 或 index,amount}]}` → `{shopKey,revision,zeny,weight,items}`；買用 `itemId`，賣用 `index` |
| `query.route` | `{map,x,y,maxZeny}` → `{reachable,legs,cells,zeny,steps}`，不開始導航；`cells` 同 `nav.cells`，走不到或算不出來是 null |
| `action.check` | 同 `action.submit` 但不帶 `operationId` → `{ok,reason}` |
| `action.submit`、`action.lookup`、`action.cancel` | 見 §7；lookup 帶 `operationId` 或 `ticketId` → 票據摘要 |
| `action.pending` | `{}` → `{operations:[票據摘要]}` |
| `control.acquire`／`heartbeat`／`release` | `{}`／`{controlEpoch}`／`{controlEpoch}` → `{controlEpoch,leaseMs,payLeft,payOnce}`／`{leaseMs,payLeft,payOnce}`／`{}` |
| `profile.commit` | `{expectedProfileEpoch,candidateId,mode,permissions:[],summary}` → `{status,profileEpoch,mode}`，`status` 為 `committed`／`awaiting_confirmation`／`rejected`／`pending_operations` |
| `profile.status` | `{candidateId?}` → 同上 |
| `session.login` | `{user?,password?}`，省略時用玩家已提供給 Client 的帳號 → `{}`；結果看 `login` 分區 |
| `session.select_server`／`submit_pin`／`char.select` | `{index}`／`{pin}`／`{slot}` → `{}` |
| `char.create` | `{slot,name,race,sex,hairStyle,hairColor}` → `{}` |
| `ui.register_panel` | `{panelId,title,controls:[{id,type,label,options?}]}`，`type` 為 `button`／`select`／`toggle`。控制項最多 32 個。`select` 的選項 1～64 個，每個最多 96 位元組（約 32 個中文字），不能有控制字元、零寬字元或文字方向標記。有一項不合就整個拒絕（`InvalidParams`），不會有面板（`plugin_ui.cpp` 的 `check_panel`） |
| `ui.update_panel` | `{panelId,revision,rows:[{type,…}],values?}`，`values` 是 `{controlId: 目前的值}`，`toggle` 用布林，`select` 用其中一個選項；`type`：`text{text,tone}`、`pair{label,value,tone}`、`bar{label,value,max,tone}`、`table{columns,rows}`、`controls{ids}`；`tone`：`normal`／`good`／`warn`／`bad`／`dim` |
| `ui.publish_overlay` | `{mapEpoch,marks:[{shape,x,y,radius?,label?,tone}]}`，`shape`：`cell`／`circle`／`path`（`cells`） |
| `cmd.register`／`input.register_action` | `{name,help}`／`{actionId,label,defaultKey?}` |

`observe → active` 的玩家確認有兩種：遊戲內確認視窗，或玩家啟動 Client 時自己帶上 `--plugin-allow-active <外掛 id>`（只對那次執行、那個外掛有效）。外掛沒有任何方法可以代替玩家確認。`--control` 送進來的點擊也不算玩家，除非玩家另外加 `--control-may-grant`（測試用）。確認視窗的內容出現或改變後 0.5 秒內的「允許」不算數，免得玩家正在點別的東西時誤按。

---

## 附錄 A　Codex 複審與決議紀錄（2026-12-23，Gemini 已確認納入正文）

本附錄記錄對 261～267 的靜態複審與討論過程；A1～A6 決議均已寫回 262、264、265、266、267 正式章節，驗收情境待實作階段執行。保留外部 Python 程序、Client 不解析玩家 YAML、一般偏好免重複確認，以及同一條 IPC 連線可在長輪詢期間處理停止與續約的設計。

### A1　宿主是否應限制支出（高，設計取捨）

[262 §3](262-client-plugin-platform.md) 與本文 §3 把細部補給預算交給 Agent。若玩家有 1,000 萬 Zeny、單趟預算 5 萬，而 Agent 算錯數量並提出 500 萬的購買請求，餘額、權限和商品都可能通過。防重票據也擋不住第一筆金額錯誤的操作。

**建議修改 262 §3、266 §3 與 §7。** 玩家在宿主授權頁另設通用支出上限，Agent 繼續管理 [265](265-agent-control-files.md) 的買藥數量、賣店清單及更嚴格的單趟預算。宿主不讀 YAML。下列數值只用於測試，實際上限由玩家確認。

| 宿主限制 | 示例 | 派送前檢查 |
| --- | ---: | --- |
| 單筆支出上限 | 30,000 | 依最新報價與數量重算整筆總價，包含多品項及費用 |
| 本次授權累計支出上限（用 `--plugin-policy` 時只算這一次執行，不寫檔） | 50,000 | 已確認支出＋其他未決預留＋本筆支出不得超限。未決預留在送出時就寫進 `preferences.plugins.json`，client 中途結束也算已花掉 |
| 最低剩餘金額 | 5,000 | 目前已確認餘額扣除尚未反映的預留及本筆支出後不得低於底線 |

以伺服器、帳號、角色、外掛及玩家核准的預算週期記帳。購買、修理與付費導航共用限額。檢查、查重與預留放在同一臨界區，成功轉為實支，確定拒絕才釋放，Unknown 留待對帳。重載設定、換租約或重啟外掛不能重置額度。若宿主重啟後無法還原，先對帳並重新授權。一般清單及數量調整在上限內免彈窗，放寬宿主限制才重新確認。

**驗收**　500 萬單筆請求應在送包前被拒絕。兩筆各 3 萬同時提交，第一筆未決時第二筆不得通過。首筆重送只保留一份預留。同一額度內修改購買數量不重複詢問。

### A2　執行模式切換與未決交易（高，契約矛盾）

[262 §3](262-client-plugin-platform.md) 與 [265 §6](265-agent-control-files.md) 要求從 observe 轉 active 時由宿主確認。先前 §7 第 5 項只檢查既有授權及未決票據，可能讓已取得操作權限的外掛透過重載直接開始操作。

**建議以這張表修訂 266 §7、§9，再同步 262、265 與 [267 §5](267-python-agent-implementation.md)。** 分開記錄已授予權限、目前執行模式與操作租約。

| 操作 | 宿主處理 |
| --- | --- |
| 同模式修改門檻、技能順序或限額內補給 | 無未決消耗時原子換版。有未決消耗時保留舊版，待核對後重驗 |
| observe → active | 即使權限齊全仍須玩家明確確認。確認綁定角色、generation、candidateId 與候選內容，拒絕或過期維持 observe。成功後仍須另取租約 |
| 申請新權限或提高支出上限 | 拒絕未授權部分，引導玩家至宿主管理頁。外掛不能自報已確認 |
| active → observe、撤權或緊急停止 | 立即停派、撤銷租約、遞增 controlEpoch 並清除舊候選。未決票據留在 SessionLedger，不等待對帳。緊急停止之後 `--plugin-allow-active` 也失效，外掛要再操作就得在遊戲裡問玩家 |

若同一次重載同時要求降權與修改交易規則，先執行降權，再獨立處理設定換版。設定驗證失敗不得恢復舊的 active 狀態。重試同一 candidateId 只可查回原提交結果，不能重新啟動已停用的代理。

**驗收**　已具全部權限的 observe 外掛自行提交 active，玩家未確認前不得送出動作。購買已送出時按停止，當幀不得再派送；稍後收到扣款回覆只更新帳本。

### A3　情境範本與玩家覆寫順序（中，文件矛盾）

先前 [264 §4.1](264-agent-job-profiles.md) 仍寫情境最後套用，[265 §2](265-agent-control-files.md) 已將情境移至玩家全域及角色設定之前。建議採用 265 的順序，避免內建王戰範本反向改掉玩家的技能選擇。

**建議將 264 第 88 行改為下列文字。**

> 3. **Profile** 依 [265 §2](265-agent-control-files.md) 的唯一順序載入。職業、流派及情境提供預設值，玩家全域、角色方案與本趟設定可依規則覆寫。鎖定禁令、消耗上限及最低保留量另依保護規則合併。

另請確認同名檔案語意。建議首版維持「查找時首個存在的檔案整份取代」，在 265 明示不會自動繼承同路徑的內建檔。只想改少量欄位時，另取檔名，例如依序引入 encounters/baphomet.yaml 與 encounters/baphomet_local.yaml，兩者用同一個目標條件，後者只提供差異。陣列仍整串替換。

**驗收**　相同一般欄位在內建王戰、玩家全域、角色方案各設不同值，角色值應勝出。移除角色欄位後回到全域值，退出王戰後不得殘留情境專用規則。

### A4　交易與配點權限是否拆細（中，新增提案）

粗粒度的 act.shop 無法表達「可以買藥但禁止出售」，act.storage 也無法表達「只存不領」。建議同步修訂 [262 描述檔及授權表](262-client-plugin-platform.md)、本文 §3、265 載入檢查與 267 的能力預覽。

| 現有權限 | 建議獨立授予的權限 |
| --- | --- |
| act.shop | act.shop.buy、act.shop.sell、act.shop.repair |
| act.storage | act.storage.deposit、act.storage.withdraw |
| act.allocate | act.allocate.stat、act.allocate.skill |

讀取報價與庫存另用唯讀權限，不能因可查詢就允許交易。若尚未發布，直接採用細分名稱。若已有舊版授權，升級時不得自動展開為全部子權限。付費傳送另核對支出授權，配點仍保留 [263 §6](263-client-agent.md) 的逐筆確認。

**驗收**　只授予買入與存入，賣出及領出必須在宿主拒絕。調整 YAML 或改走其他 IPC 命令不能擴權，唯讀預覽仍可顯示缺少哪項權限。

### A5　Console 與其他介面的分工（低，建議維持現況）

[267 §3～§4](267-python-agent-implementation.md) 已讓 Console 與遊戲面板共用 DashboardView 和 CommandBus。首版不需要新增 Web Server。未來若增加 Web UI，沿用同一份顯示模型及命令仲裁，另行設計連線授權，不允許每個畫面分別持有操作租約。

**驗收**　Console 暫停後，遊戲面板應顯示相同狀態。兩邊同時按開始只能產生一次租約申請，關閉畫面不得自行恢復任務。

### A6　長輪詢與來源連結（低，修正引用）

同意本文 §6 將 api.poll_tick 設為非阻塞待喚醒請求。原第 70 行顯示 control_server.cpp，連結卻指向標頭。改連 [control_server.cpp](../../../ro_client/src/control/control_server.cpp#L275) 的 `Server::wait_event`，並保留既有 MCP 行為。

**驗收**　在長輪詢尚未到期時，從同一連線分別提交心跳、取消與釋放，確認宿主可先處理這些命令，並依請求 ID 正確配對回覆。

### Gemini 複審決議回填（2026-12-23）

| 項目 | 決議 | 理由與已同步更新章節 |
| --- | --- | --- |
| **A1** | **採納** | 宿主設粗粒度通用支出保險絲（單筆、累計、最低保留餘額）且不讀 YAML，既能防外部 Agent 算錯金額花光家產，又維持限額內改 YAML 免彈窗。已寫回 [262 §3](262-client-plugin-platform.md)、本文 §3／§7 |
| **A2** | **採納** | 分離權限、模式與租約可防止已獲權限的 `observe` 外掛藉重載自行切入 `active`，且確保停止／降權零延遲優先於對帳。已寫回 [262 §3](262-client-plugin-platform.md)、[265 §6](265-agent-control-files.md)、本文 §7、與 [267 §5](267-python-agent-implementation.md) |
| **A3** | **採納** | 統一以 265 的合併順序為準，並明示同名引入檔整份取代與 `*_local.yaml` 差異寫法。已寫回 [264 §4.1](264-agent-job-profiles.md) 與 [265 §2](265-agent-control-files.md) |
| **A4** | **採納** | 趁 v1 未發布直接拆細為 `act.shop.buy/sell/repair`、`act.storage.deposit/withdraw`、`act.allocate.stat/skill`，滿足「只買不賣、只存不領」的常見安全設定。已寫回 [262 §2～§3](262-client-plugin-platform.md)、[265 §5～§6](265-agent-control-files.md)、本文 §3、[267 §6](267-python-agent-implementation.md) |
| **A5** | **採納（維持現況）** | Textual Console 與遊戲面板共用 `DashboardView`／`CommandBus` 已足夠，首版不開 Web Server 避免多端搶租約 |
| **A6** | **採納** | 已將本文 §6 連結精確指向 `control_server.cpp#L275`（`Server::wait_event`），並將宿主啟動 `ro_agent` 的 `args: ["--host-stdin"]` 同步補入 [262 §2](262-client-plugin-platform.md) |
