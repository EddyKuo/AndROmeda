# AI 與自動化

## 1. AI 狀態與 `@ai_seq`（`src/AI.pm`）

- 三種狀態常數：`AI::OFF = 0`、`AI::MANUAL = 1`、`AI::AUTO = 2`（預設 `AUTO`；命令列 `--ai=on|manual|off`）。
- 核心資料結構是一個**堆疊式佇列** `@ai_seq`（動作名稱）與平行的 `@ai_seq_args`（參數 hashref）：
  - `AI::queue($action, $args)` → `unshift` 到最前面（最新排入的最先處理）。
  - `AI::dequeue` → `shift`；`AI::action` / `AI::args` 取目前項目；`AI::inQueue(...)`、`AI::findAction`、`AI::is(...)`、`AI::isIdle`、`AI::clear(...)`、`AI::suspend`。
- 模組說明寫明這是「Helper functions for managing @ai_seq」，並希望未來把 AI 管理移到 Actor 等套件。
- 常用包裝：`ai_route`（→ `$char->route`）、`attack`、`ai_skillUse`/`ai_skillUse2`、`ai_talkNPC`、`ai_useTeleport`、`sit`/`stand`/`take`/`gather`、`ai_storageAutoCheck`、`shouldStartAutoStorage/Sell/Buy`、`cartGet`/`cartAdd`、`ai_getAggressives` 等。

## 2. 每圈 AI：`AI::CoreLogic::iterate()`（`src/AI/CoreLogic.pm`）

由主迴圈在 `IN_GAME` 且 `timeout{ai}` 到期時呼叫。整理實際呼叫順序：

**準備階段**（不論 AI 狀態）
`processWipeOldActors` → `processActorAvoid` → `processGetPlayerInfo` → `processMisc` → `processReAddMissingPortals` / `processPortalRecording` → hook `AI_start` → 若 `AI::OFF` 直接 return。XKore 下首次會 `injectAdminMessage` 歡迎訊息。

**MANUAL 也會跑**（hook `AI_pre/manual`）
`processClientSuspend` → `processLook` → `$char->processTask('NPC')` → `processEquip` → `processDrop` → `processEscapeUnknownMaps` → `processTask("sitting"/"standing"/"teleport")` → `AI::Attack::process()` → `processSkillUse` → `processAutoCommandUse` → （AUTO 時）`processSitAuto`、`processAutoAttack` → `processTask("route")`（錯誤回呼處理 MapRoute/Route 的 `CANNOT_CALCULATE_ROUTE` / `TOO_MUCH_TIME`）→ `processTake` → `processTask('move')` → `processAutoItemUse` → `processAutoSkillUse` → `processFeed`。

**AUTO 才跑**（hook `AI_pre`）
`ChatQueue::processFirst` → `processDcOnPlayer` → `processDeal` / `processDealAuto` → `processPartyAuto` / `processPartyShareAuto` → `processGuildAutoDeny` → `processDead` → `processTransferItems` → `processCartAdd` / `processCartGet` → `processAutoMakeArrow` → `processStartAutoStorageBuySell` → `processAutoStorage` → `processAutoSell` → `processAutoBuy` → `processAutoCart` → hook `AI_middle` → `processLockMap` → `processRescueSlave` → `processRandomWalk*` → `processMoveNearSlave` → `processFollow` → `processSitAutoIdle` / `processSitAuto` → `processPartySkillUse` → `processMonsterSkillUse` → `processAutoEquip` → `processAutoAttack` → `processItemsTake` / `processItemsAutoGather` / `processItemsGather` → `processAutoTeleport` → `processAllowedMaps` → `processAutoResponse` → `processAvoid` → `processSendEmotion` → `processAutoShopOpen` / `processAutoBuyerShopOpen` → `processRepairAuto` → `processSendIgnoreAll`，最後處理 `$cmdQueue`。

（`processAutoBreakTime` 已註解「moved to a plugin」→ `plugins/breakTime/`。）

`src/AI/CoreLogic.pm` 共 73 個 `sub`。攻擊邏輯在 `src/AI/Attack.pm`（`process`、`main`、`shouldAttack`、`giveUp`、`find_kite_position`、`resolve_movetoattack_pos`、接近目標失敗的追蹤與重置…）。

## 3. Slave（生命體／傭兵）

- `src/AI/SlaveManager.pm`：主迴圈每圈 `AI::SlaveManager::iterate()`。
- `src/AI/Slave.pm`、`src/AI/SlaveAttack.pm`、`src/AI/Slave/{Homunculus,Mercenary}.pm`；Actor 端 `src/Actor/Slave/*`。
- Slave 有自己的 `slave_ai_seq` / `slave_ai_seq_args`（`Actor::processTask` 依 `isa('Actor::You')` 決定用哪組）。
- config.txt 有「Mercenary Support」「Homunculus Support」區段與 `homunculus_hunger` 等自動餵食設定。

## 4. Task 框架（`src/Task.pm`、`src/TaskManager.pm`、`src/Task/*`）

- 文件指向 wiki「AI subsystem and task framework overview」。
- Task 狀態：`INACTIVE`（剛建立）、`RUNNING`、`INTERRUPTED`、`STOPPED`、`DONE`。
- 優先權常數：`LOW_PRIORITY`、`NORMAL_PRIORITY`、`HIGH_PRIORITY`、`USER_PRIORITY`（說明：常數間差至少 100、數值越大越優先）。
- 建構參數：`name`、`priority`、`mutexes`（互斥資源清單）。
- `TaskManager::reschedule`：讓**同時執行的 task 不衝突**；mutex 衝突時高優先權者勝。註解說明此演算法不追求最優解、但夠用。`iterate()` 每圈重排並執行一次所有 active task。
- 兩種使用方式並存：
  1. 全域 `$taskManager`（主迴圈 `$taskManager->iterate()`）。
  2. 放進 `@ai_seq`，由 `$char->processTask('route'|'move'|'sitting'|'teleport'|'NPC'...)` 驅動（`src/Actor.pm::processTask`：INACTIVE 時 `activate()`，每圈 `iterate()`，DONE 時從 ai_seq 移除正確那一筆——註解說明 Route 卡住時可能先推入新序列再結束）。
- 現有 Task 類別：`CalcMapRoute`、`MapRoute`、`Route`、`Move`、`FollowActor`、`SitStand`、`TalkNPC`、`UseSkill`、`Teleport`（`Teleport/Random.pm`、`Teleport/Respawn.pm`）、`Wait`、`Timeout`、`Function`、`Chained`、`WithSubtask`、`CheckPoints`、`ErrorReport`、`Testing`。

## 5. Actor 模型

- `src/Actor.pm` 基底；`Actor::You`（自己，`$char`）、`Player`、`Monster`、`NPC`、`Pet`、`Portal`、`Party`、`Item`、`Elemental`、`Unknown`、`Slave`（含 `Slave/*`）。
- `src/ActorList.pm`：`$monstersList`、`$playersList`、`$npcsList`、`$portalsList`、`$petsList`、`$slavesList`、`$elementalsList`、`$itemsList`，在 `finalInitialization` 建立並掛 `onAdd`/`onRemove`/`onClearBegin` 事件。
- `src/InventoryList.pm` 與 `src/InventoryList/*`：背包、倉庫、手推車、商店列表。
- 換圖時 `initMapChangeVars`（`src/functions.pl`）清空所有 actor list、交易、聊天室、商店等狀態並呼叫 hook `packet_mapChange`。

## 6. 尋路與地圖

- `src/Field.pm` 提供 `isWalkable`、`isSnipable`、`checkLOS`、`canAttack`、`checkPathFree`、`closestWalkableSpot`、`calcRectArea`，底層呼叫 XS 模組 `PathFinding`（`src/auto/XSTools/PathFinding/algorithm.cpp`）。
- 跨地圖：`Task::CalcMapRoute` / `Task::MapRoute` 使用 `tables/portals.txt` 與編譯後的 portals LOS（`portalsLOS.txt`；啟動時 `initPortalsDatabase` 檢查是否需要重新編譯，損毀會自動刪除重建）。
- `control/routeweights.txt` 調整地圖權重；config 的 `route_teleport*`、`route_warpByItem*` 允許用瞬移／傳送道具縮短路徑。

## 7. 指令系統

`src/Commands.pm`（9,177 行）以 `register([名稱, 說明, \&handler], ...)` 登記主控台指令（例：`a` 攻擊、`consoleopen`/`consoleclose`）。外掛也可 `Commands::register` 新增指令（例：xConf 的 `iconf`/`mconf` 等）。
