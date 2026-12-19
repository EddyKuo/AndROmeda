# 531 架構對照：rathena 與 Hercules

## 1. 程序拓撲

```
client ──6900──► login ◄── char ◄── map
       ──6121──► char       ▲        ▲
       ──5121──► map ───────┘        │
       ──HTTP──► web(8888, rathena) / api(7121, Hercules)
```

| 項目 | rathena | Hercules |
|---|---|---|
| 程序 | login、char、map、web | login、char、map、api |
| inter-server | 併入 char-server。`source_doc.txt` 說明 Aegis 原本分成 account、char、inter、map 四個服務 | 同樣在 char-server（`src/char/int_*.cpp`） |
| 伺服器間認證 | char 和 map 用 `s1`／`p1` 帳號（`login` 表中 sex=`S`）登入上游 | 相同 |
| HTTP 服務怎麼拿遊戲資料 | web-server 直接讀 SQL（`src/web/`） | api 只連 login，要 char 或 map 的資料時走 api → login → char → map 的 proxy 鏈（`lapiif.cpp`、`capiif.cpp`、`mapiif.cpp`） |
| 拓撲上限 | `source_doc.txt`：一個 login 管 30 個 char，一個 char 管 30 個 map；login 和 map 不直接溝通 | — |

## 2. 伺服器間封包

| 通道 | rathena（`doc/packet_interserv.txt`） | Hercules（`src/common/packets.h`） |
|---|---|---|
| login ↔ char | 0x2712～0x2743；char 連 login 用 0x2710 | 0x2710 `CA_CHARSERVERCONNECT`；api 連 login 用 0x2720 |
| char ↔ map（chrif） | 0x2AF8～0x2B2F | 0x2AF8～0x2B35 |
| map → inter | 0x3000～0x30A3 | 0x3000～0x30A0 |
| inter → map | 0x3800～0x38A2 | 0x3800～0x3900 |
| 命名慣例 | 前兩個字母代表來源→目的：A=Account、C=Client、H=Char、Z=Zone(Map)、I=Inter（`doc/packet_struct_notation.md`） | 相同（`doc/packet_struct_notation.txt`） |

兩邊的伺服器間協定**不相容**，不能把 rathena 的 map 接到 Hercules 的 char。這是依封包範圍和 struct 不同推論出來的，沒有實測。

## 3. 程式組織

| 面向 | rathena | Hercules |
|---|---|---|
| 語言 | C++（`.cpp`／`.hpp`） | v2026.09 起從 C 遷移到 C++20 |
| 模組風格 | 一般 C++ 函式和類別；YAML 資料庫用 `YamlDatabase`／`TypesafeYamlDatabase` 樣板（`src/common/database.hpp`） | 每個模組包成 `struct xxx_interface` 函式指標表（例如 `clif->`、`pc->`），所以外掛可以替換或 hook 任何函式 |
| 擴充 | `src/custom/*.inc`、`defines_pre.hpp` 等原始碼內插入點 | HPM 動態外掛（`HPM_DECLARE_PLUGIN`）加上 `HPMHooking` 的 pre/post hook |
| 主要檔案行數（map） | clif 25.9k、script 28.7k、skill 16.3k、status 16.5k、pc 16.2k、battle 9.2k、mob 7.4k | clif 28.6k、script 32.6k、skill 27.4k、status 15.7k、pc 14.0k、battle 9.1k、mob 6.5k |
| 計時器 | `TIMER_MIN_INTERVAL = 20`、MAX 1000（`src/common/timer.cpp`） | `TIMER_MIN_INTERVAL 50`、MAX 1000（`src/common/timer.cpp`） |
| 怪物 AI | `mob_ai_hard` 每 `MIN_MOBTHINKTIME`（100 ms）跑一次，`mob_ai_lazy` 每 1000 ms（`src/map/mob.cpp`） | `MIN_MOBTHINKTIME 100`、`MIN_MOBLINKTIME 1000`（`src/map/mob.h`） |
| 尋路 | `MOVE_COST 10`、斜向 14、`MAX_WALKPATH 32`（`src/map/path.hpp`）；導航另有 `MAX_WALKPATH_NAVI 1024`（`navi.hpp`） | 相同常數（`src/map/path.h`） |
| 移動速度 | `DEFAULT_WALK_SPEED 150`、`MAX_WALK_SPEED 1000`（`mmo.hpp`） | 相同（`mmo.h`） |

## 4. 建置與 CI

| 項目 | rathena | Hercules |
|---|---|---|
| 建置系統 | autotools（`configure`）、CMake、VS（`rAthena.sln`）三種並存 | 只用 CMake 加 Conan 2，環境用 `setup_env.sh`／`.ps1` 設定 |
| 選 client 版本 | 編輯 `src/config/packets.hpp`，或在 `src/custom/defines_pre.hpp` 寫 `#define PACKETVER` | `cmake -DPACKETVER=... -DENABLE_PACKETVER_RE=ON` |
| CI | GitHub workflow 依 PACKETVER 矩陣建置：20211103、20200902、20200401、20180620、20151104 | GitHub workflow 測 20100105、20171018 × Main／RE／Zero，加上 20221024、20130724；`.gitlab-ci.yml` 還在呼叫 `./configure`，已經過時 |

細節：[upstream/rathena/build-and-run.md](../55-upstream/556-rathena/build-and-run.md)、[hercules/build-and-run.md](../55-upstream/557-hercules/build-and-run.md)
