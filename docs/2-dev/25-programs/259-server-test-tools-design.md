# 259 伺服器測試工具設計：ro_proxy、ro_diff、ro_bot 與閘門

[ro_server](258-ro-server-design.md) 要證明三件事：行為跟 rAthena 一樣、人多的時候撐得住、當掉的時候資料不會壞。這份講證明用的工具：三支執行檔、它們共用的函式庫，以及把全部檢查串成一個指令的閘門腳本。

| 工具 | 回答的問題 |
| --- | --- |
| `ro_proxy` | 這次連線實際上送了什麼？ |
| `ro_diff` | 做同樣的事，兩台伺服器的反應一樣嗎？NPC 的每條路都走得通嗎？ |
| `ro_bot` | 幾百人同時上線、斷線、重連，會變慢或出錯嗎？ |
| `gate.ps1` | 這次修改可以合併嗎？ |

參數、預設值和結束碼在 [109 §5～§9](../../1-guide/109-server-command-line-reference.md#5-ro_bot)，這裡講設計。

## 1. 用途與範圍

- **`ro_proxy`**：夾在任何 client 和伺服器中間，原樣轉送，順便把封包解碼成 JSON，一行一個。
- **`ro_diff`**：沒有畫面的 client，照劇本操作。五種用法：固定劇本（`play`）、兩人經濟動作（`economy`）、NPC 自動走訪（`crawl`）、任務走查（`walk`）、列出劇本（`list`）。
- **`ro_bot`**：很多個沒有畫面的 client 同時玩，量反應時間，也能故意製造混亂。
- **`RoServer.Tooling`**：三支共用的命令列、切封包、MCP 用戶端。
- **閘門腳本**（`ro_server/tools/gate/`）：準備資料、啟動伺服器、叫上面的工具跑、判斷結果。

不在範圍內：畫面對不對。那要用真的 `ro_client`，見 [104](../../1-guide/104-gm-commands.md) 和 [235](../23-story/235-npc-quest-walkthrough-tests.md)。

## 2. 需求與限制

| 需求 | 做法 |
| --- | --- |
| 比對時兩邊的條件要一樣 | 每個劇本開始前，用 SQL 把角色設成相同狀態 |
| 不能弄髒平常玩的資料庫 | `ro_server` 用另外的資料庫和連接埠；rAthena 的測試角色先存起來，跑完寫回去 |
| 有亂數、有時間差，不能要求每個位元組都相同 | 分兩級比對，可以接受的差異寫成規則，每條附原因 |
| 工具自己不能有另一套封包定義 | 全部用 `RoServer.Protocol`，跟伺服器同一份產生的程式 |
| 環境不齊時不要當成失敗 | 結束碼 3 表示略過，例如 Docker 沒開 |
| 邊測邊改程式 | 執行前把建置結果複製到工作資料夾，重新建置時不會被鎖住 |

工具只給本機測試用。`ro_proxy` 的記錄裡有登入密碼，只能用測試帳號錄。

## 3. 架構與資料流

```mermaid
flowchart TB
    Gate["gate.ps1"] --> Py["Python 腳本<br/>diff_run、g6_load、crash_test…"]
    Py -->|"啟動、關閉"| Srv["ro_server<br/>獨立連接埠與資料庫"]
    Py -->|"啟動"| Proxy["ro_proxy"]
    Py -->|"啟動"| Diff["ro_diff"]
    Py -->|"啟動"| Bot["ro_bot"]
    Py -->|"SQL 準備與核對"| DB[("PostgreSQL／MariaDB")]
    Diff --> Proxy
    Proxy --> Srv
    Proxy --> RA["rAthena（Docker）"]
    Bot --> Srv
    Diff -. "MCP：快照、還原、讓伺服器當掉" .-> Srv
    Bot -. "MCP：迴圈時間、連線數" .-> Srv
    Proxy --> Trace["*.jsonl 記錄"]
    Trace --> Py
    Tool["RoServer.Tooling<br/>＋ RoServer.Protocol"] --- Proxy
    Tool --- Diff
    Tool --- Bot
```

一個劇本的比對流程：

```mermaid
sequenceDiagram
    participant R as diff_run.py
    participant D as 資料庫
    participant P as ro_proxy
    participant S as 伺服器
    participant C as ro_diff play
    loop rAthena、ro_server 各一次
        R->>D: 把測試角色設成固定狀態
        R->>P: 啟動，指向這台伺服器
        R->>C: 播放劇本，連到 proxy
        C->>P: 登入、操作、登出
        P->>S: 原樣轉送
        S-->>P: 回應
        P-->>C: 改過位址的回應
        P->>P: 寫 JSONL
        C-->>R: 一行 JSON：成功或錯誤
        R->>P: 關閉
    end
    R->>R: 依規則正規化兩份記錄，比對
    R->>D: 寫回 rAthena 原本的角色資料
```

## 4. 主要模組與關鍵資料結構

### 4.1 `RoServer.Tooling`

| 類別 | 做什麼 |
| --- | --- |
| `CliArgs` | 讀 `--名稱 值`，也負責從目前資料夾往上找封包長度表等檔案 |
| `PacketFramer` | 把 TCP 的位元組切成一個個封包 |
| `McpJsonRpcClient` | 讀伺服器寫出的 MCP 資訊檔，用對應等級的 token 呼叫工具 |

`PacketFramer` 是最重要的一塊。TCP 沒有封包邊界，要先看前兩個位元組的編號，查長度表，不夠就等。它輸出三種 `Frame`：

| 種類 | 什麼時候 |
| --- | --- |
| `Packet` | 編號在長度表裡，切出完整的一個 |
| `Raw` | 沒有編號的位元組。只有 char server 開頭的 4 個位元組帳號編號 |
| `Unknown` | 編號查不到。後面全部切不開，整段交出去 |

遇到不認得的編號，proxy 要繼續轉送（`PassRest`），不能讓使用者斷線；機器人和劇本玩家要停下來報錯（`Throw`）。緩衝區是環狀的，從 64 KiB 長到最多 1 MiB，再多表示資料已經壞了，直接丟例外。

### 4.2 `ro_proxy`

| 檔案（`ro_server/tools/RoServer.Proxy/`） | 做什麼 |
| --- | --- |
| `Program.cs` | 開三個連接埠；每條連線兩個方向各一個轉送迴圈 |
| `AddressRewriter.cs` | 改寫伺服器告訴 client 的下一站位址 |
| `TraceFormat.cs` | 一個封包變成一行 JSON |
| `TraceCheck.cs` | 讀回記錄，檢查長度和解碼 |

為什麼要改寫位址：login 會告訴 client「char server 在某 IP 某連接埠」，char 也會告訴它 map 在哪裡。不改的話，client 登入完就直接連過去，後面都錄不到。要改的只有兩個封包：

| 封包 | 內容 | 改成 |
| --- | --- | --- |
| `AC_ACCEPT_LOGIN`（`0x0ac4`） | 從位移 64 開始，每台 char server 160 位元組，開頭是 IP 和連接埠 | 本機、監聽連接埠 + 1 |
| `HC_NOTIFY_ZONESVR`（`0x0ac5`） | IP 在位移 22，連接埠在 26 | 本機、監聽連接埠 + 2 |

記錄檔寫的是改寫**以前**的內容，也就是伺服器真正送的東西。每一行長這樣：

```json
{"t":1796956972642,"time":"…","conn":1,"server":"login","dir":"c2s","kind":"packet",
 "id":"0x0064","name":"CA_LOGIN","len":55,"table_len":55,"fields":{},"hex":"6400…"}
```

`fields` 是解碼後的欄位，只有 `protocol/packets.yaml` 定義過的封包才有。`hex` 永遠都有，以後補了定義，用 `decode` 重新解一次就好，不用重錄。

### 4.3 `ro_diff`

| 檔案（`ro_server/tools/RoServer.Diff/`） | 做什麼 |
| --- | --- |
| `Link.cs` | 一條連線。背景讀，封包放進佇列 |
| `Player.cs` | 一個角色：登入、進地圖、走路、說話、找附近的單位 |
| `Scenarios.cs` | `play` 的劇本 |
| `Economy.cs` | 兩個角色互相交易、存倉庫、擺攤、寄信 |
| `Crawl*.cs` | NPC 自動走訪 |
| `Walk.cs` | 照 JSON 走完一段任務 |
| `MapCells.cs` | 讀地圖的可走格，找 NPC 旁邊能站的位置 |

**劇本（`play`）。** `Player.SendAsync` 送出一個封包，然後收到指定的回應為止，中間收到的全部留著。每個劇本結尾都正常登出，讓伺服器存檔。`steps` 把劇本變成字串，要重現一個問題時不必改程式。

**自動走訪（`crawl`）。** 把對話當成一棵樹，用廣度優先走：

1. 傳送到 NPC 旁邊，點它。
2. 碰到選單時，先選「取消」走完這一次，再把「選第 1 項、第 2 項……」加進待走清單。
3. 數字輸入試 1、0、1000。文字輸入試腳本裡拿來比較的字串，再試空白。
4. 走過某條路看到新的對話，就再往下多探一點；看到的都一樣就不再深入。
5. 每條路開始前，把資料庫還原成同一份快照，前一條路的結果才不會影響下一條。

「看到的一不一樣」用對話內容算一個簽章來判斷。上限有好幾個（深度、每個 NPC 的路數、每段對話的輪數），有些 NPC 的選單會繞圈，沒有上限就走不完。

腳本常常先檢查職業、等級、任務變數才決定說什麼。`npc_seeds.py` 會讀腳本原始碼，找出這些條件，產生「先下這些 GM 指令再對話」的變化版。

**任務走查（`walk`）。** 自動走訪一次只看一個 NPC，走不完跨好幾個 NPC 的任務。走查檔寫好順序、每一步選什麼、要準備什麼道具、結束時職業和等級應該是多少。格式見 [235](../23-story/235-npc-quest-walkthrough-tests.md)。

**兩邊比對（Python）。**

| 腳本 | 比什麼 |
| --- | --- |
| `diff_run.py` | 六個固定劇本的封包 |
| `conformance.py` | 16 個小型測試 NPC：對話、選單、執行前後資料庫的變化 |
| `side_by_side.py` | 自己寫的一段 `steps`，兩邊各跑一次，挑幾種封包並排看 |

比對分兩級：

- **L1，會擋下合併**：以 client 送的每個封包為界切成一批。兩邊的 client 封包順序要相同，每一批裡伺服器回了哪些封包、各幾個也要相同，批次裡的先後不計。
- **L2，只列出來**：同一批、同一種封包，逐欄位比內容。角色編號這類一定不同的值，先換成代號。

哪些差異可以接受寫在 `protocol/diff_rules.yaml`，每條都要有原因：

| 規則 | 用途 |
| --- | --- |
| `ignore` | 只跟時間有關，例如 keep-alive |
| `ambient` | 路過的玩家和魔物。只留下跟自己或自己點過的單位有關的 |
| `aoi` | 進地圖時看到的 NPC，當成一個集合比 |
| `merge` | client 沒等回應就連送的封包，合成一批 |
| `count_free` | 次數看命中率，只比有沒有出現 |
| `optional` | 看亂數，可以只出現在一邊，例如掉寶 |
| `accepted` | 已知而且接受的不同 |

### 4.4 `ro_bot`

| 檔案（`ro_server/tools/RoServer.Bot/`） | 做什麼 |
| --- | --- |
| `Program.cs` | 控制各階段、印報告 |
| `Bot.cs` | 一個機器人：登入、沒角色就建一個、玩、斷線重連 |
| `Connection.cs` | 一條連線 |
| `Latency.cs` | 往返時間和各種計數 |
| `ServerMetrics.cs` | 透過 MCP 讀伺服器的地圖迴圈時間、記憶體、連線數 |

```mermaid
stateDiagram-v2
    [*] --> 進場: 每 50 ms 一個
    進場 --> 遊玩: 全部進場，或等滿 120 秒
    遊玩 --> 報告: 沒有要混亂
    遊玩 --> 混亂: 有設定混亂秒數
    混亂 --> 收拾: 時間到
    收拾 --> 報告: 全部回到遊戲，或時間到
    報告 --> [*]
```

- **遊玩**：每個機器人每秒做一件事。35% 打附近的魔物、50% 走路、15% 聊天，另外每 5 秒問一次伺服器時間。所有人的起始時間錯開，不會在同一刻一起動作。
- **往返時間**：送出請求時記下時間，收到對應的回應才算。進場階段不算進「遊玩」的統計，因為讀角色資料本來就比較久。
- **混亂**：三種情況。突然斷線；傳送到一半斷線；所有人同時斷線再重連。第三種最容易抓到存檔和登入搶先後的問題。
- **收拾**：混亂結束後每個機器人都要回得來，伺服器的連線清單也要剛好一人一筆，沒有殘留的角色。

單看 `ro_bot` 的結束碼，只知道有沒有掉線。要用數字判斷退步，由 `g6_load.py` 加上門檻：地圖迴圈 p95 最多 50 ms、p99 最多 100 ms，混亂前後強制回收記憶體後的使用量最多增加 10%。

## 5. 閘門怎麼組起來

`ro_server/tools/gate/gate.ps1` 把所有檢查變成一個指令。每一道閘門是一個函式，回傳 `PASS`、`FAIL` 或 `SKIP` 加一句原因。便宜的先跑，越早失敗越好。

| 閘門 | 檢查 | 用到的工具 | `-Quick` |
| --- | --- | --- | --- |
| `G0` | 封包產生檔是最新的 | `tools/datagen/gen_packets.py --check` | 跑 |
| `F10` | 沒有把 rAthena 的檔案複製進 `ro_server/` | `f10_check.py` | 跑 |
| `SEC` | 沒有寫死的密碼 | `secret_scan.py` | 跑 |
| `G2`、`G2-VEC`、`G2-ARCH`、`G2-API` | 建置，以及整合測試以外的測試。後三個是從同一次結果挑出來看 | `dotnet` | 跑 |
| `G-S1` | 所有 NPC 腳本能編譯，沒有缺指令 | `ro_server --script-check` | 跑 |
| `G-S2` | 位元組碼跟 rAthena 相同 | `RathenaDisassemblyTests` | 跑 |
| `G-S4` | 指令、地面技能、物品加成的測試涵蓋率 | `gs4_coverage.py` | 跑，不量分支 |
| `G-S3` | 單一指令在兩邊的結果相同 | `conformance.py` | 略過 |
| `G1` | C++ 建置和測試 | `cmake`、`ctest` | 略過 |
| `G3` | 整合測試 | `dotnet`、Docker | 略過 |
| `G4` | MCP 情境和無畫面連線 | `g4_mcp.py`、`ro_connect_test` | 略過 |
| `G5` | 六個劇本的封包比對 | `diff_run.py` | 略過 |
| `G6` | 50 個機器人的負載與混亂 | `g6_load.py`、`ro_bot` | 略過 |
| `G7` | 交易中當機七次，道具總數不變 | `crash_test.py`、`ro_diff economy` | 略過 |

共通的做法：

- **基準只能變好。** 目前的數字存在 `baseline.json`。沒做的指令數只能減少，涵蓋率只能增加。改善以後用 `-UpdateBaseline` 寫回，跟程式一起提交，別人看得到基準怎麼變。
- **例外要寫原因。** 掃描密碼時，開發用資料庫的密碼會被抓到。放行的項目記在同一個檔案，附理由。
- **各用各的連接埠和資料庫。** 平常開著的伺服器不用關。

| 誰 | 連接埠 | 資料庫 |
| --- | --- | --- |
| 平常的 `ro_server` | 7900、7121、7122 | `ro` |
| `G4` | 7970～7972 | `ro_diff` |
| `G5` | 7950～7952，proxy 7300、7310 起各三個 | `ro_diff` |
| `G6` | 7980～7982 | `ro_load` |
| `G7` | 7980～7982 | `ro_crash` |
| `G-S3` | 7960～7962；另開的 rAthena 16900、16121、15121 | `ro_diff` |

- **每次都留記錄。** 輸出在 `build/gate/logs/`，總結在 `build/gate/last-run.json`。

`G7` 的七次當機，五次是選好時間點的：`ro_diff economy` 先透過 MCP 的 `fault_inject db_kill` 設好，伺服器就在「資料已經寫進交易、還沒 COMMIT」的時候把自己關掉。另外兩次在隨機時間從外面關掉。重開後把兩個角色的背包、手推車、倉庫、信件附件加起來，數量要跟一開始完全一樣。

下面幾支花的時間長，沒有放進閘門，需要時手動跑：`npc_coverage.py`（走訪六個城鎮的 NPC）、`npc_placement_diff.py`（兩邊的 NPC 位置）、`npc_crawl_diff.py`（兩邊的對話）、`g6_rathena.py`（用同樣的負載測 rAthena，當作參考）、`m41_two_account.py` 和 `m43_side_by_side.py`（用真的 `ro_client`）。

## 6. 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 比對封包，不只比資料庫 | 玩家看到的就是封包。順序錯、少送一個，資料庫看不出來 |
| 用 proxy 錄，不在伺服器裡加記錄 | rAthena 不用改，兩邊用同一個方法錄，格式也相同 |
| 批次內不比先後 | 兩邊送出的時機不同，要求順序會產生一堆假警報 |
| 接受的差異寫成資料檔 | 看一個檔就知道放過了什麼、為什麼。寫在程式裡很快就沒有人記得 |
| 劇本玩家用 C# 寫，不用 `ro_client` 自動操作 | 不開視窗，跑得快；也不會把 client 的錯算在伺服器頭上 |
| 流程控制用 Python 和 PowerShell | 啟動程式、改資料庫、整理報告，用腳本比較短，改了也不用建置 |
| `ro_proxy`、`ro_diff`、`ro_bot` 分成三支 | 各自可以搭配別的工具，例如用 proxy 錄真的 client |
| 機器人自己建角色 | 事前只要一個建帳號的指令 |
| 當機測試選在 COMMIT 前一刻 | 隨機關掉很難剛好碰到最危險的時間點，選好位置每次都測得到 |

## 7. 從零做出來的步驟順序

| 順序 | 輸入 | 要做 | 驗證 |
| --- | --- | --- | --- |
| 1 | `RoServer.Protocol`、長度表 | `PacketFramer` | 隨機切開一串封包餵進去，出來的要一樣；很大的封包、環狀緩衝區繞回開頭、不認得的編號（`ToolingTests`） |
| 2 | 1、一台 rAthena | `ro_proxy`：轉送、改位址、寫記錄 | client 連 proxy 能從登入玩到登出；`ro_proxy check` 全部正確 |
| 3 | 2 錄到的記錄 | 存成 `ro_server/tests/golden/`，給伺服器的測試用 | 每個封包解碼再編碼，位元組相同 |
| 4 | 1 | `ro_diff` 的 `Link`、`Player`、`enter` 劇本 | 對 rAthena 登入、進地圖、登出 |
| 5 | 2、4 | `diff_run.py`：準備角色、錄兩邊、L1 比對 | 先拿 rAthena 跟 rAthena 比。同一台都比不過，表示規則還沒寫好 |
| 6 | 5 | 加 `walk`、`chat`、`npc_dialog`、`shop`、`attack_poring` | 每次發現的差異，不是修掉就是寫成規則 |
| 7 | 1 | `ro_bot` 的登入和遊玩，再加混亂 | 從 1 個、10 個、50 個慢慢加。每個都進得去、出得來 |
| 8 | 伺服器的 MCP | `ServerMetrics`、`g6_load.py` 的門檻 | 故意在地圖佇列裡睡 100 毫秒，閘門要變紅 |
| 9 | 4、`fault_inject` | `economy`、`crash_test.py` | 故意把交易拆成兩筆寫，測試要抓到道具變多 |
| 10 | 4、資料庫快照 | `crawl`、`walk`、`npc_coverage.py` | 走訪一個城鎮，看哪些腳本行沒走到 |
| 11 | 全部 | `gate.ps1`、`baseline.json` | 每道閘門都要親眼看它紅過一次 |

第 8、9、11 步的重點一樣：沒有失敗過的檢查，不知道它是不是真的在檢查。

## 8. 建置

跟伺服器同一個方案，一起建出來：

```powershell
dotnet build ro_server/RoServer.slnx -c Release      # 自己用
dotnet build ro_server/RoServer.slnx                 # 閘門預設用 Debug
```

| 項目 | 內容 |
| --- | --- |
| 產物 | `build/ro_server/bin/RoServer.{Bot,Diff,Proxy}/<組態>/net10.0/` |
| 引用 | 只有 `RoServer.Protocol` 和 `RoServer.Tooling`。不引用伺服器的任何專案，由架構測試把關 |
| 套件 | 沒有第三方 NuGet 套件 |
| 執行時要有 | .NET 10 Runtime、`protocol/packet_lengths_20260219.txt` |
| Python 腳本 | Python 3、PyYAML；要 Docker 的閘門另外需要 Docker Desktop |
| `gate.ps1` | PowerShell 7（`pwsh`） |

`ro_bot` 開了 server GC，幾百個機器人時比較不會被自己的記憶體回收拖慢，量到的時間才是伺服器的。

發佈成獨立執行檔的指令見 [102 §11](../../1-guide/102-ro-server-quickstart.md#11-發佈到別的資料夾或電腦)。

## 9. 命令列參數

| 程式 | 參考 |
| --- | --- |
| `ro_bot` | [109 §5](../../1-guide/109-server-command-line-reference.md#5-ro_bot) |
| `ro_diff` | [109 §6](../../1-guide/109-server-command-line-reference.md#6-ro_diff) |
| `ro_proxy` | [109 §7](../../1-guide/109-server-command-line-reference.md#7-ro_proxy) |
| `gate.ps1` 和 Python 腳本 | [109 §9](../../1-guide/109-server-command-line-reference.md#9-閘門gateps1) |

最常用的：

```powershell
pwsh ro_server/tools/gate/gate.ps1 -Quick                          # 提交前
python ro_server/tools/RoServer.Diff/diff_run.py --scenarios enter # 只比一個劇本
python ro_server/tools/gate/g6_load.py --bots 200                  # 加大負載
```

## 10. 怎麼驗證

工具自己也要測，不然結果不能信：

| 測試 | 檢查什麼 |
| --- | --- |
| `RoServer.Proxy.Tests`：`ProxyTests` | 位址改寫、記錄格式、錄好的記錄每個封包長度都對 |
| `RoServer.Proxy.Tests`：`ToolingTests` | 切封包、命令列、MCP 回應解析 |
| `RoServer.Integration.Tests`：`BotTests` | 機器人對真的伺服器登入、玩、斷線重連 |
| `RoServer.Architecture.Tests` | 工具沒有引用伺服器的專案 |

```powershell
dotnet test ro_server/tests/RoServer.Proxy.Tests
```

比對規則有沒有寫錯，用 `diff_run.py --compare-only <資料夾>` 對錄好的記錄重跑，不必再開伺服器。

## 11. 已知限制

- L1 看不出數值錯誤。封包種類和個數都對、傷害算錯時，只會出現在 L2 的清單，不會擋下來。數值靠單元測試。
- 固定劇本只有六個，涵蓋登入、走路、聊天、對話、商店、普攻。技能和大型系統要用 `side_by_side.py` 或整合測試。
- 自動走訪每次結果會差一點，因為腳本有亂數和計時器。涵蓋率的比較留了容許範圍。
- 資料庫快照還原不了只存在記憶體的東西，例如 NPC 變數和被腳本藏起來的 NPC。
- `ro_proxy` 只聽本機，也不處理加密過的封包編號。
- `diff_run.py` 和 `conformance.py` 共用資料庫 `ro_diff`，不能同時跑。`G4` 也用同一個。

[回開發索引](../README.md)
