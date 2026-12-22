# RoServer.Content/Npcs

放上遊戲的 C# NPC。每個 `public` 的 `ContentNpc` 子類別在啟動（或熱重載）時由內容宿主找到並放到地圖上。

## 內容

- `PronteraGreeter.cs` — 普隆德拉出生點附近的迎賓員。每個角色送一次見面禮（道具 990001，定義在 `ro_server/data/import/db/item_db.yml`），用角色變數 `ContentGreeterGift` 記錄。
- `BioloJobQuest.cs` — Genetic 轉 Biolo（職業 4259）的四轉任務（rAthena 沒有這段腳本）。`BioloQuest` 放共用的常數和進度變數，`BioloArdina`、`BioloDump`、`BioloDoor` 等是任務路線上的各個 NPC。

## 怎麼修改

- 一個檔案可以放同一段劇情的多個 NPC；共用的常數、變數名稱寫成 `internal static class`。
- 進度存在角色變數（`talk.GetVar`、`talk.SetVar`），會隨角色存檔，重新登入和重載內容後還在。現有的變數用 `CN_BioloStep`、`ContentGreeterGift` 這類不會跟 rAthena 腳本重複的名稱。
- 用到的道具、任務編號若是自己加的，資料放 `ro_server/data/import/db/`。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~ContentTests|FullyQualifiedName~BioloJobQuestTests"
```

需要 Docker。新的劇情 NPC 照 `BioloJobQuestTests.cs` 的寫法加一個整合測試，用 client 封包走完整段對話。

## 相關文件

- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)
- [231 新增劇情流程](../../../../docs/2-dev/23-story/231-adding-story-quests.md)
- 239 twRO 四轉任務清單（未公開）
