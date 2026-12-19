# rustnarok-client：對照比較與對本專案（`ro_core`／`ro_client`）的啟示

> 對照對象：`upstream/rustnarok-client/`（`a44ffce`）、`upstream/korangar/`（`639eaab`）與本專案 `ro_core`／`ro_client`（C++20 + SDL3 + OpenGL + Lua 5.1，目標 rAthena PACKETVER `20260219` Main）。

---

## 一、`rustnarok-client` vs `Korangar` 核心定位差異

這兩個 Rust RO client 走的是**完全互補的兩條路線**：

| 比較維度 | Korangar (`vE5li/korangar`) | rustnarok-client (`kindraywind/rustnarok-client`) |
|---|---|---|
| **設計哲學** | **現代重製（Next-Gen）**：拋棄舊 lightmap 與舊介面，追求即時光影、陰影與現代自研 UI | **原味高還原（Vanilla Faithful）**：忠實還原官方 RO 視覺、介面皮膚與 Renewal 玩法 |
| **工程架構** | 13 個 crate 的高度模組化 Workspace（`ragnarok-*` 可獨立重用） | 單一 182k LOC Crate（內分無頭 `lib.rs` 與 `main.rs`），建置耦合高但迭代極快 |
| **視覺與渲染** | 業界前沿：Forward+、WBOIT、SDSM/PCSS 陰影、Bindless、Slug GPU 向量字型 | 精準復刻：GND lightmap、雙階段 Sprite + `tilted_depth` 防 Z-fighting、GR2/RSM2 |
| **玩法與系統完成度** | **早期原型**：缺頭飾／武器外觀、缺組隊／公會／倉庫／交易／狀態／小地圖 | **日常可玩（Beta）**：87 個 UI 模組、393 個 `ZC_*` handler、涵蓋至 2026 封包 |
| **技能特效** | 極少（僅 2D STR，地面技僅 2 個） | **極強（60k LOC）**：5,972 行宣告表＋57 支原味 `CPrim`＋12 支三／四轉 3D 特效 |
| **音效引擎** | **較佳**：`korangar-audio`（無鎖 `rtrb`＋KD-tree 3D 環境音） | **有缺陷**：`symphonia` 漏開 `adpcm`、`cpal` 只接受 F32、callback 鎖 `Mutex` |
| **自動化測試** | 偏向即時開發者檢視視窗（Profiler／Inspectors） | **1,423 個單元測試＋Control Socket + MCP Server**（可做自動化截圖比對） |

---

## 二、對本專案（`ro_core`／`ro_client`）最具價值的六大借鏡

`rustnarok-client` 是目前開源界**與本專案目標最接近的對照組**（同樣對接 rAthena、同樣涵蓋現代 Renewal 與 2026 封包、同樣走原味外觀路線）：

1. **補齊技能特效與音效覆蓋率（直接對應本專案目前痛點）**
   - 本專案目前從 `roBrowserLegacy` 轉出的 `appearance_db.json` 覆蓋率偏低（1,605 個技能中僅 42.5% 有動畫、36.6% 有 WAV，且 `roBrowserLegacy` 有 103 個技能只有音效沒動畫、95 個技能指向不存在的 Effect ID）。
   - `rustnarok-client` 的 **`src/fx/effects.txt`（5,972 行）** 與 **`src/fx/world_str.txt`（1,317 行）** 整理了遠比 `roBrowserLegacy` 更完整的技能→特效／音效／地面單位對照，搭配 `src/fx/prims/`（57 支一二轉硬編碼特效）與 `src/fx/world_fx/`（三／四轉 3D 特效，分 7 個繪製層級），是日後擴充 `ro_client` 特效表與程式化特效的第一手參考。

2. **從 rAthena C++ 標頭自動產生封包長度表（`tools/packet-lengths/run.sh`）**
   - 直接編譯 rAthena 原始碼的 `packets.hpp`／`clif_packetdb.hpp` 產出精確長度表，讓單一 client 可同時對接 2022–2026 多個 PACKETVER，且遇到未實作的 `ZC_*` 封包時能安全跳過不斷線。
   - 本專案目前鎖定 `20260219`，若日後要支援更多伺服器版本或避免未知封包造成斷線，這套自動產生流程非常值得移植。
   - 另可逐項核對 `upstream/rustnarok-client/src/net.rs:24-34` 列出的 2023–2025 版本差異（`0x0BE9`/`0x0BEA` 擴充表情、`0x0BF5` 全部卸下含時裝、`0x0C22` 倉庫移至最愛、20250402 以物易物格式）是否都已納入本專案 [421-client-coverage.md](../../../4-status/42-coverage/421-client-coverage.md)。

3. **多層角色 Sprite 防 Z-fighting 做法（`src/world.rs:476-495`）**
   - 將 Sprite 分成 `alpha >= 159/255`（實心寫深度）與 `< 159/255`（半透明不寫深度）兩個 pass，並在 fragment shader 透過 `tilted_depth` 寫入 `@builtin(frag_depth)` 加上圖層 `nudge`，比單純靠 draw order 更能根治頭飾／披肩／武器在各種鏡頭角度下的穿插問題。

4. **GRF `0x300` 與緊湊 VFS 索引（`src/grf.rs:42-76, 150-159`）**
   - 本專案 `ro_core/src/grf.cpp` 若要支援更新版 64-bit GRF `0x300`（Event Horizon），或想降低大型 GRF 的索引記憶體佔用，可參考其「單一字串緩衝＋排序 `Entry` 二分搜尋」結構。

5. **直接執行官方 32-bit `.lub` bytecode 的思路（`src/lua.rs:309-313`）**
   - 兩邊（`korangar` 與 `rustnarok-client`）都採用 `lunify` 把 kRO 32-bit `.lub` 轉換成 64-bit Lua 5.1 bytecode 直接執行，省去離線反編譯工具鏈維護成本。

6. **Control Socket + MCP 自動化視覺回歸測試（`src/control.rs`、`src/bin/rustnarok-client-mcp.rs`）**
   - 本專案已有 `--trace`、`--effect-test`、`--ui-test`、`--screenshot-frame` 等 CLI 測試能力；若未來想讓自動化測試不必每次重啟程式，可參考 `rustnarok-client` 的本機控制 socket 設計（支援暫停／步進時鐘、等待封包、查詢 UI 狀態與截圖）。

---

## 三、本專案做得更好或應避免踩的坑

1. **音效解碼（本專案 `SDL_LoadWAV_IO` 佔優）**：`rustnarok-client` 的 `symphonia` 未啟用 `adpcm`，導致 ADPCM WAV 靜默失敗；而且 `cpal` 寫死要求 `F32` 輸出格式並在音訊回呼中鎖 `Mutex`。本專案使用 SDL3 `SDL_LoadWAV_IO`（原生支援 PCM 與 MS/IMA-ADPCM）＋`SDL_AudioStream` 由 SDL 處理格式轉換，架構上更穩健（但仍應補上讀檔／解碼失敗的 log 以便排查）。
2. **主執行緒同步載入**：`rustnarok-client` 啟動時同步跑所有 Lua、進圖與遇到新角色時同步載入貼圖／RSM／WAV，人多時容易掉幀；若要改善流暢度，這部分反而該參考 `Korangar` 的背景 `AsyncLoader`。
3. **封包混淆**：`Korangar` 與 `rustnarok-client` 兩者皆未實作 rAthena 封包混淆（都要求伺服器關閉）；若未來需連一般公開服，兩邊都無法直接照抄。
4. **單一巨型 Crate 耦合**：`rustnarok-client` 把 182k LOC 塞進同一個 crate（`main.rs` 7.8k 行、`effects.rs` 12k 行），編譯與重構成本高；本專案維持 `ro_core` 與 `ro_client` 分離（類似 Korangar 的 `ragnarok-*` 分層）是更好的長期架構。
