# 純 C++20 技術棧拍板與三階段實作規劃（無 ImGui、無 HTML／JS）

> 初稿：2024-06（C++20 技術棧定案）｜2026-12 補記第一版實作落差。目前實作主線採自研 client 直連 rAthena。本文保留資源、渲染與工具選型的研究，交付範圍與驗收以 [PRD v1.1](../../project/10-implementation-prd.md) 為準。

本篇記錄在明確篩選條件下（**使用現代 C++20、不使用 Dear ImGui、不碰 JavaScript／HTML／CSS**），依序實作「資源包解析 ➔ 2D 紙娃娃系統 ➔ 3D 場景複刻」的架構設計與框架選型。

---

## 1. 三階段無返工架構設計

RO 的資源層、2D 紙娃娃合成層與 3D 場景層在架構上可完全解耦，確保前兩階段寫的程式碼在進入 3D 階段時**零重寫**：

```
[階段 1：現代 VFS 資源層 (ro_core，純標準 C++20)]
  ├── mmap 零拷貝掛載 data.grf，僅解壓檔尾索引建立 HashMap
  ├── 入庫時一次性用 iconv 將韓文 CP949 路徑轉為標準 UTF-8（全小寫 + '/'）
  ├── 單檔按需切 std::span<const uint8_t>，多執行緒執行 DES 解密 + zlib 解壓
  └── 裝備／職業對照表（.lub）預先導出為乾淨的 JSON 供強型別載入
          │
          ▼
[階段 2：2D 紙娃娃合成器 (Paper-doll Composer)]
  ├── 解析 SPR / ACT / PAL，索引圖上傳 R8 貼圖（NEAREST）+ 256×1 PAL 貼圖
  ├── Fragment Shader 查調色盤染色；CPU 依 Anchor 公式與 8 方向 Z-Order 排序各部件
  └── ★ 繪製輸出至獨立的 Offscreen Render Target（離屏畫布貼圖）
          │
          ▼
[階段 3：3D 場景複刻 (RSW + GND + RSM1/RSM2 + GAT)]
  ├── 建立 vFov = 15° 長焦相機、GND Lightmap 地表與 RSM 3D 建築網格
  └── ★ 紙娃娃邏輯不需修改：在 3D 角色座標放 Billboard Quad（含 Depth Offset），直接貼上階段 2 的離屏貼圖（順帶消除頭飾與臉部的 3D Z-fighting）
```

> **關鍵前提**：為了讓階段 2 平滑接軌階段 3，底層圖形框架一開始就必須支援 **3D 管線、自訂 Shader 與 Offscreen Render Target**（不可選用純 2D 的 SFML）。

---

## 2. C++ UI 與渲染框架篩選

### 2.1 依條件排除的選項

| 框架 | 排除原因 |
| --- | --- |
| `Dear ImGui` / `Nuklear` / `raygui` | 工程師除錯面板風格，不符正式介面需求 |
| `Tauri` / Web 前端 (`React` / `Vite`) | 依賴 HTML / CSS / JavaScript |
| `RmlUi` | 雖為 C++ 庫，但介面需撰寫類 HTML/CSS 的 `.rml` / `.rcss` |
| `Qt QML` (`Qt Quick`) | QML 語法內嵌 JavaScript 引擎（`QJSEngine`） |

### 2.2 保留的兩套純 C++20 候選方案（並列比較）

| 面向 | 方案 A（首選推薦）：<br>**C++20 + Qt 6（`Qt Widgets` + `QRhiWidget`）** | 方案 B（純遊戲視窗備選）：<br>**C++20 + `SDL3` (`SDL_GPU`) + `Clay` + `SDL3_ttf`** |
| --- | --- | --- |
| **UI 寫法** | 100% 純 C++ 類別（`QMainWindow`、`QTreeView`、`QLineEdit`），**不使用 QML** | 100% 純 C/C++ struct 宣告式 Flexbox 排版（單一標頭檔 `clay.h`，零依賴） |
| **GPU 渲染後端** | Qt 6.7+ **`QRhiWidget`**（RHI 跨平台硬體抽象層）：寫一份 `#version 440` GLSL，由 CMake `qt_add_shaders` 自動編譯為 **macOS 原生 Metal**（Windows 走 D3D12 / Vulkan） | **`SDL_GPU`**（macOS 同樣原生走 Metal）或 OpenGL |
| **大量裝備搜尋與中文輸入** | **極快完成**：內建虛擬化樹狀檢視（輕鬆瀏覽數十萬筆 GRF 檔案）、即時過濾（`QSortFilterProxyModel`）與完整 macOS 繁中／韓文輸入法（IME） | **需自行實作**：`Clay` 僅負責計算版面座標，沒有內建文字輸入框元件，需自行串接 `SDL_StartTextInput` 處理游標與中文選字 |
| **UI 渲染整合成本** | 零額外成本：左右側欄放原生 C++ 清單元件，中央嵌入 `QRhiWidget` 專心畫紙娃娃與 3D 場景；需要全螢幕純遊戲畫面時可隱藏側欄 | `Clay` 官方僅附 2D `SDL_Renderer` 後端；若主畫面用 3D `SDL_GPU`，需自寫約 200 行程式碼將 `Clay_RenderCommandArray` 繪入 GPU Pass |
| **依賴安裝方式** | `brew install qt` + 本機既有 `clang++`、`cmake` | 純 CMake `FetchContent` 自動拉取，免裝外部大型 SDK |

---

## 3. 核心解耦原則（避免綁死特定 GUI 框架）

無論採用方案 A 或方案 B，專案目錄應拆分為兩層：

1. **`ro_core`（純標準 C++20 靜態庫，零 GUI 依賴，支援 Windows／macOS／Linux）**：
   - 僅使用標準庫（`std::span`、`std::string`、`std::filesystem::path`）、CMake `FetchContent` 引入的跨平台 `zlib`／`glm`／`nlohmann_json`，以及約 60 行的跨平台記憶體映射封裝（POSIX `mmap` + Win32 `MapViewOfFile`）與靜態 CP949→UTF-8 查表（避免 Windows 缺乏 `<iconv.h>` 與 `<sys/mman.h>`）。
   - 負責：GRF VFS 掛載、CP949 轉 UTF-8、`SPR/ACT/PAL` 解碼、紙娃娃 Anchor 與 Z-Order 矩陣計算、`GND/RSW/RSM/GAT` 幾何頂點生成。
   - **嚴禁在此層引入 `QString`、`QByteArray` 或 `SDL_*` 型別**。
2. **雙執行檔分工（最終拍板詳見 [10-implementation-prd.md](../../project/10-implementation-prd.md)）**：
   - **`ro_studio`（Qt 6 `Widgets` + `QRhiWidget`）**：桌面資源瀏覽器與 2D 紙娃娃試衣間（跨平台自動走 D3D11/12、Metal、Vulkan）。
   - **`ro_client`（`SDL3` + `SDL_GPU` + `Clay`）**：輕量原生 2.5D 遊戲客戶端（跨平台自動走 D3D12/Vulkan、Metal、Vulkan）。

---

## 4. 動工前檢查清單

本機已具備 `clang++`、`cmake`、`python3`；正式開寫程式碼前僅需確認：

- [ ] **準備實體 `data.grf` 路徑**：提供未加密的官方 `data.grf`（若有 `rdata.grf` 與 `System/*.lub` 一併提供）供階段 1 實測。
- [ ] **確認採方案 A 或方案 B**：若選方案 A，先執行 `brew install qt` 安裝 Qt 6.7+。
- [x] **建立 CMake 專案**：根目錄為本 repo 根目錄，實作放在對應的子目錄。
- [x] **`ro_studio`、`ro_client` 第一版**（2026-12-04）：和本文件原規劃不同的選擇見 [11-ro-core-progress.md](../../project/11-ro-core-progress.md)「待完成與交接順序」第 4 點。
