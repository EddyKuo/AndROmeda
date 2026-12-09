# 設定檔（`conf/`）

## 1. 格式：libconfig

Hercules 的設定與資料庫幾乎全用 **libconfig** 語法（`key: value`、`{ }` 群組、`( )` list、`[ ]` array，`//` 與 `/* */` 註解）。
解析器是 Hercules 改過的 `upstream/Hercules/3rdparty/libconfig`，經 `upstream/Hercules/src/common/conf.cpp` 包裝成 `libconfig->...` interface。

兩個擴充語法：

- **`@include "path"`**：把另一檔內容就地展開。`upstream/Hercules/doc/global_configuration.md` 說明：`@include` 會先找 `conf/import/include/<SERVERNAME>/<路徑>`，找到就**取代**原檔（原檔不再載入）；`<SERVERNAME>` 是 `login-server`、`char-server`、`map-server`（Windows 帶 `.exe`）。可用來讓單一 server 使用不同 SQL 設定。
- **`import: "conf/import/xxx.conf"`**：每個主設定檔最後都有這行，讀完原檔後再讀 import 檔覆寫。`upstream/Hercules/conf/readme.txt` 的建議：只把改過的值寫進 `conf/import/`，更新 repo 時就不會衝突。範本在 `upstream/Hercules/conf/import-tmpl/`，CMake configure 時自動複製到 `conf/import/`。

## 2. 目錄結構

| 路徑 | 用途 |
|---|---|
| `conf/login/login-server.conf` | login-server |
| `conf/char/char-server.conf` | char-server |
| `conf/map/map-server.conf` | map-server（`@include conf/map/maps.conf` 地圖清單） |
| `conf/map/battle.conf` → `conf/map/battle/*.conf` | 遊戲平衡參數（battle config），`battle_configuration` 底下 `@include` 20 個子檔：battle、client、drops、exp、gm、guild、battleground、elemental、items、monster、party、pet、homunc、player、skill、status、feature、limits、mercenary、roulette、misc |
| `conf/map/script.conf`、`conf/map/logs.conf` | script 引擎設定、map log 設定 |
| `conf/map/help.txt`、`charhelp.txt` | `@help` 文字 |
| `conf/api/api-server.conf`、`api_network.conf` | api-server |
| `conf/common/inter-server.conf` | inter-server 共用：SQL 表名對照（`database_names`）、reconnect、`party_share_level` |
| `conf/common/socket.conf` | 連線：`stall_time`、`ip_rules`、`ddos`（interval／count／autoreset） |
| `conf/common/map-index.conf` | map index |
| `conf/common/emblems.conf` | 公會徽章驗證（BMP 最大 1800 bytes、GIF 最大 51200 bytes、1–100 frames、24×24）；透過 `extraconf` interface 由多個 server 共用 |
| `conf/global/console.conf`、`sql_connection.conf` | 每個 server 都 `@include` 的共用設定 |
| `conf/network.conf` | `lan_subnets`（LAN 用戶看到 LAN IP）、`allowed`（可連入的 char/map IP）、`trusted` |
| `conf/plugins.conf` | 要載入的 HPM 外掛清單 `plugins_list` |
| `conf/groups.conf` | 玩家群組（GM 等級、可用 atcommand、permissions、繼承） |
| `conf/atcommand.conf` | atcommand 別名等 |
| `conf/messages.conf` | server 訊息表（以 `MSGTBL_` enum 從原始碼存取，見 `common/msgtable.h`），import 到 `conf/import/msg_conf.txt` |
| `conf/storage.conf` | **HUSS**（Hercules Ultimate Storage System，`v2026.07`）：可定義多個倉庫，每個有 `Id`、送給 client 的 `Name`、script 用 `Constant`、`Capacity`（預設只有 Id 1 "Main Storage" 600 格） |
| `conf/channels.conf`、`clans.conf`、`battlegrounds.conf`、`emotes.conf` | 頻道、氏族、戰場、預設表情（emotes 由 char-server `@include`，給 api-server 的 userconfig 用） |
| `conf/grf-files.txt` | GRF 路徑與 `data_dir`（給 grfio／mapcache 用） |

## 3. 各 server 主要設定

### login-server（`conf/login/login-server.conf`）

- `inter.login_port: 6900`
- `log.log_login`、`date_format`
- `users_count`：server 清單人數顏色門檻（low 200／medium 500／high 1000）
- `account`：`new_account`（`_M`／`_F` 註冊）、`allowed_regs`、`time_allowed`、`use_MD5_passwords`、`ipban`（含 `dynamic_pass_failure`）
- `permission`：`group_id_to_connect`、`min_group_id_to_connect`、**`check_client_version`／`client_version_to_connect: 20`**、**`check_client_flags: true`**、`report_client_flags_error`、`hash`（MD5 client hash）、`DNS_blacklist`
  → 這幾項與 client 相關，見 [client-facing-notes.md](client-facing-notes.md)。

### char-server（`conf/char/char-server.conf`）

- `server_name: "Hercules"`、`wisp_server_name`、`guild_exp_rate`
- `inter`：`userid/passwd`（`s1`/`p1`）、`login_port 6900`、`char_port 6121`
- `permission`：`enable_char_creation`、`display_new`、`max_connect_user`、`server_type`、`maintenance_min_group_id`
- `player.new`：`start_point_re`（`iz_int` 18,27）、`start_point_pre`（`new_1-1` 53,111）、`start_items`、`zeny`
- `player.name`：`name_letters`、`name_option`、`use_aegis_rename`
- `player.deletion`：`level`、`delay`（86400 秒）、`use_aegis_delete`
- 另有 pincode 等區段。

### map-server（`conf/map/map-server.conf`）

- `inter`：`char_port 6121`、`map_port 5121`
- `database.db_path: "db"`、`autosave_time`、`minsave_time`、`save_settings`
- `use_grf: false`、`default_language: "English"`、`enable_spy`

### api-server（`conf/api/api-server.conf`）

- `remove_disconnected_delay: 50000`、`ip_connections_limit: 5`
- `inter`：`login_port 6900`、`char_port 6121`、`api_port 7121`
- `api_network.conf`：`lan_subnets`、`allowed` 註明「Unused. For future usage」；`trusted` 可繞過連線數限制（預設 `127.0.0.1:255.0.0.0`）。

## 4. battle config 中跟 client 有關的

`conf/map/battle/client.conf`：`packet_obfuscation`（0 關／1 選擇性／2 強制，預設 2）、`min/max_hair_style`、`min/max_hair_color`、`min/max_cloth_color`、`min/max_body_style`（client 的染色／髮型範圍）、`area_size`、`max_walk_path`、`max_lv`、`display_version`、`display_status_timers`、`ping_timer_inverval`、`show_tip_window`、`client_emblem_max_blank_percent` 等。

`conf/map/battle/feature.conf`：功能開關，很多註明了所需 client 日期（列表在 [client-facing-notes.md](client-facing-notes.md)）。

## 5. 編譯期設定（不是 conf，但常需要改）

- `upstream/Hercules/src/config/core.h`：`AUTOLOOTITEM_SIZE`、`OFFICIAL_WALKPATH`、`CONSOLE_INPUT`、`AUTOTRADE_PERSISTENCY`，以及註解掉的 `ENABLE_CASHSHOP_PREVIEW_PATCH`、`ENABLE_OLD_CASHSHOP_PREVIEW_PATCH`、`ENABLE_RODEX_ACCOUNT_MAIL_RE_PATCH` 等。
- `upstream/Hercules/src/config/renewal.h`：`RENEWAL` 及子開關 `RENEWAL_CAST`、`RENEWAL_DROP`、`RENEWAL_EXP`、`RENEWAL_LVDMG`、`RENEWAL_EDP`、`RENEWAL_ASPD`。
- `upstream/Hercules/src/common/mmo.h`：`PACKETVER` 與 `MAX_*` 上限（`MAX_CHARS`、`MAX_INVENTORY`、`MAX_STORAGE`、`MAX_LEVEL`…）。
- `upstream/Hercules/src/config/classes/general.h`：`CLASSIC_AUTOSPELL_LIST` 等。
