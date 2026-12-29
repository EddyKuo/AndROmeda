# 108 命令列參考

這份文件列出本專案每一個 C++ 執行檔的命令列參數、預設值、結束碼和自動找檔案的規則。操作步驟和畫面說明在 [103 工具使用說明](103-tools-usage.md)，C# 那邊的 `ro_server`、`ro_bot`、`ro_diff`、`ro_proxy` 在 [109](109-server-command-line-reference.md)。

| 程式 | 用途 | 章節 |
| --- | --- | --- |
| `ro_client` | 遊戲客戶端、離線地圖檢視、自動測試 | [§2](#2-ro_client) |
| `ro_studio` | 瀏覽 GRF、紙娃娃、物品列表 | [§3](#3-ro_studio) |
| `ro_grf_tool` | 檢視、解出、打包 GRF | [§4](#4-ro_grf_tool) |
| `ro_lub_dump` | LUB 轉 JSON | [§5](#5-ro_lub_dump) |
| `ro_connect_test` | 無畫面的連線測試 | [§6](#6-ro_connect_test) |
| `ro_appearance_audit` | 外觀稽核 | [§7](#7-ro_appearance_audit) |
| `ro_map_survey`、`ro_map_media_scan` | 地圖普查、地圖音效與貼圖捲動清單 | [§8](#8-ro_map_survey-與-ro_map_media_scan) |
| `ro_city_viewer`、`ro_city_export` | 3D 重製地圖的檢視與匯出 | [§9](#9-ro_city_viewer-與-ro_city_export) |
| `ro_bgm_probe`、`ro_twro_text_replay`、`ro_gps_test` | 手動測試工具 | [§10](#10-手動測試工具) |

## 1. 共通規則

### 1.1 寫法

範例都是 PowerShell，工作目錄是 `<repo>`。輸出檔放在 `$work`，先設好再貼範例：

```powershell
$work = "$env:TEMP/ro-work"; New-Item -ItemType Directory -Force $work | Out-Null
```

- 選項和值分成兩個參數：`--map payon`。`ro_client` 和命令列工具不接受 `--map=payon`；`ro_studio` 用 Qt 的解析器，兩種都可以。
- 值裡有空白、`;` 或 `|` 時要加引號，例如 `--sky "18:30;rain"`。
- 同一個選項給兩次時，後面的蓋掉前面的。可以累加的只有 `ro_client` 的 `--graphics`、`--sky`、`--gr2-preview`、`--status-test`，`ro_grf_tool map-textures` 的 `--grf` 和 `--map`，以及 `ro_lub_dump` 的 `--stub`、`--record`、`--number`。
- Git Bash 會把 `/quest` 這種開頭是斜線的值改成 Windows 路徑。在 Git Bash 執行時，前面加 `MSYS_NO_PATHCONV=1`。

表格裡的 `\|` 是 `|`，表示「幾個值選一個」；聊天和 NPC 輸入那幾項的 `|` 是分隔字元，會在說明裡寫出來。

### 1.2 哪些程式會建出來

| 程式 | CMake 選項 | 預設 | 會裝進 `dist/` |
| --- | --- | --- | --- |
| `ro_client` | `RO_BUILD_CLIENT` | OFF | 會 |
| `ro_studio` | `RO_BUILD_STUDIO` | OFF | 會，在 `dist/studio/` |
| `ro_grf_tool` | `RO_BUILD_GRF_TOOL` | ON | 不會，在 `build/tools/Release/` |
| `ro_connect_test` | `RO_BUILD_CONNECT_TEST` | ON | 不會，在 `build/tools/Release/` |
| `ro_lub_dump` | `RO_BUILD_LUB_TOOLS` | OFF | 不會，在 `build/tools/Release/` |
| `ro_appearance_audit` | `RO_BUILD_APPEARANCE_AUDIT` | OFF | 不會，在 `build/tools/Release/` |
| `ro_map_survey` | `RO_BUILD_MAP_SURVEY` | OFF | 不會，在 `build/ro_core/Release/` |
| `ro_map_media_scan` | `RO_BUILD_MAP_SURVEY` | OFF | 不會，在 `build/ro_core/Release/` |
| `ro_city_viewer` | `RO_BUILD_CITY` | OFF | 不會，在 `build/ro_city/Release/` |
| `ro_city_export` | `RO_BUILD_CITY` | OFF | 不會，在 `build/ro_city/Release/` |
| `ro_bgm_probe`、`ro_twro_text_replay`、`ro_gps_test` | `RO_BUILD_CLIENT` 加 `BUILD_TESTING` | — | 不會，在 `build/ro_client/Release/` |

建置步驟見 [101](101-build-server-and-client.md)。

### 1.3 自動找檔案

`ro_client` 和 `ro_studio` 沒拿到路徑時，會依序看這幾個資料夾：執行檔所在的資料夾、它的上一層、上兩層、上三層，最後是目前的工作目錄。GRF、HD 材質包和 3D 地圖放在別處時，可以寫在 `ro_client.ini`，見 [110 §2](110-dist-layout.md#2-程式怎麼找檔案)。

| 找什麼 | 找的位置 | 規則 |
| --- | --- | --- |
| GRF | `assets/twro/*.grf`、`*.gpf` | 用第一個有檔案的資料夾。掛載順序是 `data0.grf`、其他檔案依檔名、`data.grf`，後掛的優先 |
| 外觀表 | `data/tables/appearance_db.json`，再來 `appearance_db.json`（舊的 `dist/`）、`build/appearance_db.json` | 用第一個找到的 |
| HD 材質包（只有 `ro_client`） | `assets/hd/*.grf` | 用第一個有檔案的資料夾，依檔名排序，後面的優先。找到了也要另外打開才會用，見 [§2.4](#24-資源與檔案) 的 `--hd-pack` |
| 3D 重製地圖（只有 `ro_client`） | `assets/city/` | 用第一個存在的資料夾 |
| 封包長度表（`ro_client --online`、`ro_connect_test`） | 跟外觀表相同，最後再看 `protocol/packet_lengths_20260219.txt` | 用第一個找到的 |

任務、世界地圖、小地圖 NPC、中文名稱、冷卻時間這些附屬表（`quest_db.tsv`、`world_info.tsv`、`map_npcs.tsv`、`twro_text.tsv`、`item_delay_db.tsv` 等）沒有自己的選項，`ro_client` 從外觀表所在的資料夾讀。用 `--appearance` 換了外觀表，附屬表也要放到同一個資料夾。

`ro_grf_tool`、`ro_lub_dump`、`ro_appearance_audit`、`ro_city_viewer`、`ro_city_export` 和手動測試工具不會自動找檔案，路徑都要自己給。`ro_map_survey` 和 `ro_map_media_scan` 有預設資料夾 `assets/twro`，只看目前的工作目錄。

## 2. `ro_client`

原始碼：`ro_client/src/app/client_options.cpp`（解析）、`ro_client/src/app/client_options.hpp`（預設值）。

### 2.1 範例

```powershell
# 連本機伺服器，自動登入並選角色
dist/ro_client.exe --online --user tester --password tester --char Tester

# 連別的 port，在登入畫面輸入帳號
dist/ro_client.exe --online --host 127.0.0.1 --port 7900

# 離線看斐揚，角色站在 160,120
dist/ro_client.exe --map payon --cell 160,120 --doll 4008,5,0,0,0,0,0,0

# 離線截一張圖後結束，不讀寫偏好設定
dist/ro_client.exe --map prontera --no-prefs --mute --screenshot $work/prontera.bmp --screenshot-frame 300
```

### 2.2 模式與結束碼

| 怎麼啟動 | 模式 |
| --- | --- |
| 完全不帶參數（例如雙擊） | 線上，從登入畫面開始 |
| 帶了任何參數，但沒有 `--online` | 離線，直接載入 `--map` 的地圖 |
| 有 `--online` | 線上 |
| 第一個參數是 `--list-handlers` 或 `--list-modules` | 只印清單，不開視窗，見 [§2.14](#214-不開視窗的檢查) |

所以只加 `--mute` 也會變成離線。要在登入畫面多加選項，記得一起寫 `--online`。

下面各表的「模式」欄：「線上」表示要有 `--online`，「離線」表示不能有，「都可」表示兩種都有作用。選項寫在不適用的模式裡不會報錯，只是沒有作用。

| 結束碼 | 意思 |
| --- | --- |
| 0 | 正常結束，包括在登入畫面關掉視窗 |
| 1 | 執行中出錯，stderr 印 `ro_client: 原因`。缺值、數字格式錯誤、檔案開不了、截圖存不了都算 |
| 2 | `--help`、`-h`，或找不到任何資源（會跳出訊息視窗） |

`--mount-check`、`--pincode-ui-test`、`--list-handlers`、`--list-modules` 有自己的結束碼，寫在各自的說明裡。

`ro_client` 沒有「不認得的選項」這種錯誤。**打錯的選項會被當成資源路徑**，接著因為開不了那個路徑而以 1 結束。看到 stderr 說某個 `--xxx` 開不了，先檢查拼字。

### 2.3 命令列與偏好設定

偏好設定存在 `%APPDATA%\ro-research\ro_client\preferences.ini`（Windows；其他系統由 SDL 的 `SDL_GetPrefPath` 決定）。

| 情況 | 結果 |
| --- | --- |
| `--no-bgm`、`--aura`、`--no-fog`、`--no-shadows`、`--no-map-effects`、`--no-weather`、`--homun-ai`、`--ui-scale`、`--window-opacity`、`--no-window-glow`、`--window-glow`、`--hd-pack`、`--render-scale`、`--distance` | 蓋過偏好設定，這次的值不寫回去 |
| `--graphics` 的每一項，以及 `--sky` 造成的「日夜與天氣」開或關 | 在偏好設定之後套用，**之後會存進偏好設定**。只想暫時用的話，加 `--no-prefs` |
| 沒給選項 | 用偏好設定；沒有存過就用下面各表的預設值 |

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--prefs FILE` | 上面的路徑 | 都可 | 改用這個偏好設定檔 |
| `--no-prefs` | 關 | 都可 | 不讀也不寫偏好設定。測試和截圖建議加上，結果才不受個人設定影響。和 `--prefs` 一起給時，以 `--no-prefs` 為準 |

### 2.4 資源與檔案

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `SOURCE...`（沒有 `--` 的參數） | 自動找 | 都可 | GRF 檔或資料夾，可給多個，後面的優先。給了任何一個就不自動找 GRF |
| `--appearance FILE` | 自動找 | 都可 | 外觀表 JSON。附屬表從同一個資料夾讀。都找不到時只畫地圖，不畫角色 |
| `--hd-pack on\|off` | 偏好設定 `Client.hdTextures`，沒存過是 `off` | 都可 | 開關 HD 材質包。其他值會報錯。詳見 [313](../3-features/31-render/313-hd-texture-pack.md) |
| `--hd-pack-dir DIR` | 自動找 `assets/hd` | 都可 | 改從 `DIR` 找 `*.grf`。只決定位置，還是要 `--hd-pack on` 或在設定視窗打開 |
| `--city-dir PATH` | 自動找 `assets/city` | 都可 | 3D 重製地圖的資料夾（`<地圖名>.glb`），或把這些檔打包起來的 `.grf`。沒有那張地圖就畫原版。詳見 [242](../2-dev/24-city/242-payon-city-build-and-use.md) |
| `--font FILE` | 系統字型 | 都可 | `.ttf` 或 `.ttc`（`.ttc` 用第一個字型）。Windows 依序找 `msjh.ttc`、`mingliu.ttc`、`malgun.ttf`、`arial.ttf` |
| `--packet-lengths FILE` | 自動找 | 線上 | 封包長度表。找不到就以 1 結束。格式和 `ro_connect_test` 相同，見 [§6](#6-ro_connect_test) |
| `--screenshot-dir DIR` | 系統的圖片資料夾下的 `ro_client` | 都可 | Alt+P 截圖存放的資料夾。跟 `--screenshot` 無關 |

### 2.5 離線場景與角色

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--map NAME` | `prontera` | 離線 | 地圖名稱，不含副檔名。線上時由伺服器決定地圖 |
| `--doll 職業,髮型,上頭飾,中頭飾,下頭飾,武器,盾,披風[,female]` | `0,1,0,0,0,0,0,0`，男性 | 離線 | 角色外觀。填的是**外觀 ID**，不是物品 ID；0 是不穿。欄位可以少給，少的用預設值。要女性必須寫滿八欄，第九欄寫 `female`。線上時用伺服器給的外觀 |
| `--cell X,Y` | 地圖中央 | 離線 | 起始格。不能走的格子會換成最近的可走格 |
| `--walk-to X,Y` | 無 | 都可 | 自動走到這一格。離線時啟動就走；線上時進場後送一次移動請求，有 `--sit-test` 時等站起來才走 |

`X,Y` 這種座標如果不是剛好兩個數字，會當成沒給。

### 2.6 鏡頭

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--yaw 角度` | `0` | 都可 | 水平角度 |
| `--pitch 角度` | `50` | 都可 | 俯角，要大於 -90、小於 90 |
| `--distance 距離` | 偏好設定 `Camera.distance`，沒存過是 `400` | 都可 | 鏡頭距離，要大於 0。給了這個選項，這次就不會把距離存回偏好設定。滾輪可調的範圍是 100～1500 |
| `--no-smooth-camera` | 平滑 | 都可 | 鏡頭直接跟著角色，不做平滑 |

### 2.7 畫面

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--render-scale 1\|1.5\|2\|3` | 偏好設定 `Client.renderScale`，沒存過是關 | 都可 | 場景放大畫再縮小。也接受 `100`、`150`、`200`、`300`；其他值報錯。景深（`dof`）打開時不作用，超過顯示卡上限時也會關掉。詳見 [312](../3-features/31-render/312-supersampling.md) |
| `--render-scale-msaa N` | 跟視窗相同 | 都可 | 放大畫面裡的 MSAA，用 `0`、`2`、`4`、`8`。限制在 0～16。只有 `--render-scale` 大於 1 時有作用 |
| `--no-msaa` | 視窗用 4x MSAA | 都可 | 視窗不開多重取樣 |
| `--graphics "指令;指令"` | 無 | 都可 | 啟動時套用 `/graphics` 指令，例如 `"vignette on;fov 24"`。每項的鍵見下表。看不懂的會在 stderr 說明，其他照做。會存進偏好設定 |
| `--sky "指令;指令"` | 自動 | 都可 | 套用 `/sky` 指令：`on`、`off`、`auto`、`fast`、`real`、`18:30`、`clear`、`cloudy`、`rain`、`snow`、`fog`。只影響 3D 重製地圖，詳見 [243](../2-dev/24-city/243-sky-and-weather.md) |
| `--aura 0\|1\|2` | 偏好設定 `Map.aura`，沒存過是 `1` | 都可 | 99 級光環：0 不畫、1 只畫泡泡、2 三層都畫 |
| `--no-fog` | 畫霧 | 都可 | 不畫霧 |
| `--no-shadows` | 畫影子 | 都可 | 不畫腳下的影子 |
| `--no-map-effects` | 播放 | 都可 | 不播地圖上的效果物件（瀑布、煙） |
| `--no-weather` | 有天氣 | 都可 | 關掉天氣，見 [317](../3-features/31-render/317-weather-switch.md) |
| `--no-models` | 畫模型 | 都可 | 不畫地圖上的模型，截圖比對用 |
| `--occluder-fade off\|dither\|alpha` | `off` | 都可 | 擋住角色的建築變淡。其他值都當成 `off`。畫面設定裡的 `occluderFade` 不是 `off` 時，以畫面設定為準 |
| `--map-time MS` | 0 | 都可 | 模型動畫和水面從第幾毫秒開始 |
| `--chrome-time 秒` | 不固定 | 都可 | 把視窗外框的霓虹光停在這個時間點，截圖才能重複 |
| `--gpu-timing` | 關 | 都可 | 在 stderr 印出 GPU 時間 |
| `--frame-log 檔案` | 關 | 都可 | 每格寫一列 CSV：影格時間、外掛宿主的時間、快照次數與位元組。整理成百分位數用 `ro_agent/tests/manual/measure.py` |
| `--resource-log 檔案` | 關 | 都可 | 每 10 秒寫一行 JSON：記憶體、GPU 記憶體、handle、OpenGL 物件和快取的數量，用來查洩漏。欄位見 [214 §3.3](../2-dev/21-client/214-mcp-control.md) |
| `--post-bench N` | 關 | 都可 | 第一張地圖載完 5 秒後，把後處理連跑 N 次，印出每次的 GPU 毫秒數 |

`--graphics` 每一項寫成「鍵 值」。開關的值是 `on` 或 `off`（`1`、`true` 也算開，其他都算關）：

| 種類 | 鍵 |
| --- | --- |
| 開關 | `hd2d`（一次開關整組）、`cursor`、`fps`、`pixelPerfectSprites`、`bloom`、`blur`、`casEnabled`、`fxaaEnabled`、`cartoonEnabled`、`vibranceEnabled`、`performanceMode`、`vignette`、`colorGrading`、`toneMapping`、`bloomMips`、`smoothCamera`、`dialogCamera`、`cameraShake`、`dof`、`ambientDust`、`ambientSunbeams`、`ambientByMap`、`monsterElements`、`remadeCity`、`citySky`、`citySmooth` |
| 數值，括號內是範圍 | `bloomIntensity`（0.1～3）、`blurIntensity`（2～10）、`blurArea`（3～20）、`casContrast`、`casSharpening`、`fxaaSubpix`（都是 0～1）、`fxaaEdgeThreshold`（0.063～0.333）、`cartoonPower`（0.1～9.9）、`cartoonEdgeSlope`（1.5～5.9）、`vibrance`（-0.9～0.9）、`occluderFadeOpacity`（0～0.8）、`occluderFadeRadius`（1.5～12.5）、`vignetteStrength`、`warmCool`（都是 0～1）、`fov`（15～30）、`dofStrength`、`dofAperture`、`dofTilt`（都是 0～1） |
| 其他 | `quality`（25～100，5 一格）、`viewArea`（4～20）、`fpslimit`（`-1` 跟螢幕同步、`30`、`60`、`90`、`120`）、`backgroundfps`（視窗沒有鍵盤焦點時每秒最多畫幾張：`0` 不限、`20`、`30`、`60`，預設 `60`；完全看不到的視窗最多 20 張）、`screensize`（0～7：不變、640×480、800×600、1024×768、1280×800、1400×900、1680×1050、全螢幕）、`occluderFade`（`off`、`dither`、`alpha`） |

數值超出範圍時會拉回範圍內，`fpslimit` 和 `backgroundfps` 會拒絕清單以外的值。各項的效果見 [311](../3-features/31-render/311-hd2d.md)。

### 2.8 介面與視窗

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--ui-scale auto\|倍數\|百分比` | 偏好設定 `Client.uiScale`，沒存過是 `auto` | 都可 | 介面大小。倍數 0.5～4，或百分比 50～400。`auto` 照螢幕縮放，限制在 1～4 倍。視窗大小是 1280×800 乘上這個倍數，放不下螢幕時會縮小 |
| `--window-opacity N` | 偏好設定 `Client.windowOpacity`，沒存過是 `70` | 都可 | 視窗底色的不透明度，10～100，超出範圍報錯。見 [332](../3-features/33-ui/332-window-alpha.md) |
| `--no-window-glow` | 偏好設定 `Client.windowGlow`，沒存過是開 | 都可 | 這次不畫視窗的霓虹光框。見 [331](../3-features/33-ui/331-window-chrome.md) §2 |
| `--window-glow N` | 偏好設定 `Client.windowGlowStyle`，沒存過是 `0` | 都可 | 光框效果 0～7（0 彩虹旋轉、1 呼吸、2 流星、3 雙色、4 霓虹燈管、5 極光、6 火焰、7 輪替），超出範圍報錯 |
| `--no-hud` | 畫 | 都可 | 不畫離線時左上角的資訊框，也不畫線上斷線時的橫幅 |
| `--no-labels` | 畫 | 線上 | 不載入文字，名字、血條、聊天框和需要文字的視窗都不會出現。下面四個選項也會失效 |
| `--inventory` | 關 | 線上 | 進場就打開背包 |
| `--status` | 關 | 線上 | 進場就打開能力值視窗 |
| `--skills` | 關 | 線上 | 進場就打開技能視窗 |
| `--skill-tree` | 關 | 線上 | 技能視窗用樹狀檢視，配 `--skills` 用 |

### 2.9 聲音

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--mute` | 關 | 都可 | 不開音效裝置，音效和音樂都沒聲音。`--trace` 還是會印出該播的音效 |
| `--no-bgm` | 播放 | 都可 | 不播背景音樂 |
| `--bgm-dir DIR` | `C:/Program Files (x86)/Gravity/RagnarokOnline/BGM`，存在才用 | 都可 | 放 `NN.mp3` 的資料夾。每張地圖播哪一首看 GRF 的 `data/mp3nametable.txt`，沒有這張表就一律播 `01.mp3` |

### 2.10 連線與帳號

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--online` | 關（完全不帶參數時是開） | — | 連線模式 |
| `--host 位址` | `127.0.0.1` | 線上 | login server |
| `--port N` | `6900` | 線上 | login server 的 port |
| `--user 帳號`、`--password 密碼` | 顯示空白登入表單 | 線上 | 給了任何一個就自動登入，並自動選角色。只給一個時，另一個用 `tester` |
| `--char 名稱` | 第一個角色 | 線上 | 自動選這個角色。找不到時停在選角畫面並顯示訊息 |
| `--char-select` | 關 | 線上 | 自動登入後停在選角畫面。同時給 `--char` 時還是會自動選 |
| `--pincode NNNN` | 在畫面上輸入 | 線上 | 伺服器要 PIN 時用這組 |
| `--new-pincode NNNN` | 跟 `--pincode` 相同 | 線上 | 伺服器要求設定或更換 PIN 時用的新 PIN |
| `--pincode-console` | 關 | 線上 | 先在主控台登入、選角，再開視窗；PIN 也在主控台輸入。沒有登入畫面，所以帳號要用 `--user`、`--password` 給，沒給就用 `tester` |
| `--no-reconnect` | 會自動重連 | 線上 | 斷線後不重連，停在最後的畫面 |
| `--on-disconnect reconnect\|login` | `reconnect` | 線上 | 斷線後自動重連，或回登入畫面。除了 `login`，其他值都當成 `reconnect`。配 `--no-reconnect` 時 `login` 沒有作用 |
| `--web-server HOST:PORT` | `127.0.0.1:8888` | 線上 | 上傳公會徽章的伺服器。port 要在 1～65535，格式不對就報錯 |
| `--homun-ai 0\|1\|2` | 偏好設定 `Client.homunAI`，沒存過是 `0`（關） | 線上 | 生命體自動戰鬥，和遊戲內 `/homai` 是同一個設定。超出範圍會拉回 0～2 |

自動重連依序等 3、6、12、24、30、30 秒，最多 6 次。按 F12 立刻再試。

### 2.10.1 外掛

外掛是另外執行的程式，例如自動遊玩的 [ro-agent](../../ro_agent/README.md)。設計見 [262](../2-dev/26-agent/262-client-plugin-platform.md)。

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--no-plugins` | 關 | 都可 | 完全不用外掛：不讀外掛資料夾、不開連線、不啟動任何程式 |
| `--plugin-dir DIR` | 程式旁的 `plugins/` | 線上 | 外掛資料夾，每個外掛一個子資料夾 |
| `--plugin ID` | 不啟動 | 線上 | 一開始就啟動這個外掛，可以重複。還缺必要權限時，登入畫面會先問你 |
| `--plugin-attach FILE`、`--plugin-ipc-file FILE` | 關 | 線上 | 兩個寫法作用相同：不自己啟動外掛，等你另外開的程式連進來，連線資訊寫在 `FILE`。對象是第一個 `--plugin`；沒寫時，要剛好只裝了一個外掛 |
| `--plugin-allow-active ID` | 每次都問 | 線上 | 這次執行不再詢問這個外掛能不能自動操作，可以重複。按過緊急停止就失效 |
| `--plugin-policy FILE` | 關 | 線上 | 外掛的權限、花費上限和要不要先問都從 `FILE`（JSON）讀，遊戲裡只剩外掛自己的面板。檔案有錯時不採用，照沒有這個參數的方式執行。`開始.cmd` 會自動帶，格式見 [262 §3.1](../2-dev/26-agent/262-client-plugin-platform.md) |
| `--instance NAME` | 空的 | 線上 | 視窗名稱，讓外面的程式分辨是哪一個遊戲。最長 64 位元組 |

離線看地圖，或帶了自動測試的參數（§2.12～§2.16 大部分的測試，加上 `--screenshot`）時，外掛一律不啟動。

**不想記參數的話**，用 ro-agent 資料夾裡的 `start-agent.cmd`（在 `ro_agent.exe` 旁邊，原始檔是 `ro_agent/packaging/start-agent.cmd`）。直接點兩下會出現選單，它會幫你開遊戲並帶好上面的參數。也可以指定方案直接開始：

```bat
start-agent.cmd "新手練功"
start-agent.cmd "遠程獵人" --character 角色名稱 --observe
```

| 參數 | 說明 |
| --- | --- |
| 方案名稱 | 現成的有新手練功、遠程獵人、瞬移找怪、坦克帶隊、組隊輸出、組隊補師、組隊補助，也可以是自己建立的 |
| `--character NAME` | 指定角色 |
| `--observe` | 只看建議，不登入也不操作 |
| `--allow-active` | 進地圖後不再問能不能自動操作，只對這一次有效。平常問不問由 `設定.yaml` 的 `ask_in_game` 決定，預設不問 |

從選單建立「新手練功」時，會問 Job 10 之後要不要自動轉職。直接按 Enter 就是不轉。轉職不能復原，設定方式見 [265 §5.8](../2-dev/26-agent/265-agent-control-files.md)。

找不到 `ro_agent.exe` 時會說明原因並以代碼 3 結束。各方案適合誰、開始前要準備什麼，見 [ro_agent 的說明](../../ro_agent/README.md#現成的方案)。

環境變數 `RO_CLIENT_DATA_DIR` 可以把偏好設定、外掛的設定、紀錄和連線檔全部換到另一個資料夾，`ro_client` 和 ro-agent 都會看它。測試時一定要設，才不會改到自己平常的設定。只改 `APPDATA` 沒有用，`ro_client` 不看它。

### 2.11 紀錄、控制介面與截圖

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--trace` | 關 | 都可 | 在 stderr 印出收送的封包、移動、效果、音效、點到哪個視窗等紀錄。離線時沒有封包，只有效果、音效這類本機的部分 |
| `--control FILE` | 關 | 都可 | 在 `127.0.0.1` 開一個隨機 port 的控制介面，把 port 和 token 寫進 `FILE`。登入畫面也能用。詳見 [107](107-mcp.md)、[214](../2-dev/21-client/214-mcp-control.md) |
| `--control-mode observe\|input` | `input` | 都可 | `observe` 只能看，不能送輸入。要配 `--control` |
| `--control-may-grant` | 關 | 線上 | 只給測試用。沒加的話，`--control` 送的點擊和按鍵不能在 `/plugin` 視窗按「允許」、開權限或改花費上限，只能拒絕、收回和停止。登入畫面的同意框加了也一樣點不到。用 `--plugin-policy` 時沒有 `/plugin` 視窗，沒加的話改成不能解除遊戲對外掛的暫停 |
| `--event-log FILE` | 關 | 都可 | 把事件一行一筆 JSON 附加到 `FILE`。不用 `--control` 也可以單獨用 |
| `--walk-trace FILE` | 關 | 都可 | 每一格記錄角色和鏡頭的位置（TSV），檔案會先清空 |
| `--screenshot FILE.bmp` | 關 | 都可 | 畫到指定的格數後存 BMP，然後結束 |
| `--screenshot-frame N` | 離線 60、線上 300 | 都可 | 第幾格截圖。格數換成幾秒要看顯示卡速度。`--effect-shot-ms` 有給時改看時間 |

### 2.12 測試：輸入腳本與畫面

這些選項模擬滑鼠和鍵盤，給自動測試和截圖用。

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--hover-at X,Y` | 無 | 都可 | 啟動時滑鼠停在視窗的這個像素 |
| `--walk-test "步驟;步驟"` | 無 | 都可 | 地圖上的滑鼠動作：`down X,Y`、`up`、`move X,Y`、`click X,Y`、`wait MS`、`quit`。常配 `--walk-trace` |
| `--ui-test "步驟;步驟"` | 無 | 線上 | 操作遊戲內視窗，步驟見下表 |
| `--login-script "步驟;步驟"` | 無 | 線上 | 操作登入、選伺服器、選角畫面，步驟見下表 |
| `--resume-script "步驟;步驟"` | 無 | 線上 | 從 Esc 選單回到選角畫面後要跑的步驟，寫法同 `--login-script` |
| `--on-disconnect-script "步驟;步驟"` | 無 | 線上 | 斷線回到登入畫面後要跑的步驟，寫法同 `--login-script`。要配 `--on-disconnect login` |
| `--server-list-test` | 關 | 線上 | 伺服器清單多放一個連不上的伺服器，測選伺服器畫面 |
| `--disconnect-test 秒` | 關 | 線上 | 進場後過這麼久，主動切斷一次連線，測重連 |
| `--pincode-ui-test SEED[:STATE[:DIGITS]]` | 無 | 離線 | 只畫 PIN 鍵盤，`SEED` 決定數字排列。`STATE` 預設 1（輸入 PIN），2 和 4 是設定新 PIN。`DIGITS` 是 4 個數字，會自動按下去；不是 4 個數字時以 2 結束。可配 `--screenshot` |

`--ui-test` 的步驟。每一步之後等 0.3 秒，要更久就加 `wait`：

| 步驟 | 作用 |
| --- | --- |
| `wait MS` | 等這麼多毫秒 |
| `say 文字` | 送出一行聊天，也可以是 `/` 指令或 GM 指令 |
| `open 視窗` | 開關視窗：`quest`、`pet`、`homun`、`merc`、`option`、`emotion`、`help`、`shortcut`、`macro`，以及 `mail`、`refine`、`worldmap`、`navi`、`achievement`、`bank`、`cashshop`、`iteminfo 物品ID`、`whisper 名字` 等 |
| `click 視窗 動作 [參數]`、`dclick 視窗 動作 [參數]` | 點一下、連點兩下那個視窗裡編號是「動作」的按鈕。找不到會等 5 秒，然後在 stderr 說明並跳過 |
| `use 物品ID` | 連點背包裡的物品 |
| `cast 技能ID self\|monster\|cell DX DY` | 對自己、最近的魔物，或離自己 DX、DY 的格子用技能 |
| `target monster\|cell DX DY` | 左鍵點最近的魔物或格子 |
| `alt monster\|cell DX DY`、`altright monster\|cell DX DY` | 按著 Alt 點左鍵（指揮傭兵）或右鍵（指揮生命體） |
| `rtarget player [名字]\|pet\|party 列\|cell DX DY` | 在那裡按右鍵 |
| `hover monster\|npc\|item\|player [名字]\|cell DX DY` | 只把滑鼠移過去 |
| `point X Y`、`rpoint X Y`、`move X Y` | 在視窗座標點左鍵、點右鍵、只移動滑鼠 |
| `drag X1 Y1 X2 Y2`、`wheel X Y DY` | 拖曳、滾輪 |
| `key 組合` | 按鍵，例如 `key Alt+E`、`key F2` |
| `text 文字` | 當成鍵盤輸入的文字 |
| `type 文字`、`enter`、`backspace [N]` | 對遊戲視窗裡有焦點的輸入框打字、送出、刪除 |
| `bag 物品ID` | 把背包物品放進郵件、精煉、附魔或鍛造視窗 |
| `rbag 物品ID`、`sbag 物品ID`、`rskill 技能ID X Y` | 在背包物品上按右鍵、把裝備放進裝備切換視窗、在技能上按右鍵 |
| `cursor N` | 顯示第 N 種游標 |
| `shot FILE` | 下一格存成 BMP |
| `quit` | 結束程式 |

不認得的步驟會跳過。各視窗的動作編號沒有集中的清單，寫在各視窗原始碼的 `Action` 列舉（`ro_client/src/` 底下）。`open` 和 `click` 可用的視窗名稱，完整註解在 `ro_client/src/ui/game_windows.cpp` 的 `set_test_script` 上方。

`--login-script` 的步驟，格式是 `名稱:值`：

| 步驟 | 作用 |
| --- | --- |
| `wait:N` | 等 N 格 |
| `until:階段` | 等到這個畫面：`login`、`servers`、`chars`、`create`、`message`。超過 1200 格就放棄 |
| `click:按鈕`，登入畫面 | `user`、`password`、`login`、`quit`、`saveid` |
| `click:按鈕`，選伺服器 | `serverN`、`connect`、`back` |
| `click:按鈕`，選角 | `slotN`、`start`、`create`、`reserve`、`cancel-delete`、`delete`、`back`、`page-`、`page+`、`rename`、`move`、`move-cancel` |
| `click:按鈕`，建立角色 | `name`、`human`、`doram`、`hair-`、`hair+`、`color-`、`color+`、`male`、`female`、`make`、`cancel` |
| `click:按鈕`，訊息框 | `ok`、`cancel`、`field` |
| `type:文字`、`clear` | 在輸入框打字、清空 |
| `key:按鍵` | `return`、`tab`、`escape`、`backspace`、`left`、`right`、`up`、`down` |
| `pin:數字` | 在 PIN 鍵盤上按這些數字 |
| `pick:名稱` | 選這個名字的角色 |
| `move:X,Y`、`hover:按鈕` | 移動滑鼠 |
| `rawmove:F,T` | 直接送出把角色從欄位 F 換到 T 的請求 |
| `shot:FILE` | 存 BMP |
| `quit` | 結束程式 |

```powershell
dist/ro_client.exe --online --no-prefs --login-script "until:login;click:user;type:tester;click:password;type:tester;click:login;until:chars;shot:$work/chars.bmp;quit"
dist/ro_client.exe --online --user tester --password tester --ui-test "say /quest;wait 2000;shot $work/quest.bmp;quit"
```

### 2.13 測試：效果

| 寫法 | 預設 | 模式 | 作用 |
| --- | --- | --- | --- |
| `--effect-test ID` | 無 | 都可 | 在自己身上播放外觀表 `effects` 裡的這個效果（編號或名稱），播完再播 |
| `--effect-cell X,Y` | 自己身上 | 都可 | 改在這一格播。要配 `--effect-test` |
| `--effect-cast-ms MS` | `0` | 都可 | 假設的詠唱時間，影響詠唱期間重複播放的列。要配 `--effect-test` |
| `--effect-shot-ms MS` | 關 | 都可 | 效果第一次開始後過 MS 毫秒截圖，取代 `--screenshot-frame`。要配 `--effect-test` 和 `--screenshot` |
| `--effect-sweep LIST` | 無 | 離線 | 依序播放 `LIST` 裡的效果並量出畫面變化。一行一個 ID，`#` 開頭是註解。見 [322](../3-features/32-skills/322-skill-fx.md) |
| `--effect-sweep-dir DIR` | `effect_sweep` | 離線 | 輸出資料夾。結果附加到 `DIR/sweep.tsv`，圖存成 PNG |
| `--effect-sweep-ms MS,MS,...` | `100,300,600,1000` | 離線 | 每個效果在這些時間點取樣 |
| `--effect-sweep-settle-ms MS` | `4000` | 離線 | 兩個效果之間最多等多久讓前一個播完，時間到就直接清掉 |
| `--blur-test 1\|3\|4\|5` | 無 | 都可 | 讓角色帶著這一型的殘影 |
| `--status-test EFST[,EFST...]` | 無 | 都可 | 照這些狀態編號畫角色 |
| `--lock-on-test` | 關 | 都可 | 在自己頭上畫鎖定箭頭 |
| `--gr2-preview JOB[,JOB...]` | 無 | 離線 | 在角色南邊 3 格放一排 Granny 模型，彼此隔 4 格。見 [318](../3-features/31-render/318-gr2.md) |
| `--gr2-preview-dir N` | `0` | 離線 | 上面那排模型的方向，0～7 |

```powershell
dist/ro_client.exe --no-prefs --mute --effect-test 315 --effect-shot-ms 500 --screenshot $work/effect315.bmp
```

### 2.14 不開視窗的檢查

| 寫法 | 作用與結束碼 |
| --- | --- |
| `--mount-check OUT.tsv` | 檢查每個職業的坐騎身體都找得到，寫進 `OUT.tsv` 後結束。需要 GRF 和外觀表。0 全部找到；1 有缺，或有職業沒有通用坐騎；2 外觀表打不開 |
| `--list-handlers [--check FILE] [--table LENGTHS]` | 印出每個封包由哪個檔案處理。`--check` 對照預期清單，`--table` 把內建長度和封包長度表比對。0 沒問題；1 有重複或不一致；2 參數錯誤或檔案讀不到 |
| `--list-modules [--check FILE]` | 印出各模組的呼叫順序，`--check` 對照預期清單。0 一致；1 不一致；2 參數錯誤 |

`--list-handlers` 和 `--list-modules` 必須是第一個參數，不需要 GRF，也不能和其他選項一起用。預期清單在 `ro_client/tests/`，兩個檢查都在 ctest 裡。`--table` 不配 `--check` 時，只要有一個長度不同就回傳 1；已經確認過的差異寫在預期清單裡，所以平常要兩個一起用。

```powershell
dist/ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt --table protocol/packet_lengths_20260219.txt
dist/ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt
dist/ro_client.exe --mount-check $work/mounts.tsv
```

### 2.15 測試：線上動作

全部需要 `--online`，預設都是不做。除了 `--auto-attack` 和 `--auto-pickup` 會一直做，其他每個動作在一次執行裡只做一輪。

戰鬥、角色與聊天：

| 寫法 | 作用 | 要配合的條件 |
| --- | --- | --- |
| `--auto-attack` | 每 0.5 秒點最近的魔物，死亡 3 秒後回儲存點 | — |
| `--auto-pickup` | 點最近的地上物品 | 和 `--auto-attack` 一起用時先撿再打 |
| `--sit-test 秒` | 進場後坐下，過這麼久站起來 | 同時有 `--walk-to` 時，站起來才走 |
| `--respawn-test` | 死亡視窗出現 1.5 秒後按「回到儲存點」 | — |
| `--stat-test N` | 按一次那項能力的「+」。13～18 是 STR、AGI、VIT、INT、DEX、LUK，219～224 是 POW 到 CRT 的特性 | `--status`，而且有剩餘點數 |
| `--chat-test 文字` | 進場後送出聊天或指令。多句用 `\|\|` 隔開，每句間隔 2 秒；空的一句也佔 2 秒，可以拿來等 | — |
| `--whisper-test 名字:文字` | 進場後送一則密語 | — |

技能：

| 寫法 | 作用 | 要配合的條件 |
| --- | --- | --- |
| `--skill-up-test ID` | 按一次那個技能的「+」 | `--skills`，有技能點 |
| `--skill-use-test ID` | 連點那個技能，要目標時點最近的魔物 | `--skills` |
| `--skill-ground-test ID:DX,DY[\|ID:DX,DY...]` | 進場 3 秒後開始，依序在離自己 DX、DY 的格子用地面技能，每次隔 3 秒，用 `\|` 分開 | — |
| `--skill-tab-test N` | 點一次樹狀檢視的第 N 個分頁，0 是初心者 | `--skills --skill-tree` |
| `--skill-toggle-test` | 點一次清單／技能樹切換按鈕 | `--skills` |
| `--skill-scroll-test` | 在技能視窗上把滾輪往下滾一格 | `--skills` |
| `--skill-hotkey-test ID` | 把技能拖到 F1，1.5 秒後按 F1 | `--skills` |
| `--guild-skill-test ID` | 點一次那個公會技能的「+」 | 公會視窗要開著，例如加 `--guild-test 1` |

物品、倉庫與手推車。`--equip-test`、`--drop-test`、`--hotkey-test`、`--storage-test`、`--cart-test` 會自動打開背包：

| 寫法 | 作用 | 要配合的條件 |
| --- | --- | --- |
| `--use-test 物品ID` | 連點背包裡的物品一次 | `--inventory` |
| `--equip-test 物品ID` | 穿、脫共切換兩次，隔 1.5 秒 | — |
| `--drop-test 物品ID` | 把物品拖出背包，丟 1 個 | — |
| `--hotkey-test 物品ID` | 把物品拖到 F1，再按 F1 | — |
| `--storage-test 物品ID` | 存 1 個進倉庫、拿回來、關掉倉庫 | 倉庫要另外打開，例如 `--chat-test "\|\|\|\|@storage"` |
| `--cart-test 物品ID` | 放 1 個進手推車再拿回來 | 角色有手推車 |
| `--storage-cart-test 物品ID` | 把 1 個從背包放進手推車，倉庫打開後在手推車和倉庫之間來回一次 | 有手推車；倉庫要另外打開 |

NPC 與商店：

| 寫法 | 作用 | 要配合的條件 |
| --- | --- | --- |
| `--npc-test 名字[:1,2,...]` | 點名字含這段文字的 NPC，照順序選選單（從 1 開始），選完就取消 | NPC 在視野內 |
| `--npc-input 值[\|值...]` | NPC 要輸入數字或文字時依序填，用 `\|` 分開，沒給就填 `1` | `--npc-test` |
| `--shop-test buy\|sell:物品ID:數量` | 商店打開後買或賣這個物品。格式在啟動時檢查，不對就以 1 結束 | 通常配 `--npc-test` 打開商店 |
| `--vend-test 價格` | 露天商店設定出現後，把手推車第一項全部用這個單價上架 | `--skills --skill-use-test 41` |
| `--vend-buy-test 數量` | 看到露天商店招牌 3 秒後點進去，買第一項 | — |
| `--buystore-test 物品ID[,價格]` | 開收購商店，收 2 個這個物品。價格沒給是 1 | `--inventory --use-test 12548` |
| `--buystore-sell-test 數量` | 看到收購商店招牌 3 秒後點進去，賣第一項 | — |
| `--store-search-test` | 商店搜尋結果出現 1.5 秒後點第一項 | 先開搜尋 |

社交，值是 `1` 接受、`0` 拒絕：

| 寫法 | 作用 | 要配合的條件 |
| --- | --- | --- |
| `--party-test 0\|1` | 回答組隊邀請，並打開隊伍視窗 | — |
| `--friend-test 0\|1` | 回答好友邀請，並打開好友視窗 | — |
| `--guild-test 0\|1` | 回答公會邀請和同盟請求，並打開公會視窗 | — |
| `--family-test 0\|1` | 回答求婚和收養的詢問 | — |
| `--trade-test 物品ID\|0` | 接受交易，放上 1 個這個物品（0 是不放），確定後完成交易 | 大於 0 時自動打開背包 |
| `--room-test` | 看到聊天室招牌 3 秒後點進去，8 秒後離開 | — |
| `--room-pass-test 密碼` | 上面那個聊天室的密碼 | `--room-test` |

### 2.16 測試：技能全測

`--skill-sweep` 讓一個角色依計畫表把每個職業的技能用過一輪。它會送 GM 指令（換職業、傳送、叫魔物），所以帳號要有 GM 權限，只能用在自己的測試伺服器。計畫表用 `tools/testing/skill_sweep_list.py` 產生，平常透過 `tools/testing/skill_sweep.py` 執行，client 中斷時它會重開並從停下的地方接著跑。以下都要 `--online`。

| 寫法 | 預設 | 作用 |
| --- | --- | --- |
| `--skill-sweep PLAN.tsv` | 無 | 開始全測。計畫裡沒有要做的項目時以 1 結束 |
| `--sweep-out DIR` | `.` | 輸出資料夾。已經在 `DIR/raw.tsv` 裡的項目會跳過。沒給 `--event-log` 時，事件寫到 `DIR/events.jsonl` |
| `--sweep-jobs 4,8,...` | 全部 | 只測這些職業 ID |
| `--sweep-skills 41,50,...` | 全部 | 只測這些技能 ID |
| `--sweep-limit N` | `0`，不限 | 最多測幾項 |
| `--sweep-spot MAP,X,Y` | `prt_fild08,170,370` | 在哪裡測 |
| `--sweep-mob ID` | `2410` | 當目標的魔物 |
| `--sweep-mob-at DX,DY` | `0,0` | 魔物相對於角色的位置 |
| `--sweep-ally 名字` | 無 | 當隊友目標的角色 |
| `--sweep-party 名字` | 有 `--sweep-ally` 時是 `SkillSweep` | 隊伍名稱 |
| `--sweep-stay 1` | `0` | 測完不關程式 |
| `--sweep-motion-shots MS,MS,...` | 無 | 施放後在這些時間點另外截圖，看動作用 |
| `--sweep-partner MAP,X,Y` | 無 | 讓這個 client 當隊友：自動接受組隊、站在這一格、死了自動復活。**這個選項不和 `--skill-sweep` 一起用**，要另外開一個 client，帳號也要能用 GM 指令 |

所有 `--sweep-` 開頭的選項都要帶一個值。拼錯名字時，只有同時給 `--skill-sweep` 才會在 stderr 看到 `unknown option`。

```powershell
# 隊友（第二個帳號）
dist/ro_client.exe --online --user tester2 --password tester --no-prefs --sweep-partner prt_fild08,172,370
# 主角只測兩個技能
dist/ro_client.exe --online --user tester --password tester --no-prefs --skill-sweep $work/plan.tsv --sweep-out $work/sweep --sweep-ally Tester2 --sweep-skills 28,34
```


## 3. `ro_studio`

原始碼：`ro_studio/src/main.cpp`。介面操作見 [103 §3](103-tools-usage.md#3-ro_studio資源瀏覽紙娃娃物品列表)。

```powershell
# 直接打開，載入上次的資源
dist/studio/ro_studio.exe
# 用物品 ID 穿裝備
dist/studio/ro_studio.exe --doll 4008,5,0,0,0,0,0,0,0,0 --equip 2254,1163
# 匯出 8 個方向的動作
dist/studio/ro_studio.exe --doll 1,5,0,0,0,0,0,0,2,0 --head-direction 1 --export-sequence $work/swordman_sit
# 打開物品列表並過濾
dist/studio/ro_studio.exe --tab 2 --item-filter 天使
```

| 寫法 | 預設 | 作用 |
| --- | --- | --- |
| `SOURCE...` | 自動載入 | GRF 或資料夾，後面的優先 |
| `--appearance FILE` | 自動載入 | 外觀表 JSON |
| `--no-auto-load` | 會自動載入 | 不載入上次的資源，也不搜尋 |
| `--tab N` | `0`；自動載入成功後是 `1` | 開哪個分頁：0 資源瀏覽、1 紙娃娃、2 物品列表 |
| `--preview PATH` | 無 | 選取並預覽這個 GRF 內路徑 |
| `--doll 欄位` | 無 | `職業,髮型,上頭飾,中頭飾,下頭飾,武器,盾,披風,動作,方向[,female]`。頭飾到披風填外觀 ID；沒寫的欄位是 0。會切到紙娃娃分頁 |
| `--head-direction N` | `0` | 頭部轉向：0 正面、1 右轉、2 左轉。只有配 `--doll` 才有作用 |
| `--equip ID,ID,...` | 無 | 用**物品 ID** 穿裝備，在 `--doll` 之後套用。會切到紙娃娃分頁 |
| `--item-filter 文字` | 無 | 物品列表的過濾文字 |
| `--export-sequence DIR` | 無 | 把目前動作的 8 個方向每一格存成 PNG，然後結束。同時給 `--screenshot` 時不會截圖 |
| `--screenshot FILE.png` | 無 | 0.5 秒後存視窗截圖，然後結束 |
| `--help`、`-h`、`-?`、`--help-all` | — | 列出參數 |

`--tab` 在 `--doll`、`--equip` 之後套用，所以同時給時以 `--tab` 為準。

自動載入只在 `SOURCE`、`--appearance`、`--no-auto-load` **三個都沒給**時進行：先試上次載入過的路徑（Windows 記在 `HKCU\Software\ro-research\ro_studio`），不在了才照 [§1.3](#13-自動找檔案) 搜尋。只給 `--appearance` 的話不會載入 GRF，要一起給來源。命令列給的路徑不會被記住。

結束碼：0 正常；1 是不認得的選項、截圖存不了，或 `--export-sequence` 一張都沒寫出來。`ro_studio` 是視窗程式，在 PowerShell 裡要用 `Start-Process -Wait -PassThru` 才拿得到結束碼。

## 4. `ro_grf_tool`

原始碼：`tools/src/grf_tool.cpp`。

```powershell
build/tools/Release/ro_grf_tool.exe info assets/twro/data.grf
build/tools/Release/ro_grf_tool.exe extract assets/twro/data.grf data/prontera.rsw $work/prontera.rsw
build/tools/Release/ro_grf_tool.exe pack $work/my.grf $work/texture_only --prefix data/ --level 0
build/tools/Release/ro_grf_tool.exe map-textures --grf assets/twro/data0.grf --grf assets/twro/data.grf --map prontera
```

| 子命令 | 作用 |
| --- | --- |
| `info ARCHIVE` | 印出版本、檔案數，以及略過的壞項目 |
| `list ARCHIVE` | 每行印一個 GRF 內路徑 |
| `verify ARCHIVE [VIRTUAL_PATH]` | 解壓每個檔案（或只驗指定的那一個）確認讀得出來 |
| `extract ARCHIVE VIRTUAL_PATH OUTPUT` | 解出一個檔案。`OUTPUT` 已經存在就停止，不覆蓋 |
| `pack OUTPUT DIRECTORY [選項]`、`pack OUTPUT --list FILE [選項]` | 打包成 GRF。`OUTPUT` 已經存在就停止 |
| `map-textures --grf ARCHIVE... (--map NAME... \| --all-maps) [選項]` | 列出地圖用到的材質 |
| `--help` | 印出用法，要單獨使用 |

`pack` 的選項：

| 寫法 | 預設 | 作用 |
| --- | --- | --- |
| `--prefix PREFIX` | 無 | 加在每個 GRF 內路徑前面。只能配 `DIRECTORY`，和 `--list` 一起用會報錯 |
| `--list FILE` | 無 | 照清單打包：每行「磁碟路徑、Tab、GRF 內路徑」，UTF-8。不能再給 `DIRECTORY` |
| `--version 0x300\|0x200` | `0x300` | GRF 版本。`0x200` 的資料不能超過 4 GiB |
| `--level N` | `6` | 壓縮等級 0～9，0 是不壓縮 |

`map-textures` 的選項：

| 寫法 | 預設 | 作用 |
| --- | --- | --- |
| `--grf ARCHIVE` | 必填 | 可給多個，後面的優先 |
| `--map NAME` | — | 地圖名稱，可給多個。和 `--all-maps` 二選一 |
| `--all-maps` | — | GRF 裡的每一張地圖 |
| `--extract DIR` | 不解出 | 把材質解到 `DIR`，已經有的跳過 |
| `--per-map FILE` | 不寫 | 另外寫出每張地圖各自用到的材質 |

結束碼：0 成功；1 是讀寫錯誤、`verify` 有失敗或略過的項目，或 `--map` 指定的地圖載不起來（`--all-maps` 載不起來的只印出來，不影響結束碼）；2 是參數錯誤。行為細節和輸出格式見 [103 §6](103-tools-usage.md#6-ro_grf_toolgrf-檢視解出與打包)。

## 5. `ro_lub_dump`

原始碼：`tools/src/lub_dump.cpp`。把編譯過的 Lua 5.1 資料表跑一次，結果印成 JSON。

```powershell
build/tools/Release/ro_lub_dump.exe assets/twro/System/iteminfo_new.lub > $work/iteminfo.json
build/tools/Release/ro_lub_dump.exe --grf assets/twro/data.grf "data/luafiles514/lua files/datainfo/accessoryid.lub" "data/luafiles514/lua files/datainfo/accname.lub"
build/tools/Release/ro_lub_dump.exe --record InsertEvolutionRecipeLGU --record InsertPetAutoFeeding assets/twro/System/PetEvolutionCln.lub
```

Windows 內建的 PowerShell 5.1 用 `>` 存檔會變成 UTF-16，後面的程式可能讀不懂。要存檔請用 PowerShell 7，或在 cmd 裡執行。

| 寫法 | 作用 |
| --- | --- |
| `INPUT.lub...` | 依序在同一個環境執行，被依賴的放前面 |
| `--grf ARCHIVE` | 後面的路徑都從這個 GRF 讀。**一定要是第一個參數** |
| `--stub NAME` | 先定義全域表 `NAME`，裡面每個函式都什麼也不做。給會呼叫遊戲函式的 LUB 用，不會輸出 |
| `--record NAME` | 先定義全域函式 `NAME`，把每次呼叫的參數記下來，輸出在 `NAME` 底下。有用這個選項時，LUB 如果定義了 `main` 也會呼叫它 |
| `--number NAME VALUE` | 先定義全域數字 `NAME` |

`--stub`、`--record`、`--number` 可以重複，依出現的順序處理，要寫在用到它們的 LUB 前面。

執行上限：記憶體 1 GiB、1000 萬個指令、表格巢狀 40 層、400 萬個值。超過就停下來。

結束碼：0 成功；1 讀檔、執行或參數有錯；2 沒有給任何 LUB。沒有 `--help`，不帶參數執行會印出用法。

## 6. `ro_connect_test`

原始碼：`tools/src/connect_test.cpp`。登入、選角、進地圖、停留，然後統計收到的封包。

```powershell
build/tools/Release/ro_connect_test.exe
build/tools/Release/ro_connect_test.exe --port 7900 --stay 5 --verbose
build/tools/Release/ro_connect_test.exe --char Tester --stay 30 --reconnect 2
```

| 寫法 | 預設 | 範圍 | 作用 |
| --- | --- | --- | --- |
| `--host 位址` | `127.0.0.1` | — | login server |
| `--port N` | `6900` | 1～65535 | login server 的 port |
| `--user 帳號`、`--password 密碼` | `tester`、`tester` | — | 帳號密碼 |
| `--char 名稱` | 第一個角色 | — | 要選的角色 |
| `--stay 秒` | `15` | 0～86400 | 進地圖後停留多久 |
| `--reconnect N` | `0` | 0～10000 | 結束後再重新登入 N 次 |
| `--reconnect-wait 秒` | `15` | 0～86400 | 每次重新登入前等多久。rAthena 會把斷線的角色留 10 秒，太短會收到「仍在線上」 |
| `--packet-lengths FILE` | 照 [§1.3](#13-自動找檔案) 找 | — | 封包長度表。也讀得懂 roBrowserLegacy 的 `packets*_len_*.js` 和 Hercules 的 `packets*_len_*.h` |
| `--verbose` | 關 | — | 印出每個封包的 ID 和長度 |
| `--help`、`-h` | — | — | 印出用法 |

結束碼：0 是每一輪都進到地圖，或 `--help`；1 是有任何一輪失敗、缺值、數字超出範圍；2 是不認得的選項，或找不到封包長度表。

## 7. `ro_appearance_audit`

原始碼：`tools/src/appearance_audit.cpp`。沒有選項，參數都是必填：

```text
ro_appearance_audit APPEARANCE.json REPORT.tsv ARCHIVE_OR_DIRECTORY...
```

```powershell
# 用全部的 GRF
build/tools/Release/ro_appearance_audit.exe build/appearance_db.json $work/audit.tsv assets/twro/data0.grf assets/twro/data.grf
# 多疊一個自己的資料夾
build/tools/Release/ro_appearance_audit.exe build/appearance_db.json $work/audit.tsv assets/twro/data0.grf assets/twro/data.grf $work/my_sprites
```

| 參數 | 作用 |
| --- | --- |
| `APPEARANCE.json` | 外觀表 |
| `REPORT.tsv` | 物品明細的輸出檔 |
| `ARCHIVE_OR_DIRECTORY...` | GRF 或資料夾，後面的優先 |

結束碼：0 沒有問題；1 是有檔案、角色或物品檢查失敗，或執行出錯；2 是參數不足。報告欄位見 [103 §8](103-tools-usage.md#8-ro_appearance_audit外觀稽核)。

## 8. `ro_map_survey` 與 `ro_map_media_scan`

原始碼：`ro_core/tests/manual_map_survey.cpp`、`ro_core/tests/manual_map_media_scan.cpp`。兩支都沒有 `--` 選項。

```powershell
build/ro_core/Release/ro_map_survey.exe
build/ro_core/Release/ro_map_media_scan.exe
build/ro_core/Release/ro_map_media_scan.exe assets/twro prontera
```

| 程式 | 參數 | 作用 |
| --- | --- | --- |
| `ro_map_survey` | `[ASSET_DIRECTORY]`，預設 `assets/twro` | 把每張地圖載入一次，統計缺檔和解析失敗。資料夾裡一定要有 `data0.grf` 和 `data.grf`，`event.grf` 不會掛載 |
| `ro_map_media_scan` | `[ASSET_DIRECTORY [MAP]]`，預設 `assets/twro`、全部地圖 | 列出地圖上的環境音和會捲動的貼圖。給了 `MAP` 時，另外印出每一個的位置和 GAT 格子。`data0.grf`、`event.grf`、`data.grf` 有哪個就掛哪個 |

預設路徑是相對於目前的工作目錄，所以要在 `<repo>` 執行。結束碼：0 跑完（有地圖載不起來也算）；1 執行出錯。

## 9. `ro_city_viewer` 與 `ro_city_export`

原始碼：`ro_city/viewer/main.cpp`、`ro_city/export/main.cpp`。3D 重製地圖怎麼做出來，見 [242](../2-dev/24-city/242-payon-city-build-and-use.md)。

```powershell
# 從 GRF 匯出原版地圖和可走格
build/ro_city/Release/ro_city_export.exe assets/twro payon $work/payon
# 開視窗看匯出的原版地圖，畫出可走格
build/ro_city/Release/ro_city_viewer.exe $work/payon/payon_original.glb --walk $work/payon/payon.walk --grid
# 重製版和原版對照，按 Tab 切換
build/ro_city/Release/ro_city_viewer.exe assets/city/payon.glb --original $work/payon/payon_original.glb --walk $work/payon/payon.walk
# 截一張下雨的傍晚
build/ro_city/Release/ro_city_viewer.exe assets/city/payon.glb --cell 155,180 --time 18:30 --weather rain --at 40 --shot $work/rain.png
```

### 9.1 `ro_city_viewer`

地圖檔必填：`CITY.glb`，或打包檔裡的地圖 `ARCHIVE.grf/MAP.glb`。

| 寫法 | 預設 | 作用 |
| --- | --- | --- |
| `--original FILE` | 無 | 原版地圖的 `.glb`，按 Tab 對照 |
| `--walk FILE` | 無 | `ro_city_export` 寫出的可走格 |
| `--view game\|top\|free` | `game` | 視角：遊戲鏡頭、俯視、自由移動 |
| `--cell X,Y` | 地圖中央 | 看哪一格 |
| `--yaw 角度`、`--pitch 角度`、`--distance 距離` | `0`、`50`、`400` | 鏡頭 |
| `--size WxH` | `1920x1200` | 視窗或圖片大小，每邊 64～8192 |
| `--time auto\|H:MM` | `auto` | 時刻，`auto` 是半小時過完一天。有 `--shot`、`--bench` 或 `--check-numbers` 時預設固定在 9:42 |
| `--weather auto\|clear\|cloudy\|rain\|snow\|fog` | `auto` | 天氣。有 `--shot`、`--bench` 或 `--check-numbers` 時預設 `clear` |
| `--at 秒` | `0` | 水波、雲和雨走到第幾秒，截圖用 |
| `--aa 1\|2` | `2` | 反鋸齒倍率，1 是關掉加強 |
| `--shot FILE.png` | 無 | 畫一張圖後結束 |
| `--bench N` | 無 | 畫 N 格，印出平均時間後結束 |
| `--check-numbers N` | 無 | 畫 N 個時刻，數出值是 NaN 或無限大的像素後結束，有的話結束碼是 1。這種像素在 client 的光暈裡會變成黑塊，見 [243](../2-dev/24-city/243-sky-and-weather.md) |
| `--show-original` | 關 | 一開始就顯示原版，配 `--original` |
| `--grid` | 關 | 畫出可走格，配 `--walk` |
| `--no-person` | 畫 | 不畫站在地圖上的人 |
| `--no-shadows` | 畫 | 不畫影子 |
| `--no-lamp-shadows` | 畫 | 不畫路燈照出的影子 |
| `--no-fade` | 會淡出 | 擋住人的建築不變淡 |
| `--no-ui` | 顯示 | 不顯示控制面板 |

開著視窗時，每 0.5 秒檢查一次檔案，有變就重新載入。結束碼：0 正常；1 執行出錯；2 參數錯誤或沒給檔案，會印出用法。沒有 `--help`。

### 9.2 `ro_city_export`

```text
ro_city_export TWRO_DIR MAP OUT_DIR [HD_PACK.grf]
```

| 參數 | 作用 |
| --- | --- |
| `TWRO_DIR` | 放 GRF 的資料夾 |
| `MAP` | 地圖名稱 |
| `OUT_DIR` | 輸出資料夾，寫出 `<MAP>_original.glb`、`<MAP>.walk`、`<MAP>_source.json`、`<MAP>_floor.txt`（原版畫在地面上的色光，給 `town_light.py` 用） |
| `HD_PACK.grf` | 可省略，改用 HD 材質包的貼圖 |

結束碼：0 成功；1 出錯；2 參數不足。輸出含有遊戲原圖，只能留在自己的電腦。

## 10. 手動測試工具

都在 `build/ro_client/Release/`，不會裝進 `dist/`。

### 10.1 `ro_bgm_probe`

依序播放幾張地圖的背景音樂，確認選曲和換曲。原始碼：`ro_client/tests/bgm_probe.cpp`。

```powershell
$bgm = "C:/Program Files (x86)/Gravity/RagnarokOnline/BGM"
build/ro_client/Release/ro_bgm_probe.exe assets/twro/data.grf $bgm prontera
build/ro_client/Release/ro_bgm_probe.exe assets/twro/data.grf $bgm prontera:5 payon:5
```

| 參數 | 作用 |
| --- | --- |
| `DATA.GRF` | 含 `data/mp3nametable.txt` 的 GRF |
| `BGM_DIR` | 放 MP3 的資料夾 |
| `MAP[:SECONDS]...` | 地圖和播放秒數，沒寫秒數是 2 |

結束碼：0 播完；1 GRF 裡沒有對照表，或音效系統起不來；2 參數不足。沒有音效裝置時還是會跑完，印出 `device none`。

### 10.2 `ro_twro_text_replay`

拿錄下來的 NPC 對話，用中文對照表跑一次，列出換完還有英文的句子。原始碼：`ro_client/tests/twro_text_replay.cpp`。說明見 [342](../3-features/34-text/342-twro-text-all.md)。

```powershell
build/ro_client/Release/ro_twro_text_replay.exe build/twro_text.tsv $work/left.tsv $work/recorded.tsv
build/ro_client/Release/ro_twro_text_replay.exe build/twro_text.tsv $work/left.tsv $work/part1.tsv $work/part2.tsv
```

| 參數 | 作用 |
| --- | --- |
| `--all` | 放在最前面。每一行都寫出來，不只還有英文的 |
| `TABLE` | `twro_text.tsv` |
| `OUT` | 輸出檔，每行「種類、Tab、英文、Tab、畫面上顯示的文字」 |
| `RECORDED...` | 錄下來的檔案，可給多個。每行「對話、Tab、選單」，由 ro_server 的 NPC 掃描程式寫出（環境變數 `RO_CRAWL_TEXT`）。要檢查全部腳本，用 `tools/twro_text/twro_text_sweep.py`，它會自己產生這個檔案 |

結束碼：0 跑完；2 參數不足或對照表讀不到。

### 10.3 `ro_gps_test`

不帶參數就是 ctest 跑的單元測試，另外有三個手動查路線的用法。原始碼：`ro_client/tests/gps_test.cpp`。GPS 的說明見 [351](../3-features/35-movement/351-gps.md)。

```powershell
build/ro_client/Release/ro_gps_test.exe
build/ro_client/Release/ro_gps_test.exe --reach build/world_info.tsv prontera
build/ro_client/Release/ro_gps_test.exe --route build/world_info.tsv prontera 156 191 payon
build/ro_client/Release/ro_gps_test.exe --walk client.gat server.gat 146 124 156 191
```

| 寫法 | 作用 |
| --- | --- |
| `--reach WORLD_INFO.tsv [MAP]` | 從 `MAP`（預設 `prontera`）出發，統計走得到哪些地圖 |
| `--route WORLD_INFO.tsv MAP X Y TO_MAP` | 印出從這一格到目標地圖的每一步 |
| `--walk CLIENT.gat SERVER.gat X Y TO_X TO_Y [NPC_X NPC_Y]` | 模擬 GPS 走到傳點。GPS 只看第一份地形，伺服器用第二份，可以多放一個 NPC。查「走到某處就不動」時用，見 [351 §11](../3-features/35-movement/351-gps.md) |

這三個選項要是第一個參數，參數數量不對時會改跑單元測試。結束碼：0 通過；1 檔案讀不到、找不到路線、模擬 180 秒還沒走到，或測試失敗。

[回使用說明](README.md)
