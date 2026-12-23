# RoServer.Npcs

把腳本引擎的結果放進遊戲世界：啟動時載入所有 NPC 檔，把傳點、商店、腳本 NPC 放到地圖上，接上點擊與踩到觸發區的呼叫，執行沒有玩家的腳本事件，以及副本 NPC 的複製。只引用 `Core`、`GameApi`、`Scripting`。

## 內容

- `NpcSetup.cs` — `NpcSetup.Load` 解析 NPC 檔、檢查指令（`strict` 模式下有問題就停止啟動）、放置 NPC；`Start` 觸發 `OnInit` 等事件；`NpcFileAsync` 重新載入單一 NPC 檔。也建立 `npc-events` 佇列：`OnInit`、`OnTimer`、時鐘事件、`donpcevent` 這類沒有玩家的腳本都在這裡跑，它可以等地圖，地圖只能 `Post` 給它。
- `InstanceSetup.cs` — 把 `Core/Instances` 的副本管理接到 NPC 執行期：複製出的 NPC 執行原 NPC 的腳本、`OnInstanceInit`／`OnInstanceDestroy`、副本變數跟著副本走。
- `RoServer.Npcs.csproj` — 專案檔：引用 `RoServer.Core`、`RoServer.GameApi`、`RoServer.Scripting`。

## 從哪裡開始看

`NpcSetup.Load` → `Start`。呼叫它的地方在 `RoServer.Bootstrap/GameServer.cs` 的 `InitAsync`；腳本執行期本身在 `RoServer.Scripting/Runtime/NpcRuntime.cs`。

## 怎麼修改

- 不能引用 `Bootstrap` 或任何 `Modules.*`；需要的東西從參數傳進來。
- 地圖佇列不能 `Ask` `npc-events` 佇列，否則會跟它反過來等地圖的情況互鎖。
- 要加自己的 NPC 檔，放到 `ro_server/data/import/npc/`，不需要改這裡。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~NpcPlacementTests|FullyQualifiedName~NpcEventTests|FullyQualifiedName~NpcUnloadTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~NpcTests|FullyQualifiedName~ReloadNpcFileTests|FullyQualifiedName~WarperNpcTests|FullyQualifiedName~InstanceWireTests"
```

整合測試需要 Docker。

## 相關文件

- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§3.1 開連接埠之前、§5.2 NPC 事件 Actor
- [224 Script 設計](../../../docs/2-dev/22-server/224-script-design.md)：§3 執行模型
