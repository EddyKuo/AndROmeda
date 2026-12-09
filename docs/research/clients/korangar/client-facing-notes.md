# Korangar：對照比較與對本專案（`ro_core`／`ro_client`）的啟示

> 對照對象：`upstream/korangar/`（`639eaab`）、`upstream/rustnarok-client/`（`a44ffce`）與本專案 `ro_core`／`ro_client`（C++20 + SDL3 + OpenGL + Lua 5.1，目標 rAthena PACKETVER `20260219` Main）。

---

## 一、三方核心對照總表

| 面向 | Korangar (`vE5li/korangar`) | rustnarok-client (`kindraywind/rustnarok-client`) | 本專案 (`ro_core` + `ro_client`) |
|---|---|---|---|
| **專案定位** | 次世代重製版（即時光影＋現代重設計 UI） | 原味還原、日常可玩的跨平台 Renewal client | 教學／研究導向、可連線 rAthena 2026 的原生 C++20 client＋工具組 |
| **語言與規模** | Rust Nightly（16 unstable features），364 檔 / 71.8k LOC + 5.2k Slang | Rust Nightly，242 檔 / 182.3k LOC（單一 crate） | C++20（MSVC / CMake），模組化為 `ro_core` / `ro_client` / `ro_studio` |
| **繪圖 API** | `wgpu 29` + Slang（Forward+、WBOIT、SDSM、PCSS、Bindless、Slug 字型） | `wgpu 30` + WGSL（傳統光影＋2D Atlas＋雙階段 Sprite `tilted_depth`） | SDL3 + OpenGL 3.3 Core（傳統 GND lightmap＋billboard） |
| **GND Lightmap** | **刻意跳過**（改用即時光照） | 完整還原（含太陽色與霧效） | 完整還原 |
| **檔案格式** | GRF `0x200`（含 MixCrypt）、RSW 2.6、GND、GAT、RSM／RSM2、SPR、ACT、STR、AV1 影片 | GRF `0x200`／**`0x300`**（含 MixCrypt）、RSW 2.7、GND、GAT、RSM／RSM2、**GR2（Oodle0+Bink）**、SPR、ACT、STR | GRF `0x200`（含 MixCrypt）、RSW、GND、GAT、RSM／RSM2、SPR、ACT、STR |
| **Lua `.lub` 載入** | `lunify` 轉 64-bit bytecode + `mlua` 5.1（快取於 `lua_files.7z`） | `lunify` 轉 64-bit bytecode + `mlua` 5.1（執行期直讀） | 內建 Lua 5.1 + 離線 Python 工具預先彙整 `appearance_db.json` 等表 |
| **PACKETVER 支援** | 僅單一 **`20220406`**（170 個 opcode） | **20220406～2026** 單一執行檔動態支援（640 常數 / 393 `ZC_*` handler） | **`20260219` Main**（對接 rAthena） |
| **封包混淆／編碼** | 無混淆；線上寫死 **UTF-8**（易亂碼） | 無混淆；依 `langtype` 支援完整編碼（EUC-KR／Big5／GBK／SJIS／Thai 等） | 對接本機 rAthena；內部 UTF-8 + CP949／Big5 轉換 |
| **角色外觀** | 僅身體＋頭（缺頭飾／武器／盾／披肩／調色盤） | 完整（含時裝、披肩、四轉服裝、調色盤） | 完整（身體／頭／頭飾／武器／盾／披肩／調色盤） |
| **技能特效** | 極早期：僅 2D `.str`，地面技僅寫死 `Firewall`、`Pneuma` | **極完整（60k LOC）**：宣告式表＋57 支原味 `CPrim` 幾何模擬＋12 支三／四轉 3D 特效 | 以 `roBrowserLegacy` 轉出的 `appearance_db.json` 驅動（STR／SPR／3D／2D／Cylinder／QuadHorn／FUNC），但上游資料覆蓋率僅 ~42.5% |
| **音效引擎** | 完整：`korangar-audio`（無鎖 `rtrb`＋KD-tree 3D 環境音＋BGM 淡入淡出） | 自製軟體混音器（`cpal` F32-only + `symphonia`，缺 `adpcm`、callback 鎖 `Mutex`） | `SDL3` `SDL_AudioStream`（`SDL_LoadWAV_IO` 支援 PCM+ADPCM）+ `dr_mp3` 背景解碼 |
| **UI 系統** | 全新自研反應式 UI（RON 主題＋Slug 向量字型），約 15 個基礎視窗 | 87 個模組還原官方 RO 介面皮膚與視窗 | 自研 ImGui／繪圖視窗，覆蓋多數日常玩法視窗 |
| **除錯／測試工具** | 內建 Profiler、Frame/State/Packet/Theme Inspector、35 個渲染除錯開關 | 1,423 個單元測試＋Control Socket + **MCP Server**（自動化截圖與迴歸測試） | 單元測試＋CLI `--trace`／`--effect-test`／`--ui-test` 腳本驗證 |

---

## 二、Korangar 值得本專案參考的部分

1. **獨立的格式與協定層設計（`ragnarok-formats/`、`ragnarok-packets/`）**
   - 把二進位解析（`ragnarok-bytes`）與格式結構（`ragnarok-formats`）完全抽離繪圖引擎，和本專案 `ro_core/` 設計理念一致，尤其 **`ragnarok-formats/src/model.rs` 的 RSM2 v2.2／v2.3 欄位定義** 與 **`upstream/korangar/src/loaders/archive/native/mixcrypt.rs`** 非常適合拿來交叉驗證 `ro_core/`。
2. **現代渲染技術參考（日後 `ro_client` 若升級繪圖管線）**
   - Forward+ 分塊光源剔除（`passes/light_culling/`）、WBOIT 無序半透明（`passes/forward/`）、SDSM 動態陰影級聯（`passes/sdsm/`）、GPU Picking Buffer（`passes/picker/`）與 **Slug GPU 向量字型**（`graphics/slug.rs`）都是高品質的實戰範本。
3. **離線快取與 BC7 預壓縮策略（`--sync-cache`）**
   - 以來源 GRF 的 `blake3` 雜湊驗證快取有效性的作法（`loaders/gamefile/cache.rs`），在需要加速啟動或減少顯存佔用時很實用。
4. **空間環境音與無鎖音訊架構（`korangar-audio/src/lib.rs`）**
   - 使用 `rtrb` 無鎖環形緩衝區避免音訊回呼阻塞，並用 KD-tree 管理 RSW 地圖上的 Type-3 環境音效來源與週期重播，架構比 `rustnarok-client` 的 `Mutex<Mixer>` 更安全。
5. **內建即時診斷工具（`korangar-debug/`）**
   - 類似 `Packet Inspector` 與 `Frame Inspector` 的即時檢視視窗，對排查線上封包與特效問題非常有幫助。

---

## 三、不建議照搬／需注意的雷區

1. **過度依賴 Nightly 與實驗性語法**：16 個 `#![feature(...)]`（含 `generic_const_exprs`、`adt_const_params`）加上外部 `slangc` 版本限制，維護與跨環境建置成本高。
2. **偏離官方視覺與玩法**：
   - 跳過 GND lightmap 會讓許多依賴烘焙光影的 RO 老地圖失去原味氛圍；若本專案日後想做即時光影，應保留 lightmap 模式作為切換選項。
   - 技能特效（僅 2D STR＋2 個硬編碼地面技）與角色裝備外觀（僅身體＋頭）過於早期，**技能與系統行為不適合拿 Korangar 當基準**，應改參考 `rustnarok-client` 或 `roBrowserLegacy`。
3. **網路層限制**：單一 PACKETVER（`20220406`）、線上寫死 `UTF_8`、8 KiB 固定收包緩衝，無法直接應付現代 twRO／kRO／rAthena 2026 的長封包（如完整物品欄或技能表）與非 UTF-8 編碼。
