# ro_server/db/migrations

PostgreSQL 的結構變更，一個檔一步，檔名是四位數編號加名稱（`0001_accounts_and_characters.sql`）。這些檔內嵌在 `RoServer.Modules.Persistence`，由 DbUp 依編號套用，每個檔一筆交易。伺服器啟動時、以及 `--migrate`、`--add-account` 等需要資料庫的指令，都會先套用還沒跑過的檔。

## 內容

| 檔案 | 做什麼 | 資料表 |
| --- | --- | --- |
| `0001_accounts_and_characters.sql` | 帳號、角色、所有容器的道具（背包、手推車、倉庫、公會倉庫、信件附件共用 `item`，用 `container` 區分）、卡片、隨機屬性、技能、快捷列與腳本變數。帳號編號從 2000000、角色從 150000 開始，跟 rAthena 一樣 | `account`、`char`、`item`、`item_card`、`item_option`、`skill`、`hotkey`、`char_var`、`account_var`、`server_var` |
| `0002_script_variables.sql` | 腳本變數的陣列索引改成 `bigint`，字串值改存原始位元組 | 改 `char_var`、`account_var`、`server_var` |
| `0003_guilds.sql` | 公會、成員、職位、同盟、除名紀錄與公會技能 | `guild`、`guild_member`、`guild_position`、`guild_alliance`、`guild_expulsion`、`guild_skill` |
| `0004_homunculus_mercenary.sql` | 生命體與傭兵 | `homunculus`、`skill_homunculus`、`mercenary`、`mercenary_owner` |
| `0005_quests.sql` | 任務日誌 | `quest` |
| `0006_pets.sql` | 寵物 | `pet` |
| `0007_parties_and_friends.sql` | 隊伍與好友 | `party`、`friends` |
| `0008_achievements_and_clans.sql` | 成就與氏族，並填入四個氏族 | `achievement`、`clan`、`clan_alliance` |
| `0009_mail_and_cart.sql` | RODEX 信件與手推車狀態 | `mail`、`char_cart`，`item` 加信件編號 |
| `0010_pet_version.sql` | 寵物資料的版本號，避免舊存檔蓋掉新的 | `pet` 加 `version` |
| `0011_memo_and_skill_cooldown.sql` | 傳送記點與技能冷卻 | `memo`、`skillcooldown` |
| `0012_guild_storage_and_castles.sql` | 公會倉庫存取紀錄與公會城 | `guild_storage_log`、`guild_castle` |
| `0013_sc_data.sql` | 登出後保留的狀態 | `sc_data` |
| `0014_vendings.sql` | 離線擺攤 | `vendings`、`vending_items` |
| `0015_buyingstores.sql` | 離線收購商店 | `buyingstores`、`buyingstore_items` |
| `0016_bonus_script.sql` | 還沒到期的限時加成 | `bonus_script` |
| `0017_market.sql` | 限量商店的庫存 | `market` |
| `0018_elemental.sql` | 妖術師的精靈 | `elemental` |
| `0019_skillcooldown_mercenary.sql` | 傭兵的技能冷卻 | `skillcooldown_mercenary` |
| `0020_barter.sql` | 以物易物商店的庫存 | `barter` |
| `0021_atcommandlog.sql` | GM 指令使用紀錄 | `atcommandlog` |
| `0022_plugin_kv.sql` | 外掛的鍵值資料 | `plugin_kv` |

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
