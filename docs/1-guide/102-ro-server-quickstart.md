# 102 自研伺服器 ro_server 使用說明

這份說明 ro_server 怎麼建置、怎麼啟動、怎麼建帳號，以及怎麼用 `ro_client` 連上去玩。ro_server 是用 C# 寫的 RO 伺服器，login、char、map 三個服務跑在同一個程式裡。資料存在 PostgreSQL，遊戲資料和 NPC 腳本直接讀 `upstream/rathena`（Renewal），協定是 `PACKETVER 20260219` Main。開發細節見 [ro_server 現況](../4-status/41-progress/411-ro-server-status.md)，目前做到哪裡見 交接紀錄（未公開）。

以下指令都在 repo 根目錄（`<repo>`）用 PowerShell 執行。

## 1. 需要先裝的東西

| 項目 | 版本 | 用途 |
| --- | --- | --- |
| .NET SDK | 10.0.405 以上 | 建置 ro_server |
| Docker Desktop | 任一近期版本 | 跑 PostgreSQL |
| `ro_client` | `dist/ro_client.exe` | 連線遊玩，建置方式見 [101 建置指南](101-build-server-and-client.md) |
| twRO 資料 | `assets/twro/*.grf` | client 讀圖、音效、地圖 |

`ro_server\rathena` 必須是指向 `upstream\rathena` 的 junction，不能複製檔案。還沒有的話這樣建：

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena
```

要拆掉時只能用 `cmd /c rmdir ro_server\rathena`。不要加 `/s`，也不要用 `rm -rf`，不然會連 `upstream\rathena` 的內容一起刪掉。

## 2. 建置

```powershell
dotnet build ro_server/RoServer.slnx -c Release
```

看到「建置成功」和「0 個錯誤」就好了，執行檔是 `build\ro_server\bin\RoServer.Host\Release\net10.0\ro_server.exe`。2026-12-12 用 `afd89e5` 建置，0 個錯誤。

## 3. 啟動資料庫

```powershell
docker compose -f ro_server/docker/compose.yml up -d
```

這會開一個 PostgreSQL 17，只綁 `127.0.0.1:5440`，帳號、密碼、資料庫名稱都是 `ro`。它跟 rAthena 用的 MariaDB 互不干擾，兩個可以同時開。

## 4. 建帳號與角色

第一次啟動前，先建一個 GM 帳號和一個角色：

```powershell
$srv = 'build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe'
& $srv --migrate                                  # 建立資料表
& $srv --add-account myname mypass M 99           # 帳號、密碼、性別 M/F、群組 99（GM）
& $srv --add-char myname MyHero                   # 建一個初心者，預設在 prontera 156,191
```

- 群組 10 以上的帳號可以在聊天框用 `@` GM 指令。一般玩家帳號省略最後的群組參數就好。
- 也可以直接用 client 的創角畫面建角色，會照 twRO 的新手流程走：
  1. 在船艙 `iz_int` 醒來，身上有短劍和棉襯衫。跟受傷的人講兩次話，再從出口走到新手島 `int_land`。
  2. 跟船長接任務，打島上的波利拿 2 個木材，交給水手換 5 個放大鏡。從旁邊的傳送點搭船到依斯魯德。
  3. 從 `izlude` (125,257) 進學院，找櫃台 (100,39) 報到，領整套初學者裝備和 300 個初學者專用藥水。只有初心者能報到，轉職後就不能領。
- 要一次建很多測試帳號，用 `--add-accounts 前綴 數量 密碼`。
- 要把 rAthena 上的角色搬過來，先用 `--add-account` 建好帳號，再執行 `python ro_server/tools/copy_rathena_char.py <rAthena 帳號> <ro_server 帳號>`。工具只讀 rAthena，會複製角色、背包、手推車、倉庫（含卡片和隨機屬性）、技能、快捷列、任務、成就和腳本變數；隊伍、公會、寵物、生命體、傭兵、郵件、好友不複製。執行時 ro_server 要先關掉，rAthena 上的角色也要離線。

## 5. 啟動伺服器

```powershell
& $srv
```

預設的連接埠：

| 服務 | 位址 |
| --- | --- |
| login | `127.0.0.1:7900` |
| char | `127.0.0.1:7121` |
| map | `127.0.0.1:7122` |

啟動時會先套用資料庫遷移，再載入 rAthena 的資料和全部 836 個 NPC 腳本檔，所以第一次要等一下。按 Ctrl+C 結束，結束前會把線上角色存檔。伺服器每 60 秒也會自動存一次。

這些連接埠跟 rAthena（6900／6121／5121）不衝突，兩台伺服器可以同時跑。

## 6. 用 client 連線

```powershell
$grfs = @('assets/twro/data0.grf')
if (Test-Path -LiteralPath 'assets/twro/event.grf') { $grfs += 'assets/twro/event.grf' }
$grfs += 'assets/twro/data.grf'

& ./dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --appearance dist/appearance_db.json @grfs
```

在登入畫面輸入第 4 節建的帳號密碼，選伺服器 `ro_server`，再選角色就能進遊戲。重點是 `--port 7900`；連 rAthena 時才用 6900。遊戲操作見 951 使用手冊（未公開），GM 指令見 [104 GM 測試手冊](104-gm-commands.md)。

## 7. 設定檔

預設讀 `ro_server/conf/ro_server.json`，只需要寫跟預設值不同的項目。完整的預設值在 `ro_server/src/RoServer.Host/ServerConfig.cs`。

| 欄位 | 預設 | 說明 |
| --- | --- | --- |
| `LoginPort`／`CharPort`／`MapPort` | 7900／7121／7122 | 三個服務的連接埠 |
| `BindIp`／`PublicIp` | `127.0.0.1` | 要讓區網其他電腦連，`BindIp` 設 `0.0.0.0`，`PublicIp` 設本機的區網 IP |
| `ServerName` | `ro_server` | 選伺服器畫面顯示的名稱 |
| `Database` | `Host=127.0.0.1;Port=5440;...;Database=ro` | PostgreSQL 連線字串 |
| `StartMap`／`StartX`／`StartY` | `prontera` 156,191 | `--add-char` 建立的角色從哪裡開始。用 client 創角的不看這裡，固定從船艙 `iz_int` 開始 |
| `AutosaveSeconds` | 60 | 自動存檔間隔（秒） |
| `McpEnabled` | false | 開 server MCP，讓 AI 工具查伺服器狀態（也可以加 `--mcp` 參數） |

要同時跑另一份設定（例如測試用的資料庫），用 `--config 檔案路徑`。

## 8. 常見問題

| 狀況 | 處理方式 |
| --- | --- |
| 啟動時連不上資料庫 | 先確認 `docker ps` 裡有 `ro-server-pg-1`，而且狀態是 healthy |
| 連接埠被占用 | 用 `Test-NetConnection 127.0.0.1 -Port 7900` 檢查，或在設定檔改連接埠 |
| 找不到 rAthena 資料 | 確認 `ro_server\rathena` junction 存在，而且指向 `upstream\rathena` |
| client 登入後選角或進地圖失敗 | 確認 7121、7122 也能連。改過 `PublicIp` 的話，要跟 client 連的位址一致 |
| GM 指令沒反應 | 帳號群組要 10 以上；改完群組要重新登入 |

## 9. 目前的限制

ro_server 已經可以正常遊玩：打怪、組隊、公會、交易、商店、副本、戰場都能用。技能全測 975 個案例通過 949 個，rAthena 是 960 個。還沒做完的部分會影響玩法，使用前要知道：

- 魔物技能 2026-12-14 起照 `mob_skill_db` 施放，MVP 會召喚手下，Fabre 會變身，Poring 會撿地上的東西。還沒跟 rAthena 逐一比對過封包，個別 NPC 技能的細節可能不一樣，見 [技能移植範圍](../4-status/42-coverage/423-server-skills-coverage.md)〈魔物技能〉。
- 鐵匠、鍊金、跆拳道沒有名聲排行，排行加成不會生效。
- 少數技能和特效還跟 rAthena 不一樣，清單見 ro_server 技能全測（未公開） §2。

其他待辦見 [ro_server 現況](../4-status/41-progress/411-ro-server-status.md) §6。
