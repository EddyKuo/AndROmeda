# RoServer.Core/Instances

副本（記憶迷宮）：副本表、建立佇列、複製的地圖與 NPC、計時器和銷毀。

## 內容

- `InstanceDb.cs` — 讀 `db/instance_db.yml`（含 Renewal 與 import 檔）。
- `InstanceManager.cs` — 執行中的副本：建立佇列、複製地圖、複製 NPC、時間限制、銷毀。
- `InstanceOwners.cs` — 副本屬於誰（個人、隊伍、公會、氏族），以及哪些人會收到副本通知。

## 從哪裡開始看

`InstanceManager.cs`。地圖這一側在 `../World/GameWorld.Instances.cs` 和 `../World/MapInstance.Instances.cs`；副本裡的 NPC 怎麼從原本的腳本複製，在 `../../RoServer.Npcs/InstanceSetup.cs`。

## 怎麼修改

- 副本資料用 rAthena 的 YAML，自己加的放 `ro_server/data/import/db/`。
- 副本地圖跟一般地圖一樣有自己的 `MapActor`，跨地圖的動作只能 `Post` 或 `Request`。
- `InstanceManager` 持有自己的鎖時會呼叫隊伍、公會、氏族服務，所以那些服務持有它們的鎖時不能反過來等副本管理器（`InstanceOwners.cs` 檔頭）。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~InstanceTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~InstanceApiTests"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~InstanceCommandTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~InstanceWireTests"
```

整合測試需要 Docker。

## 相關文件

- [223 API 設計](../../../../docs/2-dev/22-server/223-api-design.md)：Game API 的 `IInstanceApi`
