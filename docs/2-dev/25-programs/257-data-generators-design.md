# 257 資料產生器與輔助腳本設計

`tools/` 底下的 Python 腳本把遊戲資源、rAthena 資料和翻譯表轉成 client、server 能直接讀的檔案，另外還有材質放大、文件、測試和圖示的工具。這份列出每支腳本讀什麼、產生什麼、給誰用、完整參數，以及執行順序。C++ 執行檔的參數在 [108 命令列參考](../../1-guide/108-command-line-reference.md)。

- [§3 `tools/datagen`](#3-toolsdatagen)：遊戲資料表、協定程式碼
- [§4 `tools/twro_text`](#4-toolstwro_text)：中文名稱與對話
- [§5 `tools/hd`](#5-toolshd)：HD 材質包
- [§6 `tools/docs`](#6-toolsdocs)、[§7 `tools/release`](#7-toolsrelease)：文件與公開版
- [§8 `tools/mcp`](#8-toolsmcp)、[§9 `tools/testing`](#9-toolstesting)、[§10 `tools/skill_cases`](#10-toolsskill_cases)：控制 client 與測試
- [§11 `tools/icons`](#11-toolsicons)：程式圖示

## 1. 用途、需求與設計

### 1.1 為什麼先轉成表

client 需要的資料散在很多地方：twRO 的 `.lub` 和 GRF、rAthena 的 YAML 和 NPC 腳本、參考專案的 JavaScript 表。讓 client 啟動時直接讀這些來源，就得內建 Lua VM、YAML 和 JavaScript 解析器，每次啟動還要重做一次。

所以用腳本先轉好：

- 大表用 TSV 或 JSON，client 啟動時讀。
- 小而固定、不含遊戲原始資料的表產生成 C++ `.inc`，編譯進執行檔。
- ro-agent 的表是 JSON，打包時一起裝進程式。產生器只寫資料，欄位的意思和型別寫在手寫的 Python 模組裡（[§1.5](#15-ro-agent-的資料表)）。
- 封包結構由一份 YAML 產生 C++ 和 C# 程式碼，兩邊不會各寫各的。

### 1.2 需求與限制

| 項目 | 內容 |
| --- | --- |
| Python | 3；HD 材質包使用 3.12 的虛擬環境 |
| 標準函式庫以外的套件 | `gen_packets.py` 要 PyYAML；`make_icons.py`、`refactor_baseline.py`、`build_job_guide.py` 和部分截圖腳本要 Pillow；`build_hd_pack.py` 要 torch（CUDA）、spandrel、Pillow、numpy、scipy |
| 本專案工具 | `ro_grf_tool`、`ro_lub_dump`，見 [256](256-command-line-tools-design.md) |
| 資源 | `assets/twro/` 的 `data0.grf`、`event.grf`、`data.grf` 和 `System/` |
| 上游 | `upstream/` 的 rAthena、Hercules、roBrowserLegacy、rustnarok-client submodule |
| 不進 Git | 從遊戲資源產生的表（`build/*.tsv`、`appearance_db.json`）和 HD 材質包 |

Windows 上請先設定 UTF-8，否則韓文路徑和中文輸出可能出錯：

```powershell
$env:PYTHONUTF8 = 1
```

多數產生器把資料寫到 stdout、統計寫到 stderr，用 `>` 存檔。Windows PowerShell 5.1 的 `>` 會存成 UTF-16，client 讀不懂，請用 PowerShell 7 或 Git Bash。

### 1.3 主要資料結構

| 檔案 | 格式 |
| --- | --- |
| `appearance_db.json` | 一個 JSON 物件：部件、調色盤、物品、技能、狀態、特效、NPC 與魔物的圖 |
| `*_db.tsv`、`world_info.tsv`、`ui_partials.tsv` | UTF-8、Tab 分隔。種類多的表用第一欄標明種類，例如 `map`、`link`、`npc` |
| `ro_lub_dump` 的 JSON | table 是 `[[鍵, 值], …]`，非 ASCII 字串是 `{"bytes_hex": "…"}`；由 `tools/datagen/lub_json.py` 解碼 |
| `protocol/packets.yaml` | 封包名稱、編號、長度和欄位，格式寫在檔案開頭 |
| `ro_agent/src/ro_agent/rules/tables/*.json` | 一個 JSON 物件：`made` 寫是哪支產生器做的，其他每個鍵是一張表，格式見 §1.5 |

twRO 的文字編碼不只一種：GRF 路徑是 CP949，多數 `.lub` 文字是 CP950，`iteminfo_new.lub` 是 UTF-8。`ro_lub_dump` 不猜編碼，由各腳本依檔案決定。

### 1.4 設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 一支腳本只產生一個表 | 資料壞掉時知道該重跑哪一支，不必全部重做 |
| 解析 rAthena 腳本時跟它的讀檔順序一致 | `npc:`、`delnpc:`、`import:` 的順序會改變結果。只掃資料夾會列出伺服器沒載入的 NPC |
| 缺資料時列出來，不補假值 | 讀者看得到是 twRO 沒有，還是腳本漏掉 |
| 會進 Git 的產物提供 `--check` | 抓得到「來源改了、產物忘記重做」的情況 |
| 測試資料自己造 | 沒有遊戲資源的電腦也能跑自動測試 |

`gen_skill_action.py` 和 `gen_weapon_action.py` 的產物也進 Git，但目前沒有 `--check`，要自己重新產生後用 `git diff` 看。

### 1.5 ro-agent 的資料表

`tools/datagen/build_agent_*.py` 從資料庫算出 19 張表：裝備、武器、弓、卡片、精煉、箭矢、箭筒、食物、加速藥水、技能條件、存倉分類、不能存倉的物品、收購價、狀態效果、練功地圖、地圖名稱、單程地圖、寬傳點，還有免費傳送師的選單。2026-12-30 以前產生的是 Python 程式碼，現在分成兩個檔：

| 檔案 | 誰寫 | 內容 |
| --- | --- | --- |
| `rules/tables/<名稱>.json` | 產生器 | 只有資料，不要手改 |
| `rules/<名稱>_table.py`（傳送師的在 `behavior/town/`） | 人 | 每個欄位的意思、型別，把 JSON 轉成程式用的 `NamedTuple`、`dict`、`frozenset` |

其他程式一律從 `<名稱>_table.py` 匯入，不直接讀 JSON。

- **寫檔**：產生器都呼叫 `tools/datagen/agent_tables.py` 的 `table()`。一列有好幾個值的，一列一行；只有單一值的，排滿 116 個字元才換行。資料庫更新時，`git diff` 看得出是哪一列變了。
- **讀檔**：`rules/tables/__init__.py` 的 `read()`。打包用的 `--collect-data ro_agent` 會把 JSON 收進執行檔。
- **一列的順序就是 `NamedTuple` 欄位的順序**。加欄位時兩邊要一起改，沒有預設值的欄位少給了，匯入時就會出錯。
- **過期檢查**：JSON 在匯入模組時就讀完了，產生器開始記錄讀過哪些檔案時已經看不到它。所以 `agent_stamps.py` 看到 `<名稱>_table.py` 就把同名的 JSON 一起算進去。
- **速度**：讀 JSON 比匯入編好的 Python 慢，最大的 `gear` 從 6 毫秒變成 14 毫秒，`grounds` 從 4 毫秒變成 11 毫秒，其他各多約 2 毫秒以內。整個 `ro_agent.app` 的匯入時間量不出差別，約 0.42 秒。

改的時候用一支暫時的比對程式，把改前改後每個公開名稱的值、型別和順序全部列出來比，62 個名稱沒有一個不同。

## 2. 執行順序

### 2.1 相依圖

```mermaid
flowchart TB
    subgraph TOOLS["工具"]
        GT["ro_grf_tool"]
        LD["ro_lub_dump"]
    end
    RES["twRO 資源"] --> GT
    RES --> LD
    RA["upstream/rathena"]
    RB["upstream/roBrowserLegacy"]

    GT --> APP["build_appearance.py<br/>appearance_db.json"]
    LD --> APP
    RB --> APP
    RA --> APP
    LD --> UIP["build_ui_partials.py<br/>ui_partials.tsv"]
    RA --> UIP
    APP --> UIP
    TT --> UIP
    LD --> Q["quest、pet、hat、<br/>shop_enchant 四張表"]
    RA --> D["item_delay、mob_element"]
    LD --> WI["build_world_info.py<br/>world_info.tsv"]
    RB --> WI
    RA --> WI
    WI --> WP["build_warper_npc.py<br/>warper_tw.txt、tables/warper.json"]
    RA --> WP
    WP --> MN["build_map_npcs.py<br/>map_npcs.tsv"]
    RA --> MN
    RA --> MD["build_mob_drops.py<br/>mob_drops.tsv"]
    APP --> TT["build_twro_text.py<br/>twro_text.tsv"]
    TB["tables/*.tsv 翻譯"] --> TT
    LD --> TT

    APP --> CL["ro_client"]
    UIP --> CL
    Q --> CL
    D --> CL
    WI --> CL
    MN --> CL
    MD --> CL
    TT --> CL
    WP --> SV["ro_server"]
    APP --> ST["ro_studio"]

    APP --> SL["skill_sweep_list.py<br/>skill_list.tsv"]
    RA --> SL
    SL --> CASE["gen_skill_cases.py<br/>cases.json"]
    UIP --> CASE
    CASE --> SW["skill_sweep.py"]
    CL --> SW
```

協定程式碼是另一條線，順序獨立：

```mermaid
flowchart LR
    RH["rAthena 封包標頭"] --> GL["gen_packet_lengths.py"] --> PL["packet_lengths_20260219.txt"]
    Y["protocol/packets.yaml"] --> GP["gen_packets.py"] --> CPP["packets_gen.hpp／.cpp"]
    GP --> CS["Packets.g.cs"]
    PL --> CK["check_packet_lengths.py"]
    Y --> CK
    PL --> RUN["ro_client、ro_connect_test、ro_server"]
```

### 2.2 從零產生 client 的全部資料

先建好兩支工具（在 `build/tools/Release/`）。`python tools/datagen/build_tables.py` 會照順序做完全部，`--check` 先看缺什麼，`--only 表名` 只做一張。安裝好的 `dist/tools/` 裡也有一份（[110 §5](../../1-guide/110-dist-layout.md#5-重做資料表的工具)）。

它執行的就是下面這些指令，要單獨跑時在 repo 根目錄依序執行。外觀表的指令比較長，見 [103 §5](../../1-guide/103-tools-usage.md#5-build_appearancepy產生外觀表)。下面是 Bash 寫法。

```sh
export PYTHONUTF8=1

# 1. 只需要資源或 rAthena 的表，彼此沒有先後
python tools/datagen/build_quest_db.py --lub-tool build/tools/Release/ro_lub_dump.exe \
  assets/twro/System/OngoingQuestInfoList_True.lub > build/quest_db.tsv
python tools/datagen/build_hat_effects.py --lub-tool build/tools/Release/ro_lub_dump.exe --grf assets/twro/data.grf > build/hat_effect_db.tsv
python tools/datagen/build_pet_db.py --lub-tool build/tools/Release/ro_lub_dump.exe --grf assets/twro/data.grf \
  --evolution assets/twro/System/PetEvolutionCln.lub > build/pet_db.tsv
python tools/datagen/build_shop_enchant_db.py --lub-tool build/tools/Release/ro_lub_dump.exe --grf assets/twro/data.grf \
  --item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/rathena/db/re/item_db_etc.yml \
  --item-db upstream/rathena/db/re/item_db_usable.yml > build/shop_enchant_db.tsv
python tools/datagen/build_item_delays.py --rathena upstream/rathena > build/item_delay_db.tsv
python tools/datagen/build_mob_elements.py --rathena upstream/rathena > build/mob_element_db.tsv

# 2. 世界地圖與導航，約 1 分鐘
python tools/datagen/build_world_info.py --lub-tool build/tools/Release/ro_lub_dump.exe --grf-tool build/tools/Release/ro_grf_tool.exe \
  --grf assets/twro/data.grf --system assets/twro/System --robrowser upstream/roBrowserLegacy \
  --rathena upstream/rathena --import ro_server/data/import --gat-grf assets/twro/data0.grf --gat-grf assets/twro/event.grf \
  --gat-grf assets/twro/data.grf > build/world_info.tsv

# 3. 傳送 NPC 腳本，再產生小地圖的 NPC 表
python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv
python tools/datagen/build_map_npcs.py --rathena upstream/rathena --import ro_server/data/import --out build/map_npcs.tsv

# 3b. 伺服器和遊戲檔不同的可走格
python tools/datagen/build_server_cells.py --grf-tool build/tools/Release/ro_grf_tool.exe --rathena upstream/rathena \
  --gat-grf assets/twro/data0.grf --gat-grf assets/twro/event.grf --gat-grf assets/twro/data.grf > build/server_cells.tsv

# 4. 外觀表完成後，產生中文名稱與對話，再產生物品說明
python tools/twro_text/build_twro_text.py --lub-tool build/tools/Release/ro_lub_dump.exe \
  --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena \
  --appearance build/appearance_db.json --out build/twro_text.tsv --report build/twro_gaps/no_twro_name.tsv
python tools/datagen/build_ui_partials.py --lub-tool build/tools/Release/ro_lub_dump.exe --system assets/twro/System \
  --grf-tool build/tools/Release/ro_grf_tool.exe --grf assets/twro/data.grf \
  --rathena upstream/rathena --tables build > build/ui_partials.tsv

# 5. 前面的表都完成後，產生外掛用的目錄
python tools/datagen/build_agent_catalog.py --rathena upstream/rathena --tables build > build/agent_catalog.tsv

# 6. 掉落物和機率，中文名稱取自上一步的目錄
python tools/datagen/build_mob_drops.py --rathena upstream/rathena --import ro_server/data/import \
  --catalog build/agent_catalog.tsv > build/mob_drops.tsv
```

第 3 步會改寫 repo 裡的 `ro_server/data/import/npc/warper_tw.txt`。只想確認它是不是最新，加 `--check`。第 4 步之前要先建立 `build/twro_gaps/`。

`--report` 不要寫成 `build/twro_text_missing.tsv`。client 遊玩時會把遇到的英文記到那個檔名，兩份內容不同。

### 2.3 放在哪裡

client 從 `appearance_db.json` 所在的資料夾找其他 TSV，所以全部放在同一個資料夾。在 repo 內執行時是 `build/`。

`cmake --install` 把 `build/` 裡 client 會讀的表裝進 `dist/data/tables/`，沒有產生的就略過（[110](../../1-guide/110-dist-layout.md)）。`skill_list.tsv` 和稽核報告只在產生時用，不會裝。漏掉某張表時，client 仍可啟動，只有對應的功能缺資料。

### 2.4 什麼時候要重跑

| 變動 | 重跑 |
| --- | --- |
| 更新 twRO 資源 | §2.2 全部，再跑 `ro_appearance_audit` |
| 更新 rAthena | 外觀表、物品延遲、魔物屬性、附魔、世界地圖、傳送 NPC、小地圖 NPC、中文表、封包長度表 |
| 改 NPC 腳本 | `build_map_npcs.py`（CMake 會自動做）、中文表 |
| 改翻譯 | `twro_text_check.py`、`build_twro_text.py` |
| 改 `packets.yaml` | `gen_packets.py`，再重新建 client 和 server |

### 2.5 從零寫這套腳本的順序

1. 先有 `ro_grf_tool list`、`extract` 和 `ro_lub_dump`。
2. 寫 `lub_json.py`，處理非 ASCII 字串和鍵。
3. 寫 `build_appearance.py` 的身體和頭，立刻用 Studio 看。再加裝備、物品、技能、特效。
4. 做封包長度表和 `packets.yaml`，client 才能連線。
5. 每做一個 client 視窗，補那個視窗需要的表。先確認參考 client 讀哪個檔，再用本機資源核對欄位。
6. 對話視窗做好之後再中文化，因為比對方式取決於 client 怎麼分頁。
7. 最後寫批次測試。測試需要完整的技能表和特效表。

## 3. `tools/datagen`

下面的表格省略 `-h`。標「必填」的沒有預設值，其他選項可以省略。

### 3.1 外觀表：`build_appearance.py`

| 項目 | 內容 |
| --- | --- |
| 讀 | GRF 的檔案清單、`accname.lub` 等資料表、`iteminfo_new.lub`、rAthena／Hercules 物品資料庫、roBrowserLegacy 的職業與特效表、rustnarok-client 的特效清單 |
| 產生 | `appearance_db.json`（stdout） |
| 給誰用 | `ro_client`、`ro_studio`、`ro_appearance_audit`、中文表、技能測試 |

| 參數 | 說明 |
| --- | --- |
| `archives…` | 必填，GRF，依掛載順序 |
| `--grf-tool`、`--lub-tool` | 必填，兩支工具的路徑 |
| `--tables GRF` | 必填，含 `accname`、`spriterobename` 等表的 GRF |
| `--job ID:檔名` | 可重複，補充或覆寫職業的身體檔名 |
| `--job-reference DIR` | roBrowserLegacy 的職業表。它和 `--job` 至少要給一個 |
| `--status-reference DIR` | 狀態圖示檔名 |
| `--effect-reference DIR` | roBrowserLegacy 的 `src/DB`，提供特效和技能特效 |
| `--skill-effect-extra FILE` | 補技能特效 |
| `--status-effect-extra FILE` | 補狀態特效 |
| `--item-info LUB` | 可重複，後面的覆蓋前面的 |
| `--item-db FILE` | 可重複，前面的優先 |

兩個物品來源的優先順序相反。`--item-info` 是同一套資料的更新，新的蓋掉舊的；`--item-db` 是主要來源加備援，備援只補缺的。

部件的對應方式是「依規則組出檔名，再確認 GRF 裡真的有」。同一個外觀 ID 對到兩個檔案時保留第一個，並把衝突寫到 stderr。各欄位的詳細規則見 [103 §5](../../1-guide/103-tools-usage.md#5-build_appearancepy產生外觀表)。

### 3.2 視窗用的表

| 腳本 | 讀 | 產生 | client 的用途 |
| --- | --- | --- | --- |
| `build_quest_db.py` | `OngoingQuestInfoList_True.lub`、`own_quests.tsv` | `quest_db.tsv` | 任務視窗的標題、說明、獎勵 |
| `build_ui_partials.py` | `iteminfo_new.lub`、`mapInfo.lub`、`PrivateAirplane_True.lub`、GRF 的 `metalprocessitemlist.txt`；rAthena 物品資料庫、`appearance_db.json`、`twro_text.tsv`、`own_*.tsv` 用來補 twRO 沒有的名稱和說明（[345](../../3-features/34-text/345-own-names.md)） | `ui_partials.tsv` | 物品說明、地圖名稱、私人飛空艇、製作材料 |
| `build_hat_effects.py` | GRF 的 `hateffectids.lub`、`hateffectinfo.lub` | `hat_effect_db.tsv` | 頭飾特效 |
| `build_pet_db.py` | GRF 的 `petinfo.lub`、`PetEvolutionCln.lub` | `pet_db.tsv` | 寵物進化、自動餵食、配件外觀 |
| `build_shop_enchant_db.py` | GRF 的 Laphine 合成與升級、物品改造、附魔資料表，rAthena 物品資料庫 | `shop_enchant_db.tsv` | 對應的四種視窗 |
| `build_item_delays.py` | rAthena `item_db_*.yml` 的 `Delay` | `item_delay_db.tsv` | 物品冷卻扇形。沒有封包會通知物品冷卻，所以從資料庫取得 |
| `build_mob_elements.py` | rAthena `mob_db.yml` | `mob_element_db.tsv` | 魔物頭上的屬性圖示 |

參數：

| 腳本 | 參數 |
| --- | --- |
| `build_quest_db.py` | `--lub-tool`（必填）、`--codec`（預設 `cp950`）、`--own`（預設旁邊的 `own_quests.tsv`）、`LUB…`（必填） |
| `build_ui_partials.py` | `--lub-tool`、`--system DIR`（必填）；`--grf-tool` 和 `--grf` 用來讀製作材料，兩個一起給；`--rathena` 和 `--tables` 用來替沒有說明的物品產生說明，兩個一起給 |
| `build_hat_effects.py` | `--lub-tool`、`--grf`（必填） |
| `build_pet_db.py` | `--lub-tool`、`--grf`、`--evolution LUB`（必填） |
| `build_shop_enchant_db.py` | `--lub-tool`、`--grf`（必填）、`--item-db FILE`（可重複） |
| `build_item_delays.py` | `--rathena DIR`（必填） |
| `build_mob_elements.py` | `--rathena DIR`（必填） |

附魔表用英文代號指定物品，要靠 `--item-db` 換成 ID。rAthena 沒有的物品會列在 stderr 的 `unknown`，這是兩邊資料的差異，不代表執行失敗。

### 3.3 世界地圖與導航：`build_world_info.py`

產生 `world_info.tsv`，給世界地圖、導航、成就、出席獎勵、聲望視窗和小地圖的城鎮圖示使用。

twRO 的傳點和伺服器去處不同時以伺服器為準（`without_other_ends`，目前 5 條，執行時會列出來）；留著的話 GPS 會在兩張地圖之間來回走。`--import` 加上 ro_server 自己的傳點。

| 參數 | 說明 |
| --- | --- |
| `--lub-tool`、`--grf-tool` | 必填 |
| `--grf GRF` | 必填，含導航 `.lub` 和聲望 `.bson` |
| `--system DIR` | 必填，成就、出席、城鎮資料 |
| `--robrowser DIR` | 必填，世界地圖上每張地圖的位置 |
| `--rathena DIR` | 補上 rAthena 有、twRO 導航表沒有的傳點 |
| `--gat-grf GRF` | 可重複，依 client 掛載順序。替每個傳點算出它連到哪一塊可走區域 |

同一張地圖可能有兩塊互不相通的區域。只記「A 圖連到 B 圖」，導航會規劃出走不過去的路線，所以要加 `--gat-grf`。細節見 [351](../../3-features/35-movement/351-gps.md)。

### 3.4 傳送 NPC：`build_warper_npc.py`

讀 `world_info.tsv` 的中文地圖名、rAthena 的地圖清單與格子、魔物腳本，產生 `ro_server/data/import/npc/warper_tw.txt`，讓 `ro_server` 載入。同時寫出 ro-agent 用的對照表 `ro_agent/src/ro_agent/rules/tables/warper.json`，由 `behavior/town/warper_table.py` 讀進來（哪個選項通往哪張地圖），兩邊才不會不一樣。兩個檔案都進 Git，不要手改。

| 參數 | 說明 |
| --- | --- |
| `--world-info TSV` | 必填 |
| `--rathena DIR` | 預設 `upstream/rathena` |
| `--out FILE` | 預設 `ro_server/data/import/npc/warper_tw.txt` |
| `--table FILE` | 預設 `ro_agent/src/ro_agent/rules/tables/warper.json` |
| `--check` | 只檢查，過期時回傳 1 |
| `--report` | 印出數量和略過的地圖 |

目的地會避開傳點和 NPC 的觸發範圍，否則一傳到就被送走。副本、公會城和沒有 twRO 名稱的地圖不列入。

### 3.5 小地圖的 NPC：`build_map_npcs.py`

讀伺服器實際載入的 NPC 腳本，寫出每張地圖的 NPC、傳點和 `boss_monster` 首領。伺服器只會送視野內的角色，小地圖要顯示整張圖，所以需要這張表。

| 參數 | 說明 |
| --- | --- |
| `--rathena DIR` | 必填 |
| `--import DIR` | `ro_server/data/import`，加入 `ro_server` 自己的 NPC |
| `--out FILE` | 必填 |

CMake 建置時會自動執行。隱形的 NPC、沒有座標的腳本，以及在 `OnInit` 裡把自己關掉的 NPC 不列入。最後一項是推論，活動期間它們可能會出現。說明見 [335](../../3-features/33-ui/335-minimap-markers.md)。

### 3.5.1 外掛用的目錄：`build_agent_catalog.py`

產生 `agent_catalog.tsv`，`ro_client` 啟動外掛時讀它，回答外掛查名稱和資料的要求（`ro_client/src/game_api/agent_catalog.hpp`）。內容是 client 其他表沒有的東西：怪物的種族、體型與等級，物品的重量、洞數與價格，技能的 HP／AP 消耗與範圍，寵物和生命體的飼料，以及地面技能屬於哪一招。

| 參數 | 說明 |
| --- | --- |
| `--rathena DIR` | 必填，讀 `db/re` 與 `db/import` |
| `--tables DIR` | 中文名稱來源：`appearance_db.json`、`skill_list.tsv`、`twro_text.tsv`、`ui_partials.tsv`、`world_info.tsv`。少一張就停下來，什麼都不寫。要用 `build`，`dist/data/tables` 裡沒有 `skill_list.tsv` |
| `--allow-missing` | 少了表也照樣產生，那一類沒有中文名 |

沒有這個檔案時遊戲照常執行，但外掛的 `query.catalog` 會回 `Unsupported`，種族、重量和價格都是未知。

### 3.5.2 掉落物：`build_mob_drops.py`

產生 `mob_drops.tsv`，給大地圖的說明框和 `/drops` 視窗使用（[336 §7](../../3-features/33-ui/336-world-map-monsters.md)）。每列第一欄是種類：

| 種類 | 其他欄位 |
| --- | --- |
| `penalty` | 等級差（魔物減角色）、掉落率百分比 |
| `mob` | 編號、等級、1 表示掉落率不受等級差影響、名稱 |
| `drop` | 魔物編號、物品編號、機率（一萬分之幾）、1 表示 MVP 獎勵 |
| `mapdrop` | 地圖、魔物編號（0 是全部）、物品編號、機率（十萬分之幾） |
| `spawn` | 地圖、魔物編號、數量、重生毫秒數、1 表示 MVP |

| 參數 | 說明 |
| --- | --- |
| `--rathena DIR` | 必填，讀 `db/re`、`db/import` 和 `npc` |
| `--import DIR` | `ro_server/data/import`，加上自己的魔物腳本 |
| `--catalog FILE` | `agent_catalog.tsv`，中文名稱的來源。沒給就用 `mob_db.yml` 的英文名 |

`mob_db.yml` 寫了但物品資料庫沒有的物品名會列在 stderr，那一筆不輸出。

### 3.6 編譯進 client 的表

| 腳本 | 讀 | 產生 | 用途 |
| --- | --- | --- | --- |
| `gen_skill_action.py ROBROWSER_SRC_DB` | `Skills/SkillAction.js` | `ro_client/src/skills/skill_action_table.inc`（stdout） | 技能命中時角色做什麼動作 |
| `gen_weapon_action.py ROBROWSER_SRC_DB` | `Jobs/WeaponAction.js` | `ro_client/src/world/weapon_action_table.inc`（stdout） | 每種職業和武器用哪個攻擊動作 |
| `gen_item_use_effects.py [--check]` | rustnarok-client 的 `src/fx/effects.txt` | `ro_client/src/effects/item_use_effects_table.inc` | 使用藥水等物品時的特效 |

`ROBROWSER_SRC_DB` 是 `upstream/roBrowserLegacy/src/DB`。前兩支要自己導到檔案：

```sh
python -I tools/datagen/gen_skill_action.py upstream/roBrowserLegacy/src/DB > ro_client/src/skills/skill_action_table.inc
python -I tools/datagen/gen_weapon_action.py upstream/roBrowserLegacy/src/DB > ro_client/src/world/weapon_action_table.inc
```

### 3.7 協定：`gen_packets.py` 與 `gen_packet_lengths.py`

`gen_packets.py` 讀 `protocol/packets.yaml`，產生：

- `ro_core/include/ro/packets_gen.hpp`
- `ro_core/src/packets_gen.cpp`
- `ro_server/src/RoServer.Protocol/Generated/Packets.g.cs`

欄位大小加總和宣告的長度不符時會停止。唯一的參數是 `--check`，產物過期就回傳 1，由 `ctest` 的 `ro_packets_gen_fresh` 執行。

`gen_packet_lengths.py` 用真的編譯器取得封包長度。rAthena 的結構大小會隨 `PACKETVER` 和條件編譯改變，用文字分析容易算錯，所以把標頭編成小程式，直接印出 `sizeof`。需要 MSVC，從 Developer 命令列執行，或由腳本用 `vswhere` 找到。

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--rathena DIR` | `upstream/rathena` | 找不到時改找環境變數 `RO_UPSTREAM` 底下的 `rathena` |
| `--packetver N` | `20260219` | |
| `--out FILE` | `protocol/` 裡以 PACKETVER 命名的長度表 | |
| `--work DIR` | `build/packet_lengths_work` | 編譯用的暫存 |
| `--check` | 關 | 重新產生後比對，不同就回傳 1 |

產物給 `ro_client`、`ro_connect_test`、`ro_server` 使用。合併順序和各種來源的差異見 [213 §7](../21-client/213-packet-table.md#7-封包長度表)。

### 3.8 檢查用腳本

| 腳本 | 參數 | 用途 |
| --- | --- | --- |
| `audit_mechanics.py` | `--appearance`、`--partials`、`--skill-action`、`--job-names FILE…`、`--rathena`、`--robrowser DIR`、`--grf-tool`、`--out DIR`、`ARCHIVE…`，全部必填 | 比對伺服器有的技能、物品、狀態、職業，client 有沒有名稱、圖示和特效。寫出 `summary.md` 和各項 TSV |
| `check_skill_tree.py` | `--appearance`、`--rathena`、`--out`，全部必填 | 檢查每個職業可學的技能有沒有出現在技能視窗。有職業完全沒有分頁時回傳 1 |
| `effect_table_keys.py` | `EffectTable.js appearance_db.json SRC_DIR… [--rbl RENDERER_DIR]` | 找出特效表裡有、程式沒有讀的欄位 |
| `skill_effect_keys.py` | `SkillEffect.js appearance_db.json RBL_SRC_DIR CPP_DIR…` | 同上，對象是技能特效表 |
| `lub_json.py` | 不能單獨執行 | 共用的解碼函式 |

`audit_mechanics.py` 的 `--job-names` 可以接多個檔案。它後面要先接另一個選項，再寫 GRF，否則 GRF 會被當成職業名稱檔。

## 4. `tools/twro_text`

伺服器送來的是英文名稱和對話。client 用 `twro_text.tsv` 換成 twRO 中文。官方有的名稱從導航表取，對話則由 `tools/twro_text/tables/*.tsv` 的翻譯提供。比對規則見 [341](../../3-features/34-text/341-twro-text.md)，全部翻譯的流程見 [342](../../3-features/34-text/342-twro-text-all.md)。

```mermaid
flowchart LR
    NPC["NPC 腳本"] --> PR["twro_text_prepare.py<br/>extract_npc_text.py<br/>twro_text_parts.py"]
    PR --> TB["tables/*.tsv<br/>中文欄空白"]
    TB --> F["翻譯<br/>twro_text_fill.py"] --> CK["twro_text_check.py"] --> B["build_twro_text.py"]
    B --> OUT["twro_text.tsv"] --> CL["ro_client"]
    OUT --> GAP["twro_text_gaps.py<br/>還有哪些英文"]
    GAP --> PR
    CL --> MISS["twro_text_missing.tsv<br/>遊玩時遇到的英文"] --> F
```

| 腳本 | 用途 | 參數 |
| --- | --- | --- |
| `build_twro_text.py` | 合併官方名稱和翻譯，寫出 `twro_text.tsv` | `--lub-tool`、`--grf`（可重複）、`--rathena`、`--out`（以上必填）；`--dialogue DIR`（預設 `tools/twro_text/tables`）、`--npc-distance`（預設 3 格）、`--appearance`（加入物品名稱）、`--report FILE`（沒有中文名的清單） |
| `extract_npc_text.py` | 從指定腳本取出對話和選項 | `OUT.tsv SCRIPT.txt…`。已有的中文會保留 |
| `twro_text_prepare.py` | 掃過所有載入的腳本，產生待翻譯的列，並把參考資料放到 `--gaps` 的資料夾 | `--rathena`、`--table`、`--appearance`、`--gaps DIR`（以上必填）；`--custom DIR`、`--batch`（預設 700） |
| `twro_text_parts.py` | 找出腳本用變數和條件拼句子的片段 | `--rathena`、`--out`（必填）；`--custom DIR`、`--context FILE`（附上腳本原句） |
| `twro_text_fill.py` | 用「英文＋Tab＋中文」的檔案填中文欄 | `FILE.tsv PAIRS.tsv` |
| `twro_text_check.py` | 檢查 `{*}`、顏色碼、標籤、簡體字、忘記翻譯、重複的答案 | `[--strict] FILE.tsv…` 或資料夾。`--strict` 時空白中文也算錯 |
| `twro_text_sweep.py` | 把每一頁、每個選項交給 client 的查表程式，列出還是英文的和看起來一樣的選項 | `--rathena`、`--table`、`--replay`（必填，`ro_twro_text_replay.exe`）；`--custom DIR`、`--show N` |
| `twro_text_gaps.py` | 比對腳本和成品，列出仍是英文的內容 | `--rathena`、`--table`、`--out DIR`（必填）；`--custom DIR`、`--dialogue DIR`、`--mapnames FILE` |

`{*}` 代表腳本填入的變數，例如玩家名稱。中英文的數量不同時，client 填進去的值會錯位，所以一定要跑檢查。英文欄是比對用的鍵，不要直接改；翻譯者用 `twro_text_fill.py` 填入，就不會碰到它。

`--npc-distance` 是官方 NPC 座標和 rAthena 座標允許相差的格數，超過就視為不同的 NPC。

## 5. `tools/hd`

`build_hd_pack.py` 把地圖材質用 AI 放大四倍，存成 WebP，打包成 GRF。client 從 `assets/hd/` 讀取，預設不使用。工具與模型的選擇、透明處理和量測在 [313](../../3-features/31-render/313-hd-texture-pack.md)，安裝與完整指令在 [103 §6.4](../../1-guide/103-tools-usage.md#64-toolshdbuild_hd_packpy用-ai-放大做-hd-材質包)。

流程是：`ro_grf_tool map-textures` 解出材質 → 洋紅色轉透明並補色 → 四周補邊 → 放大 → 顏色校正 → 補暗邊 → 必要時縮成兩倍 → WebP → `ro_grf_tool pack`。

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--map NAME`、`--all-maps` | 至少給一個 | `--map` 可重複 |
| `--work DIR` | 必填 | 原圖和快取 |
| `--model FILE` | 必填 | 四倍模型 |
| `--model-ground FILE` | 同 `--model` | 只用在地面 |
| `--out FILE` | `assets/hd/<地圖>-hd.grf` | `--all-maps` 時是 `all-hd.grf` |
| `--assets DIR` | `assets/twro` | |
| `--grf-tool FILE` | 自動尋找 | 依序找 `build/tools/Release/`、`build/tools/`、PATH |
| `--pad N` | 8 | 補邊寬度 |
| `--pad-ground`、`--pad-model` | `wrap`、`reflect` | 另有 `edge`、`none`。水面用 `--pad-ground` |
| `--alpha` | `model` | 或 `lanczos` |
| `--rim W` | 0.5 | 鏤空邊緣的暗邊，0 關閉 |
| `--color-fix R` | 2.0 | 顏色校正半徑，0 關閉 |
| `--webp` | 90 | 1～100 或 `lossless` |
| `--tile N` | 512 | 超過就分塊 |
| `--max-side N` | 2048 | 放大後的邊長上限 |
| `--budget-mb M` | 1024 | 每張地圖的顯示卡記憶體預算，0 不限制 |
| `--jobs N` | CPU 執行緒數 − 2 | 編碼執行緒，至少 1 |
| `--limit N` | 0 | 只做前 N 張，測試用 |
| `--stats FILE` | 無 | 寫出時間與大小 |

快取的鍵包含原圖內容、模型和設定，所以可以隨時中斷再執行。改了影像處理的程式時，要提高腳本裡的 `PIPELINE_VERSION`，否則會拿到舊結果。

產物含有遊戲原圖，只能留在自己的電腦。

## 6. `tools/docs`

| 腳本 | 用途 | 參數 |
| --- | --- | --- |
| `build_index.py` | 更新 `docs/README.md` 的總表，檢查編號、標題、相對連結和錨點 | `--check` 只檢查。有問題回傳 1 |
| `build_job_paths.py` | 由轉職走查資料 `job_paths.json` 產生 [238](../23-story/238-job-paths.md) 的表 | `--check` |
| `build_job_guide.py` | 由實機走查紀錄產生轉職圖文指南，入口在 [操作手冊](../../1-guide/README.md) | `--work DIR`（必填，`job_paths_case.py` 的輸出）、`--log` 只列出步驟、`--only 路徑,路徑` 只做部分 |
| `job_guide_notes.py` | 上一支使用的手寫說明，不能單獨執行 | |
| `check_readmes.py` | 檢查每個資料夾都有 README.md，而且寫到底下每個檔案 | `[--upstream DIR] [資料夾…]`。有缺就回傳 1 |
| `check_urls.py` | 檢查外部網址，同一站的請求之間會停頓 | `--all` 加上封存文件。有頁面消失時回傳 1 |

`build_job_paths.py` 讀 `build/twro_text.tsv`，`build_job_guide.py` 還讀 `build/ui_partials.tsv`，要先完成 §2.2。

238 的產生內容放在文件的標記之間，標記外手寫的文字不會動。改好文件後執行：

```powershell
python tools/docs/build_index.py
```

## 7. `tools/release`

`export_public.py` 從一個 commit 產生公開版的檔案。這個資料夾本身不包含在公開版裡，所以在公開版的原始碼中找不到它。

| 參數 | 說明 |
| --- | --- |
| `--clone DIR` | 必填，公開版 repo 的乾淨工作目錄 |
| `--ref REF` | 預設 `HEAD` |

它依 `.gitattributes` 的 `export-ignore` 排除檔案，把指向被排除文件的連結改成純文字，補上 submodule 記錄，重建文件總表，最後檢查本機路徑、像密碼的文字、遊戲檔案類型、壞連結，以及會在 push 時建置的 workflow。有任何一項就回傳 1。它只把結果加入 Git 暫存區，不會 commit 或 push。

排除清單交給 Git 的屬性檔，不必在腳本裡另外維護一份。

## 8. `tools/mcp`

### 8.1 `ro_client_mcp.py`

讓 MCP 主機控制正在執行的 `ro_client`。client 用 `--control FILE` 啟動，把連接埠和這次執行專用的權杖寫進檔案；這支腳本讀檔、連上 client，提供 `state`、`input`、`wait_event`、`screenshot` 四個工具。

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--control FILE` | 環境變數 `RO_CONTROL_FILE` | client 寫出的連線檔 |
| `--mode observe\|input` | `input` | `observe` 不提供輸入工具 |

參數在送給遊戲之前逐欄檢查。client 重開後連接埠和權杖會變，連線失敗時會重新連線。設定方式見 [107](../../1-guide/107-mcp.md)，協定見 [214](../21-client/214-mcp-control.md)。

### 8.2 情境腳本

`tools/mcp/scenarios/` 的腳本啟動真的 client、送出操作、截圖並檢查狀態。共同參數：

| 參數 | 說明 |
| --- | --- |
| `--client FILE` | `ro_client` 執行檔 |
| `--cwd DIR` | 有 `assets/` 的資料夾，通常是 repo 根目錄 |
| `--out DIR` | 截圖和報告的位置 |
| `--user`、`--password`、`--char-name`、`--char-id` | 測試帳號與角色。密碼預設 `tester` |
| `--appearance FILE` | 預設 `build/appearance_db.json`，部分腳本沒有這個參數 |

表中沒有寫預設值時，`--client`、`--cwd`、`--out` 都必填。標「離線」的不需要伺服器。

| 腳本 | 內容 | 共同參數的預設 | 其他參數 |
| --- | --- | --- | --- |
| `adapter_check.py` | 離線，檢查 `ro_client_mcp.py` 的工具和 `observe` 模式 | — | `--map`（`prontera`） |
| `bgqueue_case.py` | 戰場排隊視窗，使用 `ro_server` 和機器人 | `--cwd` `.` | `--server-dir`（`build/bgqueue-server`）、`--bots`（`11`）、`--bg`（腳本內建的戰場）、`--no-models` |
| `camera_hd_case.py` | 轉鏡頭時 HD 材質開關的比較 | `--client` `build/ro_client/Release/ro_client.exe`、`--cwd` repo 根目錄、`--out` 暫存資料夾的 `camera_hd`、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--modes`（`on,off`）、`--maps`（`prontera,veins,umbala`）、`--parts`（`yaw,tilt,zoom,slow`）、`--slow-px`（`3`）、`--images-only` |
| `chrome_case.py` | 視窗外框、技能樹、離開 | `--user` `skilltest1`、`--char-id` `150008` | — |
| `clientfix3_case.py` | 第三批 client 修正 | — | `--phases`（全部階段）、`--no-models` |
| `clientfix4_case.py` | 第四批 client 修正 | — | `--phases`（全部階段）、`--no-models` |
| `clientfix_case.py` | 第一批 client 修正：換地圖、地面、選目標、PvP、卡普拉 | — | `--phases`（`warp,ground,target,pvp,kafra`）、`--no-models`、`--warp-cycles`（`2`） |
| `command_menu_case.py` | 指令按鈕與快捷列 | `--user` `skilltest3`、`--char-name` `SkillTest3`、`--char-id` `150011` | — |
| `cooldown_case.py` | 冷卻扇形 | `--user` `skilltest1`、`--char-id` `150008` | — |
| `gps_buttons_case.py` | GPS 按鈕的狀態與取消 | `--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | — |
| `gps_case.py` | GPS 自動走路線 | `--user` `skilltest3`、`--char-id` `150011` | `--old-client` |
| `gps_maze_case.py` | 迷宮森林與世界地圖傳送 | `--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--skip-maze` |
| `hd2d_case.py` | HD-2D 畫面 | `--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | — |
| `hd2d_closeup_case.py` | NPC 對話特寫的遮擋 | `--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--graphics`（`hd2d on`）、`--sites`（`prontera,payon,geffen`） |
| `hd2d_timing_case.py` | HD-2D 的 GPU 時間 | `--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--steps`（`/graphics hd2d off\|/graphics hd2d on`）、`--graphics`、`--map`（`prontera,146,84`）、`--seconds`（`8`）、`--shots`、`--extra` |
| `hd_toggle_case.py` | 切換 HD 材質；可離線 | `--client` `build/ro_client/Release/ro_client.exe`、`--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--mode offline\|online`（必填）、`--maps`（`prontera,veins`）、`--extra`（`6`）、`--client-args` |
| `item_tooltip_case.py` | 物品提示 | `--cwd` repo 根目錄、`--user` `skilltest2`、`--char-name` `SkillTest2`、`--char-id` `150009` | — |
| `item_names_case.py` | 物品上的玩家名字 | 沒有預設值；角色要是 GM、背包是空的、資料庫裡已經結婚，密碼放在 `RO_TEST_PASSWORD` | `--cwd`、`--port`、`--user`、`--char-id`、`--partner`（都必填）、`--female` |
| `item_use_case.py` | 使用物品的特效 | `--user` `skilltest1` | `--host`（`127.0.0.1`）、`--port`（`6900`）、`--blvl`（`0`）、`--items`（腳本內建清單） |
| `job_paths_case.py` | 走完轉職路線並拍下每個 NPC | — | `--work`（必填）、`--only`、`--shards`（`6`）、`--port-base`（`9400`）、`--db`（`ro_jobshots`）、`--config`（`Debug`）、`--ui-scale`（`2`）、`--steps`（`0`） |
| `login_control_case.py` | 登入與選角畫面的控制 | — | — |
| `m43_flows_case.py` | 商店、卡普拉、隊伍、交易、擺攤，兩個 server 對照 | — | `--a-user`（必填）、`--a-char-id`（必填）、`--b-user`（必填）、`--b-char-id`（必填）、`--party-name`（`M43Check`）、`--steps`（`shop,kafra,party,trade,vending`）、`--port` |
| `m43_social_case.py` | 公會、聊天、好友等步驟，由上一支載入，不能單獨執行 | — | — |
| `manual_shots_case.py` | 使用手冊截圖 | `--client` `dist/ro_client.exe`、`--cwd` repo 根目錄、`--out` `assets/manual`、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--studio`（`dist/studio/ro_studio.exe`）、`--port`、`--phases`（`offline,login,game,studio`）、`--steps`（`items,hud,camera,windows,skills,settings,kafra,shop,storage,emote,escape,ground_item,field`） |
| `memorial_case.py` | 雙人副本 | — | `--leader`（`skilltest3`）、`--leader-id`（`150011`）、`--leader-account`（`2000008`）、`--member`（`skilltest4`）、`--member-id`（`150012`）、`--port` |
| `minimap_marks_case.py` | 小地圖標記與名稱 | `--user` `skilltest8`、`--char-name` `SkillTest8`、`--char-id` `150016` | `--field`（`prt_fild09`） |
| `mount_case.py` | 騎乘外觀，兩個 client 互看 | — | `--rider`（必填）、`--rider-char-id`（必填）、`--watcher`（必填）、`--watcher-char-id`（必填）、`--map`（`prt_fild01`）、`--cell`（`226,167`）、`--jobs`（`4256,4054,7`）、`--restore-job`（`4046`）、`--settle-s`（`1.5`） |
| `net_layer_case.py` | 產生的封包程式碼 | `--user` `skilltest1`、`--char-id` `150008` | `--other-user`（`skilltest3`）、`--other-char-id`（`150011`） |
| `no_gemstone_case.py` | 免魔力礦石 NPC | `--client` `dist/ro_client.exe`、`--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--logins`（`1`）、`--reload`、`--no-hocus` |
| `npc_links_case.py` | NPC 對話的連結 | `--user` `skilltest9`、`--char-id` `150017` | — |
| `npc_markup_case.py` | NPC 對話的樣式標籤 | `--user` `skilltest1`、`--char-id` `150008` | — |
| `npc_menu_scroll_case.py` | 很長的 NPC 選單可以捲動，最後一項點得到 | `--client`、`--cwd`、`--out` 必填 | `--user`、`--password`、`--char-id`、`--port`（`7900`）、`--appearance`（`dist/data/tables/appearance_db.json`） |
| `readme_shots_case.py` | README 圖片 | `--client` `dist/ro_client.exe` | `--server`（`build/ro_server` 的 Release 執行檔）、`--steps`（全部步驟）、`--publish`、`--drop` |
| `scrollbar_case.py` | 捲軸拖曳 | `--user` `skilltest1`、`--char-id` `150008` | `--steps`（`bag,skill,shop`） |
| `skill_case.py` | 單一技能從按鍵到特效的完整過程 | `--user` 必填、`--password` 必填、`--char-id` 必填 | `--packet-lengths`、`--skills`（`14:10`）、`--job`（`2`）、`--restore-job`（`4046`）、`--mob`（`1002`）、`--watch-s`（`4.0`）、`--mute` |
| `supersample_case.py` | 超取樣 | `--cwd` repo 根目錄、`--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | — |
| `terrain_case.py` | 離線，地形接縫 | — | `--case`（可重複）、`--settle-s`（`3.0`） |
| `test_backend.py` | 資料庫備份與還原的共用函式，不能單獨執行 | — | — |
| `tree_lines_case.py` | 技能樹連線 | `--user` `skilltest1`、`--char-id` `150008` | `--job`（`4256`） |
| `two_account_case.py` | 兩人交易與組隊 | — | `--a-user`（`skilltest3`）、`--a-char-id`（`150011`）、`--b-user`（`skilltest4`）、`--b-char-id`（`150012`）、`--party-name`（`TwoAcctCheck`）、`--steps`（`trade,party`）、`--port` |
| `ui_live_checks_case.py` | 多個視窗的連線檢查 | `--user` `skilltest1`、`--char-id` `150008` | `--party-name`（`UiLiveCheck`） |
| `weather_switch_case.py` | 天氣開關；可離線 | `--client` `build/ro_client/Release/ro_client.exe`、`--cwd` repo 根目錄、`--user` `skilltest2`、`--char-name` `SkillTest2`、`--char-id` `150009` | `--mode offline\|online`（必填） |
| `window_alpha_case.py` | 視窗透明度 | `--user` `skilltest1`、`--char-id` `150008` | — |
| `map_drops_case.py` | 大地圖的掉落物與 `/drops` 視窗，任何角色都行，不改伺服器資料 | `--port`、`--user`（必填，密碼放 `RO_TEST_PASSWORD`） | `--appearance`（`build/appearance_db.json`，`mob_drops.tsv` 放在它旁邊）、`--map` `prt_fild08` |
| `world_map_monsters_case.py` | 世界地圖的魔物資訊 | `--user` `skilltest1`、`--char-name` `SkillTest1`、`--char-id` `150008` | `--tsv`（`build/world_info.tsv`） |

會改角色的腳本在角色離線時先存一份資料，結束後還原。`test_backend.py` 提供兩種資料庫的存取，讓同一支情境能對 rAthena 和 `ro_server` 執行。只能用專門的測試帳號，不要拿平常玩的角色來跑。

## 9. `tools/testing`

### 9.1 技能與特效

```mermaid
flowchart LR
    DB["appearance_db.json＋skill_db.yml"] --> L["skill_sweep_list.py"] --> P["skill_list.tsv"]
    P --> S["skill_sweep.py run"]
    P --> SP["skill_sweep_parallel.py"] --> S
    S --> RAW["raw.tsv、截圖"] --> RES["results.tsv 或 cases.tsv"]
    RES --> LG["skill_ledger.py<br/>哪些要重測"] --> S
    RES --> CMP["skill_cases_compare.py<br/>兩個 server 的差異"]
```

| 腳本 | 用途 |
| --- | --- |
| `skill_sweep_list.py` | 列出每個職業的技能和前置需求。共用技能只測一次 |
| `skill_sweep.py` | 啟動 client 逐一施放。client 中途停掉會重開，接著未完成的項目 |
| `skill_sweep_parallel.py` | 用多個帳號同時測，再合併結果 |
| `skill_ledger.py` | 合併歷次結果，只列出沒測過或修過之後需要重測的技能 |
| `skill_cases_compare.py` | 列出在 rAthena 通過、在 `ro_server` 沒通過的案例 |
| `effect_scan.py` | 離線播放每個特效，計算畫面改變多少像素，分成畫得出、沒畫出、缺檔、未支援 |
| `effect_paths_scan.py` | 比對特效用到的檔案和 GRF 清單，找出缺檔 |

參數如下，括號內是預設值：

| 腳本 | 參數 |
| --- | --- |
| `skill_sweep_list.py` | `--rathena`、`--tsv`（必填）、`--appearance`（`build/appearance_db.json`）、`--markdown FILE` |
| `skill_ledger.py` | `--plan`、`--results DIR`（必填，後者可重複、後面的優先）、`--notes FILE`（可重複）、`--tsv`、`--markdown`、`--retest`（印出要重測的技能 ID） |
| `skill_cases_compare.py` | `--rathena TSV`、`--ledger TSV`、`--roserver TSV`、`--cases JSON`、`--tsv OUT`，全部必填 |
| `effect_paths_scan.py` | `--db`、`--list FILE`（可重複）、`--out`，全部必填 |
| `effect_scan.py` | `--root`（repo）、`--client`（`build/ro_client/Release/ro_client.exe`）、`--db`（`build/appearance_db.json`）、`--out`（`assets/skill-test/skill-fx/scan`）、`--map`（`prontera`）、`--cell`（`156,191`）、`--only skill\|all`（`all`）、`--ids`、`--batch`（250）、`--min-pixels`（40）、`--shots`（`100,300,600,1000`）、`--retry-cell`（`156,188`）、`--retry-shots`（`16,40,70,100,200,300,600,1000,1600,2500`）、`--keep` |

`effect_scan.py` 會在 `--retry-cell` 再播一次畫面變化太少的特效，因為第一次播在角色身上，可能被角色擋住。

`skill_sweep.py` 有三個子命令。`run` 施放並產生報告，`report` 只重新分類，`case-report` 依案例檔判定。三者共用：

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--cases FILE` | 無 | 使用 §10 的案例檔 |
| `--plan FILE` | `build/skill_list.tsv` | |
| `--out DIR` | `assets/skill-test/skill-sweep` | |
| `--jobs IDS` | 全部 | 逗號分隔 |
| `--rathena DIR` | `upstream/rathena` | 失敗原因的名稱 |
| `--markdown FILE` | 無 | 把結果頁寫到這裡 |

以下只有 `run` 有：

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--user`、`--password` | 必填 | |
| `--select needed\|all\|nonpass\|retry` | `needed` | 搭配 `--cases`，要跑哪些 |
| `--client FILE` | `build/ro_client/Release/ro_client.exe` | |
| `--cwd DIR` | repo 根目錄 | |
| `--host`、`--port` | client 的預設 | |
| `--char-id ID` | 無 | 每次啟動前等這個角色離線 |
| `--compose FILE` | `server/docker-compose.yml` | rAthena 的 Docker 設定 |
| `--packet-lengths FILE` | `protocol/packet_lengths_20260219.txt` | |
| `--limit N` | 0 | 施放 N 次後停止，0 不限制 |
| `--mob ID` | 0 | 目標魔物，0 時用 2410 |
| `--spot MAP,X,Y` | `prt_fild08,170,370` | |
| `--mob-at DX,DY` | 無 | 目標離測試點幾格 |
| `--party NAME` | 無 | 先組隊 |
| `--ally-user`、`--ally-password`、`--ally-name`、`--ally-char-id`、`--ally-spot` | 無 | 第二個 client 當隊友 |
| `--restarts N` | 3 | 重開次數 |
| `--redo CLASSES` | 無 | 重測這幾類結果 |
| `--redo-skills IDS`、`--skills IDS` | 無 | 前者重測，後者只測指定技能 |
| `client_args…` | 無 | 寫在 `--` 後面，傳給 client |

`skill_sweep_parallel.py`：

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--out DIR` | 必填 | 合併結果 |
| `--plan`、`--cases`、`--rathena`、`--cwd`、`--select` | 同上 | |
| `--map pvp\|gvg` | 無 | 搭配 `--select nonpass` |
| `--spot MAP,X,Y` | 各帳號自己的地點 | |
| `--skills`、`--jobs` | 全部 | |
| `--runners N` | 腳本內建的帳號數 | 同時開幾個 client，最多 8 |
| `--accounts A,B` | 全部 | 只用這幾個帳號 |
| `--client`、`--packet-lengths`、`--appearance` | 沿用 `skill_sweep.py` 或 client 的預設 | |
| `--client-args TEXT` | 無 | 空白分隔 |
| `--server-port PORT` | 無 | 連 `ro_server`，不查 rAthena 資料庫 |
| `--no-ally` | 關 | 不開隊友 |
| `--dry-run` | 關 | 只印分配方式 |
| `--markdown FILE` | 專案的測試結果頁 | |

### 9.2 改寫前後比對

`refactor_baseline.py` 讓 client 跑固定情境，保存截圖和過濾後的紀錄，再比較兩次結果，用來確認整理程式沒有改變行為。

| 子命令 | 參數 |
| --- | --- |
| `record OUT_DIR` | `--exe`（`build/ro_client/Release/ro_client.exe`）、`--online`、`--only NAME,…`、`--packet-lengths`（`protocol/packet_lengths_20260219.txt`）、`--user`（`tester4`）、`--password`（`tester`） |
| `compare BASE NEW` | `--report FILE` |

截圖差異超過門檻、情境缺少、當掉或逾時，都算失敗。

### 9.3 規則檢查與自我測試

| 腳本 | 參數 | `ctest` 名稱 | 檢查什麼 |
| --- | --- | --- | --- |
| `check_packet_lengths.py` | `table ROOT` | `ro_packet_lengths` | 長度表格式，以及和 `packets.yaml` 一致 |
| 同上 | `robrowser ROOT [--js FILE]` | `ro_packet_lengths_vs_robrowser` | 和 roBrowserLegacy 的差異都已登記；沒有來源時略過 |
| `check_render_no_send.py` | `[ROOT]` | `ro_render_no_send` | 繪製程式不能送封包 |
| `check_render_textures.py` | `[ROOT]` | `ro_render_textures` | 用 `add_texture` 放的圖，同一個檔案要先問 `has_texture`；換地圖後圖會不見 |
| `test_datagen_parsers.py` | 無 | `ro_datagen_parsers_selftest` | §3 的解析函式 |
| `test_build_mob_drops.py` | 無 | `ro_build_mob_drops_selftest` | 掉落、地圖專屬掉落、等級差、出怪數量與重生時間 |
| `test_build_map_npcs.py` | 無 | `ro_build_map_npcs_selftest` | NPC 載入順序、傳點、複製、隱藏 |
| `test_install_server.py` | 無 | `ro_install_server_selftest` | 免費服飾商店會裝、測試用 NPC 不會、使用者加的檔案留著 |
| `test_own_names.py` | 無 | `ro_own_names_selftest` | 官方名稱優先，沒有才用 `own_*.tsv`；同名的技能和狀態分得開 |
| `test_item_texts.py` | 無 | `ro_item_texts_selftest` | 從伺服器腳本產生的物品說明 |
| `test_build_hd_pack.py` | 無 | `ro_build_hd_pack_selftest` | 暗邊、快取鍵、縮小；缺套件時略過 |
| `test_refactor_baseline.py` | 無 | `ro_refactor_baseline_selftest` | 比對工具抓得到缺少和失敗 |
| `test_test_backend.py` | `[--offline]` | 沒有登記 | 測試資料的備份與還原。沒加 `--offline` 會連本機資料庫 |

## 10. `tools/skill_cases`

`gen_skill_cases.py` 產生 `cases.json`，每個案例寫明職業、技能、目標、需要的武器與狀態、施放前後的指令，以及怎樣算成功。

只列技能再逐一施放，會有很多「失敗」其實是條件不對，例如沒裝備弓、治癒的目標不是不死系、陷阱放在已經有陷阱的格子。案例把條件寫清楚，剩下的失敗才值得查。

| 參數 | 預設 |
| --- | --- |
| `--appearance FILE` | `build/appearance_db.json` |
| `--rathena DIR` | `upstream/rathena` |
| `--twro-items FILE` | `build/ui_partials.tsv`，只選 twRO 有的裝備 |
| `--notes FILE` | 測試總帳的手寫註記。這個檔案沒有附在公開版，要自己指定 |
| `--old-plan FILE` | `build/skill_list.tsv`，標出條件有變的案例 |
| `--old-results FILE` | `assets/skill-test/full2/results.tsv` |
| `--out FILE` | 同資料夾的 `cases.json` |
| `--summary` | 關；印出各職業的數量 |

`cases.json` 沒有附在公開版，要執行腳本產生。同資料夾的 `ledger-setup-notes.tsv` 記錄哪些技能因為條件改變而需要重測，由 `skill_ledger.py --notes` 讀取。

## 11. `tools/icons`

`make_icons.py` 用 Pillow 畫出每支程式的圖示，圖案全部由程式產生，不使用遊戲素材。

| 參數 | 說明 |
| --- | --- |
| `--preview FILE` | 另外輸出一張總覽圖 |

C++ 程式的圖示寫到 `tools/icons/<程式名>.ico`，CMake 的 `ro_install_program` 會把同名檔案嵌進執行檔。C# 程式的圖示寫在各自的 `.csproj` 旁。新增程式時，在腳本的 `PROGRAMS` 加一列，再執行一次。`ro_city_viewer` 目前沒有登記，所以沒有圖示。

## 12. 建置、命令列與驗證

腳本不需要建置。要用到的執行檔在 `build/tools/Release/`，選項見 [256 §2.3](256-command-line-tools-design.md#23-建置)。參數以上面的表格為準，有命名參數的腳本也可以執行 `python 腳本 --help`；只收位置參數的腳本請看檔案開頭的說明。

確認腳本本身和進 Git 的產物：

```powershell
ctest --test-dir build -C Release -R "selftest|packets_gen|packet_lengths|render_no_send" --output-on-failure
python tools/datagen/gen_packets.py --check
python tools/datagen/gen_item_use_effects.py --check
python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv --check
python tools/docs/build_job_paths.py --check
python tools/docs/build_index.py --check
```

確認產生的資料：

1. 看 stderr 的筆數。更新資源後突然變少，多半是檔名或欄位改了。
2. 用 `ro_appearance_audit` 檢查外觀表。
3. 用 `ro_client --trace` 啟動，主控台會印出多數資料表讀到幾筆。
4. 打開對應的視窗，抽幾筆和來源比對。

## 13. 已知限制

- 外觀 ID 對應檔名的規則有一部分是推論，要靠稽核和 Studio 找出錯誤。
- 解析 JavaScript 和 NPC 腳本的程式只支援目前用到的語法。上游換寫法時可能漏資料，所以要比較筆數。
- `gen_packet_lengths.py` 只支援 MSVC，其他系統可以使用 repo 內已經產生的表。
- `build_hd_pack.py` 只支援 CUDA。
- 情境腳本多半寫死測試帳號、角色和地點，資料庫裡沒有這些角色時要先建立，或用參數指定。
