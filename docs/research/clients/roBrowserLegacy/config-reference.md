# ROConfig 設定參考

## 1. 設定從哪來、怎麼合併

- `Config.js` → `window.ROConfigBase`（預設值；範本在 `applications/pwa/Config.js`，建置時 builder 產生 `dist/Web/Config.js`）。
- `Config.local.js` → `window.ROConfigLocal`（選用、gitignore；範本 `applications/pwa/Config.local.js.example`）。
- 頁面以 `deepMerge` 合併後，把 `type`／`application` 從字串（`'FRAME'`、`'ONLINE'`）轉成 `ROBrowser.TYPE`／`ROBrowser.APP` 常數，交給 `applications/api/api.js` 的 `ROBrowser`。
- 執行期由 `src/Core/Configs.js` 保存：`Configs.get(key)` 先查目前伺服器物件（`setServer`），再查全域。**所以下表大多數選項都可以寫在 `servers[i]` 內，變成「每台伺服器各自設定」。**

## 2. 頂層／應用程式

| key | 預設（Config.js） | 說明 |
|---|---|---|
| `type` | `'FRAME'` | `POPUP`(1)／`FRAME`(2)／`INLINE`(3)（`api.js`） |
| `application` | `'ONLINE'` | `ONLINE`1、`MAPVIEWER`2、`GRFVIEWER`3、`MODELVIEWER`4、`STRVIEWER`5、`GRANNYMODELVIEWER`6、`EFFECTVIEWER`7 |
| `target` | — | FRAME 模式的目標元素 |
| `width`／`height` | — | 只影響 POPUP |
| `development` | `true` | true：直接載 `src/` 模組且開 console；false：需編譯好的 `Online.js` |
| `enableConsole`／`disableConsole` | — ／`false` | 正式環境開 console／強制關 console |
| `version` | 頁面填入 git hash | 變更以強制瀏覽器更新快取 |
| `api` | — | viewer 在 API 模式時使用 |

## 3. 伺服器（`servers`）

`servers` 可為陣列，或字串路徑（預設 `'data/clientinfo.xml'`）。每台：

| key | 說明 |
|---|---|
| `display`、`desc` | 顯示名稱／說明 |
| `address`、`port` | login server |
| `version` | 送進 `CA.LOGIN` 的 `Version` 欄位（範本 25） |
| `langtype` | 語系／codepage（見 network.md §8；自訂 160–164、240–242） |
| `packetver` | 數字；或 `'executable'` 讓 client 從拖放的 exe 讀時間戳 |
| `renewal` | Renewal／Pre-renewal（影響 UI 版本與部分邏輯）；clientinfo.xml 可用自訂 `<renewal>` |
| `socketProxy` | wsProxy URL（範本 `wss://connect.robrowser.com`） |
| `remoteClient` | GRF HTTP 服務（預設 `https://grf.robrowser.com/`） |
| `grfList` | `'DATA.INI'`（預設）、陣列、或 RegExp |
| `packetKeys` | `false`／`true`／日期數字／三把 key 陣列（PacketCrypt） |
| `adminList` | GM 帳號 AID 清單 |
| `aura` | 光環等級設定，例 `{ defaultLv: 99 }` |
| `worldMapSettings` | `{ episode, add[], remove[] }` 世界地圖顯示的版本內容（episode 0–98） |
| `registrationweb` | 註冊網址 |

## 4. 流程與功能開關

| key | 預設 | 說明 |
|---|---|---|
| `skipIntro` | `false` | 跳過拖放檔案的 Intro |
| `skipServerList` | `true`（Config.js） | 只有一台時跳過伺服器清單 |
| `autoLogin` | `[]` | `[帳號, 密碼]` 自動登入一次 |
| `forceUseAddress` | — | char／map 一律用 `address`（NAT／容器必設） |
| `saveFiles` | `true` | 是否把拖放的 client 存進瀏覽器檔案系統（僅舊 Chrome FileSystem API 有效） |
| `transitionDuration` | `500` | 換圖淡入淡出毫秒 |
| `enableAchievements` | `false` | 成就 UI（且 PACKETVER ≥ 20150513） |
| `enableCashShop` | `false` | 商城 UI |
| `enableBank` | `false` | 銀行（需 PACKETVER ≥ 20130724，docs） |
| `enableMapName` | `false` | 地圖名稱橫幅（需 2019-06-19 後的 GRF，docs） |
| `enableRefineUI` | — | Renewal 精煉 UI（需 2016-10-12 後的 GRF，docs） |
| `enableDmgSuffix` | `false` | 傷害數字 K/M 後綴 |
| `enableCheckAttendance` | `false` | 簽到（PACKETVER ≥ 20180307） |
| `enableHomunAutoFeed` | `false` | 20170920 以前也啟用生命體自動餵食；另有 `homunAutoFeedPercent`、`homunAutoFeedTimeMs` |
| `loadLua` | `false` | 改從 `System/*.lub` 載入物品等資料（見 data-and-db.md） |
| `customItemInfo` | — | 自訂 iteminfo 檔清單，依序優先 |
| `clientVersionMode` | `'PacketVer'` | `PacketVer`／`PreRenewal`（舊式 UI 版本判斷） |
| `charBlockSize` | `0` | 強制角色清單 block 大小 |
| `BGMFileExtension` | `['mp3']` | 可用 BGM 副檔名 |
| `plugins` | `{}` | 外掛（見 support-subsystems.md） |
| `onReady` | `null` | API 回呼 |

## 5. 登入安全

| key | 說明 |
|---|---|
| `clientHash` | 固定 hash（hex），送 `CA.EXE_HASHCHECK` |
| `calculateHash` + `hashFiles` | 下載列出的檔案串接後 MD5（僅 `development: false`） |
| `loginMode: 'han'` + `rijndaelKey` + `rijndaelChain` | 以 Rijndael 加密密碼送 `CA.LOGIN_HAN` |
| `sec_HBT` | map 階段額外送 `CZ.HBT` 心跳 |

## 6. 畫面與效能

| key | 說明 |
|---|---|
| `quality` | 解析度百分比（預設 100） |
| `enableMipmap` | 地表／調色盤貼圖產生 mipmap |
| `spriteBatching` | 預設 true；false 關閉 instanced 合批 |
| `perfProbe` | 效能探針，遊戲內 `/perf` |
| `ThirdPersonCamera`、`FirstPersonCamera` | 非官方攝影機模式 |
| `CameraMaxZoomOut` | 最遠縮放，預設 5 |

## 7. 除錯

| key | 說明 |
|---|---|
| `packetDump` | 收送封包 hex dump |
| `debugAI` | AI 腳本除錯輸出 |
| `_serverEditMode` | Intro 內可編輯伺服器設定 |

## 8. 外部服務

| key | 說明 |
|---|---|
| `webserverAddress` | Electron 用的 emulator web-server（預設 `http://127.0.0.1:8888`），供 `/userconfig/*`、`/emblem/*`；瀏覽器版改走 Vite／反向代理 |
| `luaSearchPaths`、`luaRemoteBaseUrl` | Lua `require` 搜尋路徑與遠端後備 |
| `guild` | 公會視窗行為覆寫（與 `GUILD_CONFIG` 合併，`src/UI/Components/Guild/Guild.js` 第 429 行） |
| `restoreChatFocus` | ChatBox 焦點行為 |
| `disableKorean` | 影響 `detectEncodingByLangtype` |

## 9. 已不建議／文件與程式不一致

- docs/README.md 範例裡的 `packetKeys` 註解寫「not implemented??」，但 `PacketCrypt.js` 有實作（見 network.md §6）。
- `hashFiles` 在 Config.js 預設為 `[]`，docs 範例列 `api.html` 等四個檔。
- `GRANNYMODELVIEWER` 在 docs 寫「not implemented」，但 `src/App/GrannyModelViewer.js` 與 `granny-ro-js` 解碼已存在。
