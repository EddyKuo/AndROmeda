# Hercules 架構

## 1. 四個 server process

| Process | 原始碼 | 預設 port | 角色 |
|---|---|---|---|
| `login-server` | `upstream/Hercules/src/login/` | 6900（`conf/login/login-server.conf` 的 `inter.login_port`） | 帳號認證、server 清單、ipban、DNSBL、client hash／flags 檢查、發 auth token |
| `char-server` | `upstream/Hercules/src/char/` | 6121（`conf/char/char-server.conf`） | 角色選擇／建立／刪除、pincode、inter-server（公會、隊伍、信件、RoDEX、倉庫、寵物、傭兵…）資料存取 |
| `map-server` | `upstream/Hercules/src/map/` | 5121（`conf/map/map-server.conf`） | 遊戲邏輯：地圖、移動、戰鬥、技能、狀態、物品、NPC script、atcommand… |
| `api-server` | `upstream/Hercules/src/api/` | 7121（`conf/api/api-server.conf`） | HTTP 服務，給新版 client 的 Web API（見 [api-server.md](api-server.md)） |

Server 類型列舉在 `upstream/Hercules/src/common/core.h`：`SERVER_TYPE_LOGIN=0x1`、`CHAR=0x2`、`MAP=0x4`、`API=0x8`（外掛用來宣告適用哪些 server）。

### 連線關係

```
          ┌──────────── client (Ragexe) ────────────┐
          │ TCP 6900        │ TCP 6121    │ TCP 5121 │ HTTP 7121
          ▼                 ▼             ▼          ▼
     login-server ◄── char-server ◄── map-server   api-server
          ▲   (char 連 login)   (map 連 char)          │
          └──────────── api-server 連 login ───────────┘
```

- char-server 以帳號 `s1`／`p1`（`login` 表中 sex=`S` 的帳號）連到 login-server；map-server 用同樣方式連 char-server（README 的 troubleshooting 也提到預設 `s1/p1` 的警告）。
- api-server 只直接連 login-server（`upstream/Hercules/src/api/aloginif.cpp`），要找 char／map 的資料時走 **proxy 鏈**：api → login（`upstream/Hercules/src/login/lapiif.cpp` 的 `lapiif_parse_fromapi_api_proxy`）→ char（`upstream/Hercules/src/char/capiif.cpp`）→ map（`upstream/Hercules/src/map/mapiif.cpp`）。

### Server 間封包 ID 範圍

`upstream/Hercules/src/common/packets.h` 定義了各通道的封包 ID 範圍（長度表分開存）：

| 通道 | 範圍 | 長度表 |
|---|---|---|
| client ↔ server | `0x0064`–`0x0F00` | `common/packets_len.h`（依 client 類型／年份選檔） |
| intif（map→char） | `0x3800`–`0x3900` | `common/packets_intif_len.h` |
| inter（char→map） | `0x3000`–`0x30A0` | `common/packets_inter_len.h` |
| chrif | `0x2AF8`–`0x2B35` | `common/packets_chrif_len.h` |

另外 login 有兩個 Hercules 自訂封包：`0x2710 CA_CHARSERVERCONNECT`、`0x2720 CA_APISERVERCONNECT`（`upstream/Hercules/src/login/packets_ca_struct.h`）。
server 間的 struct 定義散在 `common/charloginpackets.h`、`common/charmappackets.h`、`common/mapcharpackets.h`、`common/packets_struct.h`、各 server 的 `apipackets.h`。

## 2. `src/` 目錄

| 目錄 | 內容 |
|---|---|
| `src/common/` | 共用基礎：`core.cpp`（`main()`）、`socket.cpp`、`timer.cpp`、`db.cpp`（DBMap／VECTOR）、`sql.cpp`、`conf.cpp`（libconfig 包裝）、`memmgr.cpp`、`ers.*`（Entry Recycling System，2026-10 改寫成 template class）、`fifo_buffer.*`、`grfio.cpp`（讀 GRF）、`mapindex.cpp`、`des.cpp`、`md5calc.cpp`、`HPM.cpp`、`packets*.h`、`mmo.h`（PACKETVER 與大量上限常數）、`chunked/`（大封包分段傳送） |
| `src/config/` | 編譯期開關：`core.h`（雜項功能開關、`HERCULES_VERSION 202610002`）、`renewal.h`（RENEWAL 子開關）、`const.h`（`DBPATH`）、`secure.h`、`classes/general.h` |
| `src/login/` | `login.cpp`、`lclif.cpp`（client 封包，struct 化）、`account.cpp`（SQL 帳號）、`ipban.cpp`、`loginlog.cpp`、`lapiif.cpp`（api 介面） |
| `src/char/` | `char.cpp`、`inter.cpp` 與一堆 `int_*.cpp`（guild、party、mail、rodex、storage、quest、achievement、clan、homun、mercenary、elemental、pet、auction、userconfig、adventurer_agency）、`pincode.cpp`、`geoip.cpp`、`loginif.cpp`、`mapif.cpp`、`capiif.cpp` |
| `src/map/` | 遊戲本體。最大的檔：`clif.cpp`（client 介面）、`script.cpp`、`skill.cpp`、`status.cpp`、`pc.cpp`、`battle.cpp`；另有 `packets.h`、`packets_struct.h`、`packets_shuffle_*.h`、`packets_keys_*.h`、`messages_*.h` |
| `src/api/` | HTTP server：`aclif.cpp`、`httpparser.cpp`、`handlers.cpp`、`urlhandlers.h`、`jsonparser.cpp`／`jsonwriter.cpp`、`imageparser.cpp` |
| `src/plugins/` | 外掛：`HPMHooking`、`sample`、`httpsample`、`db2sql`、`mapcache`、`constdb2doc`、`generate-translations`、`script_mapquit`、`test_equippos` |
| `src/test/` | 單元測試：`test_base62.cpp`、`test_chunked.cpp`、`test_libconfig.cpp`、`test_spinlock.cpp` |

## 3. Interface（函式指標表）設計

Hercules 幾乎所有模組都包成「interface struct」：

- 每個模組有一個 `struct xxx_interface`，裡面全是函式指標與狀態欄位，例如 `upstream/Hercules/src/map/clif.h` 結尾：
  ```c
  void clif_defaults(void);
  HPShared struct clif_interface *clif;
  ```
- `xxx_defaults()` 把實作（`static` 函式）填進去；呼叫端一律寫 `clif->xxx(...)`、`pc->xxx(...)`、`sockt->xxx(...)`。
- 好處：外掛可以把任何指標換掉，或透過 `HPMHooking` 掛 pre/post hook（見 [plugins-hpm.md](plugins-hpm.md)）。map 的 header 裡 `HPShared struct` 宣告就有 51 個。
- `tools/validateinterfaces.py` 會檢查 interface 的定義與 defaults 是否一致（CI 的 `travis.sh build` 會先跑它）。

## 4. 啟動與主迴圈

`upstream/Hercules/src/common/core.cpp` 的 `main()`：

1. 初始化 memmgr、showmsg、nullpo、cmdline（命令列參數）、sysinfo。
2. `Sql_Init()`、thread、`DB->init()`、signals、timer、rnd、console、`HCache`、**`HPM->init()`**、`sockt->init()`、**`packets->init()`**（載入封包長度表）。
3. 呼叫各 server 自己的 `do_init()`（例如 `upstream/Hercules/src/api/api.cpp`）。
4. 主迴圈：
   ```c
   while (core->runflag != CORE_ST_STOP) {
       int next = timer->perform(timer->gettick_nocache());
       sockt->perform(next);
   }
   ```
   單執行緒的 timer＋socket 事件迴圈；Linux 可用 `ENABLE_EPOLL`（CMake 選項）。
5. 結束時 `do_final()`、`HPM->final()` 等依序收尾。

## 5. map-server 的 client 封包處理（概要）

詳見 [network-protocol.md](network-protocol.md)。重點：

- `clif.cpp` 內的 `packetdb_loaddb()` 把 `map/packets.h`＋`map/packets_shuffle_*.h` 以 `packet(id, handler, offsets...)` 巨集展開成 `packet_db[]`，同時載入 obfuscation key。
- `clif_parse()` 依 `packets->db[cmd]` 決定長度，必要時先解密封包 ID，再呼叫 handler；未登入時只接受 `pWantToConnection`，未載入地圖時只接受 `pLoadEndAck`。
- 送出方向多數已改成 `struct PACKET_ZC_xxx` + `HEADER_ZC_xxx`，struct 定義在 `map/packets_struct.h`。

## 6. 其他基礎元件

- 記憶體管理：`MEMORY_MANAGER`（CMake）可選 `builtin`（預設）、`none`、`memwatch`、`dmalloc`、`gcollect`、`bcheck`。
- 大封包：`src/common/chunked/rfifo.h`、`wfifo.h` 提供 chunked 封包（2023-04 為 api-server 引入，server↔server 與 client↔server 都可用）。
- 第三方：`3rdparty/libconfig`（Hercules 有改過，所以沒換成 Conan 版）、`http-parser`／`llhttp`（api-server 用，CMake `WITH_HTTP_PARSER` 切換）、`multipart-parser`、`mt19937ar`；Conan 管 cJSON、mariadb-connector-c、pcre、zlib、giflib、（選用）libbacktrace（`upstream/Hercules/conanfile.py`）。
