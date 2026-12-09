# Korangar 技術深度分析報告

> 分析基準：`upstream/korangar/` HEAD `639eaabfeb6901b68697739ea84f7375e4c26783`（2026-10-22）。
> 所有路徑均相對於 `upstream/korangar/` 根目錄。

---

## 1. Workspace 與模組拆分

Korangar 是高度模組化的 Cargo Workspace（`Cargo.toml:3`），清楚切分出**與客戶端解耦的基礎協定／格式層（`ragnarok-*`）**與**引擎應用層（`korangar-*`）**：

| Crate | `.rs` 檔數 | 行數 (LOC) | 職責 |
|---|---:|---:|---|
| `ragnarok-bytes` | 11 | 1,322 | `ByteReader`／`ByteWriter`、`FromBytes`／`ToBytes`／`FixedByteSize`、預設 EUC-KR 字串解碼 |
| `ragnarok-macros` | 6 | 858 | Proc macros：`ByteConvertable`、`Packet`、`ClientPacket`／`ServerPacket`、版本條件屬性（`#[version_equals_or_above]` 等） |
| `ragnarok-formats` | 11 | 1,590 | GRF、RSW、GND、GAT、RSM／RSM2、SPR、ACT、STR 二進位格式結構（不依賴 Korangar） |
| `ragnarok-packets` | 4 | 4,930 | 所有 RO 封包結構、`PacketHandler` 分派器、`PacketCallback` 監聽鉤子、離線 `examples/pcap.rs` |
| `korangar`（含 `korangar-components`） | 209 | 43,781 | 主程式：`Client`、wgpu 渲染管線、各式 Loader、世界／實體／特效／尋路、設定與 UI 視窗 |
| `korangar-interface`（含 macros／components） | 38 | 7,585 | 自製保留式／反應式 UI 框架，深度綁定 `rust-state` |
| `korangar-audio` | 43 | 3,947 | 改寫自 Kira 的音訊引擎（`cpal` + `symphonia` + `rtrb`），含 BGM 串流與 KD-tree 3D 空間環境音 |
| `korangar-networking` | 11 | 2,555 | 獨立 Tokio 執行緒管理 Login／Char／Map TCP 連線、Cristian 演算法時鐘同步與封包版本路由 |
| `korangar-collision` | 8 | 1,652 | `AABB`、`Sphere`、`Plane`、`Frustum`、`KDTree`（供視錐剔除與空間音效使用） |
| `korangar-container` | 5 | 1,491 | `SimpleCache`（筆數＋容量上限 LRU）、`SimpleSlab`、`GenerationalSlab` |
| `korangar-video` | 3 | 1,142 | 封裝 `rav1d` C API 與 IVF 容器解析，用於 AV1 影片貼圖 |
| `korangar-debug`（含 `debug-macros`） | 14 | 945 | 彩色結構化 log、階層式 CPU `Profiler`（環形緩衝區＋`#[profile]` 巨集） |
| `korangar-loaders` | 1 | 21 | 最小化 `FileLoader` trait（供 `korangar` 與 `korangar-audio` 共用） |

---

## 2. 啟動流程、主迴圈與多執行緒架構

### 2.1 啟動流程（`upstream/korangar/src/main.rs:1-18`、`upstream/korangar/src/lib.rs:286-729`）
1. 解析 CLI 參數（目前僅 `--sync-cache`）並註冊 Ctrl-C 結束訊號。
2. 建立全域 4 執行緒 `rayon` pool，初始化 `wgpu::Instance`（DX12 啟用 StaticDXC）並以 `pollster::block_on` 取得 adapter／device／queue（`lib.rs:331-388`）。
3. 解壓內嵌 `shaders.7z` 建立 `ShaderCompiler`；初始化 `GameFileLoader` 載入設定中的 GRF／資料夾，計算檔案 `blake3` 雜湊，並將所有 `.lub` 經 `lunify` 轉換後快取到 `lua_files.7z`（`gamefile/mod.rs:135-223`）。
4. 若帶 `--sync-cache`，離線產出 `cache.7z`（BC7 DDS mipmap 貼圖＋AV1 `.ivf` 影片）後結束；否則掛載 `cache.7z`，啟動 `AsyncLoader`、`NetworkingSystem`、`GraphicsEngine`、`ClientState`，並載入預設地圖 `"geffen"`。

### 2.2 執行緒分工
- **主執行緒**：`winit 0.30` `ApplicationHandler`（`ControlFlow::Poll`），負責狀態更新、輸入、網路事件消化、UI 排版與組裝 Render Instructions（`lib.rs:2994-3469`）。為避免 DX12 swapchain 異常，surface 重建與設定套用刻意安排在取得 swapchain texture 之前，且 swapchain 盡量延後取得（`wait_for_next_frame`）。
- **全域 Rayon 池（4 執行緒）**：貼圖／地圖載入與音效非同步解碼。
- **`AsyncLoader` 獨立池（1 執行緒）**（`upstream/korangar/src/loaders/async/mod.rs:79-84`）：背景載入實體 `AnimationData`、道具／技能 sprite 與整張地圖，避免主執行緒卡頓。
- **`GraphicsEngine` 獨立 Rayon 池（4 執行緒）**（`upstream/korangar/src/graphics/engine.rs:138-152`）：跨 pass 並行執行 `prepare()` 與 `CommandEncoder` 錄製（Windows AMD GPU vendor `4098` 因驅動 bug 強制降為 1 執行緒）。
- **網路執行緒**：獨立 `tokio` 單執行緒 `LocalSet`（`korangar-networking/src/lib.rs:134-144`），以 `mpsc::unbounded_channel` 與主執行緒溝通。
- **音訊執行緒**：`cpal` 即時回呼＋`rtrb` 無鎖環形緩衝＋背景串流解碼執行緒。

### 2.3 內建除錯與效能分析工具（`--features debug`）
內建非常完整的即時開發者視窗：`Profiler`、`Frame Inspector`、`Client State Inspector`（由 `rust-state` 自動衍生）、`Packet Inspector`、`Theme Inspector`、`Cache Statistics` 與 **35 個渲染除錯開關**（線框、Picking Buffer、Shadow Cascade、Light Culling 熱圖、SDSM 分區、AABB、尋路覆蓋層、自由除錯攝影機等，`upstream/korangar/src/graphics/settings.rs:308-344`）。

---

## 3. 資源載入與檔案格式

### 3.1 支援的 RO 檔案格式（`ragnarok-formats/src/`）
- **GRF**（`archive.rs`、`upstream/korangar/src/loaders/archive/native/`）：僅支援 `0x200`（`native/mod.rs:49`），支援 zlib（`zlib-rs`）與完整 **MixCrypt**（`GRF_FLAG_FULL_MIX_CRYPT`、`GRF_FLAG_HEADER_DES_CRYPT`，DES＋區塊洗牌實作於 `native/mixcrypt.rs:1-315`）。
- **RSW**（`map.rs:11-52, 320-679`）：支援至 `2.6`（含 build `>= 186`、`QuadTreeData`、物件／光源／音效／特效資源）。
- **GND**（`map.rs:214-318`）：支援 `< 1.7` 與 `>= 1.7`。**關鍵差異**：GND 內的烘焙 lightmap 被直接跳過（`_skip`／`_skip2`，`map.rs:233-240`），因為 Korangar 完全改走即時光照。
- **GAT**（`map.rs:68-212`）：四角高度與 `TileFlags`（`WALKABLE`、`WATER`、`SNIPABLE`、`CLIFF`）。
- **RSM / RSM2**（`model.rs:1-262`）：同時支援 RSM1 與 **RSM2**（v2.2+ 長度前綴字串、多根節點、平移關鍵影格、額外平滑群組；v2.3+ 節點獨立貼圖與 UV 動畫關鍵影格）。
- **SPR / ACT / STR**：SPR 支援 v1.1 調色盤、v1.2 RGBA、v2.1 RLE；ACT 支援至 v2.5（含 attach points、events、delays）；STR 解析基本 `STRM` 圖層與影格（但插值與進階旗標未完整實作）。
- **Lua / `.lub`**（`upstream/korangar/src/world/library/`）：啟動時用 `lunify` 把檔案內所有 `.lub` 統一轉為 64-bit Lua 5.1 bytecode 存進 `lua_files.7z`，再用內建 `mlua` 5.1 載入 7 張表：`JobIdentity`、`ItemInfo`、`MapSkyData`、`SkillListInformation`、`SkillListRequirements`、`SkillTreeLayout`、`IsBabyJob`。

### 3.2 VFS、編碼與快取
- **VFS**（`GameFileLoader`，`upstream/korangar/src/loaders/gamefile/mod.rs:48-101`）：支援 `.grf`（`NativeArchive`）、系統資料夾（`FolderArchive`）、`.7z`（`SevenZipArchive`）三種後端，依後加入優先疊層，路徑全轉小寫比對。
- **編碼**：`ragnarok-bytes` 的 `ByteReader` 預設用 **`EUC_KR`** 解碼，失敗時退回 Latin-1 逐位元組映射（`ragnarok-bytes/src/reader.rs:49, 82-87`）。
- **快取**：記憶體內使用有上限的 `SimpleCache`（貼圖 4096 筆／512 MiB、音效 4096 筆／64 MiB、特效 256 筆）；磁碟端透過 `--sync-cache` 預先產出 BC7 DDS 與 AV1 `.ivf` 至 `cache.7z`，並以 `blake3` 驗證來源 GRF 是否變動。

---

## 4. 網路與封包協定（`ragnarok-packets`、`korangar-networking`）

- **宣告式巨集設計**：透過 `#[derive(ByteConvertable, Packet, ClientPacket|ServerPacket, MapServer)]` 與 `#[header(0xXXXX)]`、`#[length(N)]`、`#[repeating(...)]`、`#[version_equals_or_above(M, m)]` 產生序列化與解碼程式碼；`ByteReader` 透過 `SavePoint` 處理 TCP 拆包（`HandlerResult::PacketCutOff`）。
- **覆蓋規模**：`ragnarok-packets/src/lib.rs` 定義了 **170 個 opcode**（42 個 `ClientPacket`、128 個 `ServerPacket`）。
- **版本與伺服器相容性**：
  - 僅支援單一 PACKETVER：**`20220406`**（`korangar-networking/src/packet_versions/mod.rs:5-7`）。
  - 主要針對 **rAthena**（例如刻意延遲第一個 tick 避免與 rAthena map login 競態，並實作 Cristian 演算法同步伺服器時鐘，`korangar-networking/src/lib.rs:51-84, 300-304`）。
  - **不支援封包混淆／加密**，亦無登入密碼雜湊。
- **潛在協定限制**：
  - `korangar-networking` 在線上收發**寫死 `UTF_8`**（`korangar-networking/src/lib.rs:308, 336, 516`），連到 CP949／Big5／Windows-1252 伺服器時字串會亂碼。
  - 接收緩衝區寫死為 **8,192 bytes**（`lib.rs:305, 351-357`），單一封包超過 8 KiB 會直接丟棄／重置。

---

## 5. 繪圖與渲染管線（`upstream/korangar/src/graphics`、`shaders/`）

這是 Korangar 最具代表性的強項，採用現代 **Forward+（Tiled Forward）** 管線搭配 `wgpu 29` 與 61 支 Slang shader（編譯為 SPIR-V 1.3）：

1. **Bindless 與能力分級**（`graphics/capabilities.rs:7-120`）：支援 `BindlessSupport::Full`／`Limited`（最高 10,240 張貼圖）與非 Bindless fallback shader、MultiDrawIndirect 與 BC7 壓縮貼圖。
2. **9 階段 Command Buffer 管線**（`graphics/engine.rs:936-946`）：
   - `prepare`：StagingBelt 資料上傳。
   - `interface`：獨立 UI 離屏渲染（可選 2x 超採樣），字型走 **Slug GPU 向量渲染**（`graphics/slug.rs`、`shaders/modules/slug.slang`），任意縮放不模糊。
   - `picker`：GPU ID-Buffer 拾取地形格、實體與除錯標記（非同步回讀到 `AtomicU64`）。
   - `directional_shadow`：級聯平行光陰影（PSSM 或 GPU 驅動 **SDSM**），支援 Hard／PCF／**PCSS** 軟陰影（2048／3072／4096）。
   - `point_shadow`：最多 6 盞點光源的全方向 Cubemap 陰影（`lib.rs:134`）。
   - `light_culling`：Compute shader 執行螢幕分塊點光源剔除。
   - `forward`：Reversed-Z 深度緩衝＋3 個顏色目標（主畫面＋**WBOIT** `accumulation`／`revealage` 無序半透明），繪製模型、實體看板、選格指標與水波（`WaterWaveDrawer`）。
   - `sdsm`：6 支 compute shader 分析深度緩衝，動態計算下一幀陰影級聯分割。
   - `post_processing` + `screen_blit`：WBOIT 合成、2D STR 特效繪製、可選 **FXAA**、UI 疊加與 sRGB 輸出。
3. **光照與反鋸齒**：提供 `Classic` 與 `Enhanced` 兩種光照模式；反鋸齒支援 MSAA（最高 16x）、SSAA（最高 4x）與 FXAA，另以 GPU compute 產出 Lanczos3 mipmap。

---

## 6. 遊戲系統、技能特效、音效與 UI 現況

### 6.1 遊戲功能現況
- **已實作**：登入／選服／選角／創角／刪角／換位、地圖切換、客戶端 A* 尋路（最長 32 格）、基礎普攻與浮動傷害數字、死亡復活、坐下／站起、表情、任務標記、背包／裝備視窗、地面撿物／丟物、NPC 對話與買賣商店、屬性點配點、Lua 技能樹與快捷列、聊天室、好友名單。
- **明顯缺漏**：
  - **角色裝備外觀未實作**：`get_entity_part_files()`（`upstream/korangar/src/world/entity/mod.rs:335-371`）**只載入身體與頭部**，沒有頭飾（上／中／下）、武器、盾牌、披肩、坐騎與 `.pal` 調色盤。
  - **多數 MMORPG 系統尚未實作**：組隊、公會、倉庫、手推車、玩家交易、露天商店、收購商店、RODEX 信箱、任務日誌、寵物／生命體／傭兵、Buff／狀態圖示、詠唱條、小地圖、世界地圖、銀行、商城、成就與 **IME 中文輸入法**（`lib.rs:3583` 仍為 TODO）。

### 6.2 技能特效（`upstream/korangar/src/world/effect/mod.rs`）
- 僅支援在後處理階段繪製 **2D `.str` 看板特效**（搭配可選衰減點光源）。
- `Layer::interpolate()`（`effect/mod.rs:144-185`）對旋轉／縮放偏移、動畫類型 2／3 與貝茲曲線皆標示 TODO。
- 地面技能單位 `NetworkEvent::AddSkillUnit`（`lib.rs:1734-1786`）**僅硬編碼處理 `Firewall` 與 `Pneuma` 兩個**，其餘全部忽略。
- 沒有 3D 幾何特效（圓柱、光環、詠唱陣、追蹤投射物）也沒有官方 `EF_*` 特效表。

### 6.3 音效系統（`korangar-audio/`）
- 相較特效，音效引擎相當完整（3,947 LOC，改寫自 Kira）：以 `cpal` + `symphonia`（MP3／WAV／PCM，可選 FLAC）+ `resampler` + `rtrb` 無鎖環形緩衝實作。
- 支援依 `data\mp3NameTable.txt` 播放與淡出切換的 BGM 串流、2D UI 音效、3D 空間單次音效，以及用 **KD-tree 空間剔除＋線性衰減＋週期重播** 管理的 RSW 地圖環境音（`korangar-audio/src/lib.rs:468-615`）。

### 6.4 UI 框架（`korangar-interface/`）
- 完全自研的宣告式 UI（7,585 LOC），透過 `#[derive(StateElement, StateWindow)]` 直接綁定 `ClientState` 路徑。
- 外觀完全不走官方 RO 貼圖皮膚，而是以 RON 設定檔定義三套主題（`menu_theme`、`in_game_theme`、`world_theme`），支援執行期透過 `ThemeInspector` 即時編輯與自由縮放視窗。
