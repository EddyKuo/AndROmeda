# RoServer.Modules.Persistence

PostgreSQL 存取。用 Npgsql 連線、Dapper 手寫 SQL、DbUp 套用 `ro_server/db/migrations/` 的遷移。實作 `Bootstrap` 的 `IPersistence` 和 `Core` 定義的各種儲存介面；遊戲規則不直接認識這個專案。

## 內容

括號內是主要讀寫的資料表，建表的檔案見 [db/migrations](../../db/migrations/README.md)。

### 連線與遷移

| 檔案 | 實作的功能 |
| --- | --- |
| `Db.cs` | 連線池與 `Migrate()`，資料庫不存在時先建立 |
| `PostgresPersistence.cs` | `IPersistence` 的實作，`Attach` 把世界共用的 Store 掛到 `GameWorld` |
| `RoServer.Modules.Persistence.csproj` | 專案檔：引用 Npgsql、Dapper、DbUp，並內嵌 `db/migrations/*.sql` |

### 帳號與角色

| 檔案 | 實作的功能 |
| --- | --- |
| `AccountStore.cs` | 帳號：登入驗證、建立、封鎖與停權（`account`） |
| `CharStore.cs` | 角色的列表、建立、刪除與重名檢查（`char`） |
| `PlayerStore.cs` | 角色身上的一切：背包、倉庫、任務、技能、快捷列；同一角色一次只有一筆寫入在途（`item`、`item_card`、`item_option`、`quest`、`skill`、`hotkey`） |
| `SaveSnapshot.cs` | 在地圖佇列上拍的存檔快照 |
| `ScriptVarStore.cs` | 角色、帳號與伺服器的腳本變數（`char_var`、`account_var`、`server_var`） |
| `SkillStore.cs` | 傳送記點與技能冷卻（`memo`、`skillcooldown`） |
| `ScDataStore.cs` | 登出後要保留的狀態（`sc_data`） |
| `BonusScriptStore.cs` | 還沒到期的限時加成（`bonus_script`） |
| `M5Persistence.cs` | 成就與氏族（`achievement`、`clan`、`clan_alliance`） |
| `CompanionStore.cs` | 生命體、傭兵、精靈（`homunculus`、`skill_homunculus`、`mercenary`、`mercenary_owner`、`skillcooldown_mercenary`、`elemental`） |
| `PetStore.cs` | 寵物（`pet`） |

### 經濟

| 檔案 | 實作的功能 |
| --- | --- |
| `EconomyStore.cs` | `Core` 的 `EconomyCommit` 的資料庫端，把一次交易的所有玩家寫在同一筆 |
| `MarketStore.cs` | 手推車與信件，以及擺攤、收購的成交（`char_cart`、`mail`、`item`） |
| `GuildStorageStore.cs` | 公會倉庫與存取紀錄（`guild_storage_log`） |
| `NpcMarketStore.cs` | 限量商店的剩餘庫存（`market`） |
| `NpcBarterStore.cs` | 以物易物商店的剩餘庫存（`barter`） |
| `AutotradeStore.cs` | 離線擺攤與離線收購（`vendings`、`vending_items`、`buyingstores`、`buyingstore_items`） |

### 社交、世界與工具

| 檔案 | 實作的功能 |
| --- | --- |
| `GuildStore.cs` | 公會、成員、職位、同盟、除名與公會技能（`guild`、`guild_member`、`guild_position`、`guild_alliance`、`guild_expulsion`、`guild_skill`） |
| `CastleStore.cs` | 公會城（`guild_castle`） |
| `SocialStore.cs` | 隊伍與好友（`party`、`friends`） |
| `FameStore.cs` | 從 `char` 讀出名聲排行，以及用編號查角色名稱 |
| `AtCommandLogStore.cs` | GM 指令紀錄（`atcommandlog`） |
| `PluginKvStore.cs` | 外掛的鍵值資料（`plugin_kv`） |
| `DbSnapshots.cs` | MCP 的資料庫快照、還原與比對，供測試用 |
| `ToolCharacters.cs` | 命令列 `--add-char` 建立角色 |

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
