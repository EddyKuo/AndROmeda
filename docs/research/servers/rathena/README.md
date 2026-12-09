# rAthena 研究筆記（索引＋總覽）

> 來源：`upstream/rathena/`（唯讀 clone）
> 研究期間：2023-03 起整理｜最近同步版本：commit `e4bde2b65e52099696e8526f3fd5043896b7ab0b`（2026-12-01）
> 本資料夾所有路徑都以 `upstream/rathena/` 開頭，相對於 repo 根目錄。

## rAthena 是什麼

依 `upstream/rathena/README.md`：rAthena 是以 C++ 寫成的 Ragnarok Online MMORPG 伺服器模擬器，是 eAthena 的延續專案，授權為 GNU GPL v3（`upstream/rathena/LICENSE`）。`upstream/rathena/doc/source_doc.txt` 說明它模擬的是官方伺服器軟體 AEGIS。

- 需求（README）：Linux 用 gcc-6 以上＋Make；Windows 用 MS Visual Studio 2017 以上；資料庫 MySQL 5 / MariaDB 5 以上。
- 硬體（README）：最低 1 核／1 GB RAM／300 MB 硬碟，建議 2 核／2 GB／500 MB。
- 語言標準：C++17（`upstream/rathena/CMakeLists.txt` 的 `set(CMAKE_CXX_STANDARD 17)`）。

## 文件索引

| 檔案 | 內容 |
|---|---|
| [architecture.md](architecture.md) | login / char / map / web 四支伺服器分工、伺服器間封包（inter-server）、src 模組地圖 |
| [build-and-run.md](build-and-run.md) | configure / CMake / Visual Studio 建置、Makefile 目標、啟動腳本、工具程式、Docker |
| [config.md](config.md) | `conf/` 設定檔、import 覆寫機制、編譯期設定 `src/config/*.hpp` |
| [database.md](database.md) | `db/` YAML 格式、Renewal vs Pre-Renewal、SQL schema（`sql-files/`） |
| [scripting.md](scripting.md) | NPC script 引擎、`doc/script_commands.txt` 結構、變數範圍、NPC 載入方式 |
| [network-protocol.md](network-protocol.md) | PACKETVER 機制、封包定義方式、packet_db／shuffle／obfuscation、登入流程 |
| [client-facing-notes.md](client-facing-notes.md) | 與 client 相關的所有事實彙整（版本日期、需要的檔案、加密 key、client 行為假設） |

## 目錄總覽

| 路徑 | 用途 |
|---|---|
| `upstream/rathena/src/common` | 四支伺服器共用：socket、timer、YAML DB 基底類別、grfio、mmo.hpp 共用結構、login/char 封包 `packets.hpp` |
| `upstream/rathena/src/login` | login-server（帳號驗證） |
| `upstream/rathena/src/char` | char-server（角色資料持久化＋inter-server 功能） |
| `upstream/rathena/src/map` | map-server（遊戲邏輯、clif 封包、script 引擎） |
| `upstream/rathena/src/web` | web-server（HTTP API，給新版 client 的 REST 功能用） |
| `upstream/rathena/src/config` | 編譯期設定（PACKETVER、Renewal、安全設定） |
| `upstream/rathena/src/custom` | 使用者自訂 hook（`defines_pre.hpp`、`defines_post.hpp`、自訂 atcommand/script 的 `.inc`） |
| `upstream/rathena/src/tool` | csv2yaml、yaml2sql、yamlupgrade、mapcache 工具 |
| `upstream/rathena/3rdparty` | httplib、json（nlohmann）、libconfig、mysql、pcre、rapidyaml、yaml-cpp、zlib |
| `upstream/rathena/conf` | 執行期設定檔 |
| `upstream/rathena/db` | 遊戲資料（YAML 為主，分 `re/`、`pre-re/`、`import-tmpl/`） |
| `upstream/rathena/npc` | NPC 腳本（`re/`、`pre-re/`、共用目錄、`custom/`、`test/`） |
| `upstream/rathena/sql-files` | SQL schema、升級檔（`upgrades/`，共 73 個檔）、log／web schema |
| `upstream/rathena/doc` | 文件（script_commands、atcommands、packet 記號、mapflags…） |
| `upstream/rathena/tools` | Perl/Python 腳本、Windows `.bat` 啟動腳本、Docker、CI |

## 最重要的幾個觀察（摘要）

1. **client 版本是編譯期決定的**：`PACKETVER`（格式 `YYYYMMDD`）預設 `20211103`，定義在 `upstream/rathena/src/config/packets.hpp`；整個伺服器只能對應一個 client 日期，要換 client 就要重新編譯。詳見 [network-protocol.md](network-protocol.md)。
2. **預設 PACKETVER 20211103 會被判定為 RagexeRE**（因為落在 2020-09-02～2021-11-18 區間）。
3. **封包 obfuscation 只存在於 2011-08-17～2018-03-07 的 client**，key 寫死在 `upstream/rathena/src/map/clif_obfuscation.hpp`（共 200 組）；2018-03-07 之後的 client 不再加密封包、也不再 shuffle。
4. `upstream/rathena/doc/packet_client.txt` 實際上只有 11 行標頭、沒有內容；client 封包的權威定義在 `src/common/packets.hpp`、`src/map/packets.hpp`、`src/map/packets_struct.hpp` 的 struct，以及 `src/map/clif.cpp` 裡 699 段 `/// 0xxx ...` 格式的註解。
5. map-server 預設**不讀 GRF**，而是讀 `db/map_cache.dat`（`conf/map_athena.conf` 的 `use_grf: no`）。
