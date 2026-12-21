# 235 NPC 任務走查測試

這份教你量 ro_server 的 NPC 腳本涵蓋率，以及替 crawler 走不到的多步任務寫走查（walkthrough）。目前的數字和缺口記在 本地閘門〈NPC bytecode 涵蓋率〉（未公開）；要找任務步驟，看 [twRO 任務攻略的線上來源](236-quest-sources.md) 和 [twRO 版本與任務年表](237-quest-history.md)。

## 1. 量的是什麼

PRD §9.4 V4 要知道「哪個 NPC 的哪段 bytecode 跑過」。ro_server 設了環境變數 `RO_SCRIPT_COVERAGE` 時，直譯器會記下兩件事（`ro_server/src/RoServer.Scripting/Rathena/ScriptCoverage.cs`，每 30 秒寫一次 JSON）：

- **語句**：腳本的每一行原始碼有沒有跑過。只有標籤或大括號的行不算。
- **分支**：每個 `jump_zero`（`if`、`while`、`for` 的條件）走過哪一邊。一個條件有兩個結果，兩邊都走過才算滿。

`npc_coverage.py` 把這些數字按 NPC、按城鎮加總。閘門目前只算 prontera、izlude、geffen、payon、morocc、alberta 六個城鎮的 310 個腳本（PRD §3.2 #27），PRD 目標是 80%。

### 為什麼難

一個 NPC 的腳本通常一開頭就問一連串條件：職業、等級、身上有沒有某些物品、任務變數是多少、任務記錄裡有沒有某個任務。空白的角色去點，只會走到第一個 `else`。任務還會前後相依：第二個 NPC 要看第一個 NPC 設的變數，第三個要看你有沒有打完怪。

所以涵蓋率卡在「怎麼讓角色處在腳本要的狀態」，跟點不點得到 NPC 關係不大。兩個工具的分工：

| 工具 | 適合 | 做不到 |
| --- | --- | --- |
| crawler（`ro_diff crawl`） | 一個 NPC 自己的選單、單一變數就能決定的分支。自動、不用寫東西 | 前後相依的多個 NPC、需要精確答案的問答、任務記錄 |
| 走查（`ro_diff walk`） | 多步任務、轉職、要特定答案或特定順序的對話 | 要手寫，一個任務一份 |

## 2. crawler 怎麼運作

程式在 `ro_server/tools/RoServer.Diff/Crawl.cs`，由 `ro_server/tools/gate/npc_coverage.py` 驅動：

1. 複製一份 build 輸出（`--config`，預設 Debug，正式量建議 Release）到工作目錄，開 N 台 ro_server（`--shards`，預設 6）。每台有自己的資料庫（`--db`、`--db_1`…）、自己的埠（`--port-base`、+10、+20…），並開啟 server MCP 的 `db_snapshot`／`db_restore`。
2. 等第一份涵蓋率 JSON，從腳本表頭找出指定地圖（`--towns`）上的 NPC。
3. `npc_seeds.py` 讀每個 NPC 的腳本，產生變體（見 §4），寫到 `seeds.json`。變體除了 GM 指令，還可以帶幾種測試工具：從隊伍快照開始（`party`）、把 NPC 時鐘撥到某個小時（`hour`）、用 MCP 放進討伐數已滿或時限已過的任務（`quests`）、改由女性角色來點（`female`）。
4. 目標按份量排成佇列，每批 4 個 NPC（`--batch`），哪台先做完就拿下一批。
5. 每條路徑：登出 → 等 server 寫完登出存檔 → `db_restore crawl_base`（隊伍變體用 `crawl_party`）→ 登入 → 跑變體的 GM 指令、`quest_progress`、撥時鐘 → `@warp` 到 NPC 旁 → 點它，照路徑回答。
6. 選單用廣度優先展開，深度 5（`--depth`）。看到新的對話就多給一條路徑的預算，這條路徑也可以再往下展開，最多到第 16 層（`MaxNewDepth`），長串的「下一題」選單才走得完。只有一個選項的選單（`select("Do you want me to help you?")` 這種）crawler 自己回答，不算一層、也不佔路徑，一次對話最多自動回答 24 個（`MaxSingleMenus`）。
7. 跑完合併各台的 JSON，寫出 `npc-coverage.md`、`npc-coverage.json`、`crawl.jsonl`。

幾種特別的 NPC：

- **有 OnTouch 範圍又能點的 NPC**（Melody-Jack、Guarding Monk）：每個變體跑兩次，一次走進範圍觸發 OnTouch，一次（變體名稱後面加 `,click`）站在範圍外、15 格以內去點，這樣點擊的那段腳本才跑得到。`--no-click` 關掉。
- **看不到的 NPC**（sprite 是 -1 或 `HIDDEN_WARP_NPC`）：client 收不到這個單位，只能靠 OnTouch。走進去有對話時，crawler 從對話封包裡的 NPC 編號找到它；沒有對話就當成這個變體沒走到，繼續試下一個變體，不再整個放棄。
- **魔物外觀的 NPC**：PACKETVER 20170726 之後，這種 NPC 的單位類型是 0xC，不是 6（rAthena `clif_bl_type`），crawler 兩種都認。
- **放在 1,1 的 NPC**（Shorty#fgtg01，平常靠物品的 `duplicate_dynamic` 叫出來）：sprite 看得到的話，crawler 第一次點之前先用 `@npcmove` 把它移到地圖中間附近的空格。
- **一開始被 `disablenpc` 的 NPC**（Etinifni#iz、????#sch1～3）：視野裡找不到、又不是觸碰型的 NPC，crawler 會用 `@shownpc 唯一名稱` 叫出來再點，跑完這個 NPC 後 `@hidenpc` 還原。被 `unloadnpc` 卸載的 NPC（Begnahd、Suhnbi#cash 和它的分身 Suhnmi#eden）在 rAthena 也點不到，不處理。
- **文字輸入**：`npc_seeds.py` 找出拿來跟字串比較的 `input` 變數（`if (.@str$ == "Odd")` 這類），把那些字串放進變體的 `texts`，crawler 在文字輸入時依序試這些字串，最後再試空字串。Moonho Ahn（payon 244,62）的單雙數問答就是這樣走完的，以前會卡到 120 回合上限。
- **對話中換地圖**：腳本 `warp` 之後，crawler 會先載入新地圖。如果同一個 NPC 的對話還在繼續（`warp` 後面還有 `mes`），就接著回答，不當成路徑結束。

每台 server 的 log、crawler 的計時（`crawl.err`）、每批的目標檔都在 `shardN/` 底下。

`npc_coverage.py` 開 server 時預設設 `RO_SCRIPT_RAND=cycle`（`--rand`），讓每個 `rand(...)` 呼叫點輪流回傳最小值、最大值、最小值＋1……，同一個 NPC 點幾次就能走到兩邊。`--rand off` 改回 rAthena 的亂數，`--rand seed:N` 用固定種子。詳見 §4。

### 怎麼跑

需要 ro_server 的 PostgreSQL 容器（`ro-server-pg-1`，埠 5440）已經在跑。先建置：

```
dotnet build ro_server/src/RoServer.Host/RoServer.Host.csproj -c Release
dotnet build ro_server/tools/RoServer.Diff/RoServer.Diff.csproj -c Release
```

全部六個城鎮（約 50～60 分鐘）：

```
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\run1 --config Release --baseline
```

只試幾個 NPC（幾分鐘），用另一組埠和資料庫，才不會撞到正在跑的那輪：

```
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\try1 --config Release --shards 1 --port-base 8300 --db ro_npccov_try --only "Information Staff,Captain Carocc"
```

`--only` 用 NPC 的顯示名稱（`#` 前面那段）。不在六個城鎮的 NPC，用 `--towns` 換地圖，例如 `--towns izlude_in,geffen_in`。

## 3. 寫一份走查

走查是 JSON 檔，放在 `ro_server/tools/gate/npc_walks/`，由 `ro_diff walk`（`ro_server/tools/RoServer.Diff/Walk.cs`）一步步照做。一份檔案可以放很多個 walk，每個 walk 都從還原後的資料庫開始。

```json
{
  // 整行註解可以用 //
  "walks": [
    {
      "name": "顯示在結果裡的名字",
      "sources": ["upstream/rathena/npc/... 的檔案和行號", "參考過的攻略網址"],
      "start": ["walk 開始時跑一次的 GM 指令"],
      "steps": [
        { "npc": "NPC 顯示名稱", "map": "地圖", "x": 0, "y": 0, "answers": [1, 2], "commands": ["這步之前的 GM 指令"] }
      ]
    }
  ]
}
```

步驟欄位：

| 欄位 | 意思 |
| --- | --- |
| `npc`、`map`、`x`、`y` | 要點的 NPC。座標用 rathena 腳本表頭的座標。沒有 `npc` 的步驟只跑 `commands` |
| `answers` | 依序回答對話裡的選擇點。選單給第幾項（1 起算，只數非空選項；255 是取消），只有一個選項的 `select` 也要給一個答案。數字輸入直接給數字。答案用完後再遇到選單就取消 |
| `texts` | 文字輸入依序要回答的字串，用完後一律空字串。例如大主教的朝聖暗號 `["I'm here for the Holy Pilgrimage"]` |
| `wait` | 跑完 `commands` 後等幾秒再點 NPC。等的時候照常收封包；計時器的 `mapwarp` 把角色傳走時，會順便載入新地圖。遊俠第二、三階段要等計時器出 NPC、出魔物 |
| `move` | NPC 站在走不到的格子上（地圖邊緣的 GM 開關 NPC），先用 `@npcmove` 把它移到地圖中間附近再點。值是 NPC 的唯一名稱，例如 `Button Girl#wl`、`Worker#job_ranger` |
| `commands` | 這一步之前的 GM 指令，例如補打怪才會掉的物品。指令裡有 `@warp` 時會順便載入新地圖 |
| `kill` | 魔物編號清單。每隻用 `@monster` 叫到身邊，再一直攻擊到牠死掉。算角色自己打死的，任務討伐數會跟著加。`@killmonster` 殺的不算任何人的 |
| `quests` | `[{"id": 任務編號, "state": 1, "hunted": true, "expired": false}]`：用 server MCP 的 `quest_progress`（測試工具）把任務放進任務記錄。`hunted` 是討伐數全滿，`expired` 是時限已過。一般的進行中、已完成用 `commands` 的 `@setquest`、`@completequest` 就好 |
| `hour` | 這一步之前把 NPC 時鐘撥到幾點（MCP `clock`，`gettime`、`OnClock` 都看它），後面的步驟沿用 |
| `touch` | NPC 有 OnTouch 範圍，要走進去觸發，不是點。NPC 沒有 sprite 時，從對話封包認出它。連續兩步觸碰同一個 NPC 時，`Walk.cs` 會先把角色傳到範圍外再走回來，因為角色還站在範圍裡時 OnTouch 不會再跑（rAthena 的 `sd->areanpc` 跨傳送保留，`clif.cpp:11148-11153`） |
| `area` | `[xs, ys]`：NPC 的 OnTouch 範圍。站到範圍外再點，跑點擊那段，不觸發 OnTouch（Melody-Jack）。表頭有範圍、腳本裡又有 `OnTouch_` 的 NPC（Moohyun、Jason、Young Man#bard_q1）都要加，不然角色走到旁邊時先觸發觸碰那段，後面的答案就答錯對話 |
| `crowd` | 點 NPC 前，讓幾個角色在線站在 NPC 旁邊（NPC 那格以外、4 格內的空格），這一步結束後登出。角色是 `npc_coverage.py` 另外建的 `npccovc0`～`npccovc12`，用 `--crowd-users` 傳給 `ro_diff walk`。給數附近玩家的腳本用（`getareausers`，Lospii 要 14 人，`partyrelay.txt:2469`） |
| `chat` | 不點 NPC，改進它的聊天室（waiting room，`CZ_REQ_ENTER_ROOM`）。人數滿了聊天室的事件才會跑，例如 `warpwaitingpc` 把人傳走 |
| `expectWarp` | 這一步一定要換地圖，沒換就算失敗 |
| `rand` | 這一步之前排好的 `rand` 回傳值，例如 `[1, 2, 3]`。用 server MCP 的 `rand_next`（測試工具，要 admin、`McpDbTools` 和 `RO_SCRIPT_RAND`）排進這個角色的佇列，這個角色的腳本呼叫 `rand` 時先從佇列拿，拿到的值會限制在呼叫的範圍內，不影響 `cycle` 的輪替；佇列用完才回到輪替。Nia 的數字遊戲要三個不同的數字，Bard#2 要 28～36，都靠它 |
| `options` | `[[裝備位置, 格, 選項編號, 值, 參數], ...]`：點 NPC 前，用 server MCP 的 `item_option`（測試工具，要 admin 和 `McpDbTools`）在身上某個位置（`EQI_*`，例如 7 是身體）的裝備加隨機選項，跟 `setrandomoption` 一樣。rAthena 沒有能加隨機選項的 GM 指令。Illusion Enchanter 拒收有隨機選項的裝備（`enchan_illusion_dungeons.txt:363-368`）要靠它（第 35 批） |
| `have` | `[[物品編號, 數量], ...]`：這一步開始前（`commands` 之前）檢查背包，少於這個數量就算失敗。用來確認前面的步驟真的給了東西。`@delitem` 不能代替：身上沒有那個物品時它也不算失敗 |
| `during` | `{"after": n, "commands": [...]}`：對話進行中，回答完第 n 個答案之後的第一個提示（下一步、選單、輸入）先跑這些 GM 指令，只跑一次。給「對話中途材料不見」這種分支用，例如 Bebete 在第二次檢查材料之前丟掉一個（`2010_headgears.txt:404`）。GM 在對話中也能下指令，rAthena 只在角色沒有 `PC_PERM_ENABLE_COMMAND` 時才擋（`atcommand.cpp:11961`、`script.cpp:4364`）（第 35 批） |
| `use` | 引用另一條走查的步驟：`{"use": "走查名稱", "from": 0, "to": 5, "skip": [2], "patch": {"3": {...}}, "start": false}`。序號從 0 起算，不含 `to`。`start: false` 表示不跑那條走查的起始指令。任務只寫一次，長路線用它接起來（見 [238](238-job-paths.md)） |
| `expect` | 這一步之後檢查角色：`{"job": 4001, "base": 1, "joblv": 1, "map": "iz_ac01"}`，只寫要查的欄位，不符就算失敗。`stage` 是這一段的名稱，給報表用 |

`commands` 裡另有幾種模擬玩家操作的寫法，它們不是 GM 指令：

- `!equip 物品編號`：把前面 `@item` 拿到的裝備穿上（`CZ_REQ_WEAR_EQUIP`）。
- `!use 物品編號`：使用身上的物品（`CZ_USE_ITEM2`），讓物品腳本跑起來。大主教、遊俠試煉用它召喚傭兵卷軸（`mercenary_create`）。
- `!merdelete`：解除傭兵契約，等於 client 的按鈕（`CZ_MER_COMMAND` 2，`clif.cpp:18364-18371`）。
- `!fill`：用 Jellopy（重量 1）把背包塞到快滿，測腳本的「太重」分支（`checkweight`、`MaxWeight - Weight < N`）。剩下的負重從 server 送的 `ZC_PAR_CHANGE`（`SP_WEIGHT`、`SP_MAXWEIGHT`）算。
- `!fill N`：塞到剩下的負重少於 N（跟腳本一樣以 0.1 為單位）就停。很多腳本開頭先查 `checkweight(1201,1)`（Knife 重 40，要剩 400 以上），後面才查 `MaxWeight - Weight < 500` 這種，`!fill` 塞滿會在開頭就被趕走，要用 `!fill 500` 停在中間。只想讓格子不夠、重量不變時，改塞 200 個不疊的零重量裝備（`@item 5909 200`，Costume Valkyrie Circlet）。
- `!unequip`：把身上穿的全部脫下（`CZ_REQ_TAKEOFF_EQUIP`）。`@itemreset` 不刪穿著的裝備（rAthena `atcommand.cpp:1652` 只刪 `equip == 0` 的），Hypnotist 這種要 `Weight == 0` 的腳本要先脫再清。
- `!guild 名稱`：先 `@item 714 1`（Emperium），再像玩家一樣送 `CZ_REQ_MAKE_GUILD` 建公會，要收到 `ZC_RESULT_MAKE_GUILD` 0 才算成功。ro_server 還沒有 `@guild`（rAthena `atcommand.cpp:3975-3999`），所以走玩家的路。

walk 本身另有兩個欄位：

- `"party": true`：從 `crawl_party` 快照開始，角色是隊長，隊伍裡另有 `--party` 個 crawler 角色（預設 5 個，都離線）。Ledrion 要 6 人以上的隊伍（`npc/quests/partyrelay.txt:39`），所以 2026-12-17 起預設從 2 改成 5。
- `"female": true`：改用女性角色 `npccovf_gm` 走。舞孃、吉普賽這類只有女性能當的職業要用它，男性角色 `@job 20` 會變成詩人。

### 步驟：以劍士轉職為例

**1. 找腳本。** 劍士轉職在 `upstream/rathena/npc/re/jobs/1-1/swordman.txt`，NPC 表頭是 `izlude_in,74,172,4 script Swordman#swd`。要知道任務會經過哪些 NPC，可以查 [twRO 任務攻略的線上來源](236-quest-sources.md) 列的攻略（例如仙境全書的 [劍士轉職](https://ro.ntome.com/guide/job/sm.html)）。攻略只用來確認順序和條件，答案一律從腳本取得。

**2. 讀條件，只看控制流程。** 把 `mes` 和 `next` 拿掉比較好讀：

```
grep -v '^\s*mes "' upstream/rathena/npc/re/jobs/1-1/swordman.txt | grep -v '^\s*next;$'
```

可以看到：

- 第 65 行 `select("Tell me about being a Swordman.:I want to be a Swordman.:Nothing.")`，要選 2。
- 要求 `BaseJob == Job_Novice`，而且 `F_CanChangeJob` 要成立：Basic Skill 9 級（`npc/other/Global_Functions.txt:626-628`）。
- 第 107 行 `select("Yes, I do.:I'll consider it again.")`，要選 1。
- 開頭還有一段 `Upper == 1`：轉生後的 Novice High，要 `ADVJOB` 是 Lord Knight 或 Paladin 才能轉。

**3. 決定起始狀態。** crawl 用的角色是 Novice、Base 99、Job 50（`npc_coverage.py` 的 `prepare`），還缺 Basic Skill，所以 `start` 是 `@allskill`。轉生那段要 `@job 4001`（Novice High）加上 `@set ADVJOB 4008`（Lord Knight，職業編號在 `upstream/rathena/src/map/mmo.hpp` 的 `enum e_job`）。

**4. 寫步驟。** 轉完職再點一次，可以順便走到「已經是劍士」的分支：

```json
{
  "name": "swordman",
  "sources": ["upstream/rathena/npc/re/jobs/1-1/swordman.txt:15-126", "https://ro.ntome.com/guide/job/sm.html"],
  "start": ["@allskill"],
  "steps": [
    { "npc": "Swordman", "map": "izlude_in", "x": 74, "y": 172, "answers": [2, 1] },
    { "npc": "Swordman", "map": "izlude_in", "x": 74, "y": 172, "answers": [2] }
  ]
},
{
  "name": "swordman-high",
  "sources": ["upstream/rathena/npc/re/jobs/1-1/swordman.txt:16-60"],
  "start": ["@job 4001", "@set ADVJOB 4008", "@allskill"],
  "steps": [
    { "npc": "Swordman", "map": "izlude_in", "x": 74, "y": 172 },
    { "npc": "Swordman", "map": "izlude_in", "x": 74, "y": 172 }
  ]
}
```

完整的六職版本在 `ro_server/tools/gate/npc_walks/first_jobs.json`。盜賊是兩個 NPC 的例子：Thief Guide 設 `q_job_thief`，旁邊的 Thief Guildsman 才轉職。

**5. 跑跑看。** 只跑走查、不跑 crawler：

```
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\walk1 --config Release --shards 1 --port-base 8400 --db ro_npccov_walk --towns izlude_in,payon_in02,geffen_in,alberta_in,moc_prydb1,prt_church --no-crawl --walks ro_server/tools/gate/npc_walks/first_jobs.json
```

每個 walk 印一行，`done` 等於 `steps` 才是全部走完：

```
walk: {"walk":"swordman","steps":2,"done":2,"errors":[]}
```

`--no-crawl` 時，報告只列走查點過的 NPC。有好幾份走查檔時，各檔分給不同的 server 同時跑（步數多的先分，同一檔的 walk 留在同一台、照檔案順序跑，因為後面的 walk 可能要靠前面 walk 的 `rand` 輪替），每台的結果在 `shardN/walks.jsonl`。要看封包，設環境變數 `RO_DIFF_TRACE=1`，`shardN/walk.err` 會記下每一步收到的封包。

**6. 確認有走到想走的地方。** 打開 `npc-coverage.md`，看那個 NPC「lines not run」欄的行號。還是沒跑到的，回去對照腳本，通常是少了一個條件。

## 4. 種子狀態和還原資料庫

GM 指令是讓角色進入某個狀態最直接的方法。常用的：

| 要的狀態 | 指令 | 說明 |
| --- | --- | --- |
| 職業 | `@job 7`、`@job 4001` | 編號見 `mmo.hpp` 的 `enum e_job` |
| 等級 | `@blvl -98`、`@jlvl 99` | 負數是往下調 |
| 技能 | `@allskill` | 學會目前職業全部技能，Basic Skill 也在內 |
| 物品 | `@item 909 10` | 太重時拿不到。rAthena 只用物品封包告訴 client，不印「Item created.」，也不算指令失敗（`atcommand.cpp:1534-1541`），ro_server 一樣，所以走查記錄裡看不到錯誤。crawler 會先 `@str 99`，負重才夠 |
| Zeny | `@zeny -100000000` | 測「錢不夠」的分支 |
| 腳本變數 | `@set WIZ_Q 3`、`@set #ACC_VAR 1` | 角色變數、帳號變數（`#`、`##`）、陣列 `name[2]`。不能設 NPC 變數（`.`）和副本變數（`'`），規則跟 rAthena `ACMD_FUNC(set)` 一樣（`ro_server/src/RoServer.Modules.Gm/GmCommands.Set.cs`） |
| 任務記錄 | `@setquest 7471`、`@completequest 7471`、`@erasequest 7471`、`@checkquest 7471` | 照 rAthena 的同名 GM 指令移植（`atcommand.cpp:11117-11219`，`Host/Gm/GmCommands.Quest.cs`）。`@completequest` 沒有這個任務時會先加進來。成功時 rAthena 不回任何訊息，只送任務視窗的封包。任務記錄裡沒有的任務，`@erasequest` 會失敗 |
| 伺服器變數 | `@set $God3 50` | `$` 開頭的可以設，`$@` 也可以。資料庫還原不會把記憶體裡的值改回來，見下面 |
| 移動 NPC | `@npcmove 130 110 Shorty#fgtg01` | 照 rAthena `ACMD_FUNC(npcmove)`（`atcommand.cpp:6115-6143`，`Host/Gm/GmCommands.NpcMove.cs`）。名稱用 NPC 的唯一名稱（`::` 後面那段，沒有就是整個名稱） |
| 顯示、隱藏 NPC | `@shownpc Etinifni#iz`、`@hidenpc Etinifni#iz` | 照 rAthena `ACMD_FUNC(shownpc)`、`ACMD_FUNC(hidenpc)`（`atcommand.cpp:5302-5352`，訊息 110、111、112、1130、1131），背後是 `npc_enable`，所以也會解除 `hideonnpc`。腳本 `unloadnpc` 卸載的 NPC 叫不回來 |

rAthena 的 GM 指令做不到的狀態，用下面這些**測試工具**。它們不在 rAthena 裡，只給涵蓋率和測試用：

| 要的狀態 | 工具 | 說明 |
| --- | --- | --- |
| 討伐數已滿、時限已過（`checkquest(N,HUNTING) == 2`、`checkquest(N,PLAYTIME) == 2`） | server MCP `quest_progress`（admin，要開 `McpDbTools`），背後是 Game API `Quest.SetProgress`（0.30） | 只有 System 和 MCP admin 能呼叫，GM 和腳本都不行。crawler 變體與走查的 `quests` 欄位用它 |
| 性別 | 女性 crawler 角色 `npccovf_gm` | `npc_coverage.py` 每台 server 多開一個女性 GM 帳號 `npccovf`。變體或走查標了 `female`，crawler 就先登出，改用這個帳號登入；資料庫一樣從快照還原 |
| 隊伍 | crawler 的 `crawl_party` 快照 | 第一次有變體要隊伍時，crawler 和 `--party` 個隊友角色（各一個帳號）登入，crawler `@party crawlers`，再用 `CZ_PARTY_JOIN_REQ` 邀請、隊友回 `CZ_PARTY_JOIN_REQ_ACK`，全部登出後存成 `crawl_party`。路徑上隊友是離線的：`getpartymember`、`is_party_leader`、`getcharid(1)` 讀得到隊伍，要隊友在場的 `getareausers` 讀不到 |
| 時間 | server MCP `clock`（已有） | 變體的 `hour` 把時鐘撥到那個小時的 30 分。沒有 `hour` 的變體會撥回本機時間 |
| NPC 變數、`$@` 變數 | server MCP `vars_snapshot`、`vars_restore`（admin，要開 `McpDbTools`） | 把所有 NPC 變數（`.名稱`，跟著腳本存）和 `$@` 變數複製一份，之後放回去。`$` 變數不動，那些由資料庫還原處理。只有設了 `RO_SCRIPT_COVERAGE` 的 server 才找得到全部腳本（`Scripting/Runtime/ScriptVarSnapshots.cs`）。crawler 和走查加 `--vars` 時跟 `db_snapshot`、`db_restore` 一起呼叫；`npc_coverage.py` 預設會加，`--no-vars` 關掉 |
| 隨機 | 環境變數 `RO_SCRIPT_RAND` | 預設不設，`rand` 照常亂數。設 `cycle` 時，每個呼叫點（腳本＋bytecode 位置）依序回傳最小值、最大值、最小值＋1、最大值－1……，`rand(100) < 30` 前兩次就走到兩邊；設 `seed:N` 時所有 `rand` 共用一個固定種子的亂數器。只改腳本的 `rand`，伺服器其他擲骰不受影響（`RoServer.Scripting/Rathena/ScriptRand.cs`）。**不要在給玩家用的 server 上設**，任務獎勵和賭博 NPC 會變成可預測 |

`npc_seeds.py` 從腳本讀出的種子：

| 腳本裡看到 | 變體 |
| --- | --- |
| `checkquest`、`isbegin_quest`、`questprogress`、`questactive` 的任務編號，`changequest`／`erasequest`／`completequest` 改的任務 | `quest:N=1`（`@setquest`）、`quest:N=2`（`@completequest`）；條件是 `HUNTING == 2`、`PLAYTIME == 2` 時改用 `quest_progress`。任務資料庫（`db/quest_db.yml`、`db/re/quest_db.yml`、`db/import/quest_db.yml`）沒有的編號跳過，例如 5270～5274，rAthena 一樣設不進去 |
| `getcharid(1)`、`getpartymember`、`getpartyleader`、`is_party_leader`、`party_*` | `party`（主要職業另有一個 `party,jobN`） |
| `gettime(DT_HOUR)`（或存進變數後再比） | 每個時段一個 `hourN` |
| 比對 `Sex`，或變體要換成只有女性能當的職業（舞孃、吉普賽、流浪者、朧……） | 由女性角色跑的 `female` 變體 |
| `isequipped(物品, ...)`、`getequipid(...) == 物品` | `equip物品` 變體：`@item` 給一件，再 `!equip` 穿上。從 `db/re/item_db_equip.yml` 讀出穿戴的職業和等級，目前職業穿不上就先 `@job`、`@jlvl 99`；條件裡列了好幾件可以擇一時，挑等級允許的那件（Bebete 要 65 級以下，就不選 70 級才能穿的 5074）。換職業或降等級時，rAthena 會重新檢查身上的裝備（`pc_resetstate`、`pc_setpos` 的 `pc_isequip`），不合的會被脫掉 |
| `input` 進來的字串跟固定字串比較 | 變體帶 `texts`，crawler 在文字輸入時依序試這些字串（每個 NPC 最多 6 個） |
| `BaseLevel` 跟 99 以上的等級比 | `level等級` 變體：`@job 4252`（龍騎士，四轉，等級上限 275）再 `@blvl`。二轉最多 99 級，所以要先換成四轉 |
| 伺服器變數 `$名稱` 跟數字比，或跟某個腳本設成數字的 `$@名稱` 比（封印任務的 `$God2 >= $@god_check1`） | `@set $名稱 值`。`$@名稱` 的值從 `npc/` 底下所有 `set $@名稱,N` 找。路徑跑完後 crawler 把設過的 `$名稱` 設回 0，免得下一個 NPC 看到 |
| 一個 `if (...)` 同時要好幾件事（任務變數加時段、兩個任務、任務加職業、外層 `if` 要求低等級） | 一個 `if@行號` 變體把它們全部設好，連外層 `if` 的條件一起算。只給這個條件數到的物品，因為很多腳本身上多帶別的任務物品就會拒絕。數量最多給 1000（一般的 `items` 變體最多 200）；條件要的物品超過 200 個時，這個條件多算一項，所以只有一種物品也會產生變體（Educated Traveller 要 300 個 Black Kitty Doll）。每個 NPC 最多 `--max-conditions` 個（預設 24），條件越多的越先 |
| 暫存角色變數 `@名稱` 跟數字比（`if (@event_zelopy == 0)`） | `@set @名稱 值`。這種變數登出就消失，所以在登入後、點 NPC 前設。跟 0 比的另外試 1。rAthena 的 `@set` 本來就接受 `@` 開頭的變數（`atcommand.cpp:10223`） |
| 一個 `if` 只寫「`countitem(A) > 0 \|\| countitem(B) > 0 ……`」（兩個以上），裡面只有對話和 `close` | 這些物品是「帶著就趕人」的（接力任務的其他關卡票券，`quests/partyrelay.txt:395-401`）。其他變體不再帶這些物品，另外加一個 `refused` 變體全部帶著，走那段拒絕對話 |
| `if (變數 < N) { ... } else { ... }` 這種單一比較，後面有 `else` | `else` 那段算成另一個條件，變數設成讓比較不成立的值（`< 7` 就設 7）。比較的是 0 就成立的話（沒設過的變數本來就是 0）不另外產生 |
| 腳本開頭一連串只會趕人的 `if`（`if (BaseLevel < 140) { mes ...; close; }`，Piled Rags#ep14bs，`npc/re/quests/quests_14_3_bis.txt:2064-2068`） | 這些條件不成立的狀態每個變體都要，所以除了 `base`、`level1`、`blvl…` 以外的變體前面都先補上：等級高於 99 時 `@job 4252` 再 `@blvl`，變數就 `@set`。中途出現會做事的 `if` 之後就不再算 |
| `BaseLevel` 的比較在 2～98 之間切出兩段以上（獎勵依等級分段） | 每段一個 `blvl等級` 變體（`@blvl` 往下調），最多 6 個 |
| `JobLevel` 的比較在 2～49 之間 | 每段一個 `jlvl等級` 變體，最多 4 個（Akagi 要 Job 10） |
| 只比 `Class == Job_Novice`，沒有別的職業 | 加一個 `job1`（劍士）變體，走「不是初心者」那邊（Strife#pront） |
| `checkweight`、`MaxWeight` | `heavy` 變體：`!fill` 把背包塞到快滿 |
| `Upper == 1`、`Upper == 2` | 轉生（職業編號 +4001）或養子（+4023）的同一職業，`upper1,job職業` |
| `checkriding()`、`checkdragon()`、`ismounting()` 等坐騎檢查 | `ride,job職業`：換職業、`@allskill`、`@mount` |
| 腳本自己呼叫 `rand(...)` | `again1`～`again3`：什麼都不設再點幾次，`RO_SCRIPT_RAND=cycle` 每次會換一個值 |
| `Job_*` 之外也認 `EAJ_*`（`eaclass()&EAJ_THIRDMASK) == EAJ_RUNE_KNIGHT`） | 換算成對應的 `Job_*` 職業變體（Riding Creature Master） |

還原的時機：crawler 和走查一開始都會 `db_snapshot crawl_base`。crawler 每條路徑之前、走查每個 walk 之前，都會 `db_restore crawl_base`。還原要等角色完全離線：server 在登出存檔寫完前不會清掉 session，`db_restore` 也會拒絕；如果在存檔途中複製資料庫，那次存檔的連線會被切斷。所以程式會先輪詢 MCP 的 `list_sessions`，等它變空才還原（`Crawl.cs` 的 `State.DbAsync`）。

加了 `--vars` 時（`npc_coverage.py` 預設會加），NPC 變數（`.`）和 `$@` 變數也跟著快照一起還原，每條路徑都從 `crawl_base` 拍下時的值開始。其餘資料庫以外的狀態仍不會還原：伺服器變數（`$`，crawler 只把自己設過的設回 0）、被腳本藏起來或卸載的 NPC、`@npcmove` 移過的 NPC、計時器、叫出來的魔物、`RO_SCRIPT_RAND=cycle` 的輪替位置。這類分支同一輪裡只能走一次，順序會影響結果。

量各項增益時，可以用 `--no-quests`、`--no-hours`、`--party 0`、`--max-conditions 0`、`--rand off`、`--no-female`、`--no-equip`、`--no-highlevel`、`--no-server-vars`、`--no-click`、`--no-vars` 關掉其中一項，跟全開的那輪比。

## 5. 量增益、更新基準

增益要跟「只有 crawler」比，不是跟零比，因為很多一個 NPC 的轉職 crawler 自己就走得到。三次跑法：

```
REM 只有 crawler
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\jobs_crawl --config Release --shards 2 --port-base 8300 --db ro_npccov_a --towns izlude_in,payon_in02,geffen_in,alberta_in,moc_prydb1,prt_church --only "Swordman,Archer Guildsman,Mage Guildsman,Merchant,Thief Guide,Thief Guildsman,Cleric"

REM 只有走查，再把上一輪的結果併進來
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\jobs_both --config Release --shards 1 --port-base 8400 --db ro_npccov_b --towns izlude_in,payon_in02,geffen_in,alberta_in,moc_prydb1,prt_church --only "Swordman,Archer Guildsman,Mage Guildsman,Merchant,Thief Guide,Thief Guildsman,Cleric" --no-crawl --walks ro_server/tools/gate/npc_walks/first_jobs.json --merge <work>\npccov\jobs_crawl
```

`--merge` 把別的工作目錄裡 `shard*/script-coverage.json` 的結果合進這次報告：一行只要在任何一輪跑過就算跑過。2026-12-15 一轉 8 個腳本的結果：

| 範圍 | 語句 | 分支 |
| --- | ---: | ---: |
| 只有 crawler | 69.4% | 69.3% |
| 只有走查 | 56.6% | 50.7% |
| 合併 | 87.7% | 82.7% |

閘門的基準是 `ro_server/tools/gate/baseline.json` 的 `npcCoverage`，只量六個城鎮的全量 crawl。跑完一輪全量之後，數字比基準高，就用 `--update-baseline` 寫回去：

```
python ro_server/tools/gate/npc_coverage.py --work <work>\npccov\run2 --config Release --update-baseline
```

要量某個功能本身的增益，就在用到它的 NPC 上跑兩輪 `--only`，一輪全開，一輪關掉那一項（`--no-quests`、`--max-conditions 0`、`--no-hours`、`--rand off`、`--party 0`），兩輪要用同一版 crawler。2026-12-15 第二輪的結果見本地閘門〈2026-12-15 第二輪〉（未公開）：任務種子 +5.5 個百分點語句，條件變體 +4.9，時間 +2.1，固定 `rand` 和隊伍幾乎沒有差別。全量是語句 71.4%、分支 62.7%。第三輪加了女性角色、換裝備、99 級以上、伺服器變數、從觸碰範圍外點擊（開關是 `--no-female`、`--no-equip`、`--no-highlevel`、`--no-server-vars`、`--no-click`），全量到語句 76.9%、分支 67.8%，基準已經寫回 `baseline.json`。各項增益見本地閘門〈2026-12-15 第三輪〉（未公開）。第四輪加了文字輸入、`@shownpc`、裝備的職業與等級、任務資料庫過濾、NPC 與 `$@` 變數還原（`--no-vars`），全量是語句 78.2%、分支 69.0%，見本地閘門〈2026-12-15 第四輪〉（未公開）。第五輪修了種子規則（帶著就趕人的物品、變數值從兩端試、暫存角色變數、條件物品最多 1000 個），加上 `town_quests.json`，全量是語句 84.6%、分支 73.1%，見本地閘門〈2026-12-15 第五輪〉（未公開）。第六輪讓 crawler 自己回答只有一個選項的選單、看到新對話就往下加深，加了 `!fill` 和等級分段、開頭趕人條件等種子，再加上 `town_enchants.json` 和 `town_quests.json` 的 9 條，全量是語句 90.2%、分支 84.2%（4 台約 2 小時 5 分），見本地閘門〈2026-12-16 第六輪〉（未公開）。第七輪加了 `rand_next`（走查的 `rand`）、`!guild`、`!unequip`、隊伍 5 人和幾種條件變體，再加上 `town_gaps.json`，全量是語句 93.5%、分支 87.3%（8 台約 2 小時 10 分，同時還跑著基準輪），見本地閘門〈2026-12-17 第七輪〉（未公開）。第八輪加了 `crowd`、`!fill N` 和 `town_state.json`，到語句 97.0%、分支 90.7%；第九輪是第八輪補充、Black Shadow 修正和 Wave 0 之後的全量，語句 97.2%、分支 90.9%，見本地閘門〈2026-12-17 第九輪〉（未公開）。

沒走到的分支先用 `npc_gaps.py` 分類再挑：

```
python ro_server/tools/gate/npc_gaps.py --work <work>\npc7\total --list
```

它讀 `script-coverage.json`，把每個沒看到的結果依條件分成狀態（變數、物品、職業、任務等）、對話和其他，寫出 `npc-gaps.json`、`npc-gaps.md`。結構上走不到的（`select` 最後一個 `case`、`checkre`、`while(1)`、涵蓋整個範圍的 `switch(rand)`）自動扣掉，其餘確定走不到的寫在 `ro_server/tools/gate/npc_gaps.json`，每條都要附原因和 rAthena 行號，不要為了數字硬加。PRD 的門檻仍用原本的分母。

帶了 `--only`、`--no-crawl` 或 `--merge` 時不會更新基準，因為那幾種只量部分 NPC。低於基準超過 2 個百分點就 FAIL（`SLACK`）。crawl 每次結果不完全一樣，隨機對話、計時器都會影響，所以留了這點空間。基準只寫實際跑到的數字，不要預估。

## 6. 常見陷阱

- **NPC 在櫃檯或牆後面**：旁邊沒有可走的格子，`@warp` 會被丟到隨機格子，有時剛好在傳送點上。crawler 會從 `upstream/rathena/db/map_cache.dat` 找最近的可走格（`ro_server/tools/RoServer.Diff/MapCells.cs`），落到傳送點時也會載入下一張地圖。如果還是出現 `not next to the NPC`，錯誤訊息後面會附上 `@warp` 的回覆。
- **換地圖後沒載入**：`ZC_NPCACK_MAPMOVE` 之後要送 `CZ_NOTIFY_ACTORINIT`。在那之前，server 會丟掉其他封包，rAthena 也一樣（`clif.cpp:25791-25792`）。症狀是下一個 `@warp` 完全沒有回應（`warp: no answer within 8000 ms`）。腳本的計時器在走查下指令的同時用 `mapwarp` 把角色送走時也一樣：那個指令被 server 丟掉，只收到換地圖。2026-12-17 第九輪起，GM 指令收到 `ZC_NPCACK_MAPMOVE` 也算有回應，會先載入地圖；不是會移動角色的指令就再送一次（`Crawl.cs` 的 `SeedAsync`）。
- **`close2` 之後的 `warp`**：要等 client 關掉對話框才會送出換地圖。
- **踩到別的 NPC 的觸碰範圍**：`@warp` 過去會先觸發那個 NPC 的 OnTouch 對話。crawler 會先把那段走完，再點目標。
- **選項編號**：只數非空選項，從 1 連續編號（roBrowserLegacy `NpcMenu.js:169-184`、rAthena `menu_countoptions`）。`"A::B"` 中間那個空項不算。
- **`rand` 分支**：`npc_coverage.py` 預設開 `RO_SCRIPT_RAND=cycle`，同一個呼叫點每次回傳的值會輪替，所以同一份走查跑兩次也可能走不同邊。要某個結果時，在那一步寫 `rand`，不然就把每一組可能要的物品都先給。`rand` 的佇列是每個角色各一個；以前試過全 server 共用一個，結果被別的腳本的 `rand` 吃掉，Nia 的 `while(1)` 就出不去。
- **`@set` 數字開頭的變數**：`$050908_minus1_yagu` 這種前綴後面接數字的名稱，rAthena 的 `skip_word` 接受（`script.cpp:908-929`）。ro_server 以前在 Game API 擋掉，`@set` 什麼都沒做也沒報錯，2026-12-17 已修（`GameApiImpl.Variables.cs`，測試 `GameApi:VariablesApiTests.APrefixedNameMayStartWithADigit`）。
- **腳本沒 `close` 就結束**：rAthena 不會送任何封包，對話框會停在沒有按鈕的狀態。crawler 等不到下一個提示時，會像玩家一樣自己關掉。
- **任務記錄**：進行中和已完成用 `@setquest`、`@completequest`（rAthena 本來就有）。討伐數要滿的，crawler 和走查用 `quest_progress`，走查也可以用 `kill` 真的打。`@killmonster` 殺的魔物不算任何人的，討伐數不會動。
- **指令沒有回應**：`@setquest` 這類指令成功時只送任務封包，不送聊天訊息。crawler 收到任務封包，或 4 秒內沒有聊天訊息也沒有任務封包，就繼續，不算失敗。
- **攻略的版權**：攻略文字一律不抄進 repo，`sources` 只放網址。各站規則見 [twRO 任務攻略的線上來源 §6](236-quest-sources.md#6-轉載與授權)。
- **同時跑兩輪**：每輪用不同的 `--port-base` 和 `--db`。`npc_coverage.py` 開跑時會先刪掉同名資料庫重建，撞到同名的話，另一輪的 server 會失去資料庫。
- **`@job` 換成同一個職業會失敗**：rAthena 的 `pc_jobchange` 在職業沒變時回 false（`pc.cpp:10873`），`@job` 就印出「You are unable to change your job.」和「@job failed.」。男性角色 `@job 20`（舞孃）也會失敗，因為會換算成詩人。走查裡已經是那個職業就不要再下一次，女性職業用 `"female": true` 的走查。測試：`Integration:GmCoverageCommandTests`。
- **`@erasequest` 找不到任務**：任務不在記錄裡時，rAthena 回訊息 1508，算失敗。刪之前先確認前面的步驟真的接過那個任務。
- **要先觸碰才會出現的 NPC**：Marjana（prt_curse）這類 NPC 一開始是 `disablenpc`，要先踩過另一個 NPC 的 `OnTouch_`（`que_job01#room_1`）才會出現。在她的格子上找不到時，先查腳本裡誰會 `enablenpc` 她。
- **觸碰對話 `close2` 之後 `warp`**：crawler 和走查會等關掉對話後的 `ZC_NPCACK_MAPMOVE`，再送 `CZ_NOTIFY_ACTORINIT` 載入下一張地圖。以前會停在舊地圖，下一步就出現 `warp: no answer`。
- **腳本 `warp` 到別的 NPC 的觸碰範圍裡**（十字斬首者考場的 `#3rdgc_room01_mag01`）：rAthena 的 `pc_setpos` 當場就送出換地圖（`ZC_NPCACK_MAPMOVE`），腳本後面的 `close` 才送關閉對話框；地圖載入完成時觸發 `npc_touch_area_allnpc`，因為角色還在對話中，OnTouch 先排進佇列（`npc.cpp:1744`），對話結束才跑。ro_server 以前把 `warp` 排到目前的工作之後，關閉對話框比換地圖早送出，crawler 在載入地圖前就關了對話框；這時 rAthena 會丟掉除了 LoadEnd 以外的封包（`clif.cpp:25791-25792`），佇列裡的 OnTouch 就永遠不跑。已改成跟 rAthena 一樣（`Scripting/Commands/Warp.cs`），測試是 `Integration:NpcScriptWireTests`。走查裡原本補的 `@warp` 已經拿掉。
- **OnTouch_ 只在走進範圍時觸發一次**：站在範圍裡再「觸碰」一次不會再跑（`sd->areanpc`）。同一個觸碰型 NPC 要連續觸發兩次，中間先 `@warp` 到別處。
- **文字輸入送空字串**：client 送的是只有一個 NUL 的字串。整個封包只有 8 個位元組、完全沒有文字時，rAthena 當成無效輸入丟掉，腳本繼續等（`clif.cpp:13384-13393`）。ro_server 已經照做（`Host/Network/MapServer.cs`）。

## 7. 下一步

走查的建議順序見 [twRO 任務攻略的線上來源 §7](236-quest-sources.md#7-寫走查的建議順序)：新手與一轉 → 伊甸園 → 二轉、進階、三轉 → 新手主線與 EP13 → EP14 → EP16.1～18。已經寫好的：

| 檔案 | 內容 | 只跑走查的結果 |
| --- | --- | --- |
| `first_jobs.json` | 一轉、轉生一轉 | 一轉 8 個腳本，和 crawl 合併 87.7%／82.7% |
| `eden.json` | 伊甸園看板任務（moc_para01），19 條 | 55 個腳本 95.1%／85.1% |
| `second_jobs.json` | 二轉 51 條，含考場打怪（`kill`）；順序有關係，因為 `rand` 依呼叫次數輪替 | 84 個腳本 62.8%／45.8% |
| `novice_main.json` | 新手主線 54 條、獵人轉生 1 條 | izlude 87.7%／72.4% |
| `third_jobs.json` | 三轉 30 條（13 個職業），全部走完沒有錯 | 三轉 13 個檔案、273 個腳本 78.7%／69.9% |
| `town_quests.json` | 六城鎮裡 crawler 走不深的 NPC，29 條：payon 的 Gatan（接力任務各等級帶與時段）、Chungwolmang、Jade、Dashia、Friar#G5、Old Man#magum1，alberta 的 Necko、Charlron、Voyage log、Hat store girl、Tourist#thai，geffen 的 Geffenia Warp、Goodman、Akkie，prontera 的 Tialfi，morocc 的 Chief Balrog、Contribution Certificate Vending Machine | 2026-12-15 的 9 個腳本只跑走查 53.8%／55.0%，跟第四輪全量合併後這 9 個多 1,149 行；2026-12-16 加的 9 條見本地閘門〈2026-12-16 第六輪〉（未公開） |
| `town_gaps.json` | 2026-12-17 依 `npc_gaps.py` 的缺口清單補的 15 條：Nia#yagu 的數字遊戲（練習、連錯五次、破紀錄，用 `rand` 排數字）、Ledrion 的 6 人隊伍與公會（`!guild`）和不在隊伍時的回答、Gatan 接力任務 13～17 階段的時段與等級分段、Bard#2 的 `rand(1,50)` 落在 28～36 和 `.@num` 3、4 的委託（含女性角色）、Reward Coordinator 清掉舊任務、Shorty#fgtg01 的「Give me strength!」與「Break up now」、Pet Trader#1 的寵物券、Hypnotist#novice 的重置（`!unequip`）、Dequ'ee 的四組密碼（`texts`）、Young Man#magum1 的三把劍（`rand`） | － |
| `town_state.json` | 2026-12-17 第八輪依 `npc_gaps.py` 的狀態缺口補的 63 條：Illusion Enchanter 的 Ghoul Leg 與各武器等級、Akkie 和 Ford 學過技能（`@questskill`）、Lospii 的 14 人（`crowd`）、Repair Man#iz 修壞掉的 Knife（`@item2` 的屬性 1）、Moonho Ahn、Request Board#JQ_SH 的 200 級 Doram、Faceworm's Nest 四個 NPC 任務時限已過、Old Soldier 275 級、商人教學的三個賣藥 NPC、Moohyun 等有觸碰範圍的 NPC 改用 `area` 點，另有塞滿背包、沒錢、女性、各職業的單步狀態 | － |
| `town_enchants.json` | 附魔 NPC，6 條：Illusion Enchanter（prontera）72 件幻影裝備逐件附魔、重置、失敗重置，女性限定的鞭子另一條用 `"female": true`；Apprentice Craftsman（prontera）照 `rand` 輪替排好的附魔順序；Enchanter Almond J（izlude）三個教學任務。步驟照腳本的物品清單和 `item_db_equip.yml` 一件件排出來，依據寫在各段註解；腳本或物品資料庫改了要重排 | 3 個腳本只跑走查，語句 630／679（92.8%）、分支 362／398（91.0%） |

新手主線第 1～4、8 段是 2019 年 kRO 的內容，rAthena 沒有，所以沒寫。

工具還做不到、寫走查會卡住的地方：

- 變性：用另一個女性帳號代替（`--female-user`），同一條路徑中途換性別還做不到。
- sprite 是 -1（不送給 client）的 NPC 點不到，rAthena 也一樣（Manufacturing Maniac#0）。魔物外觀的 NPC（type 0xC）可以點；一開始 `disablenpc` 的 NPC 用 `@shownpc` 叫出來（Etinifni#iz）。
- 術士的魔法房間：Hollow Stone 有 200,500 HP，它的事件標籤要設 `job_wl`，必須由角色自己打死（`@killmonster` 殺的沒有玩家），走查只走 Button Girl 的選單，再用 `@set` 跳過。
- `@killmonster` 一次殺很多隻時，ro_server 等整個迴圈跑完才執行各隻的事件標籤，每一隻都看到 `mobcount` 是 0；rAthena 是殺一隻就跑一次（`mob_dead` → `npc_event_do`）。一波死完會叫下一波的腳本（術士魔法房間）因此會變成 8、64、512 隻。2026-12-15 已修：殺完一隻、等牠的事件標籤跑完才殺下一隻（`GameApiImpl.KillInTurn`，測試 `Integration:KillMonsterEventTests`）。
- 大主教結尾的 Valkyrie of the heavens（`archbishop.txt:1323-1334`）只跑到 3／16 行，還沒查原因。
- 伺服器變數（`$`）只能用 `@set $X` 設，crawler 每條路徑結束後設回 0。NPC 變數（`.x`）和 `$@` 變數現在會跟資料庫一起還原，但這一輪量不出增益（見本地閘門）。

三轉已經補完（大主教試煉、遊俠第二三階段、術士 Button Girl、流浪者）。下一批建議寫 EP13。六城鎮剩下的缺口：公會（`!guild`）和 6 人隊伍（`--party 5`）在 2026-12-17 補上了，同一天第八輪又補上站在 NPC 旁邊的玩家（`crowd`）和壞掉的裝備（`@item2`）；還做不到的是結婚和裝備的隨機選項（沒有 GM 指令或 MCP 工具能加，Illusion Enchanter `enchan_illusion_dungeons.txt:364`）。
