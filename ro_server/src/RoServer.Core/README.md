# RoServer.Core

遊戲規則本體：地圖與執行緒模型、單位、移動、戰鬥、技能、狀態、物品、經濟、社交、任務、副本、成就，以及啟動時讀進來的 rAthena 資料。`RoServer.GameApi` 的實作也在這裡（`Api/`）。只引用 `RoServer.GameApi`、`RoServer.Protocol` 和 YamlDotNet，不認識腳本、網路和資料庫。

## 內容

- `World/` — `GameWorld`（所有地圖和線上玩家）、`GameData`（啟動時讀好的資料表）、`MapActor`（一張地圖一個佇列）、`MapInstance`（一張地圖的格子和單位）、進場順序、刷怪、尋路。
- `Units/` — `Unit` 和子類別：玩家、魔物、NPC、寵物、生命體、傭兵、精靈，以及魔物 AI。
- `Battle/` — 普攻與傷害公式、PvP、攻城、決鬥、戰場。
- `Skills/` — 技能，一個技能一個 `SkillImpl` 類別，依職業分檔；詠唱流程 `UnitSkill`；地面技能 `SkillUnits`。
- `Status/` — 能力值計算、狀態異常、物品 bonus、經驗、自然回復。
- `Items/` — 背包、倉庫、手推車、交易、擺攤、信件、精煉、各種道具視窗、`EconomyCommit`。
- `Economy/` — 商城點數、銀行、限量商店與以物易物商店。
- `Social/` — 隊伍、好友、公會、城堡、氏族、婚姻、名聲排行、聊天室。
- `Quests/`、`Instances/`、`Achievements/` — 任務、副本、成就。
- `Data/` — 讀 rAthena 的 YAML、conf、`map_cache.dat`，一張表一個類別。
- `Primitives/` — 各子系統共用的 rAthena 常數。
- `Api/` — `GameApiFacade` 和各組 `*ApiService`，把 Game API 呼叫排進地圖佇列。
- `RoServer.Core.csproj` — 專案檔：引用 `RoServer.GameApi`、`RoServer.Protocol` 與 YamlDotNet。
- `IClient.cs` — 對連線的唯一要求：送封包、斷線。
- `Time.cs` — `IGameClock`（`SystemClock`、測試用的 `ManualClock`）、`WallClock`、亂數介面 `IRandom`。

## 從哪裡開始看

1. `World/MapActor.cs`、`World/MapInstance.cs`：所有規則都在地圖佇列上執行，先懂這個。
2. `World/GameWorld.cs`：`GameWorld` 和 `GameData.Load`（資料表載入順序）。
3. `Units/Unit.cs`、`Units/Player.cs`。
4. 依功能進入 `Battle/`、`Skills/`、`Status/` 等資料夾。

## 怎麼修改

- 碰地圖狀態的程式要在該地圖的 `MapActor` 上執行；地圖之間只能 `Post` 或 `Request`，不能 `Ask` 另一張地圖（`RoServer.Architecture.Tests` 的 `CrossActorWaitRules`）。
- 不直接讀系統時間（`DateTime.Now`、`Stopwatch` 等），經過 `IGameClock` 或 `GameWorld.WallClock`（`WallClockRules`）。
- 需要資料庫或腳本時，在 Core 定義介面（例如 `Social/IGuildStore.cs`、`Items/ICharVariables.cs`），由 `RoServer.Bootstrap` 或 `RoServer.Modules.Persistence` 實作。
- `Primitives/` 不引用其他 Core 資料夾，`Data/` 只能引用 `Primitives/`（`CoreLayerRules`）。
- 命名空間跟資料夾一致：`RoServer.Core.<資料夾>`。
- 程式註解會寫出對照的 rAthena 檔案與行號，改規則前先對照那段來源。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests
dotnet test ro_server/tests/RoServer.Architecture.Tests
```

## 相關文件

- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)
- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§5 遊戲迴圈與執行緒模型、§6 資料來源
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§6 技能、狀態、物品 bonus
- [426 ro_server 與上游 rAthena 差異分析](../../../docs/4-status/42-coverage/426-rathena-diff.md)
