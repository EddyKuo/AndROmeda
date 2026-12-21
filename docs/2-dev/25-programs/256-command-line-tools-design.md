# 256 命令列工具設計

六支命令列工具負責看資源、轉資料和驗證結果：`ro_grf_tool`、`ro_lub_dump`、`ro_connect_test`、`ro_appearance_audit`、`ro_map_survey`、`ro_map_media_scan`。這份說明每一支為什麼需要、內部怎麼做，以及怎麼從零寫出來。完整參數表在 [108 命令列參考](../../1-guide/108-command-line-reference.md)，操作說明在 [103](../../1-guide/103-tools-usage.md)。

## 1. 總覽

| 工具 | 輸入 | 輸出 | 誰會用 |
| --- | --- | --- | --- |
| [`ro_grf_tool`](#3-ro_grf_toolgrf-檢視解出打包) | GRF | 檔案清單、檔案、新的 GRF、地圖材質清單 | 資料產生器、HD 材質包、3D 地圖打包 |
| [`ro_lub_dump`](#4-ro_lub_dumplub-轉-json) | 編譯過的 Lua 5.1 資料表 | JSON | 資料產生器 |
| [`ro_connect_test`](#5-ro_connect_test無畫面連線測試) | 帳號、封包長度表 | 收到哪些封包的統計 | 開發協定時、確認 server 正常 |
| [`ro_appearance_audit`](#6-ro_appearance_audit外觀稽核) | 外觀表、GRF | 角色和物品能不能畫的 TSV | 產生外觀表之後 |
| [`ro_map_survey`](#7-ro_map_survey地圖普查) | GRF | 全部地圖的解析統計 | 改地圖或模型解析之後 |
| [`ro_map_media_scan`](#8-ro_map_media_scan環境音和捲動貼圖掃描) | GRF | 有環境音或捲動貼圖的地圖 | 找測試地圖時 |

```mermaid
flowchart LR
    GRF["GRF"] --> GT["ro_grf_tool"]
    GRF --> LD["ro_lub_dump"]
    SYS["System/*.lub"] --> LD
    GT --> GEN["資料產生器"]
    LD --> GEN
    GEN --> ADB["appearance_db.json"]
    ADB --> AU["ro_appearance_audit"]
    GRF --> AU
    GRF --> SV["ro_map_survey"]
    GRF --> MS["ro_map_media_scan"]
    PK["packet_lengths_20260219.txt"] --> CT["ro_connect_test"]
    CT <--> SRV["login／char／map server"]
```

## 2. 共同設計

### 2.1 用途、需求與限制

- 解析全部交給 `ro_core`，工具只處理參數和輸出。工具和 client 用同一份解析程式，工具讀得對，client 就不會因為格式出錯。
- 資料寫到 stdout，進度和錯誤寫到 stderr。這樣可以用 `>` 導到檔案，或由 Python 腳本接走。
- 不覆蓋既有檔案，或先寫暫存檔再改名。中斷時不會留下看起來完整、其實只寫一半的檔案。
- 回傳值有意義。`ro_grf_tool`、`ro_connect_test`、`ro_appearance_audit` 的慣例是 0 成功、1 執行失敗、2 參數錯誤。

### 2.2 韓文路徑

GRF 內的路徑多半是韓文。Windows 傳給 `main()` 的參數已轉成系統字碼頁，繁體中文系統是 CP950，裡面沒有韓文字，字在進到程式之前就已經不見。`tools/src/utf8_args.hpp` 改用 `GetCommandLineW` 取得原始參數，轉成 UTF-8。`ro_grf_tool`、`ro_lub_dump` 等都使用它。

`ro_map_survey` 和 `ro_map_media_scan` 只收資料夾和地圖名稱，直接用 `main()` 的參數。它們的資料夾路徑不要含有系統字碼頁沒有的字。

### 2.3 建置

| CMake 選項 | 預設 | 建出什麼 | 安裝到 `dist/` |
| --- | --- | --- | --- |
| `RO_BUILD_GRF_TOOL` | `ON` | `ro_grf_tool` | 是 |
| `RO_BUILD_CONNECT_TEST` | `ON` | `ro_connect_test` | 是，連同封包長度表 |
| `RO_BUILD_LUB_TOOLS` | `OFF` | `ro_lub_dump` | 是 |
| `RO_BUILD_APPEARANCE_AUDIT` | `OFF` | `ro_appearance_audit` | 是 |
| `RO_BUILD_MAP_SURVEY` | `OFF` | `ro_map_survey`、`ro_map_media_scan` | 只有 `ro_map_survey` |

一次全部建出來：

```powershell
cmake -S . -B build -DRO_BUILD_LUB_TOOLS=ON -DRO_BUILD_APPEARANCE_AUDIT=ON -DRO_BUILD_MAP_SURVEY=ON
cmake --build build --config Release --target ro_grf_tool ro_connect_test ro_lub_dump ro_appearance_audit ro_map_survey ro_map_media_scan
cmake --install build --config Release --prefix dist
```

執行檔在 `build/tools/Release/`，兩支地圖工具在 `build/ro_core/Release/`。`ro_core` 需要 zlib，`ro_lub_dump` 另外需要 `nlohmann_json`，並在 configure 時下載 Lua 5.1.5 原始碼。環境準備見 [251](251-programs-overview-and-build.md)。

### 2.4 從零做的順序

先做 `ro_grf_tool list` 和 `extract`，沒有它就看不到任何檔案。接著做 `ro_lub_dump`，才拿得到物品名稱、檔名對照等資料表。有了 SPR／ACT 合成後做 `ro_appearance_audit`，有了地圖載入後做 `ro_map_survey`。開始做網路協定時，先做 `ro_connect_test`，再做遊戲畫面。`ro_map_media_scan` 等到要做環境音時才需要。

## 3. `ro_grf_tool`：GRF 檢視、解出、打包

### 3.1 用途與範圍

GRF 是遊戲的資源包。這支工具能列檔、驗證、解出單一檔案、打包新的 GRF，並列出地圖實際使用的材質。它不修改既有的 GRF；要蓋掉某個檔案，就另外做一個包，掛在後面。

### 3.2 需求與限制

- 讀 0x200 和 0x300，寫也支援這兩種。0x300 的位移是 64 位元，可以超過 4 GB。
- 單一檔案解壓後不能超過 256 MiB，讀和寫用同一個上限。
- 檔名以 CP949 儲存。打包時含有 CP949 沒有的字會停止，不會用問號代替。
- 輸出檔必須不存在。

### 3.3 架構與資料流

```mermaid
flowchart TB
    subgraph pack
        D["資料夾或 --list"] --> N["檔名全部轉 CP949<br/>有錯一次列完"] --> S["排序、找重複"]
        S --> W["ro::GrfWriter<br/>逐檔壓縮、直接寫磁碟"] --> P["OUTPUT.partial"] --> F["finish()：寫檔案表、改名"]
    end
    subgraph map-textures
        G["依序掛載 --grf"] --> L["ro::load_map_scene"] --> T["地面、模型、水面材質"] --> O["清單、--per-map、--extract"]
    end
```

### 3.4 主要模組與資料結構

| 檔案 | 內容 |
| --- | --- |
| `tools/src/grf_tool.cpp` | 參數和六個子命令 |
| `ro_core/include/ro/grf.hpp`、`ro_core/src/grf.cpp` | `GrfArchive` 讀單一 GRF；`Vfs` 疊多個來源 |
| `ro_core/include/ro/grf_writer.hpp`、`ro_core/src/grf_writer.cpp` | `GrfWriter` 寫 GRF |
| `ro_core/src/grf_cipher.hpp` | 舊 GRF 的 DES 解密 |

`GrfWriter` 記憶體裡只放檔案表（檔名、壓縮大小、原始大小、位移），檔案內容邊讀邊壓邊寫，所以 40 GB 的包也不需要 40 GB 記憶體。各欄位的位元組配置和依據見 [313 第一步](../../3-features/31-render/313-hd-texture-pack.md#第一步grf-寫入完成)。

### 3.5 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 打包前先檢查全部檔名 | 有 10 個壞檔名時一次列出，不用改一個跑一次 |
| 路徑先排序 | 相同輸入產生相同內容，可以比對兩次結果 |
| 重複路徑以後出現的為準，並警告 | GRF 查檔不分大小寫和斜線方向，兩個看似不同的路徑可能是同一筆 |
| 先寫 `.partial` 再改名 | 中斷時不會留下能打開但缺檔的包 |
| `extract` 用「檔案不能存在」模式開檔 | 避免蓋掉使用者的檔案。解出失敗時刪掉寫一半的檔案 |
| `map-textures --extract` 可以續跑 | 一萬多張圖中斷後，已經存在的會跳過；每張先寫 `.part` |
| `map-textures` 用 `load_map_scene` | 用字串搜尋會漏掉模型內的材質。用 client 的載入程式列出來的才是實際會讀的 |
| 水面固定列 32 張影格 | 命名規則是 `data/texture/워터/water{種類}{00–31}.jpg` |

`--map` 指定的地圖載入失敗會回傳 1。`--all-maps` 時只列出失敗的地圖，因為 twRO 本身就有 4 張缺少 GND。

### 3.6 從零做出來的步驟

1. 讀 46 位元組標頭，解壓檔案表，列出檔名並從 CP949 轉成 UTF-8。
2. 解壓單一檔案，加上 256 MiB 上限和大小檢查。
3. 處理舊檔的 DES 旗標，用 `verify` 把全部檔案解一次。
4. 寫 `GrfWriter`，用自己的讀取程式讀回來比對。
5. 拿官方 GRF 的檔案解出再打包，逐位元組比對。
6. 做完地圖載入後再加 `map-textures`。

### 3.7 命令列與驗證

用法和例子見 [103 §6](../../1-guide/103-tools-usage.md#6-ro_grf_toolgrf-檢視解出與打包)。測試：

```powershell
ctest --test-dir build -C Release -R "ro_grf" --output-on-failure
dist/ro_grf_tool.exe verify assets/twro/data.grf
```

`ro_grf_writer` 涵蓋兩種版本、壓縮等級 0／6／9、空檔、3 MiB 檔、韓文路徑、重複路徑、輸出已存在、未完成就結束，以及 0x200 的位移上限。`verify` 對真實資源解壓每一個檔案。

### 3.8 已知限制

- 沒有刪除、改名或就地更新。被取代的重複項目，資料仍留在檔案裡佔空間。
- `extract` 一次只解一個檔案。要解地圖材質用 `map-textures --extract`。

## 4. `ro_lub_dump`：LUB 轉 JSON

### 4.1 用途與範圍

twRO 把物品名稱、技能說明、任務、導航等資料放在 `.lub`，內容是編譯過的 Lua 5.1 bytecode。這支工具執行它，再把留下的全域變數輸出成 JSON，讓 Python 腳本使用。

這裡直接執行位元組碼，沒有做反編譯。這些檔案本來就是用程式建表：有迴圈、有函式呼叫，也會用到前一個檔案定義的常數。執行完直接看結果，比還原原始碼再解析可靠。

### 4.2 需求與限制

- 官方 client 是 32 位元程式，bytecode 裡的字串長度是 4 位元組。64 位元電腦上的 Lua 5.1 只接受 8 位元組，會回報標頭錯誤。
- 檔案要限制能力和資源用量，不能碰檔案系統，也不能無限迴圈。
- 字串編碼不固定：同一套資源裡有 CP949、CP950 和 UTF-8。
- 只接受 Lua 5.1 的 bytecode（檔頭 `\x1bLua\x51`），不接受原始碼文字。

### 4.3 架構與資料流

```mermaid
flowchart LR
    IN["LUB 檔案<br/>或 --grf 裡的路徑"] --> HD["檢查標頭"]
    HD --> VM["Lua 5.1 VM<br/>修補過的 lundump.c"]
    STUB["--stub／--record／--number<br/>先放進全域"] --> VM
    LIM["指令數與記憶體上限"] --> VM
    VM --> GL["新的全域變數"]
    VM --> REC["--record 記下的呼叫"]
    GL --> JS["一行 JSON"]
    REC --> JS
```

多個檔案依序在同一個環境執行，後面的看得到前面定義的變數。例如 `accname.lub` 使用 `accessoryid.lub` 的常數，所以 `accessoryid.lub` 要放前面。

### 4.4 Lua 5.1 修補

`tools/CMakeLists.txt` 下載官方的 Lua 5.1.5 原始碼並比對 SHA-256，把 `lundump.c` 讀進來做三處字串取代，寫到建置資料夾再編譯。下載的原始碼不動。

| 位置 | 改法 |
| --- | --- |
| `LoadState` 結構 | 多一個 `string_width`，記檔案裡字串長度佔幾個位元組 |
| `LoadString` | `string_width` 是 4 時讀 32 位元長度，否則照原樣 |
| `LoadHeader` | 從標頭第 9 個位元組（索引 8，`size_t` 的大小）取得 `string_width`。值為 4 時把預期標頭的同一格也改成 4，其餘欄位照樣比對 |

CMake 的 `string(REPLACE)` 找不到目標時不會報錯，所以取代後會再找三段標記文字，缺任何一段就停止 configure。沒有這個檢查，換了 Lua 版本後會建出一支讀不了檔案的程式，而且要到執行時才發現。

從零做時可以這樣確認修補對了：先用未修補的 Lua 載入一個官方 `.lub`，應該看到 `bad header`；修補後就能載入。

### 4.5 主要模組與限制值

全部程式在 `tools/src/lub_dump.cpp`，連結靜態函式庫 `ro_lua51`。

| 限制 | 值 | 防什麼 |
| --- | --- | --- |
| 指令數 | 10,000,000 | 無限迴圈。達到上限後，之後每一個指令都會再觸發錯誤，所以用 `pcall` 接住也跑不下去 |
| Lua 記憶體 | 1 GiB | 自訂配置函式計算用量 |
| 輸出值個數 | 4,000,000 | 過大的 JSON |
| 巢狀深度 | 40 | 過深的 table。循環參照會直接報錯 |
| 記錄的呼叫值 | 4,000,000 | `--record` 用 |

環境只開放基本函式庫的一部分，加上 `table`、`string`、`math`。`dofile`、`loadfile`、`load`、`loadstring`、`getfenv`、`setfenv`、`collectgarbage`、`print`、`newproxy`、`gcinfo`、`coroutine` 都會移除，也沒有 `io`、`os`。

### 4.6 輸出格式

| Lua 的值 | JSON |
| --- | --- |
| table | `[[鍵, 值], …]`，保留鍵的型別 |
| 字串（ASCII） | 字串 |
| 字串（含其他位元組） | `{"bytes_hex": "…"}` |
| 含非 ASCII 的全域變數名稱 | 鍵寫成 `bytes_hex:<十六進位>` |
| 函式 | `null` |

table 不輸出成 JSON 物件，是因為 Lua 的鍵可以是數字、布林值，數字 1 和字串 `"1"` 是兩個不同的鍵。非 ASCII 字串不轉碼，因為只有使用者知道這個檔案用哪一種編碼；`tools/datagen/lub_json.py` 提供解碼函式。

`"return"` 只在沒有輸出任何全域 table 時才會出現，內容是檔案的回傳值。

### 4.7 三個輔助選項

| 選項 | 用途 | 使用的檔案 |
| --- | --- | --- |
| `--stub NAME` | 建一個全域表，取它的任何欄位都得到什麼都不做的函式 | `skilltreeview.lub` 呼叫 `JobSkillTab` |
| `--record NAME` | 建一個會記下參數的函式，執行完檔案後再呼叫 `main()`，把每次呼叫輸出 | `PetEvolutionCln.lub` 用函式呼叫描述寵物進化 |
| `--number NAME VALUE` | 先設定一個數字常數 | `enchantlist_f.lub` 需要 `MAX_SLOT_NUM` 等值 |

三者都可以重複，要寫在檔案參數之前。

### 4.8 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 只修補載入程式，不改 VM | 改動最小，執行結果和標準 Lua 5.1 相同 |
| 修補寫成 CMake 字串取代 | repo 不必放一份 Lua 原始碼，看 `CMakeLists.txt` 就知道改了哪三處 |
| 指令上限是持續性的 | 一次性的錯誤會被檔案裡的 `pcall` 接住，迴圈照樣繼續 |
| C++ 例外不穿過 Lua 的 `longjmp` | 兩種跳躍方式混用會略過解構函式，所以輸出時先收集資料、檢查完再組 JSON |

### 4.9 從零做出來的步驟

1. 建置 Lua 5.1.5，寫一個只會 `luaL_loadbuffer`、`lua_pcall` 的程式，用 64 位元的 `.lub` 測試。
2. 做字串長度修補，載入官方檔案。
3. 執行前記下已有的全域名稱，執行後只輸出新增的。
4. 移除危險函式，加指令數和記憶體上限。
5. 遇到需要遊戲函式的檔案時，依序加 `--stub`、`--record`、`--number`。
6. 為每一種限制寫測試，包括用 `pcall` 包住的無限迴圈。

### 4.10 命令列與驗證

用法見 [103 §7](../../1-guide/103-tools-usage.md#7-ro_lub_dumplub-轉-json)。測試是 `ro_lub_dump`，時限 120 秒，涵蓋一般 table、`pcall`／`xpcall` 包住的無限迴圈、`error(nil)`、`error({})`、非 ASCII 全域名稱、`--record` 和 `--number`：

```powershell
ctest --test-dir build -C Release -R ro_lub_dump --output-on-failure
```

### 4.11 已知限制

- Lua 5.1 不驗證 bytecode。刻意做壞的檔案可能破壞記憶體，所以只讀官方或自己信任的檔案。
- 函式內容不會輸出。
- 數字全部以浮點數輸出，使用者要自己轉成整數。

## 5. `ro_connect_test`：無畫面連線測試

### 5.1 用途與範圍

登入、選角、進地圖、停留一段時間，最後統計收到的封包。它用來回答「是 server 沒開、協定錯了，還是畫面錯了」。先讓這支程式通過，再查遊戲畫面。它不會移動、攻擊或說話。

### 5.2 需求與限制

- `PACKETVER` 固定 20260219，server 也要用同一版。
- map server 會送很多沒有長度欄位的封包，必須有完整的封包長度表才能切開。收到表裡沒有的 ID 就停止，不能猜長度，猜錯後面全部會錯位。
- 不開視窗，也不需要遊戲資源。

### 5.3 架構與資料流

```mermaid
sequenceDiagram
    participant T as ro_connect_test
    participant L as login
    participant C as char
    participant M as map
    T->>L: 帳號、密碼
    L-->>T: 帳號 ID、登入憑證、char server 清單
    T->>C: 登入憑證
    C-->>T: 角色清單
    T->>C: 選角
    C-->>T: map server 位址
    T->>M: 進入地圖
    M-->>T: 接受（最多等 10 秒）
    T->>M: 地圖載入完成
    loop 停留期間，每 10 秒
        T->>M: 時間同步
        M-->>T: 時間與其他封包
    end
    Note over T: 印出每種封包的數量
```

換地圖通知（`ZC_NPCACK_MAPMOVE`）到達時，要再送一次「地圖載入完成」，否則 server 會認為 client 還在載入。

### 5.4 主要模組

| 檔案 | 內容 |
| --- | --- |
| `tools/src/connect_test.cpp` | 參數、流程、統計 |
| `tools/src/connect_timing.hpp` | 沒有網路的純計算：等待狀態、下次收資料的期限、整數參數解析 |
| `ro_core` 的 `ro::net` | `select_character`、`connect_map`，和 client 共用 |

### 5.5 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 登入到進地圖用 client 同一套函式 | 這裡通過，就代表 client 的連線部分也對 |
| 每次重連都從登入開始 | 登入憑證只能用一次，拿舊的去連 char server 會被拒絕 |
| 重連前預設等 15 秒 | 斷線後角色會在 server 上多留 10 秒，太快重連會收到「仍在線上」 |
| 計時邏輯獨立測試 | 期限如果停在過去，接收函式會立刻返回，整個程式空轉占滿 CPU |

### 5.6 從零做出來的步驟

1. 先只連 login server，印出回應。
2. 產生封包長度表（[257 §3.7](257-data-generators-design.md#37-協定gen_packetspy-與-gen_packet_lengthspy)），寫出能處理斷包和黏包的接收緩衝區。
3. 完成 char server 和選角。
4. 進地圖，送出載入完成，加上時間同步。
5. 加停留、統計和重連。連 rAthena 通過後，再連自己的 server。

### 5.7 命令列與驗證

參數範圍：`--stay` 是 0～86,400 秒，預設 15；`--reconnect` 是 0～10,000，預設 0；`--reconnect-wait` 預設 15。例子和常見錯誤見 [103 §11.2](../../1-guide/103-tools-usage.md#112-ro_connect_test)。

```powershell
ctest --test-dir build -C Release -R "ro_connect_timing|ro_net" --output-on-failure
dist/ro_connect_test.exe --stay 5 --verbose
```

長度表的搜尋順序是執行檔旁、往上三層、目前工作目錄，每一層都會找 `packet_lengths_20260219.txt` 和 `protocol/` 底下的同名檔。

### 5.8 已知限制

- 只檢查能不能連上和切開封包，不檢查每個欄位的值。比對兩個 server 的回應要用 `ro_diff`。
- 帳號和角色要先建好。

## 6. `ro_appearance_audit`：外觀稽核

### 6.1 用途與範圍

外觀表有兩萬多件物品和上百個職業，不可能逐一用眼睛看。這支工具用程式全部畫過一次，找出缺圖、解析失敗和合成後沒有內容的項目。它不判斷畫得漂不漂亮，也不修改外觀表。

### 6.2 需求與限制

- 需要外觀表和產生外觀表時相同的 GRF，掛載順序也要相同。
- 要把「資源裡沒有」和「程式有錯」分開。前者是資料現況，後者才需要修。

### 6.3 架構與資料流

```mermaid
flowchart TB
    A["appearance_db.json"] --> F["1. 每組 SPR／ACT／PAL 都解析"]
    G["GRF 或資料夾"] --> F
    F --> C["2. 每個職業×性別<br/>站立、走路×8 方向"]
    C --> I["3. 每件物品<br/>找第一個畫得出來的格子"]
    I --> R["REPORT.tsv"]
    F --> S["stdout 摘要"]
    C --> S
    I --> S
```

### 6.4 主要模組與資料結構

程式在 `tools/src/appearance_audit.cpp`，合成使用 `ro::AppearanceDb` 和 `ro::ResolvedAppearance`，與 client、Studio 相同。

報告欄位是 `item_id`、`name`、`class_num`、`slot`、`slot_source`、`characters`、`status`。`characters` 是畫得出來的「職業 × 性別」數量。

| `status` | 意思 | 要不要修 |
| --- | --- | --- |
| `ok` | 畫得出來 | |
| `blank_in_data` | 檔案在，但 ACT 每一層都沒有圖 | 不用，官方資料如此 |
| `drawn_as_hat_*` | 披風的 `ClassNum` 要改查頭飾表才畫得出來 | 不用，屬於推論 |
| `no_sprite` | 資源裡沒有對應的圖 | 先查外觀表的對照 |
| `class_num_0` | 物品沒有外觀編號 | 不用 |
| `not_composed`、`error…` | 解析或合成失敗 | 要 |

### 6.5 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 一件物品只要有一個職業畫得出來就算通過 | 多數裝備只給部分職業，要求每個職業都有會產生大量誤報 |
| 不知道部位時依序試六格 | 順序是上、中、下頭飾、披風、武器、盾，`slot_source` 寫 `guessed`，報告看得出是猜的 |
| 檢查站立和走路 | 兩個動作的影格規則不同：站立的影格是頭部轉向，走路才是播放 |
| 重用合成程式 | 另寫一份檢查程式，驗證的就只是檢查程式自己 |

### 6.6 從零做出來的步驟

先檢查檔案，再檢查只有身體和頭的角色，最後檢查物品。順序不能反過來，因為身體解析失敗時，每件物品都會跟著失敗。每一類錯誤先看幾個例子，確認是資料還是程式的問題，再決定狀態名稱。

### 6.7 命令列與驗證

```powershell
dist/ro_appearance_audit.exe build/appearance_db.json build/appearance_audit.tsv assets/twro/data0.grf assets/twro/data.grf
```

回傳值：檔案檢查、角色檢查有任何失敗，或物品出現 `not_composed`、`error…`，都回傳 1；參數不足回傳 2。它需要遊戲資源，所以不在 `ctest` 裡。合成規則由 `ro_paperdoll`、`ro_appearance` 測試。

### 6.8 已知限制

- 只檢查有沒有畫出內容，錨點偏掉幾個像素不會被發現，要用 Studio 看。
- 只掃站立和走路兩個動作，攻擊和施法動作沒有逐一掃。

## 7. `ro_map_survey`：地圖普查

### 7.1 用途與範圍

把 GRF 裡每張地圖連同地形、可走格和模型全部載入一次，統計失敗種類。格式研究只看一兩張地圖時，很容易漏掉少數版本；掃完一千多張，規則對不對馬上看得出來。

### 7.2 需求與限制

- 參數只有一個資源資料夾，預設 `assets/twro`。
- 只掛載 `data0.grf` 和 `data.grf`，兩個都必須存在，不讀 `event.grf`。
- 需要遊戲資源，是手動工具，不在 `ctest` 裡。

### 7.3 架構與資料流

```mermaid
flowchart LR
    G["data0.grf＋data.grf"] --> L["列出所有 .rsw"] --> S["ro::load_map_scene"]
    S --> M["缺少或解析失敗的模型"]
    S --> B["沒讀完的位元組"]
    S --> H["非數值的高度"]
    S --> E["例外訊息分類"]
    M --> R["統計"]
    B --> R
    H --> R
    E --> R
```

### 7.4 主要模組與設計決定

程式是 `ro_core/tests/manual_map_survey.cpp`。放在測試資料夾，因為它測的是解析程式，但需要的資料不能進 repo。

| 決定 | 理由 |
| --- | --- |
| 單一地圖失敗後繼續 | 目的是統計，第一個錯誤就停會看不到全貌 |
| 錯誤依訊息合併計數 | 500 張地圖可能是同一個原因，合併後才看得出先修哪個 |
| 統計沒讀完的位元組 | 檔案沒報錯但尾端有剩，通常代表漏了一個欄位 |
| 檢查非數值的高度 | NaN 不會讓解析失敗，卻會讓人物位置和攝影機壞掉 |

### 7.5 從零做出來的步驟、命令列與驗證

地圖載入程式能開第一張地圖時就可以寫這支工具。之後每改一次 RSW、GND、GAT 或 RSM 解析都跑一次，和上次數字比較：

```powershell
cmake --build build --config Release --target ro_map_survey
dist/ro_map_survey.exe assets/twro
```

數字變差就是改壞了。確認某種版本的規則後，再造一個小檔案加進 `ro_map_scene` 或 `ro_rsw` 測試，讓沒有資源的電腦也能檢查。

### 7.6 已知限制

只確認能不能解析，不畫出來，也不檢查畫面。`event.grf` 裡的地圖不在範圍內。

## 8. `ro_map_media_scan`：環境音和捲動貼圖掃描

### 8.1 用途與範圍

列出哪些地圖有 RSW 環境音、哪些有 RSM2 貼圖捲動，用來找測試地點。給地圖名稱時會再列出每個音源和模型的位置。功能本身的說明在 [316](../../3-features/31-render/316-ambient-uv.md)。

### 8.2 需求與限制

- 用法是 `ro_map_media_scan [ASSET_DIR [MAP]]`，資料夾預設 `assets/twro`。
- 依序掛載 `data0.grf`、`event.grf`、`data.grf`，不存在的略過。
- 要指定地圖，就必須先寫資料夾。

### 8.3 架構與資料流

```mermaid
flowchart LR
    G["GRF"] --> R["每張 .rsw"] --> A["環境音清單"]
    R --> M["地圖上的模型"] --> U["有 UV 軌道的 RSM2"]
    A --> O["地圖清單"]
    U --> O
    O -->|"指定 MAP"| D["檔名、位置、對應的 GAT 格"]
```

### 8.4 主要模組與設計決定

程式是 `ro_core/tests/manual_map_media_scan.cpp`。

| 決定 | 理由 |
| --- | --- |
| 位置換算成 GAT 格 | 輸出可以直接拿去 `@warp` 或 `ro_client --cell`。世界座標以地圖中心為原點，1 格＝5 單位，所以是（座標＋地圖寬或高的一半）÷ 5 |
| 和 `ro_map_survey` 分開 | 普查要載入所有內容並檢查錯誤；這支只看兩種資料，平常找地圖時才用 |

### 8.5 從零做出來的步驟、建置與驗證

先完成 RSW 物件和 RSM2 軌道解析，再列印即可。它沒有安裝規則，要從建置資料夾執行：

```powershell
cmake --build build --config Release --target ro_map_media_scan
build/ro_core/Release/ro_map_media_scan.exe assets/twro
build/ro_core/Release/ro_map_media_scan.exe assets/twro prontera
```

驗證方式是到輸出的格子去聽和看，步驟見 [316 §3](../../3-features/31-render/316-ambient-uv.md#3-找測試地圖)。沒有對應的自動測試。

### 8.6 已知限制

只列出資料裡有沒有，不代表 client 一定播得出來。特效聲音、技能聲音和背景音樂不在範圍內。
