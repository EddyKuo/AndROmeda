# RoServer.Core/Achievements

成就與稱號：成就表、玩家的成就紀錄、目標進度更新、完成與獎勵。

## 內容

- `AchievementDb.cs` — 讀 `db/achievement_db.yml` 和 `db/achievement_level_db.yml`（含 Renewal 與 import 檔）。
- `AchievementLog.cs` — 一個玩家的成就和稱號資料。
- `AchievementPort.cs` — 加入、移除、更新目標、完成、等級和領獎；也定義 `IAchievementScripts`，條件和獎勵腳本由腳本層實作（`RoServer.Scripting/AchievementScripts.cs`）。
- `AchievementHooks.cs` — 其他系統更新成就目標時呼叫的共用入口。檔頭列出每一種目標（拿到 zeny、拿到道具、轉職、精煉等）從哪個檔案呼叫。

## 從哪裡開始看

先看 `AchievementPort.cs`，再看 `AchievementHooks.cs` 檔頭的呼叫點清單。

## 怎麼修改

- 新增一種目標的觸發點：在觸發的系統裡呼叫 `AchievementHooks`，並把呼叫點補進它的檔頭清單。要在玩家所在地圖的佇列上呼叫；玩家不在地圖上時不會有變化。
- 成就資料本身是 rAthena 的 YAML，要加自己的成就放在 `ro_server/data/import/db/`。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~AchievementHookTests|FullyQualifiedName~AchievementTests"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~M5CommandTests"
```

## 相關文件

- [223 API 設計](../../../../docs/2-dev/22-server/223-api-design.md)：Game API 的 `IAchievementApi`
