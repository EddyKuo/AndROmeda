# RoServer.Core/World

世界與地圖：所有地圖和線上玩家的索引、啟動時讀好的資料表、一張地圖一個佇列的執行緒模型、地圖上的格子與單位、視野、尋路、刷怪、進場封包順序。

## 內容

### 世界與資料

| 檔案 | 實作的功能 |
| --- | --- |
| `GameWorld.cs` | `GameWorld` 是所有地圖與線上玩家的索引，也是公會、隊伍、副本等服務的所在；`GameData.Load` 依固定順序讀入所有資料表 |
| `GameWorld.CharVariables.cs`、`GameWorld.Variables.cs` | 永久角色變數與腳本變數的存取點 |
| `GameWorld.DynamicNpcs.cs` | 只有一個角色看得到的 NPC 複本（`duplicate_dynamic`） |
| `GameWorld.Fame.cs` | 名聲排行榜 |
| `GameWorld.Instances.cs` | 建立與移除副本地圖 |
| `GameWorld.LoginRequests.cs` | 請登入端封鎖或解除帳號的要求 |
| `GameWorld.M5.cs` | 成就與氏族服務 |
| `GameWorld.Social.cs` | 隊伍、好友與聊天室服務 |
| `AtCommandLog.cs` | GM 指令使用紀錄 |
| `PlayerConfiguration.cs` | client 設定視窗的勾選項（例如是否公開裝備） |

### 地圖執行與狀態

| 檔案 | 實作的功能 |
| --- | --- |
| `MapActor.cs` | 一張地圖一個工作佇列加計時器，一次只做一件事；提供 `Post`、`Ask`、`Request`、`AddTimer`、`CheckAccess` |
| `MapInstance.cs` | 一張地圖上的單位、視野與移動，只能在自己的 `MapActor` 上碰 |
| `MapInstance.Blocks.cs` | 把單位依區塊分組，決定範圍搜尋的順序 |
| `MapInstance.DynamicMobs.cs` | 有玩家在的地圖才放出魔物 |
| `MapInstance.Npcs.cs` | 地圖上的 NPC 與踩到就觸發的範圍 |
| `MapInstance.Instances.cs` | 這張地圖屬於哪個副本 |
| `MapInstance.Social.cs` | 地圖上的聊天室與隊伍資訊 |
| `MapInstance.BossMarks.cs` | 在小地圖標出全地圖的 MVP 與 BOSS，這是 ro_server 自己的功能 |
| `MapLoopStats.cs` | 每個地圖迴圈的耗時統計，供 MCP 的 `map_loop` 查詢 |

### 進出、移動與刷怪

| 檔案 | 實作的功能 |
| --- | --- |
| `EnterSequence.cs` | 進入地圖時送給玩家的封包與順序 |
| `UnitMapLifecycle.cs` | 單位進入與離開地圖的固定步驟 |
| `PathSearchPort.cs` | 尋路與直線可達判斷 |
| `Spawner.cs` | 依刷怪設定放出魔物並安排重生 |
| `NpcRegistry.cs` | 全伺服器 NPC 的索引（依編號、名稱、地圖） |
| `NpcMapflag.cs` | 處理 NPC 檔裡的 mapflag 行 |
| `MapFlags.cs` | 每張地圖的旗標（禁止傳送、PvP、攻城等） |
| `Walls.cs` | 腳本放的隱形牆 |
| `Weather.cs` | 地圖天氣特效 |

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
