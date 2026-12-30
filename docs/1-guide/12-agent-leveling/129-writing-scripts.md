# 129 怎麼寫 ro-agent 腳本：從一行到 Job 50

沒寫過設定檔的人先看[12f 怎麼寫設定檔](12f-how-to-write-yaml.md)，那篇從打開檔案教起，也有整段可以抄的範例。

這篇教你寫和改 ro-agent 的練功方案，範圍是 Base 1 到 Job 50。前半給玩家：檔案在哪、每一行管什麼、可以照抄的完整方案、開跑前後要看什麼。後半給想改內建路線的人：原稿有哪些欄位、怎麼挑地圖、怎麼檢查。

> 更新日期：2026-12-26

先講結論：

- 只寫角色名稱和 `route: 自動` 就能練。其他每一行都是用來改掉預設，沒有要改就不用寫。
- 選單的「檢查方案」會連路線的每一段一起檢查，要等幾秒到半分鐘。畫面會說看過幾段，不想等就按 Esc。物品和怪物的名字也會拿遊戲附的名稱表核對。
- 換職業的方案裡不要寫打鬥距離和技能，初學者那一段也會吃到。轉職後另開一個方案再寫。

## 1. 兩個循環，各由哪幾行控制

內圈是同一張地圖上的一趟：買、出門、打、撿、補血、回城、鑑定、存、賣。外圈只決定下一趟去哪張地圖、要不要轉職，每趟在城裡問一次。流程圖見 [121 §2](121-overview.md#2-兩個循環)。

| 哪一圈 | 決定什麼 | 寫在哪 | 沒寫時 |
| --- | --- | --- | --- |
| 內圈 | 打什麼、先打誰 | `monsters` | 照路線或地圖腳本 |
| 內圈 | 距離、技能 | `combat`、`attack_skills`、`buffs` | 照職業打法 |
| 內圈 | 喝水、坐下、逃命 | `recovery_items`、`sit_auto`、`teleport_auto` | 有預設門檻 |
| 內圈 | 撿、賣、存、買；多重就回城 | `items`；`town_service.return_weight_pct` | 普通材料賣掉，卡片和精煉材料存倉；69% |
| 外圈 | 去哪張地圖 | `route` | 沒有外圈，待在 `lock_map` 的地圖 |
| 外圈 | 轉成什麼職業 | `job_change` | 不轉職 |
| 外圈 | 何時結束、接哪個方案 | `goal` | 一直練 |
| 兩圈都有 | 倒下以後 | `safety.on_death` 管復活，外圈管要不要退一張圖 | 回存檔點，死一次退一段 |

和 openkore 的做法比較（只整理行為，沒有取用它的檔案內容；出處是[設定與打怪循環的比較](../../5-research/55-upstream/558-openkore/settings-and-hunting-loop.md)）：

| 主題 | openkore | ro-agent |
| --- | --- | --- |
| 設定檔 | 主設定、物品、怪物、撿東西各一個文字檔，物品一列好幾個數字，靠位置分辨 | 全部在 `設定.yaml`，每個值都有名稱，例如 `{ min: 1, buy_to: 3 }` |
| 拼錯欄位 | 載入時不提醒 | 拒絕載入，並說第幾行 |
| 練功地圖 | 指定一張鎖定地圖 | 一張、一串，或照職業和等級自動選 |
| 回城賣存 | 預設關閉 | 寫了 `route` 就會開 |
| 某件事失敗 | 放掉那件工作，下一圈重新判斷 | 等一下再試，越等越久；一直失敗才暫停 |

## 2. 檔案在哪裡

下面都是 `ro-agent` 資料夾裡的相對路徑，整個資料夾可以搬走。它只需要找得到 `ro_client.exe`，預設是上一層。發佈資料夾的其他內容見 [110](../110-dist-layout.md)，完整規格見 [265 §2](../../2-dev/26-agent/265-agent-control-files.md#2-設定yaml覆寫順序與-includes-組合)。

| 位置 | 用途 | 你會改嗎 |
| --- | --- | --- |
| `開始.cmd` | 選單。後面加方案名稱就直接開始 | 不用 |
| `設定.yaml` | 帳號、權限、花費上限、全部的方案 | 只改這個 |
| `範本/` | 各職業的完整方案、`全部選項.yaml`、`職業流派.txt`、`練功路線.txt`、`存賣清單.txt`、`卡片清單.txt` | 只拿來抄，更新時會換掉 |
| `紀錄/` | 統計在 `plugins/ro-agent/state/stats.sqlite3`，紀錄檔在 `logs/`。開始時加 `--record-live` 才有錄製檔，在 `plugins/ro-agent/state/replays/` | 不用 |
| `program/` | 程式和內建設定 | 不要改，更新時會換掉 |
| `方案/`、`帳號/` | 舊版留下的，還能讀。同名時以 `設定.yaml` 為準 | 建議搬過去 |

同一個欄位寫在好幾個地方時，表格越下面的越優先：

| 順序 | 來源 |
| --- | --- |
| 1 | 程式內建的預設 |
| 2 | `includes` 引入的職業打法、打王規則 |
| 3 | `route` 選到的那一段 |
| 4 | 補給的城（`home`）的商店資料 |
| 5 | `設定.yaml` 最上層，每個方案共用 |
| 6 | `plans` 底下那個方案自己寫的 |

合併時，有名稱的欄位一格一格疊上去，清單則是整份換掉。你寫了 `attack_skills`，職業打法原本的技能清單就全部不用了。只有不打的怪 `ignore_list` 會加在一起，要拿掉得寫 `ignore_remove`。

**開始一個方案。** `開始.cmd 我的弓手`，或在 `設定.yaml` 最上面寫 `start: 我的弓手` 再按兩下。加 `--observe` 只看它想做什麼，不會真的動。

**開始前檢查。** 選單的「檢查方案有沒有寫錯」會檢查方案和路線的每一段，說第幾行哪裡錯。在 `ro-agent` 資料夾開命令列也可以。只想看某一段路線，名稱寫成「方案＠階段」，階段的名稱就是路線名稱加第幾段，紀錄裡也看得到：

```text
program\ro-agent\ro_agent.exe --validate --profile 我的弓手
program\ro-agent\ro_agent.exe --validate --profile 我的弓手＠弓箭單人練功1
```

找得到遊戲程式時，名字會一起核對；找不到時，命令列會列出「待查的名稱」。改完存檔，一兩秒後自動生效；寫錯時沿用舊的設定，並告訴你錯在哪。

## 3. 一步一步加上去

每個例子都是能單獨載入的 `plans` 段落，貼進 `設定.yaml` 時取代原本的 `plans:`，或只把方案那一章貼到它下面。前面的帳號和伺服器不用動。角色名稱都是假的，請換成自己的。

### 3.1 最小的方案：自動路線

```yaml
plans:
  自動練:                         # 方案名稱，自己取
    character: { name: 小明 }     # 要上線的角色
    route: 自動                   # 看職業和 Base 等級選地圖，等級到了自己換
```

地圖、打法、喝水、賣東西、換裝備都有了。它不會轉職也不會點素質，因為轉職不能復原，要你明說。

路線大致滿意、只想換其中一張圖時，不用整條重寫，把那一張寫在 `styles` 的 `maps` 就好，寫法見[12f §4.11](12f-how-to-write-yaml.md#411-配點和轉職)。

### 3.2 固定一張地圖

```yaml
plans:
  青蛇:
    character: { name: 小明 }
    route: pay_fild02             # 斐揚森林。幾級都不換，太難也沒有前一張可退
    goal: { max_minutes: 120 }    # 練兩小時後回城整理再停，0＝不限制
```

`route` 會一起帶來要打的怪、巡邏的路、要賣的東西和補給的城。只寫 `lock_map` 不會選職業打法，所以平常用 `route`。

### 3.3 一串地圖，照等級慢慢換

```yaml
plans:
  慢慢換:
    character: { name: 小弓 }
    route:                                      # 由低到高，順序寫反會載入失敗
      - pay_fild02                              # 沒寫等級就用建議的，12 級起；第一張往下包到 1 級
      - { map: pay_dun00, levels: [24, 40] }    # 24 級才換過來。40 只檢查有沒有寫反
      - { map: mjolnir_08, levels: [50, 66] }   # 24 到 49 級都待在 pay_dun00，中間不會沒地圖
```

### 3.4 撿什麼、留什麼、賣什麼、買什麼

```yaml
plans:
  管物品:
    character: { name: 小明 }
    route: pay_fild02
    items:
      pickup: { priority_items: [青蛇卡片] }    # 先撿這個。寫了就取代內建的優先清單
      each:                                     # 一樣東西一行，比路線帶來的優先
        蛇鱗: sell                              # 回城賣掉
        青蛇卡片: store                         # 存倉
        草莓: { do: sell, keep: 20 }            # 留 20 個在身上，多的賣掉
        空瓶: skip                              # 不撿
        "蝴蝶翅膀 #602": { min: 1, keep: 3, buy_to: 3 }  # 少於 1 個就回城，帶 3 個出門
        "@equipment": sell                      # 沒穿的裝備鑑定後賣掉。不想賣改成 store
```

`#` 在 YAML 是註解，名稱帶編號時一定要加引號。`min` 是回城的門檻，`keep` 是出門帶幾個，`buy_to` 是倉庫不夠時買到幾個。同名的東西有好幾種時，程式會列出編號要你選。哪些東西值得賣見 [127](127-loot-sell-store-buy.md)。

### 3.5 藥水、休息和翅膀

```yaml
plans:
  保命:
    character: { name: 小明 }
    route: 自動
    recovery_items:                                 # 由上往下，第一個符合又有貨的就用。整份取代內建的
      - { item: 白色藥水, hp_below: 40% }
      - { item: 赤色藥水, hp_below: 65% }
      - { item: 紅色藥水, hp_below: 70% }
      - { item: 綠色藥水, when_status_active: [中毒, 沉默, 黑暗] }   # 不寫就不會解狀態
    sit_auto: { hp_enter: 45%, hp_exit: 85%, sp_enter: 0 }   # SP 不夠不坐，改用普攻
    teleport_auto: { enabled: true, hp_below: 20% } # HP 低於兩成就飛走
    town_service: { return_weight_pct: 69, resume_weight_pct: 60, max_fare: 2000 }  # 付費傳送一次最多 2000
    items:
      potions: { enabled: true, weight_pct: 20, zeny_pct: 30 }  # 自動挑藥水，最多占兩成負重、三成 Zeny
      each:
        "蒼蠅翅膀 #601": { min: 5, keep: 30, buy_to: 30 }
        "蝴蝶翅膀 #602": { min: 1, keep: 3, buy_to: 3 }
```

自動挑藥水只會買 `recovery_items` 裡有寫的種類。加速藥水和藍色糖漿另外由 `items.boosts` 管，預設開啟；藍色糖漿也要列在 `recovery_items` 才會喝，自己寫清單的法師別漏掉。自己在 `each` 寫了補血藥水的 `buy_to`，自動挑選就會關掉，完全照你的數量。法師的 SP 用完只能等，`sp_enter` 不要寫 0。

### 3.6 距離和技能（給已經轉職的角色）

```yaml
plans:
  弓手打法:
    character: { name: 小弓 }      # 已經是弓箭手
    route: 自動
    combat:
      preferred_distance: 6        # 想保持的距離，後退也退到這裡
      max_distance: 9              # 怪在 9 格內就開打
      kite_when_closer_than: 3     # 走到 3 格內就後退，0＝不後退。不能大於 preferred_distance
    attack_skills:                 # 由上往下選第一個符合的。整份取代內建的清單
      # 最高等級；至少打到 3 隻，而且不會波及不打的怪
      - { skill: 箭雨, use_learned_max: true, min_safe_hits: 3, sp_above: 30% }
      # 最後一定留一招單體，不加幾隻以上的條件
      - { skill: 二連矢, use_learned_max: true, sp_above: 20% }
```

彈藥不用寫，路線會照地圖上的怪挑箭，買到就自己換上。還沒學會的技能會跳過。其他職業的數字看 `範本/` 裡同職業的檔案，近戰是 1、1 或 2、0。

### 3.7 轉職、目標、倒下

```yaml
plans:
  練到五十:
    character: { name: 小弓 }
    route: 自動
    build: 自動                    # 照內建流派點素質和技能，也可以寫流派名稱
    job_change: [{ to: 弓箭手 }]   # Job 10、基本技能 Lv9 時自己去公會。轉了不能復原
    goal: { job_level: 50 }        # 算的是最後一個職業，初學者的 Job 不算
    safety: { on_death: respawn, keep_going: true }   # 倒下就回存檔點；小問題等一下再試，不馬上停
```

`goal.max_deaths` 不要寫 1，否則第一次倒下就停，`respawn` 沒有作用。轉職後想換另一套打法，寫 `job_change: [{ to: 弓箭手, then: 弓手打法 }]`，`then` 是另一個方案的名稱，角色要寫同一個。各主題做到哪裡（`57235ab7` 之後的版本，怎麼看自己的版本見 [121 §6](121-overview.md#6-這次改了什麼)）：

| 主題 | agent 自動做 | 寫設定就會做 | 目前要自己來 |
| --- | --- | --- | --- |
| 地圖 | `route: 自動` 換圖、太難就退一段 | 指定一張或一串 | |
| 一轉 | | 劍士、魔法師、弓箭手、服事、商人、盜賊；跆拳（Base 20）、槍手（Base 30）、超級初學者（Base 45） | 忍者，只會提醒 |
| 二轉 | | 十三個二轉都可以，Job 50 時跑任務 | 少數任務要先備好材料，見[二轉那張表](../../2-dev/26-agent/265-agent-control-files.md#二轉自己跑官方任務) |
| 素質和技能 | | `build: 自動` 或流派名稱 | 洗點 |
| 藥水、箭、翅膀、加速藥水、技能用的石頭和符咒 | 有 `route` 就會買 | 改數量和種類，或寫 `boosts`、`skill_items` 的 `enabled: false` | |
| 裝備 | 換上比較好的、在補給的城買、壞了就修 | `equip_rules` 依怪物換裝、`home` 換一座城買、`gear: { enabled: false }` 關掉 | 飾品、插卡、精煉，見 [128](128-equipment.md) |
| 組隊 | | `party` | 開第二個視窗 |

### 3.8 組隊

```yaml
party: { name: 練功小隊, leader: 小劍, members: [小服] }   # 寫在 plans 上面，全部的方案共用
plans:
  隊長: { character: { name: 小劍 }, job_change: [{ to: 劍士 }] }   # 選地圖、帶路。route 沒寫就當成自動
  隊員: { character: { name: 小服 }, job_change: [{ to: 服事 }] }   # 一轉後到城裡集合，跟著隊長
```

寫了 `party` 就不要再開 `party_follow`。加上目標和配點的版本在 [§5.5](#55-兩人隊伍)。

## 4. 內建腳本的構造（想貢獻路線的人看）

玩家不用改這裡。原稿在原始碼的 `ro_agent/`，`tools/datagen/` 的程式先核對遊戲資料，有任何一項不對就不寫檔，全對才產生 `presets/` 給程式讀。

```mermaid
flowchart LR
    S["手寫原稿：routes、maps<br/>builds、job_quests"] --> C{"build_agent_*.py<br/>核對遊戲資料"}
    C -- 有錯 --> X[說明錯在哪，不寫檔]
    C -- 全對 --> G["presets/*.json"] --> P[載入方案]
    H["presets/jobs/*.yaml<br/>職業打法"] -- 直接讀 --> P
```

### 4.1 每種檔案的欄位

| 檔案 | 主要欄位 | 其他和說明 |
| --- | --- | --- |
| `routes/*.yaml` 的路線 | `key`、`name`、`jobs`、`styles`（空的＝所有流派）、`mode`（`solo` 或 `party`）、`script`（打法檔）、`steps` | |
| 路線的每一段 | `levels`、`map`、`hunt`、`avoid`、`home`、`potions`、`values`、`sources`、`note` | `ammo`。`dps`、`range`、`targets`、`element` 是估算用的假設。`values` 分 `calculated`（只有估算）和 `both`（攻略也推薦）。`party` 是建議組合，只給人看 |
| `routes/bosses.yaml` | `mob`、`name`、`map`、`solo`、`party`、`note` | 有寫 `encounter` 的才會變成路線 |
| `maps/maps.yaml` | `map`、`title`、`levels`、`purpose`（打寶、練功、卡片）、`who`（近戰、弓箭、魔法）、`home`、`hunt`、`element`、`sell`、`note` | `avoid` |
| `builds/*.yaml` | `jobs`、`key`、`style`、`name`、`for`、`default`、`order`（素質，例如 `dex 30`）、`skills`（例如 `AC_DOUBLE 5`）、`main_skills`、`values`、`sources`、`note` | `traits`（四轉）。`values` 分 `sourced`（有攻略）和 `inferred`（推估） |
| `job_quests/*.yaml` | `job`、`name`、`from`、`quest_ids`、`script`、`pre`、`steps`、`reward` | 每一步的對話、材料和來源行號，格式見該資料夾的 `README.md`。十五個職業有步驟，會自動跑；忍者的只用來提醒 |
| `presets/jobs/*.yaml` | `combat` | `buffs`、`attack_skills`、`party_skills`、`combo_skills`、`status_cure_skills`、`equip_rules`、`mount_and_mech`、`includes` |

### 4.2 產生程式檢查什麼

| 程式 | 不通過的情況 |
| --- | --- |
| `build_agent_routes.py` | 免費傳送師到不了；能走的地方不到一半（打王的地圖除外）；要打的怪不在那張圖；圖上有王卻沒寫在 `hunt` 或 `avoid`；補給的城買不到箭或藥水；等級中間有空缺 |
| `build_agent_maps.py` | 上面前三項；`sell` 的東西那裡不會掉或商店不收；城裡買不到箭和藥水，或走不回普隆德拉 |
| `build_agent_builds.py` | 點數超過、前置技能沒先點、技能不屬於那個職業、沒有來源、預設流派不是剛好一個 |
| `build_agent_jobs.py` | 任務編號或 NPC 位置和伺服器腳本不同；選項的中文和遊戲文字不同；材料在那裡不會掉 |

在原始碼根目錄執行，例如 `python tools/datagen/build_agent_routes.py --rathena upstream/rathena --tables dist/data/tables --check`。加 `--check` 只比對、不寫檔。配點那一支要改成 `--tables build`，它需要的 `skill_list.tsv` 不在 `dist/data/tables`。2026-12-25 四支都回答 `up to date`。

改了一份手寫檔，別的產物也可能跟著過期，例如 `maps.yaml` 會影響箭的表。最後跑一次 `python tools/datagen/check_agent_data.py --fix`，它會照順序重做所有過期的檔案。

### 4.3 挑地圖的步驟

1. 決定等級和每秒傷害。傷害照同職業那一段的 `dps`，實際打起來比較慢就改小。
2. 列出經驗前幾名：`python tools/datagen/rank_hunting_spots.py --rathena upstream/rathena --level 35 --dps 250 --range 9 --no-boss --by base_hour --top 14`。
3. 對候選地圖各跑一次 `--map 代號`，看主動怪數量（`attack first`）、最大攻擊力（`max atk`）和王（`boss`）。
4. 加上會用到的箭或法術屬性（例如 `--element Fire`）再跑一次，再把傷害砍半跑一次。砍半就掉很多名次的地圖，裝備差的時候不要去。想賺錢就用 `--by zeny_hour` 排。
5. 查離城多遠：免費傳送師到不到得了、回程要不要蝴蝶翅膀、最近的城賣不賣箭。
6. 寫進原稿，跑 `--check`，再到遊戲裡打一趟。

工具只算經驗、掉落和找怪的時間。休息、喝水、閃避、其他玩家都沒算，數字只能拿來比地圖。

### 4.4 實例：弓箭手 Base 30 到 40

條件是 Base 35、每秒傷害 250、射程 9。先把方案載入，看它實際會用哪種箭：這個等級的內建路線帶火箭矢 #1752，所以主要看火屬性。數字都是每小時的估算，1 倍。

| 地圖 | 火屬性經驗 | 火屬性、傷害 120 | 無屬性經驗 | 收入（Zeny，火） | 主動怪 | 最大攻擊力 |
| --- | --- | --- | --- | --- | --- | --- |
| `moc_fild03` 蘇克拉特沙漠 | 315,904 | 191,663 | 251,276 | 13,722 | 23 | 130 |
| `mjo_dun02` 妙勒尼廢礦 2樓 | 278,764 | 174,252 | 228,775 | 30,227 | 46 | 115 |
| `pay_dun00` 斐揚洞穴 1樓 | 256,557 | 176,831 | 232,349 | 41,463 | 42 | 51 |
| `cmd_fild07` 發樂斯 燈塔島 | 243,324 | 140,287 | 239,644 | 16,005 | 118 | 139 |
| `pay_fild07` 斐揚森林 | 205,808 | 146,027 | 178,188 | 42,900 | 0 | 51 |
| `xmas_dun01` 玩具工廠倉庫 | 162,563 | 97,923 | 176,615 | 49,130 | 1 | 112 |

只有 `xmas_dun01` 有王：波利之王和天使波利。這樣判斷：

- `cmd_fild07` 先刪掉。主動怪 118 隻、攻擊力最高，傷害不夠時經驗掉得最多，弓箭手被貼住就要一直後退。
- `pay_dun00` 和 `mjo_dun02` 傷害 120 時差不多，但前者攻擊力不到一半，收入也多。裝備差就留在 `pay_dun00`。
- 傷害有 250 時 `mjo_dun02` 多 9%。Base 40、傷害 300 再算一次是 267,503 對 236,856，多 13%，這時換過去才明顯划算。
- `moc_fild03` 經驗第一，收入卻最少，怪的等級是 45 到 48。工具沒算命中和閃避，要實際打過才知道 35 級能不能待，列為可以試的改進。
- 只想賺錢就去 `xmas_dun01`，薑餅 #538 定價 1,000，賣給商店 500。看到那兩隻王會自己飛走。

內建的弓箭手路線在 34 級換到 `mjo_dun02`，說得通。裝備差或常倒下的人可以晚到 40 級再換。下面這份只有資料和估算支持，沒有實際打過：

```yaml
plans:
  弓手三十到五十:
    character: { name: 小弓 }
    route:
      - pay_fild02                              # 12 級起
      - { map: pay_dun00, levels: [18, 40] }    # 18 到 39 級。補給在斐揚，只買得到一般箭矢
      - { map: mjo_dun02, levels: [40, 50] }    # 40 級起，傷害夠了再來。會自己帶火箭矢
      - mjolnir_08                              # 50 級起
```

## 5. 可以直接用的方案

### 5.1 初學者到 Job 50，全自動

```yaml
plans:
  全自動到五十:
    mode: active                                         # 正式操作。observe＝只看建議
    character: { name: 小弓, create_if_missing: true }   # 換成你的角色；沒有就幫你建立
    route: 自動
    build: 自動
    job_change: [{ to: 弓箭手 }]             # 可換成其他一轉職業，忍者除外
    goal: { job_level: 50, max_deaths: 0 }   # 到 Job 50 先回城整理再停，之後再決定二轉
    safety: { on_death: respawn, keep_going: true }
    town_service: { max_fare: 2000 }         # 沒翅膀時可以坐付費傳送
    items:
      each:
        "蝴蝶翅膀 #602": { min: 1, keep: 3, buy_to: 3 }
        "@equipment": store                  # 裝備鑑定後先存著，確定不用再改成 sell
```

想讓二轉也自動跑，把 `job_change` 改成 `[{ to: 弓箭手 }, { to: 獵人 }]`，其他職業照樣換成自己的。這時 `goal.job_level: 50` 算的是二轉職業的 Job。騎士、獵人、祭司、吟遊詩人測過，開始前要多少錢、準備什麼見[265](../../2-dev/26-agent/265-agent-control-files.md#二轉自己跑官方任務)。

### 5.2 單地圖打寶

```yaml
plans:
  青蛇賺錢:
    character: { name: 小商 }
    route: { map: pay_fild02, aim: 打寶 }   # 全部的怪都不會先動手。寫 單地圖打寶 就自己挑地圖
    build: 自動
    spending: { max_total: 0, min_zeny_left: 0 }   # 不限制。存到錢後再調高 min_zeny_left
    items:
      pickup: { priority_items: [青蛇卡片, 魔菇卡片] }
      each:                            # 蛇鱗、毒牙、草莓路線會自己賣，不用寫
        青蛇卡片: store
        魔菇卡片: store
        "@equipment": sell
```

主要收入是蛇鱗 #926（定價 82）、毒牙 #937（148）和草莓 #578（200），商店用定價的一半收。實測過的是一行版 `route: pay_fild02`：Base 50 商人 18 分鐘跑四趟，Zeny 從 24 變 30,771，2026-12-25，經驗和掉寶 100 倍，一次（[284 §2.5](../../2-dev/28-agent-testing/284-agent-live-results.md#25-單張地圖與地圖清單2026-12-25)）。不能當正常倍率的收入。

### 5.3 專門打一樣東西

```yaml
plans:
  打腐屍卡:
    character: { name: 小明 }
    route: pay_dun00                       # 斐揚洞穴 1樓，有 40 隻腐屍
    goal: { collect_items: { 腐屍卡片: 1 } }   # 撿到一張就回城停下。買的和倉庫拿的不算
    monsters:
      priority_order: [腐屍, "@others"]    # 先打腐屍。沒列在路線裡的怪，本來就被打才還手
      rules:                               # 路線原本會主動打這三種，改成被打才還手
        邪骸戰士: { policy: retaliate }
        波波利: { policy: retaliate }
        吸血蝙蝠: { policy: retaliate }
    items:
      pickup: { priority_items: [腐屍卡片] }
      each: { 腐屍卡片: store, 亡者指甲: sell }   # 亡者指甲掉率 90%，用來付藥水錢
```

腐屍卡片 #4038 的 1 倍掉率是 0.1%，平均要打約 1,000 隻，運氣差會更久。要打別的東西，把地圖、怪和物品名稱一起換掉。

### 5.4 比建議晚一點換地圖

```yaml
plans:
  穩穩練:
    character: { name: 小劍 }            # 近戰用這串
    build: 自動
    route:                               # 每張都比建議的等級晚幾級
      - { map: pay_fild02, levels: [12, 38] }
      - { map: mjo_dun02, levels: [42, 60] }
      - { map: mjolnir_03, levels: [66, 80] }
      - { map: yuno_fild07, levels: [80, 95] }
    goal: { job_level: 50 }              # 倒下回存檔點是預設，不用寫
```

倒下一次就退回前一張，升 1 級後再試；再倒下要升 2 級、3 級。Base 滿級後不會再升級，改成過 4 小時再試。弓箭手和法師的清單可以抄 `範本/單地圖練功.yaml`。

### 5.5 兩人隊伍

```yaml
party: { name: 練功小隊, leader: 小劍, members: [小服] }   # 角色名稱要和遊戲裡一模一樣
build: 自動                              # 寫在 plans 上面，兩個方案共用
goal: { job_level: 50 }
safety: { on_death: respawn, keep_going: true }
plans:
  隊長: { character: { name: 小劍 }, job_change: [{ to: 劍士 }] }   # 隊長用劍士系，才有組隊路線
  隊員: { character: { name: 小服 }, job_change: [{ to: 服事 }] }   # 跟著補血、上輔助，不撿東西
```

兩個角色要在兩個帳號，方案裡各自加 `account`，寫法見 [265 §5.6](../../2-dev/26-agent/265-agent-control-files.md#56-account帳號密碼pin-與伺服器)。分別執行 `開始.cmd 隊長` 和 `開始.cmd 隊員`。先到 Job 50 的會先停下，另一個等一陣子後自己練（推論，沒測過）。

劍士加服事測過一次：約 9 分半，隊長 53→78、隊員 57→78，2026-12-25，經驗和掉寶 100 倍。之後兩人在太難的地圖都倒下，自動退回低一級的地圖（[284 §4.2](../../2-dev/28-agent-testing/284-agent-live-results.md#42-兩人自動組隊2026-12-25)）。三人以上沒測過。

## 6. 這個專案踩過的錯

出處欄的編號在 [281](../../2-dev/28-agent-testing/281-agent-lessons.md)、[282](../../2-dev/28-agent-testing/282-agent-lessons-combat.md)、[283](../../2-dev/28-agent-testing/283-agent-lessons-town-and-host.md)、[284](../../2-dev/28-agent-testing/284-agent-live-results.md)。

| 症狀 | 原因 | 要寫的行 | 出處 |
| --- | --- | --- | --- |
| 檢查通過，進遊戲卻說練功路線換不過去 | 路線先把箭設成不帶（`keep: 0`），方案只寫 `min` 和 `buy_to`，合起來變成門檻比攜帶量高。現在 `keep` 沒寫就和 `buy_to` 一樣，檢查也會看每一段 | 舊版本寫 `箭矢: { min: 200, keep: 1500, buy_to: 1500 }`，或整行不寫 | 這次驗證發現 |
| 唯一的武器被賣掉 | 沒穿在身上的武器被當成多餘的裝備。`57235ab7` 之後的版本會自己裝上，也不賣它 | 舊版本寫 `"@equipment": store`，或 `"武器名 #編號": keep` | 283 §4.27 |
| 補完貨回不了城，或一路用走的 | 沒有蝴蝶翅膀，也不准付費傳送 | `"蝴蝶翅膀 #602": { min: 1, keep: 3, buy_to: 3 }`、`max_fare: 2000` | 283 §4.30、§4.31 |
| 箭一下就用完，或一支都沒買 | 藥水太多，負重被占滿 | 藥水交給 `potions: { enabled: true, weight_pct: 20 }`，不要自己寫一百瓶 | 283 §4.18 |
| 剛開始沒錢，東西存不進倉庫 | 倉庫要手續費，上限或保留金額擋住了 | `spending: { max_total: 0, min_zeny_left: 0 }`、`sell_others_below_zeny: 3000` | 283 §1.4、§4.40 |
| 在同一張圖一直倒下 | 地圖太難，而且只寫一張，沒有前一張可退 | `route` 寫成清單或 `自動` | 284 §4.2 |
| 有藥水卻不喝，或某種藥水不買 | 自己寫的 `recovery_items` 取代了內建清單，漏掉那一種 | 每種要用的藥水都寫一行 | 283 §4.18 |
| 法師坐著也不回 SP | 帶太多藥水，負重 70% 以上不會自然恢復 | `weight_pct: 20`，不要調高 `return_weight_pct` | 282 §9.4 |
| 弓箭手打一下坐一下 | 為了 SP 坐下 | `sit_auto: { sp_enter: 0 }` | 282 §9.3 |
| 只剩一隻怪時不放技能 | 每一招都要求兩隻以上 | 清單最後留一招沒有 `min_safe_hits` 的 | 282 §9.7 |
| 轉職後還用舊打法 | 方案寫死了 `includes`、`combat` 或技能 | 用 `route: 自動`，或 `job_change` 加 `then` | 282 §9.9 |
| 換地圖後走到奇怪的地方 | 留著上一張圖的 `center`、`waypoints` | 換成 `route`，把那些座標刪掉 | 283 §9.1 |
| 轉職材料被賣掉 | 內建的賣店清單有「毛」這類材料 | `毛: store` | 283 §4.28 |

第一項是舊版本的對照：同一份 `route: 自動` 的方案，載入初學者和六個一轉職業的 100 段。沒寫 `keep` 有 85 段失敗，只剩弓箭手的 15 段能用；寫了就全部通過。所以弓箭手方案也會在初學者階段停住。載入失敗是實際跑出來的，「進遊戲會停住」是讀程式的推論，沒有在遊戲裡重現。

## 7. 開跑前、跑完後

開跑前：

1. 「檢查方案」沒有錯誤，提醒都看過。改過 `items` 就再檢查 `方案＠初心者單人練功1` 和轉職後的第一段。
2. 會用到的武器穿在身上，或寫成 `keep`、`store`。
3. 身上有蝴蝶翅膀，或有 1,000 Zeny 可以買。存檔點在補給的城，不確定就設普隆德拉。
4. `spending` 的上限、`job_change` 和 `build` 都是你要的，後兩個不能復原。
5. 先用 `--observe` 看五分鐘，再正式跑 30 分鐘，都沒問題才長時間掛著。

跑的時候看視窗的五頁，按 1 到 5 切換：

| 看到什麼 | 去哪頁 | 怎麼改 |
| --- | --- | --- |
| 每小時經驗比上一張圖低 | 總覽 | 換回上一張，或把新地圖的起始等級往後調 |
| 幾分鐘就回城一次 | 紀錄，找回城的原因 | 補給不夠就加 `keep` 和 `buy_to`；太重就把不值錢的寫 `skip` |
| 一直喝水 | 總覽的補給 | 換低一點的地圖，不要只加藥水 |
| 東西賣錯或沒賣 | 物品，每一件都寫原因 | 在 `items.each` 加那一樣 |
| 設定好像沒生效 | 設定，寫著值來自哪個檔案第幾行 | 被別的來源蓋掉了，寫到方案裡 |
| 站著不動 | 紀錄的「全部」，看略過的原因 | 照原因改；看不懂就錄一次 |

要仔細找原因就加 `--record-live` 再跑一次，然後用 `program\ro-agent\ro_agent.exe --replay 錄製檔.jsonl` 重看，不用開遊戲。一次只改一個地方，前後各跑同樣的時間再比；經驗、死亡次數、回城次數和 Zeny 一起看，只看經驗會挑到一直倒下的地圖。

## 資料來源

- 設定和規則：`ro_agent/src/ro_agent/config/` 的 `models.py`、`rules.py`、`route_layer.py`、`shortcuts.py`，和 [265](../../2-dev/26-agent/265-agent-control-files.md)。兩個循環：`behavior/town/trip.py`、`behavior/routes.py`。
- 物品編號和定價查 `agent_catalog.tsv`，1 倍掉率查 rAthena `db/re/mob_db.yml`。地圖數字是 `rank_hunting_spots.py` 2026-12-25 的估算。
- 範例驗證：每一段含 `plans:` 的 YAML 都存成暫時的 `設定.yaml`，用程式的 `FileProfileLoader` 和 `validate_profile` 讀過，名稱用完整的物品、怪物、技能、地圖表查。路線再把初學者和六個一轉職業的每一段各載入一次。

## 還沒確認的事

- 範例都只驗證到能載入、設定有效。除了標明實測的，沒有在遊戲裡跑過。
- 正常倍率下每張地圖的實際經驗、收入和死亡次數。寫好腳本的 16 張地圖，實際打過的只有 `pay_fild02`、`pay_fild07` 和 `mjolnir_08`。
- 三人以上的隊伍，以及中途加入的隊員。

[回索引](README.md)
