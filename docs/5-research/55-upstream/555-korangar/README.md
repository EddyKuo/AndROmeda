# Korangar 研究筆記（索引＋總覽）

> 來源：`upstream/korangar/`（GitHub `vE5li/korangar` 的唯讀 clone，HEAD `639eaab`，2026-10-22，commit：`Prevent entities from receiving shadows of entities`）。
> 本資料夾所有路徑，除非特別標示，皆相對於 `upstream/korangar/` repo 根目錄。
> 撰寫原則：只寫在 repo 裡實際看到的程式碼與量測結果；推論會明確標示。

## 一句話定位

Korangar 是由 Lucas Pütz (`vE5li`) 以 **Rust（Nightly）** 從零打造的新一代 Ragnarok Online（RO）client。它的目標不是像素級還原官方舊 client，而是用現代繪圖技術（**wgpu + Slang + Forward+ + WBOIT + SDSM 即時陰影 + Slug GPU 向量字型**）與全新重設計的反應式 UI（`korangar-interface` + `rust-state`）重新詮釋 RO，並將檔案格式與封包拆成獨立可重用的 `ragnarok-*` crate。

## 文件索引

| 檔案 | 內容 |
|---|---|
| [README.md](README.md) | 本頁：專案定位、規模速覽、技術堆疊與快速摘要 |
| [analysis.md](analysis.md) | 完整技術分析：Workspace 拆分、多執行緒架構、檔案格式與 VFS、封包協定、Forward+ 繪圖管線、遊戲功能／特效／空間音效／UI |
| [skill-effects-audio.md](skill-effects-audio.md) | 技能封包覆蓋、STR 載入和空間音效，與本專案及 rustnarok-client 的定位比較 |
| [client-facing-notes.md](client-facing-notes.md) | **重點**：與 `rustnarok-client` 及本專案（`ro_core`／`ro_client`）的對照，以及具體可參考與應避開之處 |

## 專案規模速覽（實際量測）

| 項目 | 數值 | 來源 |
|---|---|---|
| 授權 | MIT | `LICENSE.md` |
| Rust 工具鏈 | Edition 2024，鎖定 `nightly-2026-02-01`（含 16 個 `#![feature(...)]`） | `Cargo.toml:2`、`rust-toolchain.toml:2`、`upstream/korangar/src/lib.rs:2-17` |
| 外部編譯器需求 | `slangc >= 2025.18.2`（編譯 shader 為 SPIR-V 1.3） | `upstream/korangar/build.rs:294-344` |
| Workspace 結構 | 13 個 workspace member（含 4 個獨立 `ragnarok-*` crate），共 18 份 `Cargo.toml` | `Cargo.toml:3` |
| Rust 程式碼規模 | **364 個 `.rs` 檔 / 71,819 行** | 實測統計 |
| Shader 規模 | **61 個 `.slang` 檔 / 5,217 行**（13 個 modules + 48 個 passes） | `upstream/korangar/shaders/` |
| 封包定義 | **170 個 `#[header]` opcode**（42 `ClientPacket` + 128 `ServerPacket`） | `ragnarok-packets/src/lib.rs` |
| 支援 PACKETVER | 僅單一版本 **`20220406`**（需伺服器關閉封包混淆） | `korangar-networking/src/packet_versions/mod.rs:5-7` |
| 狀態 | 早期開發階段：核心繪圖引擎極為先進，但遊戲系統、裝備外觀、技能特效覆蓋率仍低 | `README.md`、程式碼實測 |

## 技術堆疊

- **繪圖與視窗**：`wgpu = "29"`（Vulkan / DX12 / Metal / GL，支援 Bindless 與 MultiDrawIndirect）、`winit = "0.30"`、`cgmath = "0.18"`、`block_compression = "0.9"`（BC7）、`ddsfile = "0.6"`。
- **Shader**：Slang 編譯為 SPIR-V 1.3，於建置期打包進內嵌 `shaders.7z`（`upstream/korangar/build.rs:73-225`）。
- **文字與 UI**：自製反應式 UI 框架 `korangar-interface` + `rust-state`、`cosmic-text = "0.18"` 排版 + `ttf-parser = "0.25"` 抽曲線交給 **Slug** GPU 向量字型 shader 繪製。
- **音效與影片**：自改 Kira 架構的 `korangar-audio`（`cpal = "0.17"` + `symphonia = "0.5"` + `resampler` + `rtrb` 無鎖環形緩衝，支援 3D 空間音效與 KD-tree 環境音）；影片透過 `--sync-cache` 離線以 `ffmpeg` 將 `.bik` 轉 AV1 `.ivf`，執行期由 `korangar-video`（`rav1d`）解碼。
- **Lua 與檔案**：`mlua = "0.11"`（內建 Lua 5.1）+ `lunify = "1"`（將 kRO 32-bit `.lub` bytecode 統一升級為 64-bit Lua 5.1 並快取於 `lua_files.7z`）、`flate2`（`zlib-rs`）、`sevenz-rust2`、`encoding_rs`（預設 EUC-KR）。
- **非同步與並行**：主執行緒跑 `winit`、全域 `rayon`（4 執行緒）、獨立 `GraphicsEngine` rayon 池（4 執行緒，Windows AMD 降為 1）、獨立 `AsyncLoader`（1 執行緒）、獨立 `tokio` 單執行緒 `LocalSet` 處理網路。
