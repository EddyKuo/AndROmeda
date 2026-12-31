# 508 RO Agent 共用任務、練功與打寶設定

2026-12-30，原始碼與資料量統計基準為 `b57476590`。同步至 `a39a9251a` 後，另核對任務數量、路線與賺錢選圖設定。本次讀取原始碼與現有資料，統計 Git 追蹤的檔案及隨附 JSON。未啟動遊戲、執行 Agent 或驗證新方案。以下先說明現況，再列出可實作的改動。

## 1. 同一套流程，依角色能力選打法

一名騎士和一名獵人在同一張圖收集同一種材料。兩人都要找怪、接敵、擊殺、撿取、核對數量，必要時回城。騎士要靠近，獵人要保留距離並確認箭矢。這些差異可以由流派、角色狀態和地圖資料決定。任務只需要說明要哪種材料、要幾個、去哪裡、如何確認完成。

現有架構已做到大部分分工。先沿用設定層，讓新增一般任務、換地圖或改打寶策略都能只改資料。只有遇到新的遊戲機制才加程式。

| 問題 | 現有設定或資料 | 執行時的判斷 |
| --- | --- | --- |
| 角色要成為誰 | `job_change`、`build`、[職業範本](../../ro_agent/presets/careers/盧恩龍爵.yaml) | 依當前職業、等級與轉職前置條件選下一步 |
| 要做哪些任務 | 轉職、技能、伊甸園、經驗任務的 YAML | 依任務紀錄、物品、位置與對話辨識進度 |
| 何時換圖 | `route`、`leave_map`、[地圖與怪物](../../ro_agent/routes/swordman_merchant.yaml) | 看角色能力、傷亡、隊伍、補給及地圖收益 |
| 怎麼打 | [雙手劍](../../ro_agent/presets/jobs/dragon_knight.yaml) 與 [弓箭](../../ro_agent/presets/jobs/bow_ranged.yaml) 的距離、技能、彈藥 | [combat.fight](../../ro_agent/src/ro_agent/behavior/combat.py) 按距離、技能狀態和目標決定當下動作 |
| 撿什麼，何時停 | `items.pickup`、`items.each`、`goal` | [loot](../../ro_agent/src/ro_agent/behavior/loot.py) 檢查歸屬、負重及物品價值，[goals](../../ro_agent/src/ro_agent/behavior/town/goals.py) 判斷是否達標 |
| 回城做什麼 | `town_service`、物品分組、裝備目標 | [goods](../../ro_agent/src/ro_agent/behavior/town/goods.py) 與 [storing](../../ro_agent/src/ro_agent/behavior/town/storing.py) 保留任務、裝備及補給需要的數量 |

## 2. 哪些資料目前已經共用

### 任務

[轉職資料格式](../../ro_agent/job_quests/README.md) 已能描述前置條件、NPC、對話選項、材料和步驟。以[騎士](../../ro_agent/job_quests/knight.yaml)為例，同一任務編號可再用地圖或持有物品區分進度。程式依順序挑第一個符合的步驟。順序有意義，不能直接把步驟按任務編號排序。

[job_quests.from_data 的資料讀取](../../ro_agent/src/ro_agent/config/job_quests.py) 和 [ExpQuests](../../ro_agent/src/ro_agent/config/exp_quests.py) 共用 `JobQuest` 資料結構。隨附資料有 71 筆轉職、177 筆經驗、28 筆伊甸園任務鏈與 2 筆技能任務。新版經驗任務增至 308 筆，另有 189 筆劇情任務，透過 `read_stories` 讀入同一模型。這些是各份 JSON 的列數，與實機完成數分開計算。

[choice.choose](../../ro_agent/src/ro_agent/behavior/job_quest/choice.py) 決定先做哪個任務，通常依序考慮轉職、技能、裝備、伊甸園與經驗任務。轉職前需要進入危險地圖時，可能先去拿裝備。[run._step](../../ro_agent/src/ro_agent/behavior/job_quest/run.py) 和 [progress.next_step](../../ro_agent/src/ro_agent/behavior/job_quest/progress.py) 負責找下一步並執行。一般對話、採集、傳送和施法可以共用。競速、考場、特定技能驗證等保留專用處理，讓任務資料指定要使用哪個處理器。

### 練功、打寶與收集材料

[StepLayers](../../ro_agent/src/ro_agent/config/step_layers.py) 將路線與採集需求轉成設定。[route_layer](../../ro_agent/src/ro_agent/config/route_layer.py) 已經共用地圖、目標怪物、物品和補給設定。任務缺材料時，[gather.step](../../ro_agent/src/ro_agent/behavior/job_quest/gather.py) 決定買、打或先賺錢，採集方案生效後交回一般戰鬥流程。

差別集中在選圖、停止條件和哪些東西必須留下。練功按等級及實際能力衡量，賺錢看淨收益與風險，材料看缺口及來源。即使是同一地圖，換武器或缺藥也會改變可承受的風險。[角色能力估算](../../ro_agent/src/ro_agent/behavior/ground_risk.py) · [賺錢選圖](../../ro_agent/src/ro_agent/behavior/earning.py) · [路線切換](../../ro_agent/src/ro_agent/behavior/routes.py)

### 資料量

| 統計範圍 | 結果 | 意義 |
| --- | --- | --- |
| `ro_agent/src` 的 Python（舊版） | 343 份，88,246 行 | 包含註解、空行和產生的資料表 |
| 檔名結尾為 `_table.py` | 19 份，17,490 行，約 19.8% | 以檔名統計，包含裝備、地圖、武器和價格等資料。搬到 JSON 會改變行數，仍須維護來源和產生器。2026-12-30 已搬成 JSON，見 [257 §1.5](../2-dev/25-programs/257-data-generators-design.md#15-ro-agent-的資料表) |
| [routes.json](../../ro_agent/presets/routes.json) | 89 條路線、653 個階段、90 張地圖 | 以每個 `steps[]` 的 `map` 分組，逐欄比對 JSON 值 |
| 同圖的欄位變化（舊版） | `waypoints`、`home`、`bosses` 各有 90 組「地圖＋值」，`hunt` 有 141 組，`ammo` 有 151 組，`levels` 有 332 組 | 目前每張圖只有一組巡走點、補給城和首領清單。目標、彈藥與等級仍有差異 |

例如 `pay_fild03` 出現 40 次，只有一組巡走點，但有三組目標、四組彈藥和九組等級範圍。[build_agent_routes.py](../../tools/datagen/build_agent_routes.py) 已從地圖資料產生巡走點，並按獵物清單排除要討伐的首領。先共用來源，保留各階段覆寫和首領戰的例外。現有結果相同的欄位仍可能在未來分歧。

## 3. 今天就能共用的設定

下面是沿用現有欄位的示意，兩份方案用同一套補給與存賣策略。角色名、地圖與流派需對照實際角色。兩份方案各自選用，沒有指定自動轉職。 [單地圖玩法](../1-guide/12-agent-leveling/12j-careers-and-one-map.md) · [設定合併](../../ro_agent/src/ro_agent/config/loader.py)

```yaml
town_service:
  hunt_min: 45
  return_weight_pct: 69
  resume_weight_pct: 60
items:
  each:
    "@精煉材料": store
    "@寶石": sell
plans:
  劍士練功:
    character: { name: 雷恩 }
    build: 雙手劍
    route: { map: pay_fild02, aim: 練功 }
    goal: { base_level: 34 }
  弓手打寶:
    character: { name: 艾琳 }
    build: 弓箭
    route: { map: pay_fild02, aim: 打寶 }
    goal: { stock: { 蛇鱗: 30 } }
```

斐揚森林的青蛇會掉蛇鱗，見 [12c 打寶地圖](../1-guide/12-agent-leveling/12c-steady-farming.md)。現有 `goal.stock` 計入持有量，含本次已讀取的個人倉庫，並保留目標物。只計本趟新取得的數量則寫 `goal.collect_items`，另設保留規則。不同目標類別先達成者可結束，不能直接用多個欄位表示全部都要達成。[Goal](../../ro_agent/src/ro_agent/config/models.py) · [庫存計算](../../ro_agent/src/ro_agent/behavior/town/stock.py)

## 4. 建議先做的三項改動

> **2026-12-30：A 和 B 做完了，C 先不做。** 結果寫在[第 6 節](#6-a-和-b-的結果)。下面是當時的建議原文。

### A. 讓打寶和任務採集共用材料需求

目前 `goal.stock`、`progress.materials`、裝備清單及技能需求分別供撿取、存倉、販售等流程查詢。先整理出同一份唯讀需求清單，按物品 ID 記錄來源、目標數量、可用容器、是否可買、是否需保留以及完成證據。每個決策週期只計算一次，背包、任務步驟或方案有變動時重算。

從 [loot.what_we_came_for](../../ro_agent/src/ro_agent/behavior/loot.py) 和 [goods.why_not_sold](../../ro_agent/src/ro_agent/behavior/town/goods.py) 開始。先保留既有判定順序和理由，再逐步接上存倉、買入與消耗。不同任務可能共用一件道具，也可能各自消耗一份。保留每筆需求的用途，不能一律相加或取最大值。不可用未讀倉庫推斷庫存為零。

### B. 讓共用策略能單獨調整

[earning.py](../../ro_agent/src/ro_agent/behavior/earning.py) 在舊版使用固定選圖門檻。新版已提供 `when_poor.deaths_an_hour` 和 `when_poor.as_good_pct`，可調整優先選擇的死亡風險與接近最佳收益的範圍。連續觀察 240 秒，擊殺低於估計的 30% 時暫避 30 分鐘。這些是可調的策略參數，適合集中成一組有預設值和範圍檢查的設定。

首批只需開放觀察時間、擊殺比例與暫避時間。保留目前三段候選順序、同角色穩定選圖、指定地圖與自動選圖的差異。原有 `leave_map`、`when_poor`、`town_service` 已能設定的欄位直接沿用。把原本散落的值整理到 [models.py](../../ro_agent/src/ro_agent/config/models.py)，由現有 Schema、範本和說明產生流程同步更新。

### C. 共用任務資料的驗證與載入

先統一各類任務共用欄位的檢查，包含任務識別、地圖、NPC、物品、對話及步驟。保留各類任務的前置條件、獎勵判定、重複限制與成功證據。新增只使用既有動作的任務時，應只需新增資料和測試案例。

目前 [任務讀取](../../ro_agent/src/ro_agent/config/job_quests.py) 按預設目錄快取產生的 JSON。修改原始 YAML 後要走產生器，玩家的 `設定.yaml` 重載與資料庫更新是兩條流程。若要讓玩家新增任務，先以獨立資料包實作，驗證通過才切版。執行中的任務保持原資料版本，避免同一個步驟索引指向另一個 NPC。未知操作、無法辨認的對話和證據不足時交給玩家。

## 5. 驗收方式

| 變更 | 驗收 |
| --- | --- |
| 共用設定 | 同一張圖換雙手劍與弓箭流派，任務目標、回城條件和保留清單一致，距離、技能與彈藥依角色不同 |
| 任務採集 | 轉職和經驗任務共用同一種材料，分別測已有足量、缺料、可買、買不起、只能打怪與倉庫未讀。完成後恢復原方案 |
| 打寶 | 分別測 `stock` 與 `collect_items`，包含舊庫存、買入、領倉、伺服器自動撿取和角色自行撿取。任務用品、裝備材料和受保護物品不得被誤賣 |
| 路線 | 固定圖維持原地，自動選圖可換圖。測首領討伐、隊員跟隨、死亡退圖、缺錢、缺彈藥與無法取得地圖資料 |
| 相容性 | 舊設定不加新欄位時，以同一組錄製檔核對選圖、動作、交易數量、停止原因與權限。只調一個參數時，差異需能追溯到該參數 |
| 資料驗證 | 拒絕重複識別、未知動作、無效地圖、錯誤數量及步驟引用。更新失敗保留先前可用版本。確認同路徑更新能辨識新資料 |

先用既有 [設定測試](../../ro_agent/tests/unit/config/)、[任務測試](../../ro_agent/tests/unit/job_quest/) 與 [城鎮測試](../../ro_agent/tests/unit/town/) 核對行為，再依 [281](../2-dev/28-agent-testing/281-agent-lessons.md) 安排實機驗證。衡量成果時，記錄新增一個普通任務或調整一種打法要改幾份手寫檔案，以及是否還要改 Python。產生檔另計。

## 6. A 和 B 的結果

2026-12-30，分支 `refactor/agent/item-needs`。沒有實機測試，都是單元測試。

### A. 共用材料需求

寫成 `behavior/claims.py`，說明在 [265 §5.39](../2-dev/26-agent/265-agent-control-files.md#539-誰還要這件東西)。改之前先列出每個步驟問了哪幾個來源，下面這些漏問了一部分：

| 步驟 | 以前問的 | 漏掉的後果 |
| --- | --- | --- |
| 做箭 | 任務、轉職、裝備清單 | `goal.stock` 要的被做成箭。[12c](../1-guide/12-agent-leveling/12c-steady-farming.md) 的範例「燃燒的心臟 100 個」就是做火箭矢的材料，學過「製作箭矢」的弓手照那樣寫，會邊收集邊用掉 |
| 做箭（倉庫裡的） | 都沒問 | 把任務材料從倉庫拿出來，到背包又認得不能用，再放回去 |
| 做藥水、吃、喝草藥、精煉、插卡 | 任務、轉職、裝備清單 | `goal.stock` 要的被用掉。卡片插進去就拿不出來 |
| 吃 | 同上 | 商人學「大聲吶喊」要的香蕉汁被喝掉 |
| 從倉庫拿出來賣 | 轉職、裝備清單、`goal.stock` | 技能任務的材料被賣掉 |

- `goal.stock` 那六個測試在舊程式上先跑過，全部失敗。改完後，五種來源對九個步驟的 63 個測試全過。表裡其他幾列是讀程式找到的，沒有在舊程式上重現。
- 原有的判斷順序和玩家看到的理由沒有改，城鎮和任務的 2,611 個舊測試不用改內容就通過，只有兩個函式換了模組名稱。
- **附帶的好處**：把技能任務要的材料拆到 `job_quest/untaught.py` 以後，`behavior/` 裡互相引用成一圈的模組從 10 個減到 2 個（`town.travel`、`town.wing_shops`）。
- **沒有照建議做的**：每筆需求沒有記「可用容器、是否可買、完成證據」。這三項現在只有收集和存倉各自用一次，沒有第二個人要問，放進清單也沒有人讀。

### B. 可調的賺錢選圖

`when_poor` 多了 `watch_min`（4 分鐘）、`few_kills_pct`（30）、`empty_rest_min`（30 分鐘），預設值就是原本寫在程式裡的數字，沒寫的方案行為不變。`few_kills_pct: 0` 表示不因為殺太少而換圖。三段候選順序、同角色固定選同一張、指定地圖的規則都沒有動。

### C. 任務資料的驗證與載入

先不做。目前沒有玩家自己加任務的需求，產生器和 `check_agent_data.py` 已經擋得住寫錯的資料。
