# 設定（執行期 conf/ 與編譯期 src/config/）

rAthena 的設定分兩層：

1. **執行期**：`upstream/rathena/conf/` 下的文字檔與 YAML，改完重啟（部分可 reload）即生效。
2. **編譯期**：`upstream/rathena/src/config/*.hpp` 與 `upstream/rathena/src/custom/defines_*.hpp` 的巨集，改了要重新編譯。**client 版本（PACKETVER）屬於這一層。**

## 1. import 覆寫機制

`upstream/rathena/conf/readme.md`、`upstream/rathena/db/readme.md`：把「只有改動的設定」放進 `conf/import/`、`db/import/`，主檔不動，更新 rAthena 時就不會有 git 衝突。`import/` 由 `make import`（或 `make server`）從 `*-tmpl` 複製產生。

| import 檔 | 覆寫對象 |
|---|---|
| `conf/import/login_conf.txt` | `login_athena.conf` |
| `conf/import/char_conf.txt` | `char_athena.conf` |
| `conf/import/map_conf.txt` | `map_athena.conf`（也可加 `map:` 行增加地圖） |
| `conf/import/inter_conf.txt` | `inter_athena.conf` |
| `conf/import/log_conf.txt` | `log_athena.conf` |
| `conf/import/battle_conf.txt` | `conf/battle/*.conf` 全部 |
| `conf/import/packet_conf.txt`、`script_conf.txt`、`web_conf.txt`、`groups.yml`、`atcommands.yml`、`inter_server.yml` | 對應主檔 |
| `db/import/*.yml` | 對應 DB（YAML 的 `Footer.Imports` 最後一項通常就是 `db/import/xxx.yml`） |

每個主 conf 檔最後都有 `import: conf/import/xxx.txt`。

## 2. 主要 conf 檔

| 檔案 | 重點（預設值） |
|---|---|
| `conf/login_athena.conf` | `login_port: 6900`、`new_account: no`（`_M/_F` 註冊）、`use_MD5_passwords: no`、`ipban_*`（密碼失敗 5 分鐘內 7 次 → 封鎖 5 分鐘）、`client_hash_check: off` 與 `client_hash:`（見 client-facing-notes.md）、`use_web_auth_token: yes`、`disable_webtoken_delay: 10000`、`chars_per_account`、`vip_group: 5` |
| `conf/char_athena.conf` | `userid/passwd: s1/p1`、`server_name: rAthena`、`char_port: 6121`、`start_point`（Renewal：`iz_int`…；`start_point_pre`：`new_1-1`…；`start_point_doram`：`lasa_fild01`）、`start_items`、`pincode_enabled: yes`、`char_del_delay: 86400`、`char_move_enabled`、`default_map: prontera,156,191`、`char_name_letters` 等 |
| `conf/map_athena.conf` | `userid/passwd: s1/p1`、`char_port: 6121`、`map_port: 5121`、`db_path: db`、`use_grf: no`、`autosave_time: 300`、`motd_txt`、`charhelp_txt`、`channel_conf`；`import: conf/maps_athena.conf` |
| `conf/maps_athena.conf` | 1265 行 `map:`，列出要載入的地圖 |
| `conf/grf-files.txt` | `grf:` 與 `data_dir:`（預設全部註解），給 `use_grf: yes` 與 mapcache 工具用 |
| `conf/inter_athena.conf` | 各 server 的 DB 連線（全部預設 `127.0.0.1:3306`、`ragnarok/ragnarok`）、`start_status_points: 48`、`emblem_woe_change`、`emblem_transparency_limit: 80`、所有資料表名稱 |
| `conf/inter_server.yml` | `INTER_SERVER_DB`：額外倉庫定義（預設 `ID: 0, Name: "Storage", Table: storage`） |
| `conf/packet_athena.conf` | `debug`、`stall_time: 60`、`enable_ip_rules`、`order: deny,allow`、DDoS 保護（`ddos_interval: 3000`、`ddos_count: 5`、`ddos_autoreset: 600000`）、DNS 黑名單（`dnsbl_enabled: no`、`dnsbl_servers: bl.blocklist.de`）。DNSBL 原本是 `login_athena.conf` 的 `use_dnsbl`，自 `1c3305835`（2026-12-02）起移到這裡，改由 `src/common/socket.cpp` 對所有連線檢查，不再只限 login-server |
| `conf/subnet_athena.conf` | `subnet: 255.0.0.0:127.0.0.1:127.0.0.1` |
| `conf/web_athena.conf` | `web_port: 8888`、`print_req_res`、`allow_gifs: yes`、`allowed_origin_cors` |
| `conf/script_athena.conf` | `warn_func_mismatch_paramnum`、`check_cmdcount: 655360`、`check_gotocount: 2048`、`input_max_value: 10000000` |
| `conf/log_athena.conf` | `enable_logs: 0xFFFFFFFF`、`sql_logs: yes`、各 log 表名（`atcommandlog`、`chatlog`、`picklog`、`zenylog`…） |
| `conf/groups.yml` | 權限群組：0 Player、1 Super Player、2 Support、3 Script Manager、4 Event Manager、5 VIP、10 Law Enforcement、99 Admin |
| `conf/atcommands.yml` | atcommand 別名設定（`doc/atcommands.txt` 為說明） |
| `conf/channels.conf` | 頻道系統（`channel_config: { ... }` libconfig 格式） |
| `conf/msg_conf/` | 伺服器訊息：`login_msg.conf`、`char_msg.conf`、`web_msg.conf`、`map_msg.conf` 及多語系 `map_msg_{chn,frn,grm,idn,mal,por,rus,spn,tha}.conf` |
| `conf/motd.txt`、`conf/charhelp.txt`、`conf/valkyrie_sample.cfg` | 其他 |

### conf/battle/（遊戲機制）

`battle.conf`、`battleground.conf`、`client.conf`、`drops.conf`、`exp.conf`、`feature.conf`、`gm.conf`、`guild.conf`、`homunc.conf`、`instance.conf`、`items.conf`、`misc.conf`、`monster.conf`、`party.conf`、`pet.conf`、`player.conf`、`skill.conf`、`status.conf`。由 `conf/battle_athena.conf` 匯入。

- `client.conf`、`feature.conf` 跟 client 能力直接相關，整理在 client-facing-notes.md。
- `source_doc.txt` 說明：battle_config 可在執行期用 `@setbattleflag` 改，`#define` 巨集則較穩定但要重編。

## 3. 編譯期設定（`upstream/rathena/src/config/`）

`src/config/core.hpp` 先 include `custom/defines_pre.hpp`，最後 include `packets.hpp`、`renewal.hpp`、`secure.hpp`、`classes/general.hpp`。

### core.hpp 重點巨集

| 巨集 | 預設 | 說明 |
|---|---|---|
| `AUTOLOOTITEM_SIZE` | 10 | @autolootid 清單上限 |
| `OFFICIAL_WALKPATH` | 開 | 官方走路路徑規則 |
| `CELL_NOSTACK`、`CIRCULAR_AREA` | 關 | 格子堆疊限制、圓形範圍判定（註解說 client 端範圍判定一律是圓形，AEGIS 伺服器多為方形） |
| `BOUND_ITEMS` | 開 | 公會/隊伍綁定物品 |
| `HP_SP_TABLES` | 開 | 使用 `job_basepoints.yml` |
| `VIP_ENABLE` | 關 | VIP 系統（`MIN_STORAGE 300`、`MAX_CHAR_VIP 6`） |
| `SCRIPT_COMMAND_DEPRECATION`、`SCRIPT_CONSTANT_DEPRECATION` | 開 | 腳本過時警告 |
| `ENABLE_CASHSHOP_PREVIEW_PATCH`、`ENABLE_OLD_CASHSHOP_PREVIEW_PATCH` | 關 | 搭配 client 的 Nemo patch「ExtendCashShopPreview」「ExtendOldCashShopPreview」 |
| `DEPRECATED_WINDOWS_SUPPORT`、`DEPRECATED_COMPILER_SUPPORT` | 關 | |

### packets.hpp

`PACKETVER`、`PACKETVER_RE`、`PACKET_OBFUSCATION`、`PACKET_OBFUSCATION_KEY1~3`、`PACKET_OBFUSCATION_WARN`、`OFFICIAL_GUILD_STORAGE`（PACKETVER ≥ 20131223）、`DUMP_UNKNOWN_PACKET`、`DUMP_INVALID_PACKET`。詳見 network-protocol.md。

### renewal.hpp

`PRERE` 未定義時開啟：`RENEWAL`、`RENEWAL_CAST`、`RENEWAL_DROP`、`RENEWAL_EXP`、`RENEWAL_LVDMG`、`RENEWAL_ASPD`、`RENEWAL_STAT`。`./configure --enable-prere=yes` 會加 `-DPRERE` 一次全關。

`src/config/const.hpp`：Renewal 時 `DBPATH` 為 `"re/"`，否則 `"pre-re/"`；`DBIMPORT` 為 `"import"`。

### secure.hpp

`SECURE_NPCTIMEOUT`（NPC 對話閒置逾時）：input 180 秒、menu 60 秒、next 60 秒，檢查間隔 1 秒。

### classes/general.hpp

`MAGIC_REFLECTION_TYPE 1` 等職業相關設定。
