# 建置、執行與測試

以 `package.json`、`vite.config.js`、`applications/tools/builder-web.mjs`、`wsproxy.js`、`Dockerfile*`、`docker-compose*.yaml` 的**實際內容**為準；與 `docs/README.md` 衝突處另行標註。

## 1. 前置需求

- Node.js ≥ 22（`package.json` `engines`；`.nvmrc` = `22`；CI 用 Node 24）。REVIEW.md 提醒 Node 25+ 內建 `localStorage` 可能和 jsdom 衝突，`vite.config.js` 的 test 設定加了 `execArgv: ['--no-experimental-webstorage']`。
- 支援 **WebGL2** 的瀏覽器（見 known-issues：文件寫 OpenGL ES 2.0 不正確）。
- 遊戲伺服器（rAthena／Hercules），**必須關閉 `packet_obfuscation`**（docs/README.md §3.4）。
- 官方 client 檔案（GRF、`DATA.INI`、`BGM/` 等），以本機拖放或 Remote Client 提供。

## 2. npm scripts（`package.json`）

| script | 實際指令 | 說明 |
|---|---|---|
| `live` / `dev` | `vite --open applications/browser-examples/demo.html` | 開發伺服器（port 3000）。**docs/README.md 寫開的是 `index.html`，實際是 `demo.html`** |
| `pwa` | `vite --open applications/pwa/index.html` | PWA 開發入口 |
| `tools` | `vite --open applications/tools/index.html` | 工具頁（含 `tools/tests/*.html` 各格式測試頁、`config/ConfigValidator.html`、`encode/Encoder.html`） |
| `serve` / `preview` | `vite preview` | 預覽（port 4173） |
| `build` | `node ./applications/tools/builder-web.mjs` | 無參數＝全部 build |
| `build:online` 等 | `npm run build -- -O` 等 | 見下表旗標 |
| `build:all` / `build:all:minify` | `--all` / `--all --m` | 全部 app；`--m` 用 terser（`ascii_only`） |
| `build:pwa` | `--O --T --PWA` | Online + Worker + PWA 檔 |
| `build:vite` | `vite build` | 直接 Vite build（input `index.html`，輸出 `dist/Web`） |
| `electron:dev` / `electron` | `electron applications/electron/main.js [--dev]` | Electron |
| `electron:build[:win/:linux/:mac]` | `electron-builder --config applications/electron/electron-builder.yml ...` | 輸出 `dist/Desktop` |
| `lint` / `lint:fix` / `lint:check` | `eslint src/**/*.js` | ESLint 10 |
| `format` / `format:check` | `prettier ... "src/**/*.js"` | Prettier 3 |
| `test` | `vitest run` | 單元測試 |
| `bench` | `vitest bench --run` | `tests/bench/**` |
| `wasm:build` | `node ./applications/tools/build-wasm.mjs` | 把 `src/Loaders/wasm/*.wat` 編成 base64 嵌入對應 `.js`（用 `wabt`） |
| `ci` | `lint && format:check` | — |

### builder 旗標（`applications/tools/builder-web.mjs` 的 `modules` 物件）

| 旗標 | 產物 | 進入點 |
|---|---|---|
| `O` | `Online.js` | `src/App/Online.js` |
| `T` | `ThreadEventHandler.js` | `src/Core/ThreadEventHandler.js` |
| `V` | `MapViewer.js` | `src/App/MapViewer.js` |
| `D` | `GrfViewer.js` | `src/App/GrfViewer.js` |
| `G` | `GrannyModelViewer.js` | `src/App/GrannyModelViewer.js` |
| `M` | `ModelViewer.js` | `src/App/ModelViewer.js` |
| `S` | `StrViewer.js` | `src/App/StrViewer.js` |
| `E` | `EffectViewer.js` | `src/App/EffectViewer.js` |
| `H` | `index.html`（有 viewer 旗標時改產生 App Launcher 頁＋`api.html`/`api.js`） | — |
| `PWA`（需 `--PWA`） | `index.html` 含 manifest＋PWA 檔 | — |

- 短旗標會被拆成單一字元（`-OH` = O + H），所以 `PWA` 只能用 `--PWA`。
- 每個 app 用 Vite build API 打成**單一 ES module 檔**（`codeSplitting: false`、`assetsInlineLimit: 1MB`），檔頭標註「Build with RONW Builder [MrUnzO]」。
- **與 package.json／docs 的落差**：
  - `build:grfviewer` 用 `-G`，但 builder 的 `G` 是 GrannyModelViewer，GrfViewer 是 `D`。
  - `build:ai` 用 `-A`，builder 沒有 `A` 模組，實際不會產出任何檔。
  - docs/README.md 提到的 `build:nw`（NW.js）在 package.json 不存在。
  - docs/README.md 寫旗標 `-G` = GrfViewer、`-PWA`，與 builder 實作不符。

## 3. 部署「Live」版

docs/README.md §4.1：`npm run build -- -O -H` 產生 `dist/Web/Online.js`、`ThreadEventHandler.js`、`index.html`，複製到網站根目錄。`Config.js`／`Config.local.js`（`window.ROConfigBase`／`window.ROConfigLocal`）在執行期以 deep merge 合併。

## 4. wsProxy

瀏覽器無法開 TCP，必須透過 WebSocket proxy。`src/Network/SocketHelpers/WebSocket.js` 連線 URL 規則：

- 有 `socketProxy`：`<socketProxy>/` + `host:port`（例：`ws://127.0.0.1:5999/127.0.0.1:6900`）。
- 沒有：直接 `ws://host:port/`。

repo 自帶的極簡實作 `wsproxy.js`（ESM，依賴 `ws`）：

- `-p/--port`（預設 5999 或 `PORT`），`-r/--redirect "src=dest,..."` 做目標改寫。
- 從 URL path 取出 `host:port` 後 `net.connect`，`setNoDelay(true)`，雙向轉送。
- **沒有任何目標白名單**——任何人可經它連任意 host:port。`DOCKER.md` 描述的 `WS_ALLOWED_TARGETS` 白名單是 Remote Client-JS 內建 proxy 的功能，不是這支檔案。

外部選項：`npm install wsproxy -g`（herenow/wsProxy）或 `roBrowserLegacy-wsProxy`。

## 5. Remote Client（GRF 資產 HTTP 服務）

- 官方推薦 PHP 版（`roBrowserLegacy-RemoteClient-PHP`），另有 JS、Rust 版。
- client 端行為：檔案找不到時 `GET remoteClient + 路徑`（逐段 `encodeURIComponent`）；未設 `remoteClient` 時退回同源 `/client/` 前綴（`src/Core/FileManager.js` `getHTTP`）。若回應 `content-type` 含 `text/html` 視為 404 頁。
- 預設 `remoteClient`：`applications/pwa/Config.js` 為 `https://grf.robrowser.com/`。
- docs/README.md §5 說只支援「未加密 0x200 GRF」——這是針對 Remote Client；client 內建 GRF reader 其實支援 0x200 與 0x300 及 DES 加密（見 loaders 文件）。

## 6. Vite dev server 與 emulator WebServer proxy（`vite.config.js`）

- port 3000；`/get`、`/emblem`、`/userconfig` proxy 到 `http://127.0.0.1:8888`（Docker 時 `http://rathena-web:8888`）。
- `RO_PROXY_TARGET=docker` 時另加 `/remote-client` → `http://remote-client-php:80`，並開 polling watch。
- `vite/csshotreload.plugin.js`：UI CSS 熱更新。
- Electron 不走 Vite proxy，改用 `webserverAddress`（預設 `http://127.0.0.1:8888`）。

## 7. Docker

| 檔案 | 用途 |
|---|---|
| `Dockerfile` | 三個 stage：`builder`（node:24 build）、`dev`（node:24 + 全域 wsproxy，EXPOSE 3000/5999）、`dist-server`（php:8.3-apache 於 8080 serve `dist/Web`，CORS `*`） |
| `docker-compose.yaml` | `ro-browser`（dev，8000）＋`serve-dist`（8080） |
| `docker-compose.AIO.yaml` | 一台機器跑 MariaDB + rAthena（builder/login 6900/char 6121/map 5121/web）＋Vite dev（3000）＋`node wsproxy.js -r` 改寫到容器名稱＋PHP Remote Client（8080）。PACKETVER 由 `BUILDER_CONFIGURE: '--enable-packetver=20250618'` 決定。需自行把 rAthena 原始碼放 `upstream/rathena/`、Remote Client 放 `roBrowserLegacy-RemoteClient-PHP/` |
| `Dockerfile.remoteclient` + `docker-compose.remoteclient.yaml` | 以 `roBrowserLegacy-RemoteClient-JS`（pin commit `b61971d...`）同時提供靜態 client、GRF HTTP、WS proxy；`slim`（GRF 執行期掛載）與 `full`（build 時以 BuildKit secret 抓 GRF 烘進映像，只能放私有 registry） |

DOCKER.md 的資產需求：`data.grf`、`rdata.grf`、`DATA.INI` 必要；`BGM/` 選用。非 localhost 部署要設 `forceUseAddress: true`。

## 8. 測試（Vitest）

- 設定在 `vite.config.js` 的 `test`：`jsdom`、`TZ=UTC`、`setupFiles: tests/setup.js`（`vitest-canvas-mock`＋localStorage mock）、`include: tests/**/*.test.js`、排除 `tests/bench/**`、coverage 用 v8。
- 規範（REVIEW.md）：只測 Loaders、Utils、DB 常數；**不准**用 Vitest 測 UI、render、網路流程；fixture 一律在記憶體中合成，不得提交官方資產。
- 現況：
  - `tests/db/`：44 個（常數 regression、技能效果序列如 `FireBallEffects`、`SoulStrikeEffect`、`MagnumBreakSequence`、`SkillTreeMerge`、`NavigationEra` 等）。
  - `tests/loaders/`：17 個（每種格式 + WASM/JS 一致性 `*.parity.test.js`）。
  - `tests/util/`：14 個（BinaryReader/Writer、CodepageManager、Executable、Inflate、PathFinding…）。
  - `tests/bench/`：5 個 benchmark。
- `docs/how-to/*.md` 提到的 `tests/network/`、`tests/ui/`、`tests/renderer/` **都不存在**。

## 9. CI（`.github/workflows/`）

`build.yml`（test → build → 檢查 `dist/Web/`）、`lint.yml`、`format.yml`（`continue-on-error`）、`analysis_codeql.yml`、`lintandformat.yml`（push master 後自動修正並 commit，即 HEAD 的「code-quality: auto lint + format」）、`pages.yml`（每個 branch build `--all -H` 部署 GitHub Pages demo，並寫入 demo 用 `Config.local.js`）、`pages-cleanup.yml`、`release.yml`（master/tag/每日 cron）、`benchmark.yml`、`devin_review_labeler*.yml`。

DOCKER.md 提到的 `docker.yml` **不在** workflows 目錄中。
