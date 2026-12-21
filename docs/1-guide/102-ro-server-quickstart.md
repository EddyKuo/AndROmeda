# 102 自研伺服器 ro_server 使用說明

這份說明 ro_server 怎麼建置、怎麼啟動、怎麼建帳號，以及怎麼用 `ro_client` 連上去玩。ro_server 是用 C# 寫的 RO 伺服器，login、char、map 三個服務跑在同一個程式裡。資料存在 PostgreSQL，遊戲資料和 NPC 腳本直接讀 `upstream/rathena`（Renewal），協定是 `PACKETVER 20260219` Main。怎麼改程式見 [Server 開發指南](../2-dev/22-server/221-server-development.md)，做到哪裡見 [技能涵蓋](../4-status/42-coverage/423-server-skills-coverage.md)。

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

預設讀 `ro_server/conf/ro_server.json`，只需要寫跟預設值不同的項目。完整的預設值在 `ro_server/src/RoServer.Bootstrap/ServerConfig.cs`。

| 欄位 | 預設 | 說明 |
| --- | --- | --- |
| `LoginPort`／`CharPort`／`MapPort` | 7900／7121／7122 | 三個服務的連接埠 |
| `BindIp`／`PublicIp` | `127.0.0.1` | 要讓區網其他電腦連，`BindIp` 設 `0.0.0.0`，`PublicIp` 設本機的區網 IP |
| `ServerName` | `ro_server` | 選伺服器畫面顯示的名稱 |
| `Database` | `Host=127.0.0.1;Port=5440;...;Database=ro` | PostgreSQL 連線字串 |
| `StartMap`／`StartX`／`StartY` | `prontera` 156,191 | `--add-char` 建立的角色從哪裡開始。用 client 創角的看 7.1 的 `start_point` |
| `AutosaveSeconds` | 60 | 自動存檔間隔（秒） |
| `MaxCharacters` | 15 | 每個帳號的角色格數，1–255。`conf/ro_server.json` 設成 30，選角畫面每 15 格一頁。改完要重啟伺服器 |
| `MaxStorage` | 600 | 個人倉庫可以放幾種道具，1–32767。本專案的 `conf/ro_server.json` 設成 32767 |
| `MaxGuildStorage` | 600 | 公會倉庫技能 5 級時的格數，100–32767。基本 100 格，其餘分成 5 份，每升一級多一份。上限 32767 |
| `MaxFriends` | 40 | 好友人數，1–200。好友視窗沒有捲軸，人數多時會超出畫面 |
| `MaxRateCommand` | 1000 | `@exprate`、`@droprate` 可以輸入的最大倍數，1–100000 |
| `McpEnabled` | false | 開 server MCP，讓 AI 工具查伺服器狀態（也可以加 `--mcp` 參數） |

要同時跑另一份設定（例如測試用的資料庫），用 `--config 檔案路徑`。

倉庫或好友上限調低時，已經存在的道具和好友都會保留，只是不能再增加。

### 7.1 遊戲數值

這些設定沿用 rAthena 的名稱和格式，放在 `ro_server/data/import/conf/`。每行寫一個 `名稱: 數值`，沒寫的就用 rAthena 的值。改完要重啟伺服器。**不要去改 `rathena` 資料夾裡的原始檔。**

| 檔案 | 設定 | 目前的值 | 說明 |
| --- | --- | --- | --- |
| `char_conf.txt` | `start_point` | `iz_int,18,26` | 新角色的起點：地圖,x,y。用 `:` 隔開可以寫好幾個，會隨機選一個 |
| | `start_point_doram` | `lasa_fild01,48,297` | 貓族新角色的起點 |
| | `start_items` | `1201,1,2:2301,1,16` | 起始道具：編號,數量,裝備位置。放背包就寫 0。這裡是穿在身上的短劍和棉襯衫 |
| | `start_items_doram` | `1681,1,2:2301,1,16` | 貓族的起始道具 |
| | `start_zeny` | 0 | 起始金錢 |
| | `char_name_min_length` | 4 | 角色名稱最短幾個位元組。中文一個字是 3 個位元組 |
| | `char_del_delay` | 86400 | 申請刪除角色後要等幾秒才能刪，0 是不用等 |
| | `mail_return_days` | 15 | 信件放幾天後退回給寄件人，0 是不退回 |
| | `mail_delete_days` | 15 | 退回的信件放幾天後刪除，0 是不刪除 |
| `inter_conf.txt` | `start_status_points` | 48 | 新角色的能力點數 |
| | `party_share_level` | 15 | 隊伍均分經驗時，最高和最低等級可以差幾級 |
| `battle_conf.txt` | rAthena `conf/battle/*.conf` 的設定 | rAthena 的值 | 經驗、掉寶、死亡懲罰、攻速上限、寵物、公會等。`base_exp_rate: 1000` 就是 10 倍經驗。ro_server 還沒有用到全部的設定，改了沒有作用時，可以在 `ro_server/src` 搜尋那個名稱 |

格式寫錯，或地圖、道具不存在時，啟動畫面會出現 `char settings:` 開頭的訊息，那一項不會生效。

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
- 少數技能和特效還跟 rAthena 不一樣，見 [跟 rAthena 的差異](../4-status/42-coverage/426-rathena-diff.md)。
- 道具還沒有冷卻時間，例如坐騎用韁繩（3 秒）、伊甸園徽章（20 分鐘）、蒲公英戒指（1 小時）可以連續使用。

## 10. 南門外的免費傳送師

ro_server 在普隆德拉南門外放了一位「免費傳送師」。從南門出城，一出來左手邊就是（`prt_fild08` 166,372）。這是 ro_server 自己加的，twRO 和 rAthena 都沒有。

- **不收錢**：選了地點就直接送過去。
- **可以去的地方**：城鎮 39 個、野外 141 張（分成 32 區）、迷宮 178 張（51 處）。名稱用 twRO 的中文地圖名，後面括號是地圖代號，例如「普隆德拉原野（prt_fild08）」。
- **選單**：先選「城鎮／野外／迷宮」，野外再選地區、迷宮再選哪一處，最後選地圖。一頁最多 35 個地點，超過會有「下一頁」「上一頁」。每一層都能「回上一層」或「離開」。
- **上次傳送**：傳送過一次之後，第一層會多一個「上次傳送」，可以直接回到上次去的地方。
- **送到哪一格**：城鎮是 `@go` 的位置；野外和迷宮是平常從傳點進來的那一格。每一格都確認過可以走，也不在傳點或觸發範圍內。
- **沒有列進去的**：副本地圖（名稱有 `@`）、攻城和公會地城、twRO 沒有中文名稱的地圖（`tra_fild01`～`03`、`kh_kiehl01`、`teg_dun01`、`teg_dun02`），以及 ro_server 沒有載入的地圖。
- **任務地圖**：有些地圖在 rAthena 要先解任務才進得去，這裡可以直接到。

地點清單由 `tools/datagen/build_warper_npc.py` 產生，不要手改 `ro_server/data/import/npc/warper_tw.txt`。twRO 地圖名稱或 rAthena 資料更新後重跑：

```powershell
python tools/datagen/build_warper_npc.py --world-info dist/world_info.tsv --report
```

改完重開 ro_server 才會生效。跟 rAthena 不同的地方記在 PRD §14.2（未公開）。
