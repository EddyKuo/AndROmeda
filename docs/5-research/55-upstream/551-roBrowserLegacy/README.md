# roBrowserLegacy 研究筆記（索引＋總覽）

> 研究期間：2023-09 起閱讀渲染與檔案載入實作｜最近同步：`upstream/roBrowserLegacy/`（唯讀參考，HEAD `2f9a9d6`，commit 訊息為 `code-quality: auto lint + format`）
> 本資料夾所有路徑，除非特別標示，皆相對於 `upstream/roBrowserLegacy/` repo 根目錄。
> 撰寫原則：只寫在 repo 裡實際看到的內容；文件與程式碼不一致之處會明確標示「文件與實作不符」。

## 一句話定位

roBrowserLegacy 是 Vincent Thibault 原版 roBrowser 的社群延續版：用 ES Modules + Vite + WebGL2 重寫的 Ragnarok Online（RO）client，可在瀏覽器、PWA、Electron 執行。它**不附任何官方遊戲資源**，執行時要讀官方 client 的 GRF／`DATA.INI`／`BGM/`／`System/` 等檔案，並透過 wsProxy（WebSocket↔TCP）連到 rAthena 或 Hercules 伺服器。

## 文件索引

| 檔案 | 內容 |
|---|---|
| [architecture.md](architecture.md) | 啟動流程、模組關係、Web Worker／VFS、Browser／PWA／Electron 三種執行環境 |
| [build-run-test.md](build-run-test.md) | npm scripts、自製 builder、Vite、wsproxy.js、Docker（三種 compose）、Remote Client、CI、測試 |
| [network.md](network.md) | PACKETVER 判定、封包定義三件組、長度表、socket transport、PacketCrypt、與 rAthena／Hercules 相容性 |
| [engine.md](engine.md) | Game／Login／Char／Map Engine 流程、MapEngine 30 個子系統、Replay（`.rrf`） |
| [renderer.md](renderer.md) | WebGL2 render loop、地圖（Ground／Water／Models）、Entity 組合式 mixin、效果系統、GR2 |
| [loaders-and-file-formats.md](loaders-and-file-formats.md) | GRF、SPR、ACT、STR、GND、GAT、RSW、RSM／RSM2、TGA、GR2、Lua／WASM 的解析細節 |
| [ui.md](ui.md) | GUIComponent + Shadow DOM、101 個元件、依 PACKETVER 選 UI 版本 |
| [data-and-db.md](data-and-db.md) | `src/DB/` 結構、從 GRF 載入的官方資料表清單、Lua VM、編碼規則 |
| [support-subsystems.md](support-subsystems.md) | Controls（含 67 個聊天指令）、Audio、Preferences、Plugins、Utils |
| [config-reference.md](config-reference.md) | `ROConfig` 選項總表（含文件沒寫、但程式有讀的 key） |
| [known-issues-and-review.md](known-issues-and-review.md) | REVIEW.md 摘要、TODO 分布、文件與實作不符清單、限制 |
| [client-facing-notes.md](client-facing-notes.md) | **重點**：這個專案揭露了哪些「官方 RO client 怎麼運作」的知識，以及它還缺什麼 |

## 專案規模速覽（實際量測）

| 項目 | 數值 | 來源 |
|---|---|---|
| `src/` 檔案數 | 991 | `find src -type f` |
| `src/**/*.js` 總行數 | 約 46 萬行（含 `src/Vendors/` 與大型資料表） | `wc -l` |
| 封包類別定義 | 1193 個（ZC 714、CZ 371、AC 33、HC 27、CH 23、CA 18、SC 3、CS 1） | `src/Network/PacketStructure.js` |
| 已註冊入站 opcode | 935 個 | `src/Network/PacketRegister.js` |
| 出站封包版本區段 | 200 個日期區段（`0` 到 `20211103`） | `src/Network/PacketVersions.js` |
| 封包長度表 | 23 個年份檔（2003–2025） | `src/Network/Packets/` |
| UI 元件目錄 | 101 個 | `src/UI/Components/` |
| MapEngine 子系統 | 30 個 `.js` | `src/Engine/MapEngine/` |
| 效果表條目 | 640 個 effect ID | `src/DB/Effects/EffectTable.js` |
| Vitest 測試 | db 44、loaders 17、util 14 個檔，另 5 個 bench | `tests/` |

## 技術堆疊

- ES Modules（由 AMD／RequireJS 遷移而來）、Vite 8（dev server）、自製 builder `applications/tools/builder-web.mjs`（以 Vite build API 打包成單檔）。
- 繪圖：**WebGL2**（`#version 300 es` shader）。README 寫「OpenGL ES 2.0」，但 `src/Utils/WebGL.js` 只嘗試 `webgl2`／`experimental-webgl2`，拿不到就丟錯（詳見 known-issues）。
- Lua：Wasmoon（Lua 5.1 編成 WASM，`src/Vendors/wasmoon-lua5.1.js`）執行官方 `.lua`／`.lub`。
- GR2：`granny-ro-js`（npm 套件）解 Granny3D。
- Node.js ≥ 22（`.nvmrc` = 22；CI 用 Node 24）。

## 與本機其他 repo 的關係

- `Hercules`：封包長度表檔頭註明「based in a part of Hercules」，出站封包表註明 Based on Hercules `src/map/packets.h`（見 network.md）。
- `rathena`：`docker-compose.AIO.yaml` 直接把 rAthena 原始碼放 `upstream/rathena/` 一起編；client 會呼叫 rAthena web-server 的 `/emblem/*`、`/userconfig/*`（本機 `upstream/rathena/src/web/web.cpp` 第 487–498 行確實有這些路由）。
- `openkore`、`WARP`、`ragnarokresearchlab.github.io`：roBrowserLegacy 原始碼裡沒有直接引用。
