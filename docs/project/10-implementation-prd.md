# PRD：基於 RO 素材之現代 C++20 紙娃娃工具與 2.5D 引擎實作規格書

版本：v1.1（初稿 v1.0：2024-10；v1.1 同步 2026 上游與實測基準：2026-12-04）

前置研究參考：[07-rebuild-with-ro-assets.md](../research/foundations/07-rebuild-with-ro-assets.md)、[08-grf-extraction-tools.md](../research/foundations/08-grf-extraction-tools.md)、[09-cpp-stack-and-roadmap.md](../research/foundations/09-cpp-stack-and-roadmap.md)

---

## 1. 產品願景與邊界（Overview & Scope）

### 1.1 專案目標
使用 **C++20** 自研跨平台（Windows、macOS、Linux）紙娃娃工具與 2.5D 遊戲 client，正式 client 透過原生 TCP 直接連到 rAthena。兩個執行檔共用資源解析及紙娃娃合成核心。
1. **`ro_core`（共用核心靜態庫）**：以跨平台記憶體映射（`MappedFile`）與統一 UTF-8 虛擬路徑解析 RO 資源包（`.grf`），實作 2D 紙娃娃合成運算與 3D 地圖／模型幾何解析。
2. **`ro_studio`（Qt 6 桌面資源與紙娃娃檢視器）**：提供 Win／Mac／Linux 原生流暢的數十萬筆 GRF 檔案瀏覽、中文／韓文搜尋、紙娃娃換裝染色預覽與逐幀 Anchor 校驗工具。
3. **`ro_client`（SDL3 原生 2.5D 遊戲客戶端）**：輕量無包袱的跨平台遊戲執行檔，載入 3D 場景（`RSW/GND/RSM`）並將紙娃娃以離屏合成 Billboard 放入場景中行走互動，並呈現 rAthena 提供的角色、地圖與遊戲狀態。

### 1.2 明確不做事項（Non-Goals）
- **初版相容範圍**採單一 rAthena build 和封包版本。Ragexe、WARP、roBrowserLegacy 與 Hercules 可作研究參考，執行時只需要自研 client 和 rAthena。
- **不使用 Web／腳本前端與除錯型 UI**：不引入 HTML、CSS、JavaScript、`RmlUi`、`Qt QML` 或 `Dear ImGui`。
- **不隨程式碼庫散佈版權資產**：Git 倉庫內絕不提交 `.grf` 或解包素材，一律透過執行期設定的本機路徑掛載（BYOA 模式，見 [04-new-game-assets-legal.md](../research/foundations/04-new-game-assets-legal.md)）。
- **不在 `ro_studio` 重複實作完整 3D 場景渲染管線**：`ro_studio` 僅負責 2D 紙娃娃與單張貼圖預覽；完整 3D 地圖、光影與水面渲染集中於 `ro_client` 實作一次。

---

## 2. 資源包（`data.grf`）取得管道與本機配置

本機已將 GNJOY 官方安裝包的三個 GRF 和 32 個 Lua 5.1 資料檔移到研究 repo 的 `assets/twro/`，此路徑已由 `.gitignore` 排除。實作以啟動參數或設定檔取得資源根目錄。CI 使用自製測試資料。官方資源用於本機格式驗證。可分享的測試場景、角色與介面採原創內容或適用授權的素材。

同一個測試設定應獨立記錄封包日期與類型、Renewal／Pre-Renewal、資源來源與雜湊、語系、掛載順序，以及需要支援的資料表。2026-10-02 的 twRO 安裝包用於格式測試，其日期與 rAthena 封包版本分開管理。實際資料 ID 和地圖相容性逐項確認。 [本機解包紀錄](../research/foundations/08-grf-extraction-tools.md#5-twro-官方安裝包解包實測2026-12-04)

### 2.1 免安裝直取管道 vs 官方安裝包對照

台灣官方包已在 macOS 以兩層解包取得資源。下表其餘來源是既有研究索引。實作與驗收以版本固定的本機資料及自製測試資料為準。

| 來源 | 網址 | 語系／版本 | 是否需跑 `.exe` 安裝器 | 說明 |
| --- | --- | --- | --- | --- |
| **Hugging Face 繁中已展開客戶端** | `https://huggingface.co/datasets/EXPM02/CasualRO_FullClient_20211103_cht` | 繁體中文（2021-11-03 基準版） | **否（免安裝直取）** | 索引自 `Casual-Ragnarok/ragnarok-clients`（`2021/cht.md`）；已展開為檔案目錄，可直接從網頁 `Files` 分頁單獨點選下載 `data.grf` 與繁中 `System/`，或用 `git lfs` 拉取 |
| **Hugging Face kRO 原版已展開客戶端** | `https://huggingface.co/datasets/EXPM02/kRO_FullClient_20260519` | 韓文原版（2026-05-19） | **否（免安裝直取）** | 未修改的官方最新資源，含最新職業、頭飾與 `RSM2` 新地圖，同樣免跑 `.exe` 直接取 `data.grf` |
| **Hugging Face 英文已展開客戶端** | `https://huggingface.co/datasets/EXPM02/kRO_FullClient_20250416` | 英文（2025-04-16） | **否（免安裝直取）** | 含英文版 `System/` 與完整 `data.grf` |
| **Casual-Ragnarok 完整年份索引** | `https://github.com/Casual-Ragnarok/ragnarok-clients` | 韓／英／繁中／簡中歷年索引 | **否** | 收錄 2004～2026 各版本對應的 Hugging Face / 網盤連結 |
| **台灣官方主程式（TwRO / GNJOY）** | `https://ro.gnjoy.com.tw/Download/Default.aspx` | 繁體中文最新官服 | **否（兩層封裝皆可在 Mac/Linux 解開）** | 實測結構為**第一層 RAR ＋ 第二層 Inno Setup（`.exe` + `*.bin`）**，在 macOS／Linux 可用 `unar` + `innoextract` 兩步直接抽出 `data.grf` 與繁中 `System/`（見 §2.2） |
| **國際服官方主程式（iRO / WarpPortal）** | `https://renewal.playragnarok.com/Download/ClientDownload.aspx` | 英文最新官服 | **視封裝格式而定** | 若同為 Inno Setup 亦可由 `innoextract` 直接解開 |

### 2.2 在 macOS／Linux 免開 Windows 取得 `data.grf` 步驟

#### 做法一：直接拆解台灣官服安裝包（第一層 RAR ➔ 第二層 Inno Setup）
2026-12-04 實測包為 `RAGNAROK_261002.exe`，外層是 RAR，內層是 Inno Setup 6.4.2（Unicode）。實際使用 `unar 1.10.7` 與編譯自 `luducat/luducat-innoextract@5844ad6` 的解包器，取得 `data.grf`、`data0.grf`、`event.grf` 與 `System/`。本機 Homebrew 版 `innoextract 1.9` 讀取內層標頭失敗。來源、固定 commit、重跑指令及校驗值見 [twRO 解包實測](../research/foundations/08-grf-extraction-tools.md#5-twro-官方安裝包解包實測2026-12-04)。

#### 做法二：從 Hugging Face 已展開倉庫直取（連解包都省掉）

```sh
# 方法 A：瀏覽器開 https://huggingface.co/datasets/EXPM02/CasualRO_FullClient_20211103_cht/tree/main
# （或 kRO_FullClient_20260519/tree/main），直接點選 data.grf 單檔下載存入 repo 的 assets/（Git 忽略）

# 方法 B：使用 Git LFS 拉取
git lfs install   # 先用套件管理器安裝 git-lfs
git clone https://huggingface.co/datasets/EXPM02/CasualRO_FullClient_20211103_cht assets/ro-2021-cht
```

---

## 3. 專案目錄結構與建置規格（Monorepo & CMake）

依 [CLAUDE.md](../../CLAUDE.md)，單一 CMake 專案位於本 repo 根目錄。下圖包含已建立的目錄和後續規劃。

```
ro-research/
├── CMakeLists.txt                 # C++20，提供 BUILD_STUDIO / BUILD_CLIENT / BUILD_TESTS 開關
├── cmake/                         # Shader 編譯規則（qsb / shadercross）與依賴管理
├── shaders/                       # 共用 Vulkan-style GLSL (#version 450)
│   ├── palette_sprite.vert/.frag  # R8 索引貼圖 + 256×1 PAL 調色盤查表
│   ├── ground.vert/.frag          # GND 地表 + Lightmap (Alpha 陰影 + RGB 光) + 線性霧
│   ├── rsm_model.vert/.frag       # RSM 模型 + 洋紅去背 + 遮擋淡出 (u_opacity)
│   └── billboard.vert/.frag       # 3D 場景內面向相機之角色看板（含 Depth Offset）
├── ro_core/                          # [Target: ro_core] 100% 純標準 C++20 靜態庫（零 Qt/SDL 依賴）
│   ├── include/ro/
│   │   ├── vfs/                   # GrfArchive (mmap), VirtualFileSystem, Cp949Encoding
│   │   ├── db/                    # AppearanceDb, LubJsonLoader（裝備/職業 ID → 路徑）
│   │   ├── formats/               # Spr, Act, Pal, Gat, Gnd, Rsm, Rsw 解析結構
│   │   ├── paperdoll/             # CharacterAppearance, PaperdollComposer (輸出 DrawCmd)
│   │   └── world/                 # TerrainBuilder, RsmEvaluator, Pathfinder (A*)
│   └── src/
├── tools/                         # [Target: ro_cli] 命令列輔助工具
│   ├── grf_tool.cpp               # 列出/驗證/抽單檔、傾印 GRF 資訊
│   └── lub_dump.cpp             # 內嵌 Lua 5.1 將 datainfo/*.lub 轉存為乾淨 JSON
├── ro_studio/                        # [Target: ro_studio] Qt 6 Widgets + QRhiWidget 檢視器
│   └── src/                       # MainWindow, VfsTreeModel, PaperdollPanel, RhiCanvas2D
├── ro_client/                        # [Target: ro_client] SDL3 + SDL_GPU + Clay 2.5D 客戶端
│   └── src/                       # GameApp, GpuContext, MapScene3D, HudClay, rAthena 協定與連線狀態
└── tests/                         # [Target: ro_tests] Catch2 / GoogleTest 單元測試
```

### 外部依賴與三平台相容設計（Windows / macOS / Linux）

所選上層框架（Qt 6 與 SDL3）皆原生支援三大作業系統，底層 `ro_core` 則須避開單一作業系統專屬標頭檔：

| 子項目 | Windows (MSVC 2022 / Clang) | macOS (AppleClang) | Linux (GCC 13+ / Clang 17+) | 跨平台統一實作策略 |
| --- | --- | --- | --- | --- |
| **記憶體映射檔 (`MappedFile`)** | Win32 `CreateFileW` + `CreateFileMappingW` + `MapViewOfFile` | POSIX `open` + `mmap` | POSIX `open` + `mmap` | 於 `ro::vfs::MappedFile` 封裝約 60 行 `#ifdef _WIN32` 平台分支（或引入單標頭庫 `mio`），支援 64-bit >4GB 檔案 |
| **韓文 `CP949` 轉 `UTF-8`** | Win32 `MultiByteToWideChar(949, ...)`（Windows 無內建 `<iconv.h>`） | 系統 `iconv` | glibc `iconv` | 優先方案：在 `ro_core` 直接內嵌靜態 **CP949 → Unicode 查表陣列**（約 34 KB 常數表），三平台 100% 逐位元一致且零系統依賴；次選為 `#ifdef _WIN32` 分流 Win32 API 與 POSIX `iconv` |
| **解壓縮 (`zlib`)** | 無系統內建 `zlib` | 系統 SDK 內建 | 套件庫或編譯引入 | 統一由 CMake `FetchContent` 拉取 `zlib`（或單檔 `miniz`），消除 Windows 缺庫問題 |
| **`ro_studio` GPU 後端 (`QRhiWidget`)** | **Direct3D 11 / 12**（或 Vulkan） | **Apple Metal** | **Vulkan**（或 OpenGL） | CMake `qt_add_shaders` 自動將同一份 `#version 440` GLSL 打包為含 SPIR-V、HLSL（DXBC/DXIL）、MSL 的 `.qsb` 跨平台檔 |
| **`ro_client` GPU 後端 (`SDL_GPU`)** | **Direct3D 12** / **Vulkan** | **Apple Metal** | **Vulkan** | 搭配官方 `SDL_shadercross` 將共用 Shader 離線編譯出 `.dxil`、`.msl`、`.spv` 三種格式，`SDL_GPU` 啟動時依 `SDL_GetGPUShaderFormats()` 自動載入對應格式 |
| **本機檔案路徑** | UTF-16 `wchar_t`（中文路徑不可直接用 ANSI `char*` 開檔） | UTF-8（APFS，預設不分大小寫） | UTF-8（ext4/btrfs，**嚴格區分大小寫**） | 實體硬碟路徑一律使用 `std::filesystem::path`（UTF-8 字串經 `std::u8string_view` 建構），禁止直接傳 `const char*` 給 `fopen`/`ifstream` |

- **CMake `FetchContent` 共用庫**：`zlib`（或 `miniz`）、`glm`、`nlohmann/json`、`lua-5.1.5`（僅供 `lub_dumper`）、`Catch2`。
- **僅 `ro_studio` 連結**：`Qt6::Core`、`Qt6::Gui`、`Qt6::GuiPrivate`、`Qt6::Widgets`、`Qt6::ShaderTools`（Mac `brew install qt`／Linux `apt/pacman` 或 Qt Online Installer／Windows Qt Installer 或 `vcpkg`）。
- **僅 `ro_client` 連結**：`SDL3`、`SDL3_ttf`、`clay.h`、`miniaudio.h`（全部經 `FetchContent` 自動拉取，三平台免預裝）。
- **持續整合（CI）**：GitHub Actions 同步配置 `windows-latest`、`macos-latest`、`ubuntu-latest` 三平台編譯與 `ro_tests` 自動驗證。

---

## 4. 核心模組技術規格（Functional & Technical Specs）

### 4.1 模組一：現代虛擬檔案系統（`ro::vfs`）
- **格式支援**：以檔頭辨識 GRF `0x102`、`0x200`、`0x300`。第一個讀取切片先驗證本機 `data.grf`（`0x300`，`Event Horizon`）。完整掛載本機資源還需支援 `data0.grf` 和 `event.grf` 的 `0x102` 索引與項目解碼。以自製 fixture 驗證 `0x200`。每個版本分開驗證檔表偏移、長度與截斷輸入。
- **零拷貝與多執行緒安全**：啟動時以跨平台 `MappedFile`（POSIX `mmap`／Win32 `MapViewOfFile`）映射檔案並依格式讀取索引；`read_file()` 為 `const` 無鎖查詢，依 `Entry` 的 `offset` 與 `pack_size` 切出 `std::span<const uint8_t>`，於呼叫端執行緒內完成 DES 解密（區分 `0x02` 混合模式、`.gnd/.gat/.act/.str` 只解檔頭例外，以及 `0x04` 檔頭模式）與 `zlib` 解壓。
- **路徑正規化**：建立索引時以內建靜態 CP949 查表（或平台轉碼層）將韓文路徑轉為 UTF-8，統一將 `\` 轉 `/`、ASCII 大寫轉小寫。
- **多層掛載優先序**：`VirtualFileSystem` 支援掛載本地覆蓋資料夾與多個 GRF（如 `0: local_dir/` > `1: rdata.grf` > `2: data.grf`），同名路徑取最高優先權項目。本機測試需明列三包順序，並以同名條目驗證覆蓋行為。官方 twRO 的實際順序尚待核對。

### 4.2 模組二：資料映射表（`ro::db`）
- 以 `lub_dumper` 執行 `data/luafiles514/lua files/datainfo/` 下的 `jobname.lub`、`accessoryid.lub`、`accname.lub`、`weapontable.lub`、`spriterobeid.lub`、`spriterobename.lub` 與 `System/itemInfo*.lub`，輸出標準化 `appearance_db.json`。
- 以 roBrowserLegacy 的資料路徑和動作對照作研究參考。首個角色可先用明確指定的資源路徑驗證合成，之後再接完整 ID 對照。Lua 轉換在離線工具中執行，執行時載入結構化資料。

目前可透過 `ro_lub_dump` 和 `tools/datagen/build_appearance.py` 產生本機 `AppearanceDb`。`jobname.lub` 需要先載入 `npcidentity.lub`。頭飾與披風表也需分別先載入 `accessoryid.lub` 和 `spriterobeid.lub`。產生器根據指定的職業 ID 與身體檔名，核對掛載檔表中的 SPR／ACT 配對，並保留依職業或髮型區分的對應項目。`--job` 可重複指定。加上 `--job-reference upstream/roBrowserLegacy/src/DB/Jobs` 可讀取本機參考目錄的職業、髮型與武器繼承表，並以 GRF 實際存在的配對驗證。此選項會套用人類與 Doram 的髮型對照及專屬調色盤。LUB 武器名稱表用於補武器視圖 ID，盾牌及部分裝備仍走數字檔名。加上 `--item-info assets/twro/System/iteminfo_new.lub` 會把物品 ID、`ClassNum` 與顯示名稱匯入。再加 `--item-db upstream/rathena/db/re/item_db_equip.yml` 會依 rathena 的 `Locations` 標出裝備部位（`Costume_*` 視同原部位，左手武器算武器）；`--item-db` 可重複，也接受 Hercules 的 `db/re/item_db.conf`，前面的檔案優先。`drawn_slot()` 依 rathena 規則決定物品畫在哪一格：佔多格的頭飾只畫在最高的一格。執行時由 `AppearanceDb::item_appearance()`、`items()` 查詢，`equip_id()` 換算要畫的外觀 ID。用 `--job-reference` 時，輸出另含有身體配對的職業清單（`jobs()`）。

```sh
cmake -S . -B build -DRO_BUILD_LUB_TOOLS=ON
cmake --build build
python3 tools/datagen/build_appearance.py \
  --grf-tool build/tools/ro_grf_tool --lub-tool build/tools/ro_lub_dump \
  --tables assets/twro/data.grf --job 0:초보자 \
  --job-reference upstream/roBrowserLegacy/src/DB/Jobs \
  --item-info assets/twro/System/iteminfo_new.lub \
  --item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/Hercules/db/re/item_db.conf \
  assets/twro/data0.grf assets/twro/data.grf > build/appearance_db.json
```

### 4.3 模組三：2D 紙娃娃合成核心（`ro::formats` + `ro::paperdoll`）
- **`SprData` 解析**：支援 `SPR` 1.1～2.1；索引色影像對值 `0` 做 RLE 解碼並保留 `uint8_t` 原始索引矩陣（供上傳 `R8_UNORM` 貼圖，取樣強制 `NEAREST`）；RGBA 影像將 ABGR 翻轉為標準 RGBA；讀取檔尾 1024 bytes 預設調色盤。
- **`ActData` 解析**：支援 `ACT` 2.0～2.5；完整讀出每個 Action 下各 Animation 的 `Layer`（`pos`、`spr_index`、`spr_type`、`is_mirror`、`color`、`scale_x/y`、`angle`、`width/height`）、音效索引、**Anchor 點清單（`anchors[]`）** 與動作間隔（`24.0 ms` 作為待驗證的初始換算值，見 [client-research/05-rendering-and-timing.md](../research/client-research/05-rendering-and-timing.md)）。
- **`PaperdollComposer` 純資料輸出**：
  - 輸入：`CharacterState`（性別、職業 ID、髮型 ID、髮色 `.pal`、服裝 `.pal`、上/中/下頭飾 ViewID、武器、盾牌、披風、基礎動作、角色面向 `0..7`、相機方向 `0..7`、頭部左右轉向 `head_dir`、動畫經過時間 `elapsed_ms`）。
  - 8 方向計算：`action_idx = base_action * 8 + ((camera_dir + entity_dir + 8) % 8)`。
  - **脖子錨點對齊（以部件及實際影格校驗）**：頭、上中下頭飾與特定附件套用位移 `final_pos = layer.pos + (body_frame.anchors[0] - part_frame.anchors[0])`。
  - **方向性圖層排序（Z-Order）**：依相對面向（正面 vs 背面）動態排列盾牌、披風、身體、頭、中／上／下頭飾、武器與武器光效的繪製順序（對照 `upstream/roBrowserLegacy/src/Renderer/Entity/EntityRender.js:399-470`）。
  - 輸出：`std::vector<SpriteDrawCmd>`，完全不綁任何 GPU 型別，直接餵給 `ro_studio` 的 `QRhiWidget` 與 `ro_client` 的離屏合成器。

### 4.4 模組四：`ro_studio` 桌面檢視器需求（Qt 6）

> 2026-12-04 已有第一版（`ro_studio/`）。和本節不同的地方：畫布用 `QPainter` 顯示 CPU 點陣化結果（`ro::rasterize`），不是 `QRhiWidget`；左欄是平面清單加過濾，不是樹狀；頭飾與武器以 ID 輸入。完整狀態見 [11-ro-core-progress.md](11-ro-core-progress.md)。

- **左欄（VFS 瀏覽器）**：`QTreeView` + `QSortFilterProxyModel` 階層顯示所有掛載檔案，支援繁中／韓文／英文關鍵字毫秒級過濾，雙擊 `.spr/.bmp/.tga/.gat/.rsm` 顯示檔案中繼資訊與貼圖預覽，支援右鍵匯出原始檔。
- **右欄（紙娃娃試衣間）**：純 C++ 控制面板，可即時切換性別、職業、髮型、髮色／服裝染色盤、搜尋穿戴上／中／下頭飾與武器盾牌；底部附播放控制列（Play/Pause、上一幀／下一幀、8 方向旋轉圓盤、顯示原點與脖子 Anchor 十字線開關）。
- **中央畫布（`QRhiWidget`）**：透過 Qt RHI 在 macOS（Metal）、Windows（D3D11/12）與 Linux（Vulkan/GL）執行同一套 `palette_sprite` Shader，支援滑鼠滾輪整數倍像素放大檢視（Pixel-perfect zoom）、平移，以及匯出當前影格或整組動作序列為透明背景 PNG。

### 4.5 模組五：`ro_client` 2.5D 場景與客戶端需求（SDL3）

> 2026-12-04 已有第一版（`ro_client/`）：離線看圖和走路，加 `--online` 可連 rathena 進地圖、照伺服器回覆走路、看到視野內的單位。和本節不同的地方：繪圖用 SDL3 建立的 OpenGL 3.3 core context，不是 SDL_GPU（本機沒有 shader 交叉編譯工具）；還沒有 RSM 動畫、水面波動、遮擋淡出、Clay HUD。完整狀態見 [11-ro-core-progress.md](11-ro-core-progress.md)。

- **離屏紙娃娃快取（`OffscreenComposer`）**：將 `PaperdollComposer` 輸出的多層 `SpriteDrawCmd` 可先繪入依圖層邊界決定尺寸的離屏 RGBA texture，並保留角色腳底原點。需要快取時，以影格、方向、外觀與調色盤作為失效條件，實測多人場景後再決定策略。
- **3D 地圖載入與繪製（`MapScene3D`）**：
  - **座標轉換**：統一處理 RO 世界 Y 軸翻轉、`1 GAT 格 = 5 world units`、`1 GND 格 = 2×2 GAT 格`。
  - **GND 地表**：建構頂面與懸崖側面網格、打包帶 1px 防滲邊界的地表 Texture Atlas 與 `8×8` Lightmap Atlas，套用方向光＋環境光 Screen Blend＋Lightmap 著色與線性霧（對照 `upstream/roBrowserLegacy/src/Renderer/Map/Ground.fs`）。
  - **RSM1／RSM2 模型**：分流解析 `RSM < 2.2`（相對矩陣階層動畫）與 `RSM ≥ 2.2`（絕對矩陣與 2.3 UV 動畫），同貼圖靜態模型批次合併（Batching）降低 Draw Call；BMP 洋紅像素於 Shader 丟棄；支援視線遮擋建築半透明淡出（Occluder Fade）。
  - **水面動畫**：依 RSW（`< 2.6`）或 GND（`≥ 1.8`）水位參數繪製正弦波頂點動畫與 32 張水紋貼圖輪播。
- **2.5D 相機與角色互動**：
  - 預設垂直視角 **`vFov = 15.0°`**，距離 230～400 world units，支援右鍵水平旋轉與滾輪縮放。
  - 角色以面向相機的 3D Billboard Quad 繪製（貼上離屏紙娃娃貼圖），於 Vertex Shader 施加往攝影機方向的固定 **Depth Offset** 防止切入斜坡或牆面，並乘上角色腳下 `GND` 格子的陰影強度。
  - 滑鼠左鍵點擊地面射線交點轉 `GAT` 座標，離線測試場景以本地 A* 驅動移動。線上模式送出移動請求，依 rAthena 回覆更新權威格位並在 client 插值，遇到拒絕或校正時收斂到伺服器狀態。
- **遊戲內輕量 HUD**：以 `Clay` + `SDL3_ttf` 於畫面角落繪製 FPS、地圖與格子座標、簡易切換地圖／裝備選單。

---

### 4.6 rAthena 接入與責任分工

第一個待驗證基準為本機 rAthena `1c33058`、`PACKETVER=20260219`（Main），2026-12-04 由使用者決定（原本寫的是 `e4bde2b`、`20211103` RE）。選擇理由與其他選項見 [版本矩陣](version-matrix.md) §7。連線用的是自研 client，協定自己實作，不需要官方 exe。實測紀錄應包含有效的伺服器建置設定、混淆設定、規則模式與測試地圖。協定及功能驗收見 [rAthena 網路協定](../research/servers/rathena/network-protocol.md) 與 [版本矩陣](version-matrix.md)。

- **協定層**處理登入、選角、進圖和跨 map-server 交接。集中處理版本相依封包欄位、TCP 拆包和併包、固定與變動長度、逾時、中斷與重連。先以無畫面的自研程式完成端到端驗證。
- **rAthena** 負責帳號、角色、地圖進出、權威移動、戰鬥、物品、NPC 腳本與持久化。Client 負責輸入、呈現、動畫與插值。封包層把收到的狀態轉成 client 事件，渲染與紙娃娃只讀取結構化角色狀態。
- **地圖與資料契約**需讓伺服器地圖 ID、可走格和 client 場景一致，並以職業／裝備／外觀 ID 和語系映射對照。開發環境採同一份固定測試設定，先驗證一張原創測試地圖及一套角色。

---

## 5. 里程碑與驗收標準

| 里程碑 | 交付與驗收 |
| --- | --- |
| **M1A 資源讀取** | CLI 能打開本機 `0x300`、讀取第一個角色所需的檔案並驗證解壓結果。以自製 fixture 驗證路徑正規化、無效長度及讀取邊界。全部本機 GRF 的掛載驗收包括兩個 `0x102` 封存檔及可重現的覆蓋順序。 |
| **M1B rAthena 連線** | 與 M1A 並行。無畫面 client 可登入、列出角色、選角並收到 map 初始狀態。驗證連線中斷後可重新登入，記錄 rAthena commit、有效封包設定和結果。 |
| **M2 最小紙娃娃 Studio** | 一組身體、頭、頭飾與調色盤可站立、行走、八方向切換及逐幀查看。逐方向核對錨點、鏡像、層順與染色。以固定輸入驗證輸出的繪製指令可供兩個執行檔共用。 |
| **M3 即時 2.5D 場景** | 一張原創測試地圖包含坡面和遮擋物。驗證鏡頭旋轉、點地射線轉格位、八方向紙娃娃、深度遮擋和伺服器位置校正。 |
| **M4 多人同步** | 兩個自研 client 同時登入同一個 rAthena，驗證角色出現與離開視野、移動、停止、換裝、換圖與重連。 |
| **M5 可玩流程** | NPC 對話、打一隻怪、撿取、裝備並重登入確認存檔。驗證遊戲 UI、繁中輸入、伺服器事件與動作時序。 |
| **後續擴充** | 增加完整裝備與動作、資源搜尋、RSM 版本、水面、特效、音效及測試平台。Windows／macOS／Linux 分別量測冷暖索引時間與指定場景的幀時間，再訂門檻。 |

里程碑以實際驗收結果為準。目前 `ro_core` 已在 macOS、Windows 與 Linux 容器通過 GRF 載入與覆蓋、SPR／ACT／PAL、紙娃娃合成與外觀映射、RSW／GND／GAT 場景載入、RSM／RSM2 動畫取樣與網格，以及 BMP／TGA 解碼的核心測試。外觀映射仍需擴大職業、髮型與裝備 ID 覆蓋。場景及紙娃娃已能在 `ro_studio`、`ro_client` 第一版看到畫面，正確與否仍需和官方 client 對照。GUI 只在 Windows 建置過。
