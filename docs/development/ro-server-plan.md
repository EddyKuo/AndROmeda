# 自研 server 計畫（ro_server，C#）

> 2026-12-08 起草，狀態：**計畫，尚未動工**。依 2026-12-08 的討論定下方向：client 和 `ro_core` 維持 C++，server 改用 C#，封包改由一份規格表產生程式碼。第 9 節列出要你決定的事，確認後才開始寫程式。
> 「推論」指從程式碼或經驗推出、還沒驗證的結論。

## 1. 目標與不做的事

**目標**：寫一套自己的 RO server，讓現有的 `ro_client`、`ro_connect_test` 直接連上，之後可以自由加入新任務、新 NPC、新職業。內容（任務、對話）要好寫、可以測試，不再重蹈 rathena 自創腳本語言的覆轍。

**Stage 1 不做**：魔物、戰鬥、技能、物品、NPC 腳本、公會、隊伍。這些在第 8 節分期處理。

**不動的東西**：

- `upstream/rathena` 和 `server/` 底下的 rathena 環境照舊，兩套 server 並存，用不同的連接埠（§6）。
- `ro_client` 現有的封包程式（`ro_core/include/ro/protocol.hpp` 的 `encode_*`／`decode_*`，以及 `ro_client/src/ui/window_data.cpp` 這類直接用 offset 讀寫的程式）在這個計畫裡都不改寫（§3.3）。

## 2. 為什麼是 C#，不是 C++

| 考量 | 結論 |
| --- | --- |
| 重用 `ro_core` 的封包程式 | 幫助不大。`protocol.hpp` 只寫了 client 那一半：client 送出的封包只有 `encode_*`（例如 `encode_login`、`encode_map_enter`），收到的封包只有 `decode_*`（例如 `decode_login_accepted`）。server 要的是反方向，不論 C++ 或 C# 都得重寫 |
| 腳本與任務流程 | C# 的 `async/await` 本身就能寫「對話到一半暫停、等玩家回應」，編譯器會檢查型別和拼字。C++ 要另外嵌入 Lua 並寫綁定層 |
| 記憶體安全 | 玩家在等待對話或資料庫時斷線，C# 不會留下懸空指標；C++ 要自己管理生命週期（推論：這是 C++ server 最常見的當機來源之一） |
| 代價 | 封包定義要能同時供 C++ 和 C# 使用，所以要寫產生器（§3）；讀取 `.gat` 要在 C# 寫一份（§5.4） |

環境：這台電腦已經裝了 .NET SDK 9.0.315（`dotnet --list-sdks`）。建議改用 .NET 10 LTS，原因見 §9。

## 3. 封包規格表與產生器（Stage 0）

### 3.1 一份規格表

新增 `protocol/packets.yaml`，一個封包一筆，例如：

```yaml
- name: CA_LOGIN
  id: 0x0064
  dir: c2s            # c2s：client 送 server；s2c：server 送 client
  server: login       # login | char | map
  length: 55
  source: upstream/rathena/src/common/packets.hpp:119-126
  fields:
    - { name: version,  type: u32 }
    - { name: username, type: str, size: 24 }
    - { name: password, type: str, size: 24 }
    - { name: clienttype, type: u8 }
```

規格表要能表達這些情況：

- 固定長度的封包，以及在 offset 2 帶 `uint16` 總長度的變長封包。
- 重複的陣列項目，例如 `HC_ACCEPT_ENTER 0x006b` 是 27＋175n bytes。
- 固定長度的字串，例如名稱是 24 bytes，rathena 實際只送 23 bytes 加結尾 0（`NAME_LENGTH`）。
- 例外的位元組序：login／char 回給 client 的 IP 欄位用 `htonl()`，見 [封包基準](../research/server-research/m1b-packets-20260219.md) §1。
- 沒有封包 ID 的資料：char server 連線後先回 4 bytes 的 AID。

每一筆都要寫 `source`，填 rathena 的檔案和行號。封包號碼依記憶中的規則，以「編譯 packetdb＋shuffle 後的最終值」為準，舊表上的號碼常被後面的註冊覆蓋。

### 3.2 產生器

`tools/datagen/gen_packets.py` 讀 `protocol/packets.yaml`，輸出：

| 輸出 | 用途 |
| --- | --- |
| `ro_server/src/RoServer.Protocol/Packets.g.cs` | server 用的雙向讀寫程式，用 `Span<byte>` 和 `BinaryPrimitives` 實作 |
| `ro_core/tests/generated/packets_vectors.hpp` | C++ 測試用的範例封包 bytes（§3.3） |
| `protocol/vectors/*.bin` | 同一組範例封包，供 C# 測試讀取 |

產生的檔案跟 `skill_action_table.inc` 一樣提交進 git。CI 檢查「重新產生後沒有差異」，避免有人手改產生的檔案。

產生器的規模是推論：只處理基本欄位大約 200 行，加上變長、陣列、字串和例外位元組序，估計是幾百行再加測試。

### 3.3 一致性測試：client 不用改寫

client 現有的手寫程式不換掉，改用測試確保兩邊對同一個封包的理解相同：

1. 產生器依規格表輸出一組範例封包，例如欄位填上固定的測試值。
2. **C# 測試**：用 `Packets.g.cs` 編碼同樣的值，必須逐 byte 等於範例；再解碼回來，欄位必須相同。
3. **C++ 測試**：新增 `ro_core/tests/packets_consistency_test.cpp`，用現有的手寫 `decode_*` 解析 s2c 範例，欄位必須等於規格表的值。c2s 方向則用現有的 `encode_*` 編碼，必須等於範例 bytes。

這樣規格表一旦寫錯，或 client 的手寫程式跟規格表不一致，都會在 ctest 被抓到。之後要改 client 的某個系統時，再逐步換成產生的程式碼。

## 4. 目錄結構

依 [程式碼目錄結構](source-layout.md) 的規則：每個專案都有 `src/` 和 `tests/`，依用途分資料夾。C# 專案用 `.sln` 取代 `CMakeLists.txt`。

```text
protocol/
  packets.yaml                 封包規格表（唯一來源）
  vectors/                     產生的範例封包
ro_server/
  RoServer.sln
  src/
    RoServer.Protocol/         Packets.g.cs、封包分幀、讀寫工具
    RoServer.Host/             程式進入點、設定、三個連接埠的監聽
    RoServer.Login/            帳號驗證、登入 token
    RoServer.Char/             角色列表、建立、選擇
    RoServer.World/            地圖、玩家、移動、視野（AOI）、聊天
    RoServer.Data/             PostgreSQL 存取、資料表遷移
    RoServer.Content/          之後的任務、NPC（Stage 3 起）
  tests/
    RoServer.Tests/            單元測試、封包一致性測試、無網路的情境測試
  db/
    migrations/                依序編號的 SQL 遷移檔
tools/datagen/gen_packets.py   產生器
```

## 5. 架構

### 5.1 一個程式、三個連接埠

client 依序連 login → char → map，而 char 和 map 的位址由前一個 server 的封包告訴 client，見 [封包基準](../research/server-research/m1b-packets-20260219.md) §2。所以 server 不必像 rathena 拆成 3 支程式，可以在同一個程式裡監聽 3 個連接埠。登入 token 交接、切換地圖都在記憶體裡完成，不需要 rathena 的 server 間內部封包（推論：這可以少掉一整類跨程式狀態不一致的問題）。

### 5.2 執行緒模型

- 網路收發用 `System.IO.Pipelines`。每條連線讀進來的封包先拆成完整封包，再交給所屬的模組。
- **每張有玩家的地圖一個佇列**（`System.Threading.Channels`），由單一工作消費，所以同一張地圖內的狀態不需要上鎖。不同地圖由 .NET 執行緒池平行處理。
- 詳細的寫程式規則見 §5.3。
- 地圖每 50 ms 跑一次 tick。這個數字是起始值（推論），之後依實測調整。rathena 的計時器間隔見 [架構比較](../research/server-research/01-architecture-comparison.md)。
- 視野範圍：rathena 的 `AREA_SIZE` 來自 `battle_config.area_size`（`upstream/rathena/src/map/map.hpp:66`）。Stage 1 先用同一個預設值，用格子分區查詢鄰近玩家。

### 5.3 地圖執行緒規則

§5.2 的模型不用任何鎖，讀寫衝突靠「所有動作都排進同一個佇列、依序處理」來避免。下面這些規則寫程式時一律遵守，code review 也照這份檢查。

| # | 規則 | 原因 |
| --- | --- | --- |
| 1 | 地圖以外的執行緒（網路、資料庫、其他地圖）**不准直接讀寫地圖的資料**，只能把訊息丟進地圖的佇列 | 地圖資料同一時間只有一個執行緒在動，所以不需要鎖，也不會有讀寫鎖的搶鎖和寫入飢餓問題 |
| 2 | 在地圖裡 `await`（例如等資料庫）之後，continuation 必須排回這張地圖自己的佇列執行，不能留在執行緒池上。要寫自訂的 `TaskScheduler` 或 `SynchronizationContext`，Stage 1 就要做好並加測試 | 不然 `await` 之後的程式會在別的執行緒上改地圖資料，等於破壞規則 1 |
| 3 | **`await` 回來之後一定要重新確認狀態**再改資料：玩家還在這張地圖、還活著、還連線中、道具和金錢還夠 | `await` 等待期間地圖照常在跑，玩家可能已經離開、死亡或斷線 |
| 4 | 不屬於任何一張地圖的共用資源，例如公會倉庫、郵件、拍賣、隊伍資料，各自有一個 actor（同樣是一個佇列加單一執行緒），地圖只能用訊息存取 | 不同地圖上的成員可能同時存取，不能讓地圖直接修改 |
| 5 | 玩家過圖時轉移擁有權：原地圖移除玩家，把資料打包成訊息交給新地圖，新地圖收到後才放進去。任何時刻只有一個 actor 擁有這名玩家 | 避免過圖的時間差造成道具複製 |
| 6 | 在記憶體裡轉移擁有權擋不住當機。交易、倉庫存取、購買這類動作，雙方的變更要放在**同一筆資料庫交易**裡寫入，寫入成功才回封包給 client（§5.5） | 例如交易時一邊已經存檔、另一邊還沒存，server 就當機，會造成複製或遺失 |
| 7 | 玩家離開地圖（傳送、斷線、死亡回城）時，取消他在這張地圖上的 NPC 對話 coroutine，不跟著玩家帶到新地圖 | 對話 coroutine 依附在原地圖的 NPC 和佇列上，搬過去會違反規則 1 |
| 8 | 地圖以外要讀資料時（Web API 的線上名單、GM 查玩家狀態），讀每個 tick 結束時發布的**唯讀快照**，或是用訊息去問地圖 | 一樣是規則 1，只是讀取也不例外 |
| 9 | 沒有玩家的地圖不停止，改成低頻率執行：魔物重生計時、NPC 的 `OnTimer` 和定時事件照常要跑 | rathena 也是這樣：玩家附近的魔物用每 100 ms 的 `mob_ai_hard`，其他魔物用每 1000 ms 的 `mob_ai_lazy`（`upstream/rathena/src/map/mob.cpp:7363-7364`、`mob.hpp:35` 的 `MIN_MOBTHINKTIME`） |
| 10 | 單張地圖人很多時，先**實測 tick 時間**再決定要不要優化。真的超出預算時，把魔物尋路改成「平行算路徑、單一執行緒套用結果」的兩階段 tick：平行階段只讀地圖格子，每隻魔物寫自己的結果欄位，全部算完才進入套用階段 | 尋路只看格子能不能走、不看其他單位，所以是純讀取，可以平行算。Stage 1 到 Stage 3 都不做。另外，人多時的負擔主要來自廣播封包（N 個人要互相通知，大約 N² 筆），不只是邏輯計算（推論，要實測） |

### 5.4 地圖資料

server 只需要每張地圖的可行走格（`.gat`），不需要畫面資源。做法是離線從 GRF 解出 `.gat`，用現有的 `ro_grf_tool extract ARCHIVE.grf VIRTUAL_PATH OUTPUT`（`tools/src/grf_tool.cpp:17-23`）存到 `build/server-data/maps/`，C# 只寫一個 `.gat` 讀取器（推論：約兩百行）。這樣不必在 C# 重寫 GRF 解壓和解密。

`.gat` 格式以 `ro_core/include/ro/gat.hpp` 為準，C# 版的測試要跟 C++ 版讀同一張地圖、比對每一格的結果。

### 5.5 資料庫：PostgreSQL

- 用 Docker 另開一個 PostgreSQL 容器，compose 檔放 `ro_server/docker-compose.yml`，不動 `server/docker-compose.yml` 的 rathena 設定。
- Stage 1 只需要兩張表：
  - `accounts`：帳號、密碼雜湊（argon2id 或 bcrypt）、性別、建立時間。
  - `characters`：角色、所屬帳號、欄位、職業、外觀、地圖與座標。
- 移動不即時寫入資料庫：座標存在記憶體，在登出、切換地圖、定期存檔時才寫入（推論：rathena 也是記憶體優先，見 [rathena 資料庫](../research/servers/rathena/database.md)）。
- 注意：RO 協定的 `CA_LOGIN 0x0064` 是明文送出密碼。這是協定本身的限制，Stage 1 只在 127.0.0.1 上跑；要對外開放前得另外處理。

### 5.6 內容（Stage 3 起，先定介面）

- 傳點、刷怪、商店這類純資料放 YAML，啟動時驗證格式。
- 任務定義成有名字的狀態（例如 `accepted → exam_passed → done`），由引擎保存狀態並檢查狀態轉移。
- NPC 對話用 C# `async` 方法寫。玩家斷線、按取消，或離 NPC 太遠時，用 `CancellationToken` 自動中止。
- 給道具、扣錢這類動作只能透過引擎 API，並以交易方式整批成功或整批失敗。
- 每個任務都要有不連網路也能跑的情境測試。

## 6. 連接埠與設定

rathena 用 127.0.0.1 的 6900／6121／5121（`server/docker-compose.yml:35-38`）。ro_server 用另一組連接埠，兩邊可以同時開：

| 用途 | rathena | ro_server（暫定） |
| --- | --- | --- |
| login | 6900 | 7900 |
| char | 6121 | 7121 |
| map | 5121 | 7122 |

client 只需要指定 login 的連接埠（`ro_client --online --port 7900`，見 `ro_client/src/app/client_options.cpp:154`；`ro_connect_test --port 7900`）。char 和 map 的位址由 server 在封包裡告訴 client。

## 7. Stage 1 範圍與驗收

### 7.1 要支援的流程

連線流程和封包依 [封包基準](../research/server-research/m1b-packets-20260219.md) §2。

| 步驟 | 封包（ID 取自封包基準與 `ro_core/include/ro/protocol.hpp`） |
| --- | --- |
| 登入 | `CA_LOGIN 0x0064` → `AC_ACCEPT_LOGIN 0x0ac4`；失敗回 `AC_REFUSE_LOGIN 0x083e` |
| 角色列表 | `CH_ENTER 0x0065` → 4 bytes AID、`HC_ACCEPT_ENTER2 0x082d`、`HC_ACCEPT_ENTER 0x006b`、`HC_CHARLIST_NOTIFY 0x09a0`、`HC_BLOCK_CHARACTER 0x020d`、`HC_SECOND_PASSWD_LOGIN 0x08b9`（pincode 關閉） |
| 建立角色 | client 已有建立流程（`ro_client/src/login/login_screen.cpp:721`），封包 ID 和格式寫規格表時再依 rathena 查證 |
| 選角 | `CH_SELECT_CHAR 0x0066` → `HC_NOTIFY_ZONESVR 0x0ac5` |
| 進入地圖 | `CZ_ENTER2 0x0436` → `ZC_AID 0x0283`、`ZC_EXTEND_BODYITEM_SIZE 0x0b18`、`ZC_ACCEPT_ENTER 0x02eb`；`CZ_NOTIFY_ACTORINIT 0x007d` 之後送角色狀態 |
| 時間同步、心跳 | `CZ_REQUEST_TIME2 0x0360` → `ZC_NOTIFY_TIME 0x007f`；char 的 `PING 0x0187` |
| 移動 | `CZ_REQUEST_MOVE 0x035f` → 自己收 `ZC_NOTIFY_PLAYERMOVE 0x0087`，旁人收 `ZC_NOTIFY_MOVEENTRY 0x09fd`（`upstream/rathena/src/map/clif.cpp:2087` 的 `clif_move` 送給周圍） |
| 看見其他玩家 | 進入視野時送 `ZC_NOTIFY_STANDENTRY 0x09ff`，離開時送 `ZC_NOTIFY_VANISH 0x0080` |
| 聊天 | `CZ_REQUEST_CHAT 0x00f3` → 自己收 `ZC_NOTIFY_PLAYERCHAT 0x008e`，旁人收 `ZC_NOTIFY_CHAT 0x008d` |

進入地圖後，client 至少還需要哪些狀態封包才能正常顯示（例如能力值、HP/SP、技能列表），要先用 `ro_client` 連 rathena 錄下封包清單再決定。這是 Stage 1 的第一個調查項目。

### 7.2 驗收方式

| 檢查 | 方法 | 通過條件 |
| --- | --- | --- |
| 封包一致性 | ctest 的 `packets_consistency_test`，以及 `dotnet test` | 全部通過 |
| 無網路情境測試 | `dotnet test`：模擬兩名玩家登入、走路、互相聊天 | 全部通過 |
| 無畫面連線 | `ro_connect_test --port 7900 --user ... --password ...` | 跑完 login → char → map，連線保持到設定的時間 |
| 實機 | 兩個 `ro_client --online --port 7900` 同時登入同一張地圖，用 MCP 控制介面（`tools/mcp/`）讓其中一個走路、說話 | 另一個 client 看得到對方移動和聊天文字；截圖確認 |
| 不影響 rathena | 同時開著 rathena | rathena 照常可以連 |

## 8. 之後的分期（只列方向）

| 階段 | 內容 |
| --- | --- |
| Stage 2 | 魔物生成與 AI、普通攻擊、傷害、死亡與復活、掉落與撿取。靜態資料的來源要先決定（§9 第 4 點） |
| Stage 3 | NPC 對話與任務（§5.6）、傳點、商店、倉庫、交易 |
| Stage 4 | 技能、狀態、裝備詞綴，從初心者和一轉開始 |

## 9. 動工前要你決定的事

1. **.NET 版本**：建議 .NET 10 LTS。這台電腦目前只裝了 9.0.315，依 Microsoft 的支援政策，.NET 9 應該已在 2026-11 結束支援（未查證，安裝前再確認）。
2. **連接埠**：§6 的 7900／7121／7122 是否可以。
3. **測試帳號**：ro_server 的資料庫是新的，跟 rathena 分開。是否照 rathena 的測試帳號名稱建立（例如 `skilltest1`），方便沿用現有的測試腳本。
4. **遊戲資料的來源**：Stage 2 開始需要物品、魔物、技能資料。自己研究用的話，可以直接讀 `upstream/rathena/db/re/*.yml`；如果之後要公開發行，這些資料受 GPL-3 授權，數值和內容又來自 Gravity，必須換成自己的資料。這會影響資料表要怎麼設計，最好在 Stage 2 之前決定。
5. **計畫是否照 §4 的目錄放**：`protocol/` 和 `ro_server/` 放在 repo 根目錄。

## 10. 風險

| 風險 | 對策 |
| --- | --- |
| 進入地圖後 client 需要的封包比預期多，畫面不正常 | Stage 1 一開始先錄下 rathena 實際送出的封包清單（§7.1） |
| 規格表跟 rathena 的號碼不一致（同一號碼被後面的註冊覆蓋） | 每筆封包都填 `source`；號碼和長度以編譯 packetdb＋shuffle 的最終值為準，並用一致性測試對照 client |
| 跟 rathena 搶連接埠 | 用不同的連接埠（§6） |
| `await` 之後的程式沒有回到地圖的佇列，或沒有重新確認狀態，造成難以重現的競態錯誤 | §5.3 規則 2、3 在 Stage 1 先做好自訂排程器，並寫測試：故意在 `await` 期間讓玩家離開地圖，確認後續動作被擋下 |
| 產生器比預期複雜 | 先只支援 Stage 1 用到的欄位型別，遇到新型別再擴充 |

## 11. 參考專案

其他 RO server 專案的授權、狀態和可參考的部分，見 [參考資料 §4.1](../research/references.md)。重點：rust-ro 是 MIT，可以移植並註明出處（封包產生器、錄封包的代理程式）；pAthena 是 GPL-3.0，只看設計、不複製程式碼。
