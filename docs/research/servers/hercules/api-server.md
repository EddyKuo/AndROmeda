# api-server（HTTP API）

## 1. 是什麼

`v2023.04.12` 加入的第四個 server（CHANGELOG 說明：PR #3198，301 個 commit）：

- 目的：支援新版 client 透過 **HTTP** 使用的功能，也可作為第三方工具存取 Hercules 的 API（可用 HPM 外掛擴充）。
- 獨立 process（`bin/api-server`），啟動方式同其他 server（`api-server.sh`／`api-server.bat`、`athena-start`）。
- 預設 port **7121**（`conf/api/api-server.conf` 的 `inter.api_port`）。
- 內建基本防護：依 IP 限制連線數（`ip_connections_limit: 5`）、限制 request／header 大小、`trusted` IP 清單。CHANGELOG 提醒對外公開時應由系統管理者評估是否加反向代理或 WAF。
- HTTP parser 可在 CMake 用 `WITH_HTTP_PARSER` 切換 `http-parser`（預設）或 `llhttp`。其他第三方：`multipart-parser`、cJSON（Conan）、GIFLIB（Conan，驗證 GIF 徽章）。

## 2. 程式結構（`upstream/Hercules/src/api/`）

| 檔案 | 作用 |
|---|---|
| `api.cpp` | `do_init()`，server 主體 |
| `aclif.cpp`／`aclif.h` | client（HTTP）介面：連線、header 解析、驗證、上線玩家表；`aclif.h` 定義 `REQ_*` 旗標與大小限制巨集（`MAX_URL_SIZE 30`、`MAX_BODY_SIZE 100000`、`MAX_REQUEST_SIZE 150000`、`MAX_HEADER_COUNT 20`、`AUTH_TOKEN_SIZE 16`…） |
| `aloginif.cpp` | api ↔ login 連線 |
| `httpparser.cpp`、`httpsender.cpp`、`postheader.cpp`、`mimepart.h` | HTTP 解析／回應、multipart/form-data |
| `urlhandlers.h` | **URL 路由表** |
| `handlers.cpp` | 各 URL 的實作（`HTTP_URL(...)`、`HTTP_DATA(...)`） |
| `jsonparser.cpp`、`jsonwriter.cpp` | JSON |
| `imageparser.cpp` | 公會徽章 BMP／GIF 驗證 |
| `postconst.h` | POST 欄位名稱 |
| `HPMapi.cpp` | HPM 連接層（外掛可用 `addHttpHandler`／`addHttpDataHandler`，見 `aclif.h`） |

CHANGELOG 也提到可改的編譯期巨集在 `src/api/aclif.h`、`src/api/httpsender.h`、`src/api/mimepart.h`、`common/apipackets.h`（官方註明「未文件化、可能有副作用」）。

## 3. 路由（`upstream/Hercules/src/api/urlhandlers.h`）

| Method | URL | 旗標 | 功能 |
|---|---|---|---|
| POST | `/userconfig/load` | `REQ_API` | 讀取使用者設定：表情快捷（`EmotionHotkey`）、`UserHotkey_V2`、`WhisperBlockList` |
| POST | `/userconfig/save` | `REQ_API_AUTH \| REQ_DATA \| REQ_AUTO_CLOSE` | 儲存使用者設定 |
| POST | `/charconfig/load` | `REQ_API_AUTH \| REQ_CHAR_ID` | 角色設定 |
| POST | `/emblem/upload` | `REQ_EMBLEM_UPLOAD` | 上傳公會徽章 |
| POST | `/emblem/download` | `REQ_API_AUTH \| REQ_GUILD_ID \| REQ_VERSION` | 下載公會徽章 |
| POST | `/party/list` | `REQ_API_AUTH \| REQ_CHAR_ID \| REQ_PAGE` | 冒險者仲介所（adventurer agency）列表 |
| POST | `/party/get`、`/party/add`、`/party/del`、`/party/info` | 各自 | 冒險者仲介所操作 |
| GET | `/test/url` | `REQ_DEFAULT` | 測試 |

- 組合旗標：`REQ_API = REQ_ACCOUNT_ID | REQ_WORLD_NAME`；`REQ_API_AUTH = REQ_API | REQ_AUTH_TOKEN`；`REQ_EMBLEM_UPLOAD` 另含 `REQ_GUILD_ID`、`REQ_IMG_TYPE`、`REQ_IMG`、`REQ_CHAR_LOGGED_IN`。
- POST 欄位名稱（`postconst.h`）：`AID`、`WorldName`、`AuthToken`、`GID`、`GDID`、`ImgType`、`Img`、`Version`、`data`、`page`、`MinLV`、`MaxLV`、`Healer`、`Assist`、`Tanker`、`Dealer`、`Type`、`Memo`、`CharName`、`MasterAID`、`QueryAID`。這些是 client 送出的 multipart/form-data 欄位名，server 依此驗證。
- 回應是 JSON，例如 userconfig 以 `{"Type":1, "data":{...}}` 開頭。

## 4. 認證流程

1. 玩家登入 login-server；`PACKETVER >= 20170315` 時 login 回 `AC_ACCEPT_LOGIN2 (0x0AC4)`，內含 16 byte `auth_token`（`upstream/Hercules/src/login/lclif.cpp`）。
2. login 同時把這個 token 透過 `lapiif->connect_user()` 告訴 api-server，api-server 記在上線玩家表（`aclif_add_online_player`）。
3. client 呼叫 HTTP API 時帶 `AID`、`WorldName`、`AuthToken`（需要時加 `GID`），api-server 比對 token、`WorldName` 必須對應已註冊的 char-server（`aclif->char_servers_db`），`GID` 必須是該帳號目前登入的角色。
4. 要拿 char／map 端資料時走 proxy：api → login → char → map（見 [architecture.md](architecture.md)）。

注意：repo 中沒看到 server 告訴 client「API 位址在哪」的機制（login／char／map 原始碼裡找不到相關 URL 欄位），client 如何得知 API 位址需另查 client 端設定（不在此 repo 範圍）。

## 5. 資料落地

- 表情：char-server 寫入 `emotes` 表；預設值在 `conf/emotes.conf`。
- 快捷鍵：hotkey **v2** 寫入 `hotkeys` 表；**v1 不支援**（CHANGELOG）。
- 公會徽章：支援 BMP（靜態）與 GIF（靜態或動畫）；`guild.emblem_data` 改為 `mediumblob`；驗證參數在 `conf/common/emblems.conf`（`max_bmp_guild_emblem_size 1800`、`max_gif_guild_emblem_size 51200`、frames 1–100、24×24）。
- 冒險者仲介所：char-server 新模組 `int_adventurer_agency`，存 `adventurer_agency` 表；**搜尋功能未支援**（CHANGELOG）。
- 相關 SQL 升級檔隨 PR 一併提供（`sql-files/upgrades/`）。

## 6. 其他相關變更（CHANGELOG）

- `v2023.07.12`：可用 `DEBUG_ONLINEDB_LOG`（`aclif.c`，現在為 `aclif.cpp`）記錄登入／登出；`remove_disconnected_delay` 預設從 5000 改為 50000。
- `v2024.08`：autotrader 等 standalone 角色不再送給 api-server；修正 char／login 上線清單不同步導致 api token 失效。
- `v2023.04.12`：login-server token 產生方式更新以配合 api-server；`console_msg_log` 擴及所有 server（`log/api-msg_log.log`）。
