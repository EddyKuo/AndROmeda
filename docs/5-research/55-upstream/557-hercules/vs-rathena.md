# Hercules 與 rAthena 的主要差異（簡單對照）

> 只做對照，rAthena 的詳細內容由另一份文件負責。rAthena 對照點是本機 `upstream/rathena/`（commit `e4bde2b`，2026-12-01）；以下 rAthena 部分只根據快速瀏覽目錄與少數檔案。

| 面向 | Hercules | rAthena |
|---|---|---|
| 系譜 | Athena → eAthena → Hercules（README：「continuation of the original Athena project」） | 同樣源自 eAthena |
| 語言 | C 為主，`v2026.09` 起遷移到 C++20，檔名 `.cpp`／`.h` | C++，檔名 `.cpp`／`.hpp` |
| 建置 | 只剩 CMake＋Conan 2（`v2026.06` 起），`setup_env.sh`／`.ps1` | 同時有 autotools（`configure`、`Makefile.in`）、CMake（`CMakeLists.txt`）與 VS solution（`rAthena.sln`） |
| 靜態資料庫格式 | libconfig `.conf`（`db/re/item_db.conf`…），由 `db2sql` 外掛產生 SQL 版 | 大量 YAML（`db/*.yml`，根目錄就有 49 個），工具 `src/tool/csv2yaml.cpp`、`yaml2sql.cpp`、`yamlupgrade.cpp` |
| 設定檔 | `conf/<server>/*-server.conf`（libconfig），`conf/import/` 覆寫 | `conf/*_athena.conf`（key: value 文字格式）、部分 YAML（`conf/groups.yml`、`conf/atcommands.yml`、`conf/inter_server.yml`）、`conf/import-tmpl/` |
| 預設 PACKETVER | `20190530`（`src/common/mmo.h`），類型需手動指定（`ENABLE_PACKETVER_RE` 等） | `20211103`（`src/config/packets.hpp`）；`PACKETVER_RE` 會依日期自動判定（`(> 20151104 && < 20180704) \|\| (>= 20200902 && <= 20211118)` 時視為 RE） |
| 封包表檔案 | `src/map/packets.h`、`packets_shuffle_*.h`、`packets_keys_*.h`、`packets_struct.h`、`src/common/packets/packets<年>_len_<類型>.h` | `src/map/clif_packetdb.hpp`、`clif_shuffle.hpp`、`clif_obfuscation.hpp`、`packets.hpp`、`packets_struct.hpp` |
| Obfuscation key 巨集 | `packetKeys(a,b,c)` | `packet_keys(a,b,c)`（同樣有大量 `0x00000000` key） |
| HTTP 服務 | `api-server`（`src/api/`，port 7121，C 實作的 HTTP parser＋cJSON） | `web-server`（`src/web/`，`conf/web_athena.conf` 的 `web_port: 8888`；有 `charconfig_controller`、`emblem_controller`、`merchantstore_controller` 等） |
| 擴充方式 | **HPM** 動態外掛＋`HPMHooking` 對 interface 函式掛 pre/post hook | 沒看到 HPM 類外掛系統；客製化用 `src/custom/*.inc`／`defines_pre.hpp` 等原始碼內插入點 |
| 程式組織 | 各模組包成 `xxx_interface` 函式指標表（`clif->`、`pc->`） | 一般 C++ 函式／類別 |
| mapcache | `maps/re/`、`maps/pre-re/` 下的 `*.mcache`（每圖一檔），`mapcache` 外掛產生 | `src/tool/mapcache.cpp` 工具 |
| NPC 載入 | `npc/(pre-)re/scripts_main.conf`（libconfig `npc_global_list`） | `npc/scripts_*.conf`、`npc/re/`、`npc/pre-re/` |

## 對 client 端開發的實際影響

- 兩者都靠編譯期 PACKETVER 對應單一 client 版本；對同一個 client 日期，兩邊的封包 ID 與結構應該大致相同（都追 kRO），但 Hercules 封包資料最新到 2022 年（main 20221019／Zero 20221024），rAthena 預設版本是 20211103，**實際支援上限要以各自 repo 為準**。
- Hercules 的 HTTP API 欄位（`AID`、`WorldName`、`AuthToken`、`GID`…）與 rAthena web-server 都是在模擬官方 client 的 Web API；路徑與行為細節需各自對照（本文未逐一比對）。
