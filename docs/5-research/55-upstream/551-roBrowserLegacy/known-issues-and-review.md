# 已知問題、REVIEW 規範、TODO 與限制

## 1. REVIEW.md 摘要（專案自己的 code review 規則）

### 嚴重度分級

- 🔴 **直接擋 PR**：改 `src/DB/` 數字 ID（CI 會擋）；改 `PacketStructure.js`／`PacketVersions.js`／`PacketLength.js` 而沒限定 PACKETVER 範圍；binary parser 的 offset／endianness 錯誤；提交官方資產。
- 🟡 **要求修改**：alias 只改一邊（`vite.config.js` vs `builder-web.mjs`）；把 Entity mixin 改成繼承；新增 `window.*`／`self.*`；修改 `src/Vendors/`；在 Shadow DOM 用 jQuery `.show()/.hide()` 或 `closest('body')`；新模組沒登記到對應 AGENTS.md。
- 🟠 Bug Catcher 標「Investigate」一定要留言說明。
- 🟢 建議：碰到的檔案順手現代化（`var`→`const`、constructor function→class 等，但 `Entity.js` mixin 除外）；只有 Loaders／Utils／DB 常數該有 Vitest。

### 其他規範

- **DB／Lua 並行**：`DB.lazyInit` 由 `DB.startedLazyInit` 閘門保證不並行，不要再提「載入中切換伺服器」之類的假問題（詳列只有哪些改動才需要關注）。
- **Factory 整併**：保留元件名稱、Preferences key、`versionInfo`、不加新行為、舊 bug 1:1 搬移並加 TODO。
- **WASM + JS fallback**：`.wat` 改了必須重產 base64；兩者要逐位元一致；WASM 不可用時 fallback 必須能動；不得用未驗證的 SIMD。
- **不要 review**：`dist/`、`src/Vendors/`、lock 檔、Electron 的 `window.electronAPI`、一般 prose 文件、`window._OBJ_DRAG_`、render 路徑的模組層級暫存 buffer。
- AGENTS.md 規定：**保留所有 `// TODO`**，「缺功能比捏造的功能好」。

## 2. TODO 分布（排除 `src/Vendors/`，共 76 處、38 個檔）

| 檔案 | 數量 | 內容摘要 |
|---|---|---|
| `src/Network/PacketStructure.js` | 19 | 多數是「64-bit 欄位先寫 0（UINT64 未處理）」、range 型別待確認、`masterName` 應由 char_id 轉名稱 |
| `src/DB/Bootstrap/DBLoadPlan.js` | 7 | 依 PACKETVER 載入、`RecommendedQuests.lub`、`skillnametable.txt`、`skilltreeview.txt`、`leveluseskillspamount.txt`、`tipoftheday.txt`、`GuildTip.txt` |
| `src/Engine/MapEngine/NPC.js` | 3 | 擴充 cutin、是否要用 NPC ID、NPC 音效 3D 定位 |
| `src/Engine/MapEngine/Entity.js` | 3 | lucky miss、其他狀態、詠唱時快捷列進度條 |
| `src/Core/Mobile.js` | 3 | 手機鍵盤 resize、body overflow、RWD |
| `src/Engine/CharEngine.js` | 2 | captcha／改名／換欄位／PIN 補完；rAthena 說某按鈕 ≥ 20180124 移除 |
| `src/Renderer/Effects/Damage.js`、`Sky.js` | 2＋1 | 應改用粒子類別管理 |
| `src/Renderer/Entity/EntityRender.js` | 2 | 走路／ASPD 的 delay 機制待研究；doridori 是否只限 IDLE/SIT |
| `src/Controls/EntityControl.js` | 2 | PVP/WOE mapflag 檢查、未完成段落 |
| 其他 | 各 1 | `MapRenderer`（切圖時應中止舊載入、某功能 PACKETVER 未知）、`EffectManager`、`EntityAura`（其他光環等級）、`EntityDropEffect`（dropEffectMode 0 要從 lua 取 EffectID）、`EntityDisplay`（名稱顏色表不全）、`EntityState`（SKE 狀態效果暫停用）、`Executable.js`（exe 判斷）、`ChatRoom`（換房主）、`Guild`（castle list）、`Trade`（給物品）、`Store`、`Item`、`Main`、`Roulette`、`InventoryCommon`、`StatusInfo`（缺 icon）、`SkillUnitConst`（UNT_TRAP）、`ActorResourcePaths`（Warp STR）、`EffectTable`（音效與完整清單）、`WeatherEffect` |

## 3. 文件與實作不一致清單（本次 review 發現）

| # | 文件說法 | 實際程式 | 位置 |
|---|---|---|---|
| 1 | 需要 OpenGL ES 2.0／WebGL（README、AGENTS、docs/README、troubleshooting） | **只接受 WebGL2**，shader 全是 `#version 300 es` | `src/Utils/WebGL.js` 第 45–66 行 |
| 2 | `npm run live` 開 `applications/browser-examples/index.html` | 開 `demo.html`（該目錄沒有 index.html） | `package.json` |
| 3 | `-G` = GrfViewer、`build:nw`、`-PWA` | builder 的 `G` 是 GrannyModelViewer、GrfViewer 是 `D`；`build:grfviewer` 因此其實建出 GrannyModelViewer；`build:ai`（`-A`）不產生任何檔；沒有 `build:nw`；PWA 只能用 `--PWA` | `applications/tools/builder-web.mjs`、`package.json` |
| 4 | `build:pwa` 含 service worker | 找不到任何 Service Worker | `applications/` 全域搜尋 |
| 5 | 不支援 `packet_obfuscation` | 有 `PacketCrypt.js`（預設關閉，key 表到 20180314） | `src/Network/PacketCrypt.js` |
| 6 | Remote Client 只支援未加密 0x200 GRF | client 內建 reader 支援 0x200／0x300 與 DES 混合／header 加密（Remote Client 本身限制另計） | `src/Loaders/GameFile.js` |
| 7 | `src/Engine/State/VisitedMaps.js` | 不存在 | `src/Engine/AGENTS.md` |
| 8 | MapEngine 29 檔、UI 100 個元件 | 30 檔（多 `StatusEffects.js`）、101 個目錄 | — |
| 9 | Replay 是 `.rrec` | 實作與 UI 都是官方 `.rrf` | `src/Engine/Replay/`、`WinLoginCommon.js` |
| 10 | `FileSystem.js` 用 IndexedDB | 用已棄用、Chrome 專屬的 `requestFileSystemSync` | `src/Core/FileSystem.js` 第 45 行 |
| 11 | how-to 要求在 `tests/network/`、`tests/ui/`、`tests/renderer/` 加測試 | 這些目錄不存在；REVIEW.md 也禁止測 UI／網路／render | `docs/how-to/*.md` |
| 12 | troubleshooting：DBManager 11 個 TODO、Entity 5 個 | 目前分別 0、3 | `docs/how-to/troubleshooting-and-diagnostics.md` |
| 13 | DOCKER.md：`docker.yml` 會在 tag 時發佈映像；`WS_ALLOWED_TARGETS` | workflows 中沒有 `docker.yml`；白名單依賴 Remote Client-JS 上游 PR #14（DOCKER.md 自述尚未合併） | `.github/workflows/` |
| 14 | REVIEW.md 引用 `docs/Architecture.md` | 檔案不存在 | — |
| 15 | docs/README §9.3 叫你參考「Add game assets」裡的 AI require 替換步驟 | §5 只寫 `TODO: improve this flow`，沒有該步驟 | `docs/README.md` |
| 16 | `GRANNYMODELVIEWER (not implemented)` | `src/App/GrannyModelViewer.js`＋`granny-ro-js` 已實作 | `docs/README.md` §7.2 |
| 17 | how-to 效果要實作 `update()`／`render()` | Renderer AGENTS 寫 `init/free/beforeRender/afterRender` + `render(gl, tick)` | `docs/how-to/renderer-effects.md` |

## 4. 功能限制與未完成處

- **新版本功能缺口大**：官方說法是日期越新缺越多，建議 2015 年以前（docs/README.md §3.3）。
- `ZC.UI_OPEN` 只實作簽到、附魔等級、附魔；銀行／造型師／captcha／巨集／提示框／新任務／換材料 UI 未接。
- Char server：captcha、改名、換欄位未實作（`CharEngine.js` 第 823 行起）。
- 64-bit 欄位（UINT64）在多個出站封包仍寫 0。
- GRF 只支援 0x200／0x300；自訂加密（非標準 DES）不支援。
- STR 只支援 0x94（不能直接讀 `.ezv`）。
- 本機 client 持久化只在支援舊 FileSystem API 的瀏覽器有效。
- wsproxy.js 無目標白名單，公開部署有被當跳板的風險。
- `src/Utils/Executable.js` 只用副檔名＋大小（3–7 MB）判斷 RO exe，大小超出此範圍的 exe 不會被拿來偵測 PACKETVER。
- `Mobile.js` 手機體驗仍有已知問題。
- `SECURITY.md`：專案自稱 alpha／early beta，只支援最新版，漏洞一律公開走 GitHub Issues，沒有私下通報管道。
