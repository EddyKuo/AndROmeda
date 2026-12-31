# 265 Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本

2026-12-23 · 已實作（YAML 格式 ＋ 方案 B 獨立外部程序外掛），欄位以 `ro_agent/src/ro_agent/config/models.py` 為準 · 配合 [262 外掛平台](262-client-plugin-platform.md)、[263 自動遊玩外掛](263-client-agent.md) 與 [264 職業戰鬥策略](264-agent-job-profiles.md)，定義「`ro_client` 薄宿主」「外部 `ro-agent` 程序」與「人類可讀可改的 YAML 設定檔」三層分工、目錄結構、Schema 防呆規則與完整範本。

分檔模型參考上游唯讀 submodule `upstream/openkore/`（`control/`、`plugins/profiles/profiles.pl`）與研究筆記 [558 OpenKore 設定檔與資料表](../../5-research/55-upstream/558-openkore/config-and-tables.md)，底層語法改用**標準 YAML（`.yaml`）搭配 JSON Schema**。隨附範本在 `ro_agent/presets/`，本文的範本和它不同時，以隨附的檔案為準。還沒有作用的設定見 §5.9。

給玩家看的教學和可以照抄的範例在[12f 怎麼寫設定檔](../../1-guide/12-agent-leveling/12f-how-to-write-yaml.md)。增減選項時，那篇有寫到的也要一起改。

---

## 1. 三層架構分工：不動 `ro_client`，改 YAML 就能改行為

系統嚴格拆成三個獨立層級，確保**「開發或調整 Agent 不用一直改 `ro_client`」**，且**「一般使用者打開 `.yaml` 就看得懂、改得動、不會數錯欄位」**：

| 層級 | 位置 | 修改頻率與對象 | 負責內容 |
| --- | --- | --- | --- |
| **1. `ro_client` 薄宿主** | `ro_client/src/game_api/`<br/>`ro_client/src/plugins/` | **維護版本化核心**（Client 開發者） | 提供 `127.0.0.1` NDJSON IPC（[261](261-client-game-api.md)）、增量快照、地形尋路／射線查詢、繁中／Aegis 名稱查表、實體鍵鼠優先接管、硬性防誤賣護欄，以及代繪外掛宣告式面板。**完全不含 Agent 邏輯，也不連 YAML 函式庫** |
| **2. 外部 `ro-agent` 程序** | [Python 專案 `ro_agent/`](267-python-agent-implementation.md)<br/>（安裝至 `dist/ro-agent/program/ro-agent/`） | Agent 開發者（獨立建置、可 `/plugin restart` 熱重啟） | 作為獨立子程序連上 `ro_client` IPC；負責解析 `.yaml` 與驗證 Schema、執行任務樹／選怪評分／戰鬥與回城狀態機、維護統計與重播紀錄（寫入 `state/`） |
| **3. 可修改 YAML 設定檔** | 玩家的全部設定：`dist/ro-agent/設定.yaml`<br/>可以照抄的：`dist/ro-agent/範本/`<br/>預設值：程式裡的 `presets/` | **一般玩家／調打法的人**（VS Code 或任意文字編輯器） | 決定練功地圖、喝水與瞬移門檻、職業技能順序、哪些怪打或飛、哪些東西撿／存倉／賣店。存檔後在遊戲內點「重載設定」或輸入 `/agent reload` 驗證通過後生效，**免改程式、免重編、免重登** |

### 1.1 為什麼用「OpenKore 分檔模型 ＋ 標準 YAML」取代原生 `.txt`

隨附的預設值沿用 `upstream/openkore/control/` 的分法，一張表管一件事、由上往下依序匹配。玩家的設定全部在 `設定.yaml`，一個方案一章，原本各表的內容寫在方案裡同名的段落（§2.3）。下表的 `items.yaml`、`monsters.yaml`，在方案裡就是 `items:`、`monsters:` 兩段：

| OpenKore 原生設計（`upstream/openkore/control/`） | 本專案 YAML 做法 | 具體改良效益 |
| --- | --- | --- |
| `mon_control.txt` 的 9 欄無名數字<br/>（`蜂兵 2 0 0 0 8 1 80 0 1.5`） | `monsters.yaml` 具名鍵值<br/>（`policy: aggressive_first, min_base_level: 8, threat_weight: 1.5`） | **不必背第幾欄是什麼數字**，只填需要改的欄位，其餘自動套預設值 |
| `items_control.txt` 的 `0 1 0` 位置旗標<br/>（填錯一欄就把「存倉」變「賣店」） | `items.yaml` 明確分開 `supplies:`、`default_excess: store` 與 `sell_whitelist:` | **語意一目了然**，結構上不可能因少打一個空白就把稀有寶物誤標成賣店 |
| 自創 `.txt` 語法無編輯器支援、不許行尾 `#` 註解（`FileParsers.pm:501`） | 標準 `.yaml` ＋ 隨附 `schemas/*.schema.json` | 支援任意位置 `#` 中文註解；**VS Code 開檔自動出現中文欄位說明、列舉值自動補全與縮排／型別錯誤紅線**，與本專案 [packets.yaml](../../../protocol/packets.yaml) 及 rAthena `.yml` 生態一致 |
| `config.txt` 前段包含帳號、密碼、PIN、`XKore` DLL 注入參數 | **帳密集中在一章** | 帳號、密碼和 PIN 只能寫在 `account`，或用環境變數給，方案的其他欄位和 `jobs/*.yaml` 都沒有放帳密的地方。要分享設定時，清掉 `account` 就好（§5.6） |
| `tables/recvpackets.txt`、`items.txt`、`.fld2` 需手動同步 | **免維護** | 直接透過 IPC `query.resolve_name` 與 `query.path` 查詢 `ro_client` 現有的 `twro_text` 繁中表、`build/` 資料表與 `GAT` 地形 |

---

## 2. `設定.yaml`、覆寫順序與 `includes` 組合

玩家的設定和程式寫的紀錄全部在 ro-agent 這一個資料夾裡，路徑都用相對的，所以可以整個搬走或複製給別人。它只需要知道 `ro_client.exe` 在哪裡。配置寫在 `ro_agent/src/ro_agent/home.py`。

### 2.1 ro-agent 資料夾

```text
dist/ro-agent/                             # 放哪裡都可以，放在 ro_client.exe 旁邊就不用改設定
  開始.cmd                                 # 啟動選單，後面加方案名稱就直接開始
  設定.yaml                                # 全部的設定：遊戲、帳號、權限與花費、方案
  說明.txt
  範本/                                    # 可以貼進 plans 的內容：現成的方案，加上每種職業各一份完整的
  紀錄/                                    # 程式寫入，不必手動改
    instances/<視窗名稱>/                  # 這個視窗的偏好檔，和由 設定.yaml 產生的 client.policy.json
    runtime/instances/                     # 開著的遊戲視窗（266 §2.1）
    logs/
    畫面.json                              # Console 用深色還是淺色（F9）
    plugins/ro-agent/state/
      stats.sqlite3                        # 每趟練功統計
      replays/                             # 重播檔，加了 --record-live 才會寫
  program/
    ro-agent/                              # 程式本身，內容見下
    .previous/                             # 前一版，rollback 用
```

- **`紀錄/` 就是這次遊戲的設定根目錄。** ro-agent 開遊戲時，把 `RO_CLIENT_DATA_DIR` 設成這個資料夾，client 的偏好檔、視窗資訊檔、紀錄和外掛的 `state` 都寫在裡面。第一次開始時，從 client 平常的資料夾複製一次玩家的 `preferences.ini`（快捷鍵、音量等），只讀不改。
- **不寫到別的地方。** 連線權杖也放在 `紀錄/runtime/launch/`，用完就刪。
- **更新只換 `program/` 和 `範本/`。** `設定.yaml` 和紀錄不動。
- **以前的 `方案/` 和 `帳號/` 還能用。** 新安裝不會再建立這兩個資料夾，已經有的照樣讀。`設定.yaml` 有同名的方案時用 `設定.yaml` 的，載入時會提醒。
- **遊戲要從 ro-agent 開。** 直接點 `ro_client.exe` 開的遊戲用的是平常的設定資料夾，也不知道 ro-agent 在哪裡，所以 `/plugin` 不會列出它。

`program/ro-agent/` 是程式，更新時整個換掉：

```text
program/ro-agent/
  plugin.json                              # 供 ro_client 宿主讀取的外掛描述檔（262 §2）
  ro_agent(.exe)                           # 獨立 Agent 執行檔
  schemas/                                 # JSON Schema（讓 VS Code 自動補全與檢查 YAML）
    settings.schema.json                   # 設定.yaml
    plan.schema.json                       # 一個檔案的方案，範本用這個
    config.schema.json
    job.schema.json
    monsters.schema.json
    items.schema.json
    timeouts.schema.json
    encounter.schema.json
  presets/                                 # 唯讀預設值與範本（附完整繁體中文教學註解）
    control/
      config.yaml                          # 主設定預設值（預設 mode: observe）
      monsters.yaml                        # 怪物策略與優先順序（合併原 mon_control + priority）
      items.yaml                           # 撿物、隨身補給、存倉與賣店白名單（合併 pickup + items_control）
      timeouts.yaml                        # 動作節奏與卡點重試秒數（原 timeouts）
    jobs/                                  # 職業打法，一個流派一份，共 61 份（264 的 20 條成長路線再依流派分開）
      novice_basic.yaml                    # 初心者
      bow_ranged.yaml  bow_shower.yaml  hunter_trap.yaml  hunter_falcon.yaml  …
      party_tank.yaml  cardinal_party.yaml  song_support.yaml     # 組隊用
    encounters/                            # 17 隻 MVP 的首領戰規則
      baphomet.yaml  orc_hero.yaml  maya.yaml  …
    profiles/                              # 現成的方案，由啟動選單寫進 設定.yaml 的 plans 再改
      新手練功.yaml  遠程獵人.yaml  瞬移找怪.yaml
      坦克帶隊.yaml  組隊輸出.yaml  組隊補師.yaml  組隊補助.yaml
    careers/                               # 二十種四轉職業各一份腳本，每份三個方案和各流派的 styles（§5.36）
    options_before.json                    # 推出「新選項提示」以前就有的選項（§5.38）
      盧恩龍爵.yaml  帝國聖衛軍.yaml  …
    routes.json                            # 練功路線（§5.12）
    builds.json                            # 流派的配點（§5.11）
    towns.json                             # 各城的倉庫、商店和修裝 NPC（§4A 的 home）
    gear.json                              # 各職業在城裡買得到的裝備（§5.19）
    player.yaml                            # 設定.yaml 的方案共用的預設值（§4A）
```

### 2.2 `設定.yaml` 的內容

所有設定都在這一個檔案，分成幾章。讀取的程式是 `ro_agent/src/ro_agent/config/book.py`，Schema 是 `settings.schema.json`。

```yaml
start: 我的弓手                # 點兩下 開始.cmd 就直接開始的方案，空白就出現選單
client: ..\ro_client.exe
server: "127.0.0.1:6900"
game_args: []

account:                      # 登入的帳號（§5.6）
  user: ""
  password: ""
  pin: ""

ask_in_game: false
deny: [賣東西給 NPC]
spending:
  max_per_purchase: 0
  max_total: 0
  min_zeny_left: 0

plans:                        # 練功方案（§2.3）
  我的弓手:
    lock_map: { map: moc_fild01 }
```

| 欄位 | 內容 |
| --- | --- |
| `start` | 點兩下 `開始.cmd` 就直接開始的方案，結束後才出現選單。空白時先出現選單。只能寫在最上層 |
| `client` | `ro_client.exe` 的位置。相對路徑從 ro-agent 資料夾算起，預設 `..\ro_client.exe` |
| `server` | 要連的伺服器，寫成 `位址:連接埠`。空白時第一次開始會問 |
| `game_args` | 交給遊戲的其他參數，例如 `["--mute"]` |
| `account` | 登入的帳號、密碼和 PIN（§5.6） |
| `ask_in_game` | `true` 時，開始自動操作前先在遊戲裡問。預設 `false`，進地圖就開始 |
| `deny` | 不准 ro-agent 做的事，沒寫的都准。寫中文名稱或權限代號都可以，名稱在 `ro_agent/src/ro_agent/rules/permissions.py`，例如 `建立角色`、`向 NPC 買東西`、`從倉庫取出`、`精煉、插卡`、`分配素質點數`。寫了沒有的名稱會列出可用的。讀取狀態這類必要的權限不能關。擋了之後方案會怎樣看下面 |
| `spending` | 花費上限，買東西、修理、精煉、以物易物要付的 Zeny 和倉庫手續費都算。`max_per_purchase` 是一次最多花多少，`max_total` 是從開遊戲算起總共最多花多少，兩個寫 0 都是不限制；`min_zeny_left` 是身上至少留多少 |
| `plans` | 各個方案（§2.3） |

`client`、`server`、`game_args`、`account`、`ask_in_game`、`spending` 也能寫在某個方案裡，只改那個方案的值。`deny` 也能寫在方案裡，但是**兩份都算**：最外層或方案任何一份寫了不准，就是不准。這些值對整個方案有效，角色換到練功路線的下一段也一樣。

**`deny` 擋到方案會用的功能時**（`ro_agent/src/ro_agent/config/denied.py`），看是哪一項：

| `deny` 寫了 | 結果 |
| --- | --- |
| `賣東西給 NPC`、`修理裝備`、`撿物品`、`建立角色`、`分配素質點數`、`分配技能點數`、`指揮寵物、生命體、傭兵` | 那個功能關掉，其他照常。`--validate` 會提醒，例如「deny 有「賣東西給 NPC」，所以不賣東西」。擋了 `撿物品` 也不會照[裝備清單](#519-自動換裝和買裝)準備裝備，只為了清單才做的任務一起停掉；你自己用 `eden_quests` 開的任務照做 |
| `精煉、插卡` | 不精煉裝備，也不插卡片，其他照常。名稱裡有頓號，要整個寫在同一項：`deny: [精煉、插卡]` |
| `存入倉庫` | 整個不用倉庫，不存也不拿。`job_change` 會走到要空手或不能帶錢的任務時（轉生、遊俠、盧恩騎士），少了它做不完，所以方案不能開始 |
| `向 NPC 買東西` | 方案會回城買補給時不能開始。不回城買東西的方案只剩[裝備清單](#519-自動換裝和買裝)的兌換會用到，就改成不照清單準備裝備，並提醒 |
| 其他的，例如 `攻擊`、`從倉庫取出` | 方案用得到就不能開始。`--validate` 和開始前都會說是哪一項、第幾行，不會等到登入以後 |

只觀察時不檢查最後一種，因為本來就不會動手。

`spending` 由遊戲把關，管所有花費；方案的 `goal.max_zeny_spent` 和 `town_service.min_zeny_reserve` 由 ro-agent 自己遵守。兩邊都有寫時，先碰到的先擋下。

啟動選單輸入的伺服器、帳號、遊戲位置和新方案都寫進這個檔案，只改那幾行，註解會留著。

### 2.3 `plans`：一個方案一章

`plans` 底下的名稱就是方案名稱。裡面直接寫 `config.yaml` 的欄位，也可以寫 `jobs/*.yaml` 和 `encounters/*.yaml` 的欄位；其他檔案的內容放在同名的段落，再往右縮排。只寫要改的欄位就好。

每個方案都一樣的設定可以寫在 `plans` 外面，也就是檔案最上層，方案裡只寫不同的地方。整個檔案都沒有 `plans` 時，最上層的內容就是唯一的方案，名稱叫「預設」。

```yaml
# 設定.yaml 的後半段
sit_auto: { enabled: false }    # 寫在 plans 外面，每個方案都用

plans:
  我的弓手:
    mode: active
    includes: [jobs/bow_ranged.yaml]
    lock_map: { map: moc_fild01 }
    goal: { base_level: 40, then: 換地圖 }   # 練到 40 級後改用「換地圖」

    items:                      # 原本 items.yaml 的內容
      sell_whitelist: [樹根]
    monsters:                   # 原本 monsters.yaml 的內容
      ignore_remove: [紅草]
    timeouts:                   # 原本 timeouts.yaml 的內容
      pickup_giveup_sec: 2

  換地圖:
    mode: active
    includes: [jobs/bow_ranged.yaml]
    lock_map: { map: pay_fild08 }
```

本文其他地方寫「`items.yaml` 的某欄位」時，在方案裡就是 `items:` 底下的那一欄，`monsters.yaml`、`timeouts.yaml` 也一樣；寫「`config.yaml` 的某欄位」時，就是方案那一章的第一層。

### 2.4 開發用的設定資料夾

`--config-dir DIR` 指定一個設定資料夾，那一次只讀它，不讀 `設定.yaml`。權限和花費上限也照沒有 `--plugin-policy` 的方式，在遊戲的外掛視窗設定。從原始碼執行，或把 ro-agent 當成 `<client>/plugins` 裡的外掛時，沒有 §2.1 的資料夾，讀的是 client 告知的 `configDir`（[262 §2.2](262-client-plugin-platform.md)），格式相同：

```text
<DIR 或 configDir>/
  secrets.local.yaml                       # 帳號與密碼（§5.6）
  control/                                 # 所有方案共用的覆寫，例如 items.yaml
  jobs/、encounters/                       # 自己的打法檔
  profiles/
    我的弓手.yaml                          # 一個檔案的方案
    舊的方案/                              # 舊的寫法，一個方案一個資料夾，照樣能用
      config.yaml
      monsters.yaml
```

### 2.5 合併順序

本節為 263、264 與執行器共用的唯一規則，由低到高，**玩家自己寫的永遠高於所有隨附或引入的範本**：

1. 隨附 `presets/control/*.yaml` 基底。
2. `includes` 引入的 `jobs/*.yaml`（依清單先後次序，由通用職業到專用流派展開）。
3. `includes` 引入且符合目前地圖與目標的 `encounters/*.yaml` 情境範本（退出該王戰情境即移除並從基底重算）。之後依序是目前這一段的練功路線（§5.12）和 `home` 填的城鎮資料（§4A），兩者都不是檔案。
4. `設定.yaml` 最上層的方案設定，對所有方案有效。用設定資料夾時是它的 `control/*.yaml`（§2.4）。
5. 目前的方案：`設定.yaml` 的 `plans.<方案>`、舊的 `方案/<方案>.yaml`，或設定資料夾裡的 `profiles/<方案>.yaml`、`profiles/<方案>/*.yaml`（可直接覆寫前面 `jobs/` 或 `encounters/` 的任何欄位，不必複製整份範本）。
6. 本趟面板的暫時設定，停止後清除，不回寫 YAML。

**查找與套用分開。** 先只讀第 1、4、5 層的主設定決定最終 `includes` 清單（最後一份明列的 `includes` 整串取代較早清單，省略沿用，空陣列清空）。每個相對路徑依序查方案資料夾（舊寫法才有）、設定資料夾、`presetDir`，**取首個存在的同名檔案整份載入（不跨目錄隱式繼承內建同名檔）**；首個檔案有錯即拒絕換版。只想覆寫某王戰或職業的少數欄位時，可直接在方案裡覆寫，或另取檔名依序引入（如 `encounters/baphomet.yaml` 後接 `encounters/baphomet_local.yaml`）。只接受根目錄內 `jobs/` 與 `encounters/` 的 YAML，拒絕絕對路徑、越界連結、循環及重複引入。巢狀引入限同類別，先展開被引入檔（第 2、3 層）再依序套用玩家全域（第 4 層）與角色方案（第 5 層），因此內建 `presets/encounters/` 絕不會反過來蓋掉玩家寫在方案裡的值。

**合併語意。** 字典依鍵深合併，陣列整份替換，純量取最後明列值。拒絕重複鍵及未宣告的 null。每一欄保留來源與行號。宿主禁令、`deny`、玩家鎖定禁打／禁用集合取聯集，消耗上限取最小、最低保留取最大，情境不能擴大授權。取最小、最大只用在不同檔案之間；同樣寫在 `設定.yaml` 裡時，方案自己寫的數字直接蓋過最上層的（`deny` 不是數字，兩份都算）。只有禁打名單可以解除：在方案的 `monsters:` 用 `ignore_remove` 指名要移除的怪，寫了就算確認。例：流派、全域、角色依序設定回城門檻 65、60、58，無情境時結果為 58。

---

## 3. 可設定功能總覽表（12 大類完整清單）

下表完整列出玩家能透過 `.yaml` 檔案控制的所有功能、對應設定檔與頂層鍵名，以及實作階段（對照 [262 §7](262-client-plugin-platform.md) 的 `P4`～`P7`）。表裡的檔名是預設值的分法，寫進方案時照 §2.3 換成段落：

| # | 功能分類 | 所在檔案 → 頂層鍵 | 玩家可設定的具體項目 | 階段 |
| --- | --- | --- | --- | --- |
| **0** | **全自動開局與自動創角** | `config.yaml` → `character`<br/>`設定.yaml` 的 `account`（§5.6） | • 搭配 `ro-agent --launch` 自動拉起專屬 `ro_client`、自動登入／選服／輸入 PIN（憑證放 `設定.yaml` 的 `account` 或環境變數，不進策略 YAML）<br/>• 帳號內無目標角色時自動創角（`create_if_missing`）：指定角色名、重名備選清單（`fallback_names`）、種族（`human` 初心者／`doram` 喵族召喚師）、性別、髮型（人類 `1..23`、喵族 `1..6`）與髮色（`0..8`），創完直接進圖從 Lv.1 開練（宿主硬性封鎖刪角） | P4（單圖進場）<br/>P6（全自動創角） |
| **1** | **運作模式與停機目標** | `config.yaml` → `mode`、`goal`、`break_schedule` | • 只觀察預覽（`observe`）或正式操作（`active`）<br/>• 達成任一目標即安全收隊：目標 Base／Job 等級、指定怪物擊殺數（`kill_counts`）、指定道具蒐集數量（`collect_items`）、單趟最長分鐘數、單趟藥費支出上限（`max_zeny_spent`）、最大允許死亡次數<br/>• 定時休息排程（時段自動回城暫停） | P4 |
| **2** | **練功地圖、巡邏與自動換區** | `config.yaml` → `lock_map`、`teleport_search`、`fallback_areas` | • 主練功圖、中心座標與半徑、多邊形活動區（`polygon`）、順序巡邏路點（`waypoints`）、禁入危險區（`avoid_zones`）、撤退安全點（`retreat_point`）<br/>• 主動找怪／只反擊／純走路模式、射線檢查、要不要搶怪（最外層的 `kill_steal`）、最大追擊步數、連續 Miss 放棄門檻、最大可承受圍毆數<br/>• 瞬移找怪（`teleport_search`，見 §5.7）<br/>• 備用練功區（找怪超時自動換區，見 §5.7） | P4（單圖）<br/>P6（跨圖／換區） |
| **3** | **選怪策略與優先順序** | `monsters.yaml` → `priority_order`、`ignore_list`、`ignore_remove`、`rules` | • 攻擊優先序（先清高威脅／主動怪，最後打低威脅怪）<br/>• 批次禁打名單（草類、蟲蛹、生命體與傭兵 ID 區間）<br/>• 個別怪物規則：交戰態度（`ignore` 永不打／`retaliate` 只反擊／`attack` 主動打／`aggressive_first` 坐下也起身先清）、撞見或受擊立刻瞬移（MVP 防秒殺）、詠唱斷法標記、角色最低等級／HP／SP 接戰門檻、圍毆威脅權重（如波利 `0.5`、強怪 `2.0`）、優先打撿物怪（`attack_looters`） | P4 |
| **4** | **走位維距、普攻與彈藥** | `jobs/*.yaml` → `combat` | • 近戰貼身或遠程理想射擊距離（`preferred_distance`）、最大開火距離<br/>• 風箏退避距離（`kite_when_closer_than`：近戰怪貼近時先找有射線的安全退路）<br/>• 彈藥／飛鏢／苦無／砲彈優先順序（`auto_ammo`），裝上身上有的第一種，都用完才回補；`ammo_optional: true` 時沒有彈藥也照打，只有要彈藥的招放不出來<br/>• 技能皆不可用時是否退回普攻（`basic_attack_fallback`） | P4（普攻）<br/>P5（風箏／彈藥） |
| **5** | **自動技能、Buff、解狀態與連段** | `jobs/*.yaml` → `buffs`、`status_cure_skills`、`attack_skills`、`combo_skills` | • **常駐 Buff／姿態／蓄氣／召喚**（`buffs`：缺狀態、氣球不足或到期前自動補，支援安全時才放）<br/>• **技能解異常**（`status_cure_skills`：如痊癒術、解毒）<br/>• **範圍與單體攻擊技能**（`attack_skills`：由上往下依序匹配；可限最少安全命中數 `min_safe_hits`、目標屬性／種族／體型、保留 SP／AP 底線、最長允許讀條秒數、騎乘限制）<br/>• **連技串接**（`combo_skills`：如武道家／聖裁者／十字斬首者依前置技能成功證據接續下一招） | P5 |
| **6** | **自動換裝、坐騎與機甲管理** | `jobs/*.yaml` → `equip_rules`、`mount_and_mech` | • 依目標屬性／種族／指定技能切換武器、盾牌或飾品套裝（含武器損壞自動換備用武器）<br/>• 商城坐騎自動下騎戰鬥、遊俠騎狼／下狼策略<br/>• 魔導機甲燃料底線檢查、過熱暫停增熱招式、受傷自動用維修工具（`NC_REPAIR`） | P5～P6 |
| **7** | **喝水、坐下休息與瞬移逃生** | `config.yaml` → `recovery_items`、`sit_auto`、`teleport_auto` | • **分級喝水與解毒藥**（危急果實 → 白水 → 紅水 → 藍水 → 綠水，各自設 HP／SP／AP %、狀態條件、冷卻與身上最少保留應急瓶數）<br/>• **坐下回血回魔**（進入與起身 %；超過自然回復負重線時自動停坐）<br/>• **緊急瞬移／回城逃生**（低血量、圍毆權重超標、單擊重傷、致死預警、卡死被圍時，優先用瞬間移動或蒼蠅翅膀／蝴蝶翅膀） | P4 |
| **8** | **撿物、存倉、買藥、手推車、賣雜物與修裝** | `config.yaml` → `loot`、`town_service`<br/>`items.yaml` → `pickup`、`supplies`、`cart`、`sell_whitelist` | • **撿物過濾**：打完撿或順路撿、卡片與稀有物最優先搶撿（`priority`）、重物垃圾略過（`skip`）、背包最少保留空格<br/>• **回城門檻**：回城負重 %、離城負重 %、最少保留回程 Zeny<br/>• **自動補給與倉庫／手推車**：低於 `min` 回城從倉庫領或向指定商店 NPC 買滿到 `buy_to`；手推車定量補充與卸貨；未列白名單戰利品預設全存倉（`default_excess: store`）<br/>• **白名單賣店與自動修裝**：僅販售 `sell_whitelist` 普通雜物（宿主硬性保護穿戴／精煉／插卡裝絕不賣）；裝備損壞回城找修裝 NPC | P4（撿物）<br/>P6（回城後勤） |
| **9** | **生命體、傭兵與寵物協作** | `config.yaml` → `companions` | • **自動餵食**：寵物與生命體在指定飢餓度區間自動餵食（飼料用盡提醒或回城）<br/>• **戰鬥協調**：生命體／傭兵同步套用 `monsters.yaml` 禁打名單，撤退時強制停手跟隨；低血量治療或安息召回；傭兵到期／死亡處置 | P6 |
| **10** | **組隊跟隨與輔助支援** | `config.yaml` → `party_follow`<br/>`jobs/*.yaml` → `party_skills` | • 跟隨指定隊長、維持跟隨距離區間、隊長消失回集合點等待秒數<br/>• 集火隊長目標（`assist_leader`）、優先保護補師／指定隊友（`protect_members`）<br/>• **隊伍技能**（`party_skills`：依隊友血量團補／單補、安全時復活倒地隊友、補天賜／加速／聖母／霸邪、詩舞演奏與合奏） | P5（技能）<br/>P7（組隊協作） |
| **11** | **MVP 首領戰與重複委託任務** | `encounters/*.yaml`<br/>`config.yaml` → `quest_goals` | • MVP 允許地圖、集合檢查、看見王讀條或地面危險區自動走位閃避／開減傷技（`danger_casts`）、小怪威脅補師優先清（`summon_rules`）、倒坦撤退重整點<br/>• 任務進度追蹤，完成後可到指定 NPC 回報（`auto_turn_in`、`npc`、`options`，見 §5.7）；沒寫進 `options` 的選單一律暫停，交由玩家決定 | P7 |
| **12** | **成長配點、伺服器能力與安全接管** | `config.yaml` → `job_change`、`growth_plan`、`server_features`、`safety`<br/>`timeouts.yaml` | • **逐級配點計畫**（預設關閉；開啟時僅按玩家明列的等級→素質／技能表點擊，不會洗點）<br/>• **自動轉職**（預設不轉；只會轉成 `job_change` 寫的職業，見 §5.8）<br/>• **伺服器特性開關**（`auto_loot` 自動入包範圍、自研南門免費傳送師 `tw_warper`；王點雷達 `boss_radar` 還沒有作用）<br/>• **安全與人工接管**：死亡／未知對話／斷線／非預期被傳送時的停機策略、手動接管後等待玩家按繼續、動作節奏與卡點重試秒數 | P4～P7 |

---

## 4. 名稱三通解析與條件寫法

### 4.1 不用背數字 ID（`NameResolver`）

在 YAML 內任何填寫「怪物、物品、技能、狀態、地圖」的欄位，皆可直接寫下列三種格式之一，`ro-agent` 載入時透過宿主 IPC `query.resolve_name` 批次核對：

| 支援寫法 | 物品範例 | 怪物範例 | 技能範例 | 狀態範例 |
| --- | --- | --- | --- | --- |
| **繁體中文名**（推薦，最直覺） | `紅色藥水`、`棉襯衫 [1]` | `瘋兔`、`俄塞里斯` | `二連矢`、`箭雨風暴`、`毀滅風暴` | `心神凝聚`、`天使之賜福` |
| **Aegis 英文符號**（精確跨語系） | `Red_Potion`、`Cotton_Shirt_` | `PORING`、`BAPHOMET` | `AC_DOUBLE`、`RA_ARROWSTORM`、`WH_GALESTORM` | `EFST_CONCENTRATION`、`EFST_BLESSING` |
| **數字 ID**（消除同名歧義） | `501` 或 `"棉襯衫 #2302"` | `1002` | `46`、`2233` | `3`、`10` |

- **拼錯字即時提示建議**：若把 `箭雨風暴` 誤打成 `箭雨風爆`，載入直接拒絕並顯示 `設定.yaml 第 24 行：找不到技能「箭雨風爆」，你是不是指「箭雨風暴 (RA_ARROWSTORM, 2233)」？`，同時維持上一版有效設定不中斷。
- **同名歧義防呆**：若中文名稱對應多個不同 Item ID（例如未標洞數的同名裝備），出現在存倉、賣店或換裝清單時強制報錯並列出候選 `"名稱 [洞數]"` 或 `#ID`，絕不盲猜。
- **同名怪物**：只寫 `波利`，就包含所有叫波利的怪。只想指定其中一種時寫 `"波利 #1002"`，它沿用 `波利` 的規則，再套用自己寫的欄位。檔案之間仍以後面的為準：方案寫 `巴風特`，也會蓋過前面檔案的 `"巴風特 #1039"`。含 `#` 的名稱一定要加引號，否則 YAML 會把 `#` 後面當成註解。

### 4.2 常用條件欄位一覽（具名且有 Schema 自動補全）

技能、換裝與道具規則統一使用具名條件欄位（省略代表不限制；同一條規則內列出的條件必須**全部成立**才觸發）：

| 類別 | YAML 條件欄位 | 值範例與說明 |
| --- | --- | --- |
| **自身資源** | `hp_below`、`hp_above`、`sp_below`、`sp_above`、`min_sp_after`、`min_hp_after`、`min_ap_after`、`ap_above`、`spirits_at_least`、`spirits_below` | `55%`（百分比字串）或 `800`（固定數值）；未知上限時條件視為不成立 |
| **自身狀態與載具** | `when_status_active`、`when_status_missing`、`forbid_mount`、`require_mount`、`only_when_safe` | `[中毒, 沉默]`、`[心神凝聚]`、`[騎狼]`、`[魔導機甲]`、`true`（無貼身危險） |
| **目標與群怪** | `min_safe_hits`、`min_aggressives`、`monsters`、`not_monsters`、`target_elements`、`target_races`、`target_sizes`、`target_hp_above` | `min_safe_hits: 3`（至少命中 3 隻可打怪，且**波及 0 隻禁打怪**） |
| **隊友條件** | `target_hp_below`、`target_dead`、`target_status_missing`、`target_roles` | 供 `party_skills` 篩選需補血、復活或補 Buff 的隊員 |
| **距離與節奏** | `dist_range`、`cooldown_sec`、`max_cast_sec` | `[4, 9]`（距離 4～9 格）、`0.5`（最短重試秒數） |

**施放前與施放後分開。** above／below 是施放前嚴格大於／小於。min_*_after 使用「目前值 − 其他未決預留 − 本次實際成本 ≥ max(規則最低保留, 救援保留)」。百分比保留量向上取整。相同資源不重複扣，尚未確認的回復不列入。HP、SP、AP、彈藥、材料及 Zeny 各自核對，必要資料未知就不執行。例：210／1000 SP 施放耗 12，剩 198，不能滿足 20% 保留。

### 4.6 放不出來的技能會先跳過

不用設定。伺服器會拒絕的技能，ro-agent 先用技能資料對過一遍，缺東西就不送出，換下一招，理由寫在決策裡。

| 對什麼 | 例子 |
| --- | --- |
| 手上的武器種類 | 迴旋刀刃要拳刃，毀滅風暴要弓 |
| 盾牌、手推車、獵鷹、戰狼、龍、魔導機甲 | 沒有盾牌就不放自動防禦 |
| 彈藥種類和數量 | 投擲飛鏢要飛鏢，飛刀要苦無。身上有別種合用的，先換上再放 |
| 身上的狀態、氣球、靈魂 | 天晨一陽要先放天地一陽，第三擊要先有信仰之力 |
| 用掉的道具 | 石頭、符咒、特製合金陷阱、藍色魔力礦石 |

- 資料在 `ro_agent/src/ro_agent/rules/tables/needs.json`，由 `tools/datagen/build_agent_needs.py` 從 rAthena 的 `skill_db.yml` 產生。寫在程式碼裡、資料庫查不到的條件，手寫在 `rules/needs.py`。`needs_table.py` 裡的 `AT_ONCE` 列出放完馬上有傷害的範圍技，用來判斷有沒有打中。
- 裝備或狀態還不知道時照樣送出，由伺服器決定。
- 偷竊和偷錢（`behavior/steal.py`）：一隻怪只給一次，伺服器卻不會說這隻已經偷過，再偷只是白花 SP。所以得手後就不再偷同一隻；沒得手的最多試 3 次，換下一隻再試，不算技能被拒絕。流氓的強奪會在普攻時自己偷，偷到了也算。王不偷。想用就在 `attack_skills` 加一條 `skill: 偷竊`，盜賊系的內建方案已經有。
- 沒料到的拒絕：同一招連續三次因為同一個不會自己好的理由被拒絕，10 分鐘內不再試；伺服器沒說理由的，3 分鐘內不再試。換裝備或換地圖就重新算。決策裡會寫「連續 3 次被拒絕（理由），換裝備、換地圖或 10 分鐘後才會再試」。

**內建方案有測試看著。** `ro_agent/tests/unit/config/test_fights.py` 逐一檢查每個職業、每個流派和它的路線：

- 流派的主力技能都有用到，學了的攻擊技能至少有一個方案用到。故意不用的列在 `LEFT_OUT_FOR`，後面寫原因。
- 方案沒有用到永遠放不出來的技能，例如要先記下地圖的太陽溫暖、只能在對戰地圖用的技能。
- 用掉的道具，路線經過的城有賣。
- 流派拿的武器放得出主力技能，路線帶的彈藥合用。
- 四轉滿級時 ro-agent 想拿的武器，就是流派那一種。

改 `builds/`、`routes/` 或 `presets/jobs/` 以後都要跑這一份。

---

## 4A. `設定.yaml` 的簡寫

這些寫法在讀檔時換成下面各節的欄位，原本的欄位照樣能用。每個選項的說明和預設值在程式產生的 `範本/全部選項.yaml`。

| 寫法 | 作用 |
| --- | --- |
| `auto_reload: true` | `設定.yaml` 存檔後一兩秒自動生效，等同按「重載設定」。寫錯時沿用舊設定繼續練功，說出檔案、行號和原因，同一次修改只說一次。錯在路線的某一段也一樣 |
| `home: 斐揚` | 填好存檔點，以及倉庫、商店、裝備商店（`gear_shops`）和修裝 NPC 的位置，並開啟回城、存倉和賣東西。玩家自己寫的欄位優先。存檔點其實在別的城時，第一次開倉庫前會先在這裡存檔。各城資料在 `presets/towns.json`，由 `tools/datagen/build_agent_towns.py` 產生 |
| `items.each` | 一樣東西一行，例如 `箭矢: { min: 150, buy_to: 1500 }`、`熊掌: sell`。`"@食物"`、`"@精煉材料"` 這種是一整類（[§5.23](#523-itemseach-的分類哪些存哪些賣)）。`"@equipment"` 是沒穿的裝備，`"@others"` 是其他所有的東西，這兩個只能寫 `sell`、`store` 或 `keep`。沒寫 `keep` 就和 `buy_to` 一樣；沒寫 `max_price` 就用城裡賣價的 1.2 倍，倍數可以用 `items.max_price_pct` 改 |
| `"@equipment": sell` | 沒穿的一般裝備賣掉。`設定.yaml` 的方案預設就是這樣，而且會先鑑定（[§5.14](#514-鑑定裝備)）；買不到放大鏡時，沒鑑定的照樣賣，價錢一樣，要存倉就改成 `store`。有精煉、評級、插卡、附加能力、綁定、租用、鎖定，或 `equip_rules` 用到的不賣，會存倉。想留某一件，就給它自己一行，例如 `短弓: store`。倉庫裡已經有的不會拿出來賣 |
| `auto_use` | 什麼時候用什麼：HP、SP 低於多少喝什麼，缺了什麼狀態就補，中了什麼狀態就解。一行一條，見 [§5.26](#526-auto_use什麼時候用什麼) |
| `build: 自動` | 照目前職業的流派自動點素質和技能，轉職後自動換成新職業的。也可以寫流派的名字，見 [§5.11](#511-build職業流派) |
| `route: 自動` | 照職業、流派和等級自己選練功地圖，升級後自己換。也可以寫路線或王的名字，見 [§5.12](#512-route練功路線) |
| `route: pay_fild02`、`route: [pay_fild02, mjolnir_08]` | 一直待在一張地圖，或由低到高換幾張，見 [§5.18](#518-route-寫地圖單張地圖練功和打寶) |
| `route: 單地圖練功`、`route: 單地圖打寶`、`route: { map: pay_dun00, aim: 打寶 }` | 只待在一張地圖，練等或賺錢；自己挑或由你指定，見 [§5.18](#518-route-寫地圖單張地圖練功和打寶) |
| `kill_steal: true` | 搶怪。換成 `lock_map.respect_other_parties: false`，在每個檔案裡各自換好再疊，所以方案裡寫的贏過最外層的，不管用的是新寫法還是舊寫法。同一個檔案兩種都寫時，以 `kill_steal` 為準。`false`（預設）時，`engagedByOthers` 是 `true` 或未知的怪都不打：受了傷又沒看到是誰打的就是未知，而且不會過期，直到牠先攻擊我們 |
| `off: true` | 清單裡的這一條暫時不用 |
| `spending` | 花錢的上限只寫這裡。舊的 `goal.max_zeny_spent` 和 `town_service.min_zeny_reserve` 仍然有效，兩邊都有寫時以較嚴的為準 |

`設定.yaml` 裡的方案沒寫時，用 `presets/player.yaml` 的值：

- `mode: active`，不限時間，倒下幾次都繼續。負重 69% 回城，補貨最多補到 60%。
- 普隆德拉南門有免費傳送師（`server_features.tw_warper`）。沒有的伺服器改成 `false`。
- 初學者先到依斯魯得的克里圖拉學院註冊，領 300 瓶藥水和一套裝備（`server_features.novice_academy`）。沒有學院的伺服器改成 `false`。
- 補血藥水自動選（[§5.13](#513-補血藥水自動選哪種買幾瓶)）。會買的七種，隨附的 `recovery_items` 都會喝；自己寫 `recovery_items` 時，沒列進去的藥水就不買。
- 沒穿的一般裝備先鑑定再賣掉。
- 金屬、鈣礦石、神秘箱子、枯樹枝、天地樹這類東西最先撿，存倉不賣。

`lock_map` 寫了地圖時，再加上那張地圖的資料（[§5.18](#518-route-寫地圖單張地圖練功和打寶)）：會賣的掉落物、巡邏路點、看到就要瞬移離開的王。所以方案只寫 `lock_map: { map: mjolnir_04 }`、`home: aldebaran` 和職業打法就能一直跑。

職業打法不能省。`lock_map` 不會照職業挑，沒寫 `includes` 就用隨附設定的弓箭手打法（`jobs/bow_ranged.yaml`），別的職業會因為沒有箭停在原地。這時載入會警告。懶得查打法檔的名字，改用 `route: 地圖代號`。

沒有巡邏路點資料的地圖，會自己往沒看過的地方走，附近都看過了就沿原路退回去找別的岔路，整張看完再從頭開始。

## 5. 各 YAML 設定檔完整範本（可直接看懂與修改）

以下是隨附的 `presets/control`、`jobs` 和 `encounters`，第一行的 Schema 路徑也從那裡算起。寫進 `設定.yaml` 的方案時，§5.1、§5.2 的欄位直接放在 `plans.<方案>` 底下，§5.3～§5.5 的內容放進同名段落（§2.3）。`設定.yaml` 第一行的 Schema 路徑是 `program/ro-agent/schemas/settings.schema.json`，建立時已經寫好。執行器依檔案種類選取隨附 Schema，不從註解下載。

### 5.1 `control/config.yaml` — 主設定檔範本

```yaml
# yaml-language-server: $schema=../../schemas/config.schema.json
# ============================================================================
# ro-agent 主設定檔 (config.yaml)
# 修改後存檔，在遊戲內點「重載設定」或輸入 /agent reload 驗證通過後即生效
# ============================================================================

# observe = 只在遊戲面板預覽下一步會命中哪一行規則，絕不送出任何封包（新設定建議先開）
# active  = 正式自動操作（玩家一按實體鍵盤或滑鼠走路／放招，當幀立即暫停交回控制權）
mode: observe

# 引入職業專屬打法檔（換職業或流派只需改這一行！）
# 剛創角的 Lv.1 初學者未學高階招會自動略過退回普攻，轉職後同一份檔案自動解鎖技能
includes:
  - jobs/bow_ranged.yaml

# 角色選取與首次自動創角（搭配 ro-agent --launch 全自動開局；帳密與 PIN 寫在 設定.yaml 的 account 或環境變數）
character:
  name: 風鷹艾迪
  fallback_names: [風鷹艾迪01, 風鷹艾迪02] # 創角遇重名時依序嘗試；全重名或無空位則暫停通知
  create_if_missing: false    # 設為 true 且授予 act.char.create 時，找不到角色會自動建立（宿主硬性禁止刪角）
  preferred_slot: 0           # 優先使用的角色格，已佔用則自動找第一個空位
  race: human                 # human（初學者 0）| doram（喵族召喚師 4218，對齊 char_manage_ui.hpp）
  sex: auto                   # auto（看要轉的職業，例如舞孃就建女角色；沒有限制是男）| male | female
  hair_style: 4               # human: 1..23, doram: 1..6
  hair_color: 2               # 0..8

# 停機目標（任一項達成即安全收隊或回城；填 0 或空集合代表不限制）
goal:
  base_level: 0               # 練到指定 Base 等級停止，例：99
  job_level: 0                # 練到指定 Job 等級停止，例：50。有寫 job_change 時，算的是最後一個職業的等級
  max_minutes: 60             # 單趟最多練幾分鐘
  max_zeny_spent: 50000       # 單趟買藥／傳送最多花多少 Zeny。用完就不再買，繼續練功（retry_times 為 0 時停止）
  max_deaths: 1               # 死亡達幾次就停止，keep_going 開著也不會再自己開始；1 表示第一次死亡就停，on_death: respawn 不會執行
  kill_counts: {}             # 指定擊殺目標，例：{ 波利: 100, 瘋兔: 50 }
  collect_items: {}           # 指定蒐集目標，例：{ 三葉幸運草: 30 }。只算這一趟撿到的
  zeny: 0                     # 擁有這麼多 Zeny 就停，例：1000000
  stock: {}                   # 背包、手推車和倉庫總共有幾個就停，例：{ "燃燒的心臟 #7097": 100 }
  then: ""                    # 達到等級、時間、擊殺、蒐集或存錢的目標後，接著用哪個方案。空白＝停。沒寫目標就不會換

# true=搶怪：別人正在打的、已經受傷的怪都打；false=不搶
kill_steal: false

# 練功地圖與巡邏路線（對照 OpenKore lockMap / route）
lock_map:
  map: prt_fild08             # 主要練功地圖（普隆德拉南門外）
  center: [160, 185]          # 活動中心座標 [X, Y]（選填；亦可用 polygon 畫多邊形）
  radius: [35, 35]            # 允許偏離中心的半徑 [randX, randY]
  waypoints:                  # 巡邏路點（有填時依序巡邏，比純隨機走路更穩定）
    - [155, 190]
    - [175, 180]
    - [165, 155]
    - [140, 170]
  avoid_zones: []             # 禁入區：離中心 radius 格以內（方形），例：[{ center: [120, 90], radius: 8 }]
  retreat_point: [170, 350]   # 本圖安全撤退座標（靠近回城傳點外側）
  attack_mode: active         # none=不打怪, retaliate=只反擊, active=主動找怪打
  check_line_of_sight: true   # 遠攻／施法前先檢查地形射線
  allow_target_switch: true   # 自己或補師被高威脅怪貼身時允許轉火
  max_chase_cells: 14         # 追擊單隻怪最多走幾格（直線距離；要繞路時最多走兩倍，再遠就先放棄 30 秒）
  give_up_after_misses: 8     # 連續無命中幾次即放棄該目標並檢查武器／箭矢；範圍技也算
  max_hostiles: 3             # 同時超過幾隻怪圍毆就改走保命／撤退

# 備用練功區（選填：主圖超過 search_timeout_sec 找不到怪時自動換區）
fallback_areas: []            # 例：[{ map: pay_fild01, search_timeout_sec: 90, waypoints: [[180, 200]] }]

# 喝水與解異常（由上往下依序檢查，危急保命排最上面）
recovery_items:
  - item: 天地樹果實
    hp_below: 20%
    cooldown_sec: 0.5

  - item: 白色藥水
    hp_below: 45%
    cooldown_sec: 0.5

  - item: 紅色藥水
    hp_below: 65%
    cooldown_sec: 0.5

  - item: 藍色藥水
    sp_below: 20%
    cooldown_sec: 1.0

  - item: 綠色藥水
    when_status_active: [中毒, 沉默, 黑暗]
    cooldown_sec: 1.0

# 坐下休息（負重達自然回復上限如 70% 時，Agent 會自動禁止傻坐改走回城）
sit_auto:
  enabled: true
  hp_enter: 45%               # 周圍安全且 HP < 45% 時坐下
  hp_exit: 85%                # 坐到 HP >= 85% 起身
  sp_enter: 20%               # 周圍安全且 SP < 20% 時坐下
  sp_exit: 60%                # 坐到 SP >= 60% 起身
  only_when_needed: true      # HP 低就喝水，沒水就回城買，買不起才坐下（§5.13）
  instead_of_items: false     # true＝補血道具用完也繼續打，靠坐下回血

# 緊急瞬移逃生（對照 OpenKore teleportAuto）
teleport_auto:
  enabled: true
  prefer_skill: true          # true=優先用瞬間移動 Lv1，沒學或 SP 不足才用蒼蠅翅膀
  hp_below: 20%               # HP < 20% 而且正被攻擊就瞬移，還有藥水也一樣
  min_threat_weight: 4.0      # 圍毆怪物的威脅權重總和 >= 4.0 時瞬移（權重見 monsters.yaml）
  single_hit_damage: 30%      # 單下受傷超過最大 HP 的 30% 時瞬移，也可以寫固定的數字，例如 1500。初學者身上還有補品時不照這一條
  on_deadly_blow: true        # 預估下一擊可能致死時立即瞬移

# 瞬移找怪：附近沒有可打的怪就飛到別處（細節見 §5.7）
# 開啟後整張地圖都是練功範圍，不看 lock_map 的 center、radius 與 polygon；禁入區照樣有效
teleport_search:
  enabled: false
  after_sec: 3                # 幾秒沒有可打的怪就飛，落地後重新計時
  keep_sp: 20%                # SP 低於這個值就不用技能找怪
  use_wings: false            # true＝不能用技能時改用蒼蠅翅膀，會花錢
  free_wings: false           # true＝use_wings 是 false 時，仍用新手課送的，不花錢
  keep_wings: 10              # 蒼蠅翅膀至少留幾個逃命用

# 撿物與回城整補（細項清單見 items.yaml）
loot:
  mode: after_kill_or_safe    # none=不撿, after_kill=打完才撿, after_kill_or_safe=安全時順路撿
  max_distance: 12            # 離角色幾格內的東西才撿
  min_free_slots: 3

town_service:
  enabled: false              # 需另授導航、對話與對應交易權限
  save_map: prontera
  return_weight_pct: 65       # 負重達 65% 回城（早於 70% 失去自然回復）
  resume_weight_pct: 55       # 整補後負重低於 55% 且補給齊全才出城
  min_zeny_reserve: 5000      # 身上至少保留 5000 Zeny 回程費，買藥不花超過此底線
  max_fare: 2000              # 一趟最多付多少給城裡的卡普拉傳送。至少少走 2 張地圖才付。出門時最多花掉可用的一半，回家或沒有免費的路時可以全花；0＝只走免費的路
  storage_npc: "prontera 151 29"
  shop_npc: "prt_in 126 76"
  more_shops: []              # shop_npc 沒賣的再去這幾家買。要先選選單的後面加第幾項：prt_in 162 135 1。寫 home 時自動填
  repair_npc: "prt_in 63 54"  # 裝備損壞時自動前往修裝的鐵匠 NPC（選填）
  auto_storage: false
  auto_sell_whitelist: false  # 需授予 act.shop.sell（買藥與修裝分屬 act.shop.buy / repair），仍受宿主硬性貴重品禁賣保護
  auto_repair: false

# 生命體、傭兵與寵物協作（沒帶夥伴時自動略過）
companions:
  pet:
    auto_feed: true
    feed_hunger_below: 25     # 親密／飢餓度低於門檻自動餵食，沒飼料時提醒
  homunculus:
    auto_feed: true
    feed_hunger_below: 18
    sync_ignore_monsters: true # 同步套用 monsters.yaml 禁打名單，撤退時停手
    rest_hp_below: null       # 不開：生命體 HP 要在 80% 以上才放得出安息，寫 20% 永遠不會成功
  mercenary:
    sync_ignore_monsters: true

# 組隊跟隨與協作
party_follow:
  enabled: false
  leader_name: ""
  distance_range: [3, 6]
  lost_leader_wait_sec: 15    # 看不到隊長時先等幾秒，再不見就暫停；隊長回來會自動繼續
  assist_leader: true         # 集火攻擊隊長正在交戰的目標
  protect_members: []         # 優先解救被怪貼身的隊友角色名（如補師）
  boss_cells: 6               # 〔微調〕自己不打的王要離幾格以上。0＝不特別離遠

# 自動組隊：自己組好隊、集合、一起練功（§5.17）。寫了它就不要再開 party_follow
# party: { name: 小隊, leader: 劍客, members: [小法, 小弓, 小服, 小商, 小賊] }

# 自動轉職（預設不轉；只會轉成這裡寫的職業，轉了不能復原，細節見 §5.8）
job_change: []                # 例：盧恩龍爵（從初學者一路轉到四轉），或 [{ to: 劍士, then: 劍士練功 }]

# 順路接每天能重做的討伐任務，多拿經驗（§5.21）
exp_quests: true

# 自己上伊甸園的課、領不用錢的裝備，划算的看板也接（§5.22，預設關閉）
eden_quests: true

# 自己做各章的劇情任務，打開後面的地圖和每日任務（§5.35，預設關閉）
story_quests: { chapters: [EP14.3 夢羅克] }

# 自動配點計畫（預設關閉；開啟時只按明列順序點擊，不會洗點）
growth_plan:
  enabled: false
  stat_targets: []            # 例：[{ stat: dex, until: 60 }, { stat: agi, until: 60 }]
  skill_targets: []           # 例：[{ skill: 鶚梟之眼, level: 10 }, { skill: 蒼鷹之眼, level: 10 }]

# 伺服器特性與安全接管處置
server_features:
  auto_loot: unknown          # unknown | off | full（確認伺服器開滿 @autoloot 才略過地面撿物）
  tw_warper: false            # true＝普隆德拉南門有免費傳送師。人在普隆德拉、依斯魯得或南門外時，去練功地圖、回城和轉職都會坐
  novice_academy: false       # true＝初學者先到依斯魯得的克里圖拉學院（iz_ac01 100,39）註冊，領藥水和裝備，只去一次

safety:
  keep_going: true            # 遇到狀況都自己接著做；false 就先暫停等你處理（263 §16.1）
  retry_times: 20             # 只在 keep_going 關著時有用：走不動、NPC 不理人、補給買不齊時，自動再試幾次才暫停。0＝一遇到就暫停
  resume_after_sec: 30        # keep_going 開著時，你碰過鍵盤或滑鼠後，幾秒沒再動就自動繼續（5 到 3600）
  login_again: true           # 斷線、伺服器重開或遊戲當掉後自己重新登入，連不上就越等越久，最久 5 分鐘一次（263 §16.1）
  on_death: pause             # pause=死亡立即暫停；respawn=回存點，先回血、整備再出發；wait=等隊友復活（後兩種的 goal.max_deaths 都要大於 1，或填 0）
```

---

### 5.2 `jobs/bow_ranged.yaml` — 職業打法範本（一轉弓手到四轉風鷹一檔通用）

對應 [264](264-agent-job-profiles.md) 的成長路線。**還沒學到的高階技能會自動略過**，因此從一轉弓箭手升到四轉風鷹狩獵者都能直接用同一份檔案；想停用哪一招，在前面加 `#` 或刪掉該段即可。

```yaml
# yaml-language-server: $schema=../../schemas/job.schema.json
# ============================================================================
# 弓手系遠程風箏流（弓箭手 → 獵人／神射手 → 遊俠 → 風鷹狩獵者）
# ============================================================================

combat:
  preferred_distance: 6         # 理想保持 6 格射擊距離
  max_distance: 9               # 最大開火距離（仍受武器與技能實際射程限制）
  kite_when_closer_than: 3      # 近戰怪貼近到 3 格內時，先退開找有射線的安全格再射
  auto_ammo:                    # 裝上背包裡有的第一種，所以最想用的寫最前面；全空則回城補給
    - 銀箭矢
    - 火箭矢
    - 鐵箭矢
    - 箭矢
  basic_attack_fallback: true   # 所有技能都因 SP 不足或冷卻未觸發時，退回普射

# 常駐自身狀態（缺狀態且條件符合時自動補放）
buffs:
  - skill: 心神凝聚
    use_learned_max: true       # 自動使用目前角色已學到的最高等級
    sp_above: 25%
    when_status_missing: [心神凝聚]

  - skill: 狙殺瞄準
    use_learned_max: true
    sp_above: 30%
    when_status_missing: [狙殺瞄準]
    only_when_safe: true

  - skill: 菁英狙擊             # 三轉 RA_UNLIMIT，攻擊變高、防禦變很低；未三轉時自動略過
    use_learned_max: true
    sp_above: 30%
    hp_above: 70%
    only_when_safe: true
    when_status_missing: [菁英狙擊]

# 攻擊技能清單（順序即優先級！由上往下挑第一招已學會且條件成立的施放）
attack_skills:
  # 1. 四轉清群首選
  - skill: 毀滅風暴             # 亦可寫 Aegis 符號 WH_GALESTORM
    use_learned_max: true
    sp_above: 25%
    min_safe_hits: 3            # 至少命中 3 隻可打怪，且範圍內 0 隻禁打怪

  # 2. 三轉清群主力（未學四轉技時自動落到這招）
  - skill: 箭雨風暴             # RA_ARROWSTORM
    use_learned_max: true
    sp_above: 25%
    min_safe_hits: 3
    forbid_mount: [騎狼]        # 騎狼且伺服器未開放狼上放箭雨風暴時自動略過

  # 3. 一二轉清小群怪
  - skill: 箭雨                 # AC_SHOWER
    use_learned_max: true
    sp_above: 30%
    min_safe_hits: 3

  # 4. 進階二轉單體／直線高傷（周圍安全才讀條）
  - skill: 銳利射擊
    use_learned_max: true
    sp_above: 30%
    only_when_safe: true

  # 5. 一轉起單體主力（保留 20% SP 給瞬移保命與心神凝聚）
  - skill: 二連矢
    use_learned_max: true
    sp_above: 20%
    min_sp_after: 20%

# 選配：自動換裝與坐騎／機甲規則（不需要時留空或省略）
equip_rules:
  - name: 武器損壞換備弓
    when_weapon_broken: true
    right_hand: "十字弓 #1711"  # 同名的有好幾把，用編號指定

mount_and_mech:
  dismount_cash_halter_in_combat: true # 商城坐騎阻擋攻擊時，允許自動下騎再接戰
  warg_policy: keep                    # keep=維持目前狀態 | dismount_for_bow_skills=為放禁狼招自動下狼
```

`equip_rules` 還可以寫 `left_hand`（左手，例如盾牌）和 `for_skills`（放這幾招之前才換上），例如 `{ for_skills: [盾擊], left_hand: 圓盾 }`。魔導機甲的 `mount_and_mech.min_fuel` 是燃料少於幾個就不放要燃料的招式，0 是不檢查。

**其他代表職系的 YAML 寫法對照（隨附於 `presets/jobs/*.yaml`）**：
- **法系剋屬（`jobs/arch_mage.yaml`）**：在 `attack_skills` 寫 `- skill: 火箭術` 搭配 `target_elements: [地, 不死]`、`- skill: 冰箭術` 搭配 `target_elements: [火]`，清群放 `碧血隕石`／`暴風雪`。
- **主教組隊支援（`jobs/cardinal_party.yaml`）**：使用 `party_skills` 區塊並排在輸出之前：
  ```yaml
  party_skills:
    - skill: 復活術
      target_dead: true
      only_when_safe: true
    - skill: 治癒術
      use_learned_max: true
      target_hp_below: 65%
      sp_above: 15%
    - skill: 天使之賜福
      use_learned_max: true
      target_status_missing: [天使之賜福]
      sp_above: 30%
  ```
- **武道家／聖裁者連段（`jobs/inquisitor_combo.yaml`）**：使用 `combo_skills` 串接前置技能窗口：
  ```yaml
  combo_skills:
    - skill: 連環全身掌
      after_skill: 六合拳
      use_learned_max: true
      sp_above: 15%
    - skill: 猛龍誇強
      after_skill: 連環全身掌
      use_learned_max: true
      spirits_at_least: 1
  ```
- **等級有特別意思的三招**：等級代表屬性或星星，不是越高越強。寫 `use_learned_max: true` 就由程式選，寫 `level` 就固定用那一級。

  | 技能 | 程式怎麼選 | 程式碼 |
  | --- | --- | --- |
  | 溫暖的風 | 選剋目標屬性的那一級，傷害多兩成以上才換 | `behavior/mild_wind.py` |
  | 太陽和月亮和星星的憎惡 | 小型、中型（HP 6,000 以上）、大型（HP 20,000 以上）各挑一種，挑在這張圖花掉最多攻擊的怪 | `behavior/hatred.py` |
  | 太陽和月亮和星星的紀錄 | 換到別的練功地圖、該恨的怪不一樣了，就放 2 級清掉重選，最快 10 分鐘一次 | `behavior/hatred.py` |

---

### 5.3 `control/monsters.yaml` — 怪物策略與優先順序（取代 `mon_control`＋`priority`）

不必再數 9 個數字欄位，每個屬性都有清楚的名稱：

```yaml
# yaml-language-server: $schema=../../schemas/monsters.schema.json
# ============================================================================
# 怪物交戰策略與優先順序 (monsters.yaml)
# policy 可選值：
#   ignore           = 永遠不打（就算被打也只逃跑不反擊，適合 MVP、生命體、植物）
#   retaliate        = 不主動開怪，被牠攻擊才自衛反擊，開打後會打完
#   attack           = 正常主動攻擊（未列出的怪物預設值）
#   aggressive_first = 高積極優先清（坐下休息時看到也會立刻站起來先清掉）
# teleport 可選值：
#   none | on_sight（畫面上看到立刻瞬移飛走）| on_hit（被摸到立刻瞬移）
# ============================================================================

default_policy: attack
default_threat_weight: 1.0

# 攻擊優先順序（越上面越先打；"@others" 代表其餘未列出的怪，放在 @others 下面代表最後才打）
priority_order:
  - 蜂兵
  - 羅達蛙
  - "@others"
  - 瘋兔
  - 波利                      # 只寫名稱，就包含所有同名的怪

# 批次不打清單（草類、蟲卵、生命體與傭兵 ID 範圍）
ignore_list:
  - 蟲蛹
  - 盜蟲卵
  - 紅草
  - 黃草
  - 綠草
  - 光芒草
  - "6001..6046"              # 生命體與傭兵 ID 區間，永遠不誤打

# 從前面檔案的禁打名單移除，例如方案想打紅草時寫 [紅草]
ignore_remove: []

# 個別怪物細部規則（只寫需要調整的欄位即可！）
rules:
  波利:
    policy: attack
    threat_weight: 0.5        # 威脅極低，2 隻波利才算 1.0 圍毆權重

  瘋兔:
    policy: attack
    threat_weight: 0.5

  蜂兵:
    policy: aggressive_first
    min_base_level: 8         # 角色 BaseLv >= 8 且 HP >= 80 才主動招惹
    min_hp: 80
    min_sp: 20%               # 角色 SP 有這麼多才主動打
    interrupt_cast: true      # 牠詠唱時優先打斷
    threat_weight: 1.5

  # MVP 與危險首領：一般練功看到直接飛走；要打王時在王戰 profile 覆寫為 policy: attack
  巴風特:   { policy: ignore, teleport: on_sight }
  俄塞里斯: { policy: ignore, teleport: on_sight }
  黃金蟲:   { policy: ignore, teleport: on_sight }
  皮里恩:   { policy: ignore, teleport: on_sight }
  天使波利: { policy: ignore, teleport: on_sight }
  惡魔波利: { policy: ignore, teleport: on_sight }
  幽靈波利: { policy: ignore, teleport: on_sight }
  # 其他會在一般地圖和迷宮出現的 MVP 也各有一行，這裡省略
```

**要藥草時才打草。** 草一下只扣 1 HP，藍草要打 10 下、白草 7 下，所以隨附的設定把紅草、黃草、綠草和光芒草放在禁打名單。`goal.stock` 寫了藥草而且還不夠時，會掉那種藥草的草照樣打，而且排在別的怪前面：

- 哪種草掉什麼，查 `rules/tables/plant.json`（`tools/datagen/build_agent_plants.py` 從 `mob_db.yml` 產生）。藍色藥草是藍草和光芒草，白色藥草是白草，香菇和礦石也在表裡。
- 夠了就不再打那一種。`default_policy: retaliate` 的方案也會打，隨附的禁打名單擋不住。
- 你自己寫的優先：在方案的 `ignore_list` 或 `rules` 寫了某種草不打，就不打。

隨附的「採藥草」方案就是這樣用的，見 [§5.18](#518-route-寫地圖單張地圖練功和打寶) 最後面。

---

### 5.4 `control/items.yaml` — 撿物、補給、存倉與賣店白名單（取代 `pickupitems`＋`items_control`）

將「隨身保留與自動買藥」「預設全存倉」「明確允許賣店的雜物白名單」徹底分區，結構上杜絕誤賣寶物：

```yaml
# yaml-language-server: $schema=../../schemas/items.schema.json
# ============================================================================
# 撿物、隨身補給、自動存倉與白名單賣店 (items.yaml)
#
# 雙重防誤賣鐵律（ro_client 宿主與 ro-agent 同時把關，改 YAML 也無法繞過）：
#   1. 已穿戴中、已精煉 (+1 以上)、已插卡、含隨機附魔詞條、綁定或鎖定的物品，永遠拒賣！
#   2. default_excess 預設為 store：沒列在 sell_whitelist 的戰利品一律只存倉、絕不賣店！
# ============================================================================

# 撿物規則：normal（正常撿）| priority（卡片與寶物最優先搶撿）| skip（不撿省負重）
pickup:
  default: normal
  priority_categories:
    - card                    # 所有卡片類一律最優先撿
  priority_items:
    - 鋁
    - 神之金屬
  skip_items: []              # 例：[石頭, 棉襯衫]

# 未特別指定的戰利品回城處置：store（存進卡普拉倉庫）| keep（留身上）
default_excess: store

# 回城時身上的 Zeny 少於這個數，那一趟就把沒列出的普通材料也賣掉，不存倉。0 代表不這樣做
# 卡片、礦石、精煉用的金屬照樣存倉。寶石在這個數大於 0，或正在存轉職費用時，跟普通材料一起賣；自己寫了 "@寶石": store 就不賣
sell_others_below_zeny: 0

# 隨身消耗品與彈藥：
#   keep    = 每次離城目標帶滿幾個（多撿到的依 excess 存倉）
#   min     = 身上低於幾個時觸發回城補給
#   buy_to  = 倉庫不夠領時，去商店自動買補到幾個（省略或 0 代表只從倉庫領、不花錢買）
#   max_price = 一個最多出多少 Zeny，商店賣得比這貴就不買（省略或 0 代表不限制）
supplies:
  紅色藥水: { min: 15,  keep: 120,  buy_to: 120,  max_price: 0, excess: store }
  白色藥水: { min: 0,   keep: 50,   buy_to: 0,    excess: store }
  藍色藥水: { min: 0,   keep: 30,   buy_to: 0,    excess: store }
  綠色藥水: { min: 0,   keep: 10,   buy_to: 10,   excess: store }
  "蒼蠅翅膀 #601": { min: 0,   keep: 50,   buy_to: 50,   excess: store }
  "蝴蝶翅膀 #602": { min: 0,   keep: 5,    buy_to: 5,    excess: store }
  箭矢:     { min: 200, keep: 1500, buy_to: 1500, excess: store }
  銀箭矢:   { min: 0,   keep: 1500, buy_to: 0,    excess: store }
  空瓶:     { min: 0,   keep: 10,   buy_to: 0,    excess: store } # 留 10 個，多餘存倉不賣

# 手推車調度（商人系有推車時生效：身上少於 min 自動從手推車拉，超重戰利品先塞手推車）
cart:
  enabled: false
  refill_to_bag:
    白色藥水: { bag_min: 15, bag_keep: 50 }
  put_loot_when_bag_weight_above: 48

# 明確允許賣店換 Zeny 的普通雜物白名單（只有寫在這裡的普通物品才會被賣給 NPC）
sell_whitelist:
  - 傑勒比結晶
  - 毛
  - 三葉幸運草
  - 樹根
  - 昆蟲外殼
```

---

### 5.5 `control/timeouts.yaml` 與 `encounters/baphomet.yaml`

**`control/timeouts.yaml`（動作節奏與卡點重試秒數，一般不必改）**：
```yaml
# yaml-language-server: $schema=../../schemas/timeouts.schema.json
tick_interval_sec: 0.10       # 每 0.1 秒決策一次；可設 0.05 到 5 秒
move_unstuck_sec: 1.50        # 連續卡點 1.5 秒改鄰格或重算路徑
wait_loot_after_kill_sec: 0.25
pickup_giveup_sec: 3.00       # 撿物超過 3 秒拿不到即略過
```

**`encounters/baphomet.yaml`（MVP 首領戰機制選配範本，另有打獸人英雄用的 `encounters/orc_hero.yaml`，組隊的寫法在檔頭）**：
```yaml
# yaml-language-server: $schema=../../schemas/encounter.schema.json
encounter:
  boss: 巴風特
  allow_maps: [prt_maze03]
  rally_point: [100, 92]      # 撤退重整集合座標
  retreat_on_healer_dead: true

danger_casts:                 # 看見王開始讀條或地面危險提示時的反應
  # 怪物專用技能沒有中文名，寫 Aegis 符號
  - skills: [NPC_EARTHQUAKE, NPC_HELLJUDGEMENT]
    response: evade_or_defend # 來得及走出範圍就走位，來不及則開 defend_skills
    defend_skills: [霸邪之陣, 金剛不壞]

summon_rules:                 # 小怪威脅補師時優先轉火清掉
  - monsters: [小巴風特]
    when_threatening_support: true
    override_priority: highest
```

- 補師開 `party_follow`，並在 `lock_map` 寫 `attack_mode: none`，就會離王 6 格以上，不會走過去打王。自己單獨走動時被怪打也不會還手。
- `retreat_on_healer_dead`：補師全部倒下時撤到集合點，最多等 1 分鐘。補師在存檔點復活、正在走回來時，最多等 7 分鐘。
- 看得到王時不會坐下休息。

### 5.6 `account`：帳號、密碼、PIN 與伺服器

只給自動登入用，寫在 `設定.yaml`。最上層的 `account` 給所有方案用；方案裡也有 `account` 時，那個方案只看自己的：

```yaml
account:
  user: "你的帳號"
  password: "你的密碼"
  pin: "0000"             # 每個值都要加引號，沒加會被拒絕
  server: "伺服器名稱"      # 清單只有一個伺服器時可以不寫；也可以寫編號，從 0 開始
```

這裡的 `server` 是登入後清單上的伺服器，和最上層的 `server`（登入位址）不同。清單有好幾個伺服器又沒有指定時，ro-agent 會停下來問要用哪一個，不會自己猜。

有好幾個地方都寫了帳號時，依序使用（`ro_agent/src/ro_agent/config/credentials.py`）：

1. 環境變數 `RO_AGENT_USER`、`RO_AGENT_PASSWORD`、`RO_AGENT_PIN`、`RO_AGENT_SERVER`，有設的那幾項優先。`RO_AGENT_USER` 和檔案裡的帳號不同時，檔案的密碼和 PIN 都不用，要一起設在環境變數裡。
2. `設定.yaml` 裡這個方案的 `account`。
3. 以前的 `帳號/<方案>.yaml`。
4. `設定.yaml` 最上層的 `account`。
5. 以前的 `帳號/共用.yaml`。

用 §2.4 的設定資料夾時，檔名是 `secrets.local.yaml`，放在資料夾最上層，或放在 `profiles/<方案>/` 只給那個方案用。

目前沒有接系統鑰匙圈，帳密是明文。把 ro-agent 給別人之前，要先把 `account` 清成空白，方案裡有的也要清；舊的 `帳號/` 還在就刪掉。用啟動選單輸入帳號後，`設定.yaml` 會改成只有自己的 Windows 帳號讀得到。程式不會印出裡面的值，讀錯時也只說第幾行。帳號、密碼和 PIN 都不能寫在命令列或 `game_args`，寫了會拒絕啟動，因為別的程式看得到命令列（`ro_agent/src/ro_agent/launch.py`）。

### 5.7 找怪、換區、死亡與回報任務

**`teleport_search`：瞬移找怪**（`ro_agent/src/ro_agent/behavior/escape.py` 的 `search`）

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `enabled` | `false` | 開啟瞬移找怪 |
| `after_sec` | `3` | 幾秒沒有可打的怪就飛。落地後重新計時 |
| `keep_sp` | 範本寫 `20%` | SP 低於這個值就不用技能，留給逃命和攻擊 |
| `use_wings` | `false` | 不能用技能時改用蒼蠅翅膀 |
| `free_wings` | `false` | `use_wings` 是 `false` 時，仍用新手課送的蒼蠅翅膀 #12323 找怪，買來的不用。練功路線會打開，存錢時也一樣 |
| `longest_walk_sec` | `20` | 用買來的翅膀找怪時，最多走幾秒就飛。越小越花錢，找怪越快。0＝和 `after_sec` 一樣快 |
| `no_saving_above` | `500000` | 身上的錢到這麼多，找怪就不省翅膀，照 `after_sec` 飛。0＝永遠不省 |
| `trip_from` | `30` | 〔微調〕翅膀用完時，買得起幾個以上才專程回城買 |
| `keep_wings` | `10` | 蒼蠅翅膀至少留幾個。被困在走不出去的地方時，每分鐘可以動用一個 |

- **開啟後整張地圖都是練功範圍**，`lock_map` 的 `center`、`radius` 和 `polygon` 不再有作用，載入時會提醒。`avoid_zones` 照樣有效。
- 只在 `lock_map` 的地圖上飛。正在跟隨隊長時不飛。
- 落在走不出去的地方（連續兩次找不到路）時，不等 `after_sec` 就再飛一次。
- 裝備給的瞬間移動也能用，例如髮夾插上克瑞米卡片。坐著時會先起身。
- 需要 `act.skill` 權限；`use_wings: true` 另外需要 `act.item`。
- 伺服器說這張地圖不能瞬移時，技能和翅膀都不再試，改用走的；換地圖後才會再試。`teleport_auto` 也一樣，這時改走去撤退點。

它和 `teleport_auto` 分開設定：後者是逃命用的，兩個可以同時開。

**走路與巡邏**（`behavior/movement.py`、`behavior/follow.py`）

- 方案只寫 `lock_map.map`、換成別張地圖時，預設檔裡舊地圖的 `center`、`waypoints`、`polygon`、`retreat_point` 會一起丟掉，不會拿舊座標去新地圖用。
- 只寫 `map`：在走進地圖的位置附近巡邏。只寫 `polygon`：在多邊形裡面巡邏。
- 先走直線。直線走不通時改請客戶端的 GPS 帶路，巡邏、撤退和跟隨隊長都一樣。GPS 也找不到路的路點先跳過 5 分鐘；每個路點都走不到才暫停。
- 看得到的傳點 3 格內不走。不小心走進傳點換了地圖，會走回來並記住那個位置。
- 哎喲泰雅古神殿迷宮（`ayo_dun01`）地上有三口井，踩進去當場死亡，畫面和封包都沒有預告。這三個通道不走，裡面的怪和掉落物也不碰。位置寫在 `rules/pits.py`，來源是 rathena `npc/quests/quests_ayothaya.txt` 的 `AyoTrap2`。
- 去練功地圖的路上，`teleport_auto` 的圍毆、單下重傷和低 HP 條件照樣有效，會先飛走再繼續走。低 HP 時先喝水，喝不到才飛。沒有翅膀也沒有技能時，邊喝水邊走。
- 導航只走不花 Zeny 的路線。要搭船或付費傳送才到得了的地圖（例如 iz_dun02），會暫停並寫「找不到不用花 Zeny 的路線」。
- 開啟 `party_follow` 而且自己的檔案沒有寫 `lock_map.map` 時，預設檔的練功地圖和座標不算數，隊長在哪裡就在哪裡打。
- 跟隨隊長時，隊長換圖會跟過去；15 秒（`lost_leader_wait_sec`）看不到隊長就暫停，隊長再出現（上線、回到同一張地圖，或換到走得到的地圖）時會自己重新申請控制權並繼續。等的時候你按了暫停或停止、自己動了角色、按了緊急停止，就不會自動繼續，要按開始。角色倒下時會等到復活。

**`fallback_areas`：備用練功區**

主要練功區 `search_timeout_sec` 秒（預設 90）找不到怪就換到下一區，到了以後至少待 `min_stay_sec` 秒（預設 120）。每一區除了 `map`，還可以寫 `center`、`radius`、`waypoints`、`avoid_zones`、`retreat_point`，意思和 `lock_map` 相同。`center`、`waypoints`、`retreat_point` 至少要寫一個，三個都沒寫時不知道該走去哪裡，這一區會略過並提醒。

```yaml
fallback_areas:
  - map: pay_fild01
    search_timeout_sec: 90
    min_stay_sec: 120
    center: [180, 200]
    radius: [40, 40]
```

**`goal.max_deaths` 與 `safety.on_death`**

`on_death: respawn` 會回存檔點，`town_service` 有開的話整補後再回獵場。`goal.max_deaths` 先檢查：範本預設是 1，第一次死亡就停，`respawn` 不會執行，載入時會提醒。達到次數就是達成目標（`goal_reached`），`keep_going` 開著也不會自己再開始，要玩家按 F7。要讓它繼續打，把 `max_deaths` 調高，或填 0 表示不限制：

```yaml
goal:
  max_deaths: 3
safety:
  on_death: respawn
```

`on_death: wait` 給有補師的隊伍用：倒在原地等隊友復活，復活後自動繼續，不回存檔點；`wait_for_raise_sec` 秒（預設 120）內沒有人來就暫停，`keep_going` 開著時改成回存檔點。5 分鐘內倒下 5 次也會暫停，訊息是「5 分鐘內倒下 5 次，這張地圖可能太危險」；被救起後按 F1 會重新計算。`goal.max_deaths` 照樣先檢查，下面 `respawn` 的次數限制不適用。

`respawn` 不論 `goal.max_deaths` 填多少，5 分鐘內死第二次、30 分鐘內死三次（`safety.max_deaths_in_30_min`，填 0 就兩樣都不看），或復活連續被拒絕三次，都會停下來（`ro_agent/src/ro_agent/behavior/respawn.py`）。`keep_going` 開著時不停，改成躺 5 到 15 分鐘再復活。方案有 `route`、前面還有比較簡單的一段時不躺，馬上復活，並退回前一段（§5.12）。

復活後 HP 很低，會先在存檔點回血再出發（`ro_agent/src/ro_agent/behavior/mend.py`）。HP 低於 25%，或低於 `recovery_items` 的 `hp_below`、開啟中的 `sit_auto.hp_enter`、`teleport_auto.hp_below` 任何一個，就算太低。回血的方法照這個順序：

1. `buffs` 裡有 `hp_below` 的補血技能，而且 SP 夠：先放技能。
2. `sit_auto` 有開：坐下，回到 `hp_exit` 才起來。這時不喝藥水，留給打怪用。
3. `recovery_items`：照平常的規則喝，喝到高於 `hp_below`。
4. 都沒有：等自然回復，最多 `safety.heal_wait_min` 分鐘（預設 5）。有開 `town_service` 時先去整補，買到藥水就喝，還是不夠才等。

等到時間到了仍不夠，或負重 70% 以上不會自然回血，就照舊出發，畫面會寫出原因。坐下休息沒有時間上限，HP 上限高的角色可能要坐好幾分鐘。

**`quest_goals`：追蹤與回報任務**

```yaml
quest_goals:
  - quest: "任務名稱"
    auto_turn_in: true
    npc: "prontera 150 180"      # 回報的 NPC：地圖 X Y。沒寫就停下來等玩家回報
    options: ["回報任務"]          # 依序要選的選項，文字要和畫面完全相同
```

遇到沒寫在 `options` 的選單就暫停，不會自己選獎勵。只追蹤角色已經接到的任務，不會自動接任務。

### 5.8 `job_change`：自動轉職

預設不轉。寫最後想當的職業就好，前面的每一次轉職和轉生都會自己去做：

```yaml
job_change: 風鷹狩獵者          # 弓箭手 → 獵人 → 轉生 → 神射手 → 遊俠 → 風鷹狩獵者
```

隨附的「全自動」方案已經配好 `route: 自動` 和 `build: 自動`，從啟動選單建立時選起點和終點，會自動填好這一行。

只會轉成這條路上的職業，其他的絕不會轉。**轉職不能復原**，所以正式操作前，遊戲的授權視窗會寫「會自動轉職成X，不能復原」。用 `--allow-active` 啟動時不會跳出這個視窗，但終端機的紀錄和「檢查方案」一樣會寫「會自動轉職成X，轉了不能復原」。

六個內建職業的選單和贈送的武器都在自己的 ro_server 實測過（100 倍經驗和掉寶）。劍士從 1 級練起、轉職、回獵場，全程沒有人操作；弓箭手自己走到斐揚轉職，回程用 GM 傳送；盜賊和商人坐免費傳送師去、用蝴蝶翅膀回來，全程沒有人操作；魔法師坐免費傳送師去；服事用 GM 送到公會附近。

想指定等級或轉職後的方案，就寫成清單：

```yaml
job_change:
  - to: 劍士
    then: 劍士練功               # 轉職後改用的方案
  - to: 騎士
  - to: 盧恩騎士
    at_job_level: 60             # 騎士領主 Job 60 就去，不等 70
```

清單裡少寫的會自動補上，上面的例子會補「轉生」和「騎士領主」。從「轉生」開始寫也可以，`[轉生, 騎士領主]` 會補上轉生後要再當一次的劍士。角色已經走到一半也用同一份設定，會從現在的職業接下去。`job_change: [弓箭手, 獵人]` 這種只寫名字的清單也可以。

各職業的終點和中間的名字見 [111 §1 的 20 條路線](../../1-guide/11-job-change/111-job-change-basics.md#1-20-條路線)。誰接在誰後面、每一步的預設等級，都在 `ro_agent/src/ro_agent/rules/job_tree.py`。

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `to` | 必填 | 要轉成的職業，寫遊戲裡顯示的名稱。轉生也是一步，寫「轉生」。英文名稱也可以，見下面 |
| `at_job_level` | `0` | Job 到幾級才去。`0` 照下面的表。一轉至少要 10，二轉至少要 40。超過前一個職業的上限就永遠不會轉，檢查方案時會說。自己寫了 `npc` 的不檢查 |
| `at_base_level` | `0` | Base 到幾級才去。`0` 照下面的表。太高或太低一樣會在檢查時說 |
| `from_job` | 空的 | 現在是這個職業才轉。通常不用寫，會照轉職順序判斷。寫了就不會自動補前面的職業 |
| `npc` | 空的 | 轉職 NPC 的位置，寫成「地圖 X Y」 |
| `options` | 空的 | 依序要選的選項，文字要和畫面完全相同。遇到沒寫的選單就暫停 |
| `then` | 空的 | 轉職後改用哪個方案。沒寫就繼續用這一個 |

沒寫等級時：

| 轉成 | Job | Base | 原因 |
| --- | --- | --- | --- |
| 一轉（轉生後也一樣） | 10 | 跆拳 20、槍手 30、超級初學者 45 | 公會的條件 |
| 二轉、拳聖、悟靈士 | 50 | 不限 | 伺服器規定練到 50 |
| 轉生 | 50 | 99 | 女武神的條件 |
| 進階二轉 | 50 | 不限 | 同二轉 |
| 三轉 | 70 | 99 | 公會 Job 50 就收，但進階二轉可以練到 70，少練的技能點補不回來 |
| 拳皇、獵靈士 | 50 | 99 | 拳聖和悟靈士最高 Job 50 |
| 日影忍者、月影忍者、叛亂者 | 70 | 99 | 腳本的條件 |
| 擴充型超級初學者 | 99 | 99 | 腳本的條件 |
| 四轉 | 70（召喚師 60） | 200 | 前一個職業的上限 |

任務檔寫了更高的等級時，照任務檔的。等級來自 rAthena `db/re/job_exp.yml` 和各轉職腳本。

路上有哪一步的任務還不會自己跑，開始前會列出來，練到那裡就留在原來的職業繼續練功。你自己轉好之後，它會接著往下走。

不想轉生的話，把二轉和三轉寫在一起，例如 `[獵人, 遊俠]`，獵人就會直接轉遊俠。這樣不能再四轉：四轉只收轉生過的三轉，後面再寫四轉會在開始前就擋下來。

職業的寫法收在 `ro_agent/src/ro_agent/rules/job_names.py`，`to` 和 `from_job` 都認得：

- 中文用 twRO 的名稱。三轉以前取自 `msgstringtable`，後面的取自 twRO 客戶端的道具說明（`System/iteminfo_new.lub`）。
- 英文用 rathena 的名稱，大小寫、空格和底線都不影響：`Dragon Knight`、`dragon_knight` 都是盧恩龍爵。
- 常見的別名也可以，例如武僧、詩人、初心者。
- 任務檔、流派和畫面上顯示的一律是中文名稱。客戶端沒有中文名稱的職業，也由 agent 換成中文。

| 新職業 | 英文 | 新職業 | 英文 | 新職業 | 英文 |
| --- | --- | --- | --- | --- | --- |
| 盧恩龍爵 | Dragon Knight | 帝國聖衛軍 | Imperial Guard | 日影忍者 | Kagerou |
| 機甲神匠 | Meister | 生命締造者 | Biolo | 月影忍者 | Oboro |
| 十字影武 | Shadow Cross | 深淵追跡者 | Abyss Chaser | 流浪忍者 | Shinkiro |
| 禁咒魔導士 | Arch Mage | 元素支配者 | Elemental Master | 疾風忍者 | Shiranui |
| 樞機主教 | Cardinal | 聖裁者 | Inquisitor | 叛亂者 | Rebellion |
| 風鷹狩獵者 | Windhawk | 天籟頌者 | Troubadour | 夜行使 | Night Watch |
| 拳皇 | Star Emperor | 樂之舞靈 | Trouvere | 擴充型超級初學者 | Super Novice E |
| 天帝 | Sky Emperor | 獵靈士 | Soul Reaper | 終極初學者 | Hyper Novice |
| 召喚師 | Summoner | 契靈士 | Soul Ascetic | 魂靈師 | Spirit Handler |

twRO 的道具說明把擴充型超級初學者也叫「超級初學者」，這裡分開寫，才不會和前一個職業混在一起。

劍士、魔法師、弓箭手、服事、商人、盜賊、跆拳只要寫 `to`，走法和對話都內建（`ro_agent/src/ro_agent/rules/first_jobs.py`，照 rathena 的 `npc/re/jobs/1-1/` 和 `1-1e/taekwon.txt`）。伺服器改過這些 NPC 時，要自己寫 `npc` 和 `options`。

跆拳要 Base 20 才會去：20 級以下，斐揚的 NPC 會叫人再練一級，多跑一趟。Job 到 10 但 Base 不夠時先繼續練功。跆拳沒有贈送的武器。

其他擴充職業：

| 職業 | 怎麼轉 |
| --- | --- |
| 槍手 | 會自己跑官方任務。Job 10、Base 30，身上有 4,500 Zeny 才開始，過程見[下面](#槍手和超級初學者從初學者開始的任務) |
| 超級初學者 | 會自己跑官方任務。Job 10、Base 45，身上有 2,200 Zeny 才開始，過程見[下面](#槍手和超級初學者從初學者開始的任務) |
| 忍者 | 會自己跑官方任務。Job 10、Base 50，身上有 2,410 Zeny 才開始，過程見[下面](#忍者和擴充職業的進階任務) |
| 召喚師 | 建立角色時選喵族就是了，不用轉職。在 `設定.yaml` 寫 `character: { name: 名字, create_if_missing: true, race: doram }`，沒有這個角色時會自己建立。出生在羅札納外的草原，離開要 200 Zeny 的船票，見[下面](#召喚師離開羅札納) |

轉職完成後，這四種都有內建的練功路線（`route: 自動`）。

十三個二轉都會自己跑官方任務，要準備什麼見[二轉：自己跑官方任務](#二轉自己跑官方任務)。忍者、拳聖、悟靈士和後面的職業見[忍者和擴充職業的進階任務](#忍者和擴充職業的進階任務)。轉生、進階二轉、三轉和四轉走同一套流程；哪幾個還沒做好，開始前的檢查會列出來。

伺服器有「說一次話就轉好」的 NPC 時，任何職業都可以自己寫 `npc` 和 `options`。職業的名字是這個伺服器自創的，而且寫在第一項時，還要寫 `from_job`。這種寫法不會去跑任務。下面的位置和選項只是示範：

```yaml
job_change:
  - to: 劍士
  - to: 騎士
    at_job_level: 40
    npc: prontera 100 100
    options: ["騎士"]
```

**一轉的過程**（`ro_agent/src/ro_agent/behavior/town/jobs.py`）

1. Job 等級到了，先打完手上的怪，再照 `growth_plan` 配完剩下的點數。
2. 轉內建的一轉、槍手和超級初學者時，基本技能要 9 級。不到就停在 `job_not_ready`，不會出發。
3. 走去找 NPC 說話。同一趟還要修裝、存倉或買賣時，先做完那些，轉職排在最後。人在普隆德拉或南門外，而且 `server_features.tw_warper` 是 `true` 時，先請南門的免費傳送師送到公會所在的城鎮，再走進去；找不到傳送師就用走的。坐傳送師去的公會離普隆德拉很遠時（斐揚、吉芬、艾爾貝塔、夢羅克），要先有一個蝴蝶翅膀才出發，錢不夠就先練功。
4. 換上 NPC 送的武器。弓箭手另外要打開送的箭筒；沒寫 `then`、方案也沒有 `combat.auto_ammo` 時，不開箭筒也不換弓，因為有弓沒有箭不能打。
5. 有寫 `then` 就換成那個方案，再回獵場。

**要注意的事**

- 沒寫 `then` 時沿用原本的方案。「新手練功」沒有新職業的技能，轉職後只會普攻，技能點也留著不用（[282 §9.9](../28-agent-testing/282-agent-lessons-combat.md)）。
- `goal.job_level` 算的是最後一個職業的等級。初學者練到 10 級不會因此停下來。
- 寫了 `then`，後面的職業就不會在這個方案裡轉，因為那時已經換成別的方案。那個方案的 `job_change` 也沒寫時，載入會提醒。
- `then` 的方案在讀檔時就會先檢查。方案不存在、內容有錯，或兩個方案互相指定，都不能開始。那個方案的 `mode` 不是 `active` 時只會提醒，換過去後就只觀察。
- 正式操作中換成 `then` 的方案不會再問一次，除非那個方案要更多權限。
- 轉職後、換方案前停下來，或開始時角色已經是 `to` 的職業，會直接換成 `then` 的方案，不再去找 NPC，也不處理贈送的武器。
- 沒有傳送師時，盜賊走不到夢羅克，會停在 `no_route`；商人會經過 `moc_fild03`，實測 10 級左右一下就被打死。這兩種要先自己坐卡普拉過去，再按 F1。
- 去遠方的二轉公會前，身上要有蝴蝶翅膀。沒有就先回城買；錢不夠買時先繼續打怪，賣掉東西買到翅膀再出發，最多等 30 分鐘。錢少時的購買順序：先補到各項的 `min`，再買補血藥水，最後才補到 `buy_to`。
- 坐傳送師去轉職的，回程會先用掉背包裡的一個蝴蝶翅膀，回存檔點再走。沒有翅膀時用走的：盜賊走不回普隆德拉，會停在 `no_route`；商人又會經過 `moc_fild03`，實測回程也被打死。
- 需要 `act.navigate` 和 `act.dialog`。內建的一轉另外要 `act.equip`，弓箭手還要 `act.item`。「與 NPC 對話」是高風險權限，預設沒勾。
- 停下來的代碼 `job_not_ready`、`job_unchanged`、`profile_not_loaded`、`quest_stuck`、`quest_failed`、`quest_by_hand` 見 [263 §16.2](263-client-agent.md#162-停止原因)。

從啟動選單建立「新手練功」時，會問要不要自動轉職、轉成哪一個，以及之後改用哪個方案；選了職業，也會一起把 `server_features.tw_warper` 打開。要一路練到四轉，請建立「全自動」。

#### 槍手和超級初學者：從初學者開始的任務

```yaml
route: 自動
job_change: [{ to: 槍手 }]          # 或 { to: 超級初學者 }
```

做法和下面的二轉一樣，只有開始的條件不同，也沒有考試。

| | 槍手 | 超級初學者 |
| --- | --- | --- |
| 開始等級 | Job 10、Base 30 | Job 10、Base 45 |
| 開始前要有的 Zeny | 4,500 | 2,200 |
| 要打的 | 彩色昆蟲外殼 3、瑪哪樹枝 1、堅硬外殼 10、毛 3、綠色藥草 3 | 枯木汁 30、粘稠液體 30 |
| 要買的 | 剎勒空結晶 3（吉芬，一個 360）、牛奶 1（25） | 沒有 |
| 去的地方 | 艾音布羅克 → 斐揚 → 艾音布羅克 | 艾爾帕蘭兩次 |
| 送的東西 | 新手專用來福槍、子彈 1,000 發、銀彈 500 發 | 三角褲 |

- 等級或錢不夠就繼續練功，夠了才出發。`town_service.min_zeny_reserve` 保留的錢要另外加：保留 5,000 時，槍手就要有 9,500。
- 槍手的任務本身不看 Base 等級。30 級是為了打瓢蟲：照公式算，用新手短劍打一隻，25 級約掉八成血，30 級約四成五。表上的 Zeny 含來回用的蝴蝶翅膀，任務真正要付的只有 1,105。
- 寫 `route: 自動` 時，初學者會先在斐揚森林打樹精到 30 級，再去打克瑞米。樹精會掉瑪哪樹枝和枯木汁，撿到的先存倉庫，開始任務後再領。瑪哪樹枝的掉落率只有 1%，最花時間。
- 練功時就照新職業的配點分配素質。超級初學者的魔法型會先點 20 點 STR，不然轉職前打不動波波利。
- 新手專用來福槍放不出五連擊和亡命之徒，轉職後先用普攻。左輪手槍一般商店沒有賣，要自己打或跟人買，Base 35 起可以用 #13102。`build: 自動` 選的是手槍型。

上面的等級和掉血是照公式估的。2026-12-26 在自己的 ro_server（1,000 倍經驗、100 倍掉寶）上，槍手和超級初學者都從初學者走到轉職，轉完也去練功了。倍率調過，湊材料的時間不能當參考。

#### 二轉：自己跑官方任務

```yaml
job_change: [{ to: 弓箭手 }, { to: 獵人 }]     # 已經是弓箭手就只寫 { to: 獵人 }
```

不用寫 `npc` 和 `options`。Job 50 後自己從報名做到轉職，再照原本的方案回去練功；方案寫 `route: 自動` 時會換成新職業的路線。

| 一轉 | 二轉 | 開始前要有的 Zeny | 玩家要準備的 | 實測 |
| --- | --- | --- | --- | --- |
| 劍士 | 騎士 | 0 | 補血藥水，考場三關都有時限 | 通過 |
| 劍士 | 十字軍 | 17,000 | 聖水 1～3 個，商店沒有賣。沒有就不報名，照常練功 | 通過，三樣任務物品由 GM 給 |
| 魔法師 | 巫師 | 0 | 沒有 | 通過 |
| 魔法師 | 賢者 | 18,000 | 抽到物理題目時要 1 個聖水 | 通過，從任務中途接著跑 |
| 弓箭手 | 獵人 | 0 | 一把弓 | 通過 |
| 弓箭手 | 吟遊詩人 | 55,000 | 男性角色。永恆玫瑰就要 41,250 | 通過 |
| 弓箭手 | 舞孃 | 30,000 | 女性角色 | 通過 |
| 服事 | 祭司 | 0 | 沒有 | 通過 |
| 服事 | 武道家 | 0 | 想留的綠色藥水先存倉庫，任務最後會全部喝掉。馬拉松約 37 分鐘 | 通過，馬拉松跑 8 圈後用資料庫跳過 |
| 商人 | 鐵匠 | 6,000，抽到的武器另外要 24,000～51,000 | 正在用或精煉過的言靈魔杖、長柄短劍、日本刀、亞伯雷弓、圓柄馬刀先存倉庫，NPC 只看物品編號，會收走 | 通過，學費由 GM 補 |
| 商人 | 鍊金術師 | 130,000 | 倉庫先放煤礦 5 個和卡勒波迪藥水 1 瓶，可以少打一兩個小時的怪 | 通過，藥草由 GM 給 |
| 盜賊 | 刺客 | 0 | 背包 2 格空位、負重留 130。和工會長最後一次說話時不要斷線，斷了只能請 GM 處理 | 通過 |
| 盜賊 | 流氓 | 10,000 | 回復藥水 30 瓶以上、背包 1 格空位，材料的錢另計 | 通過 |

「通過」是在自己的 ro_server 上做到轉職（2026-12-25 是 100 倍經驗和掉寶，2026-12-26 是經驗 1,000 倍、掉寶 100 倍）。有幫忙的寫在後面；每一種花多久、還沒證明什麼，見[二轉任務實測](../28-agent-testing/results/second-jobs.md)。

共通的過程在 `ro_agent/src/ro_agent/behavior/job_quest/`：

1. 錢或指定的東西不夠時照常練功，賣東西存錢。這段期間不買加速藥水；買裝備只動用任務那筆錢以外的部分；補血藥水照買。
2. 夠了就打完身上的怪，用完技能點，回城整補一次。技能點沒用完，公會不受理。`growth_plan` 沒說要點什麼時會停在 `job_not_ready`。
3. 坐免費傳送師到最近的城鎮，走進去報名、回答考題。中文和英文的對話都認得。
4. 要材料時先查一次倉庫，不夠的再去買或去打。每樣最多有三張地圖可以去，一張圖 15 分鐘沒有收穫就換下一張；45 分鐘連一隻要打的怪都沒打到，就先放下任務回去練功，晚一點再試。
5. 考試照步驟表做，沒過會重考，連續 10 次沒過才停。
6. 轉職後送的武器比手上的好就換上，再用蝴蝶翅膀回存檔點。

進度看任務紀錄、背包和所在地圖，所以死亡、斷線或重開程式後會從那一步接著做。除了一轉要的權限，還要 `act.move`、`act.attack`、`act.pickup`、`act.item`、`act.storage.withdraw`；要買材料的另外要 `act.shop.buy`。

轉職前，官方任務可能要的材料一律不賣，`sell_whitelist` 有寫、`sell_others` 或錢少時賣素材的設定都一樣，會改存倉庫，抽到題目後再領出來。附的預設賣店清單就有「毛」，它是獵人任務的材料。轉職完成後照一般設定處理。

步驟、對話、材料和考場路線都在 `ro_agent/presets/job_quests.json`，由 `tools/datagen/build_agent_jobs.py` 從 `ro_agent/job_quests/<職業>.yaml` 和 rAthena 的腳本產生。伺服器改過任務時，改 yaml 再重新產生。

#### 轉生：身上什麼都不留

Base 99、Job 50 的二轉，`job_change` 後面還有轉生以後的職業時，會自己去轉生。只想轉生就寫 `{ to: 轉生 }`。

`job_change` 停在二轉（例如 `獵人`）或整個沒寫，滿級後就不會再升，也不會轉生，只繼續打怪賺錢。這時紀錄和遊戲裡的 ro-agent 視窗會寫「Base 和 Job 都滿級了，不會再升，現在只賺錢」，並說出下一個職業該怎麼寫。

要先存到 1,288,000 Zeny：捐款 1,285,000，其他是倉庫費和路上可能要付的卡普拉傳送費。還沒存夠就照常練功、賣東西，這段期間不買加速藥水，任務要的錢也不會拿去買裝備。`items.sell_others_below_zeny` 大於 0 時，平常會存倉的一般材料也改成賣掉。等級都到了、只差錢時，單人練功會改去克魔海邊（`cmd_fild04`）存錢，驅魔流派的服事系去斐揚洞穴二樓（`pay_dun01`），寶石也賣（寫了 `"@寶石": store` 或 `keep` 的不賣），補血藥水只買便宜的。存夠以後，補給也不會動到這筆錢。設了 `min_zeny_reserve` 時，要多存那個數字才會出發。

女武神只理身上什麼都沒有的人（rAthena `npc/jobs/valkyrie.txt:42-110`），所以 agent 照這個順序做：

1. 用完技能點，回城把裝備全部脫下，東西全部存進倉庫。只留 10 瓶補血藥水走路用，到圖書館再喝完。
2. 到朱諾的圖書館捐款，讀伊美樂之書。
3. 下坐騎、放開獵鷹、卸下手推車。
4. 先查銀行原本有多少，再把剩下的 Zeny 用 `bank_deposit` 存進去。
5. 穿過地下的傳點迷宮，點伊美樂的心臟，去見女武神。迷宮每個出口通到哪裡是隨機的，走錯了就從那一間再走，不會卡住。
6. 變成進階初學者後，從銀行領回剛才存的那個數字，買新手的補給，回去練功。

另外要知道：

- **銀行是整個帳號共用的。** agent 只領回自己存的數字，帳號裡原本的存款不會動。
- **存了多少記在 `紀錄` 裡的 `characters/`，每個角色一個檔案。** 送出存款以前就先寫好，所以中途關掉程式或當機，重開後會查餘額、接著領。檔案寫不進去時最多等 30 秒，之後照樣存，畫面會說明。舊版的 `bank.json`、`eden.json` 會自動讀進來，不會改動。檔案不見時要按 `Ctrl+B` 自己領。
- **伺服器位址也算在檔名裡。** `server` 從 `127.0.0.1` 改成別的寫法，就當成另一台伺服器，之前記的不會帶過去。
- **捐過款也記在同一個檔案。** 捐完還沒讀書就重開，會直接去讀書，不用再存 1,288,000。
- **存款沒有回覆時不會再存一次。** 先查餘額，錢到了就繼續；確定沒有到才重存。不能確定時，畫面會請你按 `Ctrl+B` 看過餘額，再到遊戲的面板按「繼續」；在那之前不買賣，也不存提款，角色先回去練功。
- **銀行滿了就存不進去。** 一個帳號最多存 2,147,483,647。放不下時會停下來，寫出銀行有多少、身上有多少。先把身上的錢花掉或交給別人；自己的伺服器可以用 GM 帳號在聊天框打 `@zeny -99999999`，超過身上的數字就是扣到 0。捐過款、讀過書、東西也存完倉庫以後才扣：捐款要 1,285,000，開倉庫要手續費，先扣光就開不了。2026-12-29 使用者的獵人就是這樣，先扣到 0、補 60 存完倉、再扣到 0，4 分 49 秒後轉生完成。
- **領不回來時不會忘記。** 連續三次失敗就休息 1 分鐘再試，之後每次加倍，最長 10 分鐘。這段期間照常練功，畫面會寫還有多少 Zeny 在銀行。
- **裝備留在倉庫。** 新職業現在能穿的才會領出來，其他的等以後的等級和職業。基本技能 6 級才能開倉庫。
- **手推車裡的東西不用先清空**，會留在手推車裡，再當商人租到手推車時還在。
- 倉庫滿了或有東西存不進去時，會停下來說是哪一件，不會賣掉或丟掉。
- **不想讓它動倉庫時會停下來。** 自己寫了 `town_service.auto_storage: false`，開始前會提醒；到了要空手的那一步，它不脫裝備也不存東西，請你自己存好再按繼續。沒寫 `auto_storage` 的方案不受影響，內建的 `false` 只代表平常回城不存倉。
- 除了一般轉職要的權限，還要 `act.equip`、`act.storage.deposit`、`act.storage.withdraw`，存錢和領錢也算在後面兩項。開始前就會申請，`deny` 寫了其中一項，方案不能開始。設了花費上限時，剩下的額度要夠付捐款，不夠會先停下來問。
- 銀行動作要新版 client。舊版沒有 `bank_deposit`，會停在存錢那一步。

在自己的 ro_server 測過的職業見 [284 §3.4](../28-agent-testing/284-agent-live-results.md#34-自己去轉生2026-12-26)，轉生後的二轉見[轉生與進階二轉實測](../28-agent-testing/results/rebirth.md)，三轉要準備什麼見[三轉任務實測](../28-agent-testing/results/third-jobs.md)。相關程式是 `ro_agent/src/ro_agent/behavior/job_quest/bare.py`（脫光、存倉）和 `leave.py`（坐騎、獵鷹、手推車、銀行）。

#### 忍者和擴充職業的進階任務

這幾個職業也是 agent 自己從頭跑到轉職，過程和二轉一樣。條件不到就先練功，到了才出發：

| 從 | 轉成 | 等級 | 開始前要有的 Zeny | 要拿什麼 | 實測 |
| --- | --- | --- | --- | --- | --- |
| 初學者 | 忍者 | Job 10、Base 50 | 2,410 | 賽依伐 10（克魔海邊的啤酒企鵝）、強化武器金屬-級數一 2（買） | 通過（當時等到 Base 65） |
| 跆拳少年少女 | 拳聖 | Job 50、Base 80 | 8,000 | 火、水、風、土靈原石各 1，星星粉末 1，星星碎片 1 | 通過，材料由 GM 給；另一隻自己換到三種原石、打到星星粉末 |
| 跆拳少年少女 | 悟靈士 | Job 50、Base 60 | 105,000 | 不死心臟、永恆玫瑰（買，41,250）、3克拉鑽石（買，55,000） | 通過，鑽石自己向礦工買 |
| 槍手 | 叛亂者 | Job 70、Base 99 | 2,000 | 任務裡撿的鐵製加工品 | 通過 |
| 忍者（男） | 日影忍者 | Job 70、Base 99 | 30,000 | 二級金屬 25，把送的武器精煉到 +7 | 通過，棋盤自己走完 |
| 忍者（女） | 月影忍者 | 同上 | 同上 | 同上 | 通過，棋盤自己走完 |
| 超級初學者 | 擴充型超級初學者 | Job 99、Base 99 | 105,000 | 打 1,000 隻波利、瘋兔、綠棉蟲或小雞（抽一種） | 通過，1,000 隻只打了 51 隻，其餘直接改計數；全打約 2 小時 |

「通過」指在自己的 ro_server（1,000 倍經驗、100 倍掉寶）從報名走到轉職。各段花的時間和 GM 給過什麼，見[擴充職業實測](../28-agent-testing/results/careers-extended.md)。

- 表上的 Base 等級有些比腳本要求的高，因為要打得動掉材料的怪：啤酒企鵝（賽依伐）要 Base 50，沙妖（土靈原石）81 級，畢萊特（不死心臟）52 級。
- 拳聖的四種原石不用一種一種打。agent 只打沙妖收 29 個土靈原石，再到天津町找拉斯普欽換成另外三種。
- 悟靈士的 3克拉鑽石向妙勒尼山脈 `mjolnir_02`（85,362）的鐵匠礦工買，一顆 55,000 Zeny。蛇女伊絲也會掉，但機率只有 0.1%，錢不夠時才去打。
- 最後轉職時，叛亂者要空出 100 負重，日影忍者和月影忍者要空 200。
- 日影和月影忍者的「生存考驗」是 40 格的骰子棋盤，會被退回起點，也會中兩分鐘不能動的詛咒，能選的地方很少。照腳本的規則算，每格花 4 秒時平均要 7 分鐘左右，運氣差會更久。中途斷線會回到存檔點，棋盤重新開始。
- 「戰鬥考驗」要從一百多隻怪裡找出「一族的秘密」，牠和別的怪只差在名字。這個名字 2026-12-26 才加進 client 的 `twro_text.tsv`（來源是 `quest_monsters.tsv`）；用舊檔時牠顯示成波利或瘋兔，角色會一直繞圈找。
- 擴充型超級初學者有三件事要知道：「釣魚的初學者」每次只有一成機率肯往下說，agent 會一直找他重談；搭飛空艇找史酷比要 100,000 Zeny；轉職時 NPC 會脫光裝備，轉完 agent 再穿回去。
- rAthena 沒有拳皇和獵靈士的轉職腳本，這兩個找 ro_server 自己的「四轉轉職官」轉。

#### 召喚師：離開羅札納

新的召喚師身上沒錢，離開羅札納又只有船，沒有免費的路。`route: 自動` 時 agent 會先賺船票（`ro_agent/src/ro_agent/behavior/voyage.py`）：

1. 在出生地旁邊打 1 到 7 級的被動怪，撿掉落物。這段路線叫「羅札納賺船票」，寫在 `ro_agent/routes/expanded.yaml`。
2. 撿滿 40 個就進城賣給道具商人。湊不到 200 Zeny 就回去再撿，每回多撿 20 個。`items` 裡寫成 `keep` 或 `store` 的東西和分類、轉職和任務要的材料、`goal.stock` 要的東西都不賣，也不算在 40 個裡；沒寫到的都會賣。寫了 `"@others": keep` 時只賣指名可以賣的；一樣都沒指名，或 `deny` 不准賣東西時，會停下來請玩家自己湊船票。
3. 湊到了就去碼頭找艾格葛凌，選「前往依斯魯得島」，上岸後照一般的練功路線走。

賺船票時不整補、也不存倉。其他種族的船票是 2,000 Zeny。方案如果指定了別的固定地圖，錢又不夠，agent 會停下來請玩家先賺船票。

2026-12-26 在自己的 ro_server 上從創角走到大陸練功：島上練到 50 級，賣掉撿來的東西（13 變成 973 Zeny），搭船到依斯魯得，再到普隆德拉存檔、整補。rAthena 的船夫只檢查身上有沒有 200 Zeny，並沒有真的扣錢。


### 5.9 已經拿掉的選項

這些選項以前寫了也沒有作用，或只有一個值能寫，現在已經拿掉。舊檔案裡還有的話，載入時會提醒是哪個檔案的第幾行，其他設定照常使用。提醒的那幾行可以刪掉。

| 選項 | 現在的情況 |
| --- | --- |
| 整個 `routing.yaml`（`weights`、`avoid_maps`） | 路線由遊戲客戶端決定 |
| `server_features.boss_radar` | 這項功能沒有做 |
| `server_features.preset` | 本來就只是註記。免費傳送師等功能在 `server_features` 分別開啟 |
| `timeouts.yaml` 的 `move_retry_sec` | 走路重試由遊戲客戶端決定 |
| `safety.manual_takeover`、`safety.on_unexpected_warp` | 遇到時要暫停還是接著做，看 `safety.keep_going` |
| `safety.on_unknown_dialog` | 不認得的對話一律交給玩家。自動轉職的路上，只有「關閉」可按的對話會直接關掉 |

清單在 [`config/gone.py`](../../../ro_agent/src/ro_agent/config/gone.py)，以後要拿掉別的選項也寫在那裡。

付費的路只有城裡的卡普拉傳送，由 `town_service.max_fare` 決定最多付多少；0 就只走免費的路。

### 5.10 容易弄錯的欄位

每個欄位的一句話說明在編輯器裡就看得到。下面是光看名字會猜錯的：

| 欄位 | 實際的作用 |
| --- | --- |
| 技能條件 `spirits_below` | 氣球、硬幣或靈魂少於幾顆才用，拿來補滿。和 `spirits_at_least` 相反 |
| 技能條件 `target_hp_above` | 怪被打過才看得到 HP，還不知道時這一招不放 |
| 技能條件 `learned_at_least` | 學到這一級以前，當作還沒學會。給剛轉職時比舊招弱的新招用，例如致命威脅 6 級、迴旋刀刃 3 級 |
| 技能條件 `base_level_at_least` | 角色的 Base 等級到這裡以前，不用這一條。給傷害跟著 Base 等級長的招用，例如只打一隻時的致命威脅，143 級起一點 SP 才打得比背刺多 |
| 技能條件 `max_cast_sec` | 放過一次才知道要詠唱多久，所以第一次一定會放 |
| 技能條件 `target_roles` | 只能寫坦克、補師、魔法輸出、遠程輸出、近戰輸出，寫了別的會報錯並列出可用的職責 |
| `combat.ammo_optional` | 預設 `false`：彈藥用完就回城補，沒有設定回城就暫停；被怪追著打時，開了 `teleport_auto` 會先飛走，不會拿空弓還手。`true` 是繼續打，只有要彈藥的招放不出來 |
| `sit_auto.instead_of_items` | 預設 `false`：補血道具用完就回城或暫停。`true` 是繼續打，HP 低了坐下休息，只適合打不死人的怪 |
| `sit_auto.only_when_needed` | HP 低先喝水或回城買。SP 低於 `sp_enter` 時，只有不用普攻的職業（`basic_attack_fallback: false`）、已經學會 `combat.sit_for_skills` 裡任一招的職業，以及會自己補血、身上又沒有補血道具的職業才坐，其他職業改用普攻繼續打 |
| `combat.sit_for_skills` | 寫在打法檔，預設空的。列出這個職業靠哪一招打怪，例如召喚師的 `[貓薄荷隕石]`。學會以後，SP 低於 `sp_enter` 就坐下回到 `sp_exit`，城裡也會幫它留買 SP 藥水的錢；還沒學會時照舊用普攻，被怪打時也還是會普攻還手 |
| `lock_map.avoid_zones` | `radius` 是方形的半徑，路上也會避開 |
| `lock_map.give_up_after_misses` | 普攻、指定目標的技能和放完馬上有傷害的範圍技都算。暴風雪、隕石術這類慢慢打的不算。放棄 30 秒；那隻怪貼著打你、又沒有別的可打時，還是會還手 |
| `safety.keep_going` | 隨附的設定是 `true`，沒寫就是開著。`retry_times` 只在它關著時有用 |
| `goal.collect_items` | 伺服器自動撿的也算，買的和從倉庫拿的不算。重開就從 0 算起 |
| `goal.zeny` | 算身上的錢，加上銀行的。銀行有多少要問過才知道，沒問過就只加 ro-agent 自己為了任務存進去的。達到後先回城賣東西、存倉、補貨再停，所以停下來時可能因為補貨又略少於這個數 |
| `goal.stock` | 背包、手推車、自己的倉庫都算，不管是哪一次拿到的，公會倉庫不算。倉庫要這次啟動後開過一次才知道有什麼，在那之前只算身上的。列出的東西一定撿（寫在 `skip_items` 也一樣）、不賣（`each` 寫了 `sell` 也一樣）、回城就存倉，也不會被拿去做箭、做藥水、吃掉、精煉或插卡（[§5.39](#539-誰還要這件東西)）。寫的是藥草時，會掉它的草也會去打（[§5.3](#53-controlmonstersyaml--怪物策略與優先順序取代-mon_controlpriority)）。商店買得到的藥水例外，需要時照喝。寫好幾樣時全部湊齊才停 |
| `goal.zeny`、`goal.stock` 的進度 | 沒有別的事要做時，畫面和遊戲裡面板的「進度」那一列會寫，例如「Zeny 23,000／1,000,000」 |
| `mount_and_mech.dismount_cash_halter_in_combat` | 會再用一次背包裡的坐騎用韁繩（12622），要給使用物品的權限 `act.item` |
| `mount_and_mech.warg_policy: dismount_for_bow_skills` | 會再放一次騎狼術下狼，要給施放技能的權限 `act.skill` |
| `mount_and_mech.pause_heat_skills_when_overheated` | 預設 `false`。機甲挨打才會加熱，自己出招不會，通常不必開 |
| `mount_and_mech.auto_repair_below` | 背包要有修復工具組，以及對應等級的補血丹：Lv1～2 用 A，Lv3～4 用 B，Lv5 用 C |
| 坐騎、機甲與獵鷹（不用設定） | 沒有的時候會自己去跟管理兵租：騎士、十字軍的騎兵修練（64）點到 5，或打算用騎乘才能放的招式時租大嘴鳥（2,500／3,500 Zeny）；三轉以後換成飛龍、獅鷲獸或魔導戰甲（免費）；獵人系學了獵鷹的招式就去毀葛（hugel）租獵鷹（2,500 Zeny，要新版客戶端）。身上可用的錢不到租金兩倍時不去，被拒絕後 30 分鐘內不再問 |
| `timeouts.yaml` 的 `wait_loot_after_kill_sec` | 打倒後最多等幾秒看有沒有掉落物。東西一出現就去撿，不會等滿 |
| `companions.homunculus.rest_hp_below` | 生命體 HP 還有 80% 以上才放得出安息，所以要寫比 80% 高 |
| `companions.fight_along` | 要不要指揮生命體和傭兵跟你打同一隻。沒寫的話，餵食或 `rest_hp_below` 有開時才指揮 |
| `companions` 的 `sync_ignore_monsters` | 夥伴正在打禁打的怪時，叫牠改打你的目標。不指揮夥伴時沒有用 |
| `monsters.yaml` 的 `threat_weight` | 用來判斷是不是被圍毆。正在打你的怪，權重高的也會先打，最多加 30 分；沒有在打你的，看 `priority_order`、距離和剩多少血 |

### 5.11 `build`：職業流派

```yaml
build: 自動        # 或流派的名字，例如 獵鷹
```

照流派把素質點和技能點花掉，不用自己寫 `growth_plan`。

- `自動` 用目前職業的第一個流派。寫名字時，那個職業沒有這個流派就用第一個；`job_change` 最後那個職業沒有這個流派時，載入會提醒。名字寫錯，存檔時會列出有哪些可以寫。
- 轉職後換成新職業的流派。初心者有寫 `job_change` 時，直接照要轉的職業點，因為點掉的點數收不回來。
- `growth_plan` 裡自己寫的優先：只寫了素質，技能就還是照流派。
- 已經點掉的不會洗，從現在的樣子接著點。目前學不到的技能先跳過，不會卡住後面的。
- 素質和特性一次最多加 20 點。剩很多點（素質 60、特性 7、技能 5 以上）時先點完再出門，在路上被打也會繼續點，不等安全。
- 轉職要求技能點歸零。流派用不到的點數會在轉職前花掉，優先補已經學過的技能；自己寫了 `skill_targets` 時不會替你花。
- 整行不寫就不會自動點。剩很多點（素質 30、技能 2 以上）又沒有 `growth_plan` 時，紀錄會提醒一次。`deny` 寫了「分配素質點數」「分配技能點數」的不提醒。
- 每個職業有哪些流派、點到多少，看 `範本/職業流派.txt`。想改其中幾行，寫在 `styles` 的 `points`（[§5.36](#536-styles各流派的地圖怪配點和裝備)）。

資料在 `ro_agent/builds/*.yaml`，每一筆都附來源網址，整理成表在 [504](../../5-research/504-builds-by-job.md)；`values: inferred` 是沒找到現成攻略、照傷害公式推估的，清單裡也會寫明。改完執行 `python tools/datagen/build_agent_builds.py --rathena upstream/rathena --tables build`，它會檢查職業、技能等級、前置技能和點數上限，沒有錯才寫出 `presets/builds.json`、504 的表和測試用的規則檔。

### 5.12 `route`：練功路線

想換掉其中幾張地圖，其他照路線走，寫在 `styles` 的 `maps`（[§5.36](#536-styles各流派的地圖怪配點和裝備)）。

```yaml
plans:
  全自動:
    route: 自動
    build: 自動
```

寫了 `route` 就不用自己選地圖。進遊戲後看職業、流派和 Base 等級決定去哪裡練，等級到了就先回城整補，再換到下一張地圖。

程式分成內外兩圈：

- **內圈**是一張地圖上的循環：買東西、出門、打怪、撿、回城、存倉、賣，再從頭來。只有一張地圖也能一直跑（`behavior/town/trip.py`）。
- **外圈**只決定下一張地圖，每趟只問一次：一到補給的城、還沒開始存倉和買東西的時候（`behavior/routes.py` 的 `on_arrival`）；那時候還不能決定的，出門前再問（`next_ground`）。在野外升級或可以轉職，只會讓它「想回城一趟」，要等沒怪在打、東西撿完才走。

回不了城的時候不換地圖，留在原地繼續打。以前升級當下就換設定，回城的路又斷掉時，模擬裡打倒 2 隻就永遠停住；只跑一張地圖的方案在同樣情況下打倒 303 隻。

| 寫法 | 走哪一條 |
| --- | --- |
| `自動` | 單人路線。有符合目前流派（§5.11）的就用那一條，沒有就用同職業不分流派的 |
| `組隊` | 先走單人路線，Base 20 級起改走組隊路線。只有劍士系和商人系有組隊路線，由他們帶隊；其他職業照走單人路線 |
| `單地圖練功`、`單地圖打寶`，或 `{ map: 地圖, aim: 練功 }` | 只待在一張地圖，見 [§5.18](#518-route-寫地圖單張地圖練功和打寶) |
| 路線的名字，例如 `弓箭單人練功` | 指定那一條 |
| 地圖代號或名字，或好幾張地圖的清單 | 只在寫的地圖練，見 [§5.18](#518-route-寫地圖單張地圖練功和打寶) |
| MVP 的名字，例如 `獸人英雄` | 等級還不夠時照單人路線練，到了就去那隻王的地圖。打法沿用原本的路線 |

每一段會帶來這些設定，方案裡自己寫的優先：

- 地圖和巡邏路點、要打的怪和不打的怪。沒列到的怪被打才還手，看到不打的王就瞬移離開。
- 職業打法（`includes`）、彈藥、補給的城（全部是普隆德拉），以及 §5.13 的自動選藥水。
- 那張地圖掉的普通材料回城就賣掉（§5.18 的「賣什麼」）。
- 免費傳送師 `server_features.tw_warper`。每張練功圖都是南門免費傳送師到得了的。
- 打王的那一段另外引入 `encounters/` 的規則，並關掉 `teleport_auto`，不然王叫出小怪時會一直飛走。

其他規則：

- `route` 不能和 `lock_map` 的 `map` 一起寫。`lock_map` 的其他欄位可以寫。
- 跟著隊長的人（`party_follow` 開著）也可以寫 `route`，只取打法和補給，地圖看隊長。
- 死一次就退回前一段，升 1 級後再回來；同一段再死，要升 2 級、3 級才回來，最多 3 級。轉生後等級重來，這些紀錄也一起清掉。Base 滿級後不會再升級，改成過 `try_again_min` 分鐘就再去。只算死在練功地圖上，或辦完事出發去那裡的路上；死在城裡、任務地圖、委託地圖和回城的路上都不算。最前面一段也會死時，退到南門外的新手區。到了獵場 4 分鐘內就把藥水喝光，同一級發生兩次，也照樣退一段。
- 身上沒有蝴蝶翅膀、也買不起時，先在離城近的地方賺（40 級以前在新手區）。單靠走路回不了普隆德拉、或要走超過 8 個傳點的地圖列在 `rules/tables/one_way.json`，沒有翅膀不會去。等級夠換地圖了，也先留在原地，等戰利品夠換一支翅膀才走。沒有翅膀又在外地時，如果繞去免費傳送師比直接走近，就先走去找他。
- 回城依序用翅膀、免費傳送、付費卡普拉、走路。都不行、人又在夢羅克一帶時，改用路線 `夢羅克賺旅費`，賺到能回去再換回來。在其他回不來的地圖（例如 iz_dun00）只能原地繼續打。有人要收錢才放行的地方只有盧恩騎士的大廳（600 Zeny）：這筆錢不看 `min_zeny_reserve`，但 `spending` 或 `goal.max_zeny_spent` 剩下的不夠時不會付，人會留在裡面，並寫出還剩多少可以花。
- 每一段會變成一個自己的方案，紀錄裡的名稱像 `全自動＠弓箭單人練功6`、`全自動＠弓箭單人練功＋獸人英雄`。遊戲內面板和 F5 的方案清單只列原本的方案，不管走到哪一段都標 `全自動`。
- 找不到適合的路線時停在 `no_training_map`（[263 §16.2](263-client-agent.md)）。

2026-12-26 有單人路線 59 條、組隊路線 2 條、王 17 隻。每個職業的每個流派都有路可走，內容列在 `範本/練功路線.txt`。

**資料從哪裡來。** 路線寫在 `ro_agent/routes/*.yaml`，王寫在 `bosses.yaml`。改完執行：

```bash
python tools/datagen/build_agent_routes.py --rathena upstream/rathena --tables dist/data/tables
```

它會用 rAthena 的資料檢查：要打的怪真的在那張圖、那張圖上的王都有交代、免費傳送師到得了、下來的地方走得到半張以上的地圖（王的地圖除外）、城裡買得到彈藥，並算出走得到的巡邏路點。有一項不對就不寫檔。`bosses.yaml` 有 28 隻王，只有附 `encounter` 的 17 隻會變成路線。

**可信程度。** 單人和組隊共 546 段，其中 91 段參考過玩家攻略，其他 455 段（`values: calculated`）只依伺服器資料估算。每秒傷害、裝備和打王的建議等級都是推估。2026-12-26 實測過一部分地圖，並照結果改了路線（[grounds](../28-agent-testing/results/grounds.md)、[grounds2](../28-agent-testing/results/grounds2.md)），沒有每張都測；MVP 的腳本一隻都沒有用這個方式打過。150 級以後單人在 1 倍經驗下要幾百到幾千小時，不要期待跑完。其他限制見 [263 §16.3](263-client-agent.md#163-已知限制)。

### 5.13 補血藥水：自動選哪種、買幾瓶

```yaml
items:
  potions: { enabled: true, weight_pct: 35, zeny_pct: 50 }
```

`設定.yaml` 的方案和有寫 `route` 的方案預設開啟。到商店時才算要買哪種、買幾瓶，比的是每瓶對這個角色的回血量、重量和價錢。計算在 `ro_agent/src/ro_agent/rules/potions.py`。

| 考慮的事 | 怎麼算 |
| --- | --- |
| 回血量 | 紅、赤、黃、白色藥水，三種高級藥水（Base 60 起），貓薄荷果實、蝦子和麵包，取平均值，每點 VIT 多 2%、每級快速回復多 10%。超過最大 HP 一半的部分當作浪費 |
| 帶多少 | 目標是撐 45 分鐘，見 §5.20；還沒量到用量時是 12 次最大 HP，而且最多占負重上限的 20%。量到之後最多占 `weight_pct`，一趟最多花掉可用 Zeny 的 `zeny_pct`，但 500 Zeny 以內不受這個比例限制。背包快滿時至少留 2.5 次的份，重量最多到 `return_weight_pct` 減 5 |
| 價錢 | 錢少就買便宜的，錢多才買輕的。一次最多買兩種 |
| 太弱的 | 一瓶補不到最大 HP 3% 的不買，貓薄荷、蝦子和麵包是 5%。買不起別的，或量到的用量不大（一秒一瓶補得到用量的 6 倍）時例外 |
| 輕鬆的地圖 | 量到用量後，一秒吃一個貓薄荷果實就補得到用量的 1.5 倍時，以它為主，再帶 3 次最大 HP 的強力藥水。它每點 HP 的價錢和赤色藥水差不多，幾乎沒有重量 |
| 先喝哪種 | 照 `recovery_items`。內建的規則多看一件事：HP 還有 35% 以上，身上又有每點 HP 便宜三分之一以上、補得比掉的快的，就先喝那一種。任務王、試煉和打王的方案不看 |
| 身上已經有的 | 算在內。超過負重份額的先存進倉庫，從最不划算的存起 |

- 剩下的藥水補不到 1.5 倍最大 HP，或不到上次出發時的四分之一，就回城買。能買的還補不到半條 HP，或沒有寫 `route: 自動` 這類路線、買了又撐不到 6 分鐘，就不專程回去。
- 自己在 `items.each` 或 `supplies` 寫了某種補血藥水的 `buy_to`，就完全照自己寫的買，不自動選。
- `recovery_items` 沒有列出的藥水不會買，買了也不會喝。
- 要有 `home` 才知道價錢（`route` 會帶來）。沒有價錢就不買。
- SP 藥水和加速藥水另外算，見下面的 `boosts`。
- 初學者專用藥水、三種纖細藥水、紅黃白色藥草、西納雷和蘆薈葉子商店沒有賣，撿到或任務送的會照 HP 門檻用掉。轉職任務要交的不會吃。
- 蘋果、肉、牛奶、草莓這些撿到的食物另外算，見 [§5.25](#525-撿到的食物先吃)。

**戰鬥用的藥水：`boosts`。** `設定.yaml` 的方案預設開啟，寫 `boosts: { enabled: false }` 就不買不喝。要有 `home` 才知道哪裡有賣。

```yaml
items:
  boosts:
    enabled: true
    zeny_pct: 5
    speed: ["菠色克藥水 #657", "覺醒藥水 #656", "集中藥水 #645"]   # 買哪幾種，最想喝的寫前面
    carry: 2            # 加速藥水帶幾瓶
    syrups: 10          # 只靠法術的職業，藍色糖漿最多帶幾瓶
    syrups_by_hand: 5   # 也會普攻的職業，藍色糖漿最多帶幾瓶
    foe_sp_below: 60%   # 打任務指定的怪時，SP 低於這個值就喝糖漿
    foe_syrups: 9       # 去打那隻怪的路上至少留幾瓶
```

| 藥水 | 誰會買、會喝 | 效果 | 店價 |
| --- | --- | --- | --- |
| 集中藥水 #645 | 會普攻的所有職業 | 攻速加 10%，30 分鐘 | 1,200 |
| 覺醒藥水 #656 | Base 40，祭司、服事、詩人、舞孃除外 | 攻速加 15%，30 分鐘 | 2,200 |
| 菠色克藥水 #657 | Base 85，劍士、法師、商人三系和流氓、跆拳、槍手等 | 攻速加 20%，30 分鐘 | 4,500 |
| 藍色糖漿 #11624 | Base 60，打怪會用到耗 SP 技能的職業 | 補 180 SP | 7,000 |

- 加速藥水買 `speed` 裡排最前面、喝得了的那一種，帶 `carry` 瓶。一趟最多花掉可用 Zeny 的 `zeny_pct`，買不起就退一級，都買不起就不買。
- 藍色糖漿最多帶幾瓶，看打怪的方式：只靠法術的職業（`basic_attack_fallback: false`）是 `syrups`，也會普攻的是 `syrups_by_hand`。會普攻的先買加速藥水，`zeny_pct` 剩下的錢才買糖漿。帶 2 瓶覺醒藥水的角色，身上要有 228,000 Zeny 左右才買得到第一瓶（預設 5%），錢不多的不會買。
- 會普攻的職業只在有目標或被打時喝糖漿，SP 低於 20% 才喝，走路和回城不喝。只靠法術的職業隨時會喝，因為沒有 SP 就打不了怪。自己在 `auto_use` 或 `recovery_items` 寫的行，照寫的喝。
- 有目標或被打時，身上沒有同級或更好的加速效果才喝。走路和回城時不喝。想自己決定什麼時候喝，寫在 `auto_use`（[§5.26](#526-auto_use什麼時候用什麼)）。
- 連喝兩瓶都看不到效果，30 分鐘內不再喝，免得在規則不同的伺服器上浪費。
- 自己在 `items.each` 寫了某一種的數量，就照寫的買。
- 普隆德拉的加速藥水在 `prt_in 126 76`，藍色糖漿在 `prt_in 129 68`。依斯魯得沒有賣菠色克藥水。
- 職業和等級限制在 `rules/tables/boost.json`，由 `tools/datagen/build_agent_boosts.py` 從 rAthena 的物品表產生。

**技能要用掉的東西：`skill_items`。** `設定.yaml` 的方案預設開啟，寫 `skill_items: { enabled: false }` 就不買。

```yaml
items:
  skill_items: { enabled: true, zeny_pct: 15 }
```

- 只買方案裡有寫、已經學會的技能要用的，例如石頭、符咒、特製合金陷阱、藍色魔力礦石、機甲的燃料，而且 `home` 那個城要有賣。
- 一趟最多花掉可用 Zeny 的 `zeny_pct`，每種最多帶夠放 `casts` 次（預設 200）。只有 Buff 會用到的東西最多帶 30 次的份，例如戰牧放暗之障壁的藍色魔力礦石。
- 用完不會專程回城，那一招先跳過，下次回城再補。
- 自己在 `items.each` 寫了數量的，照寫的買。

**先喝水，不坐著等。** `sit_auto.only_when_needed: true` 是隨附設定的預設：HP 低就喝水，沒水就回城買。買不起時繼續打，低於 `hp_enter` 才坐下。復活後身上沒水，也是先去商店再出發。SP 低於 `sp_enter` 時，會普攻的職業繼續打，靠法術打怪（不用普攻，或學會了 `combat.sit_for_skills` 的招式）和靠自己補血的職業才坐下。`instead_of_items: true` 時這一項沒有作用。

**一家買不齊就去下一家。** 寫 `home` 時，`town_service.shop_npc` 填賣得最齊的那家，`more_shops` 依序填賣其他缺項的，`goods` 記每家賣什麼、賣多少。知道那家沒有要買的東西就不去。這三欄都可以自己寫，通常不用。例如普隆德拉的高級藥水在 `prt_in 129 68`。

**先選選單才開店的，位置後面多寫一個數字，**是要選第幾項。箭、子彈、苦無這些彈藥商都是這樣：`prt_in 162 135 1` 是箭矢商人的第一項「購買箭矢」。這種店只能買，不能賣。

**只差錢的時候去哪裡。**`routes/` 裡 key 是 `earner…`、`saver…` 的路線都是賺錢的地圖，不會因為等級被選到。`behavior/earning.py` 用角色現在的素質和裝備算每張一小時淨賺多少，花費算兩倍，一小時會死超過 0.5 次的先不選。和最好的差不到兩成五就算一樣好，每個角色用名字固定挑一張，人才會分散。打滿 4 分鐘、殺到的不到估計的三成，這張就先放 30 分鐘，換下一張。這三個數字是 `when_poor` 的 `watch_min`、`few_kills_pct`、`empty_rest_min`，只管自動選的賺錢地圖；自己指定的地圖怎麼離開看 `leave_map`。還讀不到素質時照舊：100 級以前先去斐揚洞穴，之後先去克魔海邊。要加一張圖，在 `routes/earners.yaml` 加一段就好。公式見 [152](../../1-guide/15-agent-routes/152-map-yields.md)。

**單人路線會瞬移找怪。**角色會瞬間移動時（學的，或裝備給的），3 秒沒看到怪就飛到別處。不會的用蒼蠅翅膀，但一個要 250 Zeny，所以走路找怪花的時間比這個值錢時才飛：用最近每分鐘撿到的東西換算，最久走 20 秒（`longest_walk_sec`），還沒量到時是 8 秒。身上有 50 萬 Zeny 以上（`no_saving_above`），或自己寫了 `after_sec`，就照秒數飛。剩 10 個時留著逃命，改用走的巡邏，下次回城再補到 60 個，最多花身上四分之一的錢。`ro_server` 的瞬間移動不用 SP，這時 `keep_sp` 不算數。不要的話在方案寫 `teleport_search: { enabled: false }`。

**路線會挑屬性箭。** 弓的路線依每一段要打的怪和 `attr_fix.yml` 的屬性倍率，選打完最快的那種箭，再帶一般箭矢備用（`tools/datagen/build_agent_routes.py`）。職業腳本自己單獨用時仍是銀箭矢優先。

### 5.14 鑑定裝備

```yaml
items:
  identify: { enabled: true, carry: 10, per_trip: 30 }
```

`設定.yaml` 的方案預設開啟，寫 `identify: { enabled: false }` 就不鑑定。單獨用 `control/items.yaml` 時預設關閉。要開 `town_service`。

| 欄位 | 作用 |
| --- | --- |
| `carry` | 身上備幾個放大鏡，用掉一半才補。一個 40 Zeny、重 5 |
| `per_trip` | 回城一趟最多鑑定幾件，連倉庫裡的一起算。沒做完的下一趟再做 |

回城後先鑑定，再存倉和賣東西。鑑定出來的裝備照 `"@equipment"` 和 `items.each` 處理，和本來就鑑定過的一樣。身上沒有放大鏡時，先去買再回來鑑定。倉庫裡沒鑑定的也會分批拿出來，一批拿多少看放大鏡、負重和空格，鑑定完再存回去或賣掉。倉庫每開一次都要付手續費，所以一趟最多分五批。

- 買放大鏡最多花掉可用 Zeny 的四分之一。買不起、商店沒賣，就跳過鑑定，照原本的方式存或賣。
- 有學鑑定技能（40）時用技能，不買放大鏡，也不等 SP 回復。新手放大鏡（12325）有就先用。
- 連續失敗三次，這一趟就不再鑑定。伺服器不給鑑定的那一件不會再試。
- 被中斷而留在畫面上的清單會自動關掉，因為開著時放不出技能。

### 5.15 箭筒

不用設定。箭筒和其他裝彈藥的盒子共 49 種，列在 `ro_agent/src/ro_agent/rules/tables/quiver.json`，由 `tools/datagen/build_agent_quivers.py` 從 rAthena 的物品資料產生。

- 正在用的彈藥剩不到 100 個，就從背包打開一筒；完全沒有時先開再裝上。開了會超過負重 90%，或背包沒有空格時不開。
- 箭筒裡的彈藥也算數：`min`、`keep`、`buy_to` 都把它算進去，背包還有箭筒就不會為了箭回城。
- 倉庫有箭筒時先領箭筒，不夠的才領散箭或去買。
- 方案有用到的彈藥，它的箭筒留在身上，不存也不賣。沒有用到的存進倉庫。
- 連續三次打不開的，下次回城前不算彈藥，這樣才會去買箭。

**不會拿散箭去換箭筒。** 箭矢商人選單的「兌換箭筒」在 Renewal 是以物易物的商店（`upstream/rathena/npc/re/merchants/Extended_Ammunition.txt`、`upstream/rathena/npc/re/merchants/barters/Extended_Ammunition.yml`），500 枝箭換一筒，不收錢。外掛介面還沒有這種視窗，要另外加動作和對帳。一筒重 25，500 枝散箭重 50，帶 1500 枝也只省 75，約是負重上限 3000 的 2.5%，所以先不做。

### 5.16 弓手的弓和其他職業的武器

不用設定。弓手和獵人這一系（含進階、養子和三轉以後）手上沒有弓就不能射箭，所以沒寫 `equip_rules` 的右手武器時，ro-agent 會把背包裡攻擊力最高、職業和等級都能拿的那把弓裝上。壞掉和沒鑑定的不算。沒寫 `combat.auto_ammo`、沒選練功路線，身上也沒裝箭時不裝弓，因為有弓沒有箭不能打。手上已經有弓時，要不要換成更好的看 §5.19。身上連一把弓都沒有時會去買，價錢受 `goal.max_zeny_spent`、`town_service.min_zeny_reserve` 和 `spending` 限制；`goal.zeny` 達到後只花多出來的部分，不夠時最多動用一把普通弓的錢。

- 比手上那把好的弓不賣，會存倉。`job_change` 後面還有獵人時，獵人才能拿的弓在轉職前就開始留。
- `items.each` 或 `sell_whitelist` 指名要賣的弓照樣賣。
- 哪把弓給誰用、攻擊力多少，列在 `ro_agent/src/ro_agent/rules/tables/bow.json`，由 `tools/datagen/build_agent_bows.py` 從 rAthena 的物品資料產生。

**其他職業的武器。** 右手空著時，ro-agent 會把背包裡職業和等級都能拿、攻擊力（含魔法攻擊力）最高的武器裝上；背包裡那把最好的也不賣，等級還不夠時一樣留著。穿著盾牌時先挑單手武器。手上已經有武器時看 §5.19，寫了 `equip_rules` 右手武器時照你寫的。

- 跆拳和拳聖用腳打，不會自動拿武器。榴彈發射器的彈藥和其他槍不同，不會自動裝。
- 只限進階、三轉或四轉才能拿的武器不算在內，要換請寫 `equip_rules`。
- 對照表是 `ro_agent/src/ro_agent/rules/tables/weapon.json`，由 `tools/datagen/build_agent_weapons.py` 產生。

### 5.17 `party`：自動組隊

幾個角色各開一個遊戲和一個 ro-agent，一轉前各練各的，一轉後自己組成一隊，集合後一起練功。每個角色都寫同一段，誰是隊長、誰是隊員由角色名稱決定。

六個角色的完整寫法：

```yaml
party: { name: 小隊, leader: 劍客, members: [小法, 小弓, 小服, 小商, 小賊] }
mode: active
build: 自動
safety: { keep_going: true }

plans:
  劍客: { character: { name: 劍客, create_if_missing: true }, job_change: [{ to: 劍士 }] }
  小法: { character: { name: 小法, create_if_missing: true }, job_change: [{ to: 魔法師 }] }
  小弓: { character: { name: 小弓, create_if_missing: true }, job_change: [{ to: 弓箭手 }] }
  小服: { character: { name: 小服, create_if_missing: true }, job_change: [{ to: 服事 }] }
  小商: { character: { name: 小商, create_if_missing: true }, job_change: [{ to: 商人 }] }
  小賊: { character: { name: 小賊, create_if_missing: true }, job_change: [{ to: 盜賊 }] }
```

每個角色一個檔也可以：範本「自動組隊」複製幾份，`party` 那段照抄，只改角色名稱和職業。

六個角色要在六個帳號裡，每個方案再各自加上 `account`（§5.6）。

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `name` | 必填 | 隊伍名稱，最多 7 個中文字，整個伺服器不能重複 |
| `leader` | 必填 | 隊長的角色名稱。建議用劍士系，他們有組隊路線 |
| `members` | 必填 | 其他隊員的角色名稱，1 到 11 個。一隊最多 12 人，不會自己分組；人更多就寫兩個 `party`，隊伍名稱、隊長和隊員都不同（[12b §7](../../1-guide/12-agent-leveling/12b-party.md)） |
| `start` | `first_job` | 什麼時候開始組隊。`first_job` 是一轉之後，也可以寫 Base 等級，例如 `20` |
| `place` | 空的 | 集合的座標 `[X, Y]`。沒寫時，普隆德拉在南門內的 156, 40，其他城在倉庫 NPC 旁邊 |
| `wait_min` | `5` | 集合時隊長最多等幾分鐘，1 到 60 |
| `share_items` | `true` | 撿到的東西輪流分給同一張地圖上的隊員。`false`＝誰撿到就是誰的 |
| `home_together` | `true` | 有隊員回城，隊長就帶大家一起回去補給。`false`＝那個人自己補完再跟上，其他人繼續練 |
| `wait_for_member_sec` | `45` | 在野外，隊長最多等一個隊員幾秒。還在路上的等兩倍 |
| `hurt_pct` | `35` | 隊員 HP 低於百分之幾，隊長就停下來等。0＝不等 |
| `alone_min` | `10` | 沒有人來集合時，自己先練幾分鐘再等 |
| `wait_for_healer_sec` | `25` | 倒下時附近有補師，躺著等幾秒讓他用復活術 |
| `behind_cells`、`no_kill_sec` | `15`、`75` | 〔微調〕落後超過幾格要等；整隊打了幾秒，沒有得到經驗也沒有打倒怪，就換地圖 |

下面各段寫的秒數、分鐘數和百分比，都是這張表的預設值。

`route` 不用寫，會當成 `自動`。`party_follow` 不能一起開，跟隨隊長由這裡處理。`party` 寫在最外層、有個方案要自己練時，在那個方案寫 `party: null`，就能照常寫 `route` 或 `lock_map.map`。

**組隊。** 隊長可以組隊後建立隊伍，把經驗值改成平均分配，再邀請還沒入隊的人。沒上線或拒絕的人，每分鐘再邀一次。隊員只接受 `name` 這個隊伍的邀請，別的都婉拒；還沒到 `start` 時也會婉拒。已經在別的隊伍裡的角色不會自己退出，要玩家先離開那個隊伍。建立隊伍要基本技能 7 級；加入隊伍沒有等級限制（rAthena 的 `map/clif.cpp`、`map/party.cpp`）。

遊戲的邀請只附隊伍名稱，看不出是誰邀的，所以隊名不要取得太普通。**等級差超過 15 級。** 伺服器會關掉平均分配，之後不會自己打開。隊長看到等級又合了就重新設定。差太多的時候，留下來的是「包含隊長、人數最多、差距在 15 級內」的那一組，其他人離隊自己練，等級接近隊長再接受邀請。離隊要新版遊戲（`party_leave`）；舊版沒有這個動作，全隊會先各練各的，差距縮到 12 級以內再一起出發。

**東西怎麼分。** 新版遊戲可以設定物品分配（`party_share` 的 `items`）。輪流分的時候，伺服器把撿到的東西隨機給同一張地圖上的一個隊員，不撿東西的補師也有收入買藥。舊版只能設經驗。ro-agent 還不會交易，隊員之間不能直接給錢或給裝備。

**分工。** 照職業決定，方案裡自己寫的優先：

| 角色 | 做什麼 |
| --- | --- |
| 隊長 | 選地圖、帶路、開怪。在普隆德拉補給 |
| 服事系 | 跟著隊長，補血、上輔助、復活，不撿東西。打法是 `jobs/cardinal_party.yaml`，自動帶 10 個藍色魔力礦石。全隊 HP 都在七成以上、沒有怪打他時，隊友正在打的怪他也各打一下，因為每多一個人打過，經驗多 25%，補血則沒有經驗 |
| 吟遊詩人、舞孃系 | 跟著隊長，唱歌跳舞，再打隊長的怪。打法是 `jobs/song_support.yaml` |
| 其他職業 | 跟著隊長，打隊長正在打的怪。有怪在打補師就先打那隻 |

隊長看到怪去打別的隊員，會先把那隻搶過來。`build: 自動` 時，服事系和詩人、舞孃系照「輔助」流派配點；`job_change` 的終點是武道家這種不補血的職業就不改。

組隊時全隊都不用瞬間移動和蒼蠅翅膀。倒下時旁邊 18 格內有活著的祭司，先等 25 秒復活，沒等到才回存檔點。

**集合和選地圖。** 隊長人在城裡就表示要集合。隊員看到隊長回城，也跟著回城補給，再到集合點等。隊長等在線上的人都到了才出發，最多等 `wait_min` 分鐘。沒到的人之後自己跟上，在他重新和隊長一起練功之前，下次集合不再等他。

地圖用全隊最低的 Base 等級去找，在補給完、出發前選。全隊都升到下一段時，隊長在沒有怪的時候帶大家回城換地圖。Base 20 前用隊長職業的單人路線，之後用組隊路線（§5.12）。隊長倒下一次，或隊員合計倒下兩次，下次集合就換前一段比較簡單的地圖，等最低的那個人升級後再回來。隊長一直被打、75 秒內經驗值完全沒動時，也會馬上帶大家回城換地圖。

**在野外。** 隊員落後太遠、倒下、坐著或受重傷時，隊長會停下來等，每個人最多等 45 秒；剛出發還在路上的等 90 秒，入口要先聽故事的地圖等 5 分鐘。有怪在打隊長時不等，先打完。隊員一個人回到練功地圖，離隊長 30 格以上時在原地等 60 秒，隊長走過去接。

**倒下。** 會復活術的隊員在 25 秒內走到倒下的人旁邊，等復活術可以再放，這段時間不跟隊長走。復活在城裡的人，背包裡每種藥水多於 5 瓶就直接喝，不等自然回血。

**有守門人的地圖。** 每個角色要各自跟 NPC 講完才能進去。隊長還在講的時候，隊員就去講自己的，不等隊長先進去。隊長站在通往練功地圖的路上不算走丟。

**一起回城。** 任何一個人回城補給，或倒下後回到存檔點，隊長就帶全隊回去，補完再集合。出發不到 3 分鐘就回城的人例外，由他自己補完追上來。

**不會卡住。** 每一種等待都有時限：

- 沒有人來集合，隊長先自己練 10 分鐘。
- 隊長一直待在城裡，隊員等 `wait_min` 再加 10 分鐘，然後自己練 10 分鐘。
- 隊長離線超過 1 分鐘，隊員各練各的，等他回來再集合。
- 隊長在不是練功地圖的地方超過 90 秒，多半是去轉職，隊員先自己練。隊員去轉職時，隊長集合只多等他 20 秒，辦完自己跟上。
- 程式暫停的時間不算在內。按繼續以後，等人和「75 秒沒有經驗值」都從頭數。
- 等人的時候會順便把素質和技能點掉。
- 不在名單裡的角色照自己的路線練。

程式只看隊伍名單、位置和 HP 做決定，不發也不看聊天。相關程式在 `ro_agent/src/ro_agent/behavior/company.py`，權限是 `act.party`（[266 §15](266-plugin-ipc-protocol.md#15-動作種類v10-定稿)）。模擬遊戲和本機測試伺服器都跑過，哪些項目實測過見[組隊紀錄](../28-agent-testing/results/party.md)。

---

### 5.18 `route` 寫地圖：單張地圖練功和打寶

`route: 自動` 會照等級一路換地圖。只想待在一張地圖練功、打寶，有兩種寫法。

**寫目的，地圖讓它挑，或自己指定（`config/one_map.py`）：**

```yaml
plans:
  練等:
    route: 單地圖練功                        # 自己挑現在經驗最多、又打得過的一張
  賺錢:
    route: 單地圖打寶                        # 自己挑現在淨賺最多的一張
  守著腐屍:
    route: { map: pay_dun00, aim: 打寶 }     # 就是這一張，哪裡都不去。aim 可以寫 練功（預設）或 打寶
```

| | `單地圖練功` | `單地圖打寶` | `{ map: 地圖, aim: … }` |
| --- | --- | --- | --- |
| 地圖 | 自己挑一張，每個等級都有（`presets/one_map.json`） | 同左 | 你寫的那一張，1 級到滿級都是 |
| 什麼時候換 | 等級過了才換下一張。倒下（`leave_map.deaths`）、虧錢或藥水一下就喝光，退回前一張 | 同左；在那裡 15 分鐘後還在虧錢就算 | 不換。虧錢只提醒 |
| 一直倒下 | 一路退到新手區 | 同左 | 一小時內倒下 `leave_map.deaths_on_my_map` 次，就停在 `cannot_stay`（[263 §16.2](263-client-agent.md)）。寫 0 就一直試 |
| 任務 | 不接討伐和伊甸園的任務；有寫 `job_change` 還是會去轉職 | 都不接，也不轉職 | 照 `aim` |
| 撿到的東西 | 和平常一樣 | 該留的照分類存倉（[§5.23](#523-itemseach-的分類哪些存哪些賣)），其他的都賣。等於多寫一行 `"@others": sell` | 照 `aim` |
| 找怪 | 瞬移找怪 | 用走的，省蒼蠅翅膀的錢 | 照 `aim` |

三種的補給、出城、回城都一樣：固定在普隆德拉存倉、賣東西、補貨，再找免費傳送師出去。打法和彈藥照職業的單人路線。方案裡自己寫的優先，例如想順路接任務就寫 `exp_quests: true`。只有兩種情況會暫時離開：被困在回不了城的地方，先去賺一支翅膀的錢；`單地圖練功`、`單地圖打寶` 沒錢買箭和藥水，或 `單地圖練功` 等級到了、只差轉職的錢，先去 `route: 自動` 的存錢地圖。

每種打法、每個等級挑哪一張，寫在 `presets/one_map.json`，由 `tools/datagen/build_agent_one_map.py` 產生：

- 起點是走過、量過的地圖。練功用職業自己的單人路線；打寶用[打寶方案實測](../28-agent-testing/results/farm-plans.md)的幾張，用打的和用魔法的 100 級才去海獺，用射的 75 級就去。
- 再用 `rules/grounds.py` 估每張地圖一小時的經驗、Zeny 和會倒下幾次（[152](../../1-guide/15-agent-routes/152-map-yields.md)）。走過的地圖只有在一小時估計倒下超過 2 次、會虧錢，或賺不到最好那張的 35% 時才換掉。估算差個三成很正常，海伊洛別墅還高估過三倍，所以不是哪張分數高就換哪張。
- 換上的地圖要一小時估計倒下不到 1 次、傳送師放下來的地方走得到一半以上，而且往後 30 級加起來最好。
- 不到 10 級就要換掉的地圖不去，留在前一張。下一張走過的地圖要是賺不到現在這張的 60%，也留著不換。

玩的時候還會照角色真正的 HP 和防禦再估一次，太危險就先待在前一張（`leave_map.most_deaths_an_hour`，[§5.24](#524-門檻和次數一覽)）。自己指定的地圖不看這個。

**只寫地圖：**

```yaml
plans:
  青蛇:
    route: pay_fild02            # 一直在這裡，幾級都不換
  自己排:
    route: [pay_fild02, mjolnir_08, yuno_fild07]    # 由低到高
  自己訂等級:
    route:
      - { map: pay_fild02, levels: [12, 28] }
      - { map: mjolnir_08, levels: [45, 70] }
```

每張地圖都是同一個循環：出城、打怪、撿東西、回城存倉、賣東西、補貨，再出城。清單只決定下一趟去哪一張，而且只在回城辦完事時換。

- 地圖可以寫代號、腳本的名字（`斐揚青蛇`）或地圖名稱。好幾張地圖同名時，會列出代號要你選。
- 每一張從它的等級開始，待到下一張開始為止，中間不會有沒地圖可去的等級。第一張往下包到 1 級，最後一張沒有上限。沒寫 `levels` 就用建議的等級。`levels` 的第二個數字目前只檢查有沒有寫反。
- 順序寫反、同一張寫兩次、去不了的地圖，載入時會說是哪一行、要怎麼改。
- 打法、彈藥照職業的單人路線，所以同一個方案換職業也能用。弓的路線用那張地圖最快的屬性箭，再帶一般箭矢。
- 太難時和 §5.12 一樣退回前一張。沒有前一張，或只寫一張時（沒有 `aim`），會先去別的地方存錢，見下面的「賺不到錢就先離開」。
- `route` 的清單只能放地圖，不能放 `自動` 或路線的名字。

**寫好腳本的有 16 張。** 等級、怪、賣什麼都列在 `範本/練功路線.txt` 最下面。原始資料是 `ro_agent/maps/maps.yaml`。

| 地圖 | 名字 | 等級 | 用途 | 適合 |
| --- | --- | --- | --- | --- |
| `pay_fild02` | 斐揚青蛇 | 12–28 | 打寶 | 近戰、弓箭、魔法 |
| `pay_dun00` | 斐揚腐屍 | 16–36 | 卡片 | 近戰、弓箭、魔法 |
| `pay_fild07` | 斐揚大腳熊 | 22–36 | 練功 | 魔法 |
| `xmas_dun01` | 玩具工廠甜餅人 | 32–48 | 打寶 | 近戰 |
| `mjo_dun02` | 廢礦土撥鼠 | 38–52 | 練功 | 近戰 |
| `cmd_fild04` | 克魔海獺 | 45–62 | 打寶 | 弓箭、魔法 |
| `mjolnir_08` | 妙勒尼巨象甲蟲 | 50–66 | 練功 | 弓箭、魔法 |
| `mjolnir_03` | 妙勒尼黑蛇 | 62–78 | 練功 | 近戰 |
| `yuno_fild07` | 朱諾魔羌 | 76–92 | 練功 | 近戰、弓箭 |
| `ein_fild08` | 艾音金屬波利 | 78–94 | 練功 | 近戰 |
| `yuno_fild06` | 朱諾沙妖 | 78–98 | 打寶 | 近戰、魔法 |
| `yuno_fild02` | 朱諾沙妖哈比 | 90–175 | 打寶 | 近戰、魔法 |
| `mag_dun01` | 諾可羅德爆炎蝙蝠 | 95–116 | 練功 | 魔法 |
| `ve_fild03` | 菲音斯岩漿波利 | 100–118 | 練功 | 弓箭 |
| `ra_san04` | 拉赫埃奇歐 | 118–142 | 練功 | 近戰、弓箭 |
| `prt_prison` | 地下監獄塔皮 | 140–165 | 練功 | 弓箭、魔法 |

**補給一律在普隆德拉。** 南門的免費傳送師到得了每一張，藥水、箭、翅膀和裝備也都買得到。以前選離地圖最近的城，朱諾的地圖要從朱諾走 7 分鐘、穿過三張有怪的地圖；三個 82 級的角色帶的 189 到 392 瓶藥水，大半在這段路喝掉。想換城就在方案寫 `home`。

**賺不到錢就先離開。** `behavior/town/balance.py` 用商店的價錢記帳：撿到的東西算收入，喝掉的藥水、射掉的箭、用掉的翅膀算支出，路上的也算。

| 什麼時候離開 | 去哪裡 | 什麼時候回來 |
| --- | --- | --- |
| 照現在的虧法，錢 180 分鐘內會花完（`leave_map.money_lasts_min`）。前 10 分鐘還量不準，要打滿 1.5 分鐘、虧 3,000 Zeny 以上，而且剩下的錢撐不到 20 分鐘 | Base 45 到 99 到 `pay_dun00`，100 以上到 `cmd_fild04`（驅魔祭司到 `pay_dun01`，法師系一直是 `pay_dun00`），45 以下到 `prt_fild08`。在這些地圖 15 分鐘後還在虧，就換另一張 | 升三級，或過了四小時而且錢夠（`when_poor.until_zeny`）。同一張圖再失敗，下次多等四小時 |
| 藥水兩次都在幾分鐘內喝完 | 同上 | 同上 |
| 一小時內死三次 | 同上 | 同上 |

加速藥水和藍色糖漿的錢分攤到它有效的 30 分鐘，不會喝一瓶就算虧。換圖時會把量到的喝水速度歸零，不會照上一張圖的喝法去買藥水。

錢多的人不受第一項限制，所以想花錢換經驗還是可以待著。`route: 自動` 的路線虧錢時也直接去存錢的地圖。倒下一次則是退回前一張。

**沒有腳本的地圖也能寫。** 免費傳送師會去、又有一般怪的地圖還有 303 張。MVP 和小王看到就瞬移離開，其他的怪都打。等級取怪物平均等級減 5 到加 15。

**賣什麼。** 不賣掉落物就沒有錢買藥水和箭，所以每張地圖都帶一份清單（`presets/maps.json`）：

| 東西 | 回城時 |
| --- | --- |
| 那張地圖的怪會掉、商店肯收的普通材料 | 賣掉 |
| 腳本 `sell` 寫的東西，包括食物、寶石和原石，例如薑餅、土靈原石 | 賣掉 |
| 沒穿的一般裝備 | 鑑定後賣掉 |
| 卡片、金屬、礦石、放技能會用掉的東西、神秘箱子、天地樹果實 | 存倉 |
| 補血、補 SP 的食物 | 照 [§5.25](#525-撿到的食物先吃) 先吃，不吃的和吃不完的賣掉 |
| 上面兩項裡，屬於「存倉」分類的 | 存倉，存到夠用的數量後才賣（[§5.23](#523-itemseach-的分類哪些存哪些賣)） |
| 不是那張地圖掉的東西 | 照分類處理；不在任何分類裡的存倉 |

想改就在 `items.each` 寫，例如 `土靈原石: store`、`神之金屬原石: sell`，自己寫的優先。寫 `"@others": store` 時，地圖清單和隨附清單（傑勒比結晶、毛、三葉幸運草、樹根、昆蟲外殼）上的東西還是會賣；想連這些都留著，寫 `"@others": keep`，或自己寫 `sell_whitelist`。寫 `"@others": sell` 的話，背包裡原有的消耗品也可能一起賣掉。

**只寫 `lock_map` 也會用到這份資料。** 會加上要賣的東西、要躲的王和巡邏路點；自己寫了 `center`、`polygon` 或 `waypoints` 就用自己的。有引入 `encounters/` 的方案是去打王的，不會加上躲王的規則。

**資料怎麼做。** 改完 `maps.yaml` 執行下面的指令。怪不在那張圖、東西不會掉或商店不收、走得到的地方不到一半，都會說出來，不寫檔。

```bash
python tools/datagen/build_agent_maps.py --rathena upstream/rathena --tables dist/data/tables
```

**可信程度。** 等級、收入和經驗都是用 rAthena 的怪物數量、掉落率和商店價錢算的，除了下面的遇難船，一張都沒有實際打過。

**隔成一間一間的地圖。** 依斯魯得島 遇難船的 1 樓和 2 樓（`treasure_n1`、`treasure_n2`）隔成 11 間和 6 間，`ro_server` 上房間之間沒有傳點，只能用蒼蠅翅膀或瞬間移動換房間。`build_agent_maps.py` 遇到這種地圖，會在每一間各放巡邏路點，再把每一間的範圍寫進 `rules/tables/room.json`。巡邏只走自己這一間的路點（`behavior/movement.py` 的 `patrol`），一段時間沒有目標才飛（`teleport_search`）。免費傳送師去的 333 張圖裡，只有這兩張是這樣。以後伺服器補上傳點，重跑產生器就會恢復成一般的走法。

**隨附方案「採藥草」。** 到 `treasure_n2` 打藍草和白草，`goal.stock` 寫的藥草湊齊就回城存倉、停下：

```yaml
plans:
  採藥草:
    character: { name: 小鍊 }
    route: treasure_n2
    goal:
      stock: { 藍色藥草: 70, 白色藥草: 70 }
      then: ""                                # 想接著做藥水、練功，就寫另一個方案的名字
    monsters: { default_policy: retaliate }   # 別的怪不先動手
    items: { gear: { goals: false } }         # 不去拿裝備清單上的東西
    exp_quests: false
```

- `gear.goals` 不關的話，還沒有清單裝備的角色會先去上伊甸園的課。實測 40 級的鍊金術師先跑去打獸人嬰兒。
- 翅膀一小時大約 70 到 110 個，超過 `no_saving_above`（500,000 Zeny）的人會更多。身上的錢照這樣花撐不到三小時時，會和別的指定地圖一樣先去存錢的地圖。
- 一小時幾棵、幾個，見[採藥草實測](../28-agent-testing/results/herbs.md)；和別的地圖比，見 [12k §6.3](../../1-guide/12-agent-leveling/12k-crafting-npcs.md#63-藥草去哪裡拿)。

### 5.19 自動換裝和買裝

```yaml
items:
  gear: { enabled: true, zeny_pct: 50, per_trip: 1 }
```

`設定.yaml` 的方案預設開啟，寫 `gear: { enabled: false }` 就不換也不買。單獨用 `control/items.yaml` 時預設關閉。買裝要開 `town_service`，商店的位置由 `home` 填進 `town_service.gear_shops`。

| 欄位 | 作用 |
| --- | --- |
| `zeny_pct` | 買裝最多花掉多出來的錢的百分之幾。0 是只換撿到的，不買 |
| `per_trip` | 回城一趟最多買幾件，1 或 2 |
| `goals` | 預設開。照職業的裝備清單準備，見下面「照裝備清單」 |
| `goal_max_hours` | 預設 4。為了清單上的一件，最多打幾小時。0 是不專程去打 |
| `goal_max_hours_third` | 預設 80。Base 100 以後改用這個上限。1 倍倍率下三轉練一級要幾十到幾百小時，一把武器會用上幾十級 |
| `sell_eden_gear` | 預設開。不會再轉生的角色，把換下來的伊甸園裝備賣掉。寫 `false` 就都留在身上 |

**伊甸園的裝備。** 這些裝備不能存倉庫、不能交易，商店只給 0 Zeny。以前程式把 0 Zeny 當成「商店不收」，換下來的就一直堆在背包裡，實測有遊俠身上堆了 12 件。現在照職業決定：還會轉生的留著，轉生以後從初學者開始還要穿一次，課程也不會再給第二套；不會再轉生的（三轉以後，和沒有轉生的職業）就賣掉。身上穿著的不賣。精煉過的遊戲不讓賣，只能自己丟掉。這些裝備的重量是 0，賣掉是為了空出背包的格子。清單在 `ro_agent/src/ro_agent/rules/eden_gear.py`。

**劇情任務送的裝備。** 只送一次的裝備（例如龍族披風、洛基的圍巾、精靈翅膀、波利村的頭飾）不會自己賣掉。想賣就把名字寫進 `sell_whitelist`。清單在 `ro_agent/src/ro_agent/rules/story_gear.py`。

**照裝備清單。** 每個四轉職業有一份清單（`ro_agent/gear_goals/<職業>.yaml`，格式看[那邊的 README](../../../ro_agent/gear_goals/README.md)），寫好幾級要哪一件、怎麼拿。`job_change` 看得出要轉哪個四轉，而且那個職業有清單時才照做；沒有就只用下面「怎麼比」的規則。

- 清單上的那一件一定穿，不管數字比出來如何。還沒拿到以前，那個位置照平常的規則換。同一個位置的下一件等級到了以後，上一件就不再優先，撿到或買得到更好的會先換上，換到下一件拿到為止。等級快到的先存著。
- 拿的方法由上往下試，後面的如果快一倍以上就先用後面的。買東西的時間用「差多少錢 ÷ 一小時賺多少」算；打的時間用掉落率、伺服器倍率和一小時打幾隻算，打幾隻是照角色現在的攻擊力和那張圖的怪估的（[152](../../1-guide/15-agent-routes/152-map-yields.md)）。
- **買**：回城整補時順便買，家裡那座城有賣就在家裡買。別的城要便宜 3,000 Zeny 以上，或只有那裡賣，才坐免費傳送師去。清單上的東西不受 `zeny_pct` 限制，但先留下一輪補給和下一次轉職的錢。轉職的錢還沒存夠時，一件最多花掉手上的五分之一。轉生要的 1,288,000 Zeny 隨 Base 慢慢留，62 級時留四分之一左右，99 級才留全部。
- **打**：去那張圖打到掉為止。怪比自己高太多、一下打掉太多血（用 `exp_quests` 的 `levels_above`、`max_hit_pct`）、估計一小時會倒下的次數超過 `leave_map.most_deaths_an_hour`，或估起來超過 `goal_max_hours`（Base 100 以後是 `goal_max_hours_third`）都不去。倒下 3 次，或打滿時間還沒掉，就回去練功，升 5 級再試。
- **卡片也專程去打**：清單有些武器寫了卡片去哪裡打（`card_from`）。武器穿上、精煉好以後才去，一次一張，排在其他目標後面，時間上限和武器一樣。關掉 `items.cards` 就不去。
- **伊甸園的課程**：清單要的那幾個會去做，`eden_quests` 沒開也一樣。`eden_quests.never` 寫了的不做。
- **你指定了地圖就不離開**：`route` 寫 `單地圖練功`、`單地圖打寶` 或 `aim`，或沒寫 `route`、自己寫了 `lock_map` 的方案，不會為了清單去別張地圖打裝備，也不去上課。想上課就自己寫 `eden_quests: true`。
- **用任務的東西換**：目前是 100 級起的貴族裝備，一件 10 個榮譽之證。不夠時會去普隆德拉王宮做「王宮宴會」和三個每日任務，`eden_quests` 沒開也一樣，第一次要付 50,000 Zeny 到異世界。不想做就把「王宮宴會」寫進 `eden_quests.never`。這些兌換目前都不收 Zeny；以後有要付錢的，也要在 `min_zeny_reserve` 和 `goal.max_zeny_spent` 容許的範圍內才換。怎麼挑的見 [506](../../5-research/506-gear-100-200.md)。
- **NPC 做**和**自己打造**：先收齊材料，打的和買的都會去，再去做。清單要用的材料不賣。中途出錯就先放著，一小時後再試，付過的錢不會為了同一件事再付一次。
- 你插了卡、附了能力或在設定裡點名的裝備還是不動。ro-agent 自己插的普通卡片不算，清單照樣換。

```yaml
server_features: { drop_rate: 1 }   # 伺服器的掉寶倍率。只用來估要打多久
items:
  gear: { goals: true, goal_max_hours: 4 }
  craft: { npc: true, forge: true, max_zeny: 1000000, brew: true }
```

| `items.craft` | 作用 |
| --- | --- |
| `npc` | 清單上要請 NPC 做的，自己收材料去做 |
| `forge` | 清單上寫了自己打造的，鐵匠系自己收材料、去吉芬買錘子來打。連續失敗 5 次就先停 |
| `max_zeny` | 做一件最多花多少，工錢和要買的材料都算。估起來更貴的不做 |
| `brew` | 鍊金術師系用撿到的藥草做藥水，和裝備清單無關，見 [§5.34](#534-itemscraftbrew用藥草做藥水) |
| `old_pharmacist` | 每個職業都能用：藍色藥草拿去艾爾貝塔，請老藥劑師換成藍色藥水來賣，也在 [§5.34](#534-itemscraftbrew用藥草做藥水) |

**怎麼比。** 武器比攻擊力，用法術打怪的比魔法攻擊力，其他部位比防禦力。精煉照等級加分，每個洞算 3 分（`card_slot_points`）。身上那件有特殊效果時多算 20 分（`effect_points`），要好得更多才換。

**撿到的。** 背包裡有比身上好、職業和等級都能穿的，就先換上，舊的再照原本的規則賣掉或存倉。等級還沒到的不賣，同一個部位留最好的那件。沒鑑定、壞掉、租用或插了卡的不會自己換上。倉庫裡有更好的，回城開倉庫時會拿出來穿。

**Base 99 以上的裝備。** 商店的武器最多到 33 級（槍例外），之後的都是打來的，例如幻影武器和四轉的武器。這些照樣看數字比，附加能力和特殊效果各多算 20 分。幻影地圖和尼芙菲姆密穴掉的武器幾乎都帶附加能力，所以附加能力不代表是你特地留的，有更好的就換。只給三轉或四轉穿的，要轉到了才穿。

**四轉送的項鍊。** 沙漏項鍊（490087）沒有防禦力，比數字比不出好壞，所以另外處理：Base 200、飾品欄有空位就戴上。兩個飾品欄都有東西時不換。沒戴的也不賣、不存倉，除非設定裡點名這件怎麼處理。

**要買的。** 補給、修理和存倉都做完才買，條件如下：

- 多出來的錢是身上的錢扣掉 `min_zeny_reserve`、再買一趟補給的錢、修理費，以及二轉任務要存的錢。任務的錢照目前 Job 等級的比例扣，快轉職時就是全額。
- 那個部位什麼都沒穿時，不用先留下一趟補給的錢。實測有流氓身上還有 9 萬多 Zeny，卻因為要留 89,500 買下一輪補給，一件防具都沒買就出門，打 3 隻怪喝掉約 100 瓶藥水。
- 武器要多 10 點以上，而且多兩成；防具要多 4 點以上，而且多三成。
- 先買武器，再買防禦加最多的。多花不到一半的錢就有明顯更好的，會先存錢等那件。
- 手上沒有能用的武器時，武器排在裝備清單的防具前面，也不算在一趟能買幾件的上限裡（`per_trip`）。
- 身上或倉庫已經有的不買。這次執行中買過或賣過的也不再買，重開 ro-agent 後重新算。
- 沒看過倉庫就不買，所以第一次會先開一次倉庫。
- 下一個職業不能用的不買，等級到了、正要轉職的那一趟也不買。
- 剛開始執行就站在城裡、手上沒有武器或武器差很多，錢又夠時，先回城一趟買武器再出門，每次執行只做一次。其他裝備等下一趟。
- 人已經在練功地圖時，買得到的武器要有手上這把的兩倍（`fetch_weapon_times`，0 是不專程回去），而且多 40 點以上，才會為了它專程回城。沒買成的話，30 分鐘內不再為武器回去。其餘的等下次回城順便買。
- 流派有技能要盾牌才放得出來、身上又沒有盾牌時，那一趟可以多買一面，不算進 `per_trip`。
- 家在普隆德拉或依斯魯得島、等級 40 以上、背包有蝴蝶翅膀時，別的城鎮的武器店也算進來（`town_service.far_armouries`，寫 `home` 時自動填）：雙手斧在艾爾貝塔，雙手劍在依斯魯得島，強的弓在斐揚，樂器和鞭子在克魔島。那把要比家裡買得到的好五成才去；身上的錢有它價格的三倍，或已經 Base 99，好兩成就去。商店最好的武器 99 級就能拿，之後沒有更好的可以等（槍除外）。去時坐免費傳送師，買完用蝴蝶翅膀回來。傳送師送不到就算了，不會走路過去。
- 買武器時背包可以裝到九成重。藥水先買，常會把背包補到平常的上限，以前武器就因此買不成。實測買到的武器列在[各職業的打法實測](../28-agent-testing/results/fights.md)。
- 買不成只記一筆，不會因此停下來。

**哪些不動。** 下面這些照你的安排：

- 身上插了卡（ro-agent 自己插的普通卡片除外，見 [§5.29](#529-itemscards自動插卡)）、有階級、租用或會改變屬性的。有附加能力的，Base 99 以上才能穿的除外。
- `equip_rules` 寫了的那隻手。
- `items` 裡寫過的裝備，不管是要帶、要買還是要賣。
- 飾品。它們的特殊效果比數字重要，沒辦法只看數字比。

用哪一種武器，看練功用的技能、學了哪種武器修練和手上拿的是什麼。例如盜賊換短劍，不換單手劍。拿單手武器又有盾牌時，不會換成雙手武器。手上那把不是流派和技能要的種類時，攻擊力只算一半，例如配成雙手劍的騎士拿著單手劍。跆拳用腳打，只買防具。

各職業各等級買得到什麼、在哪裡、多少錢，列在 `presets/gear.json`。它和程式自己讀的 `ro_agent/src/ro_agent/rules/tables/gear.json`（誰能穿、值多少）由 `tools/datagen/build_agent_gear.py` 產生，商店只取 `ro_server` 會載入的腳本。各流派用哪些武器是手寫的，在 `ro_agent/src/ro_agent/rules/gear_styles.py`。

**實測到哪裡。** 2026-12-26 在自己的 ro_server 看過：流氓買長大衣穿上、刺客換拳刃、十字影武坐傳送師去艾音布羅克買拳刃、三轉送的帽子和戒指自己戴上（[三轉任務實測](../28-agent-testing/results/third-jobs.md)、[283 §4.47](../28-agent-testing/283-agent-lessons-town-and-host.md)）。另外 Base 200、有 40 萬 Zeny 的弓手自己去斐揚買獵人之弓（64,000 Zeny）換上，再賣掉舊弓。`per_trip`、存錢等更好的那件這些規則，沒有單獨實測的紀錄。照裝備清單的四種拿法（去別的城買、去打、請 NPC 做、自己打造）2026-12-29 各跑通一次，見[裝備清單實測](../28-agent-testing/results/gear-goals.md)。

### 5.20 帶多少、撿什麼、多久回城一次

目的是少回城。預設已經開啟，理由、來源和實測見[12a](../../1-guide/12-agent-leveling/12a-carry-and-trips.md)。

```yaml
town_service:
  return_weight_pct: 69       # 到這麼重才回城
  resume_weight_pct: 60       # 出城時最多這麼重
items:
  potions: { weight_pct: 35, zeny_pct: 50 }
  pickup: { by_worth: true }
  cart: { enabled: true, put_loot_when_bag_weight_above: 35 }
```

以上是 `設定.yaml` 方案的預設值（`presets/player.yaml`）。只寫 `return_weight_pct`、比預設的出城門檻還低時，出城門檻會自動改成它減 6。

| 欄位 | 作用 |
| --- | --- |
| `pickup.by_worth` | 用重量和 NPC 收購價決定撿不撿，背包越滿越挑。要開 `town_service`，而且設定允許賣東西才有作用。關掉就全部都撿 |
| `cart.enabled` | 用手推車。沒有手推車又學了「手推車使用」時，會去租一台 |
| `cart.put_loot_when_bag_weight_above` | 負重超過百分之幾，戰利品改放手推車 |

- **用量是量出來的。** `behavior/town/pace.py` 記錄打怪時每分鐘用掉的藥水、箭、蒼蠅翅膀和撿到的重量，15 分鐘前的只算一半。補血藥水另外量一份短的，4 分鐘前的只算一半，兩份取高的來買。重新啟動 ro-agent 會從頭量。
- **只加範本的數量。** 用量大時，範本寫的箭和蒼蠅翅膀會多買，箭最多占負重上限的 8%，蒼蠅翅膀 15%；背包還輕時翅膀可以到 25%，買完要比 `resume_weight_pct` 少 3 以上（`more_supplies_weight_pct`）。自己寫的數量不會動。
- **背不多的少帶一點（`light_bag`）。** 範本的數量是給背得多的角色寫的。實測一個 STR 1 的遊俠上限 3,230，出門時補給就占了 51%：蒼蠅翅膀 265、沒在射的兩種箭 200。69% 就要回城，只剩一成八能裝戰利品，大約 3 分鐘跑一趟。現在照下表帶，實測第一趟出門是 42%。第二趟起知道用多快，蒼蠅翅膀會照實際用量補，負重又回到 48% 到 52%。自己在 `each` 寫了數量的照寫的。

```yaml
items:
  light_bag:
    enabled: true
    own_arrows: 1000        # 手上的弓專用的箭，至少帶幾支
    own_arrows_first: 2000  # 還不知道一趟射掉幾支時帶幾支
    other_arrows: 200       # 專用的箭夠用時，別種箭每種幾支
    fly_wings_pct: 10       # 蒼蠅翅膀最多占負重上限的百分之幾
    fly_wings_least: 20     # 不管多重都可以帶到幾個
```

- **收購價表**是 `rules/tables/worth.json`，由 `tools/datagen/build_agent_worth.py` 從 rAthena 的物品表和怪物掉落表產生，不要手改。
- **手推車**裡的東西一趟最多分八批拿出來賣，藥水最多裝兩次。程式在 `behavior/town/barrow.py`。

### 5.21 `exp_quests`：順路接經驗任務

```yaml
plans:
  全自動:
    route: 自動
    exp_quests: true          # 預設是 false，想接寫 true
```

只想接或不接，寫 `true`、`false` 就好。要改門檻就寫成一張表，沒寫的照預設：

```yaml
exp_quests: { better_by_pct: 30, max_min: 45 }
```

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `enabled` | `false` | 接不接。任務只給經驗，藥水錢自己出，裝備普通的角色常常虧錢，所以預設不接 |
| `from_zeny` | `30000` | 可用的錢加上要賣的東西有這麼多才接。任務只給經驗不給錢 |
| `better_by_pct` | `10` | 算上來回，經驗要比自己打怪多百分之幾才接。0＝一樣多就接 |
| `max_min` | `90` | 還不知道自己練功多快時，超過幾分鐘打不完就放棄 |
| `levels_above` | `15` | 任務的怪比自己高幾級以內才接 |
| `max_hit_pct` | `10` | 任務的怪一下打掉最大 HP 的百分之幾以內才接。和現在打的怪差不多痛的也接 |
| `potion_zeny_pct` | `50` | 照現在喝藥水的速度，打完要花掉身上錢的百分之幾以上就放棄 |
| `try_again_hours` | `6` | 放棄的任務，幾小時後才再考慮 |
| `outgrown_levels` | `10` | 〔微調〕接了以後升太快，超過任務等級幾級就不打了 |

有兩個任務因為倒下或被打掉半條命而太難時，其他的也先不接，等升級再說。轉生後這些紀錄會清掉，伊甸園的課程也一樣。

最外層寫了這張表，方案裡只寫 `exp_quests: true` 或 `false` 時，只會打開或關掉，表裡的數字還是有效。

伺服器上有些討伐任務每天都能重做，經驗比單純打怪多。開著時，agent 會自己接、打、交，隔天再接：

| Base | 任務 | 在哪裡接 |
| --- | --- | --- |
| 70–95 起 | 朱諾怪物學會：在那張圖打 80 隻 | 地圖鑑定員就站在練功的地圖上，原地交 |
| 100 起 | 幻影調查：在幻影地圖打 100 隻 | 第一次先自己去普隆德拉城堡入團，之後找地圖上的調查員 |
| 175–240 起 | 克雷斯特漢姆古城深淵、諾可羅德 3 樓、艾音貝赫礦山 3 樓、魯杜斯 4 樓、尼芙菲姆密穴、廢棄研究所，共 21 個 | 各地的研究員，位置見 [141 §2.5](../../1-guide/14-exp-quests/141-novice-and-exp-quests.md#25-175-級以上)。魯杜斯和尼芙菲姆第一次要先和另一個人談過，也會自己去 |
| 11–140 | 伊甸園的看板和每日任務，152 個 | 伊甸園，沒有標誌會先加入。100 級那位要先收 50 個布里刊，111 級那位要先聊完簽契約，121 級那位要先做完 Aigu 的對話（要開 `eden_quests`）。99 級以前的經驗通常比自己打怪少，所以平常不會接 |

去伊甸園要用 2026-12-26 以後建的 `ro_client.exe`，舊版的 GPS 進不去（[351 §13](../../3-features/35-movement/351-gps.md#13-不存在的傳點免費的傳送師2026-12-26)）。

清單在 `ro_agent/exp_quests/*.yaml`，數字和攻略見 [141](../../1-guide/14-exp-quests/141-novice-and-exp-quests.md)。

**什麼時候接。**

- 等級符合、冷卻時間過了、怪平均不比自己高 15 級以上。
- 只在一個人練的時候接。和隊伍一起練、跟著隊長、正要轉職、沒錢買蝴蝶翅膀時都不接。Base 和 Job 都滿級時也不接。
- `route: 自動` 或指定路線時，全部任務都會考慮。`route` 寫地圖，或自己寫 `lock_map` 時，只接怪就在那張地圖上的，不會離開你選的地圖。
- 每次都先算過：任務獎勵加上那些怪的經驗，除以打怪和來回的時間，要比原本的地圖多一成才去。好幾個都值得時，選最划算的。
- 「原本的地圖一分鐘多少經驗」要練滿 5 分鐘才量得準。量到之前，用路線上那些怪的經驗估，當作一分鐘打 6 隻。
- 已經接了、打到一半的，只算剩下的隻數，所以會先做完手上的。

對話時就算旁邊有怪在打，只要血量還有一半以上，會先把話講完。

**什麼時候放棄。** 任務留在任務視窗裡，人先回去練功：

- 在那裡倒下一次，或剛到不久藥水就喝光：升 3 級以後才再試。
- 打了 10 分鐘，剩下的部分算起來比原本的地圖還慢；沒有得比時，估計要打超過 90 分鐘：6 小時後再試。
- 找不到 NPC、去不了那張圖，或對話和預期不同：6 小時後再試。對話視窗還開著時會停下來，交給玩家。

經驗用怪物資料表計算，不看伺服器的倍率。第一次交任務後，會比對經驗條和資料表；如果伺服器的任務經驗沒有跟著打怪的倍率調高，之後就照實際拿到的算。交任務那一下剛好升級時量不準，那次不算。

做任務時換上的方案名稱像 `全自動＠弓箭單人練功7＋任務討伐…`，打法、藥水和彈藥都沿用原本的，只有地圖和要打的怪不同。

資料由 `tools/datagen/build_agent_exp_quests.py` 檢查後產生 `presets/exp_quests.json`；改任務時看 `ro_agent/exp_quests/README.md`。

### 5.22 `eden_quests`：做伊甸園的任務

```yaml
plans:
  全自動:
    route: 自動
    eden_quests: true         # 預設是 false
```

打開以後，ro-agent 會自己加入伊甸園、上課拿裝備、做教學，看板和每日任務划算時也會接。只在一個人練的時候做；和隊伍一起練、正要轉職時不做。要改就寫成一張表，沒寫的照預設：

```yaml
eden_quests: { enabled: true, boards: all, never: [高階訓練 克魔島] }
```

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `enabled` | `false` | 要不要做 |
| `gear` | `true` | 上訓練課程，領伊甸園的制服、鞋子、披風、帽子和武器。每一階只做一次 |
| `lessons` | `true` | 大廳裡的兩個教學：五位達人的考試、附魔教學 |
| `boards` | `worth` | 看板、每日討伐、搜索和運送。`worth` 比自己打怪划算才接，門檻用 [§5.21](#521-exp_quests順路接經驗任務) 那幾項；`all` 等級符合又打得過的都做；`off` 不接 |
| `enchant` | `false` | 領過高階訓練的裝備以後，每天做一次米賀爾的跑腿，換防具附魔，直到三件都附好。附到什麼是隨機的 |
| `from_zeny` | `3000` | 可用的錢加上要賣的東西有這麼多才出發 |
| `max_min` | `120` | 一個課程或教學最多連續做幾分鐘，超過就先回去練功 |
| `max_deaths` | `3` | 同一個課程倒下幾次就先放著，升 3 級以後再試 |
| `try_again_hours` | `6` | 沒做成的，幾小時後才再試 |
| `never` | `[高階訓練 拉赫冰穴]` | 不要做的任務，寫名稱。寫錯名稱載入時會告訴你。冰穴要收 30 個冰塊一角，掉寶 1 倍時要多打一百多到四百隻；100 級的異界那一門效果一樣，所以預設等那一門。想上就寫 `[]`，自己列名單時也要記得把它寫進去 |

全部的名稱列在 `範本` 資料夾的 `伊甸園任務.txt`。

**先做哪一個。** 裝備清單要用的王宮任務（路上沒有怪）、裝備課程、教學、121 級的對話、每天的雜項，最後是附魔的跑腿。打到一半的先做完。

**這些情況不會去上課：**

- 身上的裝備已經比較好。武器沒有變強，防具也沒有至少兩件變好，就不去。插了卡、精煉過的照加上去的能力算。
- 只差錢就能轉職或轉生時，先存錢。已經上到一半的課會先上完。
- 滿級以後經驗沒有用，教學和看板就不做了，只去有裝備可拿的課。
- 沒有學會製作箭矢的弓箭手系，會先去學，再上課。不想先學就寫 `items: { craft_arrows: { enabled: false } }`。

**做過的怎麼記。** 伺服器不會告訴客戶端哪些任務做完了，所以記在 `紀錄/characters/` 裡那個角色的檔案。檔案不見時，會去問一次 NPC，再從他的話判斷。

倒下太多次、要升 3 級才再試的課程也記在那裡，重開程式後不會馬上又去。滿級以後沒有等級可以升，這時重開程式就會再試一次。只是花太久或中途卡住的不記，重開後會再試；[§5.21](#521-exp_quests順路接經驗任務) 的討伐任務也不記，換了裝備想再試就重開程式。

`route` 寫地圖或自己寫 `lock_map` 時，課程和教學照做，看板和每日任務只接怪就在那張地圖上的；寫了 `boards: all` 就全部都接。

資料在 `ro_agent/eden_quests/*.yaml` 和 `ro_agent/exp_quests/eden*.yaml`，由 `tools/datagen/build_agent_eden_quests.py`、`build_agent_exp_quests.py` 檢查後產生。任務內容見 [56](../../5-research/56-eden-quests/README.md)，實測見 [eden.md](../28-agent-testing/results/eden.md)。

### 5.23 `items.each` 的分類：哪些存、哪些賣

打到的東西分成 19 類，每一類寫一行就好。有哪些東西、商店收多少錢，看 `範本/存賣清單.txt`（由 `ro_agent/loot/groups.yaml` 產生）。

```yaml
items:
  each:
    "@精煉材料": store    # 存倉
    "@食物": sell         # 賣掉
    "@寵物道具": skip     # 不撿
    蜂蜜: store           # 單一物品自己一行，優先於它的分類
  clear_storage: true     # 倉庫裡該賣的，回城時領出來賣
```

| 預設 | 分類 |
| --- | --- |
| 存倉 | 精煉材料、屬性石、製作材料、製箭材料、任務材料、好補品、好裝備、好武器、頭飾、飾品、箱子、寵物道具 |
| 賣掉 | 頭飾材料、寶石、高價雜物、回復藥水、食物、藥草、卷軸 |

- 可以寫 `sell`、`store`、`keep`、`skip`，不能寫數量。寫錯分類名稱時，訊息會列出全部的名稱。
- **誰先算**：單一物品 → 它的分類 → `"@equipment"`、`"@others"`。地圖腳本自己帶的可賣清單和隨附的 `presets/control/items.yaml` 都排在分類後面，所以寫 `"@製作材料": store` 之後，那張地圖也不會賣它們；寫 `"@頭飾材料": store` 之後，傑勒比結晶和毛也不賣。
- **存到夠用就好**：清單裡寫「最多留 50」的，倉庫加背包超過 50 個的部分會賣掉。
- **不受分類影響的**：卡片一律不賣；有精煉、插卡、附加能力或綁定的裝備不賣；轉職和任務要的材料、`goal.stock` 要的東西會留著；身上要帶的藥水和箭照補給的數量留。
- 身上的錢少於 `sell_others_below_zeny` 時，寫 `store` 的普通材料也會賣，金屬和礦石除外。寶石只在沒寫的時候賣，寫了 `"@寶石": store` 或 `keep` 就留著。
- **`clear_storage`**：開倉庫時順便看，屬於要賣的東西整疊值 1,000 Zeny 以上就領出來，一趟最多 10 種，每種一趟只領一次。倉庫裡的裝備和卡片不動，因為可能是留給別的角色的。`設定.yaml` 的方案預設 `true`，單獨用 `control/` 時是 `false`。

程式在 `behavior/groups.py`、`behavior/town/goods.py`（賣）和 `behavior/town/storing.py`（存倉、領倉），分類表是 `rules/tables/keep.json`，由 `tools/datagen/build_agent_keep.py` 產生。每一類的理由和來源見 [12d](../../1-guide/12-agent-leveling/12d-what-to-keep.md)。

### 5.24 門檻和次數：一覽

以前寫死在程式裡、會影響玩法的數字，現在都可以在 `設定.yaml` 改。沒寫就是下面的預設值，做法和以前一樣。每一項的完整說明和可寫的範圍在 `範本/全部選項.yaml`；說明開頭標 `〔微調〕` 的平常用不到，排在各章最後，這裡只列名稱。

寫在最外層是每個方案都用，寫在方案裡只管那個方案。

**太難就換地圖：`leave_map`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `deaths` | `1` | 走路線時，在同一張地圖死幾次就回前一張。0＝死了也不換 |
| `deaths_on_my_map` | `3` | 地圖是自己在 `route` 指定的，一小時內死幾次才先去別的地方。0＝死了也不換 |
| `most_deaths_an_hour` | `2` | 照角色現在的 HP、裝備防禦、迴避和有沒有藥水，估計在那張圖一小時會死幾次；超過這個數就先不去，留在前一張。只看走路線的時候，自己在 `route` 指定的地圖和組隊時不看。正在打的那張要超過 1.5 倍才會離開。0＝不估計，死了才換。怎麼估的見 [152](../../1-guide/15-agent-routes/152-map-yields.md) |
| `potions_last_min` | `8` | 藥水不到幾分鐘就喝光，連續兩次就換簡單一點的地圖。不到它的八分之三，一次就換。0＝不看 |
| `money_lasts_min` | `180` | 照現在虧錢的速度，錢撐不到幾分鐘就換。0＝虧錢也留著練。在存錢的地圖不看這個數，15 分鐘後還在虧就換 |
| `levels_before_return` | `3` | 離開的地圖要升幾級才再去。第一次 1 級，每失敗一次多 1 級，最多到這個數。因為虧錢離開的，一次就到這個數。Base 滿級後改看 `try_again_min` |
| `try_again_min` | `240` | 自己指定的地圖，離開幾分鐘後可以再試，但是錢要到 `until_zeny`。Base 滿級後每張地圖都只等這段時間，不看錢。每失敗一次多等一輪 |
| `money_map_min` | `15` | 在賺錢的地圖打幾分鐘後還在虧錢，就換一張 |

微調：`stay_min`、`early_loss_zeny`、`early_loss_min`、`in_use_times`。

**太窮先賺錢：`when_poor`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `below_zeny` | `3000` | 可用的錢加上要賣的東西少於這個數，就先去好賺的地方 |
| `until_zeny` | `30000` | 賺到這麼多才回來。比 `below_zeny` 少時會報錯 |
| `sit_until` | `55%` | 買不起藥水時，坐到 HP 恢復這麼多就起來 |
| `deaths_an_hour` | `0.5` | 去賺錢的地圖，估計一小時會死的次數在這個數以內的先選，都超過才選別的 |
| `good_map_from_level` | `100` | Base 幾級起先選收入多、怪也比較強的賺錢地圖，還不到就先選輕鬆的。估得出收入時直接比收入 |

微調：`from_level`、`novice_until_level`、`as_good_pct`、`watch_min`、`few_kills_pct`、`empty_rest_min`。最後三個管「賺錢的地圖被別人打光了就換一張」，`few_kills_pct: 0` 就不因為這樣換。

**回城和補給：`town_service`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `hunt_min` | `45` | 打算在外面打幾分鐘。藥水、箭和翅膀買夠這麼久的份 |
| `potions_left_times`、`potions_left_pct` | `1.5`、`25` | 藥水補不到最大 HP 的 1.5 倍，而且剩不到出門時的 25%，才回城買。其中一個寫 0，就不為藥水回城 |
| `room_for_loot_pct` | `15` | 補給最多買到離回城重量還差百分之幾，空位留給撿到的東西 |
| `rent_mount` | `true` | 打法需要坐騎、魔導機甲時，自己去租。獵人系學了馴鷹術就去毀葛租獵鷹（2,500 Zeny），可以花的錢要有 5,000。沒去的原因會寫在畫面的「略過」裡 |

微調：`potions_worth_min`、`wing_if_walk_sec`、`repair_zeny`、`things_worth_a_trip`、`least_loot_pct`、`light_below_pct`。

**買、撿、賣：`items`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `max_price_pct` | `120` | 店裡賣到平常價錢的百分之幾以上就不買。`each` 裡自己寫了 `max_price` 的照寫的 |
| `ammo_zeny_pct`、`wings_zeny_pct` | `50`、`25` | 彈藥最多花掉可用 Zeny 的 50%；蒼蠅翅膀和蝴蝶翅膀一趟各最多 25% |
| `skill_items.casts` | `200` | 技能要用掉的東西，每種帶夠放幾次的份 |
| `identify.zeny_pct` | `25` | 買放大鏡最多花掉可用 Zeny 的百分之幾 |
| `pickup.zeny_per_weight` | `[1, 100]` | 每 1 重量要賣得到多少才撿，寫 `[背包空的時候, 快滿的時候]`。背包快滿、撿不下的東西加起來值 3,000 Zeny（或 5 分鐘的收入，看哪個多）就回城，不用等到 `return_weight_pct` |
| `pickup.take_all_below_pct` | `30` | 負重不到百分之幾時，背包當成空的 |
| `pickup.leave_below_zeny` | `0` | 錢多了就不撿便宜的：總共賣不到身上 Zeny 兩萬分之一的留在地上，門檻最多到這個數。0＝不看身上有多少錢 |
| `pickup.go_home_for_zeny` | `3000` | 背包快滿、撿不下的東西加起來賣得到這麼多，就先回城，不等到 `return_weight_pct`。要 `by_worth` 開著 |
| `pickup.go_home_for_min` | `5` | 撿不下的東西還要值幾分鐘的收入才回城，和 `go_home_for_zeny` 比，看比較多的那個。0＝只看 `go_home_for_zeny` |
| `potions.first_trip_hp_times` | `12` | 還不知道喝多快的第一趟，藥水買到補得到最大 HP 的幾倍，不超過 `first_trip_pct` 的重量 |
| `potions.carry_hp_times` | `[6, 60]` | 知道喝多快以後，出門的藥水最少、最多補得到最大 HP 的幾倍，寫 `[最少, 最多]`。中間照 `town_service.hunt_min` 算 |
| `potions.spare_hp_times` | `2.5` | 照喝的速度算好以後，再多帶補得到最大 HP 幾倍的藥水備用。負重快滿時，至少也會帶這麼多 |
| `potions.room_pct` | `[50, 25]` | 掉的東西很重時，背包空位至少留百分之幾給藥水，寫 `[平常, 存轉職或轉生的錢時]`。其他留給戰利品 |
| `potions.saving_zeny` | `10000` | 存轉職或轉生的錢時，買藥水當成身上最多只有這麼多錢，所以會買便宜的。調高就買得比較好，錢也存得比較慢 |
| `potions.cheap_first_above_pct` | `35` | HP 高於百分之幾時，背包裡有便宜很多、又補得夠快的藥水就先喝那種。100＝不這樣做 |
| `potions.eat_below_pct` | `88` | `eat_found` 開著時，HP 低於百分之幾就吃撿到的食物。回城的路上沒滿就吃 |
| `potions.eat_sp_below_pct` | `[50, 30]` | `eat_found` 開著時，SP 低於百分之幾就吃補 SP 的食物，寫 `[靠法術打怪的職業, 也會普攻的職業]` |
| `potions.sp_zeny` | `[10, 10]` | `eat_found` 開著時，補 1 SP 算值多少 Zeny，寫 `[靠法術打怪的職業, 也會普攻的職業]`。寫越大吃得越多、賣得越少，`0` 是不為了 SP 吃 |
| `potions.food_weight_pct` | `10` | 撿到的食物最多占負重上限的百分之幾。再多的就拿去賣 |
| `skill_items.buff_casts` | `30` | 只有輔助技能要用的東西，帶夠放幾次的份量。輔助很久才放一次，比 `casts` 少 |
| `craft_arrows.below` | `100` | 練功時，某種箭剩不到幾支就用身上的材料做 |
| `craft_arrows.keep_ahead` | `3000` | 之後的練功地圖用得到的箭，每種最多先存做得出幾支的材料，再多的材料賣掉。0＝不先存 |
| `craft.brew_per_trip` | `200` | 回城一趟最多做幾瓶藥水，剩下的藥草下一趟再做。一瓶大約一秒 |
| `clear_storage_zeny` | `1000` | `clear_storage` 開著時，倉庫裡的一種東西整疊賣得到多少，才領出來賣 |
| `clear_storage_kinds` | `10` | 從倉庫領東西出來賣時，一趟最多幾種 |
| `route_supplies` 的 `arrows`、`arrows_of_two`、`arrows_left` | `1500`、`1000`、`150` | 照路線練功時帶多少彈藥：只用一種帶幾個、用兩種各帶幾個、剩幾個就回城。太重的彈藥會少帶 |
| `route_supplies` 的 `fly_wings`、`fly_wings_on_foot` | `60`、`5` | 飛著找怪的地圖和走路找怪的地圖，各帶幾個蒼蠅翅膀 |
| `far_arrows` 的 `enabled`、`below`、`buy`、`money_part` | `true`、`500`、`[1000, 6000]`、`3` | 弓有專用箭、`home` 又沒賣時，剩不到 500 支就去別的城買。一趟買 1,000 到 6,000 支，最多花可用 Zeny 的三分之一 |

微調：`more_supplies_weight_pct`、`skill_items.weight_pct`、`cart.potions_hp_times`、`pickup.last_slot_zeny`、`pickup.nearly_full_pct`、`pickup.roomy_slots`、`pickup.purse_part`、`potions.food_counts_pct`、`potions.small_change_zeny`、`potions.worth_hp_pct`、`craft_arrows.levels_ahead`、`craft_arrows.least_gain_zeny`、`craft.brew_least_gain_zeny`、`craft.brew_tools`、`cart.shop_hp_times`、`leftover_pct`、`ammo_from_storage`、`quiver_below`、`route_supplies.healer_gemstones`。

**裝備、精煉、插卡：`items` 的 `gear`、`refine`、`cards`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `gear.least_attack` | `10` | 買新武器，攻擊力至少要多幾點，和 `better_weapon_pct` 都要達到 |
| `gear.least_defence` | `4` | 買新防具，防禦力至少要多幾點，和 `better_armour_pct` 都要達到 |
| `gear.other_town_pct` | `150` | 別的城的武器，攻擊力要有現在（或 `home` 買得到的）的百分之幾才去買，150 是多一半 |
| `gear.other_town_attack` | `30` | 別的城的武器，攻擊力至少要多幾點才去買，和 `other_town_pct` 都要達到 |
| `gear.saving_pays_back_times` | `4` | 存轉職或轉生的錢時，新武器多賺的錢要有價錢的幾倍才買。越大越不肯花，0＝一定買 |
| `gear.saving_listed_pct` | `20` | 存轉職或轉生的錢時，裝備清單上的一件最多花掉身上錢的百分之幾。0＝存夠再買 |
| `gear.saving_bare_pct` | `3` | 存轉職或轉生的錢時，什麼都沒穿的部位最多花掉還差的錢的百分之幾。轉生要 1,285,000 Zeny，3% 大約 38,000 |
| `gear.trial_pct` | `130` | 進試煉前，攻擊力有現在的百分之幾的武器會先存錢買 |
| `gear.trial_points` | `20` | 進試煉前要換的武器和鎧甲，攻擊或防禦至少要多幾點 |
| `gear.stopgap_pct` | `25` | 清單上想要的那一件還買不起時，先買來頂著用的裝備最多花它價錢的百分之幾。0＝不買頂著用的 |
| `gear.goal_max_deaths` | `3` | 專程去打清單上的裝備，倒下幾次就先回去練功 |
| `gear.goal_again_levels` | `5` | 專程去打裝備沒成的，升幾級以後再試 |
| `refine.least_points` | `2` | 只精煉防具的時候，這一趟至少要多幾點防禦才去找精煉師。武器不看這個 |

微調：`gear.rich_times`、`gear.rich_pct`、`gear.rich_attack`、`gear.fetch_weapon_attack`、`gear.strong_weapon_times`、`gear.keep_stronger_pct`、`gear.novice_weapon_pct`、`gear.goal_again_min`、`gear.goal_long_hours`、`gear.goal_quicker_times`、`refine.spare_ore`、`refine.wait_trips`、`refine.wait_hours`、`cards.wait_levels`。

換裝和買裝的門檻（`gear` 的 `better_weapon_pct`、`better_armour_pct`、`save_for_better_pct`、`other_towns_from_level` 等）也可以改，現在的規則寫在 [§5.19](#519-自動換裝和買裝)。

**倒下和休息：`safety`、`break_schedule`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `safety.wait_for_raise_sec` | `120` | `on_death: wait` 時，躺著等隊友復活幾秒 |
| `safety.max_deaths_in_30_min` | `3` | `keep_going` 關著時，30 分鐘內死幾次就暫停。大於 0 時，5 分鐘內連死兩次也會暫停。0＝兩樣都不看 |
| `safety.heal_wait_min` | `5` | 復活後沒有藥水、也不能坐下時，等幾分鐘讓 HP 自己回來 |
| `safety.on_storage_full` | `go_on` | 倉庫沒有空格時，`go_on` 是帶著東西繼續練，`pause` 是開著倉庫暫停，等你清出空位 |
| `safety.most_falls_in_5_min` | `5` | `on_death` 是 `wait` 時，5 分鐘內倒下幾次就不再等人復活：暫停，`keep_going` 開著就回存檔點 |
| `break_schedule` 的 `days` | 每天 | 只在星期幾休息。休息到隔天早上的，算開始的那一天 |

微調：`safety.longest_retry_sec`。平日半夜休息、週末多睡一點可以這樣寫：

```yaml
break_schedule:
  - { start: "01:00", end: "07:00", days: [一, 二, 三, 四, 五] }
  - { start: "03:00", end: "10:00", days: [六, 日] }
```

**找怪和打法。** `teleport_search` 的欄位在 [§5.7](#57-找怪換區死亡與回報任務)。`lock_map` 的 `detour_times`、`close_cells`、`switch_points`、`fight_on_the_way_sec`、`search_sec`，以及 `combat` 的 `kite_pause_sec`、`cornered_sec`、`ammo_least`、`sp_saving_times`、`sp_wait_sec`、`sp_drink_at_most_pct`、`teleport_search.unsold_wings` 都是微調。`combat.steal_tries`（預設 `3`）是同一隻怪最多偷幾次，0＝不偷。

**轉職任務：`job_quests`**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `max_fails` | `10` | 同一個試煉連續幾次沒過，就停下來告訴你 |
| `rest_until_pct`、`rest_min` | `95`、`5` | 進試煉前休息到 HP 和 SP 有百分之幾，最多休息幾分鐘。`rest_min: 0` 是不休息 |
| `trial_potions` | `10` | 進試煉前，帶的藥水至少補得到最大 HP 的幾倍，不夠就先回城買 |
| `boss_potions` | `30` | 去打任務指定的王，藥水買到補得到最大 HP 的幾倍 |
| `boss_wings` | `200` | 去找任務指定的王，買幾個蒼蠅翅膀 |
| `learn_skills` | `true` | 有任務才教的技能，錢和等級夠了就自己去學。目前是商人系的大聲吶喊；製作箭矢看 [§5.27](#527-itemscraft_arrows用材料做箭) |
| `boss_drink_below` | `75` | 去找任務指定的王和打牠的時候，HP 低於百分之幾就喝補得夠多的藥水。`recovery_items` 寫得比較高就照那邊的，0 是都照那邊的 |
| `boss_ready_pct` | `65` | 去打任務指定的王，藥水和糖漿帶到 `boss_potions` 的百分之幾就可以出發 |
| `boss_zeny_pct` | `70` | 去打任務指定的王，藥水至少可以花掉身上錢的百分之幾。`potions.zeny_pct` 比較高就照那邊的 |
| `boss_syrups` | `15` | 去打任務指定的王，藍色糖漿買幾瓶，用來補 SP |
| `boss_keep_wings` | `25` | 找任務指定的王時，蒼蠅翅膀留幾個，打完回去交任務的路上用 |
| `boss_hostiles` | `6` | 和任務指定的王對打時，同時被超過幾隻怪打就先保命，代替 `lock_map` 的 `max_hostiles` |
| `search_wings` | `60` | 任務要打地圖上只有一兩隻的怪時，買幾個蒼蠅翅膀去找 |
| `way_wings` | `60` | 任務要穿過很多怪的地方時，最多買幾個蒼蠅翅膀飛過去。花的錢不超過可用 Zeny 的四分之一 |
| `wild_wings` | `40` | 任務的怪住在很危險的地圖時，帶幾個蒼蠅翅膀邊飛邊找 |
| `skill_max_min` | `120` | 學技能的任務（製作箭矢、大聲吶喊）打材料打了幾分鐘還沒收齊，就先回去練功，晚一點再繼續 |
| `skill_max_deaths` | `3` | 做學技能的任務時倒下幾次，就先回去練功 |
| `skill_until_level` | `85` | 還要轉生的角色，Base 幾級以後就不再去解學技能的任務，轉生後會白送 |

微調：`wait_for_wing_min`、`next_place_min`、`boss_crowd`、`boss_lost_hp_times`、`boss_wings_zeny`、`search_threat`。

`next_place_min`（預設 15）分鐘沒有收集到東西，就換下一個有這種怪的地方。過了三倍的時間，要打的怪一隻都沒打到，轉職任務就先放下，回去練功，30 分鐘後再試，之後每次等久一點，最多 2 小時；`keep_going` 關著時改成停下來。有打到怪、只是東西還沒掉，就會一直打，「略過」裡會寫已經幾分鐘沒有收集到。

大聲吶喊的任務要珍珠 7 顆、香蕉汁 1 瓶、香菇芽孢 50 個。商人、鐵匠、鍊金術師 Base 60 到 91、身上有 45,000 Zeny 才去；一轉的 Job 要 15。92 級以後又打算轉生的不去，轉生後公會會白送。`route` 寫地圖的方案不會為了材料離開你選的地圖。值不值得，算在 [career-smith §2.4](../28-agent-testing/results/career-smith.md#24-大聲吶喊自己去學)。

**隊伍和看板任務**

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `party.share_levels` | `15` | 隊伍裡最多差幾級，伺服器才肯平分經驗。官方是 15，自己的伺服器改過（`party_share_level`）才需要改 |
| `eden_quests.again_after_levels` | `3` | 倒下太多次或太危險的課程，升幾級以後再試 |
| `eden_quests.worth_pct` | `2` | `boards` 是 `worth` 時，每天都能做的運送和收集，經驗至少要有升一級的百分之幾才做 |
| `story_quests.again_after_levels` | `3` | 倒下太多次的那一段劇情，升幾級以後再試 |
| `story_quests.worth_pct` | `2` | `errands` 是 `worth` 時，每天的跑腿經驗至少要有升一級的百分之幾才做 |

微調：`party.near_levels`、`party.raise_cells`、`party.errand_sec`、`party.fight_cells`、`party.tag_hp_pct`、`exp_quests.hard_blow_pct`、`exp_quests.again_after_levels`。

`party` 的欄位在 [§5.17](#517-party自動組隊)，`exp_quests` 的在 [§5.21](#521-exp_quests順路接經驗任務)，`eden_quests` 的在 [§5.22](#522-eden_quests做伊甸園的任務)，`story_quests` 的在 [§5.35](#535-story_quests做各章的劇情任務)。

還寫在程式裡的數字和不能改的原因，見 [§5.37](#537-還寫在程式裡的數字)。

要加新的選項時，在 `config/models.py` 寫中文說明和預設值，再跑 `python -m ro_agent.config.schema`。很少人會改的，說明開頭加 `〔微調〕`；只為舊檔案留著的寫法加 `〔舊寫法〕`，`全部選項.yaml` 會把它們排到最後面。

### 5.25 撿到的食物先吃

```yaml
items:
  potions:
    eat_found: true          # 設定.yaml 的方案預設就是 true
    never_eat: [蜂膠, 草莓]   # 撿到也不吃的，預設沒有
    sp_zeny: [10, 10]        # 補 1 SP 算值多少 Zeny：[靠法術打怪的職業, 也會普攻的職業]
```

怪會掉的食物和飲料，撿到就在打怪的地方吃掉，吃完才喝買來的藥水。有寫 `route` 的方案也預設開啟。每一種補多少、誰會吃，列在 [12g](../../1-guide/12-agent-leveling/12g-found-food.md)。

| 要決定的事 | 怎麼決定 |
| --- | --- |
| 哪些算食物 | `rules/tables/food.json` 的 66 種，扣掉 §5.13 已經在管的藥水、藥草和葉子。天地樹果實、照百分比補的、有狀態效果或自己有延遲的不在表裡，照原本的規則存倉 |
| 太弱的 | 一個補不到最大 HP 的 1.5%，SP 也補不到最大 SP 的 1.5%，就不吃 |
| 吃還是賣 | 補回來的 HP 照最便宜的可用藥水換算成 Zeny，乘 2.5，再加上 SP 的價值。NPC 收購價比這個高就賣 |
| SP 值多少 | 打怪會用到耗 SP 技能的，1 SP 算 `sp_zeny`，預設 10 Zeny；身上的 Zeny 少於 `sell_others_below_zeny` 時最多算 2；不花 SP 的人算 0。葡萄、草莓、葡萄汁、蜂蜜、柳橙因此會吃，蜂膠、起士、白色巧克力還是賣 |
| 什麼時候吃 | HP 低於 88%，而且補的量有八成用得到。重的先吃。回城路上和城裡，只要用得到就吃，剩下的才賣。蜂蜜這種靠 SP 才划算的，SP 也缺的時候才吃 |
| SP 什麼時候補 | 靠法術的低於 50%，會普攻的低於 30% |
| 什麼時候改喝藥水 | 有怪在打，HP 又低於 45%；或扣血比吃東西還快。身上沒有藥水時照樣吃，HP 低於一半連值錢的也吃 |
| 帶多少 | 最多負重上限的 10%，HP 不超過 12 次最大 HP。多的賣掉 |
| 少買多少藥水 | 食物最多抵一半的藥水。打任務王和要撐很久的戰鬥不算 |

- **自己寫的優先。** `items.each`、`supplies`、`sell_whitelist`、`pickup.skip_items` 或 `recovery_items` 寫了某一種，那一種就照寫的，不自動吃。地圖自己帶的可賣清單不算，因為那不是你寫的。
- 在 `each` 寫了紅色藥水的 `buy_to`，自動選藥水會關掉，撿到的食物還是照吃。
- 轉職任務要交的、寵物和生命體吃的，不會吃。
- 和分類 `"@食物"` 的關係：能補血的先吃，吃不完的才照分類處理。寫 `"@食物": store` 就是吃剩的存倉。
- 不吃的食物以前多半存倉，現在會賣掉。想留的寫 `never_eat` 或 `each: { 蜂蜜: store }`。
- 沒有開 `town_service` 或不准賣東西時，補得夠的都吃。

判斷在 `ro_agent/src/ro_agent/rules/food.py`，什麼時候吃在 `behavior/town/food.py`。食物表由 `tools/datagen/build_agent_food.py` 從 rAthena 的物品表和怪物掉落表產生，不要手改：

```bash
python tools/datagen/build_agent_food.py --rathena upstream/rathena --tables dist/data/tables
```

加 `--check` 只檢查有沒有過期，加 `--left-out` 會列出沒收進表的東西和原因。實測見[撿到的食物實測](../28-agent-testing/results/food.md)。

### 5.26 `auto_use`：什麼時候用什麼

喝水、補狀態、解狀態、補血技能、瞬移和坐下都寫在這一份，一行一條，由上往下檢查。寫在最外層是每個方案共用；寫在某個方案裡，那個方案就整份用自己的。

```yaml
auto_use:
  - { hp_below: 80%, use: [肉, 蘋果, 紅色藥草] }      # 用背包裡有的第一種
  - { hp_below: 50%, cast: 治癒術 }
  - { status: [中毒, 黑暗], use: 綠色藥水 }
  - { missing: 加速術, cast: 加速術 }
  - { missing: 加速藥水, use: 加速藥水, only_when_fighting: true }
  - { hp_below: 20%, do: 瞬移 }
  - { never_use: 白色藥水 }                           # 不要用內建的這一條
auto_use_defaults: true                                # false＝只用上面寫的
```

**做什麼**，每一行選一種：

| 寫法 | 作用 |
| --- | --- |
| `use` | 用道具。寫好幾個就用背包裡有的第一個。同名的道具（例如兩種覺醒藥水）都算 |
| `cast` | 放技能。寫好幾個就用能放的第一個，沒學的略過 |
| `do: 瞬移` | 配 `hp_below` 或 `min_aggressives`。HP 低又被打才飛，沒有怪時照常喝水、坐下 |
| `do: 坐下` | 配 `hp_below` 或 `sp_below`，`until` 是休息到多少 |
| `never_use`、`never_cast`、`never_do` | 拿掉內建的那幾條。自己一行，不能寫條件 |

`use` 還可以寫 `"@食物"`、`"@藥草"`、`"@回復藥水"`（補得少的先用），以及 `加速藥水`（三種，照職業和等級喝最快的）。

**什麼時候**，寫了幾個就要全部成立：

| 條件 | 意思 |
| --- | --- |
| `hp_below`、`hp_above`、`sp_below`、`sp_above` | HP、SP，百分比或數字 |
| `ap_below`（只配 `use`）、`ap_above` | AP |
| `status` | 有其中一種狀態 |
| `missing` | 沒有這個狀態。也可以寫會給它的道具，例如 `覺醒藥水` |
| `only_when_fighting`、`only_when_safe` | 正在打、沒有怪貼身 |
| `min_aggressives` | 至少幾隻怪正在打你 |
| `monsters` | 正在打你的是這些怪才放，例如 `[中邪的那迦]`。只能和 `cast` 一起寫 |
| `spirits_at_least`、`spirits_below` | 氣球、硬幣或靈魂能量 |
| `forbid_mount`、`require_mount` | 坐騎 |
| `friend_hp_below`、`friend_dead`、`friend_missing`、`friend_roles` | 對隊友放，只配 `cast` |
| `cooldown_sec` | 至少隔幾秒。補血道具沒寫是 0.5 秒，補狀態的道具至少 10 秒 |
| `keep_at_least` | 每一種至少留幾個，只配 `use` |
| `level`、`min_hp_after`、`min_sp_after`、`min_ap_after`、`max_cast_sec` | 技能等級、放完要剩多少、詠唱上限，只配 `cast` |

每一行都能加 `off: true` 暫時不用。`use` 至少要有一個 HP、SP、AP 或狀態的條件；`cast` 也可以只寫 `cooldown_sec` 或 `spirits_below`。不會補血的技能只寫 `hp_below` 會一直重放，所以載入時就會擋下來。

**和內建規則的關係**

- 玩家的行排在內建的前面。同一樣東西、同樣用途的內建規則會拿掉，沒提到的照舊。
- 只留幾種內建規則：`auto_use_defaults: [道具, 坐下]`，另外兩種是 `技能`、`瞬移`。
- 補血技能寫在藥水上面，就先放技能；SP 不夠或放不出來才喝。寫在藥水下面則先喝。
- 補狀態的道具排在補血、逃走和解狀態之後。連用兩次都看不到效果，30 分鐘內不再用。
- `do: 坐下` 照寫的做，不看 `sit_auto.only_when_needed`。內建的坐下有藥水時不坐。
- 玩家的行排在撿到的食物（[§5.25](#525-撿到的食物先吃)）前面，內建的喝水在它後面。`never_use` 寫了食物，就等於寫進 `never_eat`。`auto_use_defaults: false` 或沒有留 `道具` 時，撿到的食物也不會自動吃。
- 方案同時有 `recovery_items` 或 `buffs` 時，兩邊都有效，`auto_use` 在前。
- 列在 `use` 的東西不會賣也不會存倉，但不會因此去買。要買就在 `items.each` 寫數量。會自動買的補血藥水和加速藥水照 [§5.13](#513-補血藥水自動選哪種買幾瓶)。
- 攻擊技能不寫在這裡，仍然用 `attack_skills`。

**看目前有哪些規則**

- `範本/自動使用清單.txt`：各種打法內建的規則，照 `auto_use` 的寫法，可以整行抄來改。
- `ro_agent --validate --profile 方案`：這個方案由上往下的規則，每一條後面是哪個檔案第幾行。
- ro-agent 視窗的「設定」頁，第一組「自動使用」。
- 紀錄裡用道具、放技能和坐下的那一行，會寫原因和行號：`決定蘋果 × 1：77% < 90%，沒有肉，剩 2 個（設定.yaml 第 21 行）`。

**原本寫死在程式裡，現在可以改的數字**

| 選項 | 預設 | 意思 |
| --- | --- | --- |
| `teleport_auto.critical_below` | 25% | HP 剩這麼少時，任何危險都當成會死 |
| `teleport_auto.heal_anyway_below` | 和 `critical_below` 一樣 | HP 剩這麼少、藥水又幫不上忙時，自己的補血技能只要 SP 夠就放，不看 `sp_above`、`min_sp_after` 和 `only_when_safe`。試煉裡也算，安全時坐下休息不算。寫 `0` 就永遠照自己寫的條件 |
| `teleport_auto.scratch_pct` | 3 | 圍著的怪各打一下，加起來不到最大 HP 的百分之幾就不飛 |
| `teleport_auto.scratch_pct_on_the_way` | 15 | 同上，走去練功地圖的路上 |
| `items.potions.first_trip_pct` | 20 | 還不知道用量的第一趟，藥水最多占負重百分之幾 |
| `items.potions.keep_after_death` | 5 | 復活後補血時每種留幾瓶 |
| `items.boosts` 的 `speed`、`carry`、`syrups`、`syrups_by_hand`、`foe_sp_below`、`foe_syrups` | 見 [§5.13](#513-補血藥水自動選哪種買幾瓶) | 加速藥水和藍色糖漿 |

`config/auto_use.py` 在載入時把每一行寫進原本的 `recovery_items`、`buffs`、`party_skills`、`sit_auto`、`teleport_auto` 和 `lock_map.max_hostiles`，引擎只看這些欄位。其中 `recovery_items` 的 `or_else`（上一條用完才用這一條）、`mine`（排在撿到的食物前面）、`after_skills`（先試幾條補血技能），以及 `sit_auto.always`（一低就坐下），都是由這裡寫成的，不用自己寫。反過來由 `config/in_force.py` 把生效的欄位印成 `auto_use` 的寫法。測試會把 61 份打法檔印出來、關掉內建、再讀回去，結果要一樣。`自動使用清單.txt` 用 `python -m ro_agent.config.in_force` 重做；道具會給什麼狀態、補多少，由 `tools/datagen/build_agent_effects.py` 從 rAthena 的物品表產生。實測見 [自動使用的結果](../28-agent-testing/results/auto-use.md)。

### 5.27 `items.craft_arrows`：用材料做箭

```yaml
plans:
  小弓:
    items:
      craft_arrows: { enabled: true }   # 隨附的設定就是 true，不要就寫 false
```

用弓的職業（弓箭手、獵人、詩人、舞孃和之後的職業）有一招「製作箭矢」，一個材料換幾十到幾千支箭。開著時，agent 自己去學，也自己決定哪些戰利品拿去做、哪些賣掉。哪種材料划算、數字怎麼來，見 [12e](../../1-guide/12-agent-leveling/12e-arrow-crafting.md)。

**學技能。** 找夢羅克舊城的爵納利，交 20 個枯木汁、7 個香菇芽孢、41 個鱗片梗、13 根瑪哪樹枝和 1 瓶紅色藥水。

- `route` 是自動或指定路線時，自己去收集材料。`route` 寫地圖的方案不會為了材料離開你選的地圖，等背包加倉庫湊齊了才跑一趟去學。
- Base 50 以上才去；還是弓箭手的話 Job 要 30 以上。沒錢、組隊中、快要轉職時先不去。
- 方案裡有轉生，Base 又到了 85，就不去了：轉生後再當弓箭手，公會會直接教。
- 需要的材料從當上弓箭手起就留在背包，只留到夠用的數量，多的照樣賣。
- 前後花超過 120 分鐘，或死了 3 次，就先回去練功，6 小時後再試；收到的材料會留著。

**做箭。** 每樣材料都先算一次：做出來的箭在商店要花多少錢，減掉材料能賣多少錢。多賺 30 Zeny 以上才做。

- 在城裡：存倉以後、買箭以前做，補到方案要帶的數量，剩下不夠的才用買的。倉庫裡的材料會先領出來。
- 在野外：散箭剩不到 100 支，又沒有怪在打自己時，用背包裡的材料先做一份，省一趟回城。
- 之後的練功地圖會用到的箭，材料先存進倉庫，一種箭最多留到 3,000 支的量。再多就賣掉。
- 商店沒賣、攻擊又比較高的箭（神之金屬、鋼鐵、神聖）算兩倍價錢，做出來以後會排在同屬性的箭前面射。
- 礦石本來就存倉不賣，要做出兩倍以上的價值才會動用；神之金屬、鋁和其他精煉材料一律不用。
- 你自己在 `sell_whitelist` 或 `each` 寫了怎麼處理的材料，照你寫的做。
- 負重 70% 以上伺服器不讓做，SP 要 10 點。清單連續三次沒有出現，就停 10 分鐘，箭改用買的。

資料由 `tools/datagen/build_agent_arrows.py`（`rules/tables/arrow.json`）和 `tools/datagen/build_agent_skill_quests.py`（`presets/skill_quests.json`）產生。清單和選擇的動作見 [266 §15](266-plugin-ipc-protocol.md)。

### 5.28 `items.refine`：自動精煉

```yaml
items:
  refine: { enabled: true, weapon: safe, armour: safe, beyond_safe: never }
```

`設定.yaml` 的方案預設開啟，單獨用 `control/items.yaml` 時預設關閉。要開 `town_service`，`home` 那個城要有精煉師：普隆德拉、斐揚、艾爾貝塔、朱諾、里希塔樂鎮、艾音布羅克。玩家看的說明和平均花費在 [12i](../../1-guide/12-agent-leveling/12i-refining-and-cards.md)，伺服器規則在 [53a](../../5-research/53-server/53a-refining-and-cards.md)。

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `weapon`、`armour` | `safe` | 精煉到幾。`safe` 是安全值；寫數字就是到那裡，0 是不精煉 |
| `beyond_safe` | `never` | 安全值以上要不要衝。`no_break` 只用不會讓裝備消失的方法，`if_it_pays` 算過划算才衝 |
| `zeny_pct` | `50` | 一趟最多花掉多出來的錢的百分之幾。多出來的錢和 `gear.zeny_pct` 算法相同 |
| `tries_per_trip` | `20` | 一趟最多精煉幾次 |
| `pays_back_hours` | `10` | 〔微調〕`if_it_pays` 要在幾小時內賺回來 |

**什麼時候。** 回城的事都辦完、買完裝備之後。缺補給、裝備壞了、快要轉職時不做；初心者不做。開倉庫時會把要用的材料一起領出來，背包裡要用的也不會先存進去。會失敗的精煉要幾次才成功說不準，所以祝福整疊帶著，材料最多帶 `tries_per_trip` 個。

**先做哪一件。** 武器、鎧甲、盾牌、披肩、鞋子、頭飾。每一件都和商店比：同樣的錢，買得到的下一件加得更多，而且四趟以內存得到錢，這件就先不精煉。已經脫下來的那一件不再比，其他還穿著的照樣比，結果和都穿著時一樣。只加 1 點防禦的不專程跑。

**裝備清單。** 有[職業裝備清單](#519-自動換裝和買裝)時照清單的 `refine`，它只會讓目標變高，要不要超過安全值還是看 `beyond_safe`。清單寫了 `wear_at` 的（沒精煉就不值得穿）放在背包或倉庫也會精煉，排在身上那件前面，但精煉好也贏不了手上武器（手上的好五成以上）的就不做；`wear_at` 超過安全值時，`beyond_safe` 要是 `if_it_pays` 才會做，平均花費不超過四趟存得到的錢就算划算。同一個部位的下一件三小時內就拿得到時，身上這件不精煉。

**等礦石的武器。** 清單上寫了 `wear_at` 的武器已經拿到、神之金屬卻不夠時：

- 存進倉庫的理由寫「要精煉到 +5 才穿，還缺神之金屬 × 5，先存著」。算缺幾個時，背包和倉庫裡的神之金屬、每 5 個原石換 1 個，都先扣掉。
- 不賣，也不算已經換上。手上照穿清單的前一件；前一件也沒有，就先去拿前一件，除非礦石四小時內就打得完。攻擊力看起來比較高也不會提早穿。
- 去打礦石。地點寫在 `ro_agent/gear_goals/ores/oridecon.yaml`，選估計最快的一處，打到夠精煉到 `wear_at` 就回來。時間上限、太危險或怪太痛就不去，都和打裝備一樣（[§5.19](#519-自動換裝和買裝)）。`auto status` 的目標會寫「打怪拿神之金屬（地圖），精煉某某用 2/5 個」。
- 沒有地方打得到時，目標那一行寫缺什麼、為什麼去不了。

神之金屬不用買的：精煉師旁邊的材料商人不賣，只換原石；伊甸園市集的鐵匠多斯一個要 200,000 Zeny，只有星期六晚上十點到星期天開，200 級自己打一小時有 1.7 個左右（用練功點的帳算的，推論）。

**材料。** 一、二級武器的金屬跟材料商人買，神之金屬和鋁用現有的，或拿 5 個原石換 1 個。裝備清單或轉職任務要用的材料不動。濃縮、高濃縮的材料只在安全值以上用。

**鎖定的材料。** 背包裡的材料或鐵匠的祝福只要鎖定（標成最愛），那一種就全部不用，也不去買、換、打，或從倉庫領。只扣掉鎖定的數量不夠：新拿到的會疊進鎖定的那一疊，精煉師拿材料時也不看有沒有鎖定（rAthena `pc_additem`、`clif_parse_refineui_refine`）。拿鎖定的原石去換，client 也會擋。清單的武器在等這種礦石時，理由會寫「神之金屬你鎖定了，不會拿來用」。

**過程。** 走到精煉師旁邊才脫下要精煉的裝備，開視窗，一件一件做完，關視窗，穿回去。伺服器回報的成功率低於 100% 就不做，不只看自己的表。中途暫停或斷線，視窗會先關掉，裝備會穿回去。有一次付錢的結果不明時，不再付下一次，照樣穿好出門。

**`if_it_pays` 怎麼算。** 用逐級的期望值（會爆、會降級都算進去）得到每一級平均要花多少，再乘上「攻擊多幾成就多打幾成的怪、防禦多幾點就少喝多少藥水」，取 `pays_back_hours` 小時的收入來比。這個比例是估的（推論）。還要符合：這次練功已經算得出每小時收支；爆了有東西可以替補；那件沒插卡、沒有評級，也沒有附魔。Base 99 以前能穿的裝備有附加能力時也不衝，裝備清單上的除外：緋紅色武器掉下來就有附加能力。替補是店裡買得到同一件，或背包、倉庫裡有同部位、現在能用的另一件。備用的會留在身上不賣也不存，還不知道划不划算時也先留著。店裡買得到的，爆掉時同一趟會再去買一件。

**不動的。** 鎖定的、`each` 寫過的、壞的、沒鑑定的、租用的、任務要交的、下一個職業用不到的、左手的武器，以及本來就不能精煉的。精煉師不在或視窗打不開，一小時內不再試。連續三次被拒絕，30 分鐘內不再試。

權限是 `act.refine`。遊戲沒有准許，或 client 比較舊沒有精煉視窗時，其他功能照常，只是不精煉。表由 `tools/datagen/build_agent_refining.py` 產生（`rules/tables/refining.json`），算法在 `rules/refining.py`，流程在 `behavior/town/forge.py`、`refine.py`、`anvil.py`。

### 5.29 `items.cards`：自動插卡

```yaml
items:
  cards: { enabled: true, prefer: [海葵卡片], never: [白蟻卡片] }
```

`設定.yaml` 的方案預設開啟，單獨用 `control/items.yaml` 時預設關閉。

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `prefer` | 空的 | 最想插的卡片，寫前面的先插，不在清單裡的也可以 |
| `never` | 空的 | 清單裡有也不要插的 |
| `points` | `15` | 〔微調〕換裝比較時，自己插的卡片一張算幾點攻擊或防禦 |

背包或倉庫有這些卡片，就插進身上裝備的空洞，在精煉前一步做。不用找 NPC，脫下、插上、穿回去。卡片只看 `prefer` 和 `ro_agent/loot/cards.yaml` 手寫的 21 張普通卡片，玩家看的是 `範本/卡片清單.txt`。

- 一把武器有幾個洞就插幾張，附魔的格子不算洞。第一格刻了名字的（打造、任務送的）不插。
- 商店現在就有更好的，或再升 10 級內買得到更好的，那個部位先不插，免得卡片跟著舊裝備浪費掉。別的裝備脫下來插卡時，還穿著的照樣這樣判斷。
- 你加工過的裝備不插，空洞留給你：有評級、有附魔、插了別種卡片，或 Base 99 以前能穿又有附加能力的。精煉到安全值不會失敗，這些裝備照做。`cards.yaml`、`prefer` 和裝備清單 `cards` 裡的卡片當成 ro-agent 自己插的，所以第二個洞會接著插。裝備清單上的武器有附加能力也照插，緋紅色武器掉下來就有。飾品都是你自己戴的，沒有上面那些記號就會插，不想插要鎖定。
- `beyond_safe` 是 `if_it_pays`，而且那件還要往安全值以上衝時，卡片先不插：爆掉會一起沒了，插了卡的也不會拿去衝。衝到目標、算出來不划算，或爆了沒東西替補時才插。
- 裝備清單的 `cards` 先插，還沒拿到的會留著洞，不拿別的卡片去塞。寫了 `card_from` 的會自己去打，見 [§5.19](#519-自動換裝和買裝)。清單的下一件三小時內就拿得到時，那個部位不插。
- 只有 ro-agent 會插的卡片，那件裝備才會被更好的換掉；有其他卡片的照舊不動（[§5.19](#519-自動換裝和買裝)）。關掉 `items.cards` 時，插了卡的全部不動。
- 鎖定的卡片、`each` 寫過的卡片不用。背包裡鎖了一張，倉庫裡同一種的也不領。`each` 寫過、又寫在 `prefer` 的照插。
- 插卡的結果不明時，那一趟不再插別張。
- 權限和精煉一樣是 `act.refine`（遊戲裡寫「精煉、插卡」）。遊戲沒有准許，或 `deny` 寫了它，就不插也不去倉庫拿卡片，其他功能照常。

表由 `tools/datagen/build_agent_cards.py` 產生，會檢查編號、名稱、能插的部位，以及一般的怪會不會掉。流程在 `behavior/town/cards.py`。

### 5.33 弓和專用箭：不用設定，自己配

有四把弓配上專用的箭，遠距離傷害多 50%。隨附方案的 `combat.auto_ammo` 不必改，agent 看手上拿的弓決定。

| 弓 | 箭 | 誰能用 |
| --- | --- | --- |
| 獵人之弓 #1718（Base 33，64,000 Zeny） | 終極獵殺箭矢 #1774 | 獵人和之後的職業 |
| 有洞的獵人之弓 #1726、幻影獵人之弓 #18174 | 終極獵殺箭矢 #1774 | 獵人和之後的職業 |
| 小精靈弓 #1746（Base 100，只有怪會掉） | 守護精靈箭矢 #1773 | 用弓的職業 |

**為什麼排在屬性箭前面。** 復興後的傷害裡，素質那一半永遠是無屬性，屬性箭只讓武器那一半變多；專用箭的 50% 是整下都加。所以只有在無屬性幾乎打不動的八張念屬性圖（`rules/arrow_table.py` 的 `GHOSTS`）才先射屬性箭。數字和算式見 [career-archer](../28-agent-testing/results/career-archer.md)。

**去哪裡買。** 只有茉拉的箭筒製作師（`mora 106 117`，選單第 2 項）有賣，一支 5 Zeny。

- 背包加倉庫剩不到 500 支才去，一次買 1,000 到 6,000 支，最多花掉可用錢的三分之一。
- 和去別城買裝備用同一套條件：Base 到 `gear.other_towns_from_level`、有免費傳送師、存檔點在普隆德拉或依斯魯得，而且有蝴蝶翅膀回得來。關掉買裝備（`gear.zeny_pct: 0`）就不會去。
- 正在存轉職的錢、試煉前，或負重剩不到 200 時不去。沒買到就一小時後再試，這段時間照原本的清單射。
- 多的存進倉庫，每趟帶 2,000 支出門（用得快就照用量多帶），不會賣掉。

**什麼時候不管。** 你在自己的方案或 `each` 寫了 `auto_ammo`，就照你寫的，一支都不換。

資料由 `tools/datagen/build_agent_arrows.py` 從 rAthena 的 `item_combos.yml` 和 `npc/re/merchants/quivers.txt` 產生。程式在 `behavior/shafts.py`（選箭）和 `behavior/town/far_arrows.py`（去買）。

### 5.34 `items.craft.brew`：用藥草做藥水

```yaml
plans:
  小鍊:
    items:
      craft: { brew: true, old_pharmacist: true }   # 隨附的設定都是 true，不要就寫 false
```

鍊金術師、創造者、基因學者、生命締造者學了「配藥」（#228）以後，可以拿一個藥草做一瓶藥水，有機會失敗。開著時，撿到的藥草要不要留、做哪種、做好是賣掉還是自己喝，都由 agent 決定。每種藥水的材料、成功率和賺多少見 [12k §6](../../1-guide/12-agent-leveling/12k-crafting-npcs.md#6-鍊金術師系自己做藥水)。

**藥草從哪裡來。** 沒有商店賣藥草，全靠打怪和打草。平常練功撿到的不多，想專程去打，用隨附的「採藥草」方案（[§5.18](#518-route-寫地圖單張地圖練功和打寶) 最後面）。所以學會配藥以後，藍色、白色、黃色藥草和雪勒結晶不再當補品吃掉，也不賣，先存倉庫。任務和裝備清單要用的藥草照樣留給任務。

**賣掉還是喝掉。** 兩種都算過，選比較值錢的：

- 賣：商店的收購價，加上「高價賣出」的加成。
- 喝：同樣的補血量，在城裡買最便宜的那種要花多少錢。補太少的當 0。

白色藥水賣 600 到 744 Zeny，同樣的補血量用白色糖漿只要兩百多，所以白色和藍色都是做來賣，賣的錢拿去買糖漿。有說明書以後，撿到的白色、藍色藥水也一起賣。你在自己的方案寫了要帶幾瓶白色藥水，就照你寫的留著喝。

**什麼時候做。** 每次回城，存倉以後、買補給以前。剛回城時背包通常太重，藥草拿不出來，所以戰利品賣掉以後會再去一次倉庫拿，一趟最多來回三次，賺不到這段路的錢就不去。平均一瓶比直接賣藥草多賺 30 Zeny 以上才做，一次最多 200 瓶，大約兩分鐘；SP 用完也先停，剩的下次再做。負重做到 85% 為止，因為 90% 以上什麼技能都放不出來。成功率照伺服器的公式，用當下的 DEX、LUK、INT、Job 等級和技能等級算。清單連續三次沒有出現，就停 10 分鐘。

**說明書、藥缽和空藥瓶。** 分在兩個城賣，坐免費傳送師去：

| 東西 | 價錢 | 在哪裡 |
| --- | --- | --- |
| 空藥瓶 #1093 | 10 | 吉芬 `geffen_in 171 123` 的道具商人 |
| 藥缽 #7134 | 8 | 艾爾帕蘭 `alde_alche 24 188` 的公會銷售員，用對話買 |
| 一般藥水製作說明書 #7144 | 100,000，只買一次 | 同上 |

- 倉庫裡的藥草做出來，扣掉說明書和跑這趟的時間還有賺才去。大約是 70 個藍色藥草，或 250 個白色藥草。已經有說明書的，補瓶子和藥缽只要賺回路費就去。
- 瓶子和藥缽一次買 100 到 300 個。每去一個城用掉一個蝴蝶翅膀；身上只有一個時，這趟先買瓶子，下一趟再去買藥缽和說明書。
- 對話買東西只付一次。付了錢背包卻沒看到，不會再付第二次，這一趟就算了，一小時後再看。
- 條件和去別城買裝備一樣：Base 到 `gear.other_towns_from_level`、有免費傳送師、存檔點在普隆德拉或依斯魯得、回得來。

**賣自己做的藥水。** 做出來的藥水帶著製作者的名字，客戶端本來把它當成貴重品，不讓程式賣。現在製作者就是自己這個角色時才放行；別人做的、打造的武器照樣不賣。舊的客戶端做得出來，但是賣不掉，藥水會堆在倉庫。

**什麼時候不管。** 你在 `sell_whitelist`、`each` 或分類寫了某種藥草怎麼處理，那種就照你寫的。`goal.stock` 寫了的藥草也不會拿去做，因為做了就永遠湊不齊。所以「採藥草」方案跑的時候只存不做，湊齊後換到 `then` 寫的方案才開始做。`then` 空白就停在城裡，藥草留在倉庫。

**不會配藥也能換：`craft.old_pharmacist`。** 艾爾貝塔 `alberta_in 16 28` 的老藥劑師收 2 個藍色藥草、1 個空瓶（#713）和 30 Zeny，給 1 瓶藍色藥水。哪個職業都行，也不會失敗。扣掉瓶子和工錢，一個藥草值 1,035 Zeny，有 10 級「高價賣出」是 1,335；直接賣只有 30。隨附的設定是 `true`，開著時：

- 藍色藥草不賣也不吃，先存倉庫。空瓶一起留，留到 100 個為止。撿東西時照上面的價錢算。
- 夠做 10 瓶才去，而且扣掉成本以後，要比同樣三分鐘打怪賺的再多 1,500 Zeny。
- 回城時從倉庫領藥草和空瓶，不夠的瓶子在平常補給的商店買（一個 400 Zeny），再坐免費傳送師過去。對話選「能做多少就做多少」，用蝴蝶翅膀回來，把藥水賣掉。
- 一趟最多用負重上限的 25% 和一半的可用 Zeny。背包被戰利品塞滿、領不出藥草時，賣完東西再去倉庫，最多三次。
- 只付一次錢。話說完了背包沒有多出藥水，藥草就放回倉庫，一小時後再看。
- 他會收走背包裡所有的藍色藥草，所以藥草被鎖定時不去。任務或裝備清單要用的，會先扣掉。
- 會配藥的鍊金術師兩邊都算：自己做一瓶賺的，要比交給他多才自己做。
- 換來的藥水只賣這一趟做的份，原本就有的不動。你在方案裡寫了要帶藍色藥水，就不賣；自己把 `好補品` 寫成 `store`，就照那一類的上限留 20 瓶，多的才賣。

下面任何一種情形，這個開關不作用，藍色藥草照其他藥草處理：

- Base 還沒到 `gear.other_towns_from_level`，或沒有免費傳送師。
- 存檔點不在普隆德拉或依斯魯得。隨附方案的 842 個練功階段有 21 個在夢羅克存檔，那時不去。
- 你在 `each`、`sell_whitelist` 或分類寫了藍色藥草怎麼處理，或 `goal.stock` 要藍色藥草（「採藥草」方案的 21 個階段）。

程式在 `rules/pharmacist.py`、`behavior/town/blue_herbs.py`（值多少、留不留）和 `behavior/town/pharmacist.py`（跑這一趟）。

配藥的程式在 `rules/brewing.py`（配方和成功率）、`behavior/town/brews.py`（留什麼、做幾瓶）、`behavior/town/brewing.py`（動手做和去買）。公式來自 rAthena `src/map/skill.cpp` 的 `skill_produce_mix`，配方來自 `db/re/produce_db.txt`。

### 5.35 `story_quests`：做各章的劇情任務

```yaml
plans:
  全自動:
    route: 自動
    story_quests: true        # 預設是 false
```

高等級的地圖和經驗最多的每日任務，要先做完那一章的劇情才接得到。打開以後 ro-agent 會自己一段一段做。只在一個人練的時候做，正要轉職時不做。只想做某幾章就列出來：

```yaml
story_quests: { chapters: [EP14.3 夢羅克], max_deaths: 2 }
```

| 欄位 | 預設 | 作用 |
| --- | --- | --- |
| `enabled` | `false` | 要不要做。寫了 `chapters` 就算打開 |
| `chapters` | `[]` | 只做這幾章。要先做完別章才接得到的，那幾段也會做。`[]` 是全部，等級低的章先做 |
| `never` | `[]` | 不要做的章，或其中一段。接在它後面的也就做不到了 |
| `done` | `[]` | 自己手動做過的章，或做到哪一段。會從下一段接下去 |
| `errands` | `worth` | 故事裡每天可以重做的跑腿、收集和一個人打得完的副本。`worth` 經驗有升一級的 `worth_pct`（2%）以上才做；`all` 等級符合的都做；`off` 不做 |
| `from_zeny` | `50000` | 可用的錢加上要賣的東西有這麼多才出發 |
| `max_min` | `120` | 一段最多連續做幾分鐘，超過就先回去練功 |
| `max_deaths` | `3` | 同一段倒下幾次就先放著，升 `again_after_levels`（3）級以後再試 |
| `try_again_hours` | `6` | 沒做成的，幾小時後才再試 |

章和每一段的名稱、等級、經驗、做完打開什麼，都列在 `範本` 資料夾的 `劇情任務.txt`。名稱寫錯，載入時會告訴你。

**順序。** 做到一半的先做完。其他的照章的等級，同一章照先後。等級還不到的那一段會先跳過，去練功或做別章。伊甸園的課程排在劇情前面，學技能的任務和[裝備清單](#519-自動換裝和買裝)上的東西又排在伊甸園前面。想早點開始劇情，可以先關掉裝備清單（`items: { gear: { goals: false } }`）。

**後面的每日討伐是另一個開關。** 要 [`exp_quests: true`](#521-exp_quests順路接經驗任務) 才會接。需要劇情的那幾個，劇情沒做完不會跑去問；劇情是自己手動做的，就在 `done` 寫那一章，只開 `exp_quests` 也有效。

**做過的怎麼記。** 和伊甸園一樣，伺服器不會告訴客戶端哪些做完了，所以記在 `紀錄/characters/` 裡那個角色的檔案，做到第幾步也記在那裡。檔案不見時，任務視窗裡有後面幾段的任務，就知道前面的做完了；看不出來的會從頭問 NPC 一次。

**滿級以後** 還是會做，因為做完會打開地圖和每日任務。每天重做的跑腿就不做了，除非寫 `errands: all`。

要組隊才進得去的副本、要打王或要別人幫忙的劇情沒有做。資料在 `ro_agent/story_quests/*.yaml`，寫法見 [README](../../../ro_agent/story_quests/README.md)，做了哪些章見 [288 §4](../28-agent-testing/288-twro-quests-round.md)。

### 5.36 `styles`：各流派的地圖、怪、配點和裝備

`route: 自動` 和 `build: 弓箭` 會選好的東西，都可以在方案裡自己寫。最快的做法是抄 `範本/職業/<四轉>.yaml`：裡面的 `styles` 就是程式會自己選的內容，改哪一行，就只有那一行照你的。

```yaml
plans:
  風鷹狩獵者:
    job_change: 風鷹狩獵者
    route: 自動
    build: 弓箭                    # 用下面叫「弓箭」的那一章
    styles:
      弓箭:
        maps:                      # 每個等級去哪裡、打什麼、帶什麼箭
          弓箭手、獵人、神射手、遊俠、風鷹狩獵者:
            - { levels: [40, 62], map: xmas_dun01, monsters: ["綠餅人 #1265", "甜餅人 #1246"], arrows: ["風靈箭矢 #1755"] }
        points:                    # 素質和技能，由上往下、由左到右點
          獵人:
            stats: [{ dex: 40, agi: 30 }, { dex: 60, agi: 50 }]
            skills: [{ 二連矢: 5, 鶚梟之眼: 3 }, { 二連矢: 10 }]
        gear:                      # 幾級要換什麼裝備
          - { level: 60, slot: 武器, item: "獵人之弓 #1718", refine: 5 }
```

| 欄位 | 意思 | 沒寫的部分 |
| --- | --- | --- |
| `maps` | `levels: [40, 62]` 是 40 級去、62 級換下一張，276 是沒有上限。`monsters` 前面的先打，別的被打才還手，`[]` 是除了王都打。`avoid` 不主動打，被牠打到就飛走。`arrows` 最多兩種 | 沒寫到的等級照內建的路線 |
| `points` | `stats`、`skills` 的數字是點到多少，點過的跳過，同一個可以寫好幾次 | 沒寫的職業，或只寫了 `stats` 沒寫 `skills`，照內建的 |
| `gear` | `level` 起要換上 `slot` 部位的 `item`。`until` 是用到幾級，`refine` 精煉到多少，`cards` 想插的卡片 | 整個部位都沒寫才照內建的；寫了一件，那個部位就只看你寫的 |
| `like` | 這一章是自己取的名字時，寫它照哪個內建流派打 | 內建流派的章不用寫 |

- **用哪一章看 `build`。** 寫 `自動` 或空白時，用最後一個職業的第一個流派。其他章只檢查寫法，不會用到。
- **職業的寫法。** 幾個職業一樣就用頓號隔開。`魔法師` 連轉生後的進階魔法師也算；兩個要不同，就把 `進階魔法師` 另外寫一行。三轉分成兩種：`盧恩騎士` 兩種都算，`盧恩騎士（進階職業轉的）` 只算轉生過的。
- **`maps` 只在 `route` 是 `自動`、路線名字、`單地圖練功` 或 `單地圖打寶` 時有用。** `單地圖…` 的 `maps` 是每個等級待在哪一張。`route` 自己寫了地圖（[§5.18](#518-route-寫地圖單張地圖練功和打寶)）就不看 `maps`，載入時會提醒。
- **換了 `map` 要一起換 `monsters`。** 不住在那張地圖的怪會略過並提醒；整個刪掉 `monsters`，就由它照那張地圖選。
- **`gear` 寫清單裡有的裝備，取得方法照舊**（買、打、任務、製作）。清單沒有的，城裡有賣就去買；沒有賣的會提醒「不知道要從哪裡拿」，拿到了才穿。
- 自己寫的 `growth_plan`、`items`、`monsters`、`combat` 還是優先。
- 「檢查設定」會列出哪幾項照你改的。從範本抄過來沒改，就不會有這一段。

**怎麼做到「沒改就一樣」。** `config/own_styles.py` 把每一行和內建的表（`routes.json`、`one_map.json`、`builds.json`、`gear_goals.json`）比對，一樣就用原來那一份，不一樣的欄位才蓋過去。`tests/unit/config/test_own_styles.py` 拿 20 個職業、每個三種方案、每個流派，比較有寫和沒寫 `styles` 載入後的設定、配點、路線和裝備目標，全部相同。範本由 `tools/datagen/build_agent_careers.py` 產生，內建的表改了，範本會跟著改。

「照職業建立」只把選到的流派抄進 `設定.yaml`，其他流派留在範本裡。

### 5.37 還寫在程式裡的數字

玩家會想改的數字都搬進設定檔了（§5.24）。`behavior/` 和 `rules/` 裡還有 858 個（2026-12-30），用 `python tools/datagen/list_agent_numbers.py` 可以列出來，加 `--all` 會連註解一起印。

| 種類 | 個數 | 為什麼不做成設定 |
| --- | ---: | --- |
| 等待時間 | 294 | 等伺服器回答、等畫面更新的時間。改短會重複送封包，改長只會變慢 |
| 重試次數 | 83 | 被拒絕幾次就換別的做法。改大會卡在原地 |
| 遊戲資料和伺服器規則 | 146 | 技能、狀態、物品的編號，手續費，伺服器規定的等級。改了就和伺服器對不上 |
| 距離和走法 | 110 | 封包和地圖格子決定的，例如幾格內才算站在 NPC 旁邊 |
| 任務的步驟 | 90 | 照任務劇本走的次數和編號 |
| 估算用的係數 | 96 | 拿實測校過的公式（[152](../../1-guide/15-agent-routes/152-map-yields.md)）。只改一個，估出來的數字就不準 |
| 一次做多少、記多少 | 7 | 一次送幾個點數、畫面列幾個名稱 |
| 細部判斷 | 32 | 還是會影響打法，只是差別很小，例如 SP 放不出四次技能就算沒力氣再打。有人需要時再搬 |

新增數字時先想它屬於哪一種。玩家可能想改的，直接寫進 `config/models.py`；其他的寫在程式裡，再跑一次上面的指令。出現「還沒分類」就把名稱補進那支程式，`tests/unit/config/test_agent_numbers.py` 會檢查。

### 5.38 更新後告訴玩家有哪些新選項

更新不會動玩家的 `設定.yaml`，所以新選項要另外告訴他們。`開始.cmd` 開始時會比對上次看過的選項，有新的就列一次：

```text
更新以後，「設定.yaml」多了 106 個可以寫的選項。你的檔案沒有改過，沒寫的都照預設值，不用做什麼。
  物品（items） › 精煉（refine）：防具多幾點才去煉（least_points）
  …
每一個的意思、預設值和寫法在「範本」資料夾的「全部選項.yaml」。這段話只會出現一次。
```

- 看過的選項記在 `紀錄/seen_options.json`。刪掉它，下次會再說一次。
- 第一次玩的人不會看到。壓縮檔裡本來就有 `設定.yaml`，所以是看 `紀錄` 裡有沒有遊玩留下的東西來分辨（`home.py` 的 `is_new`）。
- 這個功能推出前就有 `設定.yaml` 的人，拿 `presets/options_before.json` 比對。這份清單固定是推出前的選項，以後加選項不用改它。
- 〔微調〕的只說有幾個，不列名稱。整章都是新的，只列那一章的名稱。
- 程式在 `config/new_options.py`，選項從 `config/models.py` 讀，加了新的就會自動出現。

### 5.39 誰還要這件東西

背包裡的一件東西可能有好幾個人要。`behavior/claims.py` 是唯一回答「誰要、要幾個」的地方，每次現算，不寫檔：

| 來源 | 要幾個 | 從哪裡來 |
| --- | --- | --- |
| 任務要用（`QUEST`） | 全部 | 正在做的任務，和等著開始的劇情。留在身上 |
| 裝備清單（`LIST`） | 有數字 | 缺的裝備要用什麼材料做（`items.craft`） |
| 之後的轉職（`JOB`） | 有數字 | 還沒轉的職業，任務會要的材料 |
| 目標數量（`GOAL`） | 全部 | 玩家寫的 `goal.stock` |
| 技能任務（`SKILL`） | 有數字 | 「製作箭矢」「大聲吶喊」這類任務要的材料 |

會把東西用掉的步驟都問這裡：

| 步驟 | 怎麼用 |
| --- | --- |
| 撿 | 有人要就一定撿，不看值不值錢 |
| 賣給商店、從倉庫拿出來賣 | 有數字的留夠，多的照設定賣。`JOB` 和 `SKILL` 各自會交出去一份，兩邊都要時加起來留 |
| 做箭、做藥水、吃 | 有人要就不用。做箭也不會從倉庫把它拿出來 |
| 喝商店沒賣的草藥 | 有人要就不喝，`JOB` 和 `SKILL` 要的留夠後，多的照喝 |
| 喝商店買得到的藥水 | 照喝，不會有藥水卻死掉 |
| 精煉、插卡 | 只有 `LIST` 要的，留夠後剩下的可以用。其他人要的不碰，`LIST` 同時也要的一樣不碰。玩家鎖定的也不碰。劇情還沒開始時先不算，那可能要等好幾週 |
| 羅札納賺船票 | 有人要就不賣 |

- **每一筆分開列。** 同一件東西可能兩邊共用，也可能各要一份，所以清單只列出來，由問的人決定要加起來還是只看其中一筆。
- **倉庫沒開過就不當作有。** 清單只說誰要幾個。手上有幾個由問的人自己數，沒開過的倉庫算 0，結果是多留，不會誤賣。
- **`stock.is_wanted` 還在用**：「一定撿」和「回城存倉」問的是玩家寫了什麼，不是東西能不能用掉。
- 要加一種新的來源，加在 `claims.py` 一處就好。`tests/unit/town/test_claims.py` 會拿每一種來源去對每一個步驟。

## 6. JSON Schema 編輯器防呆、載入驗證與熱重載

1. **解析與結構驗證。** 使用 YAML 1.2，限制巢狀深度及展開後大小，拒絕重複鍵、自訂標籤和非預期型別。各覆寫檔先依部分欄位 Schema 驗證，再對合併結果檢查必填、未知鍵、上下限與循環。VS Code 提示只是輔助。保留 file、line、column 與合併來源。
2. **型別。** `keep_sp`、`hp_below` 這類資源門檻允許非負整數（絕對量）或符合 `^(100|[1-9]?[0-9])%$` 的字串（比例）。`*_pct` 固定為 0～100 整數，不接受百分號。計數只接受非負整數，布林只接受 true／false。空陣列寫 []，空字典寫 {}。回城門檻依 [263 §11](263-client-agent.md) 的伺服器上限驗證。
3. **名稱與細分權限比對。** 依 [266 §8](266-plugin-ipc-protocol.md) 批次解析並保留每筆來源。物品同名或名稱拼錯須修正，怪物同名則代表全部；目錄有但尚未學會則保留為休眠規則。將選用功能與 [262 §3](262-client-plugin-platform.md) 的細分授權（如 `act.shop.buy`／`sell`／`repair`、`act.storage.deposit`／`withdraw`、`act.allocate.stat`／`skill`）逐項比對。未啟用的選配不要求授權。必要功能缺失時禁止主動執行。哪個功能要哪一項、`deny` 能不能只關掉它，都在 `ro_agent/src/ro_agent/config/needs.py` 的表，新功能要加一列。
4. **原子換版與模式切換。** `/agent reload` 先在 `ro-agent` 完成解析與驗證；錯誤時保留原有效版並顯示差異，首次載入失敗不派送。從 `開始.cmd` 開的遊戲，`deny`、`spending` 改了也在這時生效（[262 §3.1](262-client-plugin-platform.md)）。同模式且在已授權限與宿主支出上限內修改門檻、技能順序、雜物清單或買水數量時，無未決消耗即可透過 [266 §7](266-plugin-ipc-protocol.md) 的 `profile.commit` 原子換版免彈窗；有未決消耗則待對帳後再重驗。由 `observe → active` 時，`ask_in_game` 是 `true` 或沒有用 `--plugin-policy`，仍須玩家於宿主明確確認，並另取租約；由 `active → observe` 或撤權則先立即降權停派，不等待未決對帳。設定檔監看只提示，不自動擴權。重載耗時待量測。
5. **驗收。** 所有隨附範本都要通過解析、Schema 及合併檢查。負例包含 null 清單、重複鍵、同名技能、循環引入、超額支出及回覆遺失。確認錯誤位置與原版保留。

---

## 7. 相關文件

- [261 Client Game API](261-client-game-api.md)：本機 NDJSON IPC、`query.resolve_name` 名稱查表與操作票據契約
- [262 Client 外掛平台](262-client-plugin-platform.md)：方案 B 獨立子程序管理、`plugin.json`、宣告式面板代繪與控制租約
- [263 自動遊玩外掛規格](263-client-agent.md)：外部 `ro-agent` 決策狀態機、尋路、喝水、撿物與補給對帳邏輯
- [264 職業成長打法](264-agent-job-profiles.md)：20 條職業路線設計依據（對應 `presets/jobs/*.yaml`）
- [558 OpenKore 研究筆記](../../5-research/55-upstream/558-openkore/config-and-tables.md)：上游 `upstream/openkore/control/` 分檔模型考據
