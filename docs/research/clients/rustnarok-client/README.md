# rustnarok-client 研究筆記（索引＋總覽）

> 來源：`upstream/rustnarok-client/`（GitHub `kindraywind/rustnarok-client` 的唯讀 clone，HEAD `a44ffce`，2026-12-06，1,857 commits）。
> 本資料夾所有路徑，除非特別標示，皆相對於 `upstream/rustnarok-client/` repo 根目錄。
> 撰寫原則：只寫在 repo 裡實際看到的程式碼與量測結果；文件與實作不符之處明確標示。

## 一句話定位

`rustnarok-client` 是由 `kindraywind` 以 **Rust** 從零撰寫的跨平台（Windows／macOS／Linux）原生 Ragnarok Online（RO）client。它不走 Wine 或次世代重製路線，而是**高度還原官方 Renewal client 的操作、介面皮膚、渲染視覺與 2022–2026 年 rAthena 封包協定**，已達「日常遊戲可玩（beta）」的極高完成度，並內建給 AI／自動化回歸測試用的 Control Socket 與 MCP server。

## 文件索引

| 檔案 | 內容 |
|---|---|
| [README.md](README.md) | 本頁：專案定位、規模速覽、技術堆疊與 README／實作落差 |
| [analysis.md](analysis.md) | 完整技術分析：啟動與執行緒模型、VFS／GRF 0x300／RSM2／GR2／Lua、多 PACKETVER 網路層、wgpu 渲染與雙階段 Sprite 深度排序、60k LOC 技能特效引擎、音效與 87 模組 UI |
| [skill-effects-audio.md](skill-effects-audio.md) | 技能事件、效果時序、音效路徑與本機 GRF 的逐項對照，附修正與回歸驗證建議 |
| [mcp-debugging.md](mcp-debugging.md) | MCP 控制架構、20 個工具的能力分級、技能／音效／地形除錯方式及本專案可借鏡之處 |
| [client-facing-notes.md](client-facing-notes.md) | **重點**：與 `Korangar` 及本專案（`ro_core`／`ro_client`）的對照，以及對本專案技能特效、封包長度表、渲染與音效的具體借鏡 |

## 專案規模速覽（實際量測）

| 項目 | 數值 | 來源 |
|---|---|---|
| 授權 | `MIT OR Apache-2.0` | `Cargo.toml:5` |
| Rust 工具鏈 | Edition 2024，鎖定 `nightly-2026-02-01` | `Cargo.toml:4`、`rust-toolchain.toml:2` |
| Crate 結構 | 單一 Crate（`src/lib.rs` 無頭核心＋`src/main.rs` 主程式＋`src/bin/rustnarok-client-mcp.rs`＋15 支 `examples/` 工具） | `Cargo.toml` |
| Rust 程式碼規模 | **242 個 `.rs` 檔 / 182,279 行** | 實測統計 |
| 技能與世界特效 (`src/fx/`) | **85 個 `.rs` 檔 / 60,336 行**（外加 7,466 行 `.txt` 資料表） | `src/fx/` |
| UI 視窗系統 (`src/ui/`) | **87 個 `.rs` 檔 / 54,201 行**（約 160 種 `WindowId`） | `src/ui/`、`src/ui/escape.rs` |
| 網路與封包 (`src/net*`) | **640 個封包常數**（394 `ZC_*`、220 `CZ_*`、26 Login/Char）、**393 個 `ZC_*` 解碼分支**、361 種 `MapEvent` | `src/net.rs`、`src/net/decode.rs` |
| 封包長度表 | `20220406`（1,302 筆）＋`20250402`（1,309 筆）＋`extra`（256 筆，涵蓋至 2026）；自動由 rAthena C++ 標頭產出 | `src/net/packet_lengths*.txt`、`tools/packet-lengths/run.sh` |
| 單元測試 | **1,423 個 `#[test]`** | `src/` |
| 已知權宜註記 | 525 處 `ponytail:` 註解標示刻意簡化或估算處 | `src/` |

## 技術堆疊

- **繪圖與視窗**：`wgpu = "30"`（WGSL 內嵌 shader）、`winit = "0.30"`、`pollster = "1.0"`、`etagere = "0.3"`（動態 1024×1024 貼圖圖集）、`image = "0.25"`（BMP／JPEG／PNG／TGA）。**沒有使用 `glam`／`nalgebra`（手寫矩陣與向量運算）**，也沒有使用 `egui`／`iced`。
- **文字與剪貼簿**：`fontdue = "0.9.4"`（延遲載入韓文字型省記憶體）、`arboard = "3.4"`。
- **音效**：`cpal = "0.18"` + `symphonia = "0.6"`（僅開啟 `["mp3", "pcm", "wav"]`，**未開 `adpcm`**）＋自製 `i16` 軟體混音與線性重採樣器。
- **Lua 與檔案**：`mlua = "0.12"`（內建 Lua 5.1）+ `lunify = "2"`（`.lub` bytecode 跨 32/64-bit 轉換）、`flate2`、`encoding_rs`（完整支援所有 RO `langtype` 編碼）、`serde`／`serde_json`。
- **並行模型**：**不使用 `tokio`／`async-std`**，全以標準庫 `std::thread::spawn`＋`winit::EventLoopProxy<NetEvent>` 溝通。

## 文件與實作不符（程式碼進度領先 README）

檢視 `README.md:462-470` 的「Not done yet」清單與實際程式碼比對後，發現至少三項已在程式碼中實作：
1. **程式化技能特效**：README 寫還沒做光環、詠唱閃光、吟遊詩人／舞孃歌曲、地震術／崩裂術石柱、聖靈召喚／火球飛彈，實際上 `src/fx/prims/`（57 個模組）、`src/fx/world_fx/`（12 個模組）與 `src/fx/aura.rs` 皆已實作。
2. **RSM2 模型**：README 寫未支援，實際上 `src/model.rs:350-352, 428-440` 已實作 RSM 2.2／2.3（`.rsm2`）解析與影格時鐘，甚至 `src/gr2.rs`（含 Oodle0 解壓與 Bink 貼圖解碼）已支援 Granny 2（`.gr2`）。
3. **武器擊中音效**：README 寫未做，實際上 `src/tick.rs:86-101, 122-126` 已依武器類型與距離衰減播放擊中音效。
