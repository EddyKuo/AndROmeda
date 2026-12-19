# 411 ro_server 現況：建置、執行、測試與待辦

> 2026-12-11 整理，依 `feature/ro-server/m0` 分支已提交的程式，最新一筆是 `0e33e63`（前兩筆是 `480ccba` 封包、`1390cd3` 工具）。工作樹裡還沒提交的改動不算。各需求的完成狀態與跟 rAthena 不同的地方見 227 號 PRD §14（未公開）。

ro_server 是用 C# 寫的 RO 伺服器，login、char、map 三個服務在同一個程式裡跑，資料存 PostgreSQL，遊戲資料和 NPC 腳本直接讀 `upstream/rathena`（Renewal）。協定是 `PACKETVER 20260219` Main，跟本機 rAthena 測試服相同（[版本矩陣](../../1-guide/106-version-matrix.md) §7）。

## 1. 需要的環境

| 項目 | 內容 | 出處 |
| --- | --- | --- |
| .NET SDK | 10.0.405（`rollForward: latestFeature`），專案目標 `net10.0` | `ro_server/global.json`、`ro_server/Directory.Build.props` |
| PostgreSQL | `postgres:17-alpine`，只綁 `127.0.0.1:5440`，帳號、密碼、資料庫都是 `ro` | `ro_server/docker/compose.yml` |
| rAthena 資料 | `ro_server/rathena` 要是指向 `upstream/rathena` 的 junction，不能複製 | PRD §4.4 F10、F11；`.gitignore` 第 6～7 行 |
| Docker | 整合測試用 Testcontainers 自己開 PostgreSQL 容器 | `ro_server/tests/RoServer.Integration.Tests/ServerFixture.cs` |

建 junction（不需要系統管理員權限）。要拆時只能用 `cmd /c rmdir ro_server\rathena`，不要加 `/s`，也不要用 `rm -rf`：

```
cmd /c mklink /J ro_server\rathena upstream\rathena
```

## 2. 建置與執行

以下指令都在 repo 根目錄執行。設定檔與相對路徑以 `ro_server/` 為準；程式會從目前目錄或執行檔位置往上找 `RoServer.slnx` 來定位（`ro_server/src/RoServer.Host/ServerConfig.cs` 的 `FindServerRoot`）。

```
docker compose -f ro_server/docker/compose.yml up -d     # PostgreSQL
dotnet build ro_server/RoServer.slnx                     # 產物在 build/ro_server/bin/<專案>/
dotnet run --project ro_server/src/RoServer.Host -- --add-account USER PASS M 99
dotnet run --project ro_server/src/RoServer.Host -- --add-char USER NAME
dotnet run --project ro_server/src/RoServer.Host         # login 7900、char 7121、map 7122
```

`ro_server/src/RoServer.Host/Program.cs` 開頭列的命令列參數：

| 參數 | 作用 |
| --- | --- |
| （無） | 套用遷移後啟動三個服務；Ctrl+C 結束，結束時會存檔 |
| `--config FILE` | 改用別的設定檔，預設 `ro_server/conf/ro_server.json` |
| `--mcp` | 同時開 server MCP（也可以在設定檔設 `McpEnabled`） |
| `--content-reload` | 開發用：`RoServer.Content` 的 DLL 一改就重新載入（PRD §3.2 #31），見 [用 C# 寫新 NPC](../../2-dev/23-story/232-content-npc-howto.md) |
| `--migrate` | 只套用 `ro_server/db/migrations/` 然後結束 |
| `--add-account USER PASS M\|F [GROUP]` | 建帳號，第 4 個參數是群組 ID，預設 0 |
| `--add-char USER NAME [MAP X Y]` | 建一個初心者，預設在 prontera (156, 191)，帶物品 1201 與 2301 |
| `--add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]` | 給負載測試 bot 一次建 `PREFIX1`～`PREFIXCOUNT`，已存在的跳過 |
| `--script-check [--script-mode dev\|strict] [--json FILE]` | 解析全部 NPC 檔、印出 V1 靜態涵蓋報告後結束，不連資料庫；`strict` 遇到有 NPC 用了沒轉接的指令就回傳 1 |
| `--script-disasm OUTDIR [--rathena-log FILE] [--digest FILE]` | V2：寫出自己的反組譯；給了 rAthena 的 `DEBUG_DISASM` log 就一起比對，有差異回傳 1，見 [V2 腳本反組譯比對](../42-coverage/427-script-disassembly.md) |

群組 ID 直接當 GM 等級用：10 以上的帳號在聊天打 `@` 會當成 GM 指令（`ro_server/src/RoServer.Core/Units/Player.cs` 第 44 行 `IsGm`、`ro_server/src/RoServer.Host/Network/MapServer.cs` 第 521～527 行）。`conf/groups.yml` 現在有讀（`ro_server/src/RoServer.Core/Data/PlayerGroupDb.cs`），用在交易限制等權限檢查，但能不能下 GM 指令仍只看群組 ID ≥ 10。上面範例填 99，是 GM 帳號；一般帳號省略這個參數。

一般啟動時也會先套用遷移，`--migrate` 只是套完就結束。

### 2.1 `--script-check`

印出解析了幾個檔、rAthena「Done loading」對應的數字、用到與已轉接的指令數、腳本 NPC 啟用與停用數，以及前 20 個沒轉接的指令。`--json FILE` 另外寫一份完整報告。

| 項目 | 數字 | 出處 |
| --- | --- | --- |
| Renewal NPC 檔 | 836 個全部解析成功。比 PRD M0-8 寫的 835 個多 1 個，推論是 `data/import/npc/ro_client_test.conf` 讀進來的測試 NPC 檔 | `ro_server/tools/gate/baseline.json` 的 `fileCount`、`filesParsed`；`ro_server/tests/RoServer.Scripting.Tests/ScriptCheckTests.cs` 第 25～26 行 |
| Done loading | 24,186 個 NPC：4,149 個傳點、374 個商店、19,663 個腳本，3,889 組刷怪。跟本機 docker rAthena 的 map-server log 相同 | － |
| 腳本 NPC（`strict`） | 19,663 個裡停用 4,198 個（啟用 15,465 個）；用到的 361 個指令有 161 個還沒轉接；腳本錯誤 0 | `baseline.json`；`0e33e63` 說明寫「4,992 → 15,465 of 19,663」 |
| 指令轉接檔 | `ro_server/src/RoServer.Scripting/Commands/` 228 個檔 | `git ls-files` |
| 物品 bonus | Renewal item_db 用到 208 種 bonus 寫法，移植 192 種，占使用次數 98.1%；`bAutoSpell*`、`bAddEff*` 只記錄不生效 | `fd9ec6c` 的 commit 說明（之後沒有新數字）；`ro_server/tests/RoServer.Core.Tests/BonusCoverageTests.cs` 會把明細寫到 `build/item-bonus-coverage.txt` |

`dev` 模式（預設）讓用了沒轉接指令的 NPC 以停用狀態放上地圖；`strict` 模式不啟動（`ServerConfig.cs` 的 `ScriptMode`，PRD §6.5）。

### 2.2 server MCP

`--mcp` 開一個只聽 127.0.0.1 的 HTTP MCP 端點。啟動時為 `observe`、`control`、`admin` 三個等級各產生一個 token，連同 port 寫進 `build/ro_server_mcp.json`，呼叫時帶 `Authorization: Bearer <token>`（`ro_server/src/RoServer.Host/Mcp/McpServerHost.cs` 開頭）。`db_snapshot`、`db_restore`、`db_diff` 只有設定檔開了 `McpDbTools` 才會出現，而且只能對測試資料庫用。

目前 21 個工具，名稱與說明在 `ro_server/src/RoServer.Host/Mcp/McpToolSet.cs`。比 `fd9ec6c` 多了 `map_loop`（每張地圖的迴圈時間 p50／p95／p99，負載 bot 用它讀數字）、`fault_inject`（目前只有 `db_fail`：讓接下來的交易、倉庫、NPC 商店寫入失敗）、`fault_clear`。跟 PRD §11.1 的 24 個工具對照見 PRD §14.3（未公開）。

### 2.3 工具

| 工具 | 用途 | 出處 |
| --- | --- | --- |
| 錄製代理 `RoServer.Proxy` | 接在 client 和 server 之間，改寫 `0x0ac4`／`0x0ac5` 的位址，輸出 JSONL trace；有 `run`、`check`、`decode` 三個動作 | `ro_server/tools/RoServer.Proxy/Program.cs`；測試 `ro_server/tests/RoServer.Proxy.Tests/ProxyTests.cs` |
| 負載 bot `RoServer.Bot`（`ro_bot`） | N 個無畫面玩家登入、選角或建角、`@warp`（預設 `prt_fild08`）、走路聊天打怪，回報延遲百分位與 server 的 `map_loop` | `ro_server/tools/RoServer.Bot/Program.cs` 開頭；`ro_server/tests/RoServer.Integration.Tests/BotTests.cs` |
| 本地閘門 | 一個指令跑完 G0～G6、G-S1～G-S4、F10、秘密掃描 | － |
| 測試後端 `TestBackend` | MCP 情境的快照與還原改走 `RO_TEST_BACKEND=mariadb`（預設）或 `postgres` | `tools/mcp/scenarios/test_backend.py`；`tools/testing/test_test_backend.py` |
| 反組譯映像 | 開 `DEBUG_DISASM` 的 rAthena，給 V2 比對用 | `ro_server/docker/rathena-disasm.Dockerfile`、`compose.disasm.yml` |

負載測試：`1390cd3` 的說明記錄 200 個 bot 在同一張地圖，地圖迴圈 p95 1.78 ms（Release 建置）。commit 沒寫是哪張地圖，bot 預設 `--warp prt_fild08`，所以推論是 prt_fild08。repo 裡沒有這次執行的報告檔。

## 3. 設定檔

`ro_server/conf/ro_server.json` 只寫跟預設值不同的項目，預設值都在 `ro_server/src/RoServer.Host/ServerConfig.cs`。

| 鍵 | 預設值 | 用途 |
| --- | --- | --- |
| `BindIp` | `127.0.0.1` | 三個服務監聽的位址 |
| `PublicIp` | `127.0.0.1` | 告訴 client 去連 char、map 的位址 |
| `LoginPort`、`CharPort`、`MapPort` | 7900、7121、7122 | 三個服務的 port |
| `ServerName` | `ro_server` | 伺服器列表顯示的名稱 |
| `Database` | `Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database=ro` | PostgreSQL 連線字串 |
| `RathenaPath` | `rathena` | rAthena 資料的位置，相對於 `ro_server/` |
| `PacketLengths` | `../protocol/packet_lengths_20260219.txt` | 封包長度表 |
| `StartMap`、`StartX`、`StartY` | `prontera`、156、191 | `--add-char` 的預設位置 |
| `PasswordIterations` | 600,000 | PBKDF2 迭代次數；整合測試改成 1,000 |
| `AutosaveSeconds` | 60 | 自動存檔間隔 |
| `LoadNpcs` | `true` | 啟動時載入並放置 NPC |
| `ScriptMode` | `dev` | `dev` 或 `strict`，見 §2.1 |
| `ContentEnabled` | `true` | 啟動時放 `RoServer.Content` 的 NPC（PRD §6.6） |
| `ContentHotReload` | `false` | 開發用熱重載，跟 `--content-reload` 相同 |
| `ContentPath` | `../build/ro_server/bin/RoServer.Content/Debug/net10.0` | 熱重載時監看的 DLL 資料夾 |
| `McpEnabled` | `false` | 開 server MCP，跟 `--mcp` 相同 |
| `McpPort` | 0 | 0 表示自己挑空的 port |
| `McpInfoFile` | `../build/ro_server_mcp.json` | 寫 port 和 token 的檔案 |
| `McpDbTools` | `false` | 開放資料庫快照工具 |
| `CompanionServerAi` | `false` | rAthena 沒有：給沒有 AI 腳本的 client 用的生命體、傭兵後備 AI（跟主人、打主人的目標）。預設關，跟 rAthena 一樣由 client 的 AI 控制 |
| `MinimapBossMarks` | `true` | rAthena 沒有：同地圖所有 MVP 和 Boss 隨時送到小地圖，用 ro_server 自己的封包 `ZC_ROSERVER_BOSS_MARKS`（[自己的封包](../../2-dev/22-server/226-custom-packets.md)）。`false` 跟 rAthena 一樣 |

rAthena 的 `db/import/`、`npc/import/`、`conf/import/` 換成 `ro_server/data/import/` 下同名的資料夾（`ro_server/src/RoServer.Core/Data/RathenaYaml.cs` 的 `RathenaPaths`）。`data/import/npc/*.conf` 照 `scripts_main.conf` 的格式讀，路徑相對於 `data/import/`。目前進 git 的有 `data/import/npc/ro_client_test.conf`（讀 docker rAthena 也在用的 `server/npc/ro_client_test.txt`，兩邊的 NPC 才會一樣，見 [twRO 中文 §8](../../3-features/34-text/341-twro-text.md#8-連自研的-ro_server-時2026-12-11prd-m3-5)）和 `data/import/db/item_db.yml`。訊息表 `conf/msg_conf/map_msg.conf` 也從 rAthena 原地讀（`ro_server/src/RoServer.Core/Data/MsgTable.cs`），GM 指令與公會的回覆用它。

## 4. 資料庫

遷移由 DbUp 執行，每個遷移檔一筆交易（`ro_server/src/RoServer.Host/Persistence/Db.cs`）。已套用的遷移檔不能再改，要改 schema 就加新檔（PRD §4.4 F7）。帳號 ID 從 2000000、角色 ID 從 150000 開始，跟 rAthena 相同。

| 遷移檔（`ro_server/db/migrations/`） | 內容 |
| --- | --- |
| `0001_accounts_and_characters.sql` | 帳號、角色、物品（含卡片、隨機選項）、技能、快捷列、三種腳本變數表 |
| `0002_script_variables.sql` | 腳本變數的存法（名稱小寫、字串存原始位元組） |
| `0003_guilds.sql` | 公會 |
| `0004_homunculus_mercenary.sql` | 生命體、傭兵 |
| `0005_quests.sql` | 任務 |
| `0006_pets.sql` | 寵物 |
| `0007_parties_and_friends.sql` | 隊伍、好友 |
| `0008_achievements_and_clans.sql` | 成就、氏族 |
| `0009_mail_and_cart.sql` | RODEX 信箱、手推車種類（`char_cart`） |
| `0010_pet_version.sql` | 寵物存檔版本號（避免舊快照把寵物孵回來） |
| `0011_memo_and_skill_cooldown.sql` | 傳送點記憶、技能冷卻 |
| `0012_guild_storage_and_castles.sql` | 公會倉庫、城堡 |

內容欄是看檔名與 `0e33e63` 說明整理的摘要，細節以各檔為準。

存檔方式：

- 角色每 60 秒自動存一次，過圖、登出、關機時也存；同一個角色的存檔排隊依序寫（`ro_server/tests/RoServer.Integration.Tests/SaveRaceTests.cs`）。
- 經濟類的動作當下就寫進資料庫，買賣雙方或物品兩端在同一筆交易裡：NPC 買賣、倉庫、交易、手推車、露天商店、收購商店、郵件、精煉、商城（`ro_server/src/RoServer.Core/Items/EconomyCommit.cs`、各系統檔頭的 Differences on purpose）。公會倉庫也是每次移動就寫，這是 2026-12-11 刻意的決定（`ro_server/src/RoServer.Core/Items/GuildStorage.cs` 開頭）。
- 腳本變數跟著角色存檔寫進 `char_var`、`account_var`，`$` 變數在自動存檔時寫進 `server_var`（`ro_server/src/RoServer.Host/Persistence/ScriptVarStore.cs`）。
- 狀態異常（rAthena 的 `sc_data`）不存：`ro_server/src/RoServer.Core/Status/StatusChange.cs` 第 13 行把 `SCSTART_LOADED` 列為沒做。所以 RODEX 的每日寄信數（`SC_DAILYSENDMAILCNT`）登出就歸零，手推車的 `SC_PUSH_CART` 也不存，手推車種類改存在 `char_cart`（`0009_mail_and_cart.sql` 第 27～28 行）。

## 5. 測試

```
dotnet test ro_server/RoServer.slnx                                   # 全部，含整合測試（要 Docker）
dotnet test ro_server/tests/RoServer.Core.Tests                       # 單一專案
pwsh ro_server/tools/gate/gate.ps1                                    # 全部閘門，見 439-ro-server-local-gates.md
```

PRD §9.6 的 G2 閘門不含整合測試，G3 才跑整合測試。

| 專案 | 測試數（`0e33e63` 說明） | 測試方法數（`[Fact]`／`[Theory]`，HEAD） | 測什麼 |
| --- | --- | --- | --- |
| `RoServer.Protocol.Tests` | 496 | 6 | 每個封包向量（490 組）解碼、比欄位、再編碼逐 byte 相同；rAthena 錄到的 golden trace 逐 byte 來回；長度表 |
| `RoServer.Proxy.Tests` | 15 | 11 | 錄製代理的分幀、改位址、JSONL 格式，對 golden trace 檢查 |
| `RoServer.Core.Tests` | 407 | 354 | 地圖 actor、尋路、資料載入、能力值 golden、普攻與技能傷害、魔物、經驗掉落、bonus 涵蓋率、任務、市集、公會與城堡、隊伍、寵物與夥伴、副本、成就、附魔等物品視窗、訊息表 |
| `RoServer.GameApi.Tests` | 288 | 126 | PRD §9.3 的 A1、A3、A5～A10：合約、序列化、權限、執行緒、對話 session、事件、各 API 組；`api-surface.txt` 快照（版本 0.10） |
| `RoServer.Scripting.Tests` | 185 | 169 | 解析器、反組譯 golden 與 V2 雜湊、常數、執行器、NPC 指令與事件、各系統的指令轉接、Content 熱重載、`--script-check` |
| `RoServer.Integration.Tests` | 89 | 88 | 真的 socket 與 PostgreSQL 容器，31 個測試檔，見下段 |
| `RoServer.Architecture.Tests` | 17 | 7 | 專案引用方向（PRD §4.4 F1）、GameApi 不露出 Core 的型別、Content 只用 GameApi（`ContentRules.cs`） |
| 合計 | 1,497 | 761 | |

「測試數」是 `0e33e63` 說明裡記的結果，`[Theory]` 每組資料各算一次，所以比方法數多。同一天 21:31 的閘門 log 數字相同（`<work>\gate\logs\dotnet-test-*.log`，本機暫存，沒進 repo）。C++ 那邊 `ctest` 97 個全過，其中 `ro_build_hd_pack_selftest` 標為 Skipped。本次整理沒有重跑測試，因為工作樹裡有其他人還沒提交的 `ro_server` 改動。

整合測試涵蓋的流程（`ro_server/tests/RoServer.Integration.Tests/` 的檔名）：登入、選角、進場（`M1Tests`、`EnterRaceTests`）、戰鬥與技能（`CombatTests`、`SkillWireTests`、`SkillGmWireTests`）、NPC 對話與買賣（`NpcTests`、`DialogWireTests`）、物品腳本（`ItemScriptTests`）、任務、倉庫、交易（`EconomyTests`）、露天商店、收購、郵件、商店搜尋、手推車（`MarketWireTests`）、隊伍、好友、聊天室（`SocialTests`）、公會、公會倉庫、城堡資料（`GuildWireTests`、`GuildStorageWireTests`）、寵物、生命體、傭兵（`PetTests`、`CompanionTests`）、副本（`InstanceWireTests`）、成就、商城、銀行、氏族（`M5Tests`）、附魔、改造、拉菲尼、輪盤（`EnchantTests`、`ReformLaphineTests`、`RouletteWireTests`）、腳本變數（`ScriptVariableTests`）、C# 新內容（`ContentTests`）、字串保真（`StringFidelityTests`）、存檔（`PersistenceTests`、`SaveRaceTests`）、GM 與 MCP（`GmStage2Tests`、`ApiWiringTests`、`McpTests`）、負載 bot（`BotTests`）。

整合測試在同一個程式裡啟動 ro_server，port 隨機挑，資料庫用 Testcontainers 開的 `postgres:17-alpine`。測試用的 client（`ro_server/tests/RoServer.Integration.Tests/TestClient.cs`）用 `protocol/packets.yaml` 產生的編解碼，送收的封包格式跟 `ro_client` 相同，但不是 `ro_client` 本身。

## 6. 待辦與已知問題

依影響大小排，細節見 PRD §14（未公開）。

| # | 問題 | 出處 |
| --- | --- | --- |
| 1 | 跟 rAthena 的差異測試（L1～L4）都還沒做，G5 沒有執行工具：進場、對話、物品 bonus、各系統都只有單元測試、整合測試或單一 golden | PRD §14.1；`ro_server/tools/gate/gate.ps1` 的 `Gate-G5` |
| 2 | 用真的 `ro_client` 連 ro_server 只有 `7e74645` 說明裡的一筆紀錄（登入到聊天），之後的戰鬥、NPC、物品、M4～M6 系統都沒有實機紀錄 | `git show 7e74645`；[版本矩陣](../../1-guide/106-version-matrix.md) §6 |
| 3 | 腳本驗證 V3（`tests/script_conformance/`、`docker/compose.conformance.yml`）、V4（分支涵蓋率）還沒建，G-S3、G-S4 是 SKIP；物品腳本的 V2 抽樣也還沒做 | PRD §14.1 M0-9、M3-7、M3-8 |
| 4 | 狀態異常不存檔（沒有 `sc_data`）：RODEX 每日寄信數、`SC_PUSH_CART` 等登出就不見 | `ro_server/src/RoServer.Core/Status/StatusChange.cs` 第 13 行；§4 |
| 5 | 跨地圖 actor 的同步 `Ask` 還有：`MapActor.CheckCrossActorAsk` 在 DEBUG 建置（測試）丟例外、Release 只寫一次 log。測試全過只代表測到的路徑沒有，不代表程式裡已經沒有 | `ro_server/src/RoServer.Core/World/MapActor.cs` 第 63～101 行 |
| 6 | 技能只做到初心者與一轉（`Core/Skills/` 的 `NoviceSkills.cs` 到 `ThiefSkills.cs` 七個檔），二轉以後、魔物技能、連技都還沒有 | `ro_server/src/RoServer.Core/Skills/`；`UnitSkill.cs` 開頭 |
| 7 | 攻城戰只有基礎：城堡資料、`agit` 開始結束事件、旗幟徽章；守護者、城堡傳送、GvG 戰鬥規則都沒做。2026-12-11 工作樹裡另有還沒提交的 `Combat.cs`、`GuildCastle.cs`、`GuildService.Castles.cs` 改動，推論是在做這一塊 | `ro_server/src/RoServer.Core/Social/GuildService.Castles.cs` 開頭；`ro_server/src/RoServer.Core/Battle/Combat.cs` 第 18 行 |
| 8 | 露天商店不能離線掛（`@autotrade`、`vendings` 表沒做） | `ro_server/src/RoServer.Core/Items/Vending.cs` 開頭 |
| 9 | 浮動 NPC（地圖寫 `-`）與 `cashshop`、`itemshop`、`pointshop`、`marketshop` 還沒放上地圖 | `ro_server/src/RoServer.Scripting/Runtime/NpcPlacements.cs` 開頭 |
| 10 | 沒移植 `dynamic_mobs`，進過的地圖魔物一直留著、AI 一直跑 | `ro_server/src/RoServer.Core/World/Spawner.cs` 開頭 |
| 11 | server MCP 有 21 個工具，PRD §11.1 列的 `get_actor`、`packet_stream`、`log_tail`、`trace_*`、`player_*`、`clock`、`inject_packet` 還沒做 | `ro_server/src/RoServer.Host/Mcp/McpToolSet.cs` |
| 12 | G4 要先手動開 server，PRD 說的「指定的 MCP 情境」還沒定；G6 的 bot 有了，但負載與混沌沒有接進閘門 | － |
| 13 | `TestBackend` 只有 `manual_shots_case.py` 改用；`mount_case.py`、`skill_case.py` 還有自己的 `sql()`，也沒有情境實際對 ro_server 跑過的紀錄 | `tools/mcp/scenarios/` |
| 14 | 幾個檔頭的說明落後程式：`Mail.cs` 寫每日寄信數與 `norodex` 沒做，但程式已有每日計數（第 75～95 行）；`NpcPlacements.cs` 寫「no OnInit yet」，`OnInit` 已經有了；`QuestPort.cs` 寫隊伍共享討伐數要等 M4。要改檔頭得動程式，本次沒改 | 各檔開頭 |

`fd9ec6c` 時列的幾項已經解決：`obj/` 不再進 git（`0711de7`）、`CallContext` 的 `ApiVersion` 預設值改成跟 `ApiVersion.Current` 一致（`ro_server/src/RoServer.GameApi/ApiCore.cs` 第 39 行）、`RoServer.Bot` 和 `Scripting/ContentHost/` 都已建立、腳本變數會存檔、`OnInit` 與計時器已經會跑、任務清單封包 `ZC_ALL_QUEST_LIST3` 已收（每筆任務用原始 bytes 帶，見 PRD §14.1 M0-1）。

[回自研伺服器索引](../../2-dev/README.md)
