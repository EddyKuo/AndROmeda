# rAthena 架構

## 1. 四支伺服器與分工

依 `upstream/rathena/doc/source_doc.txt`（第 2、3、5 節）與各 `src/*` 目錄：

| 伺服器 | 執行檔 | 預設 port（設定檔） | 職責 | 原始碼 |
|---|---|---|---|---|
| login-server | `login-server` | 6900（`conf/login_athena.conf` 的 `login_port`） | 帳號登入驗證、IP ban、帳號層級全域變數（`##`）、web auth token 發放 | `upstream/rathena/src/login/` |
| char-server | `char-server` | 6121（`conf/char_athena.conf` 的 `char_port`） | 角色資料持久化、角色選擇畫面、PIN code、同時兼任 AEGIS 的 inter-server（公會、隊伍、信件、倉庫…） | `upstream/rathena/src/char/` |
| map-server | `map-server` | 5121（`conf/map_athena.conf` 的 `map_port`） | 所有遊戲中的即時行為：移動、戰鬥、技能、NPC script、物品… | `upstream/rathena/src/map/` |
| web-server | `web-server` | 8888（`conf/web_athena.conf` 的 `web_port`） | HTTP API（角色/帳號 UI 設定、公會徽章、露天商店設定、組隊招募） | `upstream/rathena/src/web/` |

`source_doc.txt` 說 AEGIS 原本分 account / char / inter / map 四個服務，rAthena 把 inter 併進 char-server。拓撲為：

```
login-serv  =>  1 - * char-serv, 1 - * map-serv
```

文件中寫 `*` 為 30（1 個 login 可管 30 個 char，每個 char 可管 30 個 map），且 **login-server 和 map-server 從不直接溝通**。

### 連線與通訊方式

`source_doc.txt` 第 3 節把通訊分三類：

1. serv <=> serv（AH, HA, HZ, ZH）：inter-serv 通訊
2. serv <=> client（AC, CA, HC, CH, ZC, CZ）
3. serv <=> console（本機 console 輸入，不用封包）

封包命名前兩個字母代表來源→目的：A=Account(Login)、C=Client、H=Character、I=Inter、S=任意 Server、Z=Zone(Map)（`upstream/rathena/doc/packet_struct_notation.md`）。

### 伺服器互相登入

- char-server 與 map-server 都要用帳號密碼登入上游：`conf/char_athena.conf` 與 `conf/map_athena.conf` 預設 `userid: s1`、`passwd: p1`。
- `sql-files/main.sql` 預設插入一筆 `login` 帳號 `('1', 's1', 'p1', 'S', 'athena@athena.com')`，`sex = 'S'` 代表伺服器帳號。
- char → login：char 送 `0x2710`（`src/char/char_logif.cpp`），login 在 `src/login/loginclif.cpp` 的 `case 0x2710: logclif_parse_reqcharconnec` 處理。
- map → char：map 送 `0x2af8`（`src/map/chrif.cpp`），char 在 `src/char/char_clif.cpp` 的 `case 0x2af8: chclif_parse_maplogin` 處理。也就是說 client 與 map-server 都連到 char-server 的同一個 port，靠第一個封包 ID 分辨。

### IP 設定（給 client 看的位址）

- `conf/char_athena.conf`：`login_ip`（char 連 login 用）、`bind_ip`、`char_ip`（「client 用來連線的 IP，請設成公開 IP」）。
- `conf/map_athena.conf`：`char_ip`、`bind_ip`、`map_ip`（同上，給 client）。
- `conf/subnet_athena.conf`：`subnet: 255.0.0.0:127.0.0.1:127.0.0.1`，給 LAN 內 client 用不同 IP。

## 2. 伺服器間封包（inter-server）

完整文件：`upstream/rathena/doc/packet_interserv.txt`（3068 行，最後更新 20180924）。註明最大封包大小為 0xFFFF（見 `src/common/socket.cpp` 的 `WFIFOSET()`）。

| 區段 | 方向 | ID 範圍（文件中出現的） | 例子 |
|---|---|---|---|
| Login-Char | HA / AH | `0x2712`～`0x2743` | `0x2712` char 請 login 驗證帳號：`<cmd>.W <aid>.L <login_id1>.L <login_id2>.L <sex>.B <ip>.L <request_id>.L`；`0x2713` 回覆；`0x2714` 回報線上人數 |
| Inter-Map（map→char/inter） | ZH | `0x3000`～`0x30A3` | 公會、隊伍、信件、倉庫等請求 |
| Inter-Map（char/inter→map） | HZ | `0x3800`～`0x38A2` | 對應回覆 |
| Char-Map | HZ / ZH | `0x2af8`～`0x2b2f`（另有 `0x2736`） | `0x2af9` 連線 ack、`0x2afd` auth ok、`0x2b00` 人數、`0x2b06` 換 map-server |

map 端處理：`upstream/rathena/src/map/chrif.cpp` 的 `chrif_parse()`，以 `packet_len_table[cmd-0x2af8]` 查長度，無法辨識時交給 `intif_parse`（`upstream/rathena/src/map/intif.cpp`）。char 端 inter 處理在 `upstream/rathena/src/char/inter.cpp` 與 `int_*.cpp`。

## 3. 原始碼模組地圖

### src/common（共用）

依 `source_doc.txt` 第 5 節與實際檔案：

| 模組 | 用途 |
|---|---|
| `core.cpp/.hpp` | 程式進入點；`class Core`、`e_core_status`、`e_core_type` |
| `socket.cpp` | socket 處理、RFIFO/WFIFO 緩衝 |
| `timer.cpp` | 計時器 |
| `database.cpp/.hpp` | YAML 資料庫基底類別 `YamlDatabase`、`TypesafeYamlDatabase`、`TypesafeCachedYamlDatabase` |
| `packets.hpp` | login/char 對 client 的封包 struct 與 `PacketDatabase<T>` 樣板 |
| `mmo.hpp` | 共用結構與常數（多數受 PACKETVER 影響，如 `MAX_CHARS`、`MAX_INVENTORY`） |
| `grfio.cpp` | 讀 GRF（版本 0x01xx、0x02xx）、讀 RSW 水位 |
| `des.cpp` | 為 GRF 修改過的 DES |
| `mapindex.cpp` | 地圖索引（`db/map_index.txt`） |
| `sql.cpp` | MySQL 包裝 |
| `cli.cpp` | 命令列參數（`--help`、`--version`、`--run-once`、`--map-config`、`--grf-path-file`…） |
| `md5calc.cpp`、`random.cpp`、`strlib.cpp`、`showmsg.cpp`、`ers.cpp`、`malloc.cpp`、`nullpo.cpp`、`msg_conf.cpp`、`utils.cpp`、`utilities.cpp`、`winapi.cpp` | 雜項工具 |

### src/login

| 檔案 | 用途 |
|---|---|
| `login.cpp` | 主模組、設定讀取（例：`use_web_auth_token`） |
| `loginclif.cpp` | client ⇔ login 封包；`LoginPacketDatabase` 註冊所有 CA_* 封包 |
| `loginchrif.cpp` | char ⇔ login |
| `logincnslif.cpp` | console |
| `account.cpp` | 帳號持久化（含 web_auth_token 產生） |
| `ipban.cpp`、`loginlog.cpp` | IP ban、登入記錄 |

### src/char

| 檔案 | 用途 |
|---|---|
| `char.cpp` | 主模組 |
| `char_clif.cpp` | client ⇔ char；`CharPacketDatabase` |
| `char_mapif.cpp` | map ⇔ char |
| `char_logif.cpp` | login ⇔ char |
| `char_cnslif.cpp` | console |
| `inter.cpp` | inter-server 入口，分派給 `int_*.cpp` |
| `int_achievement`、`int_auction`、`int_clan`、`int_elemental`、`int_guild`、`int_homun`、`int_mail`、`int_mercenary`、`int_party`、`int_pet`、`int_quest`、`int_storage` | 各系統資料 |

### src/map（最大的一塊）

主要檔案與行數：`clif.cpp` 25,898 行、`script.cpp` 28,660 行、`npc.cpp` 6,383 行。

| 類別 | 檔案 |
|---|---|
| 封包 | `clif.cpp/.hpp`（client 介面）、`clif_packetdb.hpp`（收包表）、`clif_shuffle.hpp`（各 client 的封包 ID 洗牌）、`clif_obfuscation.hpp`（加密 key）、`packets.hpp`、`packets_struct.hpp` |
| 伺服器間 | `chrif.cpp`（char）、`intif.cpp`（inter） |
| 世界 | `map.cpp`（主模組、blocklist、map-server-generator 選項）、`path.cpp`、`navi.cpp`、`unit.cpp` |
| 角色與單位 | `pc.cpp`、`mob.cpp`、`npc.cpp`、`pet.cpp`、`homunculus.cpp`、`mercenary.cpp`、`elemental.cpp` |
| 戰鬥 | `battle.cpp`、`skill.cpp`（＋`skills/`）、`status.cpp` |
| 物品經濟 | `itemdb.cpp`、`storage.cpp`、`trade.cpp`、`vending.cpp`、`buyingstore.cpp`、`searchstore.cpp`、`cashshop.cpp`、`mail.cpp` |
| 社交 | `party.cpp`、`guild.cpp`、`clan.cpp`、`chat.cpp`、`channel.cpp`、`battleground.cpp`、`duel.cpp` |
| 系統 | `achievement.cpp`、`quest.cpp`、`instance.cpp`、`log.cpp`、`date.cpp`、`pc_groups.cpp` |
| 腳本 | `script.cpp`、`script_constants.hpp`（11,092 行）、`npc_chat.cpp`（PCRE）、`mapreg.cpp`、`atcommand.cpp` |

`clif.hpp` 的 `enum send_target` 定義送包目標：`ALL_CLIENT`、`ALL_SAMEMAP`、`AREA`、`AREA_WOS`、`PARTY*`、`GUILD*`、`DUEL*`、`SELF`、`BG*`、`CLAN`。

### src/web

`web.cpp` 用 cpp-httplib 註冊的路由（全部 POST）：

```
/charconfig/load   /charconfig/save
/emblem/download   /emblem/upload
/MerchantStore/load /MerchantStore/save
/party/add /party/del /party/get /party/info /party/list /party/search
/userconfig/load   /userconfig/save
```

驗證：`src/web/auth.cpp` 要求 multipart 欄位 `AuthToken` 與 `AID`，比對 `login` 表的 `web_auth_token` 且 `web_auth_token_enabled = '1'`。token 由 login-server 在登入時產生（`src/login/account.cpp`），透過 `AC_ACCEPT_LOGIN`（0xac4）的 `token` 欄位交給 client（見 network-protocol.md）。

`sql-files/web.sql` 建立 `guild_emblems`、`user_configs`、`char_configs`、`merchant_configs` 四張表。

### 命名慣例（source_doc.txt 第 6、7 節）

- 函式以模組名為前綴（`pc_addspiritball` 在 `pc.cpp`）；struct `s_`、enum `e_`、狀態 `SC_`、技能 `職業縮寫_`（`AL_TELEPORT`）、bonus `SP_`。
- 常用變數：`sd`（session data）、`fd`、`md`（mob）、`nd`（NPC）、`bl`（block list，所有物件共用資料）、`sc`（status change）、`aid`/`cid`/`gid`。
