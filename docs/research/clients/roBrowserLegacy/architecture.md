# 架構：啟動流程、模組關係、執行環境

## 1. 目錄地圖（`src/`）

| 目錄 | 角色 | 先讀 |
|---|---|---|
| `src/App/` | 各 application 進入點：`Online.js`（遊戲）、`MapViewer.js`、`GrfViewer.js`、`ModelViewer.js`、`StrViewer.js`、`EffectViewer.js`、`GrannyModelViewer.js`、`PreLoader.js` | — |
| `src/Core/` | ROConfig、VFS（Client／FileManager／FileSystem）、Web Worker、記憶體快取、Lua loader、AI | `src/Core/AGENTS.md` |
| `src/Network/` | 封包、opcode、PACKETVER、socket | `src/Network/AGENTS.md` |
| `src/Engine/` | Login／Char／Map engine、遊戲邏輯 handler、Replay | `src/Engine/AGENTS.md` |
| `src/Renderer/` | WebGL、地圖、Entity、效果、GR2 | `src/Renderer/AGENTS.md` |
| `src/Loaders/` | 二進位格式 parser 與 WASM 熱路徑 | `src/Loaders/AGENTS.md` |
| `src/UI/` | GUIComponent（Shadow DOM）元件樹 | `src/UI/AGENTS.md` |
| `src/DB/` | 資料表、常數、Lua 驅動的表 | `src/DB/AGENTS.md` |
| `src/Controls/`、`src/Audio/`、`src/Preferences/`、`src/Plugins/`、`src/Utils/` | 輸入、音效、偏好設定、外掛、共用工具 | 各自 AGENTS.md |
| `src/Vendors/` | 凍結的第三方程式（wasmoon、rijndael 等），**禁止修改** | — |

根目錄另有：`applications/`（API、範例頁、PWA、Electron、工具）、`custom/`（覆寫 `src/` 模組的機制）、`vite/`（Vite plugin）、`tests/`、`aliases.json`（路徑別名的單一來源）。

## 2. 啟動流程（Online）

```
HTML（demo.html / pwa/index.html / dist index.html）
  └─ applications/api/api.js：ROBrowser 物件（TYPE: POPUP/FRAME/INLINE；APP: 1~7）
       └─ 合併 Config.js(ROConfigBase) + Config.local.js(ROConfigLocal) → ROConfig
            └─ src/main.js：若 window.ROConfig 已存在就 launch，否則等 postMessage（API/iframe 模式）
                 └─ App/Online.js：Plugins.init() → GameEngine.init()
```

- `src/main.js` 的 `launch()` 依 `config.application` 動態 import 對應 viewer；Online 是靜態 import。收到 postMessage 時只接受 `window.parent` 或 `window.opener` 來源。
- `src/App/Online.js` 會設 `window.onbeforeunload` 提示「Are you sure to exit roBrowser ?」。

### GameEngine.init（`src/Engine/GameEngine.js`）

以 `Utils/Queue.js` 串接步驟：

1. `ConsoleManager.init()/toggle()`（依 `development`／`enableConsole`／`disableConsole` 決定是否靜音 console）。
2. `Thread.init()`，等 Worker 回 `THREAD_READY`。
3. `Renderer.init()` 建立 WebGL2 context。
4. `loadFiles()`：
   - 顯示 `Intro`（讓使用者拖放 client 資料夾）或 `skipIntro` 時直接 `Client.init([])`。
   - 若沒有 `remoteClient`、沒有檔案、也不是 Electron → `alert('No client to initialize roBrowser')`。
   - 背景圖 `bgi_temp.bmp`、`Thread.send('CLIENT_FILES_ALIAS', DB.mapalias)`、載入伺服器清單（`servers` 陣列或 `data/clientinfo.xml`）、初始化游標與捲軸。
5. `GameEngine.reload()`：播 `BGM/01.mp3`，顯示 `WinList`（伺服器清單）；只有一台且 `skipServerList` 時直接進 `LoginEngine.init`。
6. 換伺服器時若 address／port／packetver 不同，會清 UI、斷線、`DB.isLoaded=false` 並重跑 `loadFiles`（`onLoginServerSelected`）。

之後流程：`LoginEngine` → `CharEngine` → `MapEngine`，詳見 [engine.md](engine.md)。

## 3. 虛擬檔案系統（VFS）與 Web Worker

```
主執行緒                                   Worker（src/Core/ThreadEventHandler.js）
Client.loadFile(name) ──Thread.send('LOAD_FILE')──▶ FileManager.load(name)
   │ (Memory.exist? 有就直接回)                         ├─ FileManager.get：
   │                                                    │    1) Electron：fs 直接讀
   │                                                    │    2) FileSystem（使用者拖放/已存檔）
   │                                                    │    3) 依序在每個 GRF 找（路徑轉成反斜線、小寫）
   │                                                    │    4) 都沒有 → HTTP：remoteClient + path（或 /client/ + path）
   │                                                    └─ 依副檔名在 Worker 內解析：
   │                                                         rsw→World、gnd→Ground、gat→Altitude、
   │                                                         rsm/rsm2→Model、spr→Sprite.compile()、
   │                                                         act→Action.compile()、str→Str；
   │                                                         bmp/jpg/png/gif→Blob URL；txt/lua/lub/xml/csv→Uint8Array
◀──────── postMessage(result) ───────────────────────────
onFileLoaded：在主執行緒做 GPU 上傳
   spr → 每個 frame 建 texture（PAL 用 LUMINANCE，RGBA 用 RGBA）＋ 256×1 調色盤 texture
   pal → 256×1 RGBA texture
   bmp → Texture.load() 去洋紅色後 toDataURL
   str → 逐層載入貼圖
MemoryManager.set(name, data)
```

- Worker 訊息種類（`ThreadEventHandler.js`）：`SET_HOST`、`CLIENT_INIT`、`CLIENT_FILES_ALIAS`、`GET_FILE`、`LOAD_FILE`、`SEARCH_FILE`、`LOAD_MAP`。
- `LOAD_MAP` 在 Worker 內跑 `Loaders/MapLoader.js`，以 `MAP_PROGRESS`、`MAP_WORLD`、`MAP_GROUND`、`MAP_ALTITUDE`、`MAP_MODELS`、`MAP_ANIMATED_MODEL` 事件分段回傳（`src/Renderer/MapRenderer.js` 第 214–222 行掛 hook）。
- `Thread.js` 也支援 `delegate(source, origin)`：讓別的 frame 當 worker（跨視窗 postMessage）。
- `MemoryManager`：檔案 30 秒沒被用就清掉（`_rememberTime = 30 * 1000`），清理時一併 `gl.deleteTexture`（`src/Core/MemoryManager.js`）。
- `Client.invalidateDBFiles()`：以「世代號」讓換伺服器後的 `.lua/.lub/.txt/.csv/.xml/.bson/.otf` 舊回應作廢（`src/Core/Client.js`）。
- Remote Client 額外端點：
  - 搜尋：`POST remoteClient`，body `filter=<regex>`（`FileManager.search`）。
  - 批次：`POST remoteClient + 'batch'`，JSON `{files:[...]}`，回傳 base64（`FileManager.getBatchHTTP`，16 ms 內的請求合併）。
  - `.mp3/.wav` 不經 Worker 下載，直接回 URL 給 HTML5 Audio。
- 本機持久化：`src/Core/FileSystem.js` 使用的是舊版 Chrome 專屬的 `requestFileSystemSync`／`webkitRequestFileSystemSync`（`_available` 判斷在第 45 行），不是 IndexedDB。

## 4. 執行環境

| 環境 | 進入點 | 網路 transport | 檔案來源 |
|---|---|---|---|
| Browser | `applications/browser-examples/demo.html`、`api-*.html`；建置後 `dist/Web/index.html` | `src/Network/SocketHelpers/WebSocket.js` → wsProxy | 拖放本機檔、Remote Client HTTP |
| PWA | `applications/pwa/index.html` + `manifest.webmanifest`（`display: fullscreen`） | 同 Browser | 同 Browser |
| Electron | `applications/electron/main.js` + `preload.mjs` + `index.html` | `src/Network/SocketHelpers/NodeSocket.js` → preload 的 `net.connect` 直連 TCP | Worker 內可用 Node `fs`（`nodeIntegrationInWorker: true`）直接讀 GRF |
| Viewers | `src/App/*Viewer.js` | — | 同上 |

### Electron 細節（`applications/electron/main.js`）

- 註冊特權協定 `app://`，自己實作檔案伺服：設定 MIME、把 `from 'UI/...'` 這類別名 import 即時改寫成 `/src/UI/...`、模擬 Vite 的 `?raw` 與 `?url`（`.wasm` 轉成 data URI）。
- 防路徑穿越（不允許跳出 project root）。
- `custom/` 覆寫：凡是 `src/` 下有同名 `custom/` 檔，一律回傳 custom 版（連 `src/` 內的相對 import 也會被覆寫，這點跟 Vite 不同）。
- `--dev` 時載入 `http://localhost:3000/applications/electron/index.html` 並開 DevTools。
- 開啟 `ignore-gpu-blacklist`、`disable-frame-rate-limit`、`disable-gpu-vsync` 等 Chromium 開關。
- `preload.mjs` 只暴露 `window.electronAPI = { isElectron, createSocket(host, port) }`。
- 打包：`applications/electron/electron-builder.yml`，`asar: false`，輸出 `dist/Desktop`，三平台皆 `dir` target。

### PWA 細節

- `applications/pwa/index.html` 依序載入 `../api/api.js`、`Config.js`、可選的 `Config.local.js`，以 `deepMerge` 合併後 `new ROBrowser(ROConfig).start()`。
- builder 的 `--PWA` 會複製 `icon.png`、`manifest.webmanifest`，並用 `sharp` 由 `src/UI/Components/Intro/images/background.jpg` 產生 1920×1080 與 390×844 截圖。
- **repo 內找不到 Service Worker**（`grep serviceWorker` 無結果），但 docs/README.md 說 `build:pwa` 會產生 service worker——文件與實作不符。

## 5. 模組別名與 custom 覆寫

- `aliases.json` 的 `dirs`（App、Audio、Controls、Core、DB、Engine、Loaders、Network、Plugins、Preferences、Renderer、UI、Utils、Vendors）同時餵給 `vite.config.js`、`applications/tools/builder-web.mjs`、`applications/shared/importmap.js`（瀏覽器 import map，用同步 XHR 讀 `aliases.json`）、Electron 的別名改寫。
- `custom/` 目錄鏡像 `src/` 結構即可覆寫模組（`vite/custom-aliases.mjs`）；Vite 只覆寫「別名 import」，相對 import 仍載入原檔（`custom/README.md`）。

## 6. 全域變數（跨模組契約）

`ROConfig`、`ROBrowser`、`SEEK_CUR/SEEK_SET/SEEK_END`（BinaryReader 常數）、`window._OBJ_DRAG_`（約 20 個 UI 元件共用的拖放 payload）、`window.electronAPI`。REVIEW.md 規定不得新增 `window.*`，但上述既有全域不可零碎移除。
