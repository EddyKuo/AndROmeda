# ro_server

用 C# 寫的 RO 伺服器。login、char、map 三個服務在同一個程式裡，資料存在 PostgreSQL，遊戲資料和 NPC 腳本在啟動時直接讀 rAthena 的檔案（Renewal），封包版本是 `PACKETVER 20260219` Main。這個資料夾放伺服器的全部 C# 程式、測試、測試工具、資料庫遷移和設定。

用 `ro_client` 連上去的畫面，左邊是在城裡，右邊是和 NPC 對話：

| 普隆德拉 | NPC 選單 |
| --- | --- |
| ![普隆德拉](../docs/images/hud.jpg) | ![NPC 選單](../docs/images/npc_menu.jpg) |

## 內容

| 名稱 | 用途 |
| --- | --- |
| `RoServer.slnx` | 方案檔，含 `src/`、`tests/`、`tools/` 底下全部專案 |
| `Directory.Build.props` | 所有專案共用的設定：`net10.0`、`Nullable`、警告當錯誤、輸出到 `build/ro_server/` |
| `Directory.Packages.props` | 集中管理 NuGet 套件版本 |
| `global.json` | 固定 .NET SDK 10.0.405，`rollForward: latestFeature` |
| `.gitignore` | 不進 git 的建置輸出（`bin/`、`obj/`） |
| `src/` | 伺服器本體，12 個專案（見下表） |
| `tests/` | xUnit 測試專案、golden trace、腳本一致性測試用的 NPC |
| `tools/` | `ro_proxy`、`ro_diff`、`ro_bot`、共用函式庫 `RoServer.Tooling`、閘門腳本 `gate/`、搬角色用的 `copy_rathena_char.py` |
| `db/migrations/` | PostgreSQL 結構，編號 `.sql`，啟動時自動套用 |
| `data/import/` | 自己加或改的遊戲資料，rAthena 格式，取代 rAthena 的 `db/import/`、`conf/import/`、`npc/import/` |
| `conf/` | `ro_server.json`：連接埠、資料庫連線等伺服器設定 |
| `docker/` | 開發用 PostgreSQL，以及比對用的 rAthena 設定 |
| `rathena`（不進 git） | 指向 `upstream/rathena` 的目錄連結（junction），不能是複本 |
| `plugins/`、`modules/`（不進 git） | 執行時載入的外掛和額外模組 DLL |

`src/` 的專案：

| 專案 | 責任 |
| --- | --- |
| `RoServer.Protocol` | 封包編解碼和長度表。`Generated/` 由 `tools/datagen/gen_packets.py` 產生 |
| `RoServer.Core` | 遊戲規則：地圖佇列、單位、戰鬥、技能、狀態、物品、社交、副本、任務，以及讀 rAthena 資料的 `Data/` |
| `RoServer.GameApi` | 腳本、C# 內容、GM 指令和 MCP 共用的操作介面，只有介面和資料型別 |
| `RoServer.Scripting` | rAthena 腳本的解析、編譯、執行，指令轉接，C# 內容和外掛的載入 |
| `RoServer.Content` | 用 C# 寫的 NPC 和劇情，只透過 `GameApi` 操作遊戲 |
| `RoServer.Npcs` | 載入 NPC 檔、放置 NPC、副本初始化 |
| `RoServer.Bootstrap` | 組裝：`ServerConfig`、`GameServer`、模組介面。不開連接埠、不碰資料庫 |
| `RoServer.Modules.Network` | 三個連接埠、切封包、login／char／map 的處理 |
| `RoServer.Modules.Persistence` | PostgreSQL 存取，內嵌 `db/migrations/*.sql` |
| `RoServer.Modules.Gm` | GM 指令 |
| `RoServer.Modules.Mcp` | server MCP，唯一用到 ASP.NET Core 的專案 |
| `RoServer.Host` | 執行檔 `ro_server` 的入口 |

## 從哪裡開始看

1. [258 ro_server 設計](../docs/2-dev/25-programs/258-ro-server-design.md)：為什麼做成這樣、資料怎麼流、重要型別在哪個檔。
2. `src/RoServer.Host/Program.cs`：命令列和組裝的入口。
3. `src/RoServer.Core/World/MapActor.cs`、`GameWorld.cs`：一張地圖一個佇列的執行緒模型，其他程式都建立在這上面。
4. 找某個遊戲功能的程式：[src/README.md](src/README.md) 的「遊戲功能在哪裡」列出每個功能的規則、封包、存檔和測試檔。
5. 想改什麼就看 [225 擴充手冊](../docs/2-dev/22-server/225-how-to-extend.md) 對應的那一節。

## 建置、測試、執行

以下指令都在 repo 根目錄執行。第一次要先建 `ro_server\rathena` 這個 junction：

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena    # 只做一次；拆掉只能用 cmd /c rmdir ro_server\rathena
dotnet build ro_server/RoServer.slnx -c Release
```

執行檔在 `build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe`。加 `-p:EnableMcp=false` 可以不含 MCP。

```powershell
docker compose -f ro_server/docker/compose.yml up -d    # PostgreSQL 17，127.0.0.1:5440
$srv = 'build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe'
& $srv --migrate                                        # 建資料表
& $srv --add-account myname mypass M 99                 # GM 帳號
& $srv                                                  # 啟動：login 7900、char 7121、map 7122
```

平常玩用裝好的那一份。關掉伺服器後執行下面這行，會裝到 `dist/server/`，你改過的設定和自己加的 NPC、資料檔都留著（[102 §11](../docs/1-guide/102-ro-server-quickstart.md#111-裝進-distserver)）：

```powershell
python tools/package/install_server.py dist
```

測試：

```powershell
dotnet test ro_server/RoServer.slnx -c Debug            # 全部；Integration 需要 Docker
dotnet test ro_server/tests/RoServer.Core.Tests          # 只跑一個專案
pwsh ro_server/tools/gate/gate.ps1 -Quick               # 提交前的快速閘門
pwsh ro_server/tools/gate/gate.ps1                      # 合併前的全部閘門
```

## 怎麼修改

- 檔案放哪裡照 227 PRD §4.4（未公開） 的目錄結構。要加新的頂層資料夾或專案，先改那一節。
- 不要把 rAthena 的檔案複製進 `ro_server/`，閘門 `F10` 會擋。遊戲數值和新資料放 `data/import/`。
- 專案之間的引用有規則，由 `tests/RoServer.Architecture.Tests` 檢查。
- 警告當錯誤，建置要零警告。
- 新增或改掉命令列參數、設定鍵時，一起改 [109](../docs/1-guide/109-server-command-line-reference.md)。

## 相關文件

- [102 ro_server 使用說明](../docs/1-guide/102-ro-server-quickstart.md)：建置、建帳號、啟動、連線、發佈
- [109 伺服器與測試工具命令列參考](../docs/1-guide/109-server-command-line-reference.md)
- [258 ro_server 設計](../docs/2-dev/25-programs/258-ro-server-design.md)
- [259 伺服器測試工具設計](../docs/2-dev/25-programs/259-server-test-tools-design.md)
- [222 系統架構](../docs/2-dev/22-server/222-architecture.md)
- 227 實作 PRD（未公開）
