# 222 ro_server 系統架構

> 本文依據的 commit：`9ad16e0`（分支 `feature/ro-server/m0`）｜日期：2026-12-16  
> 適用範圍：`ro_server/`（C# / .NET 10 實作，目標協定 `PACKETVER 20260219` Main，Renewal 模式）

`ro_server` 是以 C#（`net10.0`，SDK `10.0.405`）實作的 Ragnarok Online 伺服器，將 **Login、Char、Map 三個服務合於同一行程**（`ro_server/src/RoServer.Host/Program.cs:1`），直接讀取 `upstream/rathena` 的 Renewal 資料庫與 NPC 腳本（透過 `ro_server/rathena` 連結），並將玩家與世界持久化資料存於 PostgreSQL（`ro_server/src/RoServer.Host/Persistence/Db.cs:1-3`）。

---

## 1. 系統總覽與元件關係圖

```mermaid
flowchart LR
    subgraph ClientSide["用戶端與本機資源"]
        RO["ro_client / 真實 RO 用戶端"]
        GRF["GRF 封存與 appearance_db"]
        Proxy["tools/RoServer.Proxy (錄製代理 / 位址改寫 / JSONL trace)"]
        Bot["tools/RoServer.Bot (負載與混沌測試機器人)"]
        Diff["tools/RoServer.Diff (跨服 diff / 經濟當機 / NPC crawler)"]
        McpCli["MCP 用戶端 / 閘門腳本 (gate.ps1, g4_mcp.py, g6_load.py)"]
    end

    subgraph Process["ro_server 單一行程 (RoServer.Host)"]
        direction TB
        subgraph Net["網路監聽層 (PacketListener / PacketConnection)"]
            Login["LoginServer :7900"]
            Char["CharServer :7121"]
            Map["MapServer :7122"]
            Auth["AuthRegistry (行程內憑證交接)"]
        end

        subgraph Engine["核心引擎與擴充層"]
            Core["RoServer.Core (GameWorld / Units / Battle / Skills / Status)"]
            Actor["MapActor (一圖一 Actor 佇列與計時器)"]
            GameApi["RoServer.GameApi (純值合約邊界，Core 以 GameApiFacade 實作)"]
            Scripting["RoServer.Scripting (NpcRuntime / VM / npc-events Actor)"]
            Content["RoServer.Content (IContentModule C# 新內容，可熱重載)"]
        end

        McpHost["McpServerHost (HTTP 127.0.0.1，33 個工具)"]
        Persist["Persistence 層 (Npgsql / Dapper / DbUp)"]
    end

    subgraph Storage["資料與檔案來源"]
        PG[("PostgreSQL 17 (預設 127.0.0.1:5440)")]
        Rathena["upstream/rathena (經 ro_server/rathena 唯讀連結)"]
        Import["ro_server/data/import/ (db / conf / npc 本機覆蓋)"]
        Proto["protocol/packets.yaml 與 packet_lengths_20260219.txt"]
    end

    RO -. "讀取地圖、貼圖與外觀" .-> GRF
    RO --> Login & Char & Map
    RO -.-> Proxy
    Proxy --> Login & Char & Map
    Bot --> Login & Char & Map
    Diff --> Proxy
    Diff --> Login & Char & Map
    McpCli --> McpHost
    Bot -. "map_loop / list_sessions" .-> McpHost
    Diff -. "vars_snapshot / MCP" .-> McpHost

    Login <--> Auth
    Char <--> Auth
    Map <--> Auth
    Map --> Core
    Core <--> Actor
    Core <--> GameApi
    GameApi <--> Scripting
    GameApi <--> Content
    McpHost --> GameApi
    McpHost --> Persist
    McpHost -. "PacketTrace / InjectAsync" .-> Map

    Login & Char & Map & Core --> Persist
    Persist <--> PG
    Core -. "啟動載入靜態 DB" .-> Rathena
    Core -. "覆蓋規則" .-> Import
    Scripting -. "載入 NPC 腳本" .-> Rathena
    Scripting -. "覆蓋腳本" .-> Import
    Net -. "長度表與編解碼" .-> Proto
```

> 出處：`ro_server/src/RoServer.Host/Program.cs:119-144`、`ro_server/src/RoServer.Host/GameServer.cs:21-123`、`ro_server/src/RoServer.Host/Mcp/McpServerHost.cs`、`ro_server/tools/RoServer.Proxy/Program.cs:1-15`、`ro_server/tools/RoServer.Bot/Program.cs:1-27`、`ro_server/tools/RoServer.Diff/Program.cs:1-23`。

---

## 2. 方案與專案分層（`RoServer.slnx`）

整個方案定義於 `ro_server/RoServer.slnx`，共 16 個 C# 專案（6 個 `src/`、7 個 `tests/`、3 個 `tools/`），共用 `ro_server/Directory.Build.props`（`net10.0`、`Nullable=enable`、`TreatWarningsAsErrors=true`、`InvariantGlobalization=true`、集中套件管理，建置產物輸出至 `build/ro_server/bin/<專案>/`）。

### 2.1 專案清單、責任與規模（實測）

以下 `.cs` 檔案數與行數為 2026-12-16 於 commit `9ad16e0` 對 `ro_server/`（排除 `bin/`、`obj/`）執行腳本統計之**實測**結果：

| 分類 | 專案 | `.cs` 檔數 | 行數 | 責任 |
| --- | --- | ---: | ---: | --- |
| `src` | `RoServer.Core` | 376 | 98,009 | 遊戲核心領域模型與邏輯：`World`、`Units`、`Battle`、`Skills`（117 檔）、`Status`、`Items`、`Economy`、`Social`、`Quests`、`Instances`、`Achievements`、`Data`（YAML/conf 讀取）、`Api`（`GameApiFacade` 與各群組的 `*ApiService`） |
| `src` | `RoServer.Protocol` | 4 | 22,646 | Wire-level 封包編解碼（`Generated/Packets.g.cs`）、`PacketIo`、`PacketLengths`、`PacketJson` |
| `src` | `RoServer.GameApi` | 29 | 2,443 | 對外與腳本/新內容互動的純值合約層（DTO、介面、事件、權限、`IContentModule`），不洩漏任何 `Core` 型別 |
| `src` | `RoServer.Scripting` | 339 | 22,457 | rAthena NPC/物品/成就腳本的詞法與語法解析器、位元組碼反組譯、VM 執行器、指令轉接層（`Commands/`）、`ScriptCheck` 與 `ContentHost`（C# 新內容載入與熱重載） |
| `src` | `RoServer.Content` | 3 | 204 | 以 C# 撰寫的新內容 NPC 模組（實作 `IContentModule`），僅透過 `RoServer.GameApi` 與遊戲互動 |
| `src` | `RoServer.Host` | 73 | 8,757 | 執行檔入口（組件名 `ro_server`）：設定載入、CLI 子命令、Login/Char/Map 網路層、PostgreSQL 持久化、GM 指令、MCP Server、腳本與內容掛載 |

> **2026-12-18 wave1 更新**：上表 `RoServer.Host` 一列是拆分前的數字。重構計畫 §6.2 Wave 1 把它拆成五個專案（`src/` 由 6 個變 10 個，方案共 20 個專案），行數為 2026-12-18 實測：
>
> | 專案 | `.cs` 檔數 | 行數 | 責任 |
> | --- | ---: | ---: | --- |
> | `RoServer.Bootstrap` | 38 | 4,190 | 平台：`ServerConfig`、`GameServer.CreateAsync`、Login／Char／Map 網路層（`Network/`、`Login/`、`Char/`，含 `PacketTrace`）、NPC 與內容掛載、各模組的介面（`Abstractions/`：`IRoServerModule`、`IPersistence`、`IAccountStore`、`ICharStore`、`IPlayerStore`、`IAutotradeStore`、`IScriptVarStore`、`IGmCommands`、`IGmCommandDispatcher`、`IDbTestTools`、`IDbFaults`、`IPacketInjector`）。只用 `Microsoft.NETCore.App`，不引用資料庫驅動與 ASP.NET Core |
> | `RoServer.Modules.Persistence` | 24 | 2,850 | PostgreSQL（Npgsql、Dapper、DbUp）與內嵌的 `db/migrations/*.sql`；`PostgresPersistence` 實作 `IPersistence` |
> | `RoServer.Modules.Gm` | 20 | 2,535 | 內建 GM 指令（`GmCommands`）與聊天的 `@`／`#` 前處理（`GmChatDispatcher`）；`GmModule` 實作 `IGmCommands` |
> | `RoServer.Modules.Mcp` | 6 | 1,012 | 伺服器 MCP（HTTP、33 個工具），唯一用 `Microsoft.AspNetCore.App` 的專案；`McpModule` 實作 `IRoServerModule` |
> | `RoServer.Host` | 1 | 146 | 執行檔入口（組件名 `ro_server`）：設定、CLI 子命令、組裝上面四個專案。`-p:EnableMcp=false` 時不引用 `Modules.Mcp`，`ro_server.runtimeconfig.json` 只剩 `Microsoft.NETCore.App` |
>
> 本文其餘章節引用的 `Host/...` 路徑，對照如下：`Host/Network`、`Host/Login`、`Host/Char`、`Host/GameServer.cs`、`Host/ServerConfig.cs`、`Host/NpcSetup.cs` → `RoServer.Bootstrap/`；`Host/Persistence/` → `RoServer.Modules.Persistence/`；`Host/Gm/` → `RoServer.Modules.Gm/`；`Host/Mcp/` → `RoServer.Modules.Mcp/`（`PacketTrace.cs` 改放 `RoServer.Bootstrap/Network/`）。遷移腳本的資源名稱仍是 `RoServer.Host.Migrations.*`，DbUp 的 `schemaversions` 記錄因此不變。
>
> **2026-12-18 boot52 更新（Wave 4）**：網路層從 `RoServer.Bootstrap` 移到新專案 `RoServer.Modules.Network`，`src/` 變 11 個專案。行數為 2026-12-18 實測（`wc -l`，含空行）：
>
> | 專案 | `.cs` 檔數 | 行數 | 責任 |
> | --- | ---: | ---: | --- |
> | `RoServer.Bootstrap` | 17 | 1,408 | 組裝根：`ServerConfig`、`GameServer.CreateAsync`、NPC 與內容掛載、各模組的介面（`Abstractions/`，多了 `IServerNetwork`）、`Login/PasswordHasher`。不開連接埠、不處理封包，總行數上限 1,500（`ModuleRules.BootstrapStaysUnderItsLineLimit`） |
> | `RoServer.Modules.Network` | 29 | 3,328 | 三個連接埠、分幀（`PacketConnection`）、`AuthRegistry`、`LoginRequests`、`MapServer` 與各封包處理、`Login/LoginServer`、`Char/CharServer`。`ServerNetwork` 實作 `IServerNetwork`，`Host` 把 `ServerNetwork.Create` 傳給 `GameServer.CreateAsync` |
>
> 拆分前 `Bootstrap` 有 4,932 行（`Network/` 佔 2,965 行）。其他移動：`PacketTrace` → `RoServer.Protocol`，`DialogPackets` → `RoServer.Core/Api`，`PluginSkillImpl` → `RoServer.Core/Skills`，郵件到期計時器 → `Core/Items/Mail.RunTimerAsync`，腳本 `atcommand` 的紀錄 → `Core/World/AtCommandLog.WriteScriptCommand`，NPC 檔的 mapflag 一行 → `Core/World/NpcMapflag`。測試仍用 `f.Server.Map`、`f.Server.Auth`：那是 `RoServer.Modules.Network` 的 C# 14 擴充成員（`GameServerNetwork`）。`Modules.Network` 只引用 `Bootstrap`、`Core`、`GameApi`、`Protocol`；`Bootstrap`、`Modules.Gm`、`Modules.Mcp`、`Modules.Persistence` 都不引用它（`ModuleRules`）。
| `tests` | `RoServer.Architecture.Tests` | 2 | 130 | 架構相依規則檢查（`.csproj` 與建置後組件）、`GameApi` 與 `Content` 邊界檢查 |
| `tests` | `RoServer.Core.Tests` | 155 | 33,139 | 核心單元測試（地圖 actor、尋路、資料載入、能力值、戰鬥、全職業技能、狀態、經濟、公會、副本、寵物等） |
| `tests` | `RoServer.GameApi.Tests` | 33 | 4,575 | Game API 合約、序列化、權限、事件、對話 session 與 `api-surface.txt` 快照測試 |
| `tests` | `RoServer.Integration.Tests` | 50 | 6,083 | 真實 TCP socket 與 Testcontainers PostgreSQL 端對端整合測試 |
| `tests` | `RoServer.Protocol.Tests` | 4 | 252 | 封包測試向量來回編解碼、golden trace 逐 byte 驗證與長度表測試 |
| `tests` | `RoServer.Proxy.Tests` | 1 | 161 | 錄製代理分幀、位址改寫與 JSONL 格式測試 |
| `tests` | `RoServer.Scripting.Tests` | 34 | 5,708 | 腳本解析、V2 反組譯比對、VM 執行、指令轉接、Content 熱重載與 `--script-check` 測試 |
| `tools` | `RoServer.Bot` | 5 | 996 | 無畫面負載與混沌測試機器人（登入、移動、聊天、打怪、斷線重連風暴、回報延遲與 `map_loop`） |
| `tools` | `RoServer.Diff` | 9 | 2,227 | 跨服差異測試情境播放器、經濟當機壓測工具、NPC 對話爬蟲（`crawl`）與任務腳本走查（`walk`） |
| `tools` | `RoServer.Proxy` | 5 | 452 | 中間人錄製代理（改寫 `0x0ac4`/`0x0ac5` 位址、輸出 JSONL trace、`check`/`decode` 子命令） |
| **合計** | **16 個專案** | **1,122** | **208,239** | |

### 2.2 相依方向與禁止規則

`ro_server/tests/RoServer.Architecture.Tests/ReferenceRules.cs:11-78` 與 `ContentRules.cs:9-50` 同時檢查 `.csproj` 的 `<ProjectReference>` 與建置後組件的 `GetReferencedAssemblies()`，確保以下單向分層（白名單制，未列出者一律禁止）：

```mermaid
flowchart BT
    Protocol["RoServer.Protocol<br/>(無專案相依)"]
    GameApi["RoServer.GameApi<br/>(無專案相依)"]
    Core["RoServer.Core<br/>(Package: YamlDotNet)"]
    Scripting["RoServer.Scripting"]
    Content["RoServer.Content"]
    Bootstrap["RoServer.Bootstrap<br/>(只用 Microsoft.NETCore.App)"]
    Persistence["RoServer.Modules.Persistence<br/>(Npgsql, Dapper, DbUp)"]
    Gm["RoServer.Modules.Gm"]
    Mcp["RoServer.Modules.Mcp<br/>(Microsoft.AspNetCore.App)"]
    Host["RoServer.Host<br/>(ro_server.exe)"]

    Core --> GameApi
    Core --> Protocol
    Scripting --> GameApi
    Content --> GameApi
    Bootstrap --> Core & GameApi & Protocol & Scripting & Content
    Persistence --> Bootstrap & Core & Scripting
    Gm --> Bootstrap & Core & GameApi & Protocol
    Mcp --> Bootstrap & Core & GameApi & Protocol & Scripting
    Host --> Bootstrap & Persistence & Gm & Core & GameApi & Protocol & Scripting
    Host -. "EnableMcp != false" .-> Mcp
```

明確禁止的相依與邊界規則（`ReferenceRules.cs:11-78`、`ContentRules.cs:13-50`）：

1. **`RoServer.Protocol` 與 `RoServer.GameApi`**：不得相依任何其他 `RoServer.*` 專案（底層零相依）。
2. **`RoServer.GameApi` 不得洩漏 `Core` 型別**：`GameApiExposesNoCoreTypes`（`ReferenceRules.cs:64-78`）反射檢查所有 exported type 的方法回傳值、參數與屬性，禁止出現 `RoServer.Core.*`。
3. **`RoServer.Scripting` 不得相依 `Core`、`Protocol` 或 `Host`**：只能相依 `RoServer.GameApi`，確保腳本層只能經由穩定合約操作遊戲。
4. **`RoServer.Content` 只能相依 `RoServer.GameApi` 與 .NET Framework**：`ContentRules.cs:14-41` 禁止引用任何第三方套件或其他 `RoServer.*` 組件，且內部成員（含 `NonPublic`）不得出現 `Core`/`Scripting`/`Host`/`Protocol` 型別；所有實作 `IContentModule` 的類別必須為 `public` 且具無參數公開建構子（`ContentRules.cs:44-50`）。
5. **`RoServer.Core` 不得相依 `Scripting`、`Content` 或 `Host`**：只允許相依 `GameApi` 與 `Protocol`（加上 `YamlDotNet`），確保核心領域邏輯不依賴資料庫、網路 socket 或腳本執行器；需要腳本能力時由 `Host` 透過介面橋接注入（如 `ItemScriptBridge`、`VariableStoreBridge`、`CharVariablesBridge`）。
6. **`tools/*`（`Bot`、`Diff`、`Proxy`）**：僅相依 `RoServer.Protocol`（各 `.csproj`），透過 TCP 與 HTTP MCP 以黑箱方式互動，不直接引用伺服器核心。
7. **模組邊界（2026-12-18 wave1，`ModuleRules.cs`）**：`RoServer.Bootstrap` 不得引用 `Modules.*`、資料庫驅動或 ASP.NET Core；`Modules.Mcp` 與 `Modules.Gm` 互不引用，也不引用 `Modules.Persistence`；只有 `Modules.Mcp` 能用 `Microsoft.AspNetCore.App`；`RoServer.Host` 對 `Modules.Mcp` 的引用必須帶 `EnableMcp` 條件；遷移資源名稱必須維持 `RoServer.Host.Migrations.*`。`HostBuildsAsRoServer` 從 `.csproj` 讀 `AssemblyName`，`GameApiExposesNoCoreTypes` 改用 `TypeLeaks`，會往泛型參數、陣列、事件、欄位與建構子裡找。

---

## 3. 啟動流程

伺服器入口位於 `ro_server/src/RoServer.Host/Program.cs:28-144`，完整生命週期依序如下：

1. **載入設定檔（`Program.cs:34-35`）**：
   - `ServerConfig.Load(Arg("--config"))` 從目前工作目錄與 `AppContext.BaseDirectory` 向上尋找 `RoServer.slnx` 定位 `BaseDir`（`ro_server/src/RoServer.Host/ServerConfig.cs:71-81`），預設讀取 `ro_server/conf/ro_server.json`，未填欄位採 `ServerConfig` 預設值。
   - 若帶 `--content-reload`，覆寫 `config.ContentHotReload = true`。
2. **離線腳本工具短路線（不連資料庫，`Program.cs:36-59`）**：
   - `--script-check`：執行 `RoServer.Scripting.ScriptCheck.Run(...)` 解析全部 NPC 檔並印出 V1 報告，依 `dev`/`strict` 模式回傳 0 或 1 結束。
   - `--script-disasm`：執行 `ScriptDisassemblyDump.Run(...)` 輸出 V2 反組譯並可比對 rAthena `DEBUG_DISASM` log 後結束。
3. **資料庫連線與自動遷移（`Program.cs:61-63`）**：
   - 建立 `new Db(config.Database)`（若連線字串未指定 `Pool Size`，自動設 `MaxPoolSize = 64` 以免打爆 PostgreSQL 預設 100 連線，`Persistence/Db.cs:25-32`）。
   - 呼叫 `db.Migrate()`，由 DbUp 自動建庫（若不存在）並以「每個 `.sql` 一筆交易」套用嵌於組件內的 `db/migrations/*.sql`（`Persistence/Db.cs:42-53`）。若帶 `--migrate` 則就此結束。
4. **管理 CLI 短路線（`Program.cs:65-117`）**：
   - 處理 `--add-account`、`--add-accounts`、`--add-char`，完成後結束。
5. **執行緒池預熱與核心資料載入（`Program.cs:119-127`）**：
   - 將 `ThreadPool` 最小 worker 執行緒數提高至至少 `64`（`Program.cs:123-125`），避免登入/登出尖峰與同步經濟寫入造成 thread pool 爬升延遲。
   - 呼叫 `GameData.Load(new RathenaPaths(...))`（`Core/World/GameWorld.cs:299-364`）依序載入所有 rAthena 靜態資料庫（物品、職業、精煉、battle config、屬性/體型修正、地圖快取 `map_cache.dat`、魔物、刷怪定義、隨機屬性、技能樹、狀態、任務、副本、寵物、夥伴、成就、商城、公會、城堡、戰場、訊息表、barter 等共 30 餘種 DB）。
6. **組裝 `GameServer`（`Program.cs:128-130`、`GameServer.cs:21-123`）**：
   - 載入封包長度表 `PacketLengths.Load(...)`（`GameServer.cs:24`）。
   - 建立 `AccountStore`、`CharStore`、`PlayerStore`、`AuthRegistry`、`GameWorld`，並掛接各持久化 Store（`EconomyStore`、`MarketStore`、`GuildStore`、`GuildStorageStore`、`CastleStore`、`SocialStore`、`NpcMarketStore`、`NpcBarterStore`、`FamilyStore`、`FameStore`）及預載氏族與名聲排行（`GameServer.cs:26-60`）。
   - 建立 `GameApiFacade`、物品腳本與成就腳本執行器（`ItemScriptBridge`、`AchievementScriptRunner`）、`M5Setup`、`GmCommands`（並將 `Api.AtCommandRunner` 串接至 `Gm.RunAsync`）（`GameServer.cs:41-78`）。
   - 建立 `LoginServer`、`CharServer`、`MapServer` 三個服務處理器（`GameServer.cs:79-82`）。
   - **NPC 與腳本載入（`config.LoadNpcs == true`，`GameServer.cs:83-97`）**：呼叫 `NpcSetup.Load(...)` 解析 NPC 檔、檢查指令轉接涵蓋率（`strict` 失敗直接丟例外中止啟動）、建立 `npc-events` 獨立 `MapActor`（`WaitsOnMaps = true`）、放置 NPC 與 mapflags、建立 barter NPC，並讓 `ItemScripts.Runner` 與 `Npcs` 共用同一份字串表與變數儲存。
   - 掛接 `ScriptVarStore`（`World.CharVariables`、`World.Variables`）；於 `OnInit` 前先載入資料庫的 `$` 伺服器變數（`ScriptVars.LoadServerAsync()`）以及 `market`/`barter` 庫存，接著呼叫 `Npcs.Start()` 觸發 `OnInit`、時鐘與玩家事件訂閱，再非同步初始化城堡與 `OnAgitInit*`（`GameServer.cs:99-118`）。
   - **C# 新內容載入（`config.ContentEnabled == true`，`GameServer.cs:120-122`）**：呼叫 `ContentSetup.Load(...)`；若開啟 `ContentHotReload` 則監看 `ContentPath` 資料夾並於可回收的 `AssemblyLoadContext` 重載 DLL，否則載入內建 `RoServer.Content` 組件。若與 rAthena NPC 撞名會丟出 `ContentLoadException` 中止啟動。
7. **啟動 MCP 與三服務監聽（`Program.cs:133-143`、`GameServer.cs:199-217`）**：
   - 若啟用 MCP（`config.McpEnabled || --mcp`），先啟動 `McpServerHost` 並將 URL 與三級 token 寫入 `McpInfoFile`（預設 `build/ro_server_mcp.json`）。
   - `GameServer.RunAsync` 先從資料庫還原 `@autotrade` 的露天商店與收購商店（`GameServer.cs:204-208`），再用 `Task.WhenAll` 同時啟動：
     - `PacketListener("login", 7900)`、`PacketListener("char", 7121)`、`PacketListener("map", 7122)`
     - 背景週期任務：`Map.AutosaveAsync`、`MapregSaveAsync`、`World.Guilds.RunTimersAsync`、`MailTimerAsync`
8. **優雅關機（`GameServer.cs:218-235`）**：
   - 收到 `Ctrl+C` 取消 token 後，依序：儲存所有線上玩家（限時 30 秒）→ 儲存 `$` 伺服器變數（限時 10 秒）→ 停止 NPC 事件執行器 → 卸載副本（不觸發 `OnInstanceDestroy`）→ 結算公會經驗快取並 flush 待寫入公會資料（限時 10 秒）→ 釋放 `Content` → `World.Stop()` 停止所有地圖 actor。

---

## 4. 網路層（`Host/Network`、`Login`、`Char`）

### 4.1 協定與封包來源（`RoServer.Protocol`）

- **`Generated/Packets.g.cs`**：由 `tools/datagen/gen_packets.py` 從 `protocol/packets.yaml` 自動產生，與 C++ `ro_core` 共用同一份協定定義（`ro_server/src/RoServer.Protocol/Generated/Packets.g.cs:1-2`）。
- **`PacketIo.cs`**：提供 `PacketWriter` / `PacketReader`（little-endian 整數、保留結尾 NUL 的固定長文字、網路位元組序 IP、rAthena `WBUFPOS`/`WBUFPOS2` 3/6 byte 座標壓縮、`IPacket` 介面，見 `RoServer.Protocol/PacketIo.cs:1-100`）。
- **`PacketLengths.cs`**：讀取 `protocol/packet_lengths_20260219.txt`（由 `tools/datagen/gen_packet_lengths.py` 自 rAthena 產生），並以 `PacketTable.All`（來自 `packets.yaml`）覆寫合併，將每個 `ushort` 封包 ID 對應至固定長度或 `-1`（變動長度，offset 2 為 `u16` 總長，見 `RoServer.Protocol/PacketLengths.cs:1-48`）。

### 4.2 連線模型與封包收發（`PacketConnection.cs`）

- **`PacketListener`**（`Host/Network/PacketConnection.cs:118-144`）：以 `TcpListener` 監聽指定位址與 port；每接受一個 `TcpClient` 就建立 `PacketConnection`（開啟 `NoDelay = true`），並以 `Task.Run` 啟動獨立的連線處理協程。若開啟 MCP `PacketTrace`，會掛上 `conn.Trace` 記錄所有 `c2s`/`s2c` 封包。
- **讀寫分離（`PacketConnection.cs:16, 40-107`）**：
  - **讀取端**：單一迴圈從 `NetworkStream` 讀入 64 KB（滿則倍增）緩衝區，依 `PacketLengths` 切出完整封包，逐一 `await onPacket(packet)` 循序處理。遇到未知封包 ID 或長度 `< 4` 丟出 `ProtocolException` 並斷線。
  - **寫入端**：`Send(IPacket)` / `SendRaw(byte[])` 非同步寫入無界 `Channel<byte[]>`（`SingleReader = true`），由獨立的 `WriteLoop()` 依序寫回 socket，避免地圖執行緒或呼叫端被網路 I/O 阻塞。

### 4.3 三服務派發與連線生命週期

三服務位於同一行程，透過記憶體內的 **`AuthRegistry`**（`Host/Network/AuthRegistry.cs:14-60`）交接 30 秒有效的單次憑證（`LoginTicket`、`MapTicket`，以 `ConcurrentDictionary` 儲存、驗證成功即移除）：

1. **LoginServer（`Host/Login/LoginServer.cs:21-91`）**：
   - 以 `switch (id)` 處理 `CA_LOGIN`（以及忽略 keepalive `0x0204`/`0x0200`）。
   - 查 `AccountStore` 並以 `PasswordHasher`（PBKDF2）驗證密碼與帳號狀態；通過後寫入登入紀錄、`auth.IssueLogin(...)` 簽發 `LoginTicket`，回傳 `AC_ACCEPT_LOGIN`（帶 `PublicIp` 與 `CharPort`）。
2. **CharServer（`Host/Char/CharServer.cs:33-113`）**：
   - 未驗證前只接受 `CH_ENTER`（與 `Ping`）。驗證 `auth.TakeLogin(...)` 通過後，先送 4 byte 原始 `AccountId`（`HcAccountId`，無 packet id，符合 rAthena `char_clif.cpp:850-853`），再依序送出角色槽位與列表封包（`HcAcceptEnter2`、`HcAcceptEnter`、`HcCharlistNotify`、`HcBlockCharacter`、`HcSecondPasswdLogin`）。
   - 處理建角（`CH_MAKE_CHAR`）、刪角預約/確認/取消、翻頁與選角（`CH_SELECT_CHAR`）。選角時呼叫 `auth.IssueMap(...)` 並回傳 `HC_NOTIFY_ZONESVR`（帶 `PublicIp`、`MapPort` 與 `LastMap + ".gat"`）。
3. **MapServer（`Host/Network/MapServer.cs:45-180, 604-839`）**：
   - 每條連線配有 `Session`，並以 `SemaphoreSlim Gate(1, 1)` 確保來自 socket 與 MCP `inject_packet`（`MapServer.Inject.cs`）的封包一次只處理一個。
   - **進場（`OnEnter`，`MapServer.cs:612-770`）**：首包必須是 `CZ_ENTER2`。驗過 `auth.TakeMap(...)` 後，若同帳號已在線上則踢除舊連線（`ScNotifyBan(2)`）並等待其離開；接著載入角色與所屬容器/狀態（`PlayerStore.LoadAsync`、`LoadCartAsync`）、註冊至 `GameWorld`、送出 `EnterSequence.Authok` 與背包/信箱/成就資料。
   - **地圖就緒（`CZ_NOTIFY_ACTORINIT`，`MapServer.cs:72-117`）**：設定 `s.LoadEndPending = true` 後將進圖工作 `Post` 至目標地圖的 `MapActor`（執行 `EnterSequence.LoadEnd`、`map.Add(p)`、還原 `ScData`/`BonusScripts`/夥伴/寵物/任務/公會/事件發布等）。在 `LoadEndPending` 期間抵達的後續封包會排入同一地圖佇列，保證在 `map.Add` 之後依序執行（`MapServer.cs:30-37, 128-130`）。
   - **遊戲中派發**：以大型 `switch (id)` 派發並拆至 `SocialPackets`、`MarketPackets`、`PetPackets`、`CompanionPackets`、`ItemUiPackets*`、`M5Packets`、`FamePackets`、`BattlegroundPackets`、`DialogPackets` 等輔助類別。所有會改動地圖狀態的請求皆透過 `Post(p, map => ...)` 投遞至該玩家目前所屬的 `MapActor` 佇列（`MapServer.cs:604-610`），連線本身不直接修改地圖狀態。
   - **離場（`LeaveAsync`，`MapServer.cs:775-839`）**：除非處於 `@autotrade` 狀態（`MapServer.Autotrade.cs`），否則取消進行中的 NPC 對話、通知副本、向地圖 actor `Ask` 移除玩家並於地圖佇列上截取 `SaveSnapshot`、登出存檔（失敗重試最多 5 次，指數退避）、最後才從 `GameWorld` 移除線上索引並釋放記憶體狀態；若是返回選角（`s.Restarting`）則透過 `auth.Reissue(ticket)` 重新簽發 `LoginTicket`。

### 4.4 玩家連線與封包流 UML 循序圖

以下循序圖完整呈現玩家從帳號登入（`CA_LOGIN`）、角色選擇、進入地圖（`ZC_ACCEPT_ENTER` / `CZ_NOTIFY_ACTORINIT`）到斷線存檔的跨服務與跨執行緒封包生命週期（所有封包 ID 皆對應 `RoServer.Protocol/Generated/Packets.g.cs` 實作）：

```mermaid
sequenceDiagram
    autonumber
    participant C as Client (ro_client)
    participant L as LoginServer (:7900)
    participant Ch as CharServer (:7121)
    participant M as MapServer (:7122)
    participant A as MapActor (目標地圖)
    participant DB as PostgreSQL

    Note over C,DB: 1. 登入驗證 (Host/Login/LoginServer.cs)
    C->>L: CA_LOGIN (0x0064) [Username, Password]
    L->>DB: AccountStore.FindAsync / RecordLoginAsync
    DB-->>L: AccountRow (PBKDF2 驗證通過)
    Note right of L: AuthRegistry.IssueLogin() 簽發 30s LoginTicket
    L-->>C: AC_ACCEPT_LOGIN (0x0ac4) [LoginId1, LoginId2, Aid, CharPort]

    Note over C,DB: 2. 角色列表與選角 (Host/Char/CharServer.cs)
    C->>Ch: CH_ENTER (0x0065) [Aid, LoginId1, LoginId2, Sex]
    Note right of Ch: AuthRegistry.TakeLogin() 單次驗票
    Ch-->>C: HcAccountId (4-byte raw Aid)
    Ch->>DB: CharStore.ListAsync(accountId)
    DB-->>Ch: List<CharacterRow>
    Ch-->>C: HC_ACCEPT_ENTER2 (0x082d) + HC_ACCEPT_ENTER (0x006b)
    Ch-->>C: HC_CHARLIST_NOTIFY (0x09a0) + HC_BLOCK_CHARACTER (0x020d) + HC_SECOND_PASSWD_LOGIN (0x08b9)
    C->>Ch: CH_SELECT_CHAR (0x0066) [Slot]
    Ch->>DB: CharStore.GetAsync(charId)
    DB-->>Ch: CharacterRow (LastMap, LastX, LastY)
    Note right of Ch: AuthRegistry.IssueMap() 簽發 30s MapTicket
    Ch-->>C: HC_NOTIFY_ZONESVR (0x0ac5) [Cid, MapName.gat, PublicIp, MapPort]

    Note over C,DB: 3. 進圖認證與資料載入 (Host/Network/MapServer.cs OnEnter)
    C->>M: CZ_ENTER2 (0x0436) [Aid, Gid, AuthCode, Sex]
    Note right of M: AuthRegistry.TakeMap() 驗票；若重複登入則踢除舊連線
    M->>DB: CharStore.GetAsync + PlayerStore.LoadAsync + MarketStore.LoadCartAsync
    DB-->>M: 角色、背包、技能、任務、快捷列、狀態異常與手推車資料
    Note right of M: GameWorld.TryAddOnline(player)
    M-->>C: ZC_AID (0x0283) + ZC_ACCEPT_ENTER (0x02eb) + ZC_NPCACK_MAPMOVE (0x0091)
    M-->>C: EnterSequence.InventoryReceived / Mail.LoadInbox / WeightLimit

    Note over C,DB: 4. 地圖就緒與視野加入 (CZ_NOTIFY_ACTORINIT)
    C->>M: CZ_NOTIFY_ACTORINIT (0x007d)
    M->>A: Post(EnterSequence.LoadEnd + map.Add(player) + ScData/Companion/Quest 還原)
    A-->>C: ZC_NOTIFY_NEWENTRY (0x09fe) / ZC_NOTIFY_STANDENTRY (0x09ff) (視野內單位互相顯現)
    Note right of A: 後續移動、攻擊、技能封包皆由 MapServer.Post 投遞至此 MapActor 循序執行

    Note over C,DB: 5. 斷線離場與存檔 (MapServer.cs LeaveAsync)
    C--xM: TCP 斷線 (非 @autotrade 狀態)
    M->>A: Ask(map.Remove(player, Retired) + 截取 SaveSnapshot)
    A-->>C: ZC_NOTIFY_VANISH (0x0080) (廣播予視野內其他玩家)
    A-->>M: SaveSnapshot
    M->>DB: PlayerStore.SaveAsync(snap) (失敗指數退避重試最多 5 次)
    DB-->>M: COMMIT 成功
    Note right of M: GameWorld.RemoveOnline(player) 並釋放記憶體狀態
```

---

## 5. 遊戲迴圈與執行緒模型

### 5.1 每張地圖獨立的 Actor 迴圈（無鎖單執行緒假設）

`ro_server` 採用 **一圖一 Actor（One map = one `MapActor`）** 的並發模型（`Core/World/MapActor.cs:1-12`、`Core/World/GameWorld.cs:32-45`）：

- **延遲建立**：地圖（`MapInstance`）在首次被 `GameWorld.Map(name)` 存取時建立，並以 `Task.Run(() => m.Actor.RunAsync(_stop.Token))` 在 .NET `ThreadPool` 上啟動專屬非同步迴圈（測試時可設 `RunActors = false` 改由測試手動 `Pump()`）。
- **單一消費者佇列 + 最小堆計時器**：每個 `MapActor` 內含一個無界 `Channel<Action>`（`SingleReader = true`）與一個依 `(Due, Seq)` 排序的 `PriorityQueue<TimerHandle, (long Due, long Seq)>`（對應 rAthena `timer.cpp`）。
- **非固定頻率 tick（事件與計時器驅動）**：`RunAsync`（`MapActor.cs:271-295`）每次呼叫 `Pump()` 清空所有待處理工作與所有到期計時器（每執行完一個到期計時器也會立即再 `RunJobs()`，與 rAthena 主迴圈一致），接著計算距離下一個計時器 `NextDue` 的時間，用 `Task.WhenAny(work, Task.Delay(wait))` 休眠，有新工作或計時器到期即刻喚醒。每次有做事的 `Pump` 都會記錄耗時於 `MapLoopStats`（供 MCP `map_loop` 查詢 p50/p95/p99）。
- **故障隔離**：`Pump(throwFaults: false)` 將每個 job 與 timer 包在獨立 `try/catch` 中，單一錯誤只記錄並累計 `FaultCount`，不中斷地圖迴圈；重複計時器若連續失敗達 `MaxTimerFailures = 10` 次會自動取消（`MapActor.cs:184, 200-254`）。
- **執行緒安全檢查（`CheckAccess`）**：`MapActor` 以 `[ThreadStatic] private static MapActor? _current` 標記目前正在執行哪個 actor。所有讀取或修改 `MapInstance` 狀態的方法都呼叫 `Actor.CheckAccess()`，若從非該地圖的執行緒觸碰會直接丟出 `InvalidOperationException`（`MapActor.cs:41, 68-72`）。

### 5.2 跨 Actor 通訊規則與 NPC 事件 Actor

- **禁止地圖之間同步等待（避免死鎖）**：地圖 A 的工作不得對地圖 B 呼叫 `Ask`（同步等待結果）。`MapActor.CheckCrossActorAsk()`（`MapActor.cs:88-122`）在 `DEBUG` 建置（含所有單元與整合測試）會直接丟例外，在 `Release` 建置則每對地圖記錄一次 log。跨地圖操作應使用 `Post`（單向）或 `Request`（附掛 continuation 再 `Post` 回自己佇列，不阻塞）。
- **唯一的例外 — `npc-events` Actor（`WaitsOnMaps = true`）**：無附掛玩家的腳本（`OnInit`、`OnTimer`、時鐘事件、`donpcevent`、玩家離線後的 `sleep`）集中在一個獨立的 `MapActor("npc-events")` 上執行（`Host/NpcSetup.cs:5-7, 68`）。因為它需要透過 `GameApi` 讀寫各張地圖，所以標記為 `WaitsOnMaps = true`，允許它 `Ask` 任何地圖；相對地，**任何地圖 actor 只能對它 `Post`，絕不能 `Ask` 它**，確保等待圖無環（DAG）不會死鎖（`MapActor.cs:100-112`）。
- **跨執行緒世界索引**：`GameWorld` 以 `ConcurrentDictionary` 維護 `_maps`、`_byAccount`、`_byName`、`_unitMaps`（`UnitAt`/`UnitsOn` 提供其他 actor 查詢單位所在地的執行緒安全快照，`GameWorld.cs:11-24`）。
- **執行緒池調校**：由於地圖 actor 跑在 `ThreadPool` 上且經濟寫入（`EconomyCommit`）會同步寫入資料庫，`Program.cs:120-125` 啟動時將 `ThreadPool` 最小 worker 數設為 64，防止大量登入/登出阻塞 pool 導致佇列暴增。

### 5.3 `World`、`Units`、`Battle`、`Skills`、`Status` 的關係

```mermaid
flowchart TD
    GW["GameWorld (Core/World)<br/>地圖表 / 線上玩家 / Guilds / Social / Instances / Battlegrounds"]
    MI["MapInstance (一圖一 MapActor)<br/>_units 字典 / MapCells / 視野掃描 InSight(AREA_SIZE=14)"]
    Unit["Unit 抽象基底 (Core/Units/Unit.cs)<br/>座標 / 移動路徑與 WalkTimer / 戰鬥目標與 AttackTimer / CastState / StatusChanges"]
    Sub["Player / Mob / Npc / Pet / Homunculus / Mercenary / Elemental / FloorItem"]
    Battle["Core/Battle<br/>Combat / WeaponAttack / MagicAttack / MiscAttack / Pvp / WoeBattle / Battlegrounds"]
    Skills["Core/Skills (117 檔)<br/>UnitSkill 施法管線 + 各職業技能實作 + SkillUnits 地面技能"]
    Status["Core/Status<br/>StatusChange (SC 計時與狀態) / StatusCalcPort (能力值重算) / ScData / BonusScripts / NaturalHeal"]

    GW --> MI
    MI --> Unit
    Unit --> Sub
    Battle --> Unit & MI & Status
    Skills --> Unit & MI & Battle & Status
    Status --> Unit & MI
```

- **單位階層（`Core/Units/Unit.cs:7-84`）**：所有地圖上具座標的物件皆繼承 `Unit`（對應 rAthena `block_list + unit_data`），內含移動狀態（`Path`、`WalkTimer`）、戰鬥與追擊狀態（`Target`、`AttackTimer`、`CanActTick`、`IsDead`）、施法狀態（`CastState`）與狀態異常容器（`StatusChanges Sc`）。
- **視野與移動（`Core/World/MapInstance.cs:2-4, 45-56`）**：採用 rAthena 的方形視野（`AreaSize = 14`），目前以線性掃描 `_units` 實作 `InSight`（尚未改為 block grid，依壓測結果決定是否需要）。刷怪線照 rAthena 的 `dynamic_mobs`：地圖上有玩家時才有魔物，最後一個玩家離開 300 秒後移除（`Core/World/MapInstance.DynamicMobs.cs`，2026-12-18 perf48）。
- **戰鬥、技能與狀態的協作**：
  - 所有操作都在所屬 `MapInstance.Actor` 執行，並透過 `MapActor.AddTimer` 排程移動步進、攻速延遲、延遲傷害、詠唱結束、地面技能 tick、魔物 AI、自然回復（`NaturalHeal`）與狀態異常到期/週期效果。
  - `Core/Skills/` 目前已擴展至 117 個檔案，涵蓋初心者、一轉、二轉、進階二轉、三轉、四轉、擴充職業、生命體、傭兵、精靈、公會與魔物技能（見 `Core/Skills/` 目錄列表）。
  - `Core/Status/StatusCalcPort` 整合裝備、卡片、精煉、隨機屬性、附魔等級、`StatusChange` 與 `ItemScriptBridge` 計算最終能力值。

### 5.4 核心領域模型 UML 類別圖

以下 `classDiagram` 直接核對 `ro_server/src/RoServer.Core/` 現行原始碼繪製。其中地圖實例類別名為 `MapInstance`、魔物為 `Mob`、地面技能方塊為 `SkillUnitBl`，而生命體（`Homunculus`）、傭兵（`Mercenary`）與精靈（`Elemental`）共同繼承抽象基底 `Companion`：

```mermaid
classDiagram
    class GameWorld {
        +GameData Data
        +IGameClock Clock
        +NpcRegistry Npcs
        +MapFlags MapFlags
        +GuildService Guilds
        +Battlegrounds Battlegrounds
        +Map(string name) MapInstance
        +UnitAt(int id) ValueTuple
        +UnitsOn(MapInstance map) List~Unit~
        +TryAddOnline(Player p) bool
        +RemoveOnline(Player p) void
        +OnlineByAccount(int aid) Player
        +OnlineByChar(int charId) Player
        +WarpAsync(Player p, string mapName, int x, int y) Task~bool~
        +AddNpc(NpcSpawn spawn) Npc
        +Stop() void
    }

    class MapInstance {
        +string Name
        +MapCells Cells
        +MapActor Actor
        +long Now
        +IEnumerable~Unit~ Units
        +IEnumerable~Player~ Players
        +Find(int id) Unit
        +InSight(int x, int y, Unit except) IEnumerable~Unit~
        +SendArea(int x, int y, IPacket packet, Unit except) void
        +Add(Unit unit, bool spawned) void
        +Remove(Unit unit, VanishType how, bool notify) void
        +WalkTo(Unit unit, int x, int y) bool
        +StopWalking(Unit unit, bool sendStop) void
    }

    class MapActor {
        +string Name
        +IGameClock Clock
        +MapLoopStats LoopStats
        +bool IsCurrent
        +bool WaitsOnMaps
        +long FaultCount
        +CheckAccess() void
        +Post(Action job) void
        +Ask~T~(Func~T~ job) Task~T~
        +Request~T~(Func~T~ job) Task~T~
        +AddTimer(long dueMs, Action action, long intervalMs) TimerHandle
        +Pump() int
        +RunAsync(CancellationToken stop) Task
    }

    class IClient {
        <<interface>>
        +Send(IPacket packet) void
        +Disconnect() void
    }

    class GameApiFacade {
        +EventBus Bus
        +DialogSessions Dialogs
        +IDialogApi Dialog
        +IPlayerApi Player
        +IMovementApi Movement
        +IInventoryApi Inventory
        +IAdminApi Admin
        +ISocialApi Social
        +IEconomyApi Economy
    }

    class Unit {
        <<abstract>>
        +int Id
        +MapInstance Map
        +int X
        +int Y
        +Dir Dir
        +int Speed
        +bool IsWalking
        +bool IsAttacking
        +bool IsDead
        +StatusChanges Sc
        +CastState Cast
        +DisplayName* string
        +AppearPacket(long now, bool spawned)* IPacket
    }

    class Player {
        +IClient Client
        +int AccountId
        +int CharId
        +int GroupId
        +CharacterRow Character
        +List~InventoryItem~ Inventory
        +Dictionary~int, int~ Skills
        +StatusData Status
        +bool OnMap
        +Homunculus Homun
        +Mercenary Merc
        +Elemental Elem
        +ReplaceClient(IClient client) void
        +SaveTo(CharacterRow row, MapInstance lastMap) void
    }

    class Mob {
        +MobData Data
        +SpawnData Spawn
        +string Name
        +int Level
        +int Hp
        +int MaxHp
        +StatusData Status
        +MobMode Mode
        +int MasterId
        +string NpcEvent
    }

    class Npc {
        +NpcSpawn Spawn
        +NpcSubtype Subtype
        +int Class
        +int NpcLevel
        +StatusData NpcStatus
        +LookOf(int type) int
    }

    class Pet {
        +Player Master
        +PetRecord Record
        +MobData Mob
        +PetData Db
        +StatusData Status
        +int RateFix
    }

    class FloorItem {
        +InventoryItem Item
        +ItemData Data
        +int Amount
        +int MobId
        +bool Looted
    }

    class SkillUnitBl {
        +SkillUnitCell Cell
        +SkillUnitGroup Group
    }

    class Companion {
        <<abstract>>
        +Player Owner
        +StatusData Status
        +bool ClientControlled
        +Hp* int
        +Sp* int
        +Level* int
        +ClassId* int
        +BlType* BlType
    }

    class Homunculus {
        +HomunculusData Db
        +int HomunId
        +int HomLevel
        +int Intimacy
        +int Hunger
        +HomState Vaporize
        +Dictionary~int, int~ Skills
    }

    class Mercenary {
        +MercenaryData Db
        +int MercId
        +int KillCount
        +long LifeTime
        +Dictionary~int, long~ SkillCooldowns
    }

    class Elemental {
        +ElementalData Db
        +int EleId
        +int Mode
        +long LifeTime
        +Lifetime(long now) long
    }

    GameWorld "1" *-- "0..*" MapInstance : manages _maps
    GameWorld "1" o-- "0..*" Player : indexes online
    MapInstance "1" *-- "1" MapActor : owns queue
    MapInstance "1" o-- "0..*" Unit : contains _units
    GameApiFacade --> GameWorld : services delegate via MapActor
    Player --> IClient : sends packets
    Player "1" o-- "0..1" Homunculus : owns
    Player "1" o-- "0..1" Mercenary : contracts
    Player "1" o-- "0..1" Elemental : summons
    Pet --> Player : follows Master
    Companion --> Player : belongs to Owner

    Unit <|-- Player
    Unit <|-- Mob
    Unit <|-- Npc
    Unit <|-- Pet
    Unit <|-- FloorItem
    Unit <|-- SkillUnitBl
    Unit <|-- Companion
    Companion <|-- Homunculus
    Companion <|-- Mercenary
    Companion <|-- Elemental
```

> 出處：`Core/World/GameWorld.cs`、`Core/World/MapInstance.cs`、`Core/World/MapActor.cs`、`Core/IClient.cs`、`Core/Api/GameApiFacade.cs`、`Core/Api/ApiServiceBase.cs`、`Core/Units/{Unit,Player,Mob,Npc,Pet,Companion,Homunculus,Mercenary,Elemental}.cs`、`Core/Items/FloorItems.cs`、`Core/Skills/SkillUnitBlocks.cs`。

---

## 6. 資料來源與持久化

### 6.1 rAthena YAML / conf 直接讀取與覆蓋規則

`ro_server` 不複製 rAthena 檔案（由閘門 `F10` 強制檢查），而是透過 `ro_server/rathena`（指向 `upstream/rathena` 的目錄連結）原地讀取（`Core/Data/RathenaYaml.cs:1-31`）：

- **路徑映射與 `data/import/` 覆蓋（`RathenaPaths.Resolve`，`RathenaYaml.cs:20-30`）**：
  - `db/import/*` → `ro_server/data/import/db/*`
  - `conf/import/*` → `ro_server/data/import/conf/*`
  - `npc/import/*` → `ro_server/data/import/npc/*`
  - 其餘路徑 → `ro_server/rathena/<path>`
  - 目前 `ro_server/data/import/` 內含 `db/item_db.yml`、`db/battleground_db.yml` 與 `npc/ro_client_test.conf`。
- **YAML 匯入與合併規則（`RathenaYaml.Bodies`，`RathenaYaml.cs:36-68`）**：
  - 依 `Header` / `Body` / `Footer.Imports` 遞迴載入，遇到標註 `Mode` 的 import 僅載入符合 `Renewal` 者，缺檔則跳過；後載入的同鍵項目覆蓋先載入者（同 rAthena `YamlDatabase::parse`）。
  - **重複鍵容錯**：rAthena 的 `rapidyaml` 允許 YAML 區塊內出現重複鍵並取第一個（如上游 `db/re/mob_db.yml` Id 20641 的 `RaceGroups`），`YamlDotNet` 預設拒絕，因此 `RathenaYaml.DropDuplicateKeys`（`RathenaYaml.cs:44-50, 71-104`）會自動濾除重複鍵後重讀。
  - **字串位元組保真（`RawBytes`，`RathenaYaml.cs:109-120`）**：檔案以嚴格 UTF-8 讀取，非 ASCII 純量會再轉為一字元一 byte 的 Latin-1 表示，與 rAthena `rapidyaml` 直接輸出原始位元組的行為一致。
- **其他 rAthena 檔案**：`GameData.Load` 亦直接讀取 `conf/battle/*.conf`（`BattleConfig`）、`conf/groups.yml`（`PlayerGroupDb`）、`conf/msg_conf/map_msg.conf`（`MsgTable`）、`db/map_cache.dat`（`MapCache`）、`db/re/mob_skill_db.txt`、`npc/scripts_main.conf` 與 `npc/barters.yml` 等（`Core/World/GameWorld.cs:299-364`）。

### 6.2 PostgreSQL Schema 與遷移（`ro_server/db/migrations/`）

所有遷移 SQL 檔皆嵌於 `RoServer.Host` 組件，由 DbUp 依序以單檔單交易套用（`Host/Persistence/Db.cs:42-53`）。ID 起始值與 rAthena 一致：帳號自 `2000000`、角色自 `150000` 起。截至 `9ad16e0` 共 **20 個遷移檔**：

| 遷移檔 | 建立 / 變更資料表 | 摘要 |
| --- | --- | --- |
| `0001_accounts_and_characters.sql` | `account`, `char`（註：SQL 內為 `"char"`）, `item`, `item_card`, `item_option`, `skill`, `hotkey`, `char_var`, `account_var`, `server_var` | 核心帳號、角色、全容器物品（背包 0 / 手推車 1 / 倉庫 2 / 公會倉庫 3 / 郵件附件）、卡片、隨機選項、技能、快捷列與三種腳本變數表 |
| `0002_script_variables.sql` | `ALTER char_var`, `account_var`, `server_var` | 陣列 `index` 改為 `bigint` 以對齊 rAthena `unsigned int`（最高 `2^32 - 2`），並對應原始位元組字串語意 |
| `0003_guilds.sql` | `guild`, `guild_member`, `guild_position`, `guild_alliance`, `guild_expulsion`, `guild_skill` | 公會主表、成員、職位、同盟/敵對、驅逐名單與公會技能 |
| `0004_homunculus_mercenary.sql` | `homunculus`, `skill_homunculus`, `mercenary`, `mercenary_owner` | 生命體、生命體技能、傭兵與傭兵擁有者統計 |
| `0005_quests.sql` | `quest` | 任務紀錄（`state`、`time`、`count1..count3`） |
| `0006_pets.sql` | `pet` | 寵物資料（隨寵物蛋存活，刪角時 owner 欄位設為 `NULL`） |
| `0007_parties_and_friends.sql` | `party`, `friends` | 隊伍設定（名稱唯一）與好友名單 |
| `0008_achievements_and_clans.sql` | `achievement`, `clan`, `clan_alliance` | 成就進度（`count1..count10`、完成與領獎時間）與氏族及同盟預設資料 |
| `0009_mail_and_cart.sql` | `mail`, `char_cart`, `ALTER item` | RODEX 信箱、角色手推車外觀種類，並為 `item.mail_id` 加上指向 `mail` 的 `ON DELETE CASCADE` 外鍵 |
| `0010_pet_version.sql` | `ALTER pet` | 新增 `version bigint` 防止較舊的角色自動存檔快照把已收蛋的寵物覆寫回孵化狀態（`ro_server` 專屬） |
| `0011_memo_and_skill_cooldown.sql` | `memo`, `skillcooldown` | 傳送之陣記憶點與角色技能冷卻剩餘時間 |
| `0012_guild_storage_and_castles.sql` | `guild_storage_log`, `guild_castle` | 公會倉庫操作紀錄與攻城戰城堡資料 |
| `0013_sc_data.sql` | `sc_data` | 跨登出保留的狀態異常（`type`, `tick`, `val1..val4`，`-1` 表示無限計時如 `SC_PUSH_CART`、`SC_DAILYSENDMAILCNT`） |
| `0014_vendings.sql` | `vendings`, `vending_items` | 支援 `@autotrade` 離線掛店的露天商店與商品清單 |
| `0015_buyingstores.sql` | `buyingstores`, `buyingstore_items` | 支援 `@autotrade` 離線掛店的收購商店與清單 |
| `0016_bonus_script.sql` | `bonus_script` | 跨登出保留的 `bonus_script`（剩餘毫秒、flag、type、icon） |
| `0017_market.sql` | `market` | `NPCTYPE_MARKETSHOP` 動態商店庫存 |
| `0018_elemental.sql` | `elemental` | 妖術師精靈（`SO_SUMMON_*`）跨登出狀態與剩餘存活時間 |
| `0019_skillcooldown_mercenary.sql` | `skillcooldown_mercenary` | 傭兵技能冷卻跨登出保存 |
| `0020_barter.sql` | `barter` | `NPCTYPE_BARTER` 以物易物商店的限量庫存 |

#### 核心資料表 UML ER 圖

以下 `erDiagram` 對應 `ro_server/db/migrations/` 的實際表名與主鍵／外鍵約束（註：`char` 在 SQL 內為引號識別字 `"char"`；`item` 透過 `container` 欄位統一承載背包 `0`、手推車 `1`、倉庫 `2`、公會倉庫 `3` 與郵件附件 `4`；腳本變數依作用域分為 `char_var`、`account_var`、`server_var`）：

```mermaid
erDiagram
    account {
        int account_id PK
        varchar userid UK
        bytea password_hash
        int group_id
        char sex
        int state
    }

    char {
        int char_id PK
        int account_id FK
        smallint char_num
        varchar name UK
        smallint class
        smallint base_level
        smallint job_level
        int zeny
        int party_id
        int guild_id FK
        int pet_id FK
        int homun_id FK
        int elemental_id FK
        varchar last_map
    }

    item {
        bigint id PK
        smallint container
        int char_id FK
        int account_id FK
        int guild_id
        bigint mail_id FK
        int nameid
        int amount
        int equip
        smallint refine
    }

    item_card {
        bigint item_id PK,FK
        smallint slot PK
        int card_id
    }

    item_option {
        bigint item_id PK,FK
        smallint slot PK
        smallint option_id
        smallint value
        smallint param
    }

    skill {
        int char_id PK,FK
        smallint id PK
        smallint lv
        smallint flag
    }

    hotkey {
        int char_id PK,FK
        smallint hotkey PK
        smallint type
        int itemskill_id
        smallint skill_lvl
    }

    quest {
        int char_id PK,FK
        int quest_id PK
        smallint state
        bigint time
        int count1
        int count2
        int count3
    }

    sc_data {
        int char_id PK,FK
        smallint type PK
        int account_id
        bigint tick
        int val1
    }

    guild {
        int guild_id PK
        varchar name UK
        int char_id FK
        varchar master
        smallint guild_lv
        bigint exp
    }

    guild_member {
        int guild_id PK,FK
        int char_id PK,FK
        bigint exp
        smallint position
    }

    guild_position {
        int guild_id PK,FK
        smallint position PK
        varchar name
        int mode
    }

    guild_skill {
        int guild_id PK,FK
        smallint id PK
        smallint lv
    }

    party {
        int party_id PK
        varchar name UK
        smallint exp
        smallint item
        int leader_id
        int leader_char
    }

    friends {
        int char_id PK,FK
        int friend_id PK,FK
    }

    mail {
        bigint id PK
        int send_id
        int dest_id FK
        varchar title
        smallint status
        int zeny
    }

    pet {
        int pet_id PK
        int account_id FK
        int char_id FK
        int class
        varchar name
        smallint intimate
        smallint hungry
    }

    homunculus {
        int homun_id PK
        int char_id FK
        int class
        varchar name
        smallint level
        int intimacy
    }

    mercenary {
        int mer_id PK
        int char_id FK
        int class
        int kill_counter
        bigint life_time
    }

    elemental {
        int ele_id PK
        int char_id FK
        int class
        int mode
        bigint life_time
    }

    char_var {
        int char_id PK,FK
        varchar key PK
        bigint index PK
        bigint num_value
        varchar str_value
    }

    account_var {
        int account_id PK,FK
        boolean global PK
        varchar key PK
        bigint index PK
        bigint num_value
        varchar str_value
    }

    server_var {
        varchar key PK
        bigint index PK
        bigint num_value
        varchar str_value
    }

    account ||--o{ char : "owns (account_id)"
    account ||--o{ item : "storage (account_id)"
    account ||--o{ account_var : "vars (account_id)"
    account ||--o{ pet : "egg owner (account_id)"

    char ||--o{ item : "inv/cart (char_id)"
    char ||--o{ skill : "learns (char_id)"
    char ||--o{ hotkey : "binds (char_id)"
    char ||--o{ quest : "tracks (char_id)"
    char ||--o{ sc_data : "persists (char_id)"
    char ||--o{ char_var : "vars (char_id)"
    char ||--o{ mail : "receives (dest_id)"
    char ||--o{ friends : "lists (char_id)"
    char ||--o{ pet : "summons (char_id)"
    char ||--o{ homunculus : "owns (char_id)"
    char ||--o{ mercenary : "contracts (char_id)"
    char ||--o{ elemental : "summons (char_id)"

    item ||--o{ item_card : "sockets (item_id)"
    item ||--o{ item_option : "options (item_id)"
    mail ||--o{ item : "attachments (mail_id)"

    guild ||--o{ guild_member : "has (guild_id)"
    guild ||--o{ guild_position : "defines (guild_id)"
    guild ||--o{ guild_skill : "learns (guild_id)"
    guild ||--o{ char : "char.guild_id"
    char ||--o| guild_member : "joins (char_id)"
    party |o--o{ char : "char.party_id (logical)"
```

### 6.3 持久化與存檔策略（`Host/Persistence/`）

- **角色存檔排隊與合併（`PlayerStore.SaveAsync`，`Persistence/PlayerStore.cs:127-177`）**：
  - 角色於每 `AutosaveSeconds`（預設 60 秒）、過圖（`MapServer.cs:113`）、登出（失敗重試 5 次，`MapServer.cs:810-827`）與關機時存檔。
  - 快照（`SaveSnapshot`）一律在玩家所屬的 `MapActor` 佇列上截取，寫入資料庫則在背景非同步進行，寫完後再 `Post` 回地圖佇列套用新建立的 `item.id`（`snap.Apply()`）。
  - 同一角色由 `SaveQueue` 保證**同時只有一筆寫入在途**；期間若又有更新的快照抵達，會直接合併保留序號最新者，確保不會重疊寫入或倒退回舊狀態。
  - 載入時使用 Dapper `QueryMultipleAsync` 將背包、倉庫、任務、技能、快捷列合併為單次往返，減少高並發重連時的連線池壓力（`PlayerStore.cs:39-74`）。
- **經濟動作即時單筆交易（`EconomyStore`、`MarketStore`、`GuildStorageStore`）**：
  - 交易、個人/公會倉庫存取、NPC 買賣、手推車、露天商店、收購商店、郵件等經濟變動不等待自動存檔，而是於當下將雙邊或容器兩端的變更包在**同一筆 PostgreSQL 交易**內提交（`PlayerStore.cs:3-5`、`GameServer.cs:33-36`）。
  - `PlayerStore.Faults` 提供 MCP `fault_inject db_fail` 測試鉤子，可模擬經濟交易在提交前失敗以驗證回滾一致性。
- **腳本變數與狀態存檔**：
  - 角色與帳號腳本變數隨角色存檔寫入 `char_var`/`account_var`，伺服器 `$` 變數於自動存檔週期與關機時寫入 `server_var`（`GameServer.cs:154-167, 223`）。
  - 狀態異常（`ScDataStore` → `sc_data`）與 `bonus_script`（`BonusScriptStore` → `bonus_script`）已實作跨登出保存，於 `PlayerStore.LoadAsync` 載入、`CZ_NOTIFY_ACTORINIT` 套用（`PlayerStore.cs:72-73`、`MapServer.cs:91, 94`）。

---

## 7. 設定檔與命令列參數

本節已逐一核對現行 `ro_server/src/RoServer.Host/ServerConfig.cs`、`Program.cs`、`conf/ro_server.json` 與歷史文件 `docs/4-status/41-progress/411-ro-server-status.md`（當時基準為 `0e33e63`）。

### 7.1 設定檔（`conf/ro_server.json` 與 `ServerConfig.cs`）

`ro_server/conf/ro_server.json` 目前僅覆寫 `LoginPort`（7900）、`CharPort`（7121）、`MapPort`（7122）與 `Database`，其餘皆取自 `ServerConfig.cs:9-49` 的預設值（與 `411-ro-server-status.md` §3 完全一致）：

| 鍵 | 預設值 | 用途 |
| --- | --- | --- |
| `BindIp` / `PublicIp` | `127.0.0.1` / `127.0.0.1` | 監聽位址 / 通知 client 連線 Char 與 Map 的位址 |
| `LoginPort` / `CharPort` / `MapPort` | `7900` / `7121` / `7122` | 三服務監聽 port |
| `ServerName` | `ro_server` | 伺服器列表顯示名稱 |
| `Database` | `Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database=ro` | PostgreSQL 連線字串 |
| `RathenaPath` | `rathena` | rAthena 資料路徑（相對於 `ro_server/`） |
| `PacketLengths` | `../protocol/packet_lengths_20260219.txt` | 封包長度表路徑 |
| `StartMap` / `StartX` / `StartY` | `prontera` / `156` / `191` | `--add-char` 與無法復原座標時的預設起點 |
| `PasswordIterations` | `600000` | PBKDF2 迭代次數 |
| `AutosaveSeconds` | `60` | 角色與 `$` 伺服器變數自動存檔間隔（秒） |
| `MaxCharacters` | `15` | 每個帳號的角色格數（1–255），rAthena 的 `MAX_CHARS` |
| `MaxStorage` / `MaxGuildStorage` | `600` / `600` | 個人倉庫（1–3000）與公會倉庫技能 5 級的格數（100–3000），rAthena 的 `MAX_STORAGE`、`MAX_GUILD_STORAGE`；清單超過 900 筆時分成多個封包（`Storage.SendItems`） |
| `MaxFriends` | `40` | 好友人數（1–200），rAthena 的 `MAX_FRIENDS` |
| `MaxRateCommand` | `1000` | `@exprate`、`@droprate` 的最大倍數（1–100000） |
| `LoadNpcs` | `true` | 啟動時載入並放置 NPC 腳本 |
| `ScriptMode` | `dev` | `dev`（未轉接指令的 NPC 停用放置）或 `strict`（有未轉接即拒絕啟動） |
| `ContentEnabled` | `true` | 啟動時載入 `RoServer.Content` 新內容 NPC |
| `ContentHotReload` | `false` | 開發用熱重載（同 `--content-reload`） |
| `ContentPath` | `../build/ro_server/bin/RoServer.Content/Debug/net10.0` | 熱重載監看之 DLL 目錄 |
| `McpEnabled` / `McpPort` / `McpInfoFile` | `false` / `0` / `../build/ro_server_mcp.json` | 啟用 server MCP（同 `--mcp`）、port（0 自動挑空 port）與輸出資訊檔 |
| `McpDbTools` | `false` | 開放資料庫快照/還原/比對、變數快照、錯誤注入與任務進度等測試用 MCP 工具 |
| `CompanionServerAi` | `false` | 生命體/傭兵伺服器端後備 AI（預設關，與 rAthena 同由 client AI 控制） |
| `MinimapBossMarks` | `true` | 同地圖所有 MVP 與 Boss 送到小地圖（`ZC_ROSERVER_BOSS_MARKS` 0x7f00，`Core/World/MapInstance.BossMarks.cs`）；`false` 與 rAthena 相同 |

遊戲數值不放在這裡，沿用 rAthena 的設定檔，自己的值寫在 `data/import/conf/`：`char_conf.txt` 與 `inter_conf.txt` 由 `Core/Data/CharConf.cs` 讀（創角、刪角、信件天數、組隊均分），`battle_conf.txt` 由 `Core/Data/BattleConfig.cs` 讀。各項說明見 [102 §7.1](../../1-guide/102-ro-server-quickstart.md)。

### 7.2 命令列參數（`Program.cs:1-117`）

與 `411-ro-server-status.md` §2 完全一致：

- （無參數）：自動遷移後啟動三服務。
- `--config FILE`：指定設定檔路徑。
- `--mcp`：啟用 server MCP。
- `--content-reload`：啟用 `RoServer.Content` DLL 熱重載。
- `--migrate`：僅執行資料庫遷移後結束。
- `--add-account USER PASS M|F [GROUP]`：建立單一帳號（`GROUP` 預設 0；`>= 10` 可於聊天使用 `@` GM 指令）。
- `--add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]`：批次建立 `PREFIX1..PREFIXCOUNT` 帳號供 `RoServer.Bot` 使用。
- `--add-char USER NAME [MAP X Y]`：於指定帳號建立初心者角色。
- `--script-check [--script-mode dev|strict] [--json FILE]`：離線執行 V1 腳本靜態涵蓋檢查。
- `--script-disasm OUTDIR [--rathena-log FILE] [--digest FILE]`：離線執行 V2 反組譯輸出與 rAthena `DEBUG_DISASM` 比對。

### 7.3 與 `docs/4-status/41-progress/411-ro-server-status.md`（`0e33e63`）之現行差異摘要

自 `0e33e63` 至 `9ad16e0`，架構與能力已有大幅推進，閱讀舊文件時應以現行程式碼為準：

| 項目 | `411-ro-server-status.md` 舊記載 | `9ad16e0` 現行程式碼實況 | 出處 |
| --- | --- | --- | --- |
| 資料庫遷移 | `0001`～`0012`，無 `sc_data` 與 `@autotrade` | 已擴充至 `0020`，含 `sc_data`（`0013`）、`vendings`/`buyingstores`（`0014`-`0015`）、`bonus_script`（`0016`）、`market`（`0017`）、`elemental`（`0018`）、`skillcooldown_mercenary`（`0019`）、`barter`（`0020`） | `ro_server/db/migrations/` |
| Server MCP 工具數 | 21 個工具 | 增至 **33 個工具**（補齊 `get_actor`、`packet_stream`、`log_tail`、`trace_mark`、`trace_export`、`inject_packet`、`player_skills`、`gc_heap`、`vars_snapshot`、`vars_restore`、`quest_progress`、`clock` 等） | `ro_server/src/RoServer.Host/Mcp/McpToolSet.cs` |
| NPC 腳本轉接涵蓋率 | 19,663 個腳本中停用 4,198 個，161 個指令未轉接 | `baseline.json` 記錄 361 個已用指令 **0 個未轉接**、`npcsDisabled: 0`（僅 1 例 pre-re 函式 `kaf_izlu2dun` 列入 `disabledAllow`） | `ro_server/tools/gate/baseline.json:3-27` |
| 技能實作範圍 | 僅初心者與一轉（7 檔） | `Core/Skills/` 共 **117 檔**，涵蓋各轉職、擴充職業、夥伴與魔物技能 | `ro_server/src/RoServer.Core/Skills/` |
| 跨服比對與 V3 一致性測試 | 尚未建立 `RoServer.Diff` 與 `script_conformance` | 已建立 `tools/RoServer.Diff`、`tests/script_conformance/`（16 份腳本）與 `docker/compose.conformance.yml`，並接入 `gate.ps1` 的 G5 與 G-S3 | `ro_server/tools/gate/gate.ps1:19-35` |
| 測試規模 | 761 個測試方法 | 成長至 **2,146 個測試方法**（`[Fact]` + `[Theory]`，見 §8.1） | `ro_server/tests/*` |

---

## 8. 測試與閘門架構

### 8.1 測試專案（`ro_server/tests/`）

以下測試方法數為 2026-12-16 於 `9ad16e0` 掃描 `[Fact]` / `[Theory]` 標記之**實測**結果：

| 測試專案 | `[Fact]` | `[Theory]` | 方法合計 | 測試範圍 |
| --- | ---: | ---: | ---: | --- |
| `RoServer.Architecture.Tests` | 5 | 2 | 7 | F1/A4 專案引用規則、`GameApi` 零洩漏、`Content` 隔離與模組可建構性 |
| `RoServer.Protocol.Tests` | 7 | 2 | 9 | `protocol/vectors` 逐 byte 來回編解碼、`tests/golden/*.jsonl` 回放、長度表解析 |
| `RoServer.Proxy.Tests` | 9 | 2 | 11 | 代理分幀、位址改寫、JSONL trace 格式與 golden trace 驗證 |
| `RoServer.Core.Tests` | 1,489 | 70 | 1,559 | 地圖 actor、尋路、YAML 載入、能力值、戰鬥公式、各職業技能、狀態、經濟、社交、副本、夥伴、附魔等 |
| `RoServer.GameApi.Tests` | 164 | 10 | 174 | Game API 合約、權限、事件、對話 session、`api-surface.txt` 公開介面快照 |
| `RoServer.Scripting.Tests` | 236 | 2 | 238 | 腳本解析、V2 反組譯摘要（`RathenaDisassemblyTests`）、VM 執行、指令轉接、Content 熱重載、`--script-check` |
| `RoServer.Integration.Tests` | 147 | 1 | 148 | 啟動真實 `GameServer`（隨機 port）與 Testcontainers `postgres:17-alpine`，以 `TestClient` 測完整 socket + DB 流程（含競態、存檔、MCP、Bot） |
| **合計** | **2,057** | **89** | **2,146** | |

### 8.2 Golden Trace 與 Script Conformance 測資

- **`ro_server/tests/golden/`**：
  - `rathena-login-tester.jsonl`、`rathena-proxy-skilltest3.jsonl`：從本機 rAthena 測試服透過 `RoServer.Proxy` 錄製的真實封包序列，供 `RoServer.Protocol.Tests` 與 `RoServer.Proxy.Tests` 驗證解碼與長度表相容性。
- **`ro_server/tests/script_conformance/`**：
  - 含 `scripts_conformance.conf` 與 16 支小型專項 NPC 腳本（`arrays.txt`、`charinfo.txt`、`close23.txt`、`delitem.txt`、`flow.txt`、`funcs.txt`、`getitem.txt`、`input.txt`、`mes.txt`、`rand.txt`、`select.txt`、`show.txt`、`sleep.txt`、`variables.txt`、`warp.txt`、`zeny.txt`），搭配 `ro_server/docker/compose.conformance.yml` 與 `tools/RoServer.Diff/conformance.py`，對 rAthena 與 `ro_server` 執行相同指令並比對輸出（G-S3 / V3）。

### 8.3 本地閘門（`ro_server/tools/gate/gate.ps1`）

`gate.ps1` 整合所有品質與回歸閘門，基準值與審核例外集中存於 `ro_server/tools/gate/baseline.json`（`gate.ps1:11-39`）：

| 閘門 | 執行內容 | 備註 |
| --- | --- | --- |
| `G0` | `tools/datagen/gen_packets.py --check` | 確認 C++/C# 封包產生檔與 `protocol/vectors` 同步 |
| `G1` | C++ 建置、`ctest`、`ro_client --list-handlers/--list-modules --check` | `-Quick` 時略過 |
| `G2` | 全方案 `dotnet build`（`TreatWarningsAsErrors`）與非整合測試執行 | 拆出 `G2-VEC`（向量）、`G2-ARCH`（架構）、`G2-API`（API 快照）檢視 |
| `G3` | `RoServer.Integration.Tests`（需 Docker / Testcontainers） | `-Quick` 時略過 |
| `G4` | `tools/gate/g4_mcp.py`：起 `ro_server`（MCP 開，port 7970-7972，DB `ro_diff`）跑 `ro_connect_test` 與 MCP 情境 | `-Quick` 時略過 |
| `G5` | `tools/RoServer.Diff/diff_run.py`（L1 跨服差異比對，依 `protocol/diff_rules.yaml`） | 本機 docker rAthena 未開時 SKIP |
| `G6` | `tools/gate/g6_load.py`：起 `ro_server`（port 7980-7982，DB `ro_load`）跑 50 支 `RoServer.Bot` 負載與混沌測試 | `baseline.json` 另記有 50/500 bot 基準（500 bot load p95 `16.595 ms`） |
| `G7` | `tools/gate/crash_test.py`：於 `ro_diff economy` 雙角色交易/倉儲/移動時強制終止伺服器 3 次，驗證無掉裝與複製 | 驗證經濟交易原子性 |
| `G-S1` | V1 `--script-check`：`dev` 必過，`strict` 數據不可劣於 `baseline.json` | 棘輪檢查（ratchet） |
| `G-S2` | V2 `RathenaDisassemblyTests` 反組譯雜湊比對 | 驗證位元組碼語意一致 |
| `G-S3` | V3 `tools/RoServer.Diff/conformance.py` 逐指令跨服一致性 | 需 conformance rAthena 容器 |
| `G-S4` | V4 `tools/gate/gs4_coverage.py`（指令涵蓋率、技能單位覆蓋率、非 `-Quick` 跑 coverlet 腳本執行器分支覆蓋率） | 另可手動跑 `npc_coverage.py` 做實鎮 NPC 覆蓋 |
| `F10` | `tools/gate/f10_check.py`：禁止 `ro_server/` 內出現 rAthena 複本 | 維護單一上游來源 |
| `SEC` | `tools/gate/secret_scan.py`：掃描 `ro_server/` 與 `protocol/` 機密外洩 | 開發用本機帳密列於 `baseline.json` `secretAllow` |

---

## 相關文件

- [223-api-design.md](223-api-design.md)
- [224-script-design.md](224-script-design.md)
- [225-how-to-extend.md](225-how-to-extend.md)
- [426-rathena-diff.md](../../4-status/42-coverage/426-rathena-diff.md)
- [233-content-pipeline.md](../23-story/233-content-pipeline.md)
