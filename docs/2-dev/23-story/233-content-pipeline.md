# 233 全端操作與內容製作指南（`ro_server` ＋ `ro_client` ＋ 圖檔／特效管線）

> 依據 commit：`6aa1446`｜日期：2026-12-16
>
> 本指南說明如何從零啟動本機 `ro_server` 與 `ro_client` 連線遊玩，以及如何**跨端同步修改 Server、Client 與圖檔／特效檔**，自行製作任務、道具、角色／怪物／NPC、技能與特效。所有路徑皆相對於 repo 根目錄；凡非本次實測而自原始碼或上游慣例推導之處，均標註「推論」。

---

## 1. 如何使用（從零啟動到進遊戲）

### 1.1 環境與前置準備

| 項目 | 需求與位置 | 用途 |
| --- | --- | --- |
| .NET SDK | `10.0.405` 以上（`ro_server/global.json`） | 建置與執行 `ro_server`（`net10.0`） |
| Docker Desktop / Docker Engine | 任一近期版本（`ro_server/docker/compose.yml`） | 啟動 PostgreSQL 17（綁定 `127.0.0.1:5440`） |
| `ro_client` 與工具組 | `dist/ro_client.exe`、`dist/studio/ro_studio.exe`、`build/tools/Release/ro_grf_tool.exe`、`build/tools/Release/ro_lub_dump.exe` | 連線遊玩、預覽圖檔、打包 GRF、解讀 `.lub`（建置見 [101 建置指南](../../1-guide/101-build-server-and-client.md)） |
| twRO 基礎資源 | `assets/twro/data0.grf`、`data.grf`（選配 `event.grf`）、`assets/twro/System/*.lub` | 客戶端讀取地圖、精靈圖、材質、音效與資料表 |
| 外觀表與衍生 TSV | `build/appearance_db.json`、`quest_db.tsv`、`ui_partials.tsv`、`hat_effect_db.tsv` | 由 `tools/datagen/*.py` 產生，供 `ro_client` 查表 |

#### 建立 `ro_server/rathena` 目錄連結（必做）

`ro_server` 依 F10 規範不複製 `upstream/rathena`，啟動時直接經由 `ro_server/rathena` 唯讀存取上游資料庫與 NPC 腳本（預設見 `ro_server/src/RoServer.Bootstrap/ServerConfig.cs` 的 `RathenaPath = "rathena"`）。若工作區尚未建立此連結，請依作業系統執行：

- **Windows（PowerShell / CMD，不需系統管理員權限）**：
  ```powershell
  cmd /c mklink /J ro_server\rathena upstream\rathena
  ```
  > 移除 junction 時只能使用 `cmd /c rmdir ro_server\rathena`，切勿加 `/s` 或使用 `rm -rf`，以免誤刪 `upstream/rathena` 內容。
- **macOS / Linux**：
  ```bash
  ln -s ../upstream/rathena ro_server/rathena
  ```

#### 建置 `ro_server`

```bash
dotnet build ro_server/RoServer.slnx -c Release
```

產物輸出至 `build/ro_server/bin/RoServer.Host/Release/net10.0/`（Windows 為 `ro_server.exe`，macOS/Linux 可執行 `ro_server` 或直接用 `dotnet run --project ro_server/src/RoServer.Host -- ...`）。

---

### 1.2 啟動資料庫、建立 GM 帳號／角色與連線

#### 步驟 1：啟動 PostgreSQL

```bash
docker compose -f ro_server/docker/compose.yml up -d
```

容器啟動 PostgreSQL 17 並只綁定 `127.0.0.1:5440`（帳號／密碼／資料庫名皆為 `ro`），與 `server/docker-compose.yml` 的 rAthena MariaDB 互不衝突。

#### 步驟 2：套用資料庫遷移並建立 GM 帳號與角色

以下以 Windows PowerShell 變數 `$srv` 為例（macOS/Linux 請改用 `build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server` 或 `dotnet run --project ro_server/src/RoServer.Host --`）：

```powershell
$srv = 'build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe'

# 1. 套用 ro_server/db/migrations/*.sql（首次或更新後執行）
& $srv --migrate

# 2. 建立 GM 帳號：--add-account USER PASS M|F [GROUP]（GROUP >= 10 可使用 @ GM 指令）
& $srv --add-account myname mypass M 99

# 3. 建立初心者角色（--add-char 預設出生於 prontera 156,191；用 client 創角畫面建立的從船艙 iz_int 18,26 開始）
& $srv --add-char myname MyHero
```

> 預設設定位於 `ro_server/conf/ro_server.json`，未列出的欄位沿用 `ro_server/src/RoServer.Bootstrap/ServerConfig.cs` 預設值：`LoginPort = 7900`、`CharPort = 7121`、`MapPort = 7122`、`StartMap = "prontera"`（156, 191）。這些埠號與 rAthena（6900 / 6121 / 5121）錯開，可同時執行。

#### 步驟 3：啟動 `ro_server`

```powershell
# 一般啟動
& $srv

# 開發模式：同時啟用 C# NPC 熱重載與 Server MCP（127.0.0.1，連線資訊寫入 build/ro_server_mcp.json）
& $srv --content-reload --mcp
```

#### 步驟 4：啟動 `ro_client` 連上本機 `ro_server`

```powershell
$grfs = @('assets/twro/data0.grf')
if (Test-Path -LiteralPath 'assets/twro/event.grf') { $grfs += 'assets/twro/event.grf' }
$grfs += 'assets/twro/data.grf'

# 連上本機 ro_server（注意埠號為 7900）
& ./dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --appearance build/appearance_db.json @grfs
```

若要略過手動輸入帳密快速進場測試，可加上 `--user myname --password mypass --char MyHero`；若要觀察收送封包與音效日誌，可加上 `--trace`。

---

### 1.3 本機開發啟動與測試迴圈（UML 循序圖）

```mermaid
sequenceDiagram
    actor Dev as 開發者
    participant Edit as 檔案與資產<br/>(import YAML / Content / GRF / datagen)
    participant Srv as ro_server<br/>(7900 / 7121 / 7122)
    participant Cli as ro_client<br/>(--online --port 7900)
    participant MCP as Server / Client MCP

    Dev->>Edit: 修改內容（YAML / NPC / C# Content / 圖檔）
    alt 僅修改 RoServer.Content/*.cs（已開 --content-reload）
        Dev->>Srv: dotnet build ro_server/src/RoServer.Content
        Srv->>Srv: ~500ms 偵測 DLL 變更，重建 AssemblyLoadContext
        Srv-->>Cli: 進行中對話送出 ZC_CLEAR_DIALOG 並替換 NPC
    else 修改 data/import/*.yml、NPC 腳本或 Core 程式
        Dev->>Srv: Ctrl+C（自動存檔）並重啟 ro_server
        Srv->>Srv: 重讀 upstream/rathena + ro_server/data/import/
    else 修改 Client 圖檔／.lub
        Dev->>Edit: ro_grf_tool pack 補丁 GRF + 重跑 tools/datagen/*.py
        Dev->>Cli: 重啟 ro_client（掛載補丁 GRF 與新版表單）
    end
    Dev->>Cli: 登入並以 GM 指令（@item / @monster / @useskill / @effect）測試
    Cli->>Srv: 封包互動（PACKETVER 20260219）
    Srv-->>Cli: 回傳狀態、對話、特效與外觀封包
    opt 自動化驗證
        Dev->>MCP: 呼叫 server_info / get_player / gm_command / screenshot
        MCP-->>Dev: 回傳結構化狀態與畫面截圖
    end
```

---

## 2. 全端資產與資料流總覽（Server ＋ Client ＋ 圖檔）

RO 的架構將**邏輯數值（Server）**與**畫面文字／精靈圖／特效（Client）**分離，兩端不直接傳輸圖片或中文說明，而是透過共用的**整數 ID（或 AegisName）**對齊。任何自訂內容只要「Server 端定義規則、Client 端補齊表單與圖檔、兩邊 ID 一致」，就能在遊戲內完整呈現。

```mermaid
flowchart LR
    subgraph SERVER["Server 側（ro_server）"]
        direction TB
        UP["upstream/rathena/<br/>db/re/*.yml, npc/re/*.txt<br/>（透過 ro_server/rathena 唯讀）"]
        IMP["ro_server/data/import/<br/>db/*.yml, mob_skill_db.txt, npc/*.conf"]
        CS["ro_server/src/RoServer.Content/<br/>C# ContentNpc（支援熱重載）"]
        CORE["ro_server/src/RoServer.Core/<br/>Data/*Db, Skills/*, Status/*"]
        PG[("PostgreSQL 17<br/>127.0.0.1:5440")]

        UP --> CORE
        IMP -->|覆寫與新增| CORE
        CS -->|經 RoServer.GameApi| CORE
        CORE <--> PG
    end

    subgraph ALIGN["跨端對齊鍵（ID / 名稱）"]
        direction TB
        K1["Quest ID"]
        K2["Item ID / View ID"]
        K3["Job ID / Mob ID / NPC Sprite ID"]
        K4["Skill ID / AegisName"]
        K5["Effect ID / EFST ID / HatEffect ID"]
    end

    subgraph CLIENT["Client 側（ro_client ＋ 圖檔）"]
        direction TB
        GRF["assets/twro/data0.grf + data.grf<br/>＋ 自訂補丁 custom.grf（後掛優先）"]
        LUB["assets/twro/System/*.lub<br/>iteminfo_new / OngoingQuestInfoList_True<br/>＋ GRF 內 datainfo/*.lub, skillinfoz/*.lub"]
        GEN["tools/datagen/*.py<br/>build_appearance.py / build_quest_db.py<br/>build_ui_partials.py / build_hat_effects.py"]
        TBL["build/ 衍生表單<br/>appearance_db.json / quest_db.tsv<br/>ui_partials.tsv / hat_effect_db.tsv"]
        RC["ro_client<br/>（SDL3 + OpenGL + ro_core）"]

        GRF --> GEN
        LUB --> GEN
        GEN --> TBL
        GRF -->|SPR/ACT/BMP/TGA/PAL/STR/WAV| RC
        TBL --> RC
    end

    CORE <==> |"TCP 封包<br/>PACKETVER 20260219"| K1
    CORE <==> K2
    CORE <==> K3
    CORE <==> K4
    CORE <==> K5
    K1 <==> RC
    K2 <==> RC
    K3 <==> RC
    K4 <==> RC
    K5 <==> RC
```

> **重要原則**：
> - `upstream/rathena` 是唯讀參考，所有伺服器客製資料一律放在 `ro_server/data/import/`，或以 C# 撰寫於 `ro_server/src/RoServer.Content/`。
> - `assets/twro/*.grf` 原始檔不要直接改寫，所有自訂圖檔、音效、資料表都應另行打包成**補丁 GRF** 並掛載在 `data.grf` 之後覆蓋（見第 7 節）。

---

## 3. 如何新增自己的任務流程（Quest）

### 3.1 任務狀態生命週期（UML 狀態圖）

對應 `RoServer.GameApi/QuestsStorage.cs:7` 的 `QuestStateValue`（`Inactive = 0`、`Active = 1`、`Complete = 2`）與 `QuestCheckType`（`HaveQuest`、`PlayTime`、`Hunting`）：

```mermaid
stateDiagram-v2
    [*] --> NotStarted: 未接取（checkquest = -1）
    NotStarted --> Active: setquest(id) / Api.Quest.Set
    Active --> Active: 打怪擊殺更新狩獵計數（ZC_UPDATE_MISSION_HUNT）
    Active --> ReadyToTurnIn: 狩獵達標（HUNTING = 2）或時限到期（PLAYTIME = 2）
    Active --> Active: changequest(old, new) 切換任務階段
    ReadyToTurnIn --> Complete: completequest(id) / Api.Quest.Complete
    Active --> NotStarted: erasequest(id) / Api.Quest.Erase（放棄或重置）
    Complete --> NotStarted: erasequest(id)（可重複任務重置）
    Complete --> [*]
```

### 3.2 任務接取、狩獵與回報流程（UML 循序圖）

```mermaid
sequenceDiagram
    actor Player as 玩家（ro_client）
    participant NPC as 任務 NPC<br/>（rAthena 腳本或 ContentNpc）
    participant Srv as ro_server<br/>（Core/Quests）
    participant Mob as 目標魔物（MapActor）

    Player->>NPC: 點擊 NPC（CZ_CONTACTNPC）
    NPC-->>Player: ZC_SHOW_IMAGE（cutin 立繪）＋ ZC_SAY_DIALOG / ZC_MENU_LIST
    Player->>NPC: 選擇「接受任務」
    NPC->>Srv: setquest 900001（或 Api.Quest.Set）
    Srv-->>Player: 送出新增任務封包（同步至 Alt+U 任務視窗，查 quest_db.tsv）
    Player->>Mob: 擊殺目標魔物（如 PORING）
    Mob->>Srv: 觸發擊殺事件，累加任務狩獵計數
    Srv-->>Player: 推送狩獵計數更新（Alt+U 進度即時跳動）
    Player->>NPC: 回到 NPC 對話
    NPC->>Srv: checkquest(900001, HUNTING) == 2
    NPC->>Srv: completequest 900001 ＋ getitem / getexp 發獎勵
    Srv-->>Player: 更新任務為已完成 ＋ 發放道具與經驗值
```

### 3.3 Server 端實作

#### 1) 定義任務資料：`ro_server/data/import/db/quest_db.yml`

格式對照 `upstream/rathena/db/re/quest_db.yml:48-51`（`Header.Type: QUEST_DB`、`Version: 3`）：

```yaml
Header:
  Type: QUEST_DB
  Version: 3

Body:
  - Id: 900001
    Title: 普隆德拉波利討伐
    TimeLimit: 0
    Targets:
      - Mob: PORING
        Count: 5
        Location: prt_fild08
        MapName: 普隆德拉南門外
    Drops:
      - Mob: PORING
        Item: Jellopy
        Count: 1
        Rate: 5000
```

> `Id` 請避開官方任務編號區間（例如使用 `900000` 以上）；`Targets.Mob` 與 `Drops.Item` 填寫 rAthena 的 `AegisName`；`Rate: 10000` 代表 100%。

#### 2) 撰寫任務 NPC（二選一）

- **方式 A：rAthena NPC 腳本（適合沿用 rAthena 語法）**
  在 `ro_server/data/import/npc/` 新增腳本（例如 `custom_quest.txt`），並在 `ro_server/data/import/npc/` 下的 `.conf`（參考 `ro_server/data/import/npc/ro_client_test.conf`）掛載 `npc: npc/custom_quest.txt`（路徑相對於 `ro_server/data/import`）：
  ```text
  prontera,158,188,4	script	波利討伐委託人#custom	109,{
      cutin "kafra_01", 2;
      if (checkquest(900001, HUNTING) == 2) {
          mes "[委託人]";
          mes "太棒了！這是你的獎勵。";
          completequest 900001;
          getitem 501, 5;
          getexp 500, 200;
          close2;
          cutin "", 255;
          end;
      }
      if (checkquest(900001) == 1) {
          mes "[委託人]";
          mes "請到普隆德拉南門外（prt_fild08）討伐 5 隻波利。";
          close2;
          cutin "", 255;
          end;
      }
      mes "[委託人]";
      mes "願意幫忙清理南門外的波利嗎？";
      next;
      if (select("沒問題:下次再說") == 1) {
          setquest 900001;
          mes "任務已登錄到你的任務視窗（Alt+U）！";
      }
      close2;
      cutin "", 255;
      end;
  }
  ```

- **方式 B：C# `ContentNpc`（支援 `--content-reload` 熱重載，直接寫 UTF-8 中文）**
  在 `ro_server/src/RoServer.Content/Npcs/` 新增類別繼承 `ContentNpc`。完整範例（接任務、打怪、領獎）見 [231 新增劇情流程](231-adding-story-quests.md) §3.3，可用的操作見 [232 C# NPC 操作參考](232-content-npc-howto.md)。

### 3.4 Client 端與圖檔

1. **任務文字表（`System/OngoingQuestInfoList_True.lub` → `build/quest_db.tsv`）**
   `ro_client` 的任務視窗（`Alt+U`，`ro_client/src/windows/quest_window.cpp`）會讀取與 `appearance_db.json` 同目錄下的 `quest_db.tsv`。
   - 先從 twRO 的 lub 產生：
     ```bash
     python3 tools/datagen/build_quest_db.py --lub-tool build/tools/Release/ro_lub_dump.exe \
       assets/twro/System/OngoingQuestInfoList_True.lub > build/quest_db.tsv
     ```
   - 再把自訂任務加在檔案最後，一行一個，UTF-8，欄位用 Tab 分隔：編號、標題、摘要、說明（`\n` 換行）、Base 經驗、Job 經驗、NPC 圖檔名、X、Y。範例見 [`quest_db.tsv`](examples/courier-story/quest_db.tsv)。重新產生後要再加一次。
     > `ro_lub_dump` 只讀編譯過的 Lua 5.1 `.lub`，不吃純文字 `.lua`。
2. **NPC 對話立繪（`cutin`）**
   `ro_client/src/render/render_windows.cpp:306-315` 會依 `ZC_SHOW_IMAGE` 的名稱讀取：
   - 路徑：`data/texture/유저인터페이스/illust/<name>.bmp`（未附副檔名時自動補 `.bmp`）。
   - 透明色鍵：BMP 使用洋紅色 `#FF00FF` 作為透明背景（推論：與介面 BMP 共用洋紅色鍵規則）。

---

## 4. 如何新增道具（Item）

### 4.1 道具建立、顯示與互動流程（UML 循序圖）

```mermaid
sequenceDiagram
    actor Player as 玩家（ro_client）
    participant Srv as ro_server<br/>（ItemDb / Inventory）
    participant Asset as Client 表單與 GRF<br/>(appearance_db / ui_partials / GRF)

    Player->>Srv: 聊天輸入 @item 990002 1
    Srv->>Srv: 查 ItemDb（upstream + data/import/db/item_db.yml）
    Srv-->>Player: ZC_ITEM_PICKUP_ACK（0x0b41）送出 Item ID 990002
    Player->>Asset: 查 appearance_db.json 得 resource_name 與 view_id
    Player->>Asset: 讀 item/<res>.bmp（24x24 背包圖示，#FF00FF 透明）
    Player->>Player: Alt+E 背包顯示圖示；滑鼠懸停／右鍵查 ui_partials.tsv 讀 collection/<res>.bmp（75x100）與說明
    alt 雙擊使用消耗品
        Player->>Srv: CZ_USE_ITEM2（0x0439）
        Srv->>Srv: 執行 item_db.yml 的 Script（如 itemheal）
        Srv-->>Player: ZC_USE_ITEM_ACK（0x01c8）扣數量並回血
    else 雙擊穿戴裝備／頭飾
        Player->>Srv: CZ_REQ_WEAR_EQUIP（0x0998）
        Srv->>Srv: 驗證職業／等級／部位，套用 Script 與 BonusPort
        Srv-->>Player: ZC_REQ_WEAR_EQUIP_ACK（0x0999）＋ ZC_SPRITE_CHANGE（0x01d7 帶 View ID）
        Player->>Asset: 讀 악세사리/남|여/<acc>.spr/.act 與 hat_effect_db.tsv
    else 拖出視窗丟在地上
        Player->>Srv: CZ_ITEM_THROW（0x0363）
        Srv-->>Player: ZC_ITEM_ENTRY（0x0add）
        Player->>Asset: 讀 data/sprite/아이템/<res>.spr/.act 繪製地面掉落物
    end
```

### 4.2 Server 端：`ro_server/data/import/db/item_db.yml`

`ro_server` 啟動時會透過 `RathenaPaths.Resolve` 讀取 `ro_server/data/import/db/item_db.yml`（目前已有 `Id: 990001` 的 `Content_Welcome_Apple` 範例）。格式對照 `upstream/rathena/db/re/item_db_equip.yml:87-90`（`Header.Type: ITEM_DB`、`Version: 3`），以下一次示範**消耗品、頭飾裝備（含 `View` ID）、卡片（含 `Script` bonus）**：

```yaml
Header:
  Type: ITEM_DB
  Version: 3

Body:
  # 1. 消耗品（補血）
  - Id: 990002
    AegisName: Custom_Berry_Juice
    Name: Custom Berry Juice
    Type: Healing
    Buy: 500
    Weight: 30
    Script: |
      itemheal rand(120,180),0;

  # 2. 上中頭飾裝備（View 對應 Client 的 accessoryid / accname）
  - Id: 990003
    AegisName: Custom_Star_Crown
    Name: Custom Star Crown
    Type: Armor
    Buy: 20000
    Weight: 100
    Defense: 10
    Slots: 1
    Locations:
      Head_Top: true
    EquipLevelMin: 10
    Refineable: true
    View: 2001
    Script: |
      bonus bAllStats,2;

  # 3. 卡片（可插在頭飾）
  - Id: 990004
    AegisName: Custom_Star_Card
    Name: Custom Star Card
    Type: Card
    Buy: 20
    Weight: 10
    Locations:
      Head_Top: true
    Script: |
      bonus bMaxHP,300;
      bonus bMatkRate,5;
```

> 支援的 `bonus` 指令清單可查 `docs/4-status/42-coverage/425-server-item-bonus-coverage.md`（由 `ro_server/tools/gate/bonus_coverage.py` 自動統計 `RoServer.Core/Status/BonusPort.cs` 的實作狀態）。

### 4.3 Client 端表單與必要圖檔

#### 1) 物品資訊表（`System/iteminfo_new.lub`）

在自訂的 `iteminfo_custom.lua`（格式同 `iteminfo_new.lub` 的 `tbl` 表）加入條目：

```lua
tbl = {
  [990003] = {
    unidentifiedDisplayName = "神秘皇冠",
    unidentifiedResourceName = "custom_star_crown",
    unidentifiedDescriptionName = { "尚未鑑定的物品。" },
    identifiedDisplayName = "星辰皇冠",
    identifiedResourceName = "custom_star_crown",
    identifiedDescriptionName = {
      "閃耀星光的自訂頭飾。",
      "全能力 +2。",
      "系列 : ^777777頭具^000000 防禦 : ^77777710^000000",
      "位置 : ^777777頭上^000000 重量 : ^77777710^000000"
    },
    slotCount = 1,
    ClassNum = 2001
  }
}
```

接著重跑兩支產生器：
- **產生 `ui_partials.tsv`（物品詳細資訊視窗的說明文字、插槽數與資源名）**：
  `tools/datagen/build_ui_partials.py` 讀取 `--system` 目錄下的 `iteminfo_new.lub`、`mapInfo.lub`、`PrivateAirplane_True.lub`：
  ```bash
  python3 tools/datagen/build_ui_partials.py \
    --lub-tool /abs/path/to/build/tools/Release/ro_lub_dump.exe \
    --system assets/twro/System \
    --grf-tool /abs/path/to/build/tools/Release/ro_grf_tool.exe \
    --grf assets/twro/data.grf > build/ui_partials.tsv
  ```
- **產生 `appearance_db.json`（圖示資源名、裝備部位、`ClassNum` 外觀對照）**：
  `tools/datagen/build_appearance.py` 支援重複傳入 `--item-info`（後蓋前）與 `--item-db`（前優先），把 `iteminfo_custom.lua` 接在官方 `iteminfo_new.lub` 後面、把 `ro_server/data/import/db/item_db.yml` 接在官方 `item_db_equip.yml` 前面即可（完整指令見第 7.3 節）。

#### 2) 道具必備圖檔、尺寸與透明色鍵規則

| 用途 | GRF 內路徑 | 格式與建議尺寸 | 透明與備註 |
| --- | --- | --- | --- |
| 背包／快捷列圖示 | `data/texture/유저인터페이스/item/<res>.bmp` | 8-bit / 24-bit BMP，**24×24** | 洋紅色 `#FF00FF` 為透明色鍵（`ro_client/src/app/client_app.cpp:432-435`） |
| 物品說明大圖 | `data/texture/유저인터페이스/collection/<res>.bmp` | BMP，**75×100** | 洋紅色 `#FF00FF` 透明（`ro_client/src/windows/partials_ui.cpp:80`） |
| 地面掉落物 | `data/sprite/아이템/<res>.spr` 與 `.act` | RO SPR ＋ ACT | 由 `ro::AppearanceDb::resolve_item` 讀取（`ro_client/src/world/item_sprites.hpp`） |
| 頭飾穿戴外觀 | `data/sprite/악세사리/남/남<acc>.spr/.act`<br/>`data/sprite/악세사리/여/여<acc>.spr/.act` | RO SPR ＋ ACT | `<acc>` 來自 GRF 內 `accessoryid.lub` ＋ `accname.lub`（`View` / `ClassNum` 對應） |
| 披風（Robe）外觀 | `data/sprite/로브/<name>/<남\|여>/<body_gender>.spr/.act` | RO SPR ＋ ACT | 依 `spriterobename.lub`（見 `build_appearance.py:1879`） |
| 頭飾特效（選配） | `data/texture/effect/<file>.str` ＋ `build/hat_effect_db.tsv` | STR / EffectTable ID | 由 `tools/datagen/build_hat_effects.py` 從 `data/luafiles514/lua files/hateffectinfo/hateffectids.lub` 與 `hateffectinfo.lub` 產生；由 `ro_client/src/effects/entity_fx.hpp` 處理 `ZC_EQUIPMENT_EFFECT`（`0x0a3b`） |

> 頭飾特效表產生指令：
> ```bash
> python3 tools/datagen/build_hat_effects.py \
>   --lub-tool /abs/path/to/build/tools/Release/ro_lub_dump.exe \
>   --grf assets/twro/data.grf > build/hat_effect_db.tsv
> ```

---

## 5. 如何新增角色／怪物／NPC（Character / Job / Mob / NPC）

### 5.1 RO 紙娃娃（Paperdoll）層疊結構（UML 類別／組合圖）

對應 `ro_core/include/ro/paperdoll.hpp`（`DollSlot`、`DollLayers`、`DollPose`）與 `ro_core/include/ro/appearance.hpp`（`Appearance`、`BodyVariant`）：

```mermaid
classDiagram
    class Appearance {
        +BodyVariant variant (male / female)
        +AppearanceIds ids
        +optional~uint32~ body_palette
        +optional~uint32~ hair_palette
    }
    class DollLayers {
        <<array of DollAsset>>
        +body : 身體 SPR/ACT（含職業坐騎身體）
        +head : 頭部 SPR/ACT（髮型 + 脖子錨點）
        +hat_top : 上頭飾 SPR/ACT
        +hat_middle : 中頭飾 SPR/ACT
        +hat_bottom : 下頭飾 SPR/ACT
        +weapon : 武器 SPR/ACT
        +weapon_effect : 武器特效
        +weapon_trail : 武器揮擊殘影
        +shield : 盾牌 SPR/ACT
        +robe : 披風 SPR/ACT
    }
    class Palette {
        +256 色 RGBA 表（.pal）
        +body : data/palette/몸/
        +hair : data/palette/머리/
    }
    class DollPose {
        +size_t base_action (0站立/1走路/2坐下...)
        +uint character_direction (0..7)
        +uint camera_direction (0..7)
        +uint head_direction (0正面/1右/2左)
    }

    Appearance *-- DollLayers : 解析為各部位圖層
    Appearance o-- Palette : 套用衣服／髮色染色
    DollLayers ..> DollPose : compose_character() 依方向與錨點合成 DrawCommand
```

> 坐騎（大嘴鳥、龍、狼、魔導機甲、坐騎韁繩等）在 RO 裡是以「替換 `body` 層的坐騎專屬 SPR/ACT」實作，詳見 [坐騎身體](../../3-features/31-render/319-mount-bodies.md)。

---

### 5.2 情境 A：新增怪物或 NPC（最常用）

#### 1) Server 端

- **新增怪物定義**：編輯 `ro_server/data/import/db/mob_db.yml`（格式見 `upstream/rathena/db/re/mob_db.yml`）：
  ```yaml
  Header:
    Type: MOB_DB
    Version: 3

  Body:
    - Id: 25001
      AegisName: CUSTOM_STAR_PORING
      Name: Star Poring
      Level: 15
      Hp: 1200
      BaseExp: 350
      JobExp: 200
      Attack: 35
      Defense: 5
      Size: Medium
      Race: Plant
      Element: Holy
      ElementLevel: 1
      WalkSpeed: 200
      AttackDelay: 1200
      AttackMotion: 672
      DamageMotion: 480
      Ai: 06
      Drops:
        - Item: Custom_Berry_Juice
          Rate: 3000
  ```
- **（選配）新增怪物技能**：編輯 `ro_server/data/import/db/mob_skill_db.txt`（19 欄逗號分隔，載入器見 `ro_server/src/RoServer.Core/Data/MobSkillDb.cs:1-8`，順序為 `db/re/mob_skill_db.txt` → `db/import/mob_skill_db.txt`）。
- **刷怪腳本或新增 NPC**：在 `ro_server/data/import/npc/` 放刷怪設定（如 `prt_fild08,0,0	monster	Star Poring	25001,10,5000`）或 NPC 腳本／`ContentNpc`，並在 `data/import/npc/*.conf` 登錄。

#### 2) Client 端與圖檔

1. **精靈圖與動作檔**：
   - 怪物：`data/sprite/몬스터/<res>.spr` 與 `.act`
   - NPC：`data/sprite/npc/<res>.spr` 與 `.act`
   - （若為 3D 模型如公會旗／守護者，則放 `data/model/3dmob/<name>.gr2`）
2. **外觀表登錄（`npcidentity.lub` ＋ `jobname.lub` → `appearance_db.json`）**：
   `tools/datagen/build_appearance.py` 從 `--tables` GRF 內的 `data/luafiles514/lua files/datainfo/npcidentity.lub` 與 `jobname.lub` 讀取 `JobNameTable[id] = "<res>"`，依 ID 區間查找 `data/sprite/npc/` 或 `data/sprite/몬스터/`，寫入 `appearance_db.json` 的 `actors` 陣列（`[{id, spr, act}]`）。
   - 若要快速本機驗證自訂怪物／NPC，可將修改後的 `npcidentity.lub`、`jobname.lub` 與新 `.spr/.act` 打包進補丁 GRF 後重跑 `build_appearance.py`，或（僅開發測試用）直接在 `build/appearance_db.json` 的 `actors` 補上一筆 `{"id": 25001, "spr": "data/sprite/몬스터/star_poring.spr", "act": "data/sprite/몬스터/star_poring.act"}`。
3. **動作音效**：
   魔物 ACT 影格內的音效名稱對應 `data/wav/<sound>.wav`（如 `poring_attack.wav`、`poring_damage.wav`、`poring_die.wav`，由 `ro_client/src/audio/audio.cpp` 讀取）。

---

### 5.3 情境 B：新增或修改職業（Job）

修改既有職業數值最單純；若要**新增全新 Job ID**，則是全端異動範圍最大的項目，兩端需同步改動：

| 端點 | 必改檔案／位置 | 說明 |
| --- | --- | --- |
| Server（數值與成長） | `ro_server/data/import/db/job_stats.yml` | 定義 `MaxWeight`、`BaseASPD`、`BonusStats`、`MaxStats`、HP/SP/AP 成長表（對照 `upstream/rathena/db/re/job_stats.yml`） |
| Server（技能樹） | `ro_server/data/import/db/skill_tree.yml` | 定義該職業繼承（`Inherit`）與可學技能清單、前置技能（對照 `upstream/rathena/db/re/skill_tree.yml`） |
| Server（常數與載入器） | `ro_server/src/RoServer.Core/Data/RathenaConstants.cs`<br/>`ro_server/src/RoServer.Core/Data/JobDb.cs`<br/>`ro_server/src/RoServer.Core/Data/JobNames.cs` | `RathenaConstants` 直接從 `upstream/rathena` 標頭解析 `JOB_*` 與 `e_mapid`；若新增 rAthena 不存在的 Job ID，需於 `JobDb`／`JobNames`／`RathenaConstants` 補充對映（推論：因上游標頭不可直接修改） |
| Client（職業名稱） | `ro_client/src/locale/job_titles.hpp` & `.cpp`<br/>`datainfo/pcjobname.lub` | 狀態視窗與技能樹分頁名稱（先查 `job_titles::chinese()`，再回退 `appearance_db.json` 的 `title`） |
| Client（外觀表與技能樹） | `tools/datagen/build_appearance.py`（可用 `--job ID:檔名`）<br/>`skillinfoz/skilltreeview.lub`、`jobinheritlist.lub` | 對應職業身體 SPR 路徑與技能樹 7 欄排版 |
| Client（精靈與染色） | `data/sprite/인간족/몸통/남/<job>_남.spr/.act`<br/>`data/sprite/인간족/몸통/여/<job>_여.spr/.act`<br/>`data/palette/몸/<job>_<남\|여>_<n>.pal` | 男女身體精靈圖（含站立／走路／坐下／攻擊／施法等動作）與職業衣服調色盤（喵族為 `data/sprite/도람족/몸통/` 與 `data/palette/도람족/body/`） |

---

## 6. 如何新增技能與特效（Skill ＋ Effect）

### 6.1 施法、結算與特效播放（UML 循序圖）

```mermaid
sequenceDiagram
    actor Player as 施放者（ro_client）
    participant Srv as ro_server<br/>（SkillDb / SkillImpl / SkillUnits / Status）
    participant Area as 同視野玩家（ro_client）

    Player->>Srv: CZ_USE_SKILL（0x0438）或 CZ_USE_SKILL_TOGROUND（0x0366）
    Srv->>Srv: 查 SkillDb 驗證 SP、距離、冷卻、道具消耗
    alt 有詠唱時間
        Srv-->>Player: ZC_USESKILL_ACK（0x0b1a，帶詠唱毫秒與屬性）
        Srv-->>Area: 廣播 ZC_USESKILL_ACK
        Player->>Player: 頭上顯示詠唱條 ＋ 播詠唱光環 / LockOnTarget（效果 60）
    end
    Note over Srv: 詠唱結束，呼叫對應 SkillImpl
    Srv->>Srv: 計算傷害 / 套用 StatusChange / 建立 SkillUnit（地面技能）
    alt 攻擊技能
        Srv-->>Area: ZC_NOTIFY_SKILL（0x01de，含傷害與次數）
    else 輔助／無傷害技能
        Srv-->>Area: ZC_USE_SKILL（0x09cb）
    else 地面技能與地面物件
        Srv-->>Area: ZC_NOTIFY_GROUNDSKILL（0x0117）＋ ZC_SKILL_ENTRY5（0x09ca）
    end
    opt 附加狀態變化
        Srv-->>Area: ZC_MSG_STATE_CHANGE2（0x0983 / 0x0984）
    end
    Area->>Area: 查 appearance_db.json（skill_effects / skill_units / status_effects）
    Area->>Area: 播放角色動作 ＋ 特效（SPR / STR / 3D / 程式化）＋ WAV 音效
```

### 6.2 Server 端實作（對照 [225 擴充手冊](../22-server/225-how-to-extend.md#6-新增一個技能一種狀態或一項物品-bonus)）

1. **技能數值定義**：在 `ro_server/data/import/db/skill_db.yml`（`Header.Type: SKILL_DB`）宣告 `Id`、`Name`（AegisName）、`MaxLevel`、`Type`、`TargetType`、`Range`、`CastTime`、`AfterCastActDelay`、`Cooldown`、`Requires.SpCost` 等欄位（完整欄位見 `upstream/rathena/db/re/skill_db.yml`）。
2. **掛入職業技能樹**：在 `ro_server/data/import/db/skill_tree.yml` 將該 `Name` 加入目標職業的 `Tree`。
3. **實作技能邏輯**：
   - 在 `ro_server/src/RoServer.Core/Skills/SkillIds.cs` 新增常數。
   - 在 `ro_server/src/RoServer.Core/Skills/<Job>Skills.cs` 新增繼承 `SkillImpl`（或 `WeaponSkillImpl`、`SplashSkillImpl`、`StatusSkillImpl`）的類別，並在 `Register` 與 `SkillImpl.cs` 靜態建構子註冊。
   - 若為地面持續物件（如火牆、安全之壁、陷阱），在 `ro_server/src/RoServer.Core/Skills/SkillUnits.cs` 補上 `UNT_*` 週期與進出場行為。
   - 若附加新狀態，於 `ro_server/data/import/db/status.yml` 與 `ro_server/src/RoServer.Core/Status/StatusChange.cs`、`StatusChangeCalc.cs` 註冊與掛鉤能力值。

### 6.3 Client 端表單、圖示與三種特效格式

1. **技能圖示與說明**：
   - 圖示路徑：`data/texture/유저인터페이스/item/<AegisName>.bmp`（例如 `sm_bash.bmp`，洋紅色 `#FF00FF` 透明；見 `ro_client/src/app/client_app.cpp:446-455`）。
   - 名稱、說明與技能樹版面：來自 GRF 內 `skillinfoz/skillid.lub`、`skillinfolist.lub`、`skilldescript.lub`、`skilltreeview.lub`，經 `tools/datagen/build_appearance.py` 寫入 `appearance_db.json` 的 `skills` 與 `skill_tree`。
2. **技能與特效的關聯表**：
   `tools/datagen/build_appearance.py` 搭配 `--effect-reference upstream/roBrowserLegacy/src/DB` 會產生 `appearance_db.json` 的四張表：
   - `effects`：每個 Effect ID（數字或字串）對應的渲染列清單（`STR`、`SPR`、`CYLINDER`、`3D`、`QuadHorn`、`2D`、`FUNC`、`WAV`）。
   - `skill_effects`：Skill ID 對應到 `beginCastEffectId`、`effectId`、`effectIdOnCaster`、`damageEffectIdOnTarget`、`hitEffectId`、`groundEffectIdByLevel` 等。
   - `skill_units`：地面物件 `UNT_*` ID 對應的循環特效。
   - `status_effects`：狀態 `EFST_*` ID 對應的 `start`（啟動播一次）與 `loop`（持續循環）特效。
3. **三種特效素材格式**：
   - **格式 1：2D 精靈圖特效（SPR ＋ ACT）**
     - 路徑：`data/sprite/이팩트/<name>.spr` 與 `.act`（由 `ro_client/src/render/render_effects.cpp:208` 讀取）。
     - 適合卡通風格、固定畫格動畫（如祝福天使、氣泡、表情符號 `emotion.spr`）。
   - **格式 2：STR 關鍵格特效（`.str` ＋ TGA/BMP 貼圖）**
     - 路徑：`data/texture/effect/<name>.str` 與同目錄下的 `.tga` / `.bmp` 貼圖（解析器在 `ro_core/include/ro/str.hpp`，版本 `0x94`，支援多圖層、旋轉、縮放與 D3D 混色模式）。
     - 適合法陣、雷電、光柱、爆炸等發光疊加特效（例如 `lightning.str`、`safetywall.str`）。
   - **格式 3：程式化特效（C++ 著色器與幾何模擬）**
     - 位置：`ro_client/src/effects/fx_procedural.cpp`、`ro_client/src/effects/fx_prims/` 與 `ro_client/src/render/render_effects_procedural.cpp`。
     - 適合需要動態軌跡、多支投射物或 3D 幾何的特效（例如 `BoltRain` 冰箭／火箭、`IceSpikes` 冰錐、`CastCircle` 魔法陣、`QuadHorn` 冰牆）。若新增這類特效需重新編譯 `ro_client`。
4. **特效與動作音效（WAV）**：
   - 路徑：`data/wav/effect/<name>.wav`（或 `data/wav/<name>.wav`，支援 PCM 與 ADPCM；由 `ro_client/src/audio/audio.cpp` 解碼播放，並依距離衰減）。
   - 在 `effects` 表中以 `{ "type": "WAV", "wav": "effect/custom_boom", "delayStart": 0 }` 掛載，即可隨特效同步發聲。

---

## 7. 自訂圖檔打包、預覽與驗證工作流

### 7.1 用 `ro_studio` 與 `ro_client` 預覽素材

1. **預覽 SPR / ACT / PAL / BMP / TGA（使用 `ro_studio`）**
   直接啟動 `dist/studio/ro_studio.exe`，從選單「檔案 → 掛載資料夾…」掛載你的自訂 `data/` 來源資料夾（或「掛載 GRF…」掛載補丁 GRF），即可在：
   - **資源瀏覽分頁（`--tab 0`）**：預覽 `.spr`/`.act`（切換動作與方向）、`.bmp`/`.tga`（尺寸與圖像）、`.pal`（16×16 調色盤）、`.gat`（可行走格）、`.rsm`/`.rsm2`（模型文字資訊）。
   - **紙娃娃分頁（`--tab 1`）**：試穿自訂頭飾、武器、披風與染色，或用命令列匯出 8 方向動作序列 PNG：
     ```bash
     dist/studio/ro_studio.exe assets/twro/data0.grf assets/twro/data.grf custom_patch.grf \
       --appearance build/appearance_db.json --doll 4008,5,0,0,0,0,0,0,0,0 --equip 990003
     ```
2. **預覽 STR 與組合特效（使用 `ro_client --effect-test`）**
   > 注意：依 `docs/1-guide/103-tools-usage.md` §3.2 與 `ro_studio/src/` 現行實作，`ro_studio` 目前**不直接繪製 `.str` 預覽**（只顯示路徑與檔案大小）。
   請改用 `ro_client` 離線模式直接播放在角色身上的特效（播完會自動重播，可搭配 `--screenshot` 留存驗證）：
   ```bash
   dist/ro_client.exe --map prontera --appearance build/appearance_db.json \
     --effect-test 29 \
     assets/twro/data0.grf assets/twro/data.grf custom_patch.grf
   ```

---

### 7.2 用 `ro_grf_tool pack` 打包補丁 GRF 並覆蓋 `data.grf`

將所有自訂圖檔、音效、資料表依照 GRF 內結構放進工作資料夾（例如 `work/custom_patch/data/...`）：

```text
work/custom_patch/
└── data/
    ├── sprite/
    │   ├── 아이템/custom_star_crown.spr & .act
    │   ├── 악세사리/남/남custom_star_crown.spr & .act
    │   ├── 악세사리/여/여custom_star_crown.spr & .act
    │   ├── 몬스터/star_poring.spr & .act
    │   └── 이팩트/custom_fx.spr & .act
    ├── texture/
    │   ├── 유저인터페이스/item/custom_star_crown.bmp
    │   ├── 유저인터페이스/collection/custom_star_crown.bmp
    │   ├── 유저인터페이스/illust/custom_npc.bmp
    │   └── effect/custom_fx.str & .tga
    └── wav/
        └── effect/custom_boom.wav
```

使用 `ro_grf_tool pack` 打包成 GRF（路徑會自動由 UTF-8 轉為 GRF 內部的 CP949 位元組；若目標檔已存在會拒絕覆蓋，重新打包前請先刪除舊檔）：

```bash
# 資料夾內已含 data/ 層級
build/tools/Release/ro_grf_tool.exe pack custom_patch.grf work/custom_patch --version 0x300 --level 6

# 檢查打包內容與完整性
build/tools/Release/ro_grf_tool.exe info custom_patch.grf
build/tools/Release/ro_grf_tool.exe list custom_patch.grf
build/tools/Release/ro_grf_tool.exe verify custom_patch.grf
```

#### 掛載順序與覆蓋規則

`ro_client`、`ro_studio`、`build_appearance.py` 皆採**「後掛優先（last-wins）」**原則：同一個虛擬路徑以後面傳入的 GRF 覆蓋前面。因此必須將 `custom_patch.grf` 放在 `data.grf` **之後**：

```bash
dist/ro_client.exe --online --host 127.0.0.1 --port 7900 \
  --appearance build/appearance_db.json \
  assets/twro/data0.grf assets/twro/data.grf custom_patch.grf
```

> 開發階段也可以直接把資料夾路徑 `work/custom_patch` 取代 `custom_patch.grf` 傳在最後面，`ro_client` 與 `ro_studio` 支援直接掛載資料夾（見 `docs/1-guide/103-tools-usage.md` §3.5、§4）。

---

### 7.3 重跑 `tools/datagen/` 與進遊戲驗證檢查表

每次新增或修改內容後，依序執行下列步驟完成端對端驗證：

#### 1) 重建 Client 表單

```bash
# 1. 重建外觀表（將自訂 item_db 放前面、自訂 iteminfo 與補丁 GRF 放後面）
python3 tools/datagen/build_appearance.py \
  --grf-tool build/tools/Release/ro_grf_tool.exe --lub-tool build/tools/Release/ro_lub_dump.exe \
  --tables assets/twro/data.grf --job 0:초보자 \
  --job-reference upstream/roBrowserLegacy/src/DB/Jobs \
  --status-reference upstream/roBrowserLegacy/src/DB/Status \
  --effect-reference upstream/roBrowserLegacy/src/DB \
  --skill-effect-extra upstream/rustnarok-client/src/fx/effects.txt \
  --status-effect-extra upstream/rustnarok-client/src/fx/effects.txt \
  --item-info assets/twro/System/iteminfo_new.lub \
  --item-info custom_iteminfo.lub \
  --item-db ro_server/data/import/db/item_db.yml \
  --item-db upstream/rathena/db/re/item_db_equip.yml \
  --item-db upstream/Hercules/db/re/item_db.conf \
  assets/twro/data0.grf assets/twro/data.grf custom_patch.grf > build/appearance_db.json

# custom_iteminfo.lub 要先用 Lua 5.1 的 luac 編譯：luac -o custom_iteminfo.lub custom_iteminfo.lua

# 2. 稽核外觀表（確認新道具、職業、精靈圖皆可解析）
build/tools/Release/ro_appearance_audit.exe build/appearance_db.json build/appearance_audit.tsv \
  assets/twro/data0.grf assets/twro/data.grf custom_patch.grf

# 3. 依異動項目重跑對應 TSV（須與 appearance_db.json 同目錄）
python3 tools/datagen/build_quest_db.py --lub-tool build/tools/Release/ro_lub_dump.exe \
  assets/twro/System/OngoingQuestInfoList_True.lub > build/quest_db.tsv   # 再把自訂任務加在最後（§3.4）

python3 tools/datagen/build_ui_partials.py --lub-tool /abs/path/to/build/tools/Release/ro_lub_dump.exe \
  --system assets/twro/System --grf-tool /abs/path/to/build/tools/Release/ro_grf_tool.exe \
  --grf assets/twro/data.grf > build/ui_partials.tsv

python3 tools/datagen/build_hat_effects.py --lub-tool /abs/path/to/build/tools/Release/ro_lub_dump.exe \
  --grf assets/twro/data.grf > build/hat_effect_db.tsv
```

#### 2) 進遊戲以 GM 指令實測檢查表

| 驗證項目 | GM 指令或操作 | 預期結果 |
| --- | --- | --- |
| 任務流程 | 與自訂 NPC 對話 → `Alt+U` 檢視任務 → `@monster PORING 5` 擊殺 → 回報 | `cutin` 立繪正常；任務視窗顯示標題與狩獵計數；回報後狀態轉完成並收到獎勵 |
| 自訂道具 | `@item 990002 3`、`@item 990003 1` | 背包（`Alt+E`）顯示 24×24 去背圖示；右鍵詳細視窗顯示 75×100 大圖與說明；穿戴頭飾立即出現在紙娃娃頭上；丟地上顯示地面精靈圖 |
| 自訂怪物／NPC | `@monster 25001 1` 或 `@warp` 到 NPC 座標 | 怪物精靈圖、移動／攻擊／受擊／死亡動作與 WAV 音效正常，擊殺可掉落自訂道具 |
| 自訂職業 | `@jobchange <job_id>` | 角色身體與染色正確切換，能力值視窗（`Alt+A`）顯示正確職業名稱，技能樹（`Alt+S`）分頁正確 |
| 自訂技能與特效 | `@allskill` 或 `@useskill <skill_id> 1`、`@effect <effect_id>` | 技能視窗顯示圖示與說明；施法詠唱條、傷害／狀態、SPR/STR/程式化特效與音效皆正常播放 |
| Server 腳本檢查 | `dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict` | 0 個腳本語法錯誤、0 個未轉接指令導致停用 |

---

## 相關文件

- [222 架構設計](../22-server/222-architecture.md)
- [223 API 設計](../22-server/223-api-design.md)
- [224 Script 設計](../22-server/224-script-design.md)
- [225 如何新增（擴充手冊）](../22-server/225-how-to-extend.md)
- [426 與 rAthena 差異統計](../../4-status/42-coverage/426-rathena-diff.md)
