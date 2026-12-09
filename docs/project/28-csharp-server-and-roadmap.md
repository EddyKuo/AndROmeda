# 28 自研 C# 後端伺服器選型、架構與後續擴充規劃

日期：2026-12-08（2026-12-09 同步新目錄結構與 HD 材質包進度）

關聯文件：[10 實作規格書](10-implementation-prd.md) · [17 客戶端系統清單](17-client-systems.md) · [自研 server 實作計畫](../development/ro-server-plan.md) · [26 Blender 3D 地圖管線](26-blender-3d-map-pipeline.md) · [27 HD-2D 視覺與動態鏡頭](27-hd2d-camera-and-postprocess.md) · [HD 材質包實作與報告](../development/hd-texture-pack.md) · [版本矩陣](version-matrix.md) · [M1B 封包表](../research/server-research/m1b-packets-20260219.md)

---

## 1. 架構決策摘要

本專案下一階段決定**以純 C#（.NET 9 / 10）搭配 PostgreSQL 從頭自研現代 RO 後端伺服器**，逐步取代目前僅供測試用的 Docker `rAthena`＋`MariaDB` 組合；前端則**保留現有跨平台 C++20 程式碼庫（`ro_core`、`ro_studio`、`ro_client`）**，前後端透過 `PACKETVER 20260219` TCP 與 HTTP 協定對接。

這項切分基於兩項實測事實（2026-12-08 本機 macOS Apple Silicon `arm64-apple-darwin25.5.0` 實測）：

1. **現有 C++20 前端已完成且跨平台建置通過**：補上根目錄 `CMakeLists.txt` 的 `BUNDLE DESTINATION .` 與 `ro_client/src/windows/cart_windows.cpp` 的 POSIX `localtime_r` 分支後，在 macOS（Apple Clang 21.0、CMake 4.3.4、Homebrew `sdl3 3.4.18`／`qt 6.12.0`／`nlohmann-json 3.12.0`）全開 534 個建置目標一次編譯連結成功，59 / 59 項 `ctest` 單元測試全過，能直接安裝出 `dist/ro_client`、`dist/ro_studio.app` 與全部 CLI 工具。
2. **前端規模已大，重寫成 C# 沒有必要**：現有 C++20 程式碼行數（`wc -l`）見下表。雖然 `ro_client` 的底層相依（SDL3、47 個 OpenGL 3.3 Core 函式、`stb_truetype`、`dr_mp3` 與自繪 UI）在 C# 都有 1:1 對應套件（`SDL3-CS`、`Silk.NET.OpenGL`、`StbTrueTypeSharp`、`NLayer`），架構與 `#version 330 core` GLSL Shader 不用改，但把近 9.6 萬行 C++ 逐檔翻成 C# 仍得處理值語意深拷貝、主執行緒 `IDisposable` 釋放 OpenGL 資源與繪圖熱路徑零 GC 配置等細節。Client 與 Server 本來就只靠網路封包溝通，保留現有 C++ 前端、只在 C# 寫 Server 需要的輕量核心（`.gat` 行走格、封包結構、YAML 載入，估約 1,500～2,500 行，推論）可省下重工，並直接拿現有的 `ro_connect_test` 與 `ro_client` 驗收新伺服器。

| 現有模組 | 路徑 | 實測行數（含測試） | 後續安排 |
| --- | --- | --- | --- |
| `ro_core` | `ro_core/include/`、`ro_core/src/`、`ro_core/tests/` | 12,630 行 | 保留 C++20 供 `ro_client` 與 `ro_studio` 使用 |
| `ro_studio` | `ro_studio/src/` | 1,719 行 | 保留 Qt 6 版本（若未來另做獨立 C# 工具可採 Avalonia UI + SkiaSharp） |
| `ro_client` | `ro_client/src/`（367 檔 75,116 行）、`ro_client/tests/`（6,765 行） | 81,881 行 | 保留 C++20 + SDL3 + OpenGL 3.3 版本作為正式遊戲與測試客戶端 |
| 新自研 Server | 規劃新增（如 `ro_server/`） | 待建 | **純 C#（.NET 9 / 10）＋ PostgreSQL** |

---

## 2. 資料庫選型：為何捨棄 MariaDB 改用 PostgreSQL

### 2.1 既有模擬器綁死 MySQL／MariaDB 的原因（原始碼查證）

本專案 `server/docker-compose.yml` 先前選用 `mariadb:11`，是因為上游 `rAthena` 與 `Hercules` 直接綁定 MySQL C API 與方言：

- **底層 C API 寫死**：`upstream/rathena/src/common/sql.hpp`（第 14 行）與 `upstream/Hercules/src/common/sql.cpp`（第 23 行）直接 `#include <mysql.h>`，未提供 `libpq` 或通用 DB 抽象層。
- **Schema 與查詢方言耦合**：`upstream/rathena/sql-files/main.sql` 大量使用 PostgreSQL 不支援的 `int unsigned`、反引號識別字（如保留字 `` `char` ``）、`AUTO_INCREMENT`、`enum` 與 `ENGINE=MyISAM`；掃描 `upstream/rathena/src/` 共有 353 處 `Sql_Query`／`SqlStmt_Prepare`，其中至少 25 處使用 `REPLACE INTO`、`ON DUPLICATE KEY UPDATE`、`INSERT DELAYED` 等 MySQL 專屬語法。在 `rAthena` 上硬改支援 PostgreSQL 等同自行維護大型 fork，不符 `upstream/` 唯讀原則。

### 2.2 RO 伺服器的真實資料庫負載與新架構分工

在 RO 伺服器中，靜態遊戲資料（近 3 萬筆物品、魔物、技能、地圖格）於啟動時即讀入記憶體（見 [rAthena 資料庫筆記](../research/servers/rathena/database.md)），移動、尋路與戰鬥算傷期間為 **0 次 SQL 查詢**。舊模擬器的資料庫延遲主因並非 SQL 引擎吞吐量，而是**單執行緒主迴圈同步阻塞呼叫 SQL**，一旦磁碟 `fsync` 抖動便卡住全服地圖（推論；這也是 `main.sql` 與 `sql.hpp` 早期預設留用 `MyISAM` 的歷史背景）。

自研伺服器改採非同步 I/O 後，各候選儲存方案的比較與定位如下（效能與適用邊界屬推論）：

| 儲存方案 | 優勢 | 限制與適用場景 | 在新架構的定位 |
| --- | --- | --- | --- |
| **PostgreSQL 17+** | 嚴格 ACID、標準 SQL、支援 `JSONB`／`UNNEST` 批次 Upsert／`COPY` 串流／分區表；C# `Npgsql` 原生支援二進位協定與管線化批次查詢 | 需獨立容器或服務程序 | **定案主資料庫**：儲存帳號、角色、背包、倉庫、公會、郵件、拍賣與任務狀態 |
| **SQLite（WAL 模式）** | In-Process 零網路往返，單機 NVMe 讀取微秒級，零容器依賴 | 同一時間僅單一 Writer，不適合未來多機水平擴充 | 選配：僅供單機離線測試或靜態資源封裝，不作線上主庫 |
| **Valkey / DragonflyDB** | 多執行緒／記憶體內極低延遲 KV 與排行榜（Sorted Set） | 單機模組化單體下，C# 自身記憶體字典更快，無須多過一層 TCP | 選配：未來拆成多機叢集時才引入管理跨節點 Session 與 `AuthToken` |
| **TimescaleDB / ClickHouse** | 大量附加型日誌（`picklog`、`zenylog`、`chatlog`）高壓縮與毫秒級聚合分析，不搶主庫 IOPS | ClickHouse 需額外維運一套列式 DB | 選配：初期用 PostgreSQL 按月分區表（或 TimescaleDB 擴充），後期大流量再分流 ClickHouse |
| **分散式 NewSQL**（CockroachDB 等） | 多節點多寫高可用 | Raft 共識使單筆交易延遲（數 ms）高於單機 PostgreSQL（`< 0.5 ms`） | 不採用：對單區 RO 伺服器屬過度設計 |

### 2.3 PostgreSQL 寫入分級與 Schema 原則（推論）

1. **高頻狀態走 Write-Behind（主迴圈 0 阻塞）**：角色座標、HP／SP、打怪經驗值僅在記憶體標記 dirty，由背景 DB Worker 每數秒以 `Npgsql` 搭配 `UNNEST(...)` 批次 Upsert 寫入。
2. **關鍵資產走協程 ACID Transaction**：玩家間交易、露天商店買賣、倉庫存取、郵件領取與精煉，透過 C# `await` 等待 PostgreSQL Transaction commit 成功後才回傳封包；等待期間僅暫停該玩家協程，不阻塞地圖 20 ms Tick。
3. **正規化核心欄位 ＋ `JSONB` 彈性欄位**：帳號、角色、物品 `unique_id` 維持嚴格正規化與 `CHECK (amount >= 0)` 約束（取代 MySQL `UNSIGNED`）；零碎的角色／帳號腳本變數（`rAthena` 拆成 `char_reg_num`、`acc_reg_str` 等 6 張表）與裝備隨機詞綴（`randomopt`）收斂至 `JSONB` 欄位，減少登入載入時的跨表查詢。

---

## 3. 後端語言評估與純 C# 伺服器架構

### 3.1 候選後端語言並列比較

以下彙整討論評估過的各語言方案（本機實測已裝 Apple Clang 21.0 與 Python `3.15.2`；`.NET SDK` 待以 `brew install dotnet-sdk` 安裝；效能取捨屬推論）：

| 語言方案 | 核心優勢 | 主要取捨 |
| --- | --- | --- |
| **純 C#（.NET 9 / 10）**（**定案**） | 單一語言同時勝任底層零配置封包／20 ms 地圖 Tick 與上層業務邏輯；免外嵌 Lua，直接以強型別 `async/await` 撰寫並透過 Roslyn 熱重載 NPC 腳本；`Npgsql` 與 `System.IO.Pipelines` 效能頂尖 | 需在 C# 端依規格實作一份 `.gat` 與封包結構；20 ms 熱路徑需遵守 `struct`／`Span<T>`／`ArrayPool` 低 GC 紀律 |
| **C++20 / C++23** | 極限單核效能最高，可直接 `#include` 共用現有 `ro_core` 的 `gat.hpp`、`grf.hpp`、`protocol.hpp` | 撰寫數萬行組隊／公會／商城／信件業務碼成本高，通常仍須外嵌 Lua 處理數千個 NPC 腳本 |
| **Rust（`tokio` + `sqlx`）** | 編譯期杜絕封包越界與多執行緒 Data Race，非同步與 PostgreSQL 生態極成熟 | 無法直接共用 C++ `ro_core`，且大量遊戲狀態雙向互動在借用檢查器下的開發迭代較慢，仍建議外嵌腳本 |
| **Go（`pgx`）** | Goroutine 天然適合地圖 Actor 與同步感 NPC 對話，編譯秒級、`pgx` 驅動極強 | 二進位緊湊封包控制力與實值記憶體佈局不如 C# `Span<byte>`／`MemoryMarshal` 與 C++／Rust |
| **Python 3.15 + `nanobind` 綁定 C++ `ro_core`** | 上層業務與 `async` NPC 腳本開發最快（搭配 `uvloop` + `asyncpg` + `msgspec`），尋路／封包／AOI 熱路徑下沉回現有 C++ `ro_core` | 純 Python 不適合直接跑千隻魔物 A* 尋路與高密度 AOI 扇出；混合架構需維護跨語言綁定邊界 |
| **Zig / Elixir** | Zig 無隱藏配置且易綁 C；Elixir BEAM Actor 容錯極強 | Zig 尚未 1.0、資料庫生態較淺；Elixir 密集數值尋路較慢，仍需搭 Rust／C++ NIF |

### 3.2 純 C# 後端四大核心設計

1. **單一 Binary 模組化單體（Modular Monolith）**：
   - 雖然 RO 客戶端協定要求依序連線 Login（`6900`）→ Char（`6121`）→ Map（`5121`）與 HTTP Web API（`8888`，見 [架構對照](../research/server-research/01-architecture-comparison.md)），但伺服器端無須沿用 `rAthena` 拆成 4 個 OS Process 的舊設計。
   - 在單一 .NET 程序內同時監聽這 4 個 Port（TCP 採 `System.IO.Pipelines`／Kestrel Transport，`8888` 採 ASP.NET Core Minimal API）：登入憑證交接、過圖、倉庫與交易鎖定直接在記憶體內原子完成，徹底省去 `chrif`／`intif` 內部網路封包，也消滅跨程序時間差洗道具漏洞。內部維持清晰模組介面，保留日後拆分多機 Map 節點的彈性。
2. **鎖定單一現代 `PACKETVER 20260219`**：
   - 不支援歷史舊版 `Ragexe`，直接對齊本專案 `ro_client` 已實測的 `PACKETVER 20260219`（見 [M1B 封包表](../research/server-research/m1b-packets-20260219.md)），省去 `rAthena` `clif.cpp`（25,898 行）裡累積 20 年的版本條件巨集。
   - 可寫一支 Python／C# 封包程式碼產生器，從同一份封包結構定義表同步驗證或產出 C# `record struct` 讀寫碼（`BinaryPrimitives`／`MemoryMarshal`）。
3. **每張地圖一個 Actor（`System.Threading.Channels`）＋ 20 ms 固定 Tick**：
   - 每張有玩家活動的地圖建立一個獨立 `Channel<MapCommand>` 迴圈：**同一張地圖內單執行緒無鎖執行**（移動、放招、掉落不搶鎖、行為可重現），**不同地圖由 .NET Work-Stealing `ThreadPool` 自動平行分散到所有 CPU 核心**。
   - 計時器採官方 Aegis 推測基準的 **20 ms 固定 Tick**（見 [模擬器與 Aegis 差距](../research/server-research/02-emulator-vs-aegis.md)），搭配 **16×16 格 Spatial Grid** 做 AOI 視野廣播（只掃描周圍 9 宮格區塊連線，不做全圖掃描）。
4. **直接重用現有靜態資料庫**：
   - 不自行重造近 3 萬筆遊戲資料，啟動時直接解析 `upstream/rathena/db/re/*.yml`（如 `item_db.yml`、`mob_db.yml`、`skill_db.yml`、`quest_db.yml`）與 `assets/twro/*.grf` 內的 `.gat` 高度／行走格，轉為唯讀連續記憶體陣列供 `O(1)` 查表。

---

## 4. 腳本引擎、任務流程與真實開發難度拆解

### 4.1 伺服器子系統真實難度排行

實測統計 `upstream/rathena/src/map/*.cpp` 各模組規模，自研 Server 的兩大工程挑戰性質完全不同：

| 難度面向 | `rAthena` 對應模組與實測規模 | 複雜度來源 | C# 自研拆解策略（推論） |
| --- | --- | --- | --- |
| **邏輯最深（第 1 難關）**：戰鬥、技能特例、狀態與裝備詞綴 | `status.cpp`（16,511 行）＋ `skill.cpp`（16,344 行）＋ `pc.cpp`（16,173 行）＋ `battle.cpp`（9,230 行）≈ **58,258 行** | 1,635 個技能含大量獨立機制（地面火牆／陷阱、擊退、合奏、連技時間窗、障壁抵銷）；穿脫裝備與近千種 `SC_*` 狀態需按固定順序重算數百種 `bonus`／`autobonus` | **詞綴資料化 ＋ 技能按世代分期**：將 `item_db.yml` 中 95% 固定 `bonus` 離線解析為結構化 Modifier 陣列，不進腳本引擎；技能依「一轉（~60 招）→ 二轉（~250 招）→ 三／四轉」分階段實作 |
| **體量最大（第 2 難關）**：NPC 腳本與任務內容 | `script.cpp`（**28,660 行**，676 個 `BUILDIN`）＋ `upstream/rathena/npc/`（**1,138 個 `.txt` 檔**，約 29 MB） | 檔案數量龐大，且舊語法將刷怪、傳點、商店與劇情程式全混在 `%TAB%` 分隔文字檔中（見 [rAthena 腳本筆記](../research/servers/rathena/scripting.md)） | **靜態宣告抽離 ＋ 核心 API 優先**：先用轉檔工具把 `warps`、`mobs`、`shops`、`mapflag` 100% 自動轉成純 YAML；互動指令先實作涵蓋八成任務的最常用 ~50 個 API |

### 4.2 RO 對話協程與雙軌制任務原理（原始碼查證）

1. **封包驅動的對話暫停／喚醒**：
   玩家點 NPC 送出 `CZ_CONTACTNPC`（`0x0090`）→ Server 送出 `mes` 文字（`0x00b4`）與立繪 `cutin`（`0x01b3`）→ 遇到 `next`（送 `0x00b5`）、`select`（送 `0x00b7`）或 `input`（送 `0x0142`／`0x01d4`）時，腳本狀態立刻暫停並讓出執行緒 → 待玩家送回 `0x00b9`（下一步）或 `0x00b8`（選單索引，`0xff` 為取消）才從斷點恢復（見 [工具使用說明](../guides/12-tools-usage.md) §4.1）。
2. **雙軌制任務狀態**：
   - **角色／帳號變數狀態機**：透過永久變數記錄長篇劇情走到第幾階段，跨多個 NPC 與 `OnTouch:` 區域觸發切換對話分支。
   - **Quest Log 任務日誌系統**：由 `upstream/rathena/db/re/quest_db.yml` 定義討伐目標（指定魔物 ID、種族、屬性、地圖、等級範圍）、任務專屬掉落（`Drops`）與冷卻期限（`TimeLimit`）。腳本呼叫 `setquest` 接取後，魔物死亡時由戰鬥引擎自動比對累加計數並推播封包更新客戶端 `Alt+U` 任務視窗（對應 `ro_client/src/windows/quest_window.cpp`）；回報完成時移除討伐任務並掛上冷卻計時任務（`PLAYTIME`，見 `upstream/rathena/npc/re/quests/eden/eden_121_130.txt`）。

### 4.3 C# 原生協程腳本設計（推論）

在 C# Server 中**不需自建 Bytecode VM**，直接利用 C# 編譯器原生的 `async Task` 狀態機即可表達所有 NPC 互動：

- 每個進行中的 NPC 對話對應一個輕量 `NpcContext` 與 `CancellationToken`（當玩家斷線、送出 `0xff` 取消、逾時未回應或走離 NPC 超過 15 格時自動觸發取消並清理狀態）。
- 開發期可透過 Roslyn／可卸載 `AssemblyLoadContext` 支援熱重載（Hot-Reload）NPC 腳本；若需批次沿用官方城鎮與伊甸園任務，可編寫離線轉譯器（參考 `tools/twro_text/extract_npc_text.py` 的解析基礎）將 eAthena 腳本轉譯為 C# 類別。

---

## 5. 後續擴充：新遊戲內容與點陣素材高清化（HD-2D）

### 5.1 自研 Client ＋ 自研 Server 的內容自由度

由於 `ro_client` 與新 C# Server 皆不依賴閉源官方 `Ragexe`，專案可隨時突破傳統 RO 限制：

- **新任務、新 NPC、新魔物、新裝備**：邏輯在 C# Server 實作；客戶端資源無須重新打包 `.grf`，直接利用 `ro_core` 既有的本地資料夾覆蓋掛載（`files.mount_directory`，見 `ro_client/src/app/client_run.cpp`）加上 `appearance_db.json` 與 `quest_db.tsv` 擴充即可生效。
- **新玩法與新介面**：可自由新增自訂封包、WASD 移動／翻滾機制、新能力值維度、以 `ro_client/src/ui/ui_panel.cpp` 自繪全新系統視窗，並以 `ro_client/src/effects/fx_procedural.cpp` 撰寫全新 Shader／程序化技能特效。
- **全新職業**：程式端註冊新職業 ID（Server 職業表、`ro_client/src/locale/job_titles.cpp`、技能樹與 `appearance_db.json`）極快；主要工作量在於男女身體各動作 × 8 方向的 2D 紙娃娃美術與脖子錨點（原型期可先共用身體搭配專屬 `.pal` 調色盤，正式製作可用 Blender 3D 角色渲染輸出 8 方向像素序列）。
- **公開發行的著作權邊界**：本機研究可直接掛載 `assets/twro/*.grf`；若未來當作獨立新遊戲公開散佈或商業發行，程式與紙娃娃機制都是自有資產，但不能打包散佈 Gravity 的 `.grf` 美術與音樂，須換成原創或委託製作的素材（詳見 [素材授權研究](../research/foundations/04-new-game-assets-legal.md)）。

### 5.2 點陣素材高清化路線與經典重製對照

對照業界經典老遊戲重製架構，RO 因具備「3D 地圖網格（`GND`／`RSM`）＋ 2D 紙娃娃立牌（`SPR`／`ACT`）」的 2.5D 特性，最適合採取混合式 **HD-2D** 路線，而非《Diablo II: Resurrected》那種將所有角色重建模的全 3D 套殼方案（全 3D 化美術成本極高且易失去 RO 2D 紙娃娃風格）：

| 重製流派 | 代表案例 | 核心做法 | 對本專案的取捨與應用 |
| --- | --- | --- | --- |
| **雙引擎全 3D 套殼** | 《Diablo II: Resurrected》 | 底層跑原版 25 fps 2D 邏輯，上層同步渲染全新 3D PBR 模型與骨骼動畫，支援一鍵切換新舊畫面 | 「一鍵切換原味／高清」值得借鏡；但全角色與魔物 3D 重建模成本過高，不作為首選 |
| **離線 AI 超解析度貼圖重製** | 《FF7／FF9》Moguri Mod、《StarCraft: Remastered》（高解析 2D 替換） | 以 `Real-ESRGAN`／`AnimeSharp` 等模型將低解析貼圖放大 4 倍（像素量 16 倍），渲染時除回縮放倍率 | **最適合 RO 的 3D 地圖／建築貼圖（`.bmp`/`.tga`）、卡普拉立繪（`cutin`）與圖示**：`GND`／`RSM` 使用 `0..1` 正規化 UV，換上 4x PNG 後幾何碼零修改即變高清 |
| **即時像素向量化放大** | RetroArch／ScummVM（`xBRZ`、`ScaleFX`、`MMPX`） | 在合成點陣圖後即時辨識斜線與輪廓去鋸齒放大 4 倍 | **最適合 RO 的 2D 紙娃娃與魔物（`.spr`）**：零轉檔、走路動畫零逐格閃爍，且在套完 `.pal` 調色盤後才放大，**100% 保留染髮與染衣系統** |

實作高清化時須注意兩項細節（原始碼查證＋推論）：
1. **洋紅透明色（`#FF00FF`）防紫邊**：放大樹葉、欄杆等 `BmpTransparency::magenta_key`（`ro_core/include/ro/texture.hpp`）貼圖前，須先轉為 Alpha=0 並做邊緣色彩外擴（Alpha Bleed），再分開放大 RGB 與 Alpha，避免邊緣混入洋紅紫邊。
2. **世界空間比例補償**：`.act` 錨點維持 1x 座標運算，放大 $K$ 倍輸出高解析 `RasterImage` 後，在 `ro_client/src/render/render_world.cpp` 計算 Billboard 尺寸時把 `sprite_scale` 除以 $K$（可結合 `ro_core/include/ro/texture.hpp` 既有的 `TextureDetail::scale` 概念），維持角色在 3D 場景裡的原始身高比例。3D 地圖貼圖 AI 放大打包 WebP GRF 已於 `assets/hd/` 落地（見 [HD 材質包](../development/hd-texture-pack.md)）；完整的 Blender `.glb`／`.gat` 新地圖管線與《歧路旅人》式 HD-2D 景深／光暈／鏡頭實作步驟，分別拆在專篇 [26 Blender 3D 地圖管線規劃](26-blender-3d-map-pipeline.md) 與 [27 HD-2D 視覺與動態鏡頭規劃](27-hd2d-camera-and-postprocess.md)。

---

## 6. C# 後端分階段實施路線（Milestones）

開發全程以現有 `dist/ro_connect_test`、`dist/ro_client --online` 與 `tools/mcp/ro_client_mcp.py` 作為自動化端對端驗收工具（Stage 0～1 詳細封包表產生器與目錄規格另見 [ro-server-plan.md](../development/ro-server-plan.md)）：

| 階段 | 交付目標 | 關鍵實作項目 | 驗收基準 |
| --- | --- | --- | --- |
| **M1：骨架、帳號選角與地圖移動** | 打通單一 C# Server 程序與 PostgreSQL 登入進場 | 建立 .NET Solution（`Ro.Server`）；實作 `PACKETVER 20260219` M1B 封包編解碼與 `.gat` 載入＋A* 尋路；PostgreSQL `accounts`／`characters` 表（`Npgsql`）；同程序監聽 `6900`／`6121`／`5121`；地圖 Channel Actor＋16×16 Spatial Grid AOI | `ro_connect_test` 通過登入、創角、選角、進 `prontera` 與重連；兩個 `ro_client --online` 可同圖看見彼此走路、坐下與聊天 |
| **M2：基礎戰鬥迴圈與非同步存檔** | 可在野外地圖刷怪練功、打寶撿物與穿脫裝備 | 解析 `upstream/rathena/db/re/{item_db,mob_db}.yml`；地圖 20 ms 固定 Tick；魔物重生、AI 追擊、普攻算傷、死亡回儲存點、地面掉落與撿取、背包／裝備／能力值加點；PostgreSQL Write-Behind 批次存檔 | `ro_client` 在 `prt_fild08` 可普攻打倒波利、升級加點、撿取掉落物穿戴，重登後角色與背包狀態完整保留 |
| **M3：C# 協程腳本、任務與經濟系統** | 世界城鎮運作、任務追蹤與安全交易 | Python／C# 轉檔工具自動匯入全地圖 `warps`／`mobs`／`shops` YAML；`NpcContext` `async/await` 對話引擎（`mes`、`next`、`select`、`input`、`cutin`）；倉庫／NPC 商店／玩家交易 PostgreSQL ACID Transaction；`quest_db.yml` 載入與討伐自動計數；初心者＋一轉 6 職核心技能（~60 招） | 卡普拉傳送／倉庫、伊甸園討伐與冷卻在 `ro_client` `Alt+U` 正常運作；雙開交易與商店買賣通過資產一致性測試 |
| **M4：進階戰鬥規則、自訂內容與高清化** | 擴展二轉經典職業並啟動自製遊戲差異化 | `item_db.yml` 固定 `bonus` 結構化 Modifier 重算系統；二轉／進階技能與地面技能單元（火牆、陷阱等）分批實作；實驗第一個自訂新任務／新職業，以及新地圖管線＋紙娃娃 `xBRZ` 高清開關 | 通過多職業技能掃描（對接 `tools/testing/skill_sweep.py`）並完成自訂內容與高清畫面實機展示 |
