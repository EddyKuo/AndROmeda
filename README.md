# AndROmeda 仙女座：用 C++ 從零寫的仙境傳說（RO）客戶端

AndROmeda（仙女座）是非官方的 Ragnarok Online 客戶端，用 C++20、SDL3 和 OpenGL 從零寫成，讀 twRO（台灣仙境傳說）的遊戲資源，連到自己架的 [rAthena](https://github.com/rathena/rathena) 伺服器（PACKETVER 20260219）。介面全部是繁體中文，NPC 對話也翻成中文了。名字取自仙女座：「仙女」呼應「仙境傳說」，英文名中間藏著 RO。另外加了原版沒有的東西：GPS 自動尋路、HD-2D 畫面效果、AI 放大的 HD 材質，還有一套讓程式自動操作 client 的測試介面。

![遊戲主畫面](docs/images/hud.jpg)

> **這是愛好者專案，不是官方產品。** Ragnarok Online 是 Gravity Co., Ltd. 的商標，本專案和 Gravity、twRO 營運商都沒有關係。repo 裡沒有任何遊戲資源（GRF、圖片、音效），要自己從官方下載 twRO。本專案只連自己架的伺服器，**不能也不該拿去連官方伺服器**。截圖裡的遊戲畫面 © Gravity Co., Ltd. & Lee MyoungJin (studio DTDS)。

[和原版的差異](#和原版-twro-的差異) · [畫面與特效](#畫面與特效的改進) · [安裝與建置](#安裝與建置) · [使用方法](#使用方法) · [參與翻譯](#參與翻譯) · [授權](#授權)

## 和原版 twRO 的差異

| 項目 | 本專案 | 原版 twRO |
| --- | --- | --- |
| 引擎 | 從零寫的 C++20：`ro_core` 處理 GRF、SPR／ACT、RSW／GND／RSM、GR2 和封包；`ro_client` 用 SDL3＋OpenGL；`ro_studio` 用 Qt 6 | Gravity 的 Ragexe |
| 伺服器 | 自己架的 rAthena（repo 附 Docker Compose 設定） | 官方伺服器 |
| 封包 | PACKETVER 20260219 Main，不做封包混淆，長度表從 rAthena 標頭產生（1,309 筆） | 跟著 exe 的版本 |
| 資料 | 讀你自己的 twRO GRF，再加上從裡面產生的資料表 | 安裝包內建 |
| 中文 | rAthena 送來的是英文，client 查表換成中文。伺服器載入的 449 個 NPC 腳本都翻完了 | 伺服器直接送中文 |
| 平台 | Windows；Linux 可以建置 | Windows |

**原版沒有、本專案加的：**

| 功能 | 說明 |
| --- | --- |
| GPS 自動尋路 | 選好目的地，角色自己走過去，需要時找卡普拉付費傳送，迷宮裡會走同一張地圖的傳點 |
| 指令按鈕 | 小地圖旁的「指令」按鈕，6 類、50 個 `/` 指令，點一下就送出或填進聊天框 |
| HD-2D 畫面 | 暗角、冷暖色調、多層光暈、景深、光塵、陽光束、平滑鏡頭、NPC 對話特寫，Alt+F11 一鍵切換 |
| HD 材質包 | 用 AI 把地圖材質放大 2～4 倍，在自己電腦上產生，遊戲中可以即時開關 |
| 超取樣（SSAA） | 地圖、角色和特效用 1.5、2 或 3 倍解析度畫，再縮回視窗大小，邊緣比較平滑 |
| 視窗外觀 | 會轉的彩色光框、統一的關閉鈕、可調不透明度、跟著 Windows 顯示縮放 |
| 冷卻扇形 | 技能冷卻、施放延遲、物品冷卻都畫在快捷列上 |
| 快捷列可以拖曳 | 位置會記住 |
| 離線看地圖 | `--map prontera` 不連伺服器也能逛任何一張地圖 |
| `ro_studio` | GRF 瀏覽、紙娃娃試穿、物品列表、匯出 PNG |
| 自動測試介面 | `--control` 讓程式（或 AI 代理）讀狀態、送滑鼠鍵盤、截圖。79 個職業、1,137 個技能都用它自動施放並截圖驗證過 |

**和原版不一樣、還沒做完的：**

- 介面的行為照 [roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy) 對照實作，外觀是自己設計的，不是 twRO 的原版介面。
- 對照 roBrowserLegacy：介面元件做了 92／101 個（其餘 9 個不適用），收封包 393／563 種，送封包 263／276 種，剩下的都不適用（[覆蓋率](docs/development/ro-client-features/coverage.md)）。
- 技能 1,137 個中 897 個驗證完成，其餘被伺服器規則擋下（例如需要特定狀態）。有些特效 twRO 本身就沒有資料。
- GPS 不會搭飛空艇或船，被攻擊也不會反擊。
- 環境音沒有左右聲道，地圖是同步載入，沒有錄影重播。
- client 用的 twRO 地圖和伺服器的地圖可走格不完全一樣，偶爾送出移動伺服器不理；GPS 會自己繞開，手動走的話換個點就好。
- 大部分功能只對本機 rAthena 驗證過，沒有和官方 client 逐格比對。

## 畫面與特效的改進

### HD-2D 畫面

仿照 HD-2D 風格做的後處理和鏡頭，每一項都能單獨開關，預設全部關閉；全部關著時，畫面和原本逐像素相同。按 **Alt+F11** 或在聊天框打 `/graphics hd2d on` 一次全開。

| 原本 | HD-2D |
| --- | --- |
| ![原本的畫面](docs/images/hd2d_off.jpg) | ![HD-2D 開啟](docs/images/hd2d_on.jpg) |

| 效果 | 作用 |
| --- | --- |
| 暗角 | 畫面四個角柔和變暗 |
| 冷暖色調 | 暗部偏藍、亮部偏暖 |
| 色調映射 | 很亮的地方不會一片死白 |
| 多層光暈 | 五層光暈，法術和燈光周圍的光比較柔、範圍比較大，取代原本單層的 Bloom |
| 景深與移軸 | 角色所在的距離清楚，前後依距離模糊，畫面上下緣也稍微模糊，看起來像微縮模型 |
| HDR 場景 | 場景用浮點緩衝畫，特效疊加超過全白的部分交給光暈和色調映射處理 |
| 空氣光塵 | 角色周圍飄著小光點，白天暖白、夜晚黃綠；payon 一帶和室內地圖會自己出現 |
| 斜射陽光束 | 順著地圖的光線方向斜照的淡淡光束 |
| 平滑鏡頭 | 鏡頭柔和地跟著角色走，換地圖或傳送時直接跳過去 |
| NPC 對話特寫 | 對話時鏡頭拉近到你和 NPC 中間，會避開擋住視線的路燈和樹，擋在中間的建築變透明；對話結束回到原本的距離 |
| 受擊震動 | 被打中或打出爆擊時鏡頭輕晃 |
| 視角 | 15 度是原版，最大 30 度；調大時鏡頭自動靠近，角色大小不變，透視感變強 |

![NPC 對話特寫](docs/images/hd2d_closeup.jpg)

#### 景深

景深以角色站的位置為焦點：同一個距離的東西清楚，越往前或往後越模糊。畫面上下緣再多糊一點，模仿移軸鏡頭，整張地圖看起來像桌上的微縮模型。名字、血條和視窗最後才畫，不會跟著糊。

![拉遠：遠處的城牆和最前面的樹都糊掉，只有角色那一圈清楚](docs/images/hd2d_dof_far.jpg)

| 中距離 | 拉近 |
| --- | --- |
| ![中距離：角色身邊的樹清楚，右下前景的樹糊掉](docs/images/hd2d_dof_mid.jpg) | ![拉近：角色清楚，上方的路和右下的樹糊掉](docs/images/hd2d_dof_near.jpg) |

焦點跟著鏡頭走，滾輪拉遠拉近都對在角色身上；NPC 對話特寫時改對在你和 NPC 中間。在聊天框打 `/graphics dof on` 單獨打開，或按 Alt+F11 跟其他 HD-2D 效果一起開。`/graphics` 視窗的「HD-2D」分頁有三個滑桿可以調：

| 滑桿 | 指令 | 預設 | 作用 |
| --- | --- | --- | --- |
| 模糊強度 | `/graphics dofStrength 0~1` | 0.3 | 最糊的地方糊到什麼程度 |
| 光圈（景深淺） | `/graphics dofAperture 0~1` | 0.35 | 越大，清楚的範圍外越快變糊 |
| 移軸（上下） | `/graphics dofTilt 0~1` | 0.15 | 畫面上下緣額外模糊的量 |

景深開著時超取樣不作用（見[超取樣](docs/development/ro-client-features/supersampling.md) §4）。

每個效果的參數、指令和實測數據見 [HD-2D 畫面](docs/development/ro-client-features/hd2d.md)。

### HD 材質包

用 AI 模型（4x-PBRify_RPLKSRd_V3，CC0）把地圖的地面和建築材質放大 2～4 倍，另外打包成一個 GRF 放在 `assets/hd/`。client 讀材質時先找它，原本的 `data.grf` 不動。設定視窗（Alt+O）的「HD 材質」可以在遊戲中即時開關，不用重新連線。

| 原本（局部放大 2 倍） | HD 材質包（同一處） |
| --- | --- |
| ![原本的材質](docs/images/hd_pack_off.jpg) | ![HD 材質包](docs/images/hd_pack_on.jpg) |

全部 1,077 張地圖的包約 2 GB，用一張 GPU 大約 43 分鐘做完。**材質包是 Gravity 素材的衍生物，只能在自己電腦上產生，不能散佈。** 本 repo 只附產生工具（`tools/hd/build_hd_pack.py`），做法見 [HD 材質包](docs/development/hd-texture-pack.md)。

### 其他畫面和特效

- **技能特效**：STR、ACT 和程式繪製的特效都實作了，連同施法圓陣、彈道、地面單位、狀態光環。離線掃過整張特效表 1,922 個特效。修了一個 roBrowserLegacy 不會遇到的混色問題（`DST_ALPHA`，它的 WebGL 畫布沒有 alpha 通道），不少原本只剩深色方塊的特效因此正常顯示（[skill-fx](docs/development/ro-client-features/skill-fx.md)）。
- **地圖**：RSM／RSM2 模型動畫、水面波動、霧、光照貼圖、地形平滑法線、角色腳下陰影；擋住角色的建築會淡出。
- **天氣與畫面效果**：雨、雪、櫻花、落葉、煙火、八種雲，以及中毒、黑暗、幻覺的畫面效果。
- **99 級光環**：完整、簡化、關閉三種。
- **高解析度**：介面跟著 Windows 顯示縮放，文字用 TrueType 畫，高 DPI 螢幕也清楚。
- **多重取樣抗鋸齒**：模型和地形邊緣比較平滑，開後處理時也保留。

## 安裝與建置

### 1. 準備 twRO 資源

到 GNJOY 官網下載 twRO 安裝包，裝好或解開後，把檔案放成這樣：

```text
assets/twro/
  data0.grf
  data.grf
  event.grf                  # 有才放
  System/
    iteminfo_new.lub
  BGM/                       # 選配，背景音樂
```

`assets/` 整個在 `.gitignore` 裡，不會被 commit。不用 Windows 安裝程式解開安裝包的方法見 [twRO 安裝包解包](docs/research/foundations/08-grf-extraction-tools.md) §5。

### 2. 從原始碼建置

需要：

- Visual Studio 2022（C++ 桌面開發）、CMake 3.23 以上、Python 3；
- vcpkg 的 `zlib`、`nlohmann-json`（`x64-windows`）；
- 要建 `ro_studio` 再加 Qt 6.5 以上（Windows 上用 6.8.1 驗證過）。

```powershell
git clone --recurse-submodules https://github.com/EddyKuo/AndROmeda.git
Set-Location AndROmeda

cmake -S . -B build -G "Visual Studio 17 2022" -A x64 `
  -DCMAKE_TOOLCHAIN_FILE=<vcpkg>/scripts/buildsystems/vcpkg.cmake `
  -DRO_BUILD_CLIENT=ON -DRO_BUILD_STUDIO=ON -DRO_BUILD_LUB_TOOLS=ON `
  -DCMAKE_PREFIX_PATH=<Qt>/6.8.1/msvc2022_64
cmake --build build --config Release -j 16
ctest --test-dir build -C Release
cmake --install build --config Release --prefix dist
```

`<vcpkg>`、`<Qt>` 換成你的安裝位置。裝好後執行檔、DLL 和封包長度表都在 `dist/`，不用設定 `PATH`。Linux 也能建置（GCC 13、Qt 6.5 以上）。每個選項和常見錯誤見 [建置指南](docs/guides/25-build-server-and-client.md)。

`upstream/` 是九個參考專案的 Git submodule（rAthena、roBrowserLegacy 等），產生資料表和架伺服器時會用到，只讀不改。

### 3. 產生 client 用的資料表

職業、物品、技能、怪物、NPC 的名稱都從你的 twRO 資源取出，再對 rAthena 的資料庫補上 ID：

```powershell
python tools/datagen/build_appearance.py `
  --grf-tool dist/ro_grf_tool.exe --lub-tool dist/ro_lub_dump.exe `
  --tables assets/twro/data.grf --job 0:초보자 `
  --job-reference upstream/roBrowserLegacy/src/DB/Jobs --status-reference upstream/roBrowserLegacy/src/DB/Status `
  --effect-reference upstream/roBrowserLegacy/src/DB `
  --skill-effect-extra upstream/rustnarok-client/src/fx/effects.txt `
  --status-effect-extra upstream/rustnarok-client/src/fx/effects.txt `
  --item-info assets/twro/System/iteminfo_new.lub `
  --item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/Hercules/db/re/item_db.conf `
  assets/twro/data0.grf assets/twro/data.grf > build/appearance_db.json

python tools/twro_text/build_twro_text.py --lub-tool (Resolve-Path dist/ro_lub_dump.exe) `
  --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena `
  --out build/twro_text.tsv --report build/twro_text_missing.tsv
```

外觀表 `appearance_db.json` 一定要有。沒有 `twro_text.tsv` 時，怪物、NPC 和對話會照伺服器原文顯示英文。任務、寵物、附魔、世界地圖等其他表用 `tools/datagen/build_*.py` 產生，看你要用哪些功能，參數見 [工具手冊](docs/guides/12-tools-usage.md) §5–§7。

### 4. 啟動本機伺服器

`server/` 是 Docker Compose 設定：MariaDB，加上用 `upstream/rathena/` 編出來的 rAthena（login 6900、char 6121、map 5121）。

```powershell
docker compose -f server/docker-compose.yml build rathena   # 第一次或更新 rAthena 時
docker compose -f server/docker-compose.yml up -d
docker compose -f server/docker-compose.yml logs -f rathena # 出現 Map Server is now online. 就可以連
```

測試帳號是 `tester`／`tester`。可以先用無畫面的連線測試確認登入、選角、進地圖都通：

```powershell
dist/ro_connect_test.exe --user tester --password tester --char Tester --stay 5
```

備份、重設資料庫和 GM 指令見 [建置指南](docs/guides/25-build-server-and-client.md) §2、[GM 測試指令](docs/guides/13-gm-test-command-list.md)。

### 5. 啟動 client

```powershell
dist/ro_client.exe --map prontera     # 離線逛地圖，不連伺服器
dist/ro_client.exe                    # 連本機 rAthena，從登入畫面開始
```

client 會自己往上找 `assets/twro/*.grf`、`build/appearance_db.json` 和封包長度表，在 `dist/` 裡直接雙擊也能開。連其他主機加 `--host`、`--port`，所有參數見 [工具手冊](docs/guides/12-tools-usage.md) §4。

## 使用方法

按鍵寫的是預設值，都能在快捷鍵設定（Alt+O →「快捷鍵設定…」）改。

### 登入與選角

![登入畫面](docs/images/login.jpg)

1. 輸入帳號密碼，Tab 換欄位，Enter 登入。勾「記住帳號」下次會自動填好。
2. 伺服器只有一台時會直接連過去，不顯示伺服器清單。
3. 選角畫面有 15 格角色欄位，雙擊角色進遊戲，雙擊空格建立角色。刪除角色要先預約，時間到再輸入生日確認。

![選角畫面](docs/images/char_select.jpg)

遊戲中沒開視窗時按 Esc，可以回角色選擇、開設定或離開遊戲。

### 主畫面

進入地圖後固定有四塊：

- **左上基本資訊**：名字、職業、等級、經驗、HP／SP、Zeny、負重；下面兩排是開視窗的按鈕。Alt+V 切成精簡版。
- **右上小地圖**：白點是自己，粉紅點是隊友，下面一行是地圖名和座標。左邊一欄按鈕是商城、輪盤、GPS、指令。Ctrl+Tab 開關。
- **左下聊天框**：Enter 開始打字、再按 Enter 送出，↑↓ 叫出之前的訊息，F10 切換高度。
- **下方快捷列**：F1～F9，從背包或技能視窗拖上來。F12 增加排數，最多 4 排。拖空格或外框可以移動整條快捷列。

視窗拖標題列移動，位置會記住。

### 移動、鏡頭與點選

| 操作 | 作用 |
| --- | --- |
| 左鍵點地面 | 走過去；按住不放一直朝滑鼠方向走 |
| 左鍵點 NPC | 對話（要在 15 格內） |
| 左鍵點魔物 | 持續攻擊，目標頭上出現黃色 ▼ |
| 左鍵點地上的物品 | 走過去撿起來 |
| 右鍵拖曳 | 轉動鏡頭；右鍵雙擊轉回正北 |
| Shift＋右鍵拖曳、Shift＋滾輪 | 調整俯角 |
| 滾輪 | 拉近、拉遠 |
| Insert | 坐下／站起 |

### GPS 自動尋路

![小地圖與左邊的按鈕](docs/images/minimap.jpg)

1. 打開導航視窗（基本資訊下的「導航」或 `/navi`），搜尋地圖、NPC 或魔物，選好目的地。
2. 按小地圖左邊的「GPS」，角色就自己走。需要跨城時會找卡普拉付費傳送，迷宮裡會走同一張地圖的傳點。
3. 再按一次「GPS」停止。也可以直接打 `/gps 地圖 x y`。

世界地圖（Alt+0）切到「點擊：傳送」後，點地圖會送出 `@warp`，要有 GM 權限。細節見 [GPS](docs/development/ro-client-features/gps.md)。

### 指令按鈕

小地圖左邊的「指令」按鈕列出 50 個可以用的 `/` 指令，分成 6 類。不用參數的點一下就送出，要參數的（例如 `/w 名字`）會先填進聊天框讓你補完。

### 視窗

![背包](docs/images/inventory.jpg)

| 按鍵 | 視窗 | 按鍵 | 視窗 |
| --- | --- | --- | --- |
| Alt+E | 背包 | Alt+0 | 世界地圖 |
| Alt+Q | 裝備 | Alt+U | 任務 |
| Alt+A | 能力值 | Alt+K | 成就 |
| Alt+S | 技能 | Alt+M | 巨集（Alt+1～9 執行） |
| Alt+Z | 隊伍 | Alt+L | 表情 |
| Alt+H | 好友 | Alt+/ | 指令說明 |
| Alt+G | 公會 | Alt+O | 設定 |
| Alt+W | 手推車 | Alt+P | 截圖 |
| Alt+J、Alt+R、Ctrl+R | 寵物、生命體、傭兵 | Ctrl+B、Ctrl+G | 銀行、氏族 |
| Alt+F11 | HD-2D 一鍵開關 | | |

再按一次同一個鍵、按 X 或 Esc 就關掉。完整 84 項按鍵見 [快捷鍵對照表](docs/archive/ro-client-features/hotkeys.md)。

**背包**：分道具、裝備、其他、最愛四頁。雙擊使用或穿上，拖到地上丟掉（一疊會先問數量），拖到快捷列放好，右鍵看物品資訊或比較裝備。滑鼠停在物品上會顯示名稱和物品說明，裝備視窗裡穿著的物品也一樣；說明太長時只列前面幾行，完整內容按右鍵看。

**技能**：清單模式按「+」升級、雙擊使用；要選目標的技能點魔物或地面施放，Esc 取消。「技能樹」模式每個職業一個分頁，滑鼠停在技能上會標出前置技能。

![技能樹](docs/images/skill_tree.jpg)

**世界地圖**：切換米德加爾特、東方王國、南方地區、異世界四張圖，滑鼠停在地區上顯示地名，可以一起列出那裡的魔物，點一下開始導航。

![世界地圖](docs/images/world_map.jpg)

**隊伍、好友、公會**：主要用聊天指令，沒加入時視窗上就寫著要打什麼，例如 `/organize 隊名`、`/invite 名字`、`/friend 名字`、`/guild 公會名`。

### NPC、商店、倉庫、交易

![NPC 對話](docs/images/npc_dialog.jpg)

- **對話**：點「下一步」或按 Enter 看下一頁；出現選單時點選項或用 ↑↓＋Enter；最後按「關閉」。對話裡換了顏色的地點或物品可以點，地點會打開導航。請照 NPC 給的按鈕把對話走完，中途按 Esc 關掉，伺服器的腳本不一定會跟著結束。
- **商店**：先選「購買」或「賣出」，點一列輸入數量放進購物車，最後一次送出。錢不夠時合計變紅。
- **倉庫**：跟卡普拉職員選「使用倉庫」。倉庫開著時在背包雙擊就存入，在倉庫雙擊就取出。
- **交易**：站在對方 2 格內打 `/trade 名字`，雙方放好物品和 Zeny，都按「確定」再按「交易」才會交換。

![商店購買清單](docs/images/shop_buy.jpg)

### 聊天與表情

| 輸入 | 作用 |
| --- | --- |
| 直接打字 | 一般聊天 |
| `/w 名字 內容` | 密語 |
| `%內容`、`$內容` | 隊伍、公會頻道 |
| `/!`、`/?`、`/ho` 等 | 表情，完整列表在表情視窗（Alt+L） |
| `/chatroom 標題` | 開聊天室 |
| `/bgm`、`/sound`、`/fog`、`/aura` | 背景音樂、效果音、霧、光環開關 |
| `@` 開頭 | GM 指令（要有權限） |

### 設定

![設定視窗](docs/images/settings.jpg)

設定視窗（Alt+O）可以調音量、霧、地面陰影、地圖特效、99 級光環、介面縮放（自動或 100～200%）、視窗不透明度（50～100%）、天氣（雨、雪、櫻花等的開關）、HD 材質、超取樣（關、1.5x、2x、3x；開景深時不作用）、生命體和傭兵的自動戰鬥、密語視窗。「快捷鍵設定…」可以改每個按鍵。

畫面設定在聊天框打 `/graphics` 打開，第三頁是 [HD-2D](#hd-2d-畫面) 的各項開關。

設定存在 `%APPDATA%\ro-research\ro_client\preferences.ini`。

### `ro_studio`：資源瀏覽、紙娃娃、物品列表

雙擊 `dist/ro_studio.exe`，會自己找 `assets/twro/` 和外觀表。

- **資源瀏覽**：GRF 的目錄樹，預覽 SPR／ACT 動作、BMP／TGA、調色盤、GAT 可走範圍、RSM 模型資訊；右鍵「匯出原始檔…」。
- **紙娃娃**：選性別、職業、髮型、髮色、頭飾、武器、盾、披風，看 8 個方向的每個動作，匯出 PNG 或整組動作序列。
- **物品列表**：用 ID 或名稱搜尋，雙擊把物品穿到紙娃娃上。

![紙娃娃](docs/images/studio_doll.jpg)

## 參與翻譯

NPC 對話、NPC 名、怪物名和系統訊息的中文都在 `tools/twro_text/tables/*.tsv`，大部分是 AI 先翻、再人工抽查，一定還有不通順或譯錯的地方，**歡迎一起修**。每列是「類型、英文原文、中文」三欄，只要改中文那欄，改完跑一次檢查再送 PR。格式和規則見 [CONTRIBUTING.md](CONTRIBUTING.md#翻譯)。

程式的 PR 也歡迎，送之前請看 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 目錄

| 目錄 | 用途 |
| --- | --- |
| `ro_core/` | 共用核心：GRF、SPR／ACT、RSW／GND／RSM、GR2、封包編解碼、連線 |
| `ro_client/` | SDL3＋OpenGL 遊戲 client |
| `ro_studio/` | Qt 6 資源瀏覽、紙娃娃、物品列表 |
| `tools/` | 命令列工具、資料產生器、翻譯表、測試腳本、自動控制介面 |
| `protocol/` | 封包定義與封包長度表 |
| `server/` | 本機 rAthena＋MariaDB 的 Docker Compose 設定 |
| `upstream/` | 九個參考專案（Git submodule，唯讀） |
| `docs/` | 研究筆記、功能文件、驗證紀錄（[總索引](docs/README.md)） |

## 授權

本專案以 [GNU GPL 第 3 版或更新版本](LICENSE)（GPL-3.0-or-later）授權。部分程式移植自 roBrowserLegacy（GPL-3.0）和 rustnarok-client（MIT），翻譯表的英文原文來自 rAthena 的 NPC 腳本（GPL-3.0），出處和授權條文見 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

遊戲資源和從它們產生的東西（包括 HD 材質包）不在本授權範圍內，著作權屬於 Gravity Co., Ltd.，請不要放進 repo 或散佈。

感謝 [rAthena](https://github.com/rathena/rathena)、[roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy)、[rustnarok-client](https://github.com/kindraywind/rustnarok-client)、[korangar](https://github.com/vE5li/korangar)、[Hercules](https://github.com/HerculesWS/Hercules)、[OpenKore](https://github.com/OpenKore/openkore)、[Ragnarok Research Lab](https://ragnarokresearchlab.github.io/) 等專案公開的研究和程式碼。
