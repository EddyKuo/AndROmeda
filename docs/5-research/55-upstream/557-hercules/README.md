# Hercules 研究筆記（索引＋總覽）

> 對象：`upstream/Hercules/`（本機 clone，最新 commit `6af6070`，2026-11-12，訊息 `Release v2026.10+2`）。
> 本資料夾內容都是閱讀 repo 後整理的；文中路徑一律以 `upstream/Hercules/` 開頭，相對於 repo 根目錄。
> 沒在 repo 裡看到的事情不寫；有疑問或文件與程式碼不一致的地方會明確標註。

## 文件索引

| 檔案 | 內容 |
|---|---|
| [architecture.md](architecture.md) | 四個 server process（login／char／map／api）、`src/` 目錄結構、interface（函式指標表）設計、主迴圈、server 間連線 |
| [build-and-run.md](build-and-run.md) | CMake + Conan 建置、`setup_env.sh`／`setup_env.ps1`、CMake 選項（PACKETVER、renewal、obfuscation key…）、啟動腳本、mapcache |
| [config.md](config.md) | `conf/` 結構、libconfig 格式、`import` 與 `@include` 覆寫機制、各 server 主要設定、port |
| [database.md](database.md) | `db/` 的 libconfig `.conf` 資料庫、renewal（`re/`）與 pre-renewal（`pre-re/`）切換、`sql-files/` 與 SQL 升級、`db2sql` |
| [scripting.md](scripting.md) | NPC script 語言、`npc/` 載入結構、`doc/script_commands.txt` 重點、跟 client 綁定的 script 指令 |
| [plugins-hpm.md](plugins-hpm.md) | HPM（Hercules Plugin Manager）、`HPMHooking` 的 pre/post hook、外掛建置與載入 |
| [network-protocol.md](network-protocol.md) | **重點**：PACKETVER 與 client 類型旗標、`packets.h`／`packets_struct.h`／`packets_len*.h`／`clif.cpp` 如何依 client 日期切換、shuffle 與 obfuscation key、`packet_struct_notation.txt`、login／char／map 封包流程 |
| [api-server.md](api-server.md) | 第四個 server：HTTP API（userconfig、charconfig、emblem、party／adventurer agency） |
| [client-facing-notes.md](client-facing-notes.md) | **跟 client 有關的事實彙整**：支援的 client 範圍、版本日期 ↔ PACKETVER、encryption key、client 需要哪些資料、需要 client patch 的功能 |
| [development.md](development.md) | CHANGELOG 近期重點（C++20 遷移、CMake/Conan、clang-format）、CONTRIBUTING（含 AI 使用規範）、CI（GitHub Actions、過時的 `.gitlab-ci.yml`）、`tools/` |
| [vs-rathena.md](vs-rathena.md) | 與 rAthena 的主要差異（簡單對照） |

## 一句話總覽

Hercules 是 Athena／eAthena 系譜延續下來的 Ragnarok Online 伺服器模擬器（GPLv3），由四個獨立 process 組成：
`login-server`、`char-server`、`map-server`，以及 2023 年加入的 HTTP `api-server`。
資料庫內容（物品、魔物、技能…）放在 `db/` 的 libconfig `.conf` 檔，執行期狀態（帳號、角色、物品欄…）存 MariaDB／MySQL。
要支援哪一版 client 是**編譯期**決定的：用 `PACKETVER`（client 日期 `YYYYMMDD`）加上 client 類型旗標（main／RE／zero／sak／ad），
整個封包表、封包長度、struct 欄位、obfuscation key 都靠 `#if` 在編譯時選出來。

## 關鍵事實速查

- 語言：原本是 C，2026-09 的 `v2026.09` 正式遷移到 **C++20**（所有 `.c` 改名 `.cpp`），見 `upstream/Hercules/CHANGELOG.md`。
- 建置：`v2026.06` 起只剩 **CMake + Conan 2**（Makefile／VS solution／Xcode 專案都拿掉了），見 `upstream/Hercules/CMakeLists.txt`、`upstream/Hercules/conanfile.py`。
- 預設 client：`PACKETVER 20190530`、main（Ragexe）類型，定義在 `upstream/Hercules/src/common/mmo.h`。
- 封包表最新到 **main 20221019 以後**（`>= 20221019`）、**zero 20221024**、**RE 20211117／20211103 左右**（細節見 [client-facing-notes.md](client-facing-notes.md)）。
- 預設 port：login `6900`、char `6121`、map `5121`、api `7121`（見各 `conf/*/…-server.conf`）。
- 預設是 renewal：CMake `ENABLE_RENEWAL=ON`，關掉就定義 `DISABLE_RENEWAL`，資料改讀 `db/pre-re/`、`npc/pre-re/`、`maps/pre-re/`。
- 擴充機制：HPM 外掛（動態載入 `.so`／`.dll`）＋ `HPMHooking` 對任何 interface 函式掛 pre/post hook。

## 頂層目錄地圖

| 路徑 | 說明 |
|---|---|
| `upstream/Hercules/src/` | 原始碼：`common`、`login`、`char`、`map`、`api`、`plugins`、`config`、`test` |
| `upstream/Hercules/conf/` | 設定檔（libconfig 格式），`conf/import-tmpl/` 為覆寫範本 |
| `upstream/Hercules/db/` | 遊戲資料庫（`re/`、`pre-re/` 與共用檔） |
| `upstream/Hercules/npc/` | NPC／script（`re/`、`pre-re/` 與共用） |
| `upstream/Hercules/maps/` | mapcache：`maps/re/*.mcache`、`maps/pre-re/*.mcache`（各 1184 個檔） |
| `upstream/Hercules/sql-files/` | `main.sql`、`logs.sql`、`upgrades/`、db2sql 產生的 item/mob SQL |
| `upstream/Hercules/doc/` | 官方說明文件（script、atcommand、權限、db 格式、封包記法…） |
| `upstream/Hercules/tools/` | 轉換腳本、HPMHookGen、CI 腳本、doxygen |
| `upstream/Hercules/3rdparty/` | 自帶的第三方（libconfig 改版、http-parser、llhttp、multipart-parser、mt19937ar、msinttypes） |
| `upstream/Hercules/cmake_modules/` | CMake 輔助模組與 `conan_provider.cmake` |
| `upstream/Hercules/*.sh`／`*.bat`、`athena-start`、`run-server.bat` | 啟動腳本 |
