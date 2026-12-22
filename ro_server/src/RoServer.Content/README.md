# RoServer.Content

用 C# 寫的 NPC 和劇情。只引用 `RoServer.GameApi`，所有對遊戲的操作都經過 Game API，跟 rAthena 腳本 NPC 走同一套權限和對話流程。

## 內容

- `Authoring/` — 寫 NPC 用的基底類別 `ContentNpc` 和對話包裝 `Talk`。
- `Npcs/` — 實際放上遊戲的 NPC：迎賓員範例和 Biolo 四轉任務。
- `RoServer.Content.csproj` — 只有一個 `ProjectReference`（`RoServer.GameApi`），沒有第三方套件。

## 從哪裡開始看

1. `Authoring/ContentNpc.cs`：一個 NPC 要填 `Spec`（名稱、地圖、座標、方向、外觀）和 `OnClick`。
2. `Npcs/PronteraGreeter.cs`：最短的完整範例，包含選單、給道具、用角色變數記錄是否送過。
3. `Npcs/BioloJobQuest.cs`：多個 NPC 共用任務進度的較大例子。

## 怎麼修改

- 新 NPC 寫成 `public sealed class`，繼承 `ContentNpc`，要有無參數建構子。內容宿主會自動找到它，不用登記。
- 不可引用其他 `RoServer.*` 專案或第三方套件，公開型別也不能露出伺服器內部型別。`RoServer.Architecture.Tests` 的 `ContentRules` 會檢查。
- NPC 名稱不能跟 rAthena 腳本 NPC 撞名，撞名時載入失敗。
- 需要新道具或任務資料時，放在 `ro_server/data/import/`，不要改 rAthena 的檔案。
- 開發時用 `dotnet run --project ro_server/src/RoServer.Host -- --content-reload` 啟動，改完再 `dotnet build ro_server/src/RoServer.Content`，伺服器會換上新的 NPC。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Architecture.Tests --filter "FullyQualifiedName~ContentRules"
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~ContentRuntimeTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~ContentTests|FullyQualifiedName~BioloJobQuestTests"
```

整合測試需要 Docker。

## 相關文件

- [232 C# NPC 操作參考](../../../docs/2-dev/23-story/232-content-npc-howto.md)
- [231 新增劇情流程](../../../docs/2-dev/23-story/231-adding-story-quests.md)
- [224 Script 設計](../../../docs/2-dev/22-server/224-script-design.md)：§7 C# NPC 與 rAthena 腳本的取捨
