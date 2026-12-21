# 258 ro_server 設計

`ro_server` 是用 C# 寫的 RO 伺服器。login、char、map 在同一個程式裡，資料存 PostgreSQL，遊戲資料和 NPC 腳本直接讀 rAthena 的檔案。

這份講為什麼做成這樣，以及從零重做一次的順序。系統各部分的細節在這幾份，這裡只摘要：

| 想知道 | 看 |
| --- | --- |
| 有哪些專案、啟動與關閉、網路層、執行緒、資料表、測試 | [222 系統架構](../22-server/222-architecture.md) |
| 腳本、GM 指令、外掛共用的操作介面 | [223 API 設計](../22-server/223-api-design.md) |
| 腳本引擎 | [224 Script 設計](../22-server/224-script-design.md) |
| 加一個封包、技能、指令的步驟 | [225 擴充手冊](../22-server/225-how-to-extend.md) |
| 建置、建帳號、啟動、發佈 | [102 使用說明](../../1-guide/102-ro-server-quickstart.md) |

## 1. 用途與範圍

給本機和區網用的 Renewal 伺服器，搭配 [ro_client](253-ro-client-design.md)，也能接同一版封包的其他 client。它同時是新內容的執行環境：自己的 NPC、任務、外掛都在這裡跑。

範圍內：帳號、選角、地圖、移動、戰鬥、技能、狀態、物品、商店、交易、隊伍、公會、攻城、副本、戰場、寵物、生命體、任務、成就、NPC 腳本、GM 指令、管理介面。做到哪裡看 [技能涵蓋](../../4-status/42-coverage/423-server-skills-coverage.md)。

範圍外：

- Pre-Renewal 規則，以及 `PACKETVER 20260219` 以外的封包版本。
- 把 map server 拆到多台機器。
- 網頁後台、註冊網站。帳號用命令列建立。

## 2. 需求與限制

| 需求 | 對設計的影響 |
| --- | --- |
| 遊戲行為要跟 rAthena Renewal 一致，而且要能證明 | 每一層都留一種對照方法：封包、位元組碼、資料庫變化、數值（§6、[259](259-server-test-tools-design.md)） |
| rAthena 有 836 個 NPC 腳本檔，近兩萬個腳本 NPC，不可能重寫 | 要有一個相容的腳本引擎，直接執行原檔 |
| 遊戲資料幾萬筆，上游會更新 | 啟動時直接讀上游檔案，自己的修改放在另一個資料夾覆蓋 |
| 新內容要容易寫、容易測 | 另外提供 C# 的寫法，和腳本共用同一組操作 |
| 道具和金錢不能變多或變少，伺服器當掉也一樣 | 交易類動作當場寫進資料庫，兩邊放在同一筆交易 |
| 一台普通電腦要撐得住幾百人 | 每張地圖自己排隊，不同地圖可以同時跑 |
| 出錯要查得到 | 時鐘和亂數可以替換，錄得到封包，有查詢用的管理介面 |

環境限制：建置要 .NET SDK 10.0.405 以上；執行要 PostgreSQL 17（用 Docker 開一個就行）和 `upstream/rathena` 的檔案。

## 3. 架構與資料流

```mermaid
flowchart LR
    Client["client"] <-->|TCP| Net["Modules.Network<br/>login／char／map"]
    Net -->|"排進佇列"| Actor["MapActor<br/>一張地圖一個"]
    Actor --> Core["Core<br/>移動、戰鬥、技能、物品"]
    Core -->|"事件"| Api["GameApi"]
    Script["Scripting<br/>rAthena 腳本"] --> Api
    Content["Content、plugins<br/>C# 內容"] --> Api
    Gm["Modules.Gm"] --> Api
    Mcp["Modules.Mcp"] --> Api
    Api -->|"檢查權限後排進佇列"| Actor
    Core -->|"封包"| Net
    Core <-->|"介面"| Db["Modules.Persistence<br/>PostgreSQL"]
    Files["rathena/ ＋ data/import/"] -->|"啟動時讀一次"| Core
    Files --> Script
```

一個走路封包怎麼處理：

```mermaid
sequenceDiagram
    participant C as client
    participant N as PacketConnection
    participant R as MapPacketRouter
    participant A as MapActor
    participant W as MapInstance
    C->>N: CZ_REQUEST_MOVE2
    N->>N: 照長度表切出一個封包
    N->>R: 查路由、解碼
    R->>A: 排進玩家所在地圖的佇列
    A->>A: JobGuard：還在地圖上、活著？
    A->>W: 尋路，排第一步的計時器
    W-->>C: ZC_NOTIFY_PLAYERMOVE
    W-->>C: ZC_NOTIFY_MOVEENTRY（給視野內的其他人）
    loop 每走一格
        A->>W: 計時器到期，走一步，更新視野
    end
```

登入到存檔的完整流程圖在 [222 §4.4](../22-server/222-architecture.md#44-玩家連線與封包流-uml-循序圖)。

## 4. 主要模組與關鍵資料結構

全部 24 個專案的清單在 [222 §2](../22-server/222-architecture.md#2-方案與專案分層roserverslnx)。最重要的型別是這些：

| 型別 | 檔案（`ro_server/src/` 底下） | 是什麼 |
| --- | --- | --- |
| `IPacket`、`PacketLengths` | `RoServer.Protocol` | 封包的編解碼，以及「編號 → 長度」表 |
| `PacketConnection`、`MapPacketRouter` | `RoServer.Modules.Network` | 一條連線的讀寫佇列；map 封包的路由表 |
| `AuthRegistry` | `RoServer.Modules.Network/AuthRegistry.cs` | login、char、map 之間交接身分的票證，30 秒有效、只能用一次 |
| `GameWorld` | `RoServer.Core/World/GameWorld.cs` | 所有地圖、線上玩家的索引，以及公會、隊伍、副本等服務 |
| `GameData` | 同上 | 啟動時讀好的全部資料表，之後不再改 |
| `MapActor` | `RoServer.Core/World/MapActor.cs` | 一個工作佇列加一個計時器堆。一次只執行一件事 |
| `MapInstance` | `RoServer.Core/World/MapInstance.cs` | 一張地圖上的格子和單位 |
| `Unit` 和子類別 | `RoServer.Core/Units` | 玩家、魔物、NPC、寵物等，有位置、移動、攻擊、詠唱、狀態 |
| `StatusData`、`StatusChanges` | `RoServer.Core/Status` | 算好的能力值；身上的狀態和到期時間 |
| `SkillImpl` | `RoServer.Core/Skills/SkillImpl.cs` | 一個技能一個類別，`SkillImpls` 依編號查 |
| `CallContext`、`ApiResult`、`Permissions` | `RoServer.GameApi` | 誰在呼叫、對誰做、結果代碼、能不能做 |
| `ScriptCode`、`ScriptState`、`ScriptVm` | `RoServer.Scripting/Rathena` | 編譯後的位元組碼、執行到哪裡、直譯器 |
| `NpcRuntime` | `RoServer.Scripting/Runtime` | NPC 對話、事件、計時器 |
| `EconomyCommit` | `RoServer.Core/Items/EconomyCommit.cs` | 把一次交易的記憶體變更和資料庫寫入綁在一起 |
| `SaveSnapshot` | `RoServer.Modules.Persistence` | 某一刻的角色資料，拿去背景存檔 |

## 5. 重要設計決定與理由

### 5.1 三個服務放在同一個程式

rAthena 是 login、char、map 三個程式，中間用自己的協定同步。合在一起之後，身分交接只要查記憶體裡的 `AuthRegistry`，少一整套內部協定，也沒有「char 說在線、map 說離線」這種狀態不一致。對 client 來說還是三個連接埠，流程沒有改變。

代價是不能分散到多台機器。以本機、區網的規模來說用不到。

### 5.2 一張地圖一個佇列，不用鎖

rAthena 是單執行緒，規則程式到處假設「我在算的時候別人不會動」。C# 版如果用鎖，每段規則都要重新想一次會不會被打斷。改成每張地圖一個 `MapActor`，同一張圖仍然一件一件做，這個假設照樣成立；不同地圖在不同執行緒上跑，多核心也用得到。

配套的規則：

- 碰地圖狀態的方法都先呼叫 `CheckAccess()`，不在佇列裡就丟例外。資料競爭會變成一個看得到的錯誤。
- 地圖不能等另一張地圖，否則兩張圖互等就死鎖。跨地圖用 `Post`（不等結果）或 `Request`（結果再排回自己的佇列）。
- 沒有玩家的腳本集中在 `npc-events` 佇列。只有它可以等地圖，地圖永遠不等它，所以不會形成循環。

### 5.3 沒有固定的 tick

沒有「每 20 毫秒掃一次全部」的迴圈。走一步、詠唱結束、狀態到期都排成計時器，沒事的地圖就睡著。計時器用跟 rAthena 一樣的堆，因為同一毫秒到期的事情，先後順序會影響結果。

### 5.4 直接讀 rAthena 的檔案

不轉成自己的格式，也不放副本。轉檔會多一道會過期的步驟，而且比對出差異時分不清是資料還是程式造成的。`ro_server/rathena` 是連到 `upstream/rathena` 的目錄連結。

自己的修改放 `ro_server/data/import/`，用 rAthena 原本就有的 `import` 機制覆蓋。閘門 `F10` 會檢查有沒有人把上游檔案複製進來。

連指令名稱、參數個數、常數值也是啟動時從 rAthena 的原始碼讀出來，不手抄表格。

### 5.5 腳本引擎做到位元組碼相同

rAthena 的腳本語言沒有正式規格，行為就是原始碼的行為，包括一些奇怪的地方。與其猜語意，不如讓編譯出來的位元組碼跟 rAthena 完全一樣，再逐條比對。9,358 段腳本全部相同以後，語法這一層就不用再懷疑，剩下的問題都在個別指令。

解析器因此沒有語法樹，跟 rAthena 一樣邊讀邊輸出。

### 5.6 中間放一層 Game API

腳本指令、C# 內容、GM 指令、MCP 都要「給道具」「傳送玩家」。各自直接改 Core 的話，檢查會寫四份。所以全部經過 `RoServer.GameApi`：

- 只有介面和純資料，Core 的型別不會漏出去。內部改寫時，腳本和外掛不用動。
- 每次呼叫都帶 `CallContext`，由 `Permissions` 判斷這種呼叫者能不能做。沒列出來的操作只有系統自己能用。
- 規則上的失敗用 `ResultCode` 回傳，不丟例外。
- 公開介面有快照測試，改了就要升版本號。

### 5.7 經濟動作當場寫資料庫

一般資料（位置、HP）每 60 秒存一次就好，掉了頂多退回幾步。道具和金錢不行：A 給 B 一個道具，只存到一邊就會多一個或少一個。

`EconomyCommit` 的做法：在地圖佇列上先改記憶體，要送的封包先扣住，把所有相關玩家寫在同一筆交易裡，成功才送封包，失敗就把記憶體還原。

寫資料庫的這段時間（幾毫秒），地圖會等。平常不能在地圖佇列裡等任何東西，這裡是刻意的例外，換來的是中途不會有別的工作改到同一個玩家。

### 5.8 PostgreSQL，結構自己設計

不沿用 rAthena 的 MySQL 結構，因為背包、手推車、倉庫、信件附件在那邊是好幾張幾乎相同的表。這裡集中在一張 `item`，用 `container` 區分，移動道具只改一個欄位，也能用外鍵和條件約束擋住錯誤資料。SQL 用 Dapper 手寫，不用 ORM，因為每個查詢都要知道實際執行了什麼。

結構變更是一個個編號的 `.sql`，啟動時自動套用，已經發佈的檔案不再修改。

### 5.9 模組可以拿掉

`Bootstrap` 只認識介面，網路、資料庫、GM、MCP 是另外的專案，互相不引用。用處有兩個：測試可以換成假的；只有 MCP 需要 ASP.NET Core，不要的時候整個不編。

這些界線寫成測試（`RoServer.Architecture.Tests`），多一條不該有的引用就會失敗。

### 5.10 時鐘和亂數可以替換

`IGameClock` 有真的和手動的兩種。測試把時間往前撥 10 分鐘，狀態就到期，不用真的等。腳本的 `rand` 可以設成依序給出每種值，走訪 NPC 時才走得到機率分支。

## 6. 從零做出來的步驟順序

順序的原則是每一步做完都有東西能驗證，而且下一步只依賴已經驗證過的東西。

```mermaid
flowchart LR
    M0["0 準備對照組"] --> M1["1 協定"]
    M1 --> M2["2 登入三段"]
    M2 --> M3["3 地圖佇列"]
    M3 --> M4["4 資料讀取"]
    M4 --> M5["5 走進地圖"]
    M5 --> M6["6 持久化"]
    M6 --> M7["7 腳本引擎"]
    M6 --> M8["8 戰鬥與技能"]
    M7 --> M9["9 社交與大型系統"]
    M8 --> M9
    M9 --> M10["10 GM、MCP、內容、外掛"]
    M10 --> M11["11 整體驗證"]
```

### 里程碑 0：準備對照組

| 項目 | 內容 |
| --- | --- |
| 輸入 | `upstream/rathena`、`server/` 的 Docker 設定、能連線的 client 或 `ro_connect_test` |
| 要做 | 把 rAthena 跑起來（[101 §2](../../1-guide/101-build-server-and-client.md#2-建置並啟動-server)）；寫 `ro_proxy`，錄下一次完整的登入到登出 |
| 產出 | `ro_server/tests/golden/*.jsonl` |
| 驗證 | `ro_proxy check` 沒有任何不認得的封包 |

先做 proxy 是因為後面每一步都會問「rAthena 這時候送什麼」。看錄下來的位元組比讀原始碼快，也不會漏掉。

### 里程碑 1：協定

| 項目 | 內容 |
| --- | --- |
| 輸入 | rAthena 的封包結構、`PACKETVER 20260219` 的長度表 |
| 要做 | 在 `protocol/packets.yaml` 定義封包；`tools/datagen/gen_packets.py` 產生 C# 和 C++；寫 `PacketIo`（整數、固定長文字、壓縮座標）和 `PacketLengths` |
| 模組 | `RoServer.Protocol` |
| 驗證 | 三種測試：每個封包的向量檔編碼解碼來回一致；錄下來的封包解開再編回去，位元組相同；定義的長度跟長度表相同（`VectorTests`、`GoldenTraceTests`、`LengthTableTests`） |

長度表要涵蓋所有封包，不能只列用到的。TCP 沒有邊界，遇到一個不知道多長的編號，後面全部切不開。

### 里程碑 2：登入三段

| 項目 | 內容 |
| --- | --- |
| 輸入 | 里程碑 1 的編解碼、里程碑 0 的登入記錄 |
| 要做 | `PacketListener`／`PacketConnection`；`LoginServer` 驗密碼並發 `LoginTicket`；`CharServer` 收票、送角色清單、選角後發 `MapTicket`；`MapServer` 收票讓人進來 |
| 模組 | `RoServer.Modules.Network` |
| 驗證 | 用無畫面的測試 client 走真的 socket，試密碼對和錯（`M1Tests`）；過期的票要被清掉（`AuthRegistryTests`）；再用真的 client 選到角色 |

這裡容易踩到的：

- char server 對 `CH_ENTER` 的第一個回應是 4 個位元組的帳號編號，**沒有封包編號**。
- 送出要另外排隊，不能在處理封包時直接寫 socket。對方不收資料時會卡住整個伺服器，所以佇列也要有上限（1 MiB）。
- 同帳號第二次登入，要等舊連線存完檔才能載入，不然會讀到舊資料。

帳號資料這時可以先寫死或放記憶體，介面 `IAccountStore`、`ICharStore` 先定好。

### 里程碑 3：地圖佇列

| 項目 | 內容 |
| --- | --- |
| 輸入 | 執行緒規則（§5.2） |
| 要做 | `MapActor`：`Post`、`Ask`、`Request`、`AddTimer`、`CheckAccess`；`IGameClock`；計時器堆 |
| 模組 | `RoServer.Core/World` |
| 驗證 | 不開執行緒，測試自己 `Pump()`、自己撥時鐘：工作照順序、同一毫秒的計時器順序跟 rAthena 相同、從外面碰狀態會丟例外、地圖互等會丟例外（`MapActorTests`） |

這一步看起來沒有畫面，但一定要在寫任何規則以前做完。之後才加上去，等於每段程式重看一遍。

### 里程碑 4：資料讀取

| 項目 | 內容 |
| --- | --- |
| 輸入 | rAthena 的 `db/`、`conf/`、`map_cache.dat` |
| 要做 | `RathenaPaths`（把 `import` 指到自己的資料夾）、`RathenaYaml`（`Footer.Imports`、覆蓋、模式過濾），再一張表一個類別。先做 `MapCache`、`JobDb`、`ItemDb`、`MobDb`、`SkillDb`，其他等用到再加 |
| 模組 | `RoServer.Core/Data`，由 `GameData.Load` 依固定順序呼叫 |
| 驗證 | 每張表查幾筆已知的值和總筆數；放一筆覆蓋資料，確認只有寫到的欄位改變 |

容易踩到的：rAthena 的 YAML 有重複的鍵，它取第一個，一般函式庫會拒絕；韓文名稱要保留原始位元組，不能轉成字串再轉回去。載入順序也有意義，例如魔物表要查物品表。

### 里程碑 5：走進地圖

| 項目 | 內容 |
| --- | --- |
| 輸入 | 里程碑 2 到 4、錄下來的進場封包 |
| 要做 | 進場封包順序（`EnterSequence`）、`MapInstance` 的單位索引和視野、尋路、走路計時器、`GameWorld.WarpAsync`、能力值計算（`StatusCalcPort`） |
| 模組 | `RoServer.Core/World`、`Units`、`Status` |
| 驗證 | 繞過牆壁、不切牆角，而且在真的地圖上走出的路徑跟 client 走的相同（`PathSearchTests`）；照錄下來的角色重算能力值，跟 rAthena 送的每個數字比（`StatusGoldenTests`）；兩個真的 client 互相看得到對方走路、出現、消失 |

做到這裡就能在畫面上走路，也是第一次可以用 `ro_diff` 跑 `enter`、`walk`、`chat` 比對兩邊的封包。

### 里程碑 6：持久化

| 項目 | 內容 |
| --- | --- |
| 輸入 | 角色、道具、變數的欄位 |
| 要做 | `Db`（連線、遷移）、各個 `*Store`、`SaveSnapshot` 加背景存檔、`EconomyCommit` 加 `EconomyStore` |
| 模組 | `RoServer.Modules.Persistence` |
| 驗證 | 用 Testcontainers 開乾淨的 PostgreSQL：存檔、重開、讀回來一樣；故意讓交易失敗，記憶體要還原（`PersistenceTests`）；兩次存檔重疊時不能漏掉道具（`SaveRaceTests`） |

存檔要先在地圖佇列上拍一份快照，再拿到背景寫。直接拿活的物件去寫，寫到一半玩家又撿了東西，存進去的就是兩個時刻混在一起的資料。

### 里程碑 7：腳本引擎

| 項目 | 內容 |
| --- | --- |
| 輸入 | rAthena 的 `npc/`、`src/map/script.cpp`、常數表 |
| 要做 | 依序是解析與編譯 → 反組譯比對 → 直譯器 → 變數 → `RoServer.GameApi` 的對話群組 → `NpcRuntime` → 逐個補指令 |
| 模組 | `RoServer.Scripting`、`RoServer.GameApi`、`RoServer.Npcs` |
| 驗證 | V1：`--script-check` 列出還有哪些指令沒做、影響多少 NPC；V2：位元組碼跟 rAthena 逐段相同（`RathenaDisassemblyTests`）；V3：同一段測試腳本在兩邊跑，比對話和資料庫變化（`conformance.py`）；V4：實際走訪城鎮 NPC，看哪些行沒執行過 |

- 先做到 V2 全部相同再寫直譯器，不然每個錯都要懷疑兩層。
- 指令照「有多少腳本用到」的次數排序來補。V1 的報告就是待辦清單。
- 對話要能暫停：玩家按下一步之前，腳本狀態放在記憶體，地圖佇列繼續做別的事。細節見 [224 §3](../22-server/224-script-design.md#3-執行模型)。

### 里程碑 8：戰鬥與技能

| 項目 | 內容 |
| --- | --- |
| 輸入 | 里程碑 5 的能力值、技能表、狀態表 |
| 要做 | 普攻（`WeaponAttack`）→ 魔物 AI → 死亡與掉寶 → 狀態異常 → 詠唱流程（`UnitSkill`）→ 各職業技能 → 物品加成 |
| 模組 | `RoServer.Core/Battle`、`Skills`、`Status`、`Units/MobAi.cs` |
| 驗證 | 固定亂數，照 rAthena 的公式核對傷害；每個技能至少一個測試；涵蓋率表由腳本產生，物品加成見 [425](../../4-status/42-coverage/425-server-item-bonus-coverage.md)、地面技能見 [424](../../4-status/42-coverage/424-server-skill-units-coverage.md)；用 `ro_client` 的技能全測真的施放一遍 |

先把一種武器技能、一種魔法、一種地面技能、一種狀態技能做到完整，再大量補其他的。共同流程放在 `SkillImpl`、`WeaponSkillImpl`、`SplashSkillImpl`、`StatusSkillImpl`，每個技能類別只寫自己不同的地方。

### 里程碑 9：社交與大型系統

| 項目 | 內容 |
| --- | --- |
| 輸入 | 前面的全部 |
| 要做 | 交易、倉庫、擺攤、信件、隊伍、公會、攻城、副本、戰場、寵物、生命體、任務、成就 |
| 模組 | `RoServer.Core/Items`、`Economy`、`Social`、`Instances`、`Quests`、`Achievements` |
| 驗證 | 兩個以上的真實連線測試；`ro_diff economy` 反覆交易，中途把伺服器關掉，再數道具有沒有變多或變少（閘門 G7） |

這些系統會牽涉兩張地圖上的玩家。隊伍、公會放在 `GameWorld` 底下，自己管執行緒安全，不能讓一張圖去等另一張。

### 里程碑 10：GM、MCP、內容、外掛

| 項目 | 內容 |
| --- | --- |
| 輸入 | 完整的 Game API |
| 要做 | GM 指令（參數和訊息照 rAthena，權限讀 `conf/groups.yml`）；server MCP；C# 內容和熱重載；外掛 |
| 模組 | `RoServer.Modules.Gm`、`RoServer.Modules.Mcp`、`RoServer.Content`、`RoServer.Scripting/ContentHost` |
| 驗證 | 每個指令測正常、用法錯誤、沒權限；三種 token 各自能做什麼（`McpTests`）；重新載入後舊的組件真的被回收（`PluginHostTests`） |

基本的 GM 指令可以提早做。沒有 `@item`、`@warp` 的話，前面幾個里程碑的實測會很慢。

### 里程碑 11：整體驗證

單項測試通過以後，把下面這些接成一個指令（`gate.ps1`），每次合併前跑：

1. 劇本比對：同樣的操作在兩邊各做一次，封包要相同。
2. 負載與混亂：機器人大量登入、隨機斷線、同時重連。
3. 當機：交易寫到一半關掉，資料要完整。
4. 架構規則、授權檢查、密碼掃描。

工具怎麼做見 [259](259-server-test-tools-design.md)。跟 rAthena 不同的地方要嘛修掉，要嘛寫進 [差異清單](../../4-status/42-coverage/426-rathena-diff.md) 並說明原因。

## 7. 建置

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena      # 只做一次
dotnet build ro_server/RoServer.slnx -c Release
```

| 項目 | 值 |
| --- | --- |
| SDK | `ro_server/global.json`：10.0.405，`rollForward: latestFeature` |
| 目標 | `net10.0`，警告當錯誤，開 `Nullable` 和 `InvariantGlobalization` |
| 產物 | `build/ro_server/bin/RoServer.Host/<組態>/net10.0/ro_server.exe` |
| 開關 | `-p:EnableMcp=false`：不含 MCP，也不需要 ASP.NET Core |

直接相依的套件，版本集中在 `ro_server/Directory.Packages.props`：

| 套件 | 版本 | 用在 |
| --- | --- | --- |
| YamlDotNet | 16.3.0 | 讀 rAthena 的 YAML |
| Npgsql | 9.0.3 | PostgreSQL 連線 |
| Dapper | 2.1.66 | SQL 結果對應 |
| dbup-postgresql | 6.0.3 | 資料庫遷移 |
| ModelContextProtocol.AspNetCore | 2.4.1 | server MCP |
| xunit、Microsoft.NET.Test.Sdk、Testcontainers.PostgreSql、coverlet.collector | 2.9.3、17.14.1、4.17.0、6.0.4 | 測試 |

發佈成獨立執行檔、要一起帶哪些檔案，見 [102 §11](../../1-guide/102-ro-server-quickstart.md#11-發佈到別的資料夾或電腦)。

## 8. 命令列參數

不加參數就是啟動伺服器。其他用途有建帳號、套用遷移、檢查腳本、輸出反組譯。所有參數、結束碼、設定鍵和環境變數在 [109 §2～§4](../../1-guide/109-server-command-line-reference.md#2-ro_server)。

## 9. 怎麼驗證

| 層級 | 做法 | 指令 |
| --- | --- | --- |
| 規則 | 單元測試，假時鐘、固定亂數 | `dotnet test ro_server/tests/RoServer.Core.Tests` |
| 腳本 | 語法、指令、位元組碼比對 | `dotnet test ro_server/tests/RoServer.Scripting.Tests` |
| 整條路 | 真的 socket 加 Docker 的 PostgreSQL | `dotnet test ro_server/tests/RoServer.Integration.Tests` |
| 提交前 | 快速閘門 | `pwsh ro_server/tools/gate/gate.ps1 -Quick` |
| 合併前 | 全部閘門，含 rAthena 比對、負載、當機 | `pwsh ro_server/tools/gate/gate.ps1` |
| 實際玩 | `ro_client` 連 7900 | [102 §6](../../1-guide/102-ro-server-quickstart.md#6-用-client-連線) |

測試專案各自負責什麼見 [222 §8](../22-server/222-architecture.md#8-測試與閘門架構)。

## 10. 已知限制

- 只支援一個封包版本。換版本要重新產生長度表、檢查每個封包結構，並重錄對照用的記錄。
- 一定要有 rAthena 的檔案才能啟動，缺檔或格式錯誤會在啟動時停下來。
- 遊戲資料全部放在記憶體，啟動要先讀完才開連接埠。
- `rathena` 更新後，腳本檢查和反組譯摘要的基準也要更新，步驟見 [221 §7](../22-server/221-server-development.md#7-隔一段時間再回來)。
- 同一個時刻只有一台伺服器能用同一個資料庫。線上狀態放在記憶體，兩台一起開會互相覆蓋存檔。
- 道具冷卻時間等還沒做的部分列在 [102 §9](../../1-guide/102-ro-server-quickstart.md#9-目前的限制)。

[回開發索引](../README.md)
