# RoServer.Core/Quests

任務：任務表、角色的任務日誌、討伐計數、時間限制、任務視窗的封包，以及 NPC 頭上的任務圖示。

## 內容

- `QuestDb.cs` — 讀 `db/quest_db.yml`（含 Renewal 與 import 檔）。
- `QuestLog.cs` — 一個角色的任務日誌。
- `QuestPort.cs` — 任務的增刪、討伐計數、時限，以及送給 client 的任務視窗封包。
- `QuestInfo.cs` — NPC 頭上的「!」「?」圖示，依每個玩家的條件顯示。

## 從哪裡開始看

`QuestPort.cs`，搭配 `QuestLog.cs`。腳本指令端（`setquest`、`questinfo` 等）在 `../../RoServer.Scripting/Commands/`，經過 Game API 的 `IQuestApi`。

## 怎麼修改

- 自己加的任務資料放 `ro_server/data/import/db/quest_db.yml`，不要改 rAthena 的檔案。
- 任務日誌隨角色存檔，資料庫讀寫在 `RoServer.Modules.Persistence/PlayerStore.cs`。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~QuestInfoRestrictionTests|FullyQualifiedName~QuestStorageTradeTests"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~QuestCommandTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~GmQuestCommandTests"
```

整合測試需要 Docker。

## 相關文件

- [231 新增劇情流程](../../../../docs/2-dev/23-story/231-adding-story-quests.md)
