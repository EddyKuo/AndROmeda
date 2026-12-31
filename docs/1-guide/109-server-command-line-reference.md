# 109 伺服器與測試工具命令列參考

這份列出 C# 那一側所有能從外面調的東西：四支執行檔的參數、`ro_server` 的設定鍵、環境變數，以及 `ro_server/tools` 的腳本和 rAthena Docker 的指令。第一次安裝請看 [102 ro_server 使用說明](102-ro-server-quickstart.md)；程式為什麼這樣設計見 [258 ro_server 設計](../2-dev/25-programs/258-ro-server-design.md) 和 [259 測試工具設計](../2-dev/25-programs/259-server-test-tools-design.md)。

指令都在 repo 根目錄（`<repo>`）執行，範例用 PowerShell。

## 1. 執行檔在哪裡

| 程式 | 原始碼（`ro_server/` 底下） | Release 建置後的位置（`<repo>/build/ro_server/bin/` 底下） |
| --- | --- | --- |
| `ro_server.exe` | `src/RoServer.Host` | `RoServer.Host/Release/net10.0/ro_server.exe` |
| `ro_bot.exe` | `tools/RoServer.Bot` | `RoServer.Bot/Release/net10.0/ro_bot.exe` |
| `ro_diff.exe` | `tools/RoServer.Diff` | `RoServer.Diff/Release/net10.0/ro_diff.exe` |
| `ro_proxy.exe` | `tools/RoServer.Proxy` | `RoServer.Proxy/Release/net10.0/ro_proxy.exe` |

Debug 建置把路徑裡的 `Release` 換成 `Debug`。下面的範例先設好變數：

```powershell
$bin   = 'build/ro_server/bin'
$srv   = "$bin/RoServer.Host/Release/net10.0/ro_server.exe"
$bot   = "$bin/RoServer.Bot/Release/net10.0/ro_bot.exe"
$diff  = "$bin/RoServer.Diff/Release/net10.0/ro_diff.exe"
$proxy = "$bin/RoServer.Proxy/Release/net10.0/ro_proxy.exe"
```

### 1.1 四支程式共同的規則

- 選項寫成 `--名稱 值`，中間用空格，不支援 `--名稱=值`。
- 大小寫要一樣。同一個選項寫兩次時，用第一個。
- **三支工具打錯選項不會報錯**，會被忽略。結果跟預期不同時，先檢查拼字。
- 只有 `ro_server` 有 `--help`。
- 三支工具的選項寫在最後、後面沒有值時，用預設值。需要數字的地方寫了別的文字，程式會丟例外結束。
- 未處理的例外會把堆疊印到 stderr，結束碼不是 0。

## 2. `ro_server`

### 2.1 參數

| 寫法 | 需要資料庫 | 作用 |
| --- | --- | --- |
| （不加參數） | 是 | 套用資料庫遷移、載入資料和腳本、開三個連接埠，直到 Ctrl+C |
| `--help` | 否 | 列出參數，然後結束。不認得的選項會說是哪一個，以結束碼 2 結束，不會開伺服器（2026-12-30 以前是忽略後照常開） |
| `--config FILE` | | 改讀這個設定檔。沒寫就讀 `ro_server/conf/ro_server.json`。檔案不存在會直接結束 |
| `--mcp` | | 這次啟動打開 server MCP。設定檔寫關閉也會打開 |
| `--content-reload` | | 監看 C# 內容的 DLL 和外掛資料夾，檔案換掉就重新載入。等於把 `ContentHotReload` 和 `Plugins.HotReload` 設為 true |
| `--script-check` | 否 | 編譯所有 NPC 腳本並列出問題，然後結束 |
| `--script-mode dev\|strict` | 否 | 只配合 `--script-check`，預設 `dev`。`strict` 把有問題的 NPC 當成錯誤 |
| `--json FILE` | 否 | 只配合 `--script-check`，把結果寫成 JSON |
| `--script-disasm OUTDIR` | 否 | 把編譯後的腳本反組譯成文字，寫進資料夾，然後結束 |
| `--rathena-log FILE` | 否 | 只配合 `--script-disasm`，跟 rAthena 輸出的反組譯記錄比對 |
| `--digest FILE` | 否 | 只配合 `--script-disasm`，跟存好的摘要比對 |
| `--migrate` | 是 | 只套用資料庫遷移，然後結束 |
| `--add-account USER PASS M\|F [GROUP]` | 是 | 建一個帳號。`GROUP` 預設 0 |
| `--add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]` | 是 | 建 `PREFIX1`～`PREFIXCOUNT`，性別都是 M。已經存在的跳過 |
| `--add-char USER NAME [MAP X Y]` | 是 | 在帳號下建一個初心者。`MAP X Y` 三個都寫才有效，否則用 `StartMap`／`StartX`／`StartY` |

一次只做一件事。同時寫了好幾個動作時，照這個順序只做第一個：`--script-check` → `--script-disasm` → `--migrate` → `--add-account` → `--add-accounts` → `--add-char` → 啟動伺服器。

需要資料庫的動作都會先套用遷移，所以單獨下 `--add-account` 也會把資料表建好。

`GROUP` 是 rAthena `conf/groups.yml` 的群組編號，決定能用哪些 GM 指令：0 是一般玩家，99 是全部指令。`ITERATIONS` 是密碼雜湊的迭代次數，預設用設定檔的 `PasswordIterations`（600000）。建大量機器人帳號時寫 10000 會快很多，正式帳號不要改低。

### 2.2 結束碼

| 結束碼 | 情況 |
| --- | --- |
| 0 | 正常結束（含 Ctrl+C）；`--script-check` 沒有錯誤；`--script-disasm` 沒有比對，或比對一致 |
| 1 | `--script-check` 有錯誤；`--script-disasm` 比對不一致；`--add-char` 沒有空的角色格 |
| 2 | `--add-account`、`--add-accounts` 的參數不夠或格式不對 |
| 其他非 0 | 未處理的例外：設定檔不存在、連不上資料庫、連接埠被占用、`--add-char` 找不到帳號等 |

### 2.3 範例

```powershell
& $srv --migrate                                      # 建資料表
& $srv --add-account myname mypass M 99               # GM 帳號
& $srv --add-char myname MyHero prontera 156 191      # 指定起點
& $srv --add-accounts bot 200 secret 99 10000         # 給 ro_bot 用的 200 個帳號
& $srv --mcp                                          # 啟動，並打開 server MCP
& $srv --config build/test/ro_server.json             # 用另一份設定啟動
& $srv --script-check --script-mode strict --json build/script-check.json
& $srv --script-disasm build/disasm                   # 看腳本編譯成什麼
```

## 3. `ro_server` 的設定檔

### 3.1 檔案怎麼讀

預設檔案是 `ro_server/conf/ro_server.json`。沒寫的鍵用程式裡的預設值，定義在 `ro_server/src/RoServer.Bootstrap/ServerConfig.cs`。

- 鍵名不分大小寫，可以寫 `//` 註解。最後一個項目後面不能有逗號。
- 不認得的鍵會被忽略，不會提醒。
- 有上下限的數值超出範圍時，會改成最接近的上限或下限。
- 改完要重新啟動。

**相對路徑從哪裡算起**：程式先從目前資料夾往上找，再從執行檔所在資料夾往上找，找到 `RoServer.slnx`（或 `ro_server/RoServer.slnx`）的那個 `ro_server` 資料夾就是基準。都找不到時用目前資料夾。下表的相對路徑都以這個資料夾為準。

### 3.2 連線

| 鍵 | 預設 | 範圍 | 作用 |
| --- | --- | --- | --- |
| `BindIp` | `127.0.0.1` | IP | 三個服務綁哪個位址。給區網連時設 `0.0.0.0` |
| `PublicIp` | `127.0.0.1` | IP | 告訴 client「char 和 map 在哪裡」的位址。給區網連時設本機的區網 IP |
| `LoginPort` | 7900 | 連接埠 | login 服務 |
| `CharPort` | 7121 | 連接埠 | char 服務 |
| `MapPort` | 7122 | 連接埠 | map 服務 |
| `ServerName` | `ro_server` | 文字 | 選伺服器畫面顯示的名稱 |

### 3.3 資料庫與存檔

| 鍵 | 預設 | 範圍 | 作用 |
| --- | --- | --- | --- |
| `Database` | `Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database=ro` | Npgsql 連線字串 | PostgreSQL 的位址、帳號和資料庫名稱 |
| `PasswordIterations` | 600000 | 正整數 | 新密碼的 PBKDF2-HMAC-SHA256 迭代次數。每筆密碼會記下自己的次數，改這個值不影響舊帳號 |
| `AutosaveSeconds` | 60 | 正整數 | 每隔幾秒把線上角色存檔 |

### 3.4 資料來源

| 鍵 | 預設 | 作用 |
| --- | --- | --- |
| `RathenaPath` | `rathena` | rAthena 的資料夾，會讀裡面的 `db/`、`conf/`、`npc/`，以及幾個 `src/` 裡的常數檔 |
| `PacketLengths` | `../protocol/packet_lengths_20260219.txt` | 封包長度表 |
| `LoadNpcs` | true | false 時不載入 NPC 腳本，啟動快很多，但地圖上沒有 NPC、傳點和魔物 |
| `ScriptMode` | `dev` | `dev` 遇到有問題的 NPC 只停用那一個；`strict` 會讓啟動失敗 |
| `ContentEnabled` | true | 載入 C# 內容（`RoServer.Content`） |
| `ContentPath` | `../build/ro_server/bin/RoServer.Content/Debug/net10.0` | 熱重載時監看的資料夾 |
| `ContentHotReload` | false | 監看 `ContentPath`，DLL 換掉就重新載入 |

自己的覆寫資料固定放在 `ro_server/data/import/`，沒有設定鍵可以改位置。

### 3.5 新角色與上限

| 鍵 | 預設 | 範圍 | 作用 |
| --- | --- | --- | --- |
| `StartMap`／`StartX`／`StartY` | `prontera`／156／191 | 地圖與格子 | `--add-char` 沒寫地圖時的起點；角色最後所在的地圖和存檔點都不存在時，也會送到這裡。client 創角的起點在 `data/import/conf/char_conf.txt` |
| `MaxCharacters` | 15 | 1～255 | 每個帳號的角色格數。repo 的設定檔寫 30 |
| `MaxStorage` | 600 | 1～32767 | 個人倉庫能放幾種道具。repo 的設定檔寫 32767 |
| `MaxGuildStorage` | 600 | 100～32767 | 公會倉庫技能 5 級時的格數 |
| `MaxFriends` | 40 | 1～200 | 好友人數上限 |
| `MaxRateCommand` | 1000 | 1～100000 | `@exprate`、`@droprate` 能輸入的最大倍數 |
| `BattleConf` | 空的 | rAthena `conf/battle/*.conf` 的設定名稱 | 只改這一台的戰鬥設定，蓋過設定檔和 `data/import/conf/`，例如 `"BattleConf": {"mob_count_rate": 300}` 讓野外魔物變三倍（只有一隻的 MVP 和任務怪不變）。啟動時讀一次；名稱打錯會在主控台警告，其他照常 |

### 3.6 server MCP

| 鍵 | 預設 | 作用 |
| --- | --- | --- |
| `McpEnabled` | false | 打開 server MCP。只綁本機 |
| `McpPort` | 0 | 0 是每次隨機挑一個連接埠 |
| `McpInfoFile` | `../build/ro_server_mcp.json` | 啟動後把網址、行程編號和三個 token 寫到這裡 |
| `McpDbTools` | false | 開放會動到資料庫的測試工具（快照、還原、故障注入）。只在測試資料庫用 |
| `McpTraceDir` | `../build/ro_server_traces` | 封包追蹤檔放在哪裡 |

用法見 [107 用 MCP 操作 client 與 server](107-mcp.md)。

### 3.7 模組與外掛

| 鍵 | 預設 | 作用 |
| --- | --- | --- |
| `Modules` | `{}` | 模組編號對應 true／false，例如 `{"mcp": false}`。`mcp` 寫在這裡時蓋過 `McpEnabled`；`--mcp` 又蓋過這裡 |
| `ModulesPath` | `modules` | 額外模組 DLL 的資料夾 |
| `Plugins.Enabled` | true | 是否載入外掛 |
| `Plugins.Directory` | `plugins` | 外掛資料夾。資料夾不存在又沒開熱重載時，整個略過 |
| `Plugins.HotReload` | false | 監看外掛資料夾，檔案換掉就重新載入 |
| `Plugins.Disabled` | `[]` | 不要載入的外掛編號 |

### 3.8 和 rAthena 不同的開關

| 鍵 | 預設 | 作用 |
| --- | --- | --- |
| `CompanionServerAi` | false | true 時由伺服器操控生命體和傭兵。false 時跟 rAthena 一樣，等 client 送指令 |
| `MinimapBossMarks` | true | 多送自訂封包，讓小地圖標出整張地圖的 MVP 和小王。跟 rAthena 比對封包時要關掉。封包見 [226](../2-dev/22-server/226-custom-packets.md) |

### 3.9 完整範例

```json
{
  // 給區網測試用的第二台：不同連接埠、不同資料庫
  "BindIp": "0.0.0.0",
  "PublicIp": "192.168.1.10",
  "LoginPort": 7950,
  "CharPort": 7951,
  "MapPort": 7952,
  "ServerName": "ro_test",
  "Database": "Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database=ro_test",
  "AutosaveSeconds": 30,
  "McpEnabled": true,
  "McpPort": 7999,
  "Modules": { "mcp": true },
  "Plugins": { "Enabled": true, "Directory": "plugins", "HotReload": false, "Disabled": [] }
}
```

`ro_test` 這個資料庫要先建好：`docker compose -f ro_server/docker/compose.yml exec pg createdb -U ro ro_test`。資料表由程式自己建。

遊戲數值（倍率、起始道具、死亡懲罰等）不在這個檔案，在 `ro_server/data/import/conf/`，見 [102 §7.1](102-ro-server-quickstart.md#71-遊戲數值)。

## 4. 環境變數

### 4.1 `ro_server`

| 變數 | 值 | 作用 |
| --- | --- | --- |
| `RO_SCRIPT_COVERAGE` | 檔案路徑 | 記錄腳本執行過哪些行、每個條件走過哪一邊。每 30 秒和結束時寫成 JSON |
| `RO_SCRIPT_RAND` | `cycle` 或 `seed:N` | 讓腳本的 `rand` 可以重現。`cycle` 會依序給最小值、最大值、最小值加 1……。MCP 的 `rand_next` 要設了這個才有效。**正式遊玩的伺服器不要設** |

### 4.2 `ro_diff`

| 變數 | 值 | 作用 |
| --- | --- | --- |
| `RO_DIFF_TRACE` | `1` | `walk` 時把收送的封包印到 stderr |
| `RO_DIFF_SIGS` | `1` 或 `2` | `crawl` 時印出每段對話的簽章。`2` 再加上算簽章用的封包內容 |
| `RO_CRAWL_TEXT` | 資料夾 | `crawl` 時把 NPC 說過的話寫進去，每個行程一個檔 |

### 4.3 測試與閘門

| 變數 | 用在哪裡 | 作用 |
| --- | --- | --- |
| `RO_GATE_WORK` | `gate.ps1`、gate 的 Python 腳本 | 工作資料夾，預設 `build/gate` |
| `RO_DIFF_CONFIG` | `diff_run.py` 和用到它的腳本 | 用哪個建置組態，預設 `Debug` |
| `RO_DIFF_ACCOUNT` | 同上 | 換測試帳號，格式 `user,password,char,char_id,account_id,sex` |
| `RO_G6_PORT_BASE` | `g6_load.py`、`crash_test.py` 等 | 自己開的 ro_server 從哪個連接埠開始 |
| `RO_UPDATE_API_SNAPSHOT` | `dotnet test`（GameApi） | 設 `1` 時改寫 Game API 介面快照 |
| `RO_DISASM_OUT` | `dotnet test`（Scripting） | 反組譯結果寫到這個資料夾 |
| `RO_DISASM_RATHENA_LOG` | 同上 | rAthena 的反組譯記錄，用來比對 |
| `RO_DISASM_WRITE_DIGEST` | 同上 | 設 `1` 時改寫存好的摘要 |
| `RO_TEST_BACKEND`、`RO_PG_DATABASE`、`RO_SERVER_MCP_INFO` | `tools/mcp/scenarios/` 的 client 情境 | 情境要連哪種資料庫、哪個資料庫名稱、哪個 MCP 資訊檔。`m41_two_account.py` 和 `m43_side_by_side.py` 會自己設好 |

## 5. `ro_bot`

讓很多機器人同時登入、走路、攻擊、聊天，量伺服器的反應時間。可以再加一段混亂測試：隨機斷線、傳送到一半斷線、全部同時重連。

### 5.1 參數

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--host` | `127.0.0.1` | 伺服器位址 |
| `--port` | 7900 | login 連接埠 |
| `--char-port` | 0 | 0 是照伺服器告訴的。伺服器在 Docker 裡、連接埠有改對應時才要寫 |
| `--map-port` | 0 | 同上 |
| `--bots` | 50 | 機器人數量 |
| `--prefix` | `bot` | 帳號前綴。第一個機器人用 `bot1` |
| `--first` | 1 | 從第幾號帳號開始 |
| `--password` | `secret` | 所有帳號共用的密碼 |
| `--ramp-ms` | 50 | 每個機器人隔幾毫秒開始登入 |
| `--duration` | 60 | 全部進場後玩幾秒 |
| `--action-ms` | 1000 | 每個機器人隔幾毫秒做一個動作 |
| `--warp` | `prt_fild08` | 進場後用 `@warp` 去的地圖。帳號要有這個指令的權限 |
| `--no-warp` | 關 | 留在原地，不下 `@warp` |
| `--no-gm` | 關 | 不下任何 GM 指令 |
| `--seed` | 1 | 亂數種子 |
| `--lengths` | 往上找 `protocol/packet_lengths_20260219.txt` | 封包長度表 |
| `--mcp-info` | 往上找 `build/ro_server_mcp.json` | 從這個檔案連 server MCP，讀地圖迴圈時間和記憶體。檔案不存在就少這幾項數字 |
| `--json` | 不寫 | 把報告寫成 JSON |
| `--chaos-seconds` | 0 | 玩完之後混亂幾秒。0 是不做 |
| `--disconnect-pct` | 2 | 混亂時每個動作有百分之幾改成直接斷線 |
| `--warpkill-pct` | 2 | 混亂時每個動作有百分之幾改成傳送途中斷線 |
| `--storms` | 1 | 混亂期間讓全部機器人同時斷線幾次 |
| `--settle-seconds` | 90 | 混亂結束後，最多等幾秒讓全部回到遊戲 |
| `--hold-seconds` | 0 | 有做混亂測試時，在玩完和混亂後各多停幾秒，給外部腳本讀記憶體 |
| `--sample-seconds` | 5 | 每幾秒取一次記憶體，最小 1 |
| `--bg-queue` | 無 | 讓機器人報名這個戰場 |
| `--bg-setup` | 無 | 報名前要下的 GM 指令，用 `;` 隔開 |

### 5.2 結束碼與報告

全部進到地圖、玩完還在線上、做過混亂測試的話也都回來了，結束碼是 0，否則是 1。

畫面會印出每種請求的往返時間（p50、p95、p99）、每張地圖的迴圈時間、CPU 和記憶體。「worst map p95 ≤ 50 ms」只印出有沒有達到，不影響結束碼。要用數字擋下退步，用 `g6_load.py`（[§9.3](#93-閘門用到的-python-腳本)）。

### 5.3 範例

```powershell
& $srv --add-accounts bot 200 secret 99 10000     # 先建帳號（做一次）
& $srv --mcp                                      # 另一個視窗啟動伺服器
& $bot --bots 50 --duration 60
& $bot --bots 200 --duration 120 --chaos-seconds 90 --storms 2 --json build/bot.json
```

第一次登入的帳號沒有角色，機器人會自己建。

## 6. `ro_diff`

照固定劇本操作一個（或兩個）角色，把過程用 JSON 印出來。單獨跑只會操作一台伺服器；兩台的比對由 `diff_run.py` 負責。

```text
ro_diff list
ro_diff play SCENARIO [選項]
ro_diff economy --users A,B [選項]
ro_diff crawl --targets FILE [選項]
ro_diff walk --walks FILE [選項]
```

不寫子指令等於 `list`，會印出劇本名稱。子指令打錯印用法，結束碼 2。

`play`、`crawl`、`walk` 共用這幾個連線選項：

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--host` | `127.0.0.1` | 伺服器位址 |
| `--port` | 7000 | login 連接埠。7000 是 `ro_proxy` 的預設，直接連 `ro_server` 要寫 7900 |
| `--user` | `tester4` | 帳號 |
| `--password` | `tester` | 密碼 |
| `--lengths` | 往上找長度表 | 封包長度表 |

### 6.1 `play`

劇本有 `enter`、`walk`、`chat`、`npc_dialog`、`shop`、`attack_poring`、`npc`、`hold`、`gm`、`steps`。前六個是固定動作，角色要先站在劇本預期的位置，所以平常由 `diff_run.py` 準備好再跑。

| 選項 | 預設 | 用在 | 作用 |
| --- | --- | --- | --- |
| `--char` | 帳號的第一個角色 | 全部 | 選哪個角色（寫名稱） |
| `--npc` | 無 | `npc` | NPC 名稱，寫開頭幾個字就行 |
| `--choices` | 無 | `npc` | 依序回答的選單編號，例如 `1,2` |
| `--seconds` | 20 | `hold`、`gm` | 停留幾秒。整體時限是「這個值加 120」，最少 180 秒 |
| `--say` | 無 | `gm`、`steps` | `gm` 是依序說的指令，用 `;` 隔開；`steps` 是下面的步驟 |
| `--attack` | 0 | `gm` | 一直攻擊最近的這種魔物 |
| `--throw` | 0 | `gm` | 指令下完後，把這個道具丟一個到地上 |

結束時印一行 JSON：`{"scenario", "ok", "error", "notes", "aid", "cid"}`。成功結束碼 0，失敗 1。

### 6.2 `steps` 的步驟

`--say` 裡用 `;` 隔開，照順序做：

| 步驟 | 作用 |
| --- | --- |
| `@指令` 或任何文字 | 說出來，等聊天回應 |
| `quiet:@指令` | 同上，但這個指令不會有聊天回應，等任何封包 |
| `wait:毫秒` | 停一下 |
| `until:時間戳毫秒:秒` | 等到指定時刻，讓兩邊同時開始 |
| `walk:DX:DY`、`walkto:X:Y` | 走相對距離、走到格子 |
| `walkpath:魔物編號`、`jumppath:魔物編號` | 走（或 `@jump`）到讓那隻魔物追過來的位置 |
| `talk:名稱:1,2` | 找 NPC 對話，依序選 |
| `talkcmd:名稱:1,2:文字` | 在對話第一頁先說一句話，再走完對話 |
| `talkhold:名稱:1,2`、`talkresume:名稱` | 停在第一個「下一步」頁；之後再接著走完 |
| `attack:魔物編號:毫秒` | 一直攻擊最近的那種魔物 |
| `equip:道具:位置`、`useitem:道具` | 穿裝備、使用道具 |
| `drop:道具:數量`、`tradeadd:道具:數量` | 丟到地上、放進交易視窗 |
| `cart:道具:數量`、`cartget:道具:數量` | 放進手推車、從手推車拿出 |
| `skill:技能:等級[:AID 或 :m魔物編號]` | 對自己、某個角色或某種魔物放技能 |
| `ground:技能:等級:DX:DY` | 對相對位置放地面技能 |
| `groundm:技能:等級:魔物編號` | 放在最近的那種魔物腳下 |
| `groundpath:技能:等級:魔物編號:AID` | 放在魔物追那個角色時會經過的格子 |
| `partyok`、`guildok`、`guildno` | 接受組隊；接受、拒絕公會邀請 |
| `guildleave`、`guildexpel:AID:CID` | 退出公會、踢人 |
| `noload`、`load` | 換地圖後先不回報載入完成；之後再回報 |
| `hex:十六進位` | 直接送封包。可以用 `{aid}`、`{mob:編號}`、`{npc:名稱}` 代入編號 |

### 6.3 `economy`

兩個角色反覆交易、存倉庫、開攤、寄信、走路，每一步印一行 JSON。用來查道具會不會變多或變少。

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--users` | 必填 | 兩個帳號，`A,B`。不是剛好兩個時結束碼 2 |
| `--password` | `secret` | 兩個帳號共用。跟其他子指令的預設不同 |
| `--host`、`--port`、`--lengths` | 同上 | |
| `--item` | 501 | 拿來搬的道具 |
| `--seconds` | 600 | 跑多久 |
| `--seed` | 1 | 亂數種子 |
| `--steps` | `trade,storage,vend,mail,walk` | 要做哪些動作 |
| `--kill-in` | 無 | 在這種動作寫進資料庫、還沒 COMMIT 時讓伺服器當掉：`trade`、`storage`、`vend`、`mail-send`、`mail-take` |
| `--kill-round` | 0 | 做到第幾輪才當掉 |
| `--mcp-info` | 無 | 有 `--kill-in` 時必填，要用到 admin token |

伺服器中途當掉也算正常結束，結束碼仍是 0，最後一行是 `step:"end"`，`stop` 寫原因。進不了遊戲才是 1。

### 6.4 `crawl`

把 NPC 的每個選項都走一遍，列出路徑、選單、輸入和傳送。

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--targets` | 必填 | TSV，每行 `地圖 X Y 名稱 [變化] [旗標]` |
| `--depth` | 3 | 選項最多往下走幾層 |
| `--max-paths` | 20 | 每個 NPC 最多走幾條路 |
| `--seconds` | 1800 | 時限 |
| `--mcp-info` | 無 | 有的話，每條路走完用資料庫快照還原角色 |
| `--party-users` | 無 | 需要隊伍時的其他帳號，用 `,` 隔開 |
| `--female-user` | 無 | 需要女性角色時用的帳號 |
| `--vars` | 關 | 還原快照時連 NPC 變數（`.name`）和 `$@` 變數一起還原。這兩種只存在伺服器記憶體，資料庫快照管不到 |

### 6.5 `walk`

照寫好的 JSON 把一段任務從頭走到尾，檢查每一步。檔案格式和現成的任務見 [235 NPC 任務走查測試](../2-dev/23-story/235-npc-quest-walkthrough-tests.md)。

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--walks` | 必填 | 走查的 JSON |
| `--seconds` | 1800 | 時限 |
| `--mcp-info`、`--party-users`、`--female-user`、`--vars` | 同 `crawl` | |
| `--crowd-users` | 無 | 需要一群人時用的帳號 |
| `--fresh-rand` | 關 | 每一段走查開始時重設腳本亂數 |

`crawl` 和 `walk` 遇到連線或中止錯誤時結束碼 1。個別 NPC 或步驟的問題寫在輸出的 `errors`，要看輸出才知道。

### 6.6 範例

```powershell
& $diff list
& $diff play enter --port 7900 --user myname --password mypass
& $diff play steps --port 7900 --user myname --password mypass `
    --say '@warp prt_fild08 170 370;@monster poring 3;attack:1002:8000;wait:1000'
```

## 7. `ro_proxy`

夾在 client 和伺服器中間，原封不動轉送封包，同時把每個封包解碼成一行 JSON。

| 用法 | 作用 | 結束碼 |
| --- | --- | --- |
| `ro_proxy [run] [選項]` | 開始轉送和錄製，Ctrl+C 結束 | 0 |
| `ro_proxy check TRACE.jsonl` | 檢查記錄檔裡每個封包的長度和解碼 | 全對 0，有問題 1 |
| `ro_proxy decode IN.jsonl OUT.jsonl` | 重新解碼一份記錄（也讀得懂只有 hex 的舊格式） | 0 |

其他子指令結束碼 2。

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--listen-login` | 7000 | client 要連的連接埠。char、map 用接下來兩個（7001、7002）。只綁本機 |
| `--target` | `127.0.0.1` | 真正的伺服器 |
| `--login` | 6900 | 伺服器的 login 連接埠 |
| `--char` | 6121 | 伺服器的 char 連接埠 |
| `--map` | 5121 | 伺服器的 map 連接埠 |
| `--out` | `trace.jsonl` | 記錄檔。**已經存在會被蓋掉** |
| `--lengths` | 往上找長度表（先從執行檔資料夾找） | 封包長度表，三個子指令都能用 |

預設值對應 Docker 的 rAthena。錄 `ro_server` 要改三個連接埠：

```powershell
& $proxy --login 7900 --char 7121 --map 7122 --out build/trace.jsonl
# 另一個視窗：client 連 7000
& ./dist/ro_client.exe --online --host 127.0.0.1 --port 7000 --appearance dist/data/tables/appearance_db.json assets/twro/data0.grf assets/twro/data.grf
# 結束後檢查
& $proxy check build/trace.jsonl
```

記錄裡有登入封包，**會包含帳號密碼**，只用測試帳號錄，也不要貼出去。

## 8. `copy_rathena_char.py`

把 rAthena 一個帳號的角色複製到 `ro_server`。

```text
python ro_server/tools/copy_rathena_char.py <rathena_user> <ro_user> [--database ro] [--replace]
```

| 參數 | 預設 | 作用 |
| --- | --- | --- |
| `rathena_user` | 必填 | rAthena 的帳號 |
| `ro_user` | 必填 | `ro_server` 的帳號，要先用 `--add-account` 建好 |
| `--database` | `ro` | `ro_server` 的資料庫名稱 |
| `--replace` | 關 | 先刪掉目標帳號裡同名或同一格的角色、倉庫和帳號變數，再複製 |

執行前要關掉 `ro_server`，rAthena 上的角色也要離線，兩邊的資料庫容器要開著。工具只讀 rAthena，寫入 `ro_server` 是同一筆交易，失敗就全部不算。角色名稱已經屬於別的帳號時會停下來，什麼都不改。

會複製：角色、背包、手推車、倉庫（含卡片和隨機屬性）、技能、快捷列、任務、成就、角色和帳號變數、性別。不複製：隊伍、公會、寵物、生命體、傭兵、郵件、好友。

## 9. 閘門：`gate.ps1`

把所有檢查排成一次執行。每一道檢查的內容見 [259 §5](../2-dev/25-programs/259-server-test-tools-design.md#5-閘門怎麼組起來)。

### 9.1 參數

| 參數 | 預設 | 作用 |
| --- | --- | --- |
| `-Only` | 全部 | 只跑這幾道，可以列好幾個，也可以用萬用字元，例如 `-Only G2*,SEC` |
| `-Skip` | 無 | 不跑這幾道，寫法同上 |
| `-Quick` | 關 | 跳過慢的：G1、G3、G4、G5、G6、G7、G-S3。G-S4 也不量分支涵蓋率 |
| `-UpdateBaseline` | 關 | 把這次的數字寫回 `baseline.json`，看過差異再用 |
| `-NoBuild` | 關 | 不重新建置，用現有的 DLL |
| `-List` | 關 | 只列出有哪些閘門 |
| `-Configuration` | `Debug` | 建置組態 |
| `-WorkDir` | `RO_GATE_WORK`，沒設就是 `build/gate` | 記錄和結果放哪裡 |
| `-LockRetries` | 6 | DLL 被占用時重試幾次 |
| `-LockWaitSeconds` | 20 | 每次重試隔幾秒 |
| `-ConnectUser`、`-ConnectPassword` | `tester` | 宣告了但目前沒有任何閘門使用 |

有一道 FAIL，結束碼就是 1；SKIP 不算失敗。記錄在 `logs/`，測試結果在 `trx/`，總表在 `last-run.json`。

### 9.2 範例

```powershell
pwsh ro_server/tools/gate/gate.ps1 -List
pwsh ro_server/tools/gate/gate.ps1 -Quick
pwsh ro_server/tools/gate/gate.ps1 -Only G2,G3
pwsh ro_server/tools/gate/gate.ps1 -Only G6 -Configuration Release
```

### 9.3 閘門用到的 Python 腳本

都在 `ro_server/tools/gate/`，`diff_run.py`、`conformance.py`、`side_by_side.py` 在 `ro_server/tools/RoServer.Diff/`。閘門本身會呼叫它們，單獨跑是為了只看一項或換參數。一般約定是通過 0、失敗 1、環境不齊跳過 3。

每支都有 `--help`。`--work` 是工作資料夾，`--port-base` 是自己開的 `ro_server` 從哪個連接埠開始，下表不再重複說明。

| 腳本 | 選項（預設） |
| --- | --- |
| `f10_check.py` | `--cache-dir`（`build/gate`）、`--baseline`、`--json` |
| `secret_scan.py` | `--baseline`、`--json`，後面接要掃的路徑（預設 `ro_server protocol`） |
| `bonus_coverage.py` | `--check` 只檢查文件有沒有過期、`--json` |
| `unit_coverage.py` | `--check`、`--json` |
| `gs4_coverage.py` | `--script-check` 用哪份檢查結果、`--work`、`--update-baseline`、`--top`（20）、`--branch` 量分支涵蓋率、`--npc` 量 NPC 涵蓋率 |
| `branch_coverage.py` | `--work`、`--projects`（`Scripting,GameApi,Integration`） |
| `g4_mcp.py` | `--work`、`--connect-test`（`build/tools/Release/ro_connect_test`） |
| `diff_run.py` | `--scenarios`（六個固定劇本）、`--work`、`--compare-only DIR` 只重新比對舊記錄、`--rules`（`protocol/diff_rules.yaml`） |
| `conformance.py` | `--only` 測試檔名（不含 `.txt`）、`--keep-up` 跑完不關容器、`--work` |
| `side_by_side.py` | `--tag`（必填）、`--at map,x,y,group`（必填）、`--names` 只看這幾種封包、`--work`、`--compare-only`；`--` 後面接 `ro_diff play` 的參數 |
| `g6_load.py` | `--work`、`--bots`（50）、`--load-seconds`（120）、`--chaos-seconds`（90）、`--storms`（2）、`--disconnect-pct`（2）、`--warpkill-pct`（2）、`--p95-ms`（50）、`--p99-ms`（100）、`--growth-pct`（25）、`--live-growth-pct`（10）、`--update-baseline`、`--port-base`、`--db`（`ro_load`）、`--server-root`、`--bosses`（0）、`--no-boss-marks` |
| `g6_rathena.py` | `--work`、`--bots`（50）、`--load-seconds`（120）、`--chaos-seconds`（90）、`--storms`（2）、`--disconnect-pct`（2）、`--warpkill-pct`（2）、`--down` 跑完關掉比對用的 rAthena |
| `crash_test.py` | `--work`、`--kills`（`vend,mail-send,mail-take,trade,storage,time,time`）、`--potions`（100）、`--min-steps`（6）、`--jitter`（8）、`--seed`、`--port-base`、`--steps`（`trade,storage,vend,mail,walk`）、`--x`（156）、`--y`（77） |
| `m41_two_account.py` | `--work`、`--client`（`dist/ro_client`）、`--steps`（`trade,party`）、`--port-base` |
| `m43_side_by_side.py` | `--work`、`--client`、`--steps`（`shop,kafra,party,trade,vending`）、`--port-base`（7990）、`--db`（`ro_m43`）、`--only rathena\|ro_server`、`--compare-only` |
| `npc_placement_diff.py` | `--towns`、`--step`（26）、`--wait`（350）、`--chunk`（45）、`--work`、`--compare-only DIR` |
| `npc_crawl_diff.py` | `--work`、`--targets`、`--depth`（1）、`--max-paths`（3）、`--only both\|rathena\|ro_server`、`--ports`（7990）、`--db`（`ro_npcdiff`）、`--rs-sql`、`--compare-only DIR` |
| `npc_gaps.py` | `--work`（必填）、`--list` |
| `npc_seeds.py` | 沒有命令列，給 `npc_coverage.py` 匯入 |

`npc_coverage.py` 的選項最多：

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `--towns` | 普隆德拉、依斯魯德、吉芬、斐揚、夢羅克、艾爾貝塔 | 走哪些地圖 |
| `--config` | `Debug` | 用哪個建置組態 |
| `--shards` | 6 | 同時開幾台 `ro_server` 分著走 |
| `--depth`、`--max-paths` | 5、16 | 傳給 `ro_diff crawl` |
| `--variant-paths`、`--max-variants` | 6、40 | 每種角色狀態走幾條路、最多幾種狀態 |
| `--max-conditions` | 24 | 每個 NPC 最多從原始碼挑幾個條件 |
| `--only` | 全部 | 只走這些名稱的 NPC，用 `,` 隔開 |
| `--batch` | 4 | 每台一次從佇列拿幾個 NPC |
| `--walks`、`--split-walks` | 內建走查 | 用哪些任務走查、要不要拆開分給各台 |
| `--no-crawl` | 關 | 只跑任務走查 |
| `--merge` | 無 | 合併之前跑過的涵蓋結果 |
| `--seconds` | 14400 | 時限 |
| `--party` | 5 | 另外準備幾個角色組隊，0 是不測隊伍狀態 |
| `--rand` | `cycle` | 傳給 `RO_SCRIPT_RAND`，寫 `off` 就不設 |
| `--no-variants`、`--no-restore`、`--no-quests`、`--no-hours`、`--no-female`、`--no-click`、`--no-equip`、`--no-highlevel`、`--no-server-vars`、`--no-vars` | 都做 | 關掉某一種角色狀態或做法，查問題時縮小範圍用 |
| `--baseline`、`--update-baseline` | 不比 | 跟存好的百分比比對、寫回 |
| `--work`、`--port-base`、`--db` | `--port-base` 7995 | 工作資料夾、連接埠、資料庫 |

## 10. Docker 指令

### 10.1 `ro_server` 的 PostgreSQL

`ro_server/docker/compose.yml`，專案名 `ro-server`，只綁 `127.0.0.1:5440`。

```powershell
$pg = 'ro_server/docker/compose.yml'
docker compose -f $pg up -d                  # 啟動
docker compose -f $pg ps                     # 狀態要是 healthy
docker compose -f $pg exec pg psql -U ro ro  # 進資料庫
docker compose -f $pg exec -T pg pg_dump -U ro ro > build/ro-backup.sql   # 備份
docker compose -f $pg down                   # 停止，資料會留著
```

`down -v` 會連資料一起刪掉，角色和帳號全部不見。

同一個資料夾還有兩份給閘門用的設定：`compose.conformance.yml`（另開一台 rAthena，連接埠 16900、16121、15121）和 `compose.disasm.yml`（輸出 rAthena 的腳本反組譯）。平常不用手動開。

### 10.2 比對用的 rAthena

`server/docker-compose.yml`，專案名 `ro-research-server`，連接埠 6900、6121、5121，都只綁本機。第一次啟動的說明、測試帳號和備份方式見 [101 §2](101-build-server-and-client.md#2-建置並啟動-server)。

| 指令（前面都加 `docker compose -f server/docker-compose.yml`） | 作用 |
| --- | --- |
| `config --quiet` | 檢查設定檔 |
| `build rathena` | 從 `upstream/rathena` 編譯，`PACKETVER` 寫在 `server/rathena.Dockerfile` |
| `up -d` | 啟動 |
| `ps`、`logs --tail 120 db rathena` | 看狀態和記錄 |
| `restart rathena` | 改了 `server/conf/` 或測試 NPC 之後 |
| `down` | 停止，保留資料 |
| `down -v` | 停止並**刪掉所有帳號和角色** |

容器裡的 `server/start.sh` 依序啟動 login、char、map，每一個最多等 180 秒開好連接埠。其中一個結束，另外兩個也會關掉，容器跟著停止。收到停止訊號時會先讓三個程式存檔。

## 11. 這份怎麼跟程式對

新增或改掉選項時要一起改這份。可以用搜尋核對：

```powershell
rg -o '"--[a-z-]+"' ro_server/src/RoServer.Host/Program.cs ro_server/tools/RoServer.* --no-filename | Sort-Object -Unique
rg -o "add_argument\(.--[a-z0-9-]+" ro_server/tools --no-filename | Sort-Object -Unique
rg 'public .+ \{ get; set; \}' ro_server/src/RoServer.Bootstrap/ServerConfig.cs
```

[回使用說明](README.md)
