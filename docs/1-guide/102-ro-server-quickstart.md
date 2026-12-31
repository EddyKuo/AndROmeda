# 102 自研伺服器 ro_server 使用說明

這份說明 ro_server 怎麼建置、怎麼啟動、怎麼建帳號，以及怎麼用 `ro_client` 連上去玩。ro_server 是用 C# 寫的 RO 伺服器，login、char、map 三個服務跑在同一個程式裡。資料存在 PostgreSQL，遊戲資料和 NPC 腳本直接讀 `upstream/rathena`（Renewal），協定是 `PACKETVER 20260219` Main。所有參數和設定見 [109 命令列參考](109-server-command-line-reference.md)，怎麼改程式見 [Server 開發指南](../2-dev/22-server/221-server-development.md)，做到哪裡見 [技能涵蓋](../4-status/42-coverage/423-server-skills-coverage.md)。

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

看到「建置成功」和「0 個錯誤」就好了，執行檔是 `build\ro_server\bin\RoServer.Host\Release\net10.0\ro_server.exe`。要搬到別的資料夾或別台電腦，看 [第 11 節](#11-發佈到別的資料夾或電腦)。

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

- 最後的數字是 rAthena `conf/groups.yml` 的群組，決定能在聊天框用哪些 `@` 指令。99 可以用全部，一般玩家省略就好（等於 0）。
- 也可以直接用 client 的創角畫面建角色，會照 twRO 的新手流程走：
  1. 在船艙 `iz_int` 醒來，身上有短劍和棉襯衫。跟受傷的人講兩次話，再從出口走到新手島 `int_land`。
  2. 跟船長接任務，打島上的波利拿 2 個木材，交給水手換 5 個放大鏡。從旁邊的傳送點搭船到依斯魯德。
  3. 從 `izlude` (125,257) 進學院，找櫃台 (100,39) 報到，領整套初學者裝備和 300 個初學者專用藥水。只有初心者能報到，轉職後就不能領。
- 要一次建很多測試帳號，用 `--add-accounts 前綴 數量 密碼`，見 [109 §2](109-server-command-line-reference.md#2-ro_server)。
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

& ./dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --appearance dist/data/tables/appearance_db.json @grfs
```

在登入畫面輸入第 4 節建的帳號密碼，選伺服器 `ro_server`，再選角色就能進遊戲。重點是 `--port 7900`；連 rAthena 時才用 6900。`ro_client` 的其他參數見 [108](108-command-line-reference.md#2-ro_client)，GM 指令見 [104 GM 測試手冊](104-gm-commands.md)。

## 7. 設定檔

預設讀 `ro_server/conf/ro_server.json`，只需要寫跟預設值不同的項目。常改的是這幾個，全部的鍵、預設值和範圍見 [109 §3](109-server-command-line-reference.md#3-ro_server-的設定檔)。

| 欄位 | 預設 | 說明 |
| --- | --- | --- |
| `LoginPort`／`CharPort`／`MapPort` | 7900／7121／7122 | 三個服務的連接埠 |
| `BindIp`／`PublicIp` | `127.0.0.1` | 要讓區網其他電腦連，`BindIp` 設 `0.0.0.0`，`PublicIp` 設本機的區網 IP |
| `ServerName` | `ro_server` | 選伺服器畫面顯示的名稱 |
| `Database` | `Host=127.0.0.1;Port=5440;...;Database=ro` | PostgreSQL 連線字串 |
| `AutosaveSeconds` | 60 | 自動存檔間隔（秒） |
| `MaxCharacters` | 15 | 每個帳號的角色格數，1–255。附的 `conf/ro_server.json` 設成 30，選角畫面每 15 格一頁 |
| `MaxStorage` | 600 | 個人倉庫可以放幾種道具，1–32767。附的 `conf/ro_server.json` 設成 32767 |
| `MaxGuildStorage` | 600 | 公會倉庫技能 5 級時的格數，100–32767 |
| `McpEnabled` | false | 打開 server MCP，讓 AI 工具查伺服器狀態。也可以啟動時加 `--mcp`，見 [107](107-mcp.md) |

改完都要重啟伺服器。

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
| GM 指令沒反應 | 打出來變成一般聊天，表示帳號的群組不能用這個指令。要用全部指令就把帳號設成群組 99，改完重新登入 |

## 9. 目前的限制

ro_server 已經可以正常遊玩：打怪、組隊、公會、交易、商店、副本、戰場都能用。還沒做完的部分會影響玩法，使用前要知道：

- 魔物技能照 `mob_skill_db` 施放，MVP 會召喚手下，Fabre 會變身，Poring 會撿地上的東西。還沒跟 rAthena 逐一比對過封包，個別 NPC 技能的細節可能不一樣，見 [技能移植範圍](../4-status/42-coverage/423-server-skills-coverage.md)〈魔物技能〉。
- 少數技能和特效還跟 rAthena 不一樣，見 [跟 rAthena 的差異](../4-status/42-coverage/426-rathena-diff.md)。
- 道具的等待時間（例如伊甸園徽章 20 分鐘）登出後不保留，重新登入就能再用；client 也看不到還要等幾秒。其他還沒做的見 411 §4（未公開）。

## 10. 南門外的免費傳送師

ro_server 在普隆德拉南門外放了一位「免費傳送師」。從南門出城，一出來左手邊就是（`prt_fild08` 166,372）。這是 ro_server 自己加的，twRO 和 rAthena 都沒有。

- **不收錢**：選了地點就直接送過去。
- **可以去的地方**：城鎮 39 個、野外 141 張（分成 32 區）、迷宮 178 張（51 處）。名稱用 twRO 的中文地圖名，後面括號是地圖代號，例如「普隆德拉原野（prt_fild08）」。
- **選單**：先選「城鎮／野外／迷宮」，野外再選地區、迷宮再選哪一處，最後選地圖。一頁最多 35 個地點，超過會有「下一頁」「上一頁」。每一層都能「回上一層」或「離開」。
- **上次傳送**：傳送過一次之後，第一層會多一個「上次傳送」，可以直接回到上次去的地方。
- **送到哪一格**：城鎮是 `@go` 的位置；野外和迷宮是平常從傳點進來的那一格。每一格都確認過可以走，也不在傳點或觸發範圍內。
- **沒有列進去的**：副本地圖（名稱有 `@`）、攻城和公會地城、twRO 沒有中文名稱的地圖（`tra_fild01`～`03`、`kh_kiehl01`、`teg_dun01`、`teg_dun02`），以及 ro_server 沒有載入的地圖。
- **任務地圖**：有些地圖在 rAthena 要先解任務才進得去，這裡可以直接到。

地點清單由 `tools/datagen/build_warper_npc.py` 產生，不要手改 `ro_server/data/import/npc/warper_tw.txt`。ro-agent 的對照表也會一起更新。twRO 地圖名稱或 rAthena 資料更新後重跑：

```powershell
python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv --report
```

改完重開 ro_server 才會生效。跟 rAthena 不同的地方記在 [差異清單](../4-status/42-coverage/426-rathena-diff.md)。

## 11. 發佈到別的資料夾或電腦

`dotnet build` 的產物在 `build/` 底下，平常在 repo 裡用就好。要拿到別台電腦執行，用 `dotnet publish`。

### 11.1 裝進 `dist/server/`

```powershell
python tools/package/install_server.py dist --self-contained
```

`--self-contained` 會把 .NET 一起包進去。目標電腦有 ASP.NET Core Runtime 10 的話可以不加，檔案小很多。`upstream/rathena` 不在這個 checkout 時，用 `--rathena <路徑>` 指定。

普隆德拉中央的 14 個免費服飾商店會一起裝，檔案是 `data/import/npc/costume_shops_tw.txt`，內容和操作見 [105 §2](105-test-shops.md#2-npc-商店zeny價格-0)。同一個來源檔（`server/npc/ro_client_test.txt`）裡只給測試用的 NPC（例如 Input Tester、`@scstart`）不會帶進去。要用的話，把 `ro_client_test.txt` 自己放進 `data/import/npc/`；它已經有商店，安裝程式就不會再放一份。


重跑會更新程式和資料，伺服器要先關掉。這些不會動：

- `conf/` 與 `data/import/conf/` 裡已經有的設定檔。
- 你自己放進 `data/import/npc/`、`data/import/db/` 的檔案，畫面會印 `kept your ...`。安裝程式把自己放了哪些檔案記在 `data/import/installed.txt`，不在裡面的就當成你的。

**改過安裝程式放的檔案（例如 `item_cash.yml`），重跑會換回原版。** 要保留就先備份，或把改的內容放在另一個檔案。

三支測試工具一般不用帶，需要時自己發佈到 `dist/` 以外的地方：

```powershell
foreach ($tool in 'Bot', 'Diff', 'Proxy') {
    dotnet publish "ro_server/tools/RoServer.$tool" -c Release -r win-x64 --self-contained true -o "build/ro_server_tools/$tool"
}
```

不要加 `-p:PublishSingleFile=true`：伺服器啟動時會在程式資料夾裡找 `RoServer.Modules.*.dll`，包成單檔就找不到 MCP 模組。

### 11.2 裡面有什麼

```text
dist/
  data/tables/packet_lengths_20260219.txt   跟 client 共用
  server/
    program/                   ro_server.exe
    RoServer.slnx              用來認出伺服器資料夾，一定要有
    conf/ro_server.json
    data/import/               自己的物品、NPC、數值設定
    docker/compose.yml         資料庫
    rathena/                   rAthena 的資料，見下表
    plugins/                   有用外掛時自己放
    run/                       開了 server MCP 才會出現，裡面有權杖，不要給別人
```

| `rathena/` 裡的路徑 | 內容 |
| --- | --- |
| `db/`、`conf/`、`npc/` | 遊戲資料、設定、NPC 腳本 |
| `sql-files/roulette_default_data.sql` | 幸運輪盤的預設獎品 |
| `src/`（`map/`、`common/`、`config/`、`custom/` 的原始碼） | 伺服器從 rAthena 的原始碼讀指令名稱和常數，不是拿來編譯 |

rAthena 是 GPL-3.0，授權檔會一起放進去。要給別人之前先看 [THIRD_PARTY_NOTICES.md](../../THIRD_PARTY_NOTICES.md)。

### 11.3 資料庫

目標電腦也要有 PostgreSQL 17。用 Docker 的話，`dist/start_ro_server.bat` 會先啟動資料庫再開伺服器。用自己裝的，就改 `conf/ro_server.json` 的 `Database`。資料表由伺服器啟動時自己建，資料庫不存在也會先建立，帳號要有建資料庫的權限。

資料庫第一次啟動要建立檔案，大約 20 秒後才接受連線，太早執行會看到 `NpgsqlException`。先用 `docker compose ps` 確認狀態是 healthy，再照這個順序檢查：

```powershell
cd dist/server
./program/ro_server.exe --script-check      # 不用資料庫，確認 rathena 和 data 都讀得到
./program/ro_server.exe --migrate           # 確認連得到資料庫
./program/ro_server.exe
```

[回使用說明](README.md)

## 12. 四轉轉職官

普隆德拉南門內的 `prontera` 160,38 有一位「四轉轉職官」，跟他說一次話就能轉成四轉，不用解任務，也不收錢。這是 ro_server 自己加的，twRO 和 rAthena 都沒有。

| 你現在是 | 可以轉成 | 等級 |
| --- | --- | --- |
| 轉生過的三轉 | 各自的四轉 | Base 200、Job 70 |
| 拳皇、獵靈士、日影忍者、月影忍者、叛亂者、擴充型超級初學者 | 各自的四轉 | Base 200、Job 70 |
| 召喚師 | 魂靈師 | Base 200、Job 60 |
| 拳聖、悟靈士 | 拳皇、獵靈士（三轉） | Base 99、Job 50 |

去之前先做好這幾件事，缺哪一項他會告訴你：

- 技能點用完。
- 下坐騎。手推車、獵鷹和狼可以留著。
- 背包空一格，轉四轉會拿到沙漏項鍊。

轉職之後 Job 從 1 開始，學過的技能都在，並多出 7 點特性素質點，在能力值視窗分配。沒轉生過的三轉不能四轉，ro_server 目前也沒有官方那種補轉生的服務。官方規則和出處見 [536](../5-research/53-server/536-fourth-job-change.md)。

## 13. 無限之塔試煉

普隆德拉南門外的 `prt_fild08` 156,372，免費傳送師旁邊有一位「試煉使者」；無限之塔入口 `e_tower` 79,108 也有一位。Base 50 以上就能參加，可以單人，也可以由隊長開啟、隊員再來找他進場。

樓層和魔物跟無限之塔一樣，打完一層才會開門，總共 4 小時。不同的是第 1 層，以及每打完 3 或 5 的倍數那一層，下一層的入口旁會有一座女神像，給你三個隨機強化，選一個：

- 強化分普通、稀有、傳說。剛打完 5 的倍數那一層時，比較容易出稀有和傳說。
- 同一個強化再拿到會升級，最高 3 級。
- 同一流派的等級加起來到 4 和 8，會多一個共鳴效果。
- 不喜歡可以重抽，每一趟 3 次。也可以先不選，但上了下一層就不能回頭。

強化只在塔裡有效。死掉、斷線或出來了，再找試煉使者就能回去，強化都還在。塔裡超過 5 分鐘沒有人，這一趟就結束。每個角色每天可以開始 3 次。

次數、等級和重抽次數寫在 `ro_server/data/import/npc/tower_trial_tw.txt` 最上面，改完要重開伺服器。22 種強化的效果見 [539](../5-research/53-server/539-tower-trial.md#4-強化)。

## 14. 婚戒刻字

普隆德拉室內的 `prt_in` 285,167 有一位「證書和婚戒刻字」。結過婚的人把婚戒放在背包裡（戴著要先脫下來）去找他，付 30,000 Zeny，戒指的名稱前面就會加上配偶的名字。配偶不用在場。

戒指上的附魔會全部消失，不能復原，要附魔請刻完再做。

這個 NPC 照 twRO 的位置放，rAthena 沒有。哪些東西會帶玩家的名字，見 [53e](../5-research/53-server/53e-names-on-items.md)。
