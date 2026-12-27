# 253 ro_client 設計

`ro_client.exe` 是用 SDL3 和 OpenGL 3.3 寫的 RO 用戶端。它能離線逛地圖，也能連上 rAthena 或 `ro_server` 登入、打怪、施法、交易。讀檔和封包都交給 [ro_core](252-ro-core-design.md)，這支程式負責畫面、輸入、遊戲狀態和介面。

這份說明整支程式怎麼組起來，以及怎麼從空專案做到能玩。日常改程式從 [211 Client 開發指南](../21-client/211-client-development.md) 開始看。

## 1. 用途與範圍

| 用途 | 說明 |
| --- | --- |
| 離線看地圖 | 有 GRF 就能用，不需要伺服器。角色可以走路、換裝，用來檢查地圖、外觀和特效 |
| 連線遊玩 | 登入、選角、進地圖，之後照伺服器的封包更新世界 |
| 測試平台 | 自動逐一施放技能、逐一播放特效、截圖，讓腳本或 MCP 操作 |

它只負責表現與輸入。傷害、掉落、能不能走過去、NPC 腳本，全部由伺服器決定。client 會先在畫面上做預測（例如走路），伺服器的答案不同時以伺服器為準。

3D 重製地圖的檔案怎麼做，寫在 [255](255-ro-city-design.md)。本文只講 client 怎麼載入和切換。

## 2. 需求與限制

- 顯示卡要支援 OpenGL 3.3 core profile。驅動不給 4 倍多重取樣時，自動改成沒有多重取樣的視窗。
- 執行時需要使用者自己準備的 GRF 和產生出來的 `appearance_db.json`，程式不附任何遊戲檔。
- 只說 `PACKETVER` 20260219（Main）這一版協定，見 [106](../../1-guide/106-version-matrix.md)。
- 單一執行緒擁有 OpenGL、遊戲狀態和 `Online`。其他執行緒只做讀檔、解碼、登入和控制 socket，算好的結果交回主執行緒。
- 畫面更新率不固定，所以遊戲邏輯用毫秒，不用影格數。
- 介面用 1280×800 的邏輯像素排版，再乘上螢幕縮放倍率。

## 3. 架構與資料流

### 3.1 分層

```mermaid
flowchart TB
    MAIN["app/main.cpp<br/>參數、找資源、重跑選角"] --> RUN["app/client_run.cpp<br/>視窗、GL、登入、載表"]
    RUN --> APP["ClientApp<br/>init → frame 迴圈 → finish"]
    APP --> NET["net/ Online<br/>連線、角色、封包處理"]
    APP --> WORLD["world/<br/>Character、Camera、World"]
    APP --> REN["render/ MapRenderer<br/>地圖、單位、後處理"]
    APP --> FX["effects/、weather/<br/>特效、天氣"]
    APP --> UI["ui/、windows/<br/>視窗堆疊、各功能視窗"]
    APP --> AUD["audio/<br/>音效、BGM、環境音"]
    APP --> CTL["control/、sweep/<br/>控制 socket、自動測試"]
    MOD["ClientModule<br/>17 個功能模組"] -.->|"封包與更新"| NET
    MOD -.->|"輸入與繪製"| UI
    NET --> CORE["ro_core"]
    REN --> CORE
    REN --> CITY["ro_city<br/>3D 城市"]
```

`ro_client/src/` 的每個資料夾放什麼，見 [212](../21-client/212-source-layout.md)。

### 3.2 一個影格

`ClientApp::frame()`（`app/client_app.cpp`）的順序就是整支程式的骨架：

```mermaid
flowchart TB
    A["update_session<br/>重連、套用設定、BGM"] --> B["update_online<br/>收完所有封包、GPS"]
    B --> C["run_control<br/>MCP 的輸入變成 SDL 事件"]
    C --> D["handle_events<br/>鍵盤、滑鼠"]
    D --> E["send_window_commands<br/>視窗累積的指令送出"]
    E --> F["advance<br/>走路、動作、鏡頭、倒數"]
    F --> G["畫世界<br/>地圖 → 單位 → 水 → 特效 → 天氣"]
    G --> H["後處理<br/>縮圖、光暈、調色"]
    H --> I["畫介面<br/>名字 → 視窗 → HUD → 游標"]
    I --> J["present<br/>截圖、交換緩衝、限制 FPS"]
```

這個順序保證三件事：

1. 封包先處理，輸入後處理，所以點擊時看到的是最新的世界。
2. 送封包都在繪製之前。`render/` 底下的程式不准送封包，CTest 的 `ro_render_no_send` 會掃原始碼檢查。
3. 控制介面送進來的點擊，跟真的滑鼠走同一段 `handle_events()`，測到的就是玩家會遇到的行為。

`advance()` 用兩種時間。走路用完整的經過時間，卡住一下之後位置仍然正確；純動畫每格最多前進 250 ms，免得畫面停頓後特效直接跳到結尾。

### 3.3 封包到畫面

```mermaid
sequenceDiagram
    participant S as 伺服器
    participant O as Online
    participant D as PacketDispatcher
    participant M as 模組（claim 順序）
    participant W as 世界狀態
    participant R as 繪製
    S->>O: Connection.poll()
    O->>M: observe（少數模組每個封包都看）
    O->>D: 用封包 ID 查處理函式
    alt 有登記
        D->>W: 更新角色、背包、狀態、effect_events
    else 沒登記
        O->>M: 依序問每個模組要不要處理
        M->>W: 更新模組自己的資料
    end
    Note over O,M: 封包收完後，每個模組 update() 再 drain_outbox()
    R->>W: 讀狀態、取走 effect_events
```

## 4. 主要模組與關鍵資料結構

### 4.1 進入點與啟動

`app/main.cpp` 做的事很少：

1. 第一個參數是 `--list-handlers` 或 `--list-modules` 時，印出登記表並結束。這兩個不開視窗、不讀資源，給 CTest 用。
2. 解析參數，不合法就印用法，回傳 2。
3. `discover()` 找資源。依序看執行檔所在資料夾、往上最多三層，以及目前工作目錄：`assets/twro/*.grf`、`assets/hd/*.grf`、`assets/city/`、`appearance_db.json`。找不到 GRF 就跳出訊息並回傳 2。
4. 呼叫 `run()`。玩家在 Esc 選單選「回到選角」時，`run()` 會回來，main 再從選角畫面跑一次。未處理的例外會印出原因並回傳 1。

`app/client_run.cpp` 的 `run()` 依序掛載檔案、開視窗、跑登入畫面、載入長度表和外觀表，最後建立 `ClientApp`。視窗、GL context 和 SDL 由一個 RAII 物件管理，中途丟例外也會照順序釋放。

有些偏好設定必須在開視窗之前讀，例如介面縮放和 HD 材質，所以啟動時會先讀一次偏好檔。

登入畫面（`login/`）在同一個視窗裡，連線動作在工作執行緒上跑，畫面不會停住。

### 4.2 網路層

`Online`（`net/online.hpp`）是一次連線的全部狀態：角色、附近單位、地上物品、背包、技能、狀態、聊天，以及各功能模組的資料。

**派發**：13 組 `register_*_handlers()` 把封包 ID 對到函式指標，存在 `PacketDispatcher`。同一個 ID 登記兩次時保留第一個，並記進 `conflicts()`，啟動時和 CTest 都會報出來。

**模組**：沒登記的封包依 `claim` 順序問每個 `ClientModule`，第一個說「我處理了」的就結束。

**時間**：`ServerClock` 用伺服器時間加上一半來回延遲推估現在的伺服器時間，角色開始走路時可以跳過已經過去的部分，不會每次都慢半拍。client 每 10 秒對時一次。

**重連**：斷線後在工作執行緒重新登入，等待 3、6、12、24、30、30 秒，最多 6 次。同帳號重複登入被踢掉時不重連。連回來時建立一個全新的 `Online` 換掉舊的，舊狀態不會殘留。

### 4.3 模組介面

一個功能通常有兩個物件：`*_data` 放在 `Online`，處理封包和待送請求；`*_windows` 放在 `GameWindows`，處理輸入和繪製。`ClientModule`（`app/client_module.hpp`）把兩者接到主程式：

| 階段 | 呼叫 | 用途 |
| --- | --- | --- |
| 連線 | `register_packets` | 宣告會處理哪些 ID，只給檢查用 |
| 連線 | `observe`、`handle` | 旁觀每個封包；處理沒人登記的封包 |
| 連線 | `update`、`drain_outbox` | 每格更新；送出待送請求、把通知搬到聊天框 |
| 輸入 | `command`、`key`、`typing`、`text_input` | 聊天指令、快捷鍵、文字輸入 |
| 輸入 | `contains`、`mouse_down`／`up`／`move`、`wheel`、`bag_drop` | 滑鼠與拖曳物品 |
| 繪製 | `draw_under`、`draw` | 畫在主視窗下面或上面 |

模組本身沒有狀態，擁有者由參數傳入，所以重連換掉 `Online` 時不必重建模組。

**每個階段有自己的順序表**，寫在 `client_modules.cpp`。例如滑鼠點擊的順序是繪製順序的反過來，最上層的視窗才會先收到點擊。`ro_client/tests/modules_expected.txt` 記錄預期順序，CTest `ro_module_order` 會比對。

加一個新視窗的步驟見 [211](../21-client/211-client-development.md) §4.2。

### 4.4 世界狀態

`world/world.hpp` 的尺度：

| 常數 | 值 |
| --- | --- |
| 一格 | 5 個世界單位 |
| 圖檔像素 | 5／35 個單位，35 像素等於一格 |
| 垂直視角 | 15° |
| 預設走路速度 | 每格 150 ms，斜走乘 14／10 |
| 方向 | 0 朝南，順時針 0–7 |

`Character` 管一個單位的格子、世界座標、路徑、方向和動作時間軸。動作是一串 `Step`：攻擊動作播完接戰鬥姿勢，再接站立，由 `actor_motion` 組出來，見 [325](../../3-features/32-skills/325-skill-motion.md)。

`Camera` 預設水平角 0°、俯角 50°、距離 400。右鍵拖曳轉水平角，Shift 加右鍵拖曳調俯角，滾輪調距離，範圍 100–1500。單位的 8 方向圖要用「角色方向 + 鏡頭方向」選，所以鏡頭能告訴紙娃娃自己現在朝哪一面。

### 4.5 繪圖流程

世界和介面分兩段畫：

```mermaid
flowchart LR
    subgraph W["世界（可能畫進較大的離螢幕緩衝）"]
        direction TB
        W1["天空色、地表＋光照圖"] --> W2["RSM 模型"] --> W3["單位前的特效"] --> W4["單位、推車（遠到近）"] --> W5["水面、淡化的遮擋物"] --> W6["特效"] --> W7["天氣"]
    end
    W --> S["Supersample.finish<br/>縮回場景大小"]
    S --> P["PostProcess.finish<br/>景深→光暈→調色→…"]
    P --> V["螢幕特效<br/>中毒、致盲、閃電"]
    V --> U["名字、HP、視窗、HUD、游標<br/>視窗原始解析度"]
```

- **地圖**：`MapRenderer` 把地表和模型依貼圖合成批次。會動的模型每格依地圖時鐘重擺姿勢。貼圖缺檔時用白色代替，地圖不會破洞。
- **單位**：角色由 `ro_core` 疊成一張圖，再當成永遠面向鏡頭的平面畫出來，由遠到近排序。
- **遮擋**：擋在角色和鏡頭之間的建築可以淡化，有網點和半透明兩種，預設關。
- **人物平滑**：預設用最近點取樣，保留像素感；開了「人物平滑」才用線性取樣，縮小時再加 mipmap。
- **超取樣**：把世界畫成 1.5、2、3 倍大再平均縮回，見 [312](../../3-features/31-render/312-supersampling.md)。

**後處理**的固定順序是景深、光暈、調色與暗角、模糊、FXAA、CAS 銳利化、卡通描邊、自然飽和度，沒開的跳過。沒有任何效果、解析度又是 100% 時，直接畫到視窗，不建立緩衝。HD-2D 的任一畫面選項打開時，場景緩衝改用 16 位元浮點，疊加的光才會超過 1 並進到光暈。

後處理和超取樣同時需要讀深度會互相衝突，所以開景深時關閉超取樣。每個選項、範圍和預設值見 [311](../../3-features/31-render/311-hd2d.md)。

**HD 材質**是另一層 `Vfs`，只給地圖貼圖用，預設關。切換時在工作執行緒解碼，主執行緒上傳，不用重新載入地圖，見 [313](../../3-features/31-render/313-hd-texture-pack.md)。

### 4.6 特效

所有來源最後都變成一筆 `EffectEvent`（效果 ID、單位或格子、時間），推進 `effect_events`，由 `render_effects()` 統一處理：

```mermaid
flowchart LR
    E["EffectEvent"] --> T{"外觀表有這個 ID？"}
    T -->|"有"| ROW["逐列處理"]
    T -->|"沒有"| CODE["fx_procedural<br/>程式畫的特效"]
    ROW --> R1["音效"]
    ROW --> R2["STR／SPR／圓柱／3D 粒子"]
    ROW --> R3["FUNC 列<br/>施法圈、鎖定框、冰柱…"]
    ROW --> R4["天氣、螢幕特效"]
```

- `effects/func_effects`、`prim_effects`、`track_effects` 實作表裡的函式型特效，見 [323](../../3-features/32-skills/323-fx-func.md)。
- `effects/fx_procedural` 和 `fx_prims/` 補上表裡沒有的特效，以 16 ms 為一個 tick，見 [324](../../3-features/32-skills/324-fx-procedural.md)。
- `effect_order` 處理前後順序、重播和「同一個效果不疊兩份」。
- twRO 的檔案位置和特效表寫的不同時，`effect_path_fallback.hpp` 會再試已知的替代路徑。

STR 的混色要把目的 alpha 當成 1。直接照 OpenGL 的 `DST_ALPHA` 做，特效會在某些地方整個消失，原因見 [322](../../3-features/32-skills/322-skill-fx.md)。

### 4.7 技能流程

```mermaid
sequenceDiagram
    participant P as 玩家
    participant C as client
    participant S as 伺服器
    P->>C: 按快捷鍵、選目標
    alt 對單位
        C->>S: 太遠時先送走路請求
        C->>S: CZ_USE_SKILL
    else 對地面
        C->>S: 太遠時先走過去
        Note over C: 停下來 50 ms 後再檢查距離
        C->>S: CZ_USE_SKILL_TOGROUND
    end
    alt 失敗
        S-->>C: ZC_ACK_TOUSESKILL → 對照訊息表顯示原因
    else 成功
        S-->>C: ZC_USESKILL_ACK → 施法條、光環、施法姿勢
        S-->>C: ZC_NOTIFY_SKILL → 動作、命中特效、傷害數字
        S-->>C: ZC_SKILL_ENTRY → 地面技能特效
        S-->>C: ZC_SKILL_POSTDELAY → 圖示冷卻扇形
    end
```

對單位和對地面的做法不同，因為伺服器的行為不同：角色在走路時，rAthena 會記住對單位的技能，進入射程就施放；對地面的技能在站著且太遠時會直接丟掉，也不回覆。所以地面技能由 client 自己等走到再送，最多走三段。

射程的算法要跟伺服器一致，用直線距離減 0.1 再取整數，寫在 `skills/skill_reach.hpp`。

多段傷害每段相隔 200 ms，數字、受擊動作和命中特效都排進 `online->later`，到時間才發生。細節見 [321](../../3-features/32-skills/321-skill-flow.md)，冷卻見 [327](../../3-features/32-skills/327-cooldown-fan.md)。

### 4.8 介面與視窗堆疊

每個視窗在 CPU 上畫成一張 RGBA 圖，內容沒變就重用，再由 `MapRenderer::draw_overlay` 貼上去。`ui::Panel` 畫按鈕時同時記下位置和動作編號，點擊時用同一份資料判斷按到哪裡，畫面和可點範圍不會對不起來。

`ui/window_stack.hpp` 讓所有視窗共用一個前後順序：

- 點到的視窗、新開的視窗，移到最上面。
- 繪製時先用 `LayerRecorder` 收集每張圖和它屬於哪個視窗，最後照堆疊順序畫。這樣各視窗的程式不必知道彼此的前後關係。
- 施法條、NPC 立繪固定在最下層，提示框和拖曳中的圖示固定在最上層，數量輸入框永遠壓在其他視窗上面。

輸入焦點由一個函式決定，順序是功能視窗的輸入框、聊天列、數量框、NPC 對話。同一時間只有一個地方收文字。

縮放時，每張介面圖另外帶一份依倍率重畫的清晰版本，文字在 150% 螢幕上不會糊。視窗背景透明度可調，文字和圖示保持不透明，見 [332](../../3-features/33-ui/332-window-alpha.md)。

### 4.9 偏好設定與快捷鍵

`app/preferences.*` 把設定存成一行一個 `群組.名稱=值` 的 `preferences.ini`，放在作業系統給每個使用者的設定資料夾，不會寫進 repo。存檔先寫 `.tmp` 再改名，當機也不會留下半個檔案。

- 命令列有給的選項優先，而且不會寫回檔案。
- 視窗位置用 `Window.<名稱>.x`／`.y` 保存，讀回來時會拉回畫面內。
- `--no-prefs` 完全不讀寫，截圖和自動測試要加這個，結果才能重複。

快捷鍵由 `key_bindings.*` 管理：每個動作有預設組合和自訂組合，按下的自訂組合會先轉回預設組合，後面的程式只需要認預設鍵。清單見 [354](../../3-features/35-movement/354-hotkeys.md)。

### 4.10 GPS

`windows/navigation.*` 規劃跨地圖路線：每張地圖拆成走得通的區塊，用傳點和服務 NPC 連起來，先選換圖次數最少的，再選不用服務的，最後比步行距離。

`windows/gps.*` 是執行路線的狀態機，狀態有關閉、走路、走向服務 NPC、對話、等傳送。它不碰 SDL、OpenGL 和封包：每格收到一份 `View`（位置、附近 NPC、對話狀態），吐回 `Command`（走到哪一格、點誰、選第幾項）。`app/client_gps.cpp` 用跟滑鼠點擊相同的函式去執行這些指令。

這樣切的好處是整套規則可以用假資料測，不用開遊戲。服務步驟失敗時，記下那條連結不再使用並重新規劃。選單對照、限制和操作方式見 [351](../../3-features/35-movement/351-gps.md)。

### 4.11 天氣、天空與 3D 城市

| 部分 | 程式 | 做什麼 |
| --- | --- | --- |
| 天氣 | `weather/weather.*` | 雨、雪、櫻花、楓葉、煙火、雲，由特效表或地圖觸發；可以整個關掉（[317](../../3-features/31-render/317-weather-switch.md)） |
| 原版天空 | `weather/sky.*` | 天空地圖的底色和 150 朵飄動的雲 |
| 夜晚色調 | `weather/night.*` | 角色有特定狀態時，地圖慢慢偏藍 |
| 環境光塵 | `weather/ambient.*` | 光塵和斜射陽光，預設關 |
| 3D 城市 | `render/map_city.*` | 有 `<地圖>.glb` 時，取代原版的地表、模型和水 |
| 城市日夜 | `weather/city_sky.*` | 一天 30 分鐘、每 10 分鐘換一次天氣，只看電腦時鐘 |

3D 城市在另一個執行緒讀檔，讀完之前先畫原版。走路、高度和單位位置全部仍用原本的 GAT，伺服器和其他玩家感覺不到差別。使用方式見 [242](../24-city/242-payon-city-build-and-use.md)，日夜和天氣見 [243](../24-city/243-sky-and-weather.md)。

### 4.12 音效

`audio/audio.*` 播 `data/wav/` 的音效：同一個聲音 100 ms 內只開始一次，最多同時 10 份。`bgm.*` 在工作執行緒解 MP3，保持約一秒的緩衝，換地圖不會卡住。`ambient_sound.*` 處理地圖上定點的環境音，見 [316](../../3-features/31-render/316-ambient-uv.md)。

`play_result()` 會回報聲音停在哪一步（找不到檔案、解碼失敗、被限制、沒有裝置），查「沒有聲音」時不用猜。

### 4.13 控制介面與 MCP

加 `--control FILE` 才會開。`control/control_server.*` 在 `127.0.0.1` 隨機埠監聽，把埠號和這次的 token 寫進檔案。第一行要送 token，之後一行一個 JSON。

```mermaid
flowchart LR
    AI["MCP 主機"] -->|"stdio"| PY["tools/mcp/ro_client_mcp.py"]
    PY -->|"本機 TCP，一行一個 JSON"| SRV["Server 執行緒"]
    SRV -->|"有界佇列，最多 16 筆"| GAME["主執行緒 run_control"]
    GAME -->|"狀態、截圖"| SRV
    LOG["EventLog<br/>最近 4096 筆"] -->|"wait_event"| SRV
    GAME --> LOG
```

設計重點是「先記游標，再送輸入，最後等事件」。每個事件有流水號，`input` 會回傳送出前的號碼，等待時從那裡往後找，回應再快也不會漏掉。等待在 socket 執行緒上進行，不佔遊戲時間。

工具、欄位和限制見 [214](../21-client/214-mcp-control.md)，安裝到 Claude Code 的步驟見 [107](../../1-guide/107-mcp.md)。

### 4.14 自動測試模式

| 模式 | 做什麼 | 產物 |
| --- | --- | --- |
| `--effect-test ID` | 離線反覆播放一個特效 | 搭配 `--screenshot` |
| `--effect-sweep LIST` | 逐一播放清單上的特效，比對播放前後的像素 | `sweep.tsv` 和截圖 |
| `--skill-sweep PLAN.tsv` | 連線後用 GM 指令換職業、補道具、生怪，逐一施放技能 | `raw.tsv`、截圖、事件紀錄 |
| `--ui-test`、各種 `--*-test` | 執行固定的操作腳本 | 主控台輸出、截圖 |

技能掃描的 `raw.tsv` 記下伺服器回覆、施法條、播放的特效、傷害數字和新狀態，由 `tools/testing/skill_sweep.py` 分類。打隊友的技能需要第二個 client 用 `--sweep-partner` 陪測。這些模式只能用在自己架的伺服器和測試帳號。

## 5. 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| SDL3 加 OpenGL 3.3，自己畫介面 | 需要自訂 shader 和 2D／3D 混合深度。3.3 夠用，老電腦也能跑。選型過程見 [515](../../5-research/51-foundations/515-engine-choice.md) |
| 遊戲狀態只在主執行緒改 | 不需要到處加鎖。耗時的工作搬出去，結果用佇列交回 |
| 重連時整個換掉 `Online` | 逐項清除一定會漏，換新的物件就不會有上一次連線的殘留 |
| 每個階段一份模組順序表 | 封包、點擊、繪製需要的順序本來就不同。寫成表，改順序會被測試擋下來 |
| 功能的規則抽成純函式 | `gps`、`skill_flow`、`camera_rig`、`supersample_plan` 都不碰 GL，沒有視窗也能測 |
| 繪製不送封包 | 畫面有沒有畫某個視窗，不應該影響送出的內容 |
| 介面在世界之後、用原始解析度畫 | 降低場景解析度或開超取樣時，文字依然清楚 |
| 新的畫面效果預設關 | 預設畫面和原版接近，也方便比對有沒有改壞 |
| 3D 城市只換外觀 | 伺服器、尋路、點擊判定全部共用同一份 GAT |
| 不確定的行為先看兩份以上的參考 | 出處和「推論」寫在程式註解裡，之後找到證據時知道要改哪裡 |

## 6. 從零做出來的步驟順序

前提是 `ro_core` 至少做到 [252](252-ro-core-design.md) §6 的步驟 12（離線地圖），連線部分要到步驟 16。每一步做完都留一張截圖或一份測試，之後改壞了才看得出來。

### 6.1 第一階段：離線看得到地圖（不需要伺服器）

| 步驟 | 輸入 | 要做的模組 | 怎麼確認做對 | 參考 |
| --- | --- | --- | --- | --- |
| 1. 視窗與迴圈 | SDL3 | `main.cpp`、`client_run.cpp`、`render/gl.*` | 開得了 OpenGL 3.3 視窗、能縮放、關閉時沒有殘留；載入 GL 函式失敗會說出缺哪一個 | [515](../../5-research/51-foundations/515-engine-choice.md) |
| 2. 參數與截圖 | 無 | `client_options.*`、`--screenshot` | `--screenshot` 存檔後自動結束，同一台機器跑兩次結果相同 | [101](../../1-guide/101-build-server-and-client.md) §5.1 |
| 3. 地表 | `MapScene` | `map_renderer.*` 的地形、光照圖 | prontera 看起來是廣場；光照圖格子之間沒有細線 | [525](../../5-research/52-client/525-rendering-and-timing.md) |
| 4. 模型 | `MapScene::model_assets` | 模型批次、動畫、鏤空貼圖 | 招牌字沒有左右相反；把 GAT 不可走的格子疊上去，和牆對得上 | [517](../../5-research/51-foundations/517-rebuild-with-ro-assets.md) §3.3 |
| 5. 鏡頭 | 滑鼠 | `Camera`、`camera_tilt.hpp`、地面點選 | 任何角度點地面，選到的都是游標下那一格 | [517](../../5-research/51-foundations/517-rebuild-with-ro-assets.md) §3.4 |
| 6. 角色與走路 | 外觀表、GAT | `Character`、單位繪製 | 走斜線比直線久 1.4 倍、腳不滑步；轉鏡頭時角色的面向會跟著換；站在牆後會被牆擋住 | [528](../../5-research/52-client/528-paper-doll.md)、[525](../../5-research/52-client/525-rendering-and-timing.md) |
| 7. 水、霧、影子 | RSW、GND 的水面設定 | `map_water.*`、`map_fog.*`、`entity_shadow.*` | 水面在正確高度，會動；遠處顏色和霧表一致 | [525](../../5-research/52-client/525-rendering-and-timing.md) |

到這裡可以交出一支離線地圖瀏覽器。

### 6.2 第二階段：連得上、走得動

| 步驟 | 輸入 | 要做的模組 | 怎麼確認做對 | 參考 |
| --- | --- | --- | --- | --- |
| 8. 連線骨架 | 本機 rAthena、`ro_connect_test` 已通過 | `Online`、`PacketDispatcher`、固定帳號進地圖 | 停留 60 秒不斷線；未知封包會說出 ID 然後中斷 | [101](../../1-guide/101-build-server-and-client.md) §5.2、[535](../../5-research/53-server/535-m1b-packets-20260219.md) |
| 9. 單位與走路 | 出現、移動、消失的封包 | `online_units.cpp`、`ServerClock` | 開兩個 client 互看，位置一致；伺服器把你拉回時畫面跟著回來 | [522](../../5-research/52-client/522-protocol.md) |
| 10. 換地圖 | 傳點 | 地圖重載、清掉舊單位 | 走進傳點後不留前一張圖的單位和特效 | [535](../../5-research/53-server/535-m1b-packets-20260219.md) |
| 11. 文字與登入畫面 | 字型、訊息表 | `render/text.*`、`login/` | 帳號錯、伺服器沒開、PIN 都有看得懂的訊息；連線時畫面會動 | [522](../../5-research/52-client/522-protocol.md) §1 |
| 12. 斷線重連 | 手動停掉伺服器 | `app/reconnect.*` | 伺服器回來後自動進到原本的地圖，背包沒有重複 | §4.2 |

### 6.3 第三階段：能玩

| 步驟 | 輸入 | 要做的模組 | 怎麼確認做對 | 參考 |
| --- | --- | --- | --- | --- |
| 13. 介面基礎 | 無 | `ui.*`、`ui_panel.*`、`window_stack.*`、`ui_scale.*` | 重疊的視窗只有最上面的收到點擊；100% 和 150% 縮放文字都清楚 | [331](../../3-features/33-ui/331-window-chrome.md) |
| 14. 聊天與 NPC | 聊天、對話封包 | `chat_box.*`、`npc_dialog.*` | 走完一段有選單和輸入的對話，最後對話正常關閉 | [343](../../3-features/34-text/343-npc-markup.md) |
| 15. 物品 | 背包、裝備、撿取、商店封包 | `online_items.cpp`、背包與裝備視窗 | 撿、用、穿、丟、買、賣後，重新登入的數量相同 | [421](../../4-status/42-coverage/421-client-coverage.md) |
| 16. 普通攻擊 | 攻擊、受傷、死亡封包 | `online_motion.cpp`、`actor_motion.*`、音效 | 動作長度等於封包給的攻擊時間，傷害數字在打到的那一刻出現 | [325](../../3-features/32-skills/325-skill-motion.md) |
| 17. 技能流程 | 技能封包 | `online_skills.cpp`、`skills/`、快捷列 | 對單位、對地面、對自己、失敗四種情況各測一個；打斷施法時施法條消失 | [321](../../3-features/32-skills/321-skill-flow.md) |
| 18. 特效 | 外觀表的特效列 | `render_effects.cpp`、`effects/` | 用 `--effect-sweep` 掃過整張表，畫不出來的都能說出原因 | [322](../../3-features/32-skills/322-skill-fx.md)、[323](../../3-features/32-skills/323-fx-func.md) |
| 19. 模組介面 | 已有的四、五個功能 | `client_module.hpp`、`client_modules.cpp`、預期順序檔 | 改接之前先記下呼叫順序，改接後 `ro_module_order` 和操作結果都一樣 | §4.3 |
| 20. 其餘功能 | 隊伍、公會、交易、信件、寵物…… | 每個功能一個模組 | 對照封包清單，一次做一組；兩個帳號互測 | [421](../../4-status/42-coverage/421-client-coverage.md) |

步驟 19 不要太早做。先有幾個真的功能，才知道介面需要哪些階段。

### 6.4 第四階段：可以自動測、更好看

| 步驟 | 輸入 | 要做的模組 | 怎麼確認做對 | 參考 |
| --- | --- | --- | --- | --- |
| 21. 控制介面 | JSON 請求 | `control/`、`client_control.cpp`、`tools/mcp/` | 腳本能登入、走到 NPC、讀到對話；快速事件不會漏 | [214](../21-client/214-mcp-control.md) |
| 22. 技能掃描 | 技能清單 | `sweep/`、`tools/testing/skill_sweep.py` | 中斷後能接著跑；每一列都有結果和截圖 | [321](../../3-features/32-skills/321-skill-flow.md) |
| 23. 偏好設定 | 無 | `preferences.*`、`key_bindings.*`、設定視窗 | 重開後設定還在；命令列給的值沒有寫回檔案 | [354](../../3-features/35-movement/354-hotkeys.md) |
| 24. GPS | `world_info.tsv` | `navigation.*`、`gps.*`、`client_gps.cpp` | 單元測試用假資料走完路線；實機從一城走到另一城，途中自己找卡普拉 | [351](../../3-features/35-movement/351-gps.md) |
| 25. 後處理與超取樣 | 場景緩衝 | `post_process.*`、`supersample*`、`camera_rig.*` | 全部關閉時，畫面和加入前逐像素相同 | [311](../../3-features/31-render/311-hd2d.md)、[312](../../3-features/31-render/312-supersampling.md) |
| 26. HD 材質 | HD 材質包 | `app/hd_pack.*` | 切換時不用重載地圖；缺圖時用原圖 | [313](../../3-features/31-render/313-hd-texture-pack.md) |
| 27. 天氣 | 特效表、WAV | `weather/` | 關掉天氣後立刻停止；換地圖不殘留 | [317](../../3-features/31-render/317-weather-switch.md) |
| 28. 3D 城市 | `<地圖>.glb` | `ro_city`、`map_city.*`、`city_sky.*` | `/city` 切換前後，角色的格子和高度不變 | [242](../24-city/242-payon-city-build-and-use.md)、[243](../24-city/243-sky-and-weather.md) |

步驟 21 其實可以提早到步驟 14 之後。越早有自動操作和截圖，後面每一步的驗證越省力。

## 7. 建置

| CMake 選項 | 預設 | 作用 |
| --- | --- | --- |
| `RO_BUILD_CLIENT` | `OFF` | 建 `ro_client`，會連帶建 `ro_city` 函式庫 |
| `RO_SDL3_FROM_SYSTEM` | `OFF` | 改用系統安裝的 SDL3，不自動下載 |
| `BUILD_TESTING` | CTest 的標準選項 | 建測試 |

| 相依 | 版本 | 取得方式 |
| --- | --- | --- |
| SDL3 | 3.4.22，靜態連結 | 設定時自動下載 |
| stb（`stb_truetype`） | 鎖定 commit | 自動下載 |
| dr_libs（`dr_mp3`） | 鎖定 commit | 自動下載 |
| cgltf | 1.15，由 `ro_city` 使用 | 自動下載 |
| OpenGL、zlib、nlohmann_json | 系統或 vcpkg | 自己安裝 |

```powershell
cmake -S . -B build -DRO_BUILD_CLIENT=ON -DRO_BUILD_LUB_TOOLS=ON `
  -DCMAKE_TOOLCHAIN_FILE="$vcpkgRoot/scripts/buildsystems/vcpkg.cmake"
cmake --build build --config Release --parallel
ctest --test-dir build -C Release --output-on-failure
cmake --install build --config Release --prefix dist
```

用 Visual Studio 產生器時，建置結果在 `build/ro_client/Release/ro_client.exe`，安裝後在 `dist/ro_client.exe`，旁邊有需要的 DLL，對照表在 `dist/data/tables/`（[110](../../1-guide/110-dist-layout.md)）。從準備工具到第一次開起來的完整步驟見 [101](../../1-guide/101-build-server-and-client.md)。

執行時的資料放法：

```text
<repo>/
  dist/ro_client.exe
  dist/data/tables/               # 安裝後的對照表，內容跟下面兩行相同
  build/appearance_db.json        # 必要：外觀、特效、技能
  build/*.tsv                     # 選配：中文、任務、導航、附魔等
  assets/twro/*.grf               # 必要：遊戲資源
  assets/hd/*.grf                 # 選配：HD 材質包
  assets/city/<地圖>.glb          # 選配：3D 城市
```

`.tsv` 要跟 `appearance_db.json` 放在同一個資料夾。少了選配檔，對應的功能會變成空白或用原始文字，其他部分照常運作。

## 8. 命令列參數

完整清單在 [103 工具使用說明 §4](../../1-guide/103-tools-usage.md#4-ro_client地圖與走路)，連線相關在 [§4.1](../../1-guide/103-tools-usage.md#41-線上模式--online)。執行 `ro_client --help` 會印出大部分參數和說明；少數測試參數沒有列在裡面，要查 `ro_client/src/app/client_options.cpp` 的 `parse()`。

開發時最常用的組合：

| 目的 | 指令 |
| --- | --- |
| 離線看一張圖 | `ro_client --map payon --no-prefs` |
| 固定畫面截圖 | `ro_client --map prontera --cell 156,191 --no-prefs --screenshot out.bmp` |
| 播一個特效 | `ro_client --map prontera --effect-test 12 --trace` |
| 連線 | `ro_client --online --host 127.0.0.1 --port 6900` |
| 讓腳本操作 | 上一行加 `--control ro_control.json` |
| 看封包登記表 | `ro_client --list-handlers` |

回傳值：0 是正常結束，1 是執行中發生錯誤，2 是參數不對或找不到資源。

## 9. 怎麼驗證

**單元測試與檢查**：`ro_client/CMakeLists.txt` 登記了約 90 個 CTest，大多只連需要的幾個 `.cpp`，不開視窗。

| 類型 | 例子 |
| --- | --- |
| 規則 | `ro_gps_test`、`ro_skill_flow_test`、`ro_skill_reach_test`、`ro_camera_rig_test` |
| 介面 | `ro_window_layers_test`、`ro_ui_finish_test`、`ro_dpi_scale_test`、`ro_preferences_test` |
| 特效 | `ro_fx_procedural_test`、`ro_fx_prims_group_*_test`、`ro_effect_sweep_test` |
| 登記表 | `ro_packet_dispatch`、`ro_packet_lengths_builtin`、`ro_module_order` |
| 控制介面 | `ro_control_test`、`ro_mouse_plan_test` |

另外 `tools/CMakeLists.txt` 登記的 `ro_render_no_send` 檢查繪製程式沒有送封包。

**改完要看畫面**，依改動選一種：

1. 地圖、外觀、特效：離線加 `--no-prefs --screenshot`，跟改之前的圖比。
2. 封包、技能、視窗：連本機伺服器，用 `--trace` 看收送的封包。
3. 需要多步操作：用 `tools/mcp/scenarios/` 的情境腳本，或接 MCP。
4. 影響全部技能：用技能掃描，只跑有改到的職業和技能。

目前做到哪些封包和功能，見 [421](../../4-status/42-coverage/421-client-coverage.md)。

## 10. 已知限制

- 只支援一個 `PACKETVER`，也沒有官方 client 的封包加密與保護機制。
- 控制介面一次只服務一條連線，只聽本機。
- 開景深時不能同時用超取樣。
- 設定視窗只有連線模式才有。離線時改用命令列、`--graphics` 或快捷鍵。
- GPS 不會搭飛空艇，也不處理選單會跟著任務進度變的 NPC，見 [351](../../3-features/35-movement/351-gps.md) §10.2 和 §10.6。
- 「單位之前」的那一層特效晚一個影格才畫。
- 3D 城市的檔案要自己建出來，沒有檔案的地圖顯示原版。
- 參考資料裡沒有任何做法的少數特效，目前不畫，見 [324](../../3-features/32-skills/324-fx-procedural.md) §6。
- 官方 client 的部分行為（鏡頭距離換算、武器錨點、施法結束後的姿勢）沒有實機比對資料，程式註解標了「推論」。

[回開發索引](../README.md)
