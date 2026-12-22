# RoServer.Modules.Persistence

PostgreSQL 存取。用 Npgsql 連線、Dapper 手寫 SQL、DbUp 套用 `ro_server/db/migrations/` 的遷移。實作 `Bootstrap` 的 `IPersistence` 和 `Core` 定義的各種儲存介面；遊戲規則不直接認識這個專案。

## 內容

- 連線與遷移：`Db.cs`（連線池、`Migrate()`，資料庫不存在時先建立）、`PostgresPersistence.cs`（`IPersistence` 的實作，`Attach` 把世界共用的 Store 掛到 `GameWorld`）。
- 角色存檔：`PlayerStore.cs`（載入和存檔角色身上的一切，同一角色一次只有一筆寫入在途）、`SaveSnapshot.cs`（在地圖佇列上拍的存檔快照）、`CharStore.cs`、`AccountStore.cs`、`ScriptVarStore.cs`、`SkillStore.cs`、`ScDataStore.cs`、`BonusScriptStore.cs`、`M5Persistence.cs`、`CompanionStore.cs`、`PetStore.cs`。
- 經濟：`EconomyStore.cs`（`Core` 的 `EconomyCommit` 的資料庫端）、`MarketStore.cs`、`GuildStorageStore.cs`、`NpcMarketStore.cs`、`NpcBarterStore.cs`、`AutotradeStore.cs`。
- 社交與世界：`GuildStore.cs`、`CastleStore.cs`、`SocialStore.cs`、`FameStore.cs`、`AtCommandLogStore.cs`、`PluginKvStore.cs`。
- 測試與工具：`DbSnapshots.cs`（MCP 的資料庫快照與還原）、`ToolCharacters.cs`（`--add-char`）。

## 從哪裡開始看

`Db.cs` → `PostgresPersistence.cs` → `PlayerStore.cs` 和 `SaveSnapshot.cs` → `EconomyStore.cs`。

## 怎麼修改

1. 結構變更寫成新的 `ro_server/db/migrations/<NNNN>_<name>.sql`，編號接最新的那一個。已經發佈的遷移檔不能改，要修欄位就再加一號。
2. `.csproj` 會把 `db/migrations/*.sql` 全部內嵌，資源名稱開頭 `RoServer.Host.Migrations` 不能改（DbUp 用它辨認哪些跑過），新檔不用改 `.csproj`。
3. 用 PostgreSQL 語法（`ON CONFLICT ... DO UPDATE`、雙引號識別字），不要用 MySQL 語法。查詢一律帶參數。
4. `Core` 需要呼叫時，介面定義在 `Core`，這裡實作。世界共用的 Store 在 `PostgresPersistence.Attach` 接上；隨角色存的加進 `PlayerStore.cs` 和 `SaveSnapshot.cs`；啟動時要先讀的在 `RoServer.Bootstrap/GameServer.cs` 的 `InitAsync` 讀。
5. 不要在地圖佇列上同步做一般讀寫；只有經濟交易（`EconomyStore`）是刻意在佇列上等寫入完成。
6. 連線字串和密碼不寫在程式裡（閘門 `SEC` 會掃）。

```bash
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PersistenceTests|FullyQualifiedName~SaveRaceTests"
```

需要 Docker（Testcontainers 會開乾淨的 PostgreSQL 並跑完所有遷移）。

## 相關文件

- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§6.2 Schema 與遷移、§6.3 持久化與存檔策略
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§7 新增一筆 DB 遷移與 Persistence 讀寫
- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.7、§5.8
