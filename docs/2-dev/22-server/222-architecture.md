# 222 ro_server 系統架構

`ro_server` 是用 C#（`net10.0`，SDK `10.0.405` 以上）寫的 RO 伺服器，目標協定是 `PACKETVER 20260219` Main，規則照 Renewal。**Login、Char、Map 三個服務在同一個行程**。遊戲資料和 NPC 腳本直接讀 `upstream/rathena`（經 `ro_server/rathena` 連結），玩家與世界資料存在 PostgreSQL。

這份講系統由哪些部分組成、怎麼一起動。為什麼這樣選、從零怎麼做見 [258 ro_server 設計](../25-programs/258-ro-server-design.md)；想改程式先看 [221 開發指南](221-server-development.md)。

---

## 1. 系統總覽與元件關係圖

```mermaid
flowchart LR
    subgraph ClientSide["用戶端與本機資源"]
        RO["ro_client / 真實 RO 用戶端"]
        GRF["GRF 封存與 appearance_db"]
        Proxy["ro_proxy (錄製代理 / 位址改寫 / JSONL trace)"]
        Bot["ro_bot (負載與混亂測試機器人)"]
        Diff["ro_diff (跨服比對 / 經濟當機 / NPC 走訪)"]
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
            Content["RoServer.Content 與 plugins (C# 新內容，可熱重載)"]
        end

        McpHost["McpServerHost (HTTP 127.0.0.1，39 個工具)"]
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

---

## 2. 方案與專案分層（`RoServer.slnx`）

方案定義在 `ro_server/RoServer.slnx`，共 24 個 C# 專案：12 個 `src/`、8 個 `tests/`、4 個 `tools/`。共用設定在 `ro_server/Directory.Build.props`（`net10.0`、`Nullable`、警告當錯誤、`InvariantGlobalization`），套件版本集中在 `ro_server/Directory.Packages.props`，產物輸出到 `build/ro_server/bin/<專案>/<組態>/net10.0/`。

### 2.1 專案清單、責任與規模

`.cs` 檔數與行數只算 Git 追蹤的檔案，行數含空行。`RoServer.Protocol` 的行數大多是產生的 `Generated/Packets.g.cs`。

| 專案 | 檔數 | 行數 | 責任 |
| --- | ---: | ---: | --- |
| **`src/`** | | | |
| `RoServer.Protocol` | 5 | 24,196 | 封包編解碼（`Packets.g.cs` 的 718 個類別）、`PacketIo`、`PacketLengths`、`PacketJson`、`PacketTrace` |
| `RoServer.GameApi` | 32 | 3,195 | 腳本、C# 內容、GM 和 MCP 用的操作介面。只有資料型別、介面、事件和權限 |
| `RoServer.Core` | 445 | 110,899 | 遊戲規則：`World`、`Units`、`Battle`、`Skills`（120 檔）、`Status`、`Items`、`Economy`、`Social`、`Quests`、`Instances`、`Achievements`、`Data`（讀 YAML 和 conf）、`Api`（`GameApiFacade` 與各組 `*ApiService`） |
| `RoServer.Scripting` | 351 | 24,218 | rAthena 腳本的解析、編譯、執行，指令轉接（`Commands/`）、`ScriptCheck`，以及 C# 內容和外掛的載入（`ContentHost/`） |
| `RoServer.Content` | 4 | 825 | 用 C# 寫的 NPC 和劇情，只透過 `GameApi` 操作遊戲 |
| `RoServer.Npcs` | 2 | 369 | 把腳本結果放進遊戲世界：載入 NPC 檔、放置 NPC、`npc-events` 佇列、副本初始化 |
| `RoServer.Bootstrap` | 17 | 1,268 | 組裝：`ServerConfig`、`GameServer`、`ModuleLoader`、`HostLifetime`，以及各模組要實作的介面（`Abstractions/`）。不開連接埠、不碰資料庫 |
| `RoServer.Modules.Network` | 29 | 3,452 | 三個連接埠、切封包、`AuthRegistry`、`LoginServer`、`CharServer`、`MapServer` 與封包路由 |
| `RoServer.Modules.Persistence` | 27 | 3,011 | PostgreSQL 存取（Npgsql、Dapper、DbUp），內嵌 `db/migrations/*.sql` |
| `RoServer.Modules.Gm` | 27 | 3,443 | 內建 GM 指令，以及聊天裡 `@`、`#` 的處理 |
| `RoServer.Modules.Mcp` | 6 | 1,092 | server MCP（HTTP）。唯一用到 ASP.NET Core 的專案 |
| `RoServer.Host` | 1 | 134 | 執行檔入口（`ro_server`）：命令列與組裝 |
| **`tests/`** | | | |
| `RoServer.Architecture.Tests` | 8 | 680 | 專案引用規則、`GameApi` 和 `Content` 的邊界、跨地圖等待、直接讀系統時間 |
| `RoServer.Protocol.Tests` | 4 | 279 | 封包向量來回、golden trace、長度表 |
| `RoServer.Proxy.Tests` | 2 | 305 | 切封包、位址改寫、JSONL 格式 |
| `RoServer.Core.Tests` | 224 | 44,735 | 遊戲規則 |
| `RoServer.GameApi.Tests` | 57 | 7,785 | 操作介面、權限、事件、對話、公開介面快照 |
| `RoServer.Scripting.Tests` | 52 | 9,331 | 腳本解析、反組譯、指令、熱重載 |
| `RoServer.Integration.Tests` | 98 | 13,519 | 真的 socket 加 Testcontainers PostgreSQL |
| `RoServer.SamplePlugin` | 1 | 70 | 測試外掛載入用的範例外掛 |
| **`tools/`** | | | |
| `RoServer.Tooling` | 3 | 345 | 三支工具共用：命令列、切封包、MCP 用戶端 |
| `RoServer.Bot` | 5 | 933 | `ro_bot`，負載與混亂測試 |
| `RoServer.Diff` | 12 | 2,920 | `ro_diff`，劇本、經濟、NPC 走訪、任務走查 |
| `RoServer.Proxy` | 4 | 360 | `ro_proxy`，錄製代理 |
| **合計 24 個專案** | **1,416** | **257,364** | |

三支工具的設計見 [259](../25-programs/259-server-test-tools-design.md)。

### 2.2 相依方向與禁止規則

`RoServer.Architecture.Tests` 的 `ReferenceRules` 同時檢查 `.csproj` 的 `<ProjectReference>` 和建置後組件的實際引用。採白名單，沒列出的一律不准：

```mermaid
flowchart BT
    Protocol["Protocol"]
    GameApi["GameApi"]
    Core["Core<br/>(YamlDotNet)"]
    Scripting["Scripting"]
    Content["Content"]
    Npcs["Npcs"]
    Bootstrap["Bootstrap"]
    Network["Modules.Network"]
    Persistence["Modules.Persistence<br/>(Npgsql, Dapper, DbUp)"]
    Gm["Modules.Gm"]
    Mcp["Modules.Mcp<br/>(ASP.NET Core)"]
    Host["Host<br/>(ro_server.exe)"]
    Tooling["Tooling"]
    Tools["Bot、Diff、Proxy"]

    Core --> GameApi & Protocol
    Scripting --> GameApi
    Content --> GameApi
    Npcs --> Core & GameApi & Scripting
    Bootstrap --> Core & GameApi & Protocol & Scripting & Content & Npcs
    Network --> Bootstrap & Core & GameApi & Protocol
    Persistence --> Bootstrap & Core & GameApi & Scripting
    Gm --> Bootstrap & Core & GameApi & Protocol
    Mcp --> Bootstrap & Core & GameApi & Protocol & Scripting & Npcs
    Host --> Bootstrap & Network & Persistence & Gm
    Host -. "EnableMcp 不是 false 時" .-> Mcp
    Tooling --> Protocol
    Tools --> Protocol & Tooling
```

`Host` 也直接引用 `Core`、`GameApi`、`Protocol`、`Scripting`，圖上省略。

| 規則 | 為什麼 |
| --- | --- |
| `Protocol` 和 `GameApi` 不引用任何自己的專案 | 兩個都是最底層的合約，工具和內容可以單獨使用 |
| `GameApi` 的公開型別不得出現 `Core` 的型別 | 內部怎麼改，腳本和外掛都不用跟著改。`TypeLeaks` 會連泛型參數、事件、欄位一起查 |
| `Scripting`、`Content` 只能引用 `GameApi` | 腳本要做的事一定經過同一組有權限檢查的操作 |
| `Content` 不得引用第三方套件，內容類別要公開且有無參數建構子 | 熱重載時要能單獨載入、卸載 |
| `Core` 不引用腳本、內容、網路、資料庫 | 規則可以不開 socket、不接資料庫就測。需要的能力由 `Bootstrap` 用介面接進來，例如 `ItemScriptBridge`、`CharVariablesBridge` |
| `Bootstrap` 不引用 `Modules.*`、資料庫驅動或 ASP.NET Core | 模組可以換掉或拿掉 |
| `Modules.*` 之間互不引用 | 同上 |
| `Host` 引用 `Modules.Mcp` 要帶 `EnableMcp` 條件 | `-p:EnableMcp=false` 可以建出不需要 ASP.NET Core 的版本 |
| 地圖佇列裡不得等另一張地圖（`CrossActorWaitRules`） | 避免死鎖，見 §5.2 |
| 不得直接讀系統時間（`WallClockRules`） | 測試和 MCP 要能調時鐘 |

---

## 3. 啟動與關閉

入口是 `RoServer.Host/Program.cs`，組裝在 `RoServer.Bootstrap/GameServer.cs`。

```mermaid
flowchart TB
    A["讀設定檔"] --> B{"--script-check 或<br/>--script-disasm？"}
    B -->|是| B1["不連資料庫，做完結束"]
    B -->|否| C["連資料庫、套用遷移"]
    C --> D{"--migrate 或<br/>--add-*？"}
    D -->|是| D1["做完結束"]
    D -->|否| E["GameData.Load<br/>讀 rAthena 資料"]
    E --> F["ModuleLoader<br/>建立 MCP 等模組"]
    F --> G["GameServer.CreateAsync"]
    G --> H["模組 StartAsync"]
    H --> I["GameServer.RunAsync<br/>開連接埠"]
    I --> J["Ctrl+C 或某部分失敗"]
    J --> K["StopAsync<br/>存檔、停止"]
```

### 3.1 開連接埠之前

1. **找設定**：`ServerConfig.Load` 從目前資料夾、再從程式資料夾往上找 `RoServer.slnx`，決定 `ro_server/` 在哪裡，再讀 `conf/ro_server.json`。
2. **資料庫**：`Db.Migrate()` 在資料庫不存在時先建立，再由 DbUp 套用還沒跑過的遷移，每個 `.sql` 一筆交易。連線池上限預設 64，免得用光 PostgreSQL 預設的 100 條連線。
3. **執行緒**：把 `ThreadPool` 的最小執行緒數提高到 64。地圖佇列跑在執行緒池上，經濟動作又會等資料庫，執行緒太慢增加時會整批卡住。
4. **遊戲資料**：`GameData.Load` 讀物品、職業、技能、狀態、魔物、任務、寵物、公會、副本、戰場、`map_cache.dat` 等，順序固定，因為後面的表會查前面的表。
5. **`GameServer.CreateAsync`**，每一步都等完成才做下一步：
   1. 建 `GameWorld`、套用上限設定、接上資料庫（`IPersistence.Attach`）、建 `GameApiFacade` 和物品、成就腳本的執行器。
   2. 從資料庫讀氏族和名聲排行（`LoadWorldAsync`）。
   3. 建 GM 指令，再建三個服務（還沒開連接埠）。
   4. `NpcSetup.Load`：解析所有 NPC 檔、檢查指令、放置 NPC、傳點、商店。`strict` 模式有問題就在這裡停。
   5. 接上腳本變數，讀回伺服器變數（`$` 開頭），還原限量商店庫存。
   6. `Npcs.Start()` 觸發 `OnInit`、時鐘和玩家事件。
   7. 讀城堡資料，觸發 `OnAgitInit`。
   8. 等 `OnInit` 全部跑完，再載入 C# 內容和外掛。撞名會丟 `ContentLoadException`。
6. **模組**：`ModuleLoader` 找出設定裡打開的模組並啟動。MCP 在這時開 HTTP，把網址和 token 寫進 `McpInfoFile`。

中間任何一步失敗，已經開始的部分會先停掉，例外照樣往外丟，不會留下半開的伺服器。

### 3.2 執行中

`RunAsync` 先還原離線擺攤（`@autotrade`；攤位過 `feature.autotrade_open_delay` 才重開，資料列在那之前一直留著），再同時跑：三個連接埠、自動存檔、`ZC_PING_LIVE`、過期票證清理、伺服器變數存檔、公會計時器、信件計時器。三個連接埠會先全部綁好才開始接人，其中一個被占用時全部放掉。

這些工作由 `RequiredTasks` 一起管理。其中一個失敗，其他的都會停下來，並把原因丟出去。

### 3.3 關閉

收到 Ctrl+C 後依序：關閉連線並等登出存檔（最多 30 秒）→ 存還在線上的角色（最多 30 秒）→ 等正在離開的角色存完（最多 30 秒）→ 存伺服器變數（10 秒）→ 停 NPC → 卸載副本 → 卸載內容和外掛 → 寫完公會、隊伍與好友、限量商店庫存、GM 指令記錄（各 10 秒）→ 停所有地圖。每一種背景寫入有沒有等，見 962 R9-3（未公開）。

`Program.cs` 只接 Ctrl+C（`Console.CancelKeyPress`），沒有處理 SIGTERM，所以用 `docker stop` 這類方式結束行程時，不保證會走完上面的步驟（推論，沒有實測）。

---

## 4. 網路層（`RoServer.Modules.Network`）

### 4.1 協定與封包來源（`RoServer.Protocol`）

- **`Generated/Packets.g.cs`**：由 `tools/datagen/gen_packets.py` 從 `protocol/packets.yaml` 自動產生，與 C++ `ro_core` 共用同一份協定定義（`ro_server/src/RoServer.Protocol/Generated/Packets.g.cs`）。
- **`PacketIo.cs`**：提供 `PacketWriter` / `PacketReader`（little-endian 整數、保留結尾 NUL 的固定長文字、網路位元組序 IP、rAthena `WBUFPOS`/`WBUFPOS2` 3/6 byte 座標壓縮、`IPacket` 介面，見 `RoServer.Protocol/PacketIo.cs`）。
- **`PacketLengths.cs`**：讀取 `protocol/packet_lengths_20260219.txt`（由 `tools/datagen/gen_packet_lengths.py` 自 rAthena 產生），並以 `PacketTable.All`（來自 `packets.yaml`）覆寫合併，將每個 `ushort` 封包 ID 對應至固定長度或 `-1`（變動長度，offset 2 為 `u16` 總長，見 `RoServer.Protocol/PacketLengths.cs`）。

### 4.2 連線模型與封包收發（`PacketConnection.cs`）

- **`PacketListener`**：監聽一個位址和連接埠，每接受一條連線就建一個 `PacketConnection`（`NoDelay = true`）並在背景處理。開著 MCP 時會記錄收送的封包。
- **讀取**：單一迴圈讀進緩衝區，照 `PacketLengths` 切出完整封包，一次處理一個。遇到不認得的編號或不合理的長度，丟 `ProtocolException` 並斷線。
- **寫入**：`Send` 只把位元組放進佇列，由另一個工作依序寫到 socket，地圖佇列不會等網路。
- **保護**：還沒送出的資料超過 1 MiB 就斷線；一次寫入最多等 15 秒。對方不收資料時，不會拖住登出存檔。

### 4.3 三服務派發與連線生命週期

三服務位於同一行程，透過記憶體內的 **`AuthRegistry`**（`Modules.Network/AuthRegistry.cs`）交接 30 秒有效的單次憑證（`LoginTicket`、`MapTicket`，以 `ConcurrentDictionary` 儲存、驗證成功即移除）：

1. **LoginServer（`Modules.Network/Login/LoginServer.cs`）**：
   - 以 `switch (id)` 處理 `CA_LOGIN`（以及忽略 keepalive `0x0204`/`0x0200`）。
   - 查 `AccountStore` 並以 `PasswordHasher`（PBKDF2）驗證密碼與帳號狀態；通過後寫入登入紀錄、`auth.IssueLogin(...)` 簽發 `LoginTicket`，回傳 `AC_ACCEPT_LOGIN`（帶 `PublicIp` 與 `CharPort`）。
2. **CharServer（`Modules.Network/Char/CharServer.cs`）**：
   - 未驗證前只接受 `CH_ENTER`（與 `Ping`）。驗證 `auth.TakeLogin(...)` 通過後，先送 4 byte 原始 `AccountId`（`HcAccountId`，無 packet id，符合 rAthena `char_clif.cpp`），再依序送出角色槽位與列表封包（`HcAcceptEnter2`、`HcAcceptEnter`、`HcCharlistNotify`、`HcBlockCharacter`、`HcSecondPasswdLogin`）。
   - 處理建角（`CH_MAKE_CHAR`）、刪角預約/確認/取消、翻頁與選角（`CH_SELECT_CHAR`）。選角時呼叫 `auth.IssueMap(...)` 並回傳 `HC_NOTIFY_ZONESVR`（帶 `PublicIp`、`MapPort` 與 `LastMap + ".gat"`）。
3. **MapServer（`Modules.Network/MapServer.cs`）**：
   - 每條連線配有 `Session`，並以 `SemaphoreSlim Gate(1, 1)` 確保來自 socket 與 MCP `inject_packet`（`MapServer.Inject.cs`）的封包一次只處理一個。
   - **進場（`OnEnter`，`MapServer.cs`）**：首包必須是 `CZ_ENTER2`。驗過 `auth.TakeMap(...)` 後，若同帳號已在線上則踢除舊連線（`ScNotifyBan(2)`）並等待其離開；接著載入角色與所屬容器/狀態（`PlayerStore.LoadAsync`、`LoadCartAsync`）、註冊至 `GameWorld`、送出 `EnterSequence.Authok` 與背包/信箱/成就資料。
   - **地圖就緒（`CZ_NOTIFY_ACTORINIT`，`MapServer.cs`）**：設定 `s.LoadEndPending = true` 後將進圖工作 `Post` 至目標地圖的 `MapActor`（執行 `EnterSequence.LoadEnd`、`map.Add(p)`、還原 `ScData`/`BonusScripts`/夥伴/寵物/任務/公會/事件發布等）。在 `LoadEndPending` 期間抵達的後續封包會排入同一地圖佇列，保證在 `map.Add` 之後依序執行（`MapServer.cs`）。
   - **遊戲中派發**：由 `MapPacketRouter` 查表。每個封包登記一條路由，寫明能不能在進地圖前執行（`RouteGate`）、在地圖佇列還是連線上執行，以及執行前要檢查什麼（`JobGuard`：在地圖上、活著、能行動、能用技能）。路由分散在 `MapServer.Routes.cs` 和各系統的 `SocialPackets`、`MarketPackets`、`PetPackets`、`CompanionPackets`、`ItemUiPackets*`、`M5Packets`、`FamePackets`、`BattlegroundPackets`。同一個封包登記兩次會在啟動時丟例外，沒有登記的會記錄下來。
   - **離場（`LeaveAsync`，`MapServer.cs`）**：除非處於 `@autotrade` 狀態（`MapServer.Autotrade.cs`），否則取消進行中的 NPC 對話、通知副本、向地圖 actor `Ask` 移除玩家並於地圖佇列上截取 `SaveSnapshot`、登出存檔（失敗重試最多 5 次，指數退避）、最後才從 `GameWorld` 移除線上索引並釋放記憶體狀態；若是返回選角（`s.Restarting`）則透過 `auth.Reissue(ticket)` 重新簽發 `LoginTicket`。

### 4.4 玩家連線與封包流 UML 循序圖

下圖是玩家從帳號登入（`CA_LOGIN`）、角色選擇、進入地圖（`ZC_ACCEPT_ENTER` / `CZ_NOTIFY_ACTORINIT`）到斷線存檔的完整流程（所有封包 ID 皆對應 `RoServer.Protocol/Generated/Packets.g.cs` 實作）：

```mermaid
sequenceDiagram
    autonumber
    participant C as Client (ro_client)
    participant L as LoginServer (:7900)
    participant Ch as CharServer (:7121)
    participant M as MapServer (:7122)
    participant A as MapActor (目標地圖)
    participant DB as PostgreSQL

    Note over C,DB: 1. 登入驗證 (Modules.Network/Login/LoginServer.cs)
    C->>L: CA_LOGIN (0x0064) [Username, Password]
    L->>DB: AccountStore.FindAsync / RecordLoginAsync
    DB-->>L: AccountRow (PBKDF2 驗證通過)
    Note right of L: AuthRegistry.IssueLogin() 簽發 30s LoginTicket
    L-->>C: AC_ACCEPT_LOGIN (0x0ac4) [LoginId1, LoginId2, Aid, CharPort]

    Note over C,DB: 2. 角色列表與選角 (Modules.Network/Char/CharServer.cs)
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

    Note over C,DB: 3. 進圖認證與資料載入 (Modules.Network/MapServer.cs OnEnter)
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

`ro_server` 採用 **一圖一 Actor（One map = one `MapActor`）** 的並發模型（`Core/World/MapActor.cs`、`Core/World/GameWorld.cs`）：

- **延遲建立**：地圖（`MapInstance`）在首次被 `GameWorld.Map(name)` 存取時建立，並以 `Task.Run(() => m.Actor.RunAsync(_stop.Token))` 在 .NET `ThreadPool` 上啟動專屬非同步迴圈（測試時可設 `RunActors = false` 改由測試手動 `Pump()`）。
- **單一消費者佇列 + 最小堆計時器**：每個 `MapActor` 內含一個無界 `Channel<Action>`（`SingleReader = true`）與一個依到期時間排序的 `TimerHeap`。它的進出順序跟 rAthena `timer.cpp` 的堆一樣，同一刻到期的計時器先後才會一致。
- **非固定頻率 tick（事件與計時器驅動）**：`RunAsync`（`MapActor.cs`）每次呼叫 `Pump()` 清空所有待處理工作與所有到期計時器（每執行完一個到期計時器也會立即再 `RunJobs()`，與 rAthena 主迴圈一致），接著計算距離下一個計時器 `NextDue` 的時間，用 `Task.WhenAny(work, Task.Delay(wait))` 休眠，有新工作或計時器到期即刻喚醒。每次有做事的 `Pump` 都會記錄耗時於 `MapLoopStats`（供 MCP `map_loop` 查詢 p50/p95/p99）。
- **故障隔離**：`Pump(throwFaults: false)` 將每個 job 與 timer 包在獨立 `try/catch` 中，單一錯誤只記錄並累計 `FaultCount`，不中斷地圖迴圈；重複計時器若連續失敗達 `MaxTimerFailures = 10` 次會自動取消（`MapActor.cs`）。
- **執行緒安全檢查（`CheckAccess`）**：`MapActor` 以 `[ThreadStatic] private static MapActor? _current` 標記目前正在執行哪個 actor。所有讀取或修改 `MapInstance` 狀態的方法都呼叫 `Actor.CheckAccess()`，若從非該地圖的執行緒觸碰會直接丟出 `InvalidOperationException`（`MapActor.cs`）。

### 5.2 跨 Actor 通訊規則與 NPC 事件 Actor

- **禁止地圖之間同步等待（避免死鎖）**：地圖 A 的工作不得對地圖 B 呼叫 `Ask`（同步等待結果）。`MapActor.CheckCrossActorAsk()`（`MapActor.cs`）在 `DEBUG` 建置（含所有單元與整合測試）會直接丟例外，在 `Release` 建置則每對地圖記錄一次 log。跨地圖操作應使用 `Post`（單向）或 `Request`（附掛 continuation 再 `Post` 回自己佇列，不阻塞）。
- **唯一的例外 — `npc-events` Actor（`WaitsOnMaps = true`）**：無附掛玩家的腳本（`OnInit`、`OnTimer`、時鐘事件、`donpcevent`、玩家離線後的 `sleep`）集中在一個獨立的 `MapActor("npc-events")` 上執行（`Npcs/NpcSetup.cs`）。因為它需要透過 `GameApi` 讀寫各張地圖，所以標記為 `WaitsOnMaps = true`，允許它 `Ask` 任何地圖；相對地，**任何地圖 actor 只能對它 `Post`，絕不能 `Ask` 它**，等待關係不會形成循環，就不會死鎖（`MapActor.cs`）。
- **跨執行緒世界索引**：`GameWorld` 以 `ConcurrentDictionary` 維護 `_maps`、`_byAccount`、`_byName`、`_unitMaps`（`UnitAt`/`UnitsOn` 提供其他 actor 查詢單位所在地的執行緒安全快照，`GameWorld.cs`）。
- **執行緒池調校**：由於地圖 actor 跑在 `ThreadPool` 上且經濟寫入（`EconomyCommit`）會同步寫入資料庫，`Program.cs` 啟動時將 `ThreadPool` 最小 worker 數設為 64，避免大量登入、登出時佇列越積越多。

### 5.3 `World`、`Units`、`Battle`、`Skills`、`Status` 的關係

```mermaid
flowchart TD
    GW["GameWorld (Core/World)<br/>地圖表 / 線上玩家 / Guilds / Social / Instances / Battlegrounds"]
    MI["MapInstance (一圖一 MapActor)<br/>_units 字典 / MapCells / 視野掃描 InSight(AREA_SIZE=14)"]
    Unit["Unit 抽象基底 (Core/Units/Unit.cs)<br/>座標 / 移動路徑與 WalkTimer / 戰鬥目標與 AttackTimer / CastState / StatusChanges"]
    Sub["Player / Mob / Npc / Pet / Homunculus / Mercenary / Elemental / FloorItem"]
    Battle["Core/Battle<br/>Combat / WeaponAttack / MagicAttack / MiscAttack / Pvp / WoeBattle / Battlegrounds"]
    Skills["Core/Skills (120 檔)<br/>UnitSkill 施法管線 + 各職業技能實作 + SkillUnits 地面技能"]
    Status["Core/Status<br/>StatusChange (SC 計時與狀態) / StatusCalcPort (能力值重算) / ScData / BonusScripts / NaturalHeal"]

    GW --> MI
    MI --> Unit
    Unit --> Sub
    Battle --> Unit & MI & Status
    Skills --> Unit & MI & Battle & Status
    Status --> Unit & MI
```

- **單位階層（`Core/Units/Unit.cs`）**：所有地圖上具座標的物件皆繼承 `Unit`（對應 rAthena `block_list + unit_data`），內含移動狀態（`Path`、`WalkTimer`）、戰鬥與追擊狀態（`Target`、`AttackTimer`、`CanActTick`、`IsDead`）、施法狀態（`CastState`）與狀態異常容器（`StatusChanges Sc`）。
- **視野與移動（`Core/World/MapInstance.cs`）**：採用 rAthena 的方形視野（`AreaSize = 14`）。單位照 rAthena 的區塊存放（`MapInstance.Blocks.cs`），`InSight` 只掃附近的區塊，找到的順序也跟 rAthena 一樣。刷怪線照 rAthena 的 `dynamic_mobs`：地圖上有玩家時才有魔物，最後一個玩家離開 300 秒後移除（`Core/World/MapInstance.DynamicMobs.cs`）。
- **戰鬥、技能與狀態的協作**：
  - 所有操作都在所屬 `MapInstance.Actor` 執行，並透過 `MapActor.AddTimer` 排程移動步進、攻速延遲、延遲傷害、詠唱結束、地面技能 tick、魔物 AI、自然回復（`NaturalHeal`）與狀態異常到期/週期效果。
  - `Core/Skills/` 有 120 個檔案，涵蓋初心者、一轉、二轉、進階二轉、三轉、四轉、擴充職業、生命體、傭兵、精靈、公會與魔物技能（見 `Core/Skills/` 目錄列表）。
  - `Core/Status/StatusCalcPort` 整合裝備、卡片、精煉、隨機屬性、附魔等級、`StatusChange` 與 `ItemScriptBridge` 計算最終能力值。

### 5.4 核心領域模型 UML 類別圖

下圖是 `ro_server/src/RoServer.Core/` 的主要類別。地圖實例類別名為 `MapInstance`、魔物為 `Mob`、地面技能方塊為 `SkillUnitBl`，而生命體（`Homunculus`）、傭兵（`Mercenary`）與精靈（`Elemental`）共同繼承抽象基底 `Companion`：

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

`ro_server` 不複製 rAthena 檔案（由閘門 `F10` 強制檢查），而是透過 `ro_server/rathena`（指向 `upstream/rathena` 的目錄連結）原地讀取（`Core/Data/RathenaYaml.cs`）：

- **路徑映射與 `data/import/` 覆蓋（`RathenaPaths.Resolve`，`RathenaYaml.cs`）**：
  - `db/import/*` → `ro_server/data/import/db/*`
  - `conf/import/*` → `ro_server/data/import/conf/*`
  - `npc/import/*` → `ro_server/data/import/npc/*`
  - 其餘路徑 → `ro_server/rathena/<path>`
  - 目前 `ro_server/data/import/` 有 `conf/`（`battle_conf.txt`、`char_conf.txt`、`inter_conf.txt`）、`db/`（`battleground_db.yml`、`item_cash.yml`、`item_db.yml`、`quest_db.yml`）和 `npc/`（測試 NPC 與免費傳送師）。
- **YAML 匯入與合併規則（`RathenaYaml.Bodies`，`RathenaYaml.cs`）**：
  - 依 `Header` / `Body` / `Footer.Imports` 遞迴載入，遇到標註 `Mode` 的 import 僅載入符合 `Renewal` 者，缺檔則跳過；後載入的同鍵項目覆蓋先載入者（同 rAthena `YamlDatabase::parse`）。
  - **重複鍵容錯**：rAthena 的 `rapidyaml` 允許 YAML 區塊內出現重複鍵並取第一個（如上游 `db/re/mob_db.yml` Id 20641 的 `RaceGroups`），`YamlDotNet` 預設拒絕，因此 `RathenaYaml.DropDuplicateKeys`（`RathenaYaml.cs`）會自動濾除重複鍵後重讀。
  - **字串位元組保真（`RawBytes`，`RathenaYaml.cs`）**：檔案以 UTF-8 讀取，遇到壞的位元組就報錯，非 ASCII 純量會再轉為一字元一 byte 的 Latin-1 表示，與 rAthena `rapidyaml` 直接輸出原始位元組的行為一致。
- **其他 rAthena 檔案**：`GameData.Load` 亦直接讀取 `conf/battle/*.conf`（`BattleConfig`）、`conf/groups.yml`（`PlayerGroupDb`）、`conf/msg_conf/map_msg.conf`（`MsgTable`）、`db/map_cache.dat`（`MapCache`）、`db/re/mob_skill_db.txt`、`npc/re/scripts_main.conf` 與 `npc/barters.yml` 等（`Core/World/GameWorld.cs`）。

### 6.2 PostgreSQL Schema 與遷移（`ro_server/db/migrations/`）

遷移檔內嵌在 `RoServer.Modules.Persistence`，由 DbUp 照編號套用，每個檔一筆交易。資源名稱維持 `RoServer.Host.Migrations.*`，因為 DbUp 用這個名字記錄哪些已經跑過，改名會讓舊資料庫重跑。帳號編號從 `2000000`、角色從 `150000` 開始，和 rAthena 一樣。目前共 22 個，下一個編號是 `0023`：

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
| `0021_atcommandlog.sql` | `atcommandlog` | GM 指令記錄。`conf/log_athena.conf` 開啟時，照群組設定寫入 |
| `0022_plugin_kv.sql` | `plugin_kv` | 外掛自己的鍵值資料，分成全伺服器、帳號、角色三種範圍。rAthena 沒有這張表 |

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

### 6.3 持久化與存檔策略（`Modules.Persistence/`）

- **角色存檔排隊與合併（`PlayerStore.SaveAsync`，`PlayerStore.cs`）**：
  - 角色於每 `AutosaveSeconds`（預設 60 秒）、過圖（`MapServer.cs`）、登出（失敗重試 5 次，`MapServer.cs`）與關機時存檔。
  - 快照（`SaveSnapshot`）一律在玩家所屬的 `MapActor` 佇列上截取，寫入資料庫則在背景非同步進行，寫完後再 `Post` 回地圖佇列套用新建立的 `item.id`（`snap.Apply()`）。
  - 同一角色由 `SaveQueue` 保證**同時只有一筆寫入在途**；期間若又有更新的快照抵達，會直接合併保留序號最新者，不會重疊寫入，也不會退回舊狀態。
  - 載入時使用 Dapper `QueryMultipleAsync` 將背包、倉庫、任務、技能、快捷列合併為單次往返，減少高並發重連時的連線池壓力（`PlayerStore.cs`）。
- **經濟動作即時單筆交易（`EconomyStore`、`MarketStore`、`GuildStorageStore`）**：
  - 交易、個人/公會倉庫存取、NPC 買賣、手推車、露天商店、收購商店、郵件等經濟變動不等待自動存檔，而是於當下將雙邊或容器兩端的變更包在**同一筆 PostgreSQL 交易**內提交（`PlayerStore.cs`、`GameServer.cs`）。
  - `PlayerStore.Faults` 提供 MCP `fault_inject db_fail` 測試鉤子，可模擬經濟交易在提交前失敗以驗證回滾一致性。
- **腳本變數與狀態存檔**：
  - 角色與帳號腳本變數隨角色存檔寫入 `char_var`/`account_var`，伺服器 `$` 變數於自動存檔週期與關機時寫入 `server_var`（`GameServer.cs`）。
  - 狀態異常（`ScDataStore` → `sc_data`）與 `bonus_script`（`BonusScriptStore` → `bonus_script`）已實作跨登出保存，於 `PlayerStore.LoadAsync` 載入、`CZ_NOTIFY_ACTORINIT` 套用（`PlayerStore.cs`、`MapServer.cs`）。

---

## 7. 設定檔與命令列參數

所有設定鍵、參數和環境變數的寫法、預設和範圍都在 [109 命令列參考](../../1-guide/109-server-command-line-reference.md)。這裡只說它們怎麼進到程式：

- `ServerConfig`（`RoServer.Bootstrap/ServerConfig.cs`）放伺服器本身的設定，例如連接埠、資料庫和上限。`conf/ro_server.json` 只寫跟預設不同的項目，目前改了 `MaxCharacters`（30）和 `MaxStorage`（32767）。
- 遊戲數值沿用 rAthena 的檔名和格式，寫在 `data/import/conf/`。`char_conf.txt` 和 `inter_conf.txt` 由 `Core/Data/CharConf.cs` 讀，`battle_conf.txt` 由 `Core/Data/BattleConfig.cs` 讀。說明見 [102 §7.1](../../1-guide/102-ro-server-quickstart.md#71-遊戲數值)。
- 命令列在 `RoServer.Host/Program.cs`。`--mcp`、`--content-reload` 只蓋過這次啟動的設定，不會寫回檔案。

---

## 8. 測試與閘門架構

### 8.1 測試專案（`ro_server/tests/`）

數字是 `[Fact]` 和 `[Theory]` 標記的個數。一個 `[Theory]` 會跑好幾組資料，所以 `dotnet test` 印出的案例數會比較多。

| 測試專案 | `[Fact]` | `[Theory]` | 測試範圍 |
| --- | ---: | ---: | --- |
| `RoServer.Architecture.Tests` | 23 | 3 | §2.2 的規則 |
| `RoServer.Protocol.Tests` | 9 | 2 | `protocol/vectors` 逐位元組來回、`tests/golden/*.jsonl`、長度表 |
| `RoServer.Proxy.Tests` | 16 | 2 | 切封包、位址改寫、記錄格式 |
| `RoServer.Core.Tests` | 1,891 | 88 | 地圖佇列、尋路、資料載入、能力值、戰鬥、技能、狀態、經濟、社交、副本 |
| `RoServer.GameApi.Tests` | 280 | 19 | 操作介面、權限、事件、對話、`api-surface.txt` 快照 |
| `RoServer.Scripting.Tests` | 370 | 17 | 解析、反組譯摘要、執行、指令、內容熱重載、`--script-check` |
| `RoServer.Integration.Tests` | 343 | 3 | 真的 `GameServer`（隨機連接埠）加 `postgres:17-alpine` 容器，走完整的 socket 和資料庫流程 |
| **合計** | **2,932** | **134** | |

### 8.2 Golden Trace 與 Script Conformance 測資

- **`ro_server/tests/golden/`**：
  - `rathena-login-tester.jsonl`、`rathena-proxy-skilltest3.jsonl`：從本機 rAthena 測試服透過 `RoServer.Proxy` 錄製的真實封包序列，供 `RoServer.Protocol.Tests` 與 `RoServer.Proxy.Tests` 驗證解碼與長度表相容性。
- **`ro_server/tests/script_conformance/`**：
  - `scripts_conformance.conf` 與 16 支小型專項 NPC 腳本（`arrays.txt`、`charinfo.txt`、`close23.txt`、`delitem.txt`、`flow.txt`、`funcs.txt`、`getitem.txt`、`input.txt`、`mes.txt`、`rand.txt`、`select.txt`、`show.txt`、`sleep.txt`、`variables.txt`、`warp.txt`、`zeny.txt`），搭配 `ro_server/docker/compose.conformance.yml` 與 `tools/RoServer.Diff/conformance.py`，對 rAthena 與 `ro_server` 執行相同指令並比對輸出（G-S3 / V3）。

### 8.3 本地閘門（`ro_server/tools/gate/gate.ps1`）

`gate.ps1` 跑所有閘門，基準值和審核過的例外存在 `ro_server/tools/gate/baseline.json`：

| 閘門 | 執行內容 | 備註 |
| --- | --- | --- |
| `G0` | `tools/datagen/gen_packets.py --check` | 確認 C++/C# 封包產生檔與 `protocol/vectors` 同步 |
| `G1` | C++ 建置、`ctest`、`ro_client --list-handlers/--list-modules --check` | `-Quick` 時略過 |
| `G2` | 全方案 `dotnet build`（`TreatWarningsAsErrors`）與非整合測試執行 | 拆出 `G2-VEC`（向量）、`G2-ARCH`（架構）、`G2-API`（API 快照）檢視 |
| `G3` | `RoServer.Integration.Tests`（需 Docker / Testcontainers） | `-Quick` 時略過 |
| `G4` | `tools/gate/g4_mcp.py`：起 `ro_server`（MCP 開，port 7970-7972，DB `ro_diff`）跑 `ro_connect_test` 與 MCP 情境 | `-Quick` 時略過 |
| `G5` | `tools/RoServer.Diff/diff_run.py`（L1 跨服差異比對，依 `protocol/diff_rules.yaml`） | 本機 docker rAthena 未開時 SKIP |
| `G6` | `tools/gate/g6_load.py`：起 `ro_server`（port 7980-7982，DB `ro_load`）跑 50 支 `RoServer.Bot` 負載與混亂測試 | `baseline.json` 記有 50、200、500 個機器人的結果，地圖迴圈 p95 分別是 1.093、4.605、16.595 ms |
| `G7` | `tools/gate/crash_test.py`（DB `ro_crash`）：`ro_diff economy` 進行時讓伺服器當掉七次，五次在各種經濟動作寫入後、COMMIT 前，兩次在隨機時間，再核對道具總數 | 道具不能變多或變少 |
| `G-S1` | V1 `--script-check`：`dev` 必過，`strict` 數據不可劣於 `baseline.json` | 數字只能變好，不能退步 |
| `G-S2` | V2 `RathenaDisassemblyTests` 反組譯雜湊比對 | 驗證位元組碼語意一致 |
| `G-S3` | V3 `tools/RoServer.Diff/conformance.py` 逐指令跨服一致性 | 需 conformance rAthena 容器 |
| `G-S4` | V4 `tools/gate/gs4_coverage.py`（指令涵蓋率、技能單位覆蓋率、非 `-Quick` 跑 coverlet 腳本執行器分支覆蓋率） | 另可手動跑 `npc_coverage.py` 做城鎮 NPC 的涵蓋率 |
| `F10` | `tools/gate/f10_check.py`：禁止 `ro_server/` 內出現 rAthena 複本 | 維護單一上游來源 |
| `SEC` | `tools/gate/secret_scan.py`：掃描 `ro_server/` 與 `protocol/` 機密外洩 | 開發用本機帳密列於 `baseline.json` `secretAllow` |

---

## 相關文件

- [221 開發指南](221-server-development.md)
- [258 ro_server 設計](../25-programs/258-ro-server-design.md)
- [223 API 設計](223-api-design.md)
- [224 Script 設計](224-script-design.md)
- [225 擴充操作手冊](225-how-to-extend.md)
- [426 和 rAthena 的差異](../../4-status/42-coverage/426-rathena-diff.md)
- [233 內容製作指南](../23-story/233-content-pipeline.md)
