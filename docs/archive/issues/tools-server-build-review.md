# `tools`、`server` 與建置／CI 程式碼審查紀錄

- 審查日期：2026-12-05（增量更新至 `1f5cb9b`）
- 涵蓋範圍：`CMakeLists.txt`、`tools/*`、`server/*`、`.github/workflows/ro-core.yml`
- 相關既有紀錄：[2026-12-05 程式碼審查](code-review-2026-12-05.md)（已記錄 `build_appearance.py` 強制要求 `skillinfoz` 檔案之問題）

---

## High

### 1. `ro_connect_test` 在 `ZC_ACCEPT_ENTER` 與 `ZC_NPCACK_MAPMOVE` 之間會陷入 100% CPU 忙迴圈且餓死所有封包
- **位置**：[tools/src/connect_test.cpp](../../../tools/src/connect_test.cpp#L70-L81)、[L90](../../../tools/src/connect_test.cpp#L90)、[L105](../../../tools/src/connect_test.cpp#L105)（`run_session`）
- **現象與原因**：
  `next_tick` 初始值為 `Clock::now()`。收到 `zc_accept_enter`（`accepted = true`）但尚未收到 `zc_npcack_mapmove`（`initialized` 仍為 `false`）期間，第 72 行不會推進 `next_tick`。第 76 行接著算出 `wait = std::min(stay_until, next_tick)`（已是過去時間），而 `Connection::receive(wait)` 在 `left <= 0` 時**不會呼叫 `recv()`** 就立刻回傳 `std::nullopt`，第 80 行 `continue` 形成 100% CPU 忙迴圈，直到整個 `stay_until` 結束都收不到後續任何封包，也永遠不會送出 `CZ_NOTIFY_ACTORINIT` 與 `CZ_REQUEST_TIME`。
- **建議修正**：僅在 `initialized == true` 時以 `next_tick` 夾限 `wait`（例如 `initialized ? std::min(stay_until, next_tick) : accepted ? stay_until : std::min(stay_until, accept_deadline)`），並在 `initialized` 轉為 `true` 時更新 `next_tick = Clock::now()`。

### 2. `ro_lub_dump` Lua 沙盒未移除 `pcall`/`xpcall`，可繞過 1,000 萬指令上限
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L90-L92)、[L153-L158](../../../tools/src/lub_dump.cpp#L153-L158)（`execution_limit`、`main`）
- **現象與原因**：`luaopen_base` 註冊了 `pcall` 與 `xpcall` 但未在清除名單中。因 `execution_limit` 僅以可被攔截的 `luaL_error` 中止執行，惡意或異常 LUB 可在 `pcall` 內捕捉錯誤繼續無窮迴圈，完全繞過指令上限。
- **建議修正**：將 `"pcall"` 與 `"xpcall"` 加入移除清單（或搭配不可攔截旗標與 `LUA_MASKCOUNT, 1` 持續拋錯）。

### 3. `ro_lub_dump` 的 `string_value()` 遇非字串 Lua 錯誤觸發空指標 UB
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L28-L32)、[L165-L168](../../../tools/src/lub_dump.cpp#L165-L168)
- **現象與原因**：Lua 5.1 中若腳本執行 `error()`、`error(nil)` 或 `error({})`，`lua_tolstring` 回傳 `NULL`。第 31 行 `return {value, length};` 以 `nullptr` 建構 `std::string` 屬 C++ 未定義行為。
- **建議修正**：於 `string_value()` 檢查 `if (!value) return "<non-string Lua value>";`。

### 4. `ro_lub_dump` 在 `LUA_MULTRET` 之後未呼叫 `lua_checkstack` 即走訪全域表
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L165-L168)、[L174-L176](../../../tools/src/lub_dump.cpp#L174-L176)
- **現象與原因**：`lua_pcall(..., LUA_MULTRET, 0)` 可能在堆疊留下大量回傳值耗盡保留空間；後續 `lua_pushnil` + `lua_next` 未呼叫 `lua_checkstack` 可能溢位 Lua C 堆疊造成記憶體破壞。
- **建議修正**：改用 `lua_pcall(lua, 0, 1, 0)`（第 184 行本來就只檢查索引 `1`）並在走訪前呼叫 `lua_checkstack(lua, 4)`。

### 5. `ro_install_program` 在 macOS 開啟 `RO_BUILD_STUDIO=ON` 時會導致 CMake configure 失敗
- **位置**：[CMakeLists.txt](../../../CMakeLists.txt#L10-L18)（搭配 [ro_studio/CMakeLists.txt](../../../ro_studio/CMakeLists.txt#L14)）
- **現象與原因**：`ro_studio` 設了 `MACOSX_BUNDLE ON`，但 `ro_install_program` 只寫 `install(TARGETS ${target} RUNTIME DESTINATION .)` 未指定 `BUNDLE DESTINATION`，CMake 在 macOS 上會直接報錯拒絕設定。
- **建議修正**：改為 `install(TARGETS ${target} RUNTIME DESTINATION . BUNDLE DESTINATION .)`。

### 6. `server/start.sh` 作為容器 PID 1 未轉發 `SIGTERM`、崩潰時未清理剩餘伺服器且啟動用固定 `sleep 2`
- **位置**：[server/start.sh](../../../server/start.sh#L1-L10)
- **現象與原因**：
  1. 沒有 `trap`，`docker stop` 時 Bash 阻塞在 `wait -n` 不會轉發 `SIGTERM`，10 秒後被 Docker 強制 `SIGKILL`，角色來不及存檔且有資料表損毀風險。
  2. 任一伺服器當掉使 `wait -n` 結束等待後直接 `exit 1`，未通知其餘兩個伺服器正常結束。
  3. 缺少 `set -euo pipefail`，未檢查 `cd /rathena`，以固定 `sleep 2` 等待容易與慢啟動競態。
- **建議修正**：加入 `set -euo pipefail`、記錄三個子行程 PID、掛載 `TERM INT EXIT` trap 轉發 `SIGTERM` 並 `wait`，改以 port 就緒輪詢搭配 `kill -0` 存活檢查取代固定 `sleep 2`。

---

## Medium

### 7. `ro_lub_dump` 若遇到非 ASCII 全域表名會導致 `nlohmann::json::dump()` 拋例外
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L177-L180)、[L189](../../../tools/src/lub_dump.cpp#L189)
- **現象與原因**：表內字串遇到非 ASCII 會轉為 `bytes_hex`，但全域表名 `name` 直接當成 JSON key；若 LUB 含 CP949/CP950 全域表名，`output.dump()` 會因非法 UTF-8 拋出 `nlohmann::json::type_error`。
- **建議修正**：檢查或跳脫非 ASCII／非 UTF-8 全域鍵名。

### 8. `ro_lub_dump` 初始化 Lua 狀態使用無保護的 `lua_call`
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L150-L152)
- **現象與原因**：`luaopen_base` 若遇錯誤（如 OOM），`lua_call` 會直接觸發 Lua panic 並呼叫 `exit(EXIT_FAILURE)`，略過所有 C++ 解構子。
- **建議修正**：改用 `lua_pcall(lua, 1, 0, 0)` 並於非零時拋 `std::runtime_error`。

### 9. `ro_connect_test` 未驗證整數參數範圍與尾端字元，且 `stay_until` 多留 10 秒並重設接受逾時
- **位置**：[tools/src/connect_test.cpp](../../../tools/src/connect_test.cpp#L69)、[L76](../../../tools/src/connect_test.cpp#L76)、[L133](../../../tools/src/connect_test.cpp#L133)、[L146-L152](../../../tools/src/connect_test.cpp#L146-L152)、[L186](../../../tools/src/connect_test.cpp#L186)、[L203](../../../tools/src/connect_test.cpp#L203)
- **現象與原因**：
  - `std::stoi` 忽略尾端非數字字元；`--port` 直接強轉 `uint16_t` 接受 `0` 或溢位繞回；負值 `--reconnect -1`／`--stay -20` 或 `INT_MAX` 會造成跳過執行或有號溢位 UB。
  - `stay_until = in(10 + options.stay_seconds)` 會比指定秒數多待近 10 秒卻印出 `stayed <stay_seconds> s`；且 `!accepted` 時每迴圈重算 `in(10)` 讓逾時可被其他封包無限延長。
- **建議修正**：以 `std::from_chars` 嚴格解析並做範圍檢查；拆開固定的 `accept_deadline = in(10)`，收到 `zc_accept_enter` 後再設 `stay_until = in(options.stay_seconds)`。

### 10. `ro_connect_test` 缺少 Windows UTF-8 參數轉換
- **位置**：[tools/src/connect_test.cpp](../../../tools/src/connect_test.cpp#L137-L174)、[tools/CMakeLists.txt](../../../tools/CMakeLists.txt#L20-L24)
- **現象與原因**：與其他工具不同，未引入 `utf8_args.hpp`，Windows 非 UTF-8 語系下含中文／韓文的路徑或 `--char` 角色名會毀損成 `'?'`。
- **建議修正**：改用 `ro_tools::utf8_arguments`／`ro_tools::utf8_path` 並在 Windows 連結 `shell32`。

### 11. `ro_grf_tool extract` 存在 symlink 覆寫 TOCTOU 競態，且寫入失敗會留下殘缺檔案
- **位置**：[tools/src/grf_tool.cpp](../../../tools/src/grf_tool.cpp#L51-L63)
- **現象與原因**：先查 `symlink_status` 再以 `std::ofstream` 開檔存在 TOCTOU 視窗；寫入中途磁碟滿時不會移除半截檔案。
- **建議修正**：改用原子排他建立（POSIX `O_CREAT | O_EXCL | O_NOFOLLOW`／Windows `CREATE_NEW`），寫入失敗時刪除殘檔。

### 12. `utf8_args.hpp` 未檢查第二次 `WideCharToMultiByte` 回傳值且未設 `WC_ERR_INVALID_CHARS`
- **位置**：[tools/src/utf8_args.hpp](../../../tools/src/utf8_args.hpp#L37-L46)
- **現象與原因**：第二次 `WideCharToMultiByte` 失敗時靜默回傳 NUL 字串；未傳 `WC_ERR_INVALID_CHARS` 會靜默以 `U+FFFD` 取代孤立 surrogate；POSIX 分支未防 `argc <= 0 || !argv`。
- **建議修正**：兩次呼叫皆加 `WC_ERR_INVALID_CHARS` 並驗證第二次回傳值等於 `size`；POSIX 分支加上空值防禦。

### 13. `ro_appearance_audit` 未檢查報表輸出串流狀態，且多影格裝備只測第 0 格易誤報 `not_composed`
- **位置**：[tools/src/appearance_audit.cpp](../../../tools/src/appearance_audit.cpp#L86-L97)、[L192-L193](../../../tools/src/appearance_audit.cpp#L192-L193)、[L266-L290](../../../tools/src/appearance_audit.cpp#L266-L290)、[L303-L304](../../../tools/src/appearance_audit.cpp#L303-L304)
- **現象與原因**：
  1. `std::ofstream report` 開檔與寫入完全沒檢查錯誤，路徑無效時靜默沒寫出報表卻回傳退出碼 `0`。
  2. `visible` 掃描全部影格，但 `drawn()` 寫死 `pose.fixed_frame = 0`；只要某件裝備第 0 格為 `-1` 而第 1 格以後才有圖，就會誤判為 `not_composed` 並導致退出碼 `1`。
- **建議修正**：檢查 `report` 開檔與 `flush()` 錯誤；驗證組合時改傳實際有圖的影格編號（或走訪該動作所有影格）。

### 14. `build_appearance.py` 多項解析與編碼缺陷
- **位置**：[tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L57-L78)、[L102-L111](../../../tools/datagen/build_appearance.py#L102-L111)、[L240-L289](../../../tools/datagen/build_appearance.py#L240-L289)、[L358-L363](../../../tools/datagen/build_appearance.py#L358-L363)、[L454-L457](../../../tools/datagen/build_appearance.py#L454-L457)
- **現象與原因**：
  1. `read_skills()` 未依索引鍵排序 `SKILL_DESCRIPT` 列，因 `lua_next` 走訪順序不定而可能打亂技能多行說明；`big5()` 與 `per_level()` 遇非預期型別（如 `None` 或純量數字）會丟 `TypeError`。
  2. `read_item_locations()` 未過濾 `Type`（對比 `read_hercules_locations` 只保留 `Weapon`/`Armor`），傳入含卡片的 rAthena YAML 時會把 `Type: Card` 誤判成可穿戴裝備。
  3. `read_hercules_locations()` 不支援十六進位 `Loc: 0x100`、多行 `Loc: [ ... ]` 與 `/* ... */` 區塊註解，遇到會靜默丟棄裝備部位。
  4. 武器編號衝突時 `add()` 保留舊武器卻仍回傳 `True`，導致第 456 行把**被捨棄武器**的 `_검광` 特效掛到舊武器上。
  5. `read_item_info()` 逐字串先試 UTF-8 再退回 CP950/CP949，部分舊版多位元組字串會剛好符合 UTF-8 而解成亂碼並破壞 `identifiedResourceName`。
- **建議修正**：排序技能說明列並加型別防禦；`read_item_locations` 過濾 `Weapon`/`Armor`；補齊 Hercules hex／多行陣列／註解解析；武器衝突時核對保留路徑再掛 `weapon_effect`；改以整檔偵測或 CLI 參數決定 iteminfo 編碼。

### 15. `ro_install_program` 在單組態 Windows 生成器會把空的 `CMakeFiles/` 樹複製進 `dist/`
- **位置**：[CMakeLists.txt](../../../CMakeLists.txt#L12-L17)
- **現象與原因**：`install(DIRECTORY ... FILES_MATCHING PATTERN "*.dll")` 會遞迴建立所有子目錄結構，在 Ninja / MinGW 等單組態生成器下會把 `build/tools/CMakeFiles/...` 空資料夾複製進 `dist/`。
- **建議修正**：加上 `PATTERN "CMakeFiles" EXCLUDE` 或僅非遞迴安裝目標目錄頂層 `*.dll`。

### 16. `server/rathena.Dockerfile` 在 Ubuntu 24.04 的 `cp -n` 行為、`for` 迴圈吃錯與映像配置問題
- **位置**：[server/rathena.Dockerfile](../../../server/rathena.Dockerfile#L4-L19)
- **現象與原因**：
  1. GNU coreutils 9.4（Ubuntu 24.04）的 `cp -n` 遇既有檔案會回傳退出碼 `1`，且 `for` 迴圈未設 `set -e`，前兩輪失敗會被靜默吞掉。
  2. `${PACKETVER}` 未加引號；全以 `root` 執行；單階段建置保留整個 `/build` 與編譯工具鏈；`CMD` 依賴未包進映像的 `/start.sh`，單獨啟動映像會失敗。
- **建議修正**：改用 `set -e` 與 `cp --update=none`；為 `"-DPACKETVER=${PACKETVER}"` 加引號；改為 multi-stage 建置、切換非 root `USER` 並決定是否內建 `/start.sh`。

---

## Low

### 17. `ro_grf_tool verify` 忽略 `archive.skipped_entries()` 與 `std::cout` 錯誤
- **位置**：[tools/src/grf_tool.cpp](../../../tools/src/grf_tool.cpp#L31-L49)、[L97](../../../tools/src/grf_tool.cpp#L97)
- **建議修正**：輸出 `skipped_entries()`，當 `failed != 0 || archive.skipped_entries() != 0 || !std::cout` 時回傳非零。

### 18. `utf8_path` 與 `appearance_audit.cpp` 違反 C++20 嚴格別名規則（`reinterpret_cast<const char8_t*>`）
- **位置**：[tools/src/utf8_args.hpp](../../../tools/src/utf8_args.hpp#L50-L52)、[tools/src/appearance_audit.cpp](../../../tools/src/appearance_audit.cpp#L126-L128)
- **建議修正**：以 `std::u8string` + `std::memcpy` 安全複製位元組，並讓 `appearance_audit.cpp` 共用 `ro_tools::utf8_path`。

### 19. `ro_appearance_audit` 未檢查輸入開檔失敗且 TSV 輸出未淨化 `\t`/`\n`；`lub_dump.cpp` 未檢查 `input.bad()`
- **位置**：[tools/src/appearance_audit.cpp](../../../tools/src/appearance_audit.cpp#L129-L133)、[L295-L296](../../../tools/src/appearance_audit.cpp#L295-L296)、[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L120-L122)
- **建議修正**：開檔與讀檔後明確檢查串流狀態；輸出 TSV 前把 `\t`、`\r`、`\n` 換成空白。

### 20. `build_appearance.py` `text()` 未處理非法 CP949，且盾牌優先選 `_방패` 時未確認對應 `.act` 存在
- **位置**：[tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L36-L39)、[L434-L437](../../../tools/datagen/build_appearance.py#L434-L437)
- **建議修正**：`text()` 加上型別檢查與 `errors="replace"`；優先採用 `_방패` 前先確認同名 `.act` 存在於 `paths`。

### 21. 本機開發預設密碼寫死、CLI `--password` 暴露於行程清單、Docker 浮動標籤
- **位置**：[server/docker-compose.yml](../../../server/docker-compose.yml#L6-L11)、[server/rathena.Dockerfile](../../../server/rathena.Dockerfile#L4)、[server/sql/03-test-account.sql](../../../server/sql/03-test-account.sql#L3-L4)、[tools/src/connect_test.cpp](../../../tools/src/connect_test.cpp#L148)
- **現象與原因**：目前雖只綁 `127.0.0.1` 供本機測試，但若部署到非 loopback 環境會有安全風險；浮動 `ubuntu:24.04`/`mariadb:11` 標籤亦不利重現。
- **建議修正**：敏感設定改用 `${VAR:-...}` 環境變數；`ro_connect_test` 支援從環境變數讀取密碼；視需要釘選基底映像版本或 digest。

### 22. `tools/CMakeLists.txt` 子目錄呼叫 `enable_language(C)`、缺 `libm`；CI 未建置 `ro_appearance_audit` 且未釘選 action SHA
- **位置**：[tools/CMakeLists.txt](../../../tools/CMakeLists.txt#L30)、[L61](../../../tools/CMakeLists.txt#L61)、[.github/workflows/ro-core.yml](../../../.github/workflows/ro-core.yml#L23)、[L37-L46](../../../.github/workflows/ro-core.yml#L37-L46)
- **建議修正**：在根目錄 `CMakeLists.txt` 啟用 `C` 語言並於 Unix 為 `ro_lua51` 連結 `m`；CI 加入 `-DRO_BUILD_APPEARANCE_AUDIT=ON` 並將 `actions/checkout` 釘選至完整 commit SHA。

---

## 2026-12-05 增量審查（`fe392b3` → `1f5cb9b`）

針對 `fe392b3` 之後新增的 8 個 Python 工具腳本、`server/npc/ro_client_bgm_test.txt` 及 `lub_dump.cpp`、`build_appearance.py`、`tools/CMakeLists.txt` 異動審查結果如下。

### 既有項目狀態更新
- 涉及 `lub_dump.cpp`、`build_appearance.py`、`tools/CMakeLists.txt` 的既有項目（#2–#4、#7–#8、#10、#14、#19–#20、#22）皆**尚未修復**；其中 **#8**（無保護 `lua_call`）因新增載入 `table`/`string`/`math` 函式庫擴大為 4 處（[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L185-L198)），**#22**（缺 `libm`）因 `ro_lua51` 新加入 `lmathlib`（[tools/CMakeLists.txt](../../../tools/CMakeLists.txt#L57-L61)）升級為 Medium。

### 新增 High

#### 23. `ro_lub_dump` 的 `record_call` 可能讓 C++ 例外跨過 C 編譯的 Lua 堆疊（UB），且繞過記憶體與輸出預算上限
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L144-L155)（`record_call`）
- **現象與原因**：`record_call` 是由 C 編譯之 `ro_lua51` 呼叫的 `lua_CFunction`，內部直接配置 `Json::array()`、`std::string` 並推入 `recorder.calls` 而無 `try/catch` 也無數量上限。任何 C++ 例外（如 `std::bad_alloc`）跨過 C Lua frame 屬 UB（`std::terminate`）；且 `recorder.calls` 完全不受 `HeapLimit`（1 GiB）與 `budget`（4,000,000）限制。
- **建議修正**：為 `Recorder` 設上限、將所有 C++ 配置包進 `try/catch`，並在局部 C++ 物件全部解構後才呼叫 `luaL_error`。

#### 24. `build_shop_enchant_db.py` 的 `tbl()` 與 `build_world_info.py` 的 `table()` 遇非 ASCII Lua 鍵會拋 `TypeError: unhashable type: 'dict'`
- **位置**：[tools/datagen/build_shop_enchant_db.py](../../../tools/datagen/build_shop_enchant_db.py#L59-L63)、[tools/datagen/build_world_info.py](../../../tools/datagen/build_world_info.py#L59-L70)
- **現象與原因**：`ro_lub_dump` 會把非 ASCII 字串轉成 `{"bytes_hex": "..."}`（Python `dict`），兩者直接把原始鍵塞入 Python `dict` 導致立刻當掉（`build_shop_enchant_db.py:115` 甚至預期收到 `dict` 鍵，但在呼叫前就會先在 `tbl()` 崩潰）。
- **建議修正**：插入 Python `dict` 前先將 `{"bytes_hex": ...}` 鍵解碼為 `str`。

### 新增 Medium

#### 25. `tools/CMakeLists.txt` 為 `ro_lua51` 加入 `lmathlib` 仍未在 Unix 連結 `libm`（#22 升級）
- **位置**：[tools/CMakeLists.txt](../../../tools/CMakeLists.txt#L57-L61)
- **現象與原因**：`lmathlib` 直接呼叫 `sin`/`cos`/`pow`/`sqrt`/`atan2`/`log` 等 `<math.h>` 函式，在嚴格連結器（`ld.lld`、`--as-needed`、musl、FreeBSD）上會連結失敗。
- **建議修正**：加上 `if(UNIX) target_link_libraries(ro_lua51 PRIVATE m) endif()`。

#### 26. `lub_dump.cpp` 的 `record_call` 把 `NaN`/`Inf` 與布林靜默轉為 `null`；`--number` 未驗證完整字串與有限性
- **位置**：[tools/src/lub_dump.cpp](../../../tools/src/lub_dump.cpp#L148-L150)、[L217-L224](../../../tools/src/lub_dump.cpp#L217-L224)
- **建議修正**：`record_call` 補上 `std::isfinite` 與 `LUA_TBOOLEAN` 處理；`--number` 以 `std::stod(s, &pos)` 驗證 `pos == s.size() && std::isfinite(v)`。

#### 27. `build_quest_db.py` 未依索引排序 `Description`、`clean()` 未跳脫反斜線、逐字串先試 UTF-8 會損毀 CP950／CP949
- **位置**：[tools/datagen/build_quest_db.py](../../../tools/datagen/build_quest_db.py#L24-L37)、[L57-L59](../../../tools/datagen/build_quest_db.py#L57-L59)；[tools/datagen/build_ui_partials.py](../../../tools/datagen/build_ui_partials.py#L45-L52)、[L85-L117](../../../tools/datagen/build_ui_partials.py#L85-L117)
- **現象與原因**：`lua_next` 不保證升冪順序；`clean()` 轉 `\n` 為 `\\n` 卻沒先轉 `\`；對已知 CP950/CP949 的資料表（含 `identifiedResourceName`）先試 UTF-8 會把碰巧合法的舊編碼解成亂碼。
- **建議修正**：依數值鍵排序 `Description`；`clean()` 先跳脫 `\\`；各資料表直接以對應字碼頁解碼。

#### 28. `build_shop_enchant_db.py` `load_aegis()` 未去引號且 `item()` 先做 TSV 跳脫才查表
- **位置**：[tools/datagen/build_shop_enchant_db.py](../../../tools/datagen/build_shop_enchant_db.py#L96-L99)、[L112-L121](../../../tools/datagen/build_shop_enchant_db.py#L112-L121)
- **建議修正**：`load_aegis()` 去除外層引號與行尾 `#` 註解；`item()` 先解碼原字串查表，輸出時再做 TSV 跳脫。

#### 29. `build_world_info.py` `js_to_json()` 遇未閉合 `/*` 註解會無窮迴圈 OOM，且混合 int/str 鍵排序會崩潰
- **位置**：[tools/datagen/build_world_info.py](../../../tools/datagen/build_world_info.py#L96-L106)、[L141](../../../tools/datagen/build_world_info.py#L141)、[L151](../../../tools/datagen/build_world_info.py#L151)、[L175](../../../tools/datagen/build_world_info.py#L175)
- **現象與原因**：`source.find("*/", i) + 2` 找不到時回傳 `-1 + 2 = 1` 陷入無窮迴圈；字串跳脫將 `\n`/`\t` 變成字面 `n`/`t`；`navigation`/`achievements`/`attendance` 直接 `sorted(d.items())` 未先過濾整數鍵。
- **建議修正**：檢查 `find() < 0` 並正確還原 JS 字串跳脫；排序前過濾 `isinstance(k, int)`。

#### 30. `build_appearance.py` 新增 JS 解析器與 `gen_weapon_action.py`／`effect_table_keys.py`／`skill_effect_keys.py` 解析缺陷
- **位置**：
  - [tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L287-L288)、[L553-L562](../../../tools/datagen/build_appearance.py#L553-L562)：`read_func_tables` 遇 `find() == -1` 產生負切片誤讀整份 `Songs.js`；`read_effects` 多行陣列未去 `//` 註解會擷取註解內引號文字。
  - [tools/datagen/gen_weapon_action.py](../../../tools/datagen/gen_weapon_action.py#L16)、[L41](../../../tools/datagen/gen_weapon_action.py#L41)、[L45](../../../tools/datagen/gen_weapon_action.py#L45)：未去註解會漏掉行尾帶 `//` 的常數，並把註解掉的 `this[WeaponType.X]` / `duplicateEntry(...)` 當有效項目輸出。
  - [tools/datagen/effect_table_keys.py](../../../tools/datagen/effect_table_keys.py#L89-L90)：`in_json` 錯加總全部 row type 且 `f'"{k}'` 漏掉右引號造成前綴誤判。
  - [tools/datagen/skill_effect_keys.py](../../../tools/datagen/skill_effect_keys.py#L17-L19)：濾掉第 0 欄的結尾 `};` 導致多行條目遺失或錯併。
- **建議修正**：檢查 `find() < 0`、解析前先剝除 JS 註解、修正 `effect_table_keys.py` 查詢範圍與右引號，並保留 `}` 開頭行。

### 新增 Low

#### 31. 新工具腳本的型別防禦、輸出決定性與 CLI 參數檢查不足
- **位置**：[tools/datagen/build_pet_db.py](../../../tools/datagen/build_pet_db.py#L46-L47)、[tools/datagen/build_shop_enchant_db.py](../../../tools/datagen/build_shop_enchant_db.py#L132-L208)、[tools/datagen/build_ui_partials.py](../../../tools/datagen/build_ui_partials.py#L98)、[L151-L152](../../../tools/datagen/build_ui_partials.py#L151-L152)、[tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L251-L255)、[L451-L452](../../../tools/datagen/build_appearance.py#L451-L452)、[tools/datagen/effect_table_keys.py](../../../tools/datagen/effect_table_keys.py#L15-L19)、[tools/datagen/gen_weapon_action.py](../../../tools/datagen/gen_weapon_action.py#L20)、[tools/datagen/skill_effect_keys.py](../../../tools/datagen/skill_effect_keys.py#L14)
- **建議修正**：補齊輸入型別檢查與排序輸出以保決定性；修正 `js_number` 與 `delayStart`/`delayWav` 表達式合併；為輔助腳本加上 `argparse` 或參數數量驗證。
