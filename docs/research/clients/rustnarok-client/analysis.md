# rustnarok-client 技術深度分析報告

> 分析基準：`upstream/rustnarok-client/` HEAD `a44ffce34282335221497750dbbd5e8cb7bb5e4f`（2026-12-06）。
> 所有路徑均相對於 `upstream/rustnarok-client/` 根目錄。

---

## 1. 架構、啟動流程與執行緒模型

### 1.1 專案結構
單一 Cargo Crate，透過 `src/lib.rs:1-16` 將無頭（headless）核心模組（`grf`、`map`、`model`、`gr2`、`sprite`、`effect`、`lua`、`net`、`clientinfo`、`messages`、`text`、`bson`、`booking`、`play`）與 `src/main.rs` 繪圖／互動主程式分開。此外附帶：
- **`src/bin/rustnarok-client-mcp.rs`（446 LOC）**：把執行中 client 的 Control Socket 暴露成 MCP 工具，讓外部腳本或 AI 可以截圖、控制時鐘步進、等待特定封包、檢查 UI 語意狀態。
- **15 支 `examples/` 工具**：如 `grf_list`、`grf_grep`、`lua_dump`、`rsm_versions`、`str_dump`、`gr2_info`、`act_sounds`、`map_probe` 等。

### 1.2 啟動流程（`src/main.rs:5761-5920+`）
1. 安裝自訂 panic hook，將 backtrace 寫入設定目錄的 `crash.log`（超過 1 MB 自動輪轉至 `crash.log.old`，`main.rs:5766-5775`）。
2. 依環境變數或預設路徑開啟 GRF（支援單一 `data.grf` 或解析 `DATA.INI` 多檔優先序），並掛載鬆散檔案目錄（`data/`、`System/`、`SystemEN/`）。
3. 讀取 `data\clientinfo.xml`／`sclientinfo.xml` 決定連線清單、語系代碼頁（`langtype`）與 `<packetver>`。
4. 建立 `winit::event_loop::EventLoop::<NetEvent>`，啟動選配的 Control Socket（`src/control.rs`）與 server add-on sidecar（`src/addon.rs`），並在主執行緒同步跑完所有 Lua 資料表（`iteminfo`、`skillinfo`、`jobname`、`look_tables`、`navigation`、`enchants`、`stylingshop` 等）。
5. 在 `ApplicationHandler::resumed`（`main.rs:5339-5367`）建立 `winit` 視窗（預設 `1024×768`，啟用 IME、隱藏系統游標）、初始化 `wgpu`（`Gpu::new`）與 UI 資源。

### 1.3 執行緒與場景狀態機
- **完全不用 async runtime**：網路 I/O（Login／Char／Map reader 執行緒，`src/net/map_session.rs:21`）、BGM MP3 解碼（`src/sound.rs:210`）、Control Socket（`src/control.rs:365`）皆用 `std::thread::spawn`，透過 `EventLoopProxy<NetEvent>` 回傳主執行緒。
- **每幀流程**：在 `Scene::Game` 中，入站 `NetEvent::Map` 先暫存到 `self.frame_events`（`main.rs:5383`）並於每幀依序消化，避免伺服器封包超前本地排隊中的移動；接著執行純模擬的 `tick()`（`src/tick.rs:8-143`）與渲染 `redraw_game()`（`src/draw.rs`）。
- **場景狀態機**（`enum Scene`，`main.rs:2926-2958`）：`Connections` → `Login` → `Waiting`（含明確逾時：Login／Map 15s、CharServer 80s）→ `ServerSelect` → `CharSelect`／`CharMake` → `Game`，另以包裝變體處理模態視窗（`Message`、`Confirm`、`Prompt`）。

---

## 2. 資源載入、檔案格式與編碼

### 2.1 VFS 與壓縮記憶體索引（`src/grf.rs`、`src/grf/mixcrypt.rs`）
- 支援 **GRF `0x200`**（32-bit offset）與 **`0x300`**（Event Horizon，64-bit offset，`src/grf.rs:150-159`），支援 `DATA.INI` 多檔優先序與完整 **MixCrypt / DES**（`src/grf/mixcrypt.rs`，304 LOC）。
- **緊湊索引結構**（`Files`，`src/grf.rs:42-76`）：將所有正規化路徑串接進單一 `String`，搭配排序後的 `Vec<Entry>` 做二分搜尋，相較 `HashMap<String, Entry>` 記憶體減半。
- **VFS 查詢優先序**（`src/grf.rs:259-297`）：(1) 啟用中的 UI Skin 資料夾 → (2) 鬆散檔案（`data/`、`System/`、`SystemEN/`）→ (3) `DATA.INI` 順序的 GRF → (4) `data\resnametable.txt` 別名對應。

### 2.2 檔案格式覆蓋
- **地圖（GND／GAT／RSW）**（`src/map.rs`，871 LOC）：完整解析 GND 地形網格、烘焙 lightmap 與水面區；GAT 高度與可行走屬性；RSW 支援至 **2.7**（含 2.2 `water_depth`、2.6 `depth_flag`、2.7 `tint`、光源、模型、Type-3 `SoundSource`）。
- **模型（RSM 1.x／RSM 2.2–2.3／GR2）**：
  - `src/model.rs`（895 LOC）：支援 RSM1 與 RSM2（`.rsm2`）的節點階層、平滑群組法線、關鍵影格插值與 UV 動畫。
  - `src/gr2.rs` + `oodle0.rs` + `bink.rs`（合計 1,417 LOC）：實作 Granny 2（`.gr2` v6 32-bit LE）容器、型別樹、Oodle0 解壓與 Bink 貼圖解碼。
- **精靈與動畫（SPR／ACT／STR）**：`src/sprite.rs`（475 LOC）支援索引／RLE v2.1／ABGR RGBA 與 ACT 分層錨點、音效事件；`src/effect.rs`（279 LOC）支援 STR `0x94`（設定鍵與累加鍵、貼圖捲動模式 1–5、D3D 混色因子）。
- **Lua / `.lub`**（`src/lua.rs`，3,652 LOC）：以沙盒化 `mlua 0.12`（Lua 5.1）搭配 **`lunify 2`**（`src/lua.rs:309-313`）直接將官方 32-bit Windows `.lub` bytecode 轉換為本機架構可執行格式，並攔截 `dofile`/`require` 改走 VFS。
- **多語系編碼與排版**：`src/clientinfo.rs:65-84` 完整對映所有 RO `langtype`（EUC-KR、Shift-JIS、GBK、Big5、Windows-874 泰文、CP1250–1258、UTF-8）；`src/lua.rs:818-827` 甚至處理了現代 kRO／翻譯表常見的雙重編碼（UTF-8-of-Windows-1252-of-codepage）；`src/text.rs` 實作泰文組合字元斷行並延遲載入大型 CJK／韓文字型。

---

## 3. 網路協定與多 PACKETVER 設計（`src/net.rs`、`src/net/`）

- **單一執行檔支援 20220406～2026**：以全域 `AtomicU32`（`PACKETVER`，預設 `20220406`）依 `clientinfo.xml` 各連線的 `<packetver>` 動態切換版本行為（`src/net.rs:23-55`）。
- **自動從 rAthena C++ 標頭產出長度表（`tools/packet-lengths/run.sh`）**：
  - 直接編譯 rAthena 的 `clif_packetdb.hpp`、`clif_shuffle.hpp`、`packets.hpp` 與 `enum packet_headers` 產出精確 `sizeof`／`-1`（變長）表：
    - `src/net/packet_lengths.txt`（20220406，**1,302 筆**）
    - `src/net/packet_lengths_20250402.txt`（20250402，**1,309 筆**）
    - `src/net/packet_lengths_extra.txt`（**256 筆**，涵蓋舊版與 2026 年後新增封包 `0x0B7E`–`0x0C81`，讓未實作封包可乾淨跳過不斷線）
  - 因為 rAthena 原則上不讓同一個 opcode 出現兩種長度（只新增或廢棄 ID），`packet_length(id)`（`src/net.rs:814-818`）依序查「目前版本表 → 另一版本表 → extra 表」，找不到才斷線。
- **協定覆蓋**：**640 個封包 ID 常數**（394 `ZC_*`、220 `CZ_*`、26 Login/Char）、**393 個 `ZC_*` 解碼分支**（`src/net/decode.rs`）、210 個 `MapSession` 請求方法。
- **近年新版封包差異均已對應**（`src/net.rs:24-34`）：
  - `20230705`：擴充表情 `0x0BE9`／`0x0BEA`
  - `20230906`：全部卸下含時裝 `0x0BF5`
  - `20250122`：倉庫 Shift+右鍵移入最愛分頁 `0x0C22`
  - `20250402`：擴充以物易物新格式
  - 另無條件相容 2022–2023 年多項封包（NPC 對話視窗大小／BGM、NPC 行內 `^i[id]`／`^e[n]` 標籤、隱藏時裝、四轉服裝 job ID 等）。
- **限制**：**不支援封包混淆／加密**（需在 rAthena 關閉 packet obfuscation，`README.md:299-305`）。

---

## 4. 繪圖管線（`src/render.rs`、`src/world.rs`）

採用 `wgpu = "30"` 與內嵌 WGSL shader，走**忠實還原官方 RO 觀感**的路線：

- **2D 介面與動態貼圖圖集**（`src/render.rs`，751 LOC）：邏輯畫布高 768 px、寬依視窗比例延伸（最小 1024），以 `etagere::AtlasAllocator` 管理 1024×1024 GPU 圖集頁（1px 邊緣補色＋RAII 釋放）。
- **3D 世界與座標系**（`src/world.rs`，3,613 LOC）：`CELL = 5.0` 世界單位、`SPRITE_SCALE = 5.0 / 35.0`、垂直 FOV `15.0°`、`NEAR = 10.0`、`FAR = 1500.0`；滑鼠選格使用 5 層四元樹射線測試（`ground_hit`／`pick_leaves`，`world.rs:90-138`）。
- **核心 Shader 設計**（`src/world.rs:350-572`）：
  - **地形（GND）**：烘焙太陽頂點色 × `globals.tint` × `light_map.a` + `light_map.rgb`，alpha `< 207/255` 丟棄，線性深度霧。
  - **水面**：波動頂點動畫，區分不透明岩漿與半透明水體。
  - **RSM 模型**：支援烘焙頂點光、黑暗狀態環境覆蓋，分三層透明度通道（`>= 240/255` 寫深度的實心 pass 與 `1..240` 半透明 pass）。
  - **雙階段 Sprite 與每像素傾斜深度（`tilted_depth`）**（`src/world.rs:476-495`）：以 `alpha = 159/255` 切分 `solid_fs`（寫深度）與 `soft_fs`（混色不寫深度），並於 fragment shader 計算 `@builtin(frag_depth)` 搭配圖層微調 `nudge`，徹底解決角色身體／頭／頭飾／披肩／武器／盾牌多層 billboard 之間的 Z-fighting。

---

## 5. 技能特效、音效與 UI（最大亮點與主要短板）

### 5.1 技能特效引擎（`src/fx/` — 85 檔，60,336 LOC）
這是全專案最龐大也最出色的子系統，佔總程式碼 **1/3**，以固定 **16 ms tick** 重建官方 RO 特效架構：
1. **宣告式文字資料表**（`effects.txt` 5,972 行、`world_str.txt` 1,317 行、`ground_areas.txt`、`footprints.txt`）：完整對映 `EF_*` ID、技能各階段（`hit`、`caster`、`cast`、`struck`、`used`、`ground`）、`UNT_*` 地面單位、`EFST_*` 狀態、`/mineffect` 精簡覆寫、方向變體、揮動延遲、音效 `wav` 與震動 `quake`。
2. **STR／SPR／3D 粒子／圓柱／RSM 播放器**（`src/fx/effects.rs` 12,081 LOC、`world_str.rs` 1,162 LOC）：支援螢幕空間與世界空間 STR、隨機 `%d` 變體、全螢幕閃黑、定時音效與震動。
3. **57 支原味程式化幾何特效（`src/fx/prims/`，約 30k LOC）**：逐 tick 還原官方 C++ `CPrim` 效果（聖靈召喚 12 殘影飛彈、冰箭／火箭／冰凍術冰柱、地震術／崩裂術石柱、狂擊爆裂、吟遊詩人／舞孃歌曲地面波紋、傳點、火牆／冰牆、一二轉與進階／擴充職業特效）。
4. **12 支現代複合 3D 世界特效（`src/fx/world_fx/`，約 11k LOC）**：涵蓋三轉／四轉、忍者、拳聖／星帝、喵族、腳印、鎖鏈、降雨、治療等，並明確排序成 **7 個繪製佇列**（`Opaque`、`Floor`、`WithSprites`、`Translucent`、`Effect`、`TopAdd`、`Top`，`src/fx/world_fx.rs:48-78`）。

### 5.2 音效系統（`src/sound.rs` 382 LOC、`src/ambient.rs` 131 LOC）
- 以 `cpal = "0.18"` 開啟預設輸出裝置，**自製軟體混音器**將音檔快取為來源取樣率的交錯 `Vec<i16>`（節省約 2/3 BGM 記憶體），於音訊回呼內即時線性重採樣，同時最多 16 軌音效（`MOST_EFFECTS = 16`）。
- 支援 BGM 背景執行緒解碼循環（`data\mp3nametable.txt`）、技能／武器擊中音效與 RSW Type-3 環境音距離衰減。
- **三個明顯缺陷**：
  1. `Cargo.toml:23` 的 `symphonia` **未啟用 `adpcm` feature**（僅 `["mp3", "pcm", "wav"]`），導致 RO `data\wav\` 中的 MS-ADPCM／IMA-ADPCM 音效會靜默解碼失敗並快取為 `None`（`src/sound.rs:260-283`）。
  2. `Audio::new` **強制要求輸出裝置格式為 `SampleFormat::F32`**（`src/sound.rs:170-172`），若系統裝置預設為 `I16` 會直接放棄開啟而靜音。
  3. 音訊回呼直接鎖定 `Mutex<Mixer>`，在大量觸發音效時有優先權反轉與爆音風險。

### 5.3 UI 系統（`src/ui/` — 87 模組，54,201 LOC）
- 不依賴外部 GUI 框架，直接用官方 GRF 介面貼圖（`data\texture\유저인터페이스\`）與共用 `Chrome`（九宮格按鈕、捲軸、提示框、拖曳框架）重現幾乎全部日常視窗：背包、裝備、倉庫（含紀錄）、銀行、NPC／露天／收購／商城／以物易物商店、精煉／階級強化／附魔／道具改造／拉菲涅合成、技能樹、任務與追蹤器、成就、簽到、轉盤、世界地圖與導航、組隊、公會、RODEX 信箱、寵物／生命體／傭兵、造型師與試衣間、巨集與快捷鍵等。
- 仍缺細節：部分視窗像素對齊（`ponytail:`）、公會進階管理（改階級／踢人／同盟）、四轉特性素質 UI、RODEX 多選與手續費預覽、20240502 GM 巨集檢查等。
