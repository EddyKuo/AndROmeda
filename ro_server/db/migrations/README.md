# ro_server/db/migrations

PostgreSQL 的結構變更，一個檔一步，檔名是四位數編號加名稱（`0001_accounts_and_characters.sql`）。這些檔內嵌在 `RoServer.Modules.Persistence`，由 DbUp 依編號套用，每個檔一筆交易。伺服器啟動時、以及 `--migrate`、`--add-account` 等需要資料庫的指令，都會先套用還沒跑過的檔。

## 內容

- `0001_accounts_and_characters.sql` — 帳號、角色、所有容器的物品（背包、手推車、倉庫、公會倉庫、信件附件共用一張 `item`）、卡片、隨機屬性、技能、快捷列、腳本變數。帳號編號從 2000000、角色從 150000 開始，跟 rAthena 一樣。
- `0002`～`0009` — 腳本變數欄位、公會、生命體與傭兵、任務、寵物、隊伍與好友、成就與氏族、信件與手推車。
- `0010`～`0022` — 之後加上的表和欄位：寵物版本、傳送點記憶、公會倉庫與城堡、跨登出的狀態、擺攤、收購、`bonus_script`、市場商店、精靈、傭兵冷卻、以物易物、GM 指令記錄、外掛鍵值資料。

每個檔開頭的註解寫了它建的表和用途。

## 從哪裡開始看

先看 `0001`，再看 [222 §6.2](../../../docs/2-dev/22-server/222-architecture.md) 的表格和 ER 圖。套用的程式在 `src/RoServer.Modules.Persistence/Db.cs`。

## 怎麼修改

- 已經提交或套用過的檔不能改。DbUp 依檔名記錄跑過哪些，改舊檔不會在既有資料庫重跑，新舊環境的結構會不一樣。要改欄位就新增下一個編號（目前最後一個是 `0022_plugin_kv.sql`，下一個用 `0023_`）。
- 新檔放進這個資料夾就會被內嵌，不用改 `.csproj`。資源名稱開頭 `RoServer.Host.Migrations` 不能改，DbUp 靠它辨認哪些已經跑過；`RoServer.Architecture.Tests` 的 `ModuleRules` 會檢查。
- 讀寫新表的程式放 `src/RoServer.Modules.Persistence/`，用整合測試驗證遷移、存檔和重開後讀回（需要 Docker）：

```powershell
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PersistenceTests"
```

- 只套用遷移不啟動：`ro_server --migrate`。

## 相關文件

- [225 擴充手冊 §7](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增遷移與 Persistence 讀寫的步驟和範例
- [222 系統架構 §6.2](../../../docs/2-dev/22-server/222-architecture.md)
- [109 伺服器命令列參考 §2](../../../docs/1-guide/109-server-command-line-reference.md)
