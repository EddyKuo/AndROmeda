# 支援子系統：Controls、Audio、Preferences、Plugins、Utils

## 1. Controls（`src/Controls/`）

| 檔案 | 職責 |
|---|---|
| `EntityControl.js` | 以 mixin 掛進 `Entity`：滑鼠移入／點擊、選目標、送攻擊／對話等封包（TODO：PVP/WOE mapflag 檢查、一段未完成邏輯） |
| `MapControl.js` | 地圖 canvas 的輸入：移動、攝影機、拖放物品到地上 |
| `KeyEventHandler.js` | 鍵盤事件正規化，提供快捷鍵識別碼 |
| `MouseEventHandler.js` | 滑鼠／觸控共用狀態 |
| `BattleMode.js` | 戰鬥模式快捷鍵 |
| `ProcessCommand.js` | 聊天指令註冊與分派 |
| `ScreenShot.js` | 截圖 |

### 聊天指令（`ProcessCommand.js` 的 `CommandStore`，共 67 個）

`sound`、`bgm`、`effect`、`mineffect`、`miss`、`li`、`aura`、`aura2`、`showname`、`camera`、`fog`、`lightmap`、`smoothlight`、`noctrl`、`noshift`、`snap`、`itemsnap`、`window`、`stand`、`doridori`、`bangbang`、`bingbing`、`where`、`who`、`memo`、`chat`、`q`、`leave`、`invite`、`organize`、`hi`、`ex`、`in`、`exall`、`inall`、`guild`、`guildinvite`、`breakguild`、`alchemist`、`blacksmith`、`taekwon`、`hoai`、`merai`、`call`、`cl`、`broadcast`、`nb`、`localbroadcast`、`nlb`、`mapmove`、`shift`、`summon`、`recall`、`hide`、`kill`、`killall`、`item`、`resetstate`、`resetskill`、`remove`、`changemaptype`、`check`、`macro_register`、`macro_detector`、`macro_preview`、`navi`、`commands`。另有 `/perf`（`perfProbe` 開啟時）。大多對應官方 client 的 `/` 指令（`/doridori`、`/bangbang`、`/where`、`/memo`、`/hoai` 等）與 GM 指令封包。

## 2. Audio（`src/Audio/`）

- `BGM.js`：播放 `BGM/<檔名>.mp3`（從地圖的 `mp3nametable.txt` 取得，找不到用 `01.mp3`）；`BGMFileExtension` 可指定可用副檔名；以 HTML5 Audio 播放。
- `SoundManager.js`：Web Audio 播 WAV 音效（從 GRF `data/wav/`），共用解碼 buffer、限制同時重複播放、支援 3D 位置；瀏覽器可能需使用者手勢才能啟動 AudioContext。
- ACT 檔中的音效索引會在動畫到達該幀時觸發（`EntityRender.renderElement` → `entity.sound.play`）。

## 3. Preferences（`src/Preferences/` + `src/Core/Preferences.js`）

- 儲存在 `localStorage`，每個 key 是 JSON 且帶 `_version`；`Preferences.get(key, default, version)` 版本不符就回預設值（變更 schema 要升版號）。
- 檔案：`Audio.js`、`Camera.js`（含 `zoom`、`indoorZoom`）、`Controls.js`、`Graphics.js`（含 `fpslimit`、`pixelPerfectSprites`）、`Map.js`（`fog`、`useFog` 等）、`ShortCutControls.js`、`UI.js`。

## 4. Plugins（`src/Plugins/PluginManager.js`）

- 讀 `ROConfig.plugins`：值可為字串路徑，或 `{ path, pars }`；以 `import('./' + path + '.js')` 動態載入（不含 `.js`/`.mjs` 時自動補 `.js`），模組 default export 為函式，呼叫 `plugin(pars)` 回傳真值代表成功。
- 一次性初始化旗標：`Online.js`、`LoginEngine.init`、進圖 `onLoad` 都會呼叫 `PluginManager.init()`，但只有第一次生效；外掛狀態不隨換伺服器重置。
- 社群外掛集：`roBrowserLegacy-plugins` repo（README）。

## 5. Utils（`src/Utils/`）

| 檔案 | 用途 |
|---|---|
| `BinaryReader.js`／`BinaryWriter.js`／`Struct.js` | 二進位讀寫、C struct 宣告式讀取、RO 座標打包（`readPos`/`readPos2`/`setPos`），定義全域 `SEEK_*` |
| `CodepageManager.js` | 編碼／解碼、`langtype` → codepage |
| `Executable.js` | 讀 RO exe 的 PE 編譯時間戳當 PACKETVER |
| `Inflate.js` | DEFLATE（GRF 解壓） |
| `CRC32.js`、`Base62.js`、`Rijndael.js`（包 `rijndael-js`） | 校驗、編碼、登入加密 |
| `PathFinding.js` | GAT 格子尋路（含範圍限制搜尋） |
| `Texture.js` | 圖片／GIF 載入、洋紅去背 |
| `WebGL.js` | WebGL2 context、shader／program、貼圖 |
| `gl-matrix.js` | 對 vendored gl-matrix 的相容包裝 |
| `ConsoleManager.js` | 正式環境靜音 console |
| `HtmlHelper.js`、`HTMLEntity.js`、`colors.js`、`partyColors.js`、`Queue.js`、`wasmLoader.js` | 其他小工具 |
