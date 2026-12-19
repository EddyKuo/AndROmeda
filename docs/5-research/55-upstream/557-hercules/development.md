# 開發相關：CHANGELOG、CONTRIBUTING、CI、tools

## 1. CHANGELOG 近期重點（`upstream/Hercules/CHANGELOG.md`，Keep a Changelog 格式、不採 SemVer）

版本號是 `vYYYY.MM`（早期是 `vYYYY.MM.DD`），修補版加 `+N`。

| 版本 | 重點 |
|---|---|
| `v2026.10+2`（2026-10，PATCH 2） | 全專案 clang-format 重排（clangd 23.1.0）。附 fork 合併步驟：先合到 `v2026.10-before-clangformat`，在暫存分支依序自行格式化（`src/api` → `src/test` → `src/plugins` → `src/common` → `src/config` → `src/login` → `src/char` → `src/map/packet_keys*`／`packets_shuffle*`／`packets.h` → `src/map/messages_*` → `src/map/packets_struct.h` → `src/map/*`），與 `v2026.10-after-clangformat` 比對無誤後以 `--strategy=ours` 標記已合併 |
| `v2026.10+1` | 修 HPM hooks 產生器在新版 doxygen 與 template／namespace 型別的問題（#3524） |
| `v2026.10` | `#pragma pack` 輔助巨集；**新增 AI 輔助貢獻政策**（#3516）；ERS 改寫成型別安全的 template class；`socket.c` 的 FIFO 改寫成 `fifo_buffer` class；移除 Borland C++、VS2015 以前 MSVC、GCC 8 以前的支援；多項技能修正（Soul Siphon、Asura Strike、Final Strike、pre-re Basilica…） |
| `v2026.09` | **遷移到 C++20**：修正所有 C++ 不相容寫法、`min`/`max`/`cap_value` 換成 `std::min`/`std::max`/`std::clamp`、`STATIC_ASSERT`→`static_assert`、`FALLTHROUGH`→`[[fallthrough]]`、`GUARD_MAP_LOCK` 改 RAII、script 解析錯誤改用 exception、`.c` 全部改名 `.cpp`；**`HPM_DECLARE_PLUGIN()` 巨集、`HPM_VERSION` 1.3（外掛需更新）**；新增 `.clang-format`、`ninjac` alias。附大型 fork 分段合併建議 |
| `v2026.07` | **HUSS**（`conf/storage.conf` 多倉庫，相關 atcommand 與 `openstorage` 需倉庫 ID）；識別字 `class`／`delete`／`new` 改成 `class_`／`delete_`／`new_`；移除多項 warning 抑制 |
| `v2026.06` | **建置系統改為 CMake＋Conan**（取代 Makefile、VS solution、Xcode），PR #3413 |
| `v2026.04` | 大型 release：`mob_race2_db.txt` 併入 `mob_db.conf` 的 `RaceGroup`、`level_penalty.txt` 改成 `level_penalty.conf`（附轉換腳本）；**Renewal 職業技能大規模 rebalance**（只影響 renewal，pre-renewal 不變），依職業分節列出 |
| `v2025.01` | 聊天訊息加入可疑空白字元檢查 |
| `v2024.09` | HPM `add*Conf()` 名稱長度驗證 |
| `v2024.08` | api-server 不再收到 autotrader 角色；修上線清單不同步造成 API token 失效 |
| `v2024.06` | `mesnavigation()`、`mesmobspawn()`、`mesurl()`、`mestipbox()` script 指令（依 packetver 產生 tag） |
| `v2023.04.12` | **新增 api-server**（PR #3198，301 commits）、chunked 封包、`extraconf` |
| `v2022.11.02` | 最後一次新增 client 支援：packetvers／encryption keys／client messages **up to 20221019**（#3174），並更新 Zero client 的 packetver 檢查 |
| 2019–2022 | 幾乎每個 release 都有「Added/updated packets, encryption keys and message tables for clients up to YYYY-MM-DD」 |

## 2. CONTRIBUTING（`upstream/Hercules/CONTRIBUTING.md`）

- Core vs Modules：官方功能與 bug 修正進 core；自訂功能做成 HPM 外掛。
- 回報 issue 要附 `./map-server --version` 輸出；crash 要附 debug build 的 backtrace（gdb 或 VS）。
- 每個 commit 要原子化（「Each commit must do one thing, and do it well」），用 `git diff --check` 檢查空白，遵守 wiki 的 Coding Style，commit message 用英文並引用 issue ID。
- PR 每週審一次；給回饋後兩週沒回應可能被關閉。
- **Machine Assisted Edits**：用了全域取代、linter auto-fix、AI 工具都要在 PR 說明中交代，讓 reviewer 能重現（附 regex 或 prompt）。
- **"AI" Tools 規範**：
  - 可以用 AI 輔助，但提交者必須理解自己的變更，且 PR 描述中必須揭露所用工具／模型（強烈建議附 prompt）。
  - **不得**把 AI 工具列為 co-author／co-signer。
  - **不接受**完全由 AI 產生的大型 PR。
  - **commit message 與 PR 描述不得由 AI 產生**，要用自己的話寫。
  - PR 留言區**嚴禁**使用 AI 回覆 reviewer。

## 3. CI

### GitHub Actions（現行，`upstream/Hercules/.github/workflows/`）

`controller.yml`（push／PR 觸發）依序呼叫：`hwsapibot`（只在 master push；步驟含重新產生 HPM hooks、`itemdb2sql`、`mobdb2sql`、`constdb2doc` 後 push 回 repo）→ `codeql-analysis`、`tools`、`tools-windows` → `build` → `sanitizer`、`mariadb`；`windows` 接在 `tools-windows` 之後。

- `build.yml`：Ubuntu 26.04 容器＋mariadb service；矩陣 CC = `clang-21`／`gcc-15`、client 類型 main／RE／Zero、HTTP parser 預設／`llhttp`、`PACKETVER` = `20100105`／`20171018`、LTO 開關；旗標含 `-DENABLE_WERROR=ON -DENABLE_EPOLL=ON -DBUILD_HPMHOOKING=ON`。
- `windows.yml`、`sanitizer.yml`：`PACKETVER` = `20221024`／`20130724`，client 類型 main／RE／Zero。
- `mariadb.yml`：`-DPACKETVER=20221024`。
- 實際步驟寫在 `upstream/Hercules/tools/ci/travis.sh`：`importdb`、`getplugins`、`prepareenv`、`build`（先跑 `tools/validateinterfaces.py`，再 cmake／make／plugins／tests／install）、`test`（產生 `conf/travis_sql_connection.conf`；先跑單元測試 `base62|chunked|libconfig`，再以 `--run-once` 分別在「無外掛」「`HPMHooking`」「`sample`」「`httpsample`」條件下啟動四個 server；map-server 另載 `script_mapquit` 與 `npc/dev/test.txt`、`npc/dev/ci_test.txt`）、`extratest`。
- 注意：`clang_test.yml`、`gcc_test.yml`、`gccold1.yml`、`gccold2.yml`、`macos_latest.yml`、`macos_m1.yml`、`mysql.yml` 仍用 `--enable-packetver=...` 這類 autoconf 風格旗標，且沒有被 `controller.yml` 呼叫，看起來是遷移到 CMake 後未更新的舊 workflow。另外 `travis.sh` 的 `buildhpm` 子命令仍呼叫 `./configure`。

### `.gitlab-ci.yml`（過時）

- 定義 stages `primary`／`secondary`／`platforms`／`clients`／`extras`，job 涵蓋 clang 3.9–8、gcc-8（含 i386、sanitize、coverage）、Debian／CentOS 7–8／Ubuntu 16.04–18.04、MySQL 5.5–5.7、MariaDB 10.0–latest、Percona，以及 `zero-2018:*`（`--enable-packetver-zero --enable-packetver=20180511`）。
- 全部使用 `./tools/ci/travis.sh build CC=... --enable-debug --enable-Werror ...` 的 autoconf 旗標，`pages` job 還執行 `./configure`、`make docs`；但 **repo 已無 `configure` 檔**（`v2026.06` 改 CMake）。因此這份檔案反映的是舊建置系統，不代表現行 CI。

## 4. tools/

| 類別 | 檔案 |
|---|---|
| HPM | `HPMHookGen/`（`HPMHookGen.pl`、`HPMDataCheckGen.pl`、`preprocess.py`、`doxygen.conf`） |
| 檢查 | `validateinterfaces.py`（interface 一致性）、`check-doc`、`checksql.py`、`validate_sql-files.py` |
| CI | `ci/travis.sh`、`ci/retry.sh`、`ci/uncomment.sh`、`ci/windows.ps1` |
| 文件 | `doxygen/` |
| 資料轉換 | `itemdbconverter.pl`、`mobdbconverter.py`、`mobskilldbconverter.py`、`petdbconverter.py`、`homundbconverter.py`、`questdbconverter.pl`、`constdbconverter.pl`、`skilldbconverter.php`、`itemcombodbconverter.py`、`level_penalty_converter.py`、`mob_race2_db_converter.py`、`mobavailconverter.py`、`mobgroupconverter.py`、`petevolutionconverter.py`、`scconfigconverter.py`、`attr_fix_converter.php`、`itemdb_jobmask_converter.pl`、`mapreg-converter.php`、`configconverter.pl`、`mobdbconvall.sh`、`mob_db.pl`、`item_merge.lua` |
| Windows | `install_mariadb.bat`、`setup_mariadb.ps1`、`ninjabuild.ps1` |
| 其他 | `authors.sh`、`stackdump`、`utils/`（`common.py`、`libconf.py`） |

## 5. 文件與註記中發現的不一致（供參考）

- `doc/md5_hashcheck.txt` 提到 `conf/login/login.conf` 與 `client_hash_check`／`client_hash`，實際設定在 `conf/login/login-server.conf` 的 `permission.hash.enabled`／`MD5_hashes`。
- `conf/plugins.conf` 註解說外掛 `.cpp` 放在 `/src/plugin/`，實際需放在 `src/plugins/<name>/` 並有 `CMakeLists.txt`。
- `doc/global_configuration.md` 列出 include 覆寫的 server 名稱時寫成 `char-sever`（拼字），且沒列 `api-server`。
- `src/common/sysinfo.cpp` 的 `sysinfo_fflags()` 對 `const` 變數做 `|=`，在開啟 cash shop preview patch 巨集時看起來無法編譯（未實測）。
- packet 長度表、shuffle、key、messages 檔都標示「autogenerated」，但產生器不在 repo 內。
