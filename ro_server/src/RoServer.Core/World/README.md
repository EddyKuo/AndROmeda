# RoServer.Core/World

世界與地圖：所有地圖和線上玩家的索引、啟動時讀好的資料表、一張地圖一個佇列的執行緒模型、地圖上的格子與單位、視野、尋路、刷怪、進場封包順序。

## 內容

- `GameWorld.cs` — `GameWorld`（地圖表、線上玩家索引，以及公會、隊伍、副本等服務的所在）和 `GameData`（`GameData.Load` 依固定順序讀所有資料表）。其他主題拆在 `GameWorld.*.cs`：角色變數、動態 NPC、名聲、副本地圖、登入請求、M5 系統、社交、腳本變數。
- `MapActor.cs` — 一張地圖一個工作佇列加一個計時器堆，一次只執行一件事。`Post`、`Ask`、`Request`、`AddTimer`、`CheckAccess`。
- `MapInstance.cs` — 一張地圖的即時狀態，只能在自己的 `MapActor` 上碰。拆出 `MapInstance.Blocks.cs`（區塊索引與視野掃描順序）、`.DynamicMobs.cs`（有玩家才有魔物）、`.Npcs.cs`、`.Instances.cs`、`.Social.cs`、`.BossMarks.cs`。
- `UnitMapLifecycle.cs` — 單位進出地圖的固定步驟。
- `EnterSequence.cs` — 進入地圖時送給玩家的封包和順序。
- `PathSearchPort.cs` — 尋路。
- `Spawner.cs` — 刷怪。
- `NpcRegistry.cs`、`NpcMapflag.cs` — 已放置的 NPC 索引；NPC 檔裡的 mapflag 行。
- `MapFlags.cs`、`Walls.cs`、`Weather.cs` — 地圖旗標、看不見的牆、天氣。
- `MapLoopStats.cs` — 每個地圖迴圈的耗時，給 MCP 的 `map_loop` 查詢。
- `PlayerConfiguration.cs`、`AtCommandLog.cs` — client 設定勾選項；GM 指令記錄。

## 從哪裡開始看

`MapActor.cs` → `MapInstance.cs` → `GameWorld.cs`（先看 `GameWorld`，再看檔尾的 `GameData`）→ `EnterSequence.cs`。

## 怎麼修改

- 讀寫 `MapInstance` 狀態的方法先呼叫 `Actor.CheckAccess()`，不在自己的佇列上執行會丟例外。
- 地圖不能 `Ask` 另一張地圖（會死鎖）；跨地圖用 `Post`（不等結果）或 `Request`（結果排回自己的佇列）。唯一能等地圖的是 `npc-events` 佇列（`WaitsOnMaps = true`），地圖不能等它。`RoServer.Architecture.Tests` 的 `CrossActorWaitRules` 會檢查。
- 沒有固定的 tick：走路、詠唱、狀態到期都排成計時器，計時器堆的順序跟 rAthena 一致，不要改成別的資料結構。
- 時間從 `Clock`（`IGameClock`）或 `WallClock` 讀，不直接讀系統時間（`WallClockRules`）。
- 新資料表在 `GameData` 加屬性，並在 `GameData.Load` 依相依順序載入。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~MapActorTests|FullyQualifiedName~MapInstanceTests|FullyQualifiedName~MapBlockOrderTests|FullyQualifiedName~PathSearchTests|FullyQualifiedName~EnterSequenceTests|FullyQualifiedName~Wave0ActorSafetyTests"
dotnet test ro_server/tests/RoServer.Architecture.Tests
```

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§5.1 每張地圖獨立的 Actor 迴圈、§5.2 跨 Actor 通訊規則
- [258 ro_server 設計](../../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.2 一張地圖一個佇列、§5.3 沒有固定的 tick
