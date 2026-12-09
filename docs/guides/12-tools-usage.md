# 工具使用說明

從新工作區開始時，請先依 [25 Server 與 Client 建置指南](25-build-server-and-client.md) 完成環境、建置與首次登入，再查本頁的工具參數和功能細節。

這份文件說明本 repo 建出來的每一個工具怎麼用。所有工具安裝後都在 `dist/`（作法見 §1）；`cmake --install` 也會把這份文件複製成 `dist/README-tools.md`；副本裡指向其他文件的連結要到 repo 的 `docs/` 開。

[建置與安裝](#1-建置與安裝到-dist) · [準備資源](#2-準備資源) · [線上模式](#41-線上模式--online) · [本機測試伺服器](#11-測試伺服器與-ro_connect_test) · [常見問題](#10-常見問題)

功能細節及驗證見 [客戶端功能索引](../development/ro-client-features/README.md)，各分支涵蓋範圍見 [分支與文件狀態](../project/16-branch-status.md)。

| 工具 | 種類 | 用途 |
| --- | --- | --- |
| [`ro_studio.exe`](#3-ro_studio資源瀏覽紙娃娃物品列表) | 視窗程式（Qt 6） | 瀏覽 GRF 內容、試穿紙娃娃、查物品、匯出 PNG |
| [`ro_client.exe`](#4-ro_client地圖與走路) | 視窗程式（SDL3 + OpenGL） | 載入地圖，讓角色在地圖上走；加 `--online` 連 rathena |
| [`build_appearance.py`](#5-build_appearancepy產生外觀表) | 命令列（Python） | 從 twRO 資源產生外觀表 `appearance_db.json` |
| [`ro_grf_tool.exe`](#6-ro_grf_toolgrf-檢視解出與打包) | 命令列 | 看 GRF 資訊、列檔、驗證、解出單一檔案，把資料夾打包成 GRF，列出地圖用到的材質 |
| [`build_hd_pack.py`](#64-toolshdbuild_hd_packpy用-ai-放大做-hd-材質包) | 命令列（Python，需 CUDA） | 把地圖材質用 AI 放大 4 倍，打包成 HD 材質包 |
| [`ro_lub_dump.exe`](#7-ro_lub_dumplub-轉-json) | 命令列 | 把 `.lub`（編譯過的 Lua 資料表）轉成 JSON |
| [`ro_appearance_audit.exe`](#8-ro_appearance_audit外觀稽核) | 命令列 | 檢查外觀表裡每個職業、每件物品都畫得出來 |
| [`ro_map_survey.exe`](#9-ro_map_survey地圖普查) | 命令列 | 把 GRF 裡所有地圖載一遍，統計解析不了的部分 |
| [`ro_connect_test.exe`](#11-測試伺服器與-ro_connect_test) | 命令列 | 無畫面連線測試：登入 rathena、選角、進地圖、重連 |

本機資源的位置是固定的：GRF 放在 repo 的 `assets/twro/`（Git 忽略，要自己放），外觀表放在 `build/appearance_db.json`。兩個視窗程式找不到參數時都會去這兩個地方找。

## 1. 建置與安裝到 `dist/`

Windows 使用 Visual Studio 2022 與 vcpkg（x64-windows）。若啟用 Studio，還需安裝 Qt。已驗證的 Qt 版本及 configure 選項見 [建置指南](25-build-server-and-client.md)；在 Linux（WSL）建 Studio、Qt 沒有 fontconfig 時要放哪些字型，見同一份的 §3.3。以下假設已設定 `build/`。

```sh
cmake --build build --config Release            # 編譯
ctest --test-dir build -C Release --output-on-failure
cmake --install build --config Release --prefix dist
```

`--prefix dist` 可以省略，預設就是 repo 下的 `dist/`。安裝時會一起複製需要的 DLL，`ro_studio` 另外跑 `windeployqt` 把 Qt 的 DLL 與外掛放進去，所以 `dist/` 裡的程式不需要設定 `PATH` 就能執行。改了程式碼之後要重跑 `cmake --build` 和 `cmake --install`，`dist/` 才會更新。

第一次設定 `build/`（打開哪些工具）的方式見 [11-ro-core-progress.md](../project/11-ro-core-progress.md) 的「重跑核心驗證」。

`ro_client` 的背景音樂用 dr_mp3 解碼，`ro_client/CMakeLists.txt` 以 FetchContent 固定 dr_libs 的 commit `aec2dd20667f54acfdb66031217df6d240f56c52`（tag mp3-0.7.4）。第一次 configure 要能連上 GitHub；若 `build/` 是用 `-DFETCHCONTENT_FULLY_DISCONNECTED=ON` 設定的，那次要改成 `OFF`，或用 `-DFETCHCONTENT_SOURCE_DIR_DR_LIBS=<已下載的 dr_libs>` 指定來源。

## 2. 準備資源

1. 把 twRO 的 GRF（`data0.grf`、`data.grf`，有的話加 `event.grf`）和 `System/iteminfo_new.lub` 放進 `assets/twro/`。來源與版本見 [08-grf-extraction-tools.md](../research/foundations/08-grf-extraction-tools.md) §5。
2. 產生外觀表 `build/appearance_db.json`（§5）。這一步只在資源或產生器改版時需要重做。

GRF 的掛載順序有意義：**後掛的優先**，同一個檔名以後掛的那份為準。兩個視窗程式自動搜尋時的順序是 `data0.grf` → 其他（例如 `event.grf`）→ `data.grf`。本機沒有 `DATA.INI` 可以對照官方的順序，這個順序是推論。

## 3. `ro_studio`：資源瀏覽、紙娃娃、物品列表

### 3.1 啟動

直接雙擊 `dist/ro_studio.exe` 即可。不帶參數時它會自動載入：

1. 先用上次載入過的 GRF 與外觀表。路徑記在 Windows 登錄檔 `HKCU\Software\ro-research\ro_studio`；Linux 上是 `~/.config/ro-research/ro_studio.conf`。
2. 沒有記錄，或記錄的檔案已經不存在時，從執行檔所在資料夾、往上三層、目前工作目錄依序找 `assets/twro/*.grf` 與 `appearance_db.json`（或 `build/appearance_db.json`）。

載入成功後會直接切到「紙娃娃」分頁，狀態列寫出掛了幾個資源檔、用的是哪一份外觀表。

「檔案」選單：

| 項目 | 作用 |
| --- | --- |
| 掛載 GRF… | 再掛一個或多個 GRF（後掛的優先） |
| 掛載資料夾… | 把一個資料夾當資源來源，裡面的路徑對應 GRF 內的 `data/...` |
| 載入外觀表（appearance_db.json）… | 換一份外觀表 |
| 下次啟動不自動載入（清除記住的路徑） | 清掉登錄檔裡的路徑；下次啟動改成重新搜尋 |
| 結束 | 關閉程式 |

### 3.2 資源瀏覽分頁

左邊是 GRF 內容的樹狀目錄，上方的欄位可以過濾路徑，韓文和英文都能打（例如 `몸통` 或 `.rsm`）。過濾時，有檔案符合的資料夾會保留下來。點一個檔案，右邊顯示預覽和資訊：

| 副檔名 | 預覽內容 |
| --- | --- |
| `.spr`、`.act` | 同名 SPR＋ACT 一起讀；下方數字切換動作（索引＝動作 × 8＋方向），顯示該動作第一格。只有 SPR 時，數字切換圖片 |
| `.bmp`、`.tga` | 圖片與尺寸 |
| `.pal` | 256 色調色盤，排成 16 × 16 |
| `.gat` | 地圖可走範圍，綠色可走、灰色不可走，北方在上 |
| `.rsm`、`.rsm2` | 3D 模型的版本、節點、貼圖、頂點與面數（文字資訊，不畫模型） |

其他類型只顯示路徑與大小。對檔案按右鍵選「匯出原始檔…」，可以把它原封不動存到硬碟。

### 3.3 紙娃娃分頁

左邊是控制面板，右邊是畫面（滾輪放大 1～16 倍，左鍵拖曳平移）。

| 控制項 | 說明 |
| --- | --- |
| 性別、職業、職業 ID | 職業可以從清單選，也可以直接輸入 ID |
| 髮型、髮色調色盤、衣服調色盤 | 調色盤選「預設」就用 SPR 內建的顏色 |
| 上頭飾、中頭飾、下頭飾、武器、盾、披風 | 物品選單，可以打字搜尋 ID 或名稱。每個選單只列出依伺服器資料庫畫在那一格的物品。右邊唯讀的數字是換算後的外觀 ID |
| 基礎動作 | 0 站立、1 走路、2 坐下，之後依 ACT 而定 |
| 角色方向 | 轉盤，往下是 0（南，面向畫面），順時針依序是西南、西、西北、北、東北、東、東南 |
| 鏡頭方向 | 0～7，模擬鏡頭轉動；實際畫的方向是角色方向加鏡頭方向 |
| 頭部轉向 | 正面、右轉、左轉。只在站立和坐下有作用，這兩個動作只有 1 格 |
| 顯示原點與脖子錨點 | 藍色十字是腳底原點，紅色十字是脖子錨點 |

裝備的規則跟遊戲一樣：

- 佔好幾格的頭飾只畫在最高那一格（上 > 中 > 下），其他格顯示「被某物品佔用」。例如太陽神頭盔是上＋中，穿上後中頭飾選單會顯示被它佔用。
- 穿上新物品時，跟它搶同一格的物品會自動脫掉。
- 武器、盾在站立和坐下時常常沒有圖（官方 ACT 本來就是空的）。穿上時若目前動作看不到它，會自動切到第一個畫得出來的動作，狀態列會說明。

下方按鈕：上一格、播放、下一格、匯出 PNG（目前這一格）、匯出動作序列…（目前方向或 8 個方向的每一格，所有 PNG 同尺寸、腳底對齊，可以直接拼成 sprite sheet）。

### 3.4 物品列表分頁

列出外觀表裡的所有物品（twRO 共 20,799 件），有圖示的會畫出圖示。

- 上方欄位可以用物品 ID、`ClassNum` 或名稱過濾（例如 `1101`、`天使`）。
- 部位下拉選單：全部部位、某一格，或「未標部位」。部位以實際畫出的那一格為準。
- 「只列目前角色可顯示的」：只留下目前職業與性別畫得出來的物品。
- 「部位」欄寫的是伺服器資料庫（rathena，缺的由 Hercules 補）登記的位置，例如「上頭飾（同時佔中頭飾）」。
- 「目前角色可顯示」欄：綠色是畫得出來，並附上格子與外觀 ID；橘色是推論或部位未知；灰色是畫不出來，並寫出原因。

雙擊一列就把物品穿到紙娃娃上並切過去。兩邊資料庫都查不到部位的物品（247 件）會跳出選單，讓你自己選要穿在哪一格。

### 3.5 命令列參數

不加參數就是 §3.1 的自動載入。參數主要給批次匯出和截圖用。

| 參數 | 說明 |
| --- | --- |
| `來源...` | 要掛載的 GRF 或資料夾，先寫的優先順序低。有給來源時不做自動搜尋 |
| `--appearance 檔案` | 外觀表 JSON |
| `--no-auto-load` | 不自動載入 |
| `--tab N` | 開啟時顯示的分頁：0 資源瀏覽、1 紙娃娃、2 物品列表 |
| `--preview 路徑` | 在資源瀏覽選取並預覽這個 GRF 內路徑 |
| `--doll 欄位` | 紙娃娃設定，逗號分隔：`職業,髮型,上頭飾,中頭飾,下頭飾,武器,盾,披風,動作,方向`，最後可再加 `female`。頭飾到披風填的是**外觀 ID**，不是物品 ID |
| `--head-direction N` | 頭部轉向：0 正面、1 右轉、2 左轉 |
| `--equip ID,ID` | 依**物品 ID** 穿裝備，規則跟在選單裡穿一樣 |
| `--item-filter 文字` | 物品列表的過濾文字 |
| `--export-sequence 資料夾` | 把目前動作 8 個方向的每一格匯出成 PNG，然後結束 |
| `--screenshot 檔案.png` | 存一張視窗截圖，然後結束 |
| `--help` | 列出參數 |

命令列給的 GRF 和外觀表只用這一次，不會蓋掉登錄檔裡記住的路徑。

範例（在 `dist/` 裡執行）：

```bat
rem 騎士領主，髮型 5，穿天使髮圈與武器 1163
ro_studio.exe --doll 4008,5,0,0,0,0,0,0,0,0 --equip 2254,1163

rem 劍士坐下、頭往右轉，匯出 8 方向
ro_studio.exe --doll 1,5,0,0,0,0,0,0,2,0 --head-direction 1 --export-sequence D:\out\swordman_sit

rem 女性初心者
ro_studio.exe --doll 0,1,0,0,0,0,0,0,0,0,female

rem 直接打開物品列表並過濾
ro_studio.exe --tab 2 --item-filter 天使
```

匯出的檔名格式是 `job{職業}_action{動作}_dir{方向}_frame{影格}.png`。

## 4. `ro_client`：地圖與走路

雙擊 `dist/ro_client.exe`（完全不帶參數）會用跟 studio 相同的規則找 GRF、外觀表和封包長度表，然後以線上模式從登入畫面開始，依序是登入、選伺服器、選角色，再進遊戲（2026-12-06 起；`ro_client/src/app/client_options.cpp` `parse`）。伺服器沒開時會停在登入畫面並顯示連線失敗。要像以前一樣離線直接看 Prontera，帶任何參數即可，例如 `ro_client.exe --map prontera`。找不到 GRF 時會跳出錯誤視窗。

操作：

完整的快捷鍵對照表（84 項，全部可在 Alt+O 設定裡改鍵，含 Alt+M 巨集、Alt+V、F10、Alt+P 截圖、聊天 ↑↓ 歷史）見 [ro-client-features/hotkeys.md](../archive/ro-client-features/hotkeys.md)；下表只列常用的。

| 操作 | 作用 |
| --- | --- |
| 左鍵點地面 | 角色走過去（依 GAT 找路，斜走成本 14／直走 10，同 rathena `src/map/path.hpp`） |
| 左鍵點魔物 | 線上模式：持續攻擊那隻魔物，見 §4.1 |
| 左鍵點地上的物品 | 線上模式：走過去撿起來，見 §4.1 |
| R | 線上模式：死亡後回儲存點（和死亡視窗的按鈕相同） |
| Insert | 線上模式：坐下／站起來，見 §4.1 |
| Alt+E | 線上模式：開關背包視窗，見 §4.1 |
| Alt+Q | 線上模式：開關裝備視窗，見 §4.1 |
| Alt+Z | 線上模式：開關隊伍視窗，見 §4.1 |
| Ctrl+Tab | 線上模式：開關小地圖（預設開著），見 §4.1 |
| Alt+H | 線上模式：開關好友視窗，見 §4.1 |
| Alt+G | 線上模式：開關公會視窗（打開時向伺服器要最新資料），見 §4.1 |
| Alt+W | 線上模式：開關手推車視窗（有手推車才有），見 §4.1 |
| F1～F9 | 線上模式：使用快捷列該格的物品或技能 |
| Alt+A | 線上模式：開關能力值視窗，見 §4.1 |
| Alt+S | 線上模式：開關技能視窗，見 §4.1 |
| Esc | 打字時取消輸入；選技能目標時取消；交易中取消交易；倉庫或商店開著時關掉它；其他時候關閉程式 |
| Enter | 線上模式：開始輸入聊天，再按一次送出，見 §4.1。NPC 對話開著時是「下一步／關閉／確定」 |
| ↑ ↓ | NPC 選單開著時移動選擇 |
| 右鍵拖曳 | 左右轉動鏡頭 |
| 滾輪 | 拉近、拉遠（滑鼠在視窗上時不縮放，見 [ro-client-features/ui-finish.md](../archive/ro-client-features/ui-finish.md)） |
| Esc | 結束 |

命令列參數：

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `來源...` | 自動搜尋 | GRF 或資料夾，先寫的優先順序低 |
| `--map 名稱` | `prontera` | 地圖名稱，讀 `data/{名稱}.rsw` |
| `--appearance 檔案` | 自動搜尋 | 外觀表；沒有外觀表就只畫地圖 |
| `--doll 欄位` | `0,1,0,0,0,0,0,0` | `職業,髮型,上頭飾,中頭飾,下頭飾,武器,盾,披風`，可再加 `female`。填外觀 ID，0 代表不穿 |
| `--cell X,Y` | 地圖中央 | 起始格；不能走的格子會改到最近的可走格 |
| `--walk-to X,Y` | 無 | 啟動後自動走到這一格 |
| `--hover-at X,Y` | 無 | 測試用：滑鼠一開始停在視窗的這個像素（看滑鼠提示用） |
| `--yaw 角度` | `0` | 鏡頭水平角度 |
| `--pitch 角度` | `50` | 鏡頭俯角 |
| `--distance 距離` | `400` | 鏡頭距離，滾輪可調整範圍是 100～1500 |
| `--screenshot 檔案.bmp` | 無 | 畫到第 60 格（線上模式第 300 格）時存 BMP 截圖並結束 |
| `--screenshot-frame N` | 60／300 | 改成畫到第 N 格才截圖。格數依顯示卡速度而定，不等於固定秒數 |
| `--online` | 關 | 連線模式，見 §4.1 |
| `--host`、`--port` | `127.0.0.1`、`6900` | 線上模式的 login server |
| `--user`、`--password` | `tester` | 線上模式的帳號密碼 |
| `--char 名稱` | 第一個角色 | 線上模式要選的角色 |
| `--packet-lengths 檔案` | 自動尋找 | 封包長度表，同 §11.2 |
| `--trace` | 關 | 線上模式把每個收送的封包和伺服器給的移動起訖格印到主控台 |
| `--font 字型檔` | 自動尋找 | 線上模式頭上名字用的字型（`.ttf`／`.ttc`，`.ttc` 用第一個字型） |
| `--no-labels` | 關 | 不畫頭上的名字和 HP |
| `--auto-attack` | 關 | 測試用：線上模式自動點畫面上最近的魔物攻擊，死亡 3 秒後自動回儲存點 |
| `--auto-pickup` | 關 | 測試用：線上模式自動點畫面上最近的物品撿起來；和 `--auto-attack` 一起用時先撿物品再打魔物 |
| `--inventory` | 關 | 線上模式一進場就打開背包視窗 |
| `--status` | 關 | 線上模式一進場就打開能力值視窗 |
| `--skills` | 關 | 線上模式一進場就打開技能視窗 |
| `--skill-tree` | 關 | 技能視窗一開始就用樹狀檢視 |
| `--skill-tab-test 分頁` | 無 | 測試用：樹狀檢視的分頁出現時點一次（0 是初心者） |
| `--skill-toggle-test` | 關 | 測試用：點一次技能視窗底部的清單／技能樹切換按鈕 |
| `--skill-scroll-test` | 關 | 測試用：在技能視窗上把滾輪往下滾一格 |
| `--skill-hotkey-test 技能ID` | 無 | 測試用：從技能視窗（清單或樹狀）把技能拖到 F1，1.5 秒後按 F1 |
| `--skill-up-test 技能ID` | 無 | 測試用：有技能點時，按一次那個技能的「+」 |
| `--skill-use-test 技能ID` | 無 | 測試用：在技能視窗雙擊那個技能；要選目標的話，再點畫面上第一隻魔物 |
| `--chat-test 文字` | 無 | 測試用：進場後說話或打指令；多句用 `\|\|` 隔開，每 2 秒送一句 |
| `--party-test 0\|1` | 無 | 測試用：打開隊伍視窗；收到組隊邀請時自動按「加入」（1）或「拒絕」（0） |
| `--vend-test 價格` | 無 | 測試用：開店設定出現後，把手推車第一項全部用這個單價上架，按「開店」（要搭配 `--skills --skill-use-test 41` 用技能） |
| `--vend-buy-test 數量` | 無 | 測試用：商店招牌出現 3 秒後點進去，買第一項這個數量 |
| `--buystore-test 物品ID,價格` | 無 | 測試用：收購商店設定出現後，要收 2 個這個物品、單價用這個價格，按「開店」（要搭配 `--inventory --use-test 12548` 用執照） |
| `--buystore-sell-test 數量` | 無 | 測試用：收購商店招牌出現 3 秒後點進去，第一項賣這個數量 |
| `--store-search-test` | 關 | 測試用：商店搜尋結果出現 1.5 秒後點第一項一次 |
| `--guild-skill-test 技能ID` | 無 | 測試用：公會視窗裡那個公會技能的「+」出現時點一次 |
| `--effect-test 效果ID` | 無 | 測試用：在自己身上播放那個效果（外觀表 `effects` 的編號或名稱），播完立刻再播 |
| `--cart-test 物品ID` | 無 | 測試用：打開手推車視窗，從背包放 1 個那個物品進去，再拿回來 |
| `--storage-cart-test 物品ID` | 無 | 測試用：先從背包放 1 個進手推車；倉庫打開後把它從手推車拖進倉庫、再從倉庫拖回手推車；關倉庫後拿回背包。倉庫要另外打開（例如 `--chat-test "\|\|\|\|@storage"`） |
| `--guild-test 0\|1` | 無 | 測試用：收到公會邀請 1.5 秒後回答（1 加入、0 拒絕），並打開公會視窗 |
| `--friend-test 0\|1` | 無 | 測試用：收到好友邀請 1.5 秒後回答（1 同意、0 拒絕），並打開好友視窗 |
| `--npc-input 值\|值` | 無 | 測試用：`--npc-test` 遇到數字／文字輸入框時依序填這些值（用 `\|` 分開），沒給就填 1 |
| `--room-test` | 無 | 測試用：第一個聊天室招牌出現 3 秒後點進去，進去 8 秒後按「離開」 |
| `--room-pass-test 密碼` | 無 | 測試用：`--room-test` 點到密碼聊天室時用這個密碼 |
| `--trade-test 物品ID\|0` | 無 | 測試用：收到交易請求就接受；交易視窗開了以後放上 1 個那個物品（0 是不放），再按「確定」，兩邊都確定後按「交易」 |
| `--whisper-test 名字:文字` | 無 | 測試用：進場後送一則密語 |
| `--npc-test 名字[:1,2,...]` | 無 | 測試用：點名字含這段文字的 NPC，對話照順序選選單項目（從 1 開始），選完就取消 |
| `--equip-test 物品ID` | 無 | 測試用：沒穿就從背包雙擊穿上，已穿就從裝備視窗雙擊脫下，共切換兩次 |
| `--drop-test 物品ID` | 無 | 測試用：把物品從背包拖到地上；整疊時在數量視窗輸入 1 |
| `--hotkey-test 物品ID` | 無 | 測試用：把物品從背包拖到 F1，再按 F1 |
| `--shop-test buy\|sell:物品ID:數量` | 無 | 測試用：搭配 `--npc-test` 打開商店後，選買或賣、點那個物品、輸入數量、送出 |
| `--storage-test 物品ID` | 無 | 測試用：倉庫打開後，從背包雙擊那個物品存入一個、再從倉庫雙擊取出一個，最後關掉倉庫 |
| `--respawn-test` | 關 | 測試用：死亡視窗出現 1.5 秒後按「回到儲存點」 |
| `--stat-test 13..18` | 無 | 測試用：有剩餘點數時，按一次那項能力的「+」（13 STR、14 AGI、15 VIT、16 INT、17 DEX、18 LUK） |
| `--use-test 物品ID` | 無 | 測試用：背包載入後，在視窗裡雙擊那個物品一次 |
| `--sit-test 秒數` | 關 | 測試用：線上模式進場後按一次 Insert 坐下，過幾秒再按一次站起來；同時給 `--walk-to` 時，站起來後才走 |

範例：

```bat
ro_client.exe --map payon --doll 4008,5,0,0,0,0,0,0 --cell 160,120
ro_client.exe --map prontera --walk-to 150,180 --pitch 40 --distance 600
```

### 4.1 線上模式（`--online`）

先照 §11.1 啟動測試伺服器，再執行：

```bat
ro_client.exe --online
ro_client.exe --online --user tester --password tester --char Tester --distance 700
```

程式先在主控台完成登入、列角色、選角（流程和 `ro_connect_test` 相同，共用 `ro_core` 的 `ro/net.hpp`），然後開視窗，載入角色所在的地圖，不看 `--map`。進入地圖後的行為：

- **自己**：位置以伺服器為準。左鍵點地面送出移動請求（`CZ_REQUEST_MOVE2` `0x035f`），收到伺服器的移動通知（`0x0087`）後才開始走，路線用 rathena 的找路規則重算一次，速度用角色的移動速度。點太遠時會改成朝那個方向走 30 格，因為 rathena 拒絕超過 32 步的路徑（`MAX_WALKPATH`，`upstream/rathena/src/map/path.hpp`），超過的請求不會有回應。
- **進場後約 1 秒才能走**：rathena 要等角色資料載完才處理「地圖載入完成」（`clif_parse_LoadEndAck` 的 `pc_loaded` 檢查，`upstream/rathena/src/map/clif.cpp`），在那之前送的移動會被丟掉。程式在送出載入完成後等 1 秒才接受點擊；1 秒是本機實測夠用的值（推論，不是 rathena 規定的數字）。
- **其他單位**：視野內的玩家、NPC、魔物來自 `0x09ff`（站著）、`0x09fe`（出現）、`0x09fd`（走動中），會跟著 `0x0088`（停下）、`0x0080`（離開視野）、`0x009c`（轉向）更新。玩家職業畫成完整紙娃娃（頭、頭飾、武器等）；NPC、魔物、生命體、傭兵只有一張身體圖，用外觀表的 `actors` 對照（§5）找圖。NPC 的 ACT 常常只有站立動作或單一方向，這時改畫站立、方向 0，不會整個消失。公會旗（job 722 `JT_GUILD_FLAG`）、華麗金屬、守護者和寶箱的圖是 `.gr2` 3D 模型，用外觀表的 `actor_models` 找檔，畫成會動的模型（[gr2.md](../development/ro-client-features/gr2.md)）。外觀表沒有的單位畫成色柱：魔物紅色、NPC 黃色、其他灰色。
- **頭上的名字和 HP**：每個單位頭上畫名字，玩家白色、NPC 淺藍、魔物淺紅。名字裡 `#` 後面的部分不顯示（rathena 的 NPC 名稱慣例，例如 `Guard#prt1` 只顯示 `Guard`）。自己的名字下方有 HP 數字和綠色血條，數值來自角色列表，之後跟著 `0x00b0` 的 HP／MaxHP（參數 5、6）更新。魔物的紅色血條只有在受過傷之後才會出現：rathena 只在魔物 HP 未滿時才在單位封包裡帶 HP（`monster_hp_bars_info`，`upstream/rathena/conf/battle/monster.conf`），之後用 `0x0977` 更新。其他玩家的 HP 伺服器不會送，所以沒有血條。
  - 字型：Windows 依序找 `msjh.ttc`（微軟正黑體）、`mingliu.ttc`、`malgun.ttf`、`arial.ttf`；Linux 找 Noto Sans CJK、文泉驛、DejaVu；macOS 找 PingFang。都找不到時主控台會提示，畫面就不顯示名字。文字用 `stb_truetype`（建置時用 FetchContent 下載，固定在 commit `6b5799b`）點陣化，加 1 像素黑邊。
  - 名字不是 UTF-8 時（例如用 Big5 建立的角色），非 ASCII 的位元組會顯示成 `?`。
- **攻擊**：左鍵點到魔物的圖（點擊範圍是圖的外框，小魔物至少 24×24 像素；重疊時取離鏡頭近的）會送 `CZ_REQUEST_ACT2`（`0x0437`，動作 7＝持續攻擊，`upstream/rathena/src/map/clif_shuffle.hpp` 的 `PACKETVER > 20180307` 區段），目標頭上出現黃色 `▼`。之後每一下攻擊由伺服器送 `ZC_NOTIFY_ACT3`（`0x08c8`，34 bytes，欄位位置同樣在 rathena 容器裡以 `PACKETVER=20260219` 編譯 `packet_damage` 算出），程式依此：
  - 讓攻擊方轉向目標、播攻擊動作，被打的一方播受傷動作。動作編號照 roBrowserLegacy `src/Renderer/Entity/EntityAction.js`：玩家攻擊 5、受傷 6、死亡 8；魔物攻擊 2、受傷 3、死亡 4。動作長度用封包裡的攻擊／受傷時間。
  - 在目標頭上浮出傷害數字 1.2 秒：一般白色、爆擊黃色、自己被打紅色，沒打中顯示 `Miss`，幸運閃避顯示 `Lucky`。
  - 目標太遠時伺服器回 `0x0139`（`ZC_ATTACK_FAILURE_FOR_DISTANCE`），程式走到目標前一格再送一次攻擊，最多連續 5 次。rathena 對玩家不會自己追過去：`unit_attack_timer_sub` 發現玩家打不到時只呼叫 `clif_movetoattack` 通知 client（`upstream/rathena/src/map/unit.cpp`），所以走近要 client 自己處理。
  - 點地面走路會先送 `0x0118` 停止攻擊。
  - 魔物死亡時伺服器送 `0x0080` 類型 1，程式播完死亡動作 1.5 秒後才移除。自己死亡時角色倒地，畫面中央出現死亡視窗（本專案自己的樣式），按「回到儲存點」或 R 鍵送 `CZ_RESTART`（`0x00b2`，類型 0）。被別人復活時伺服器送 `ZC_RESURRECTION`（`0x0148`，8 bytes：gid 2、type 6，`upstream/rathena/src/map/packets.hpp`），角色就地站起來，死亡視窗關掉；別的單位收到這個封包也會站起來。
  - 2026-12-05 實測：暫時把測試帳號設成 GM 群組 99，用 `--chat-test @die` 讓角色死亡，收到 `0x0080` 類型 1 和「You've died.」，死亡視窗有截圖確認；`--respawn-test` 按下按鈕後送出 `0x00b2`，伺服器回 `0x0091` 傳回儲存點（Prontera 156, 191）。測完已把群組改回 0。被復活（`0x0148`）只有單元測試，沒有實測。
  - 2026-12-04 實測：在 prt_fild08 用 `--auto-attack`（以模擬滑鼠點擊觸發，走的是同一段點擊判定）打 Fabre、Lunatic，追擊、傷害數字、受傷魔物的紅色血條、自己 HP 下降都正常，打倒魔物後角色升級；把 HP 設成 1 讓角色被打死，3 秒後送出 `0x00b2`，伺服器回 `0x0091` 送回儲存點。手動點擊沒有實測。
- **坐下／站起來**：按 Insert 送 `CZ_REQUEST_ACT2`（`0x0437`，目標 0，動作 2 坐下、3 站起），伺服器同意後回 `0x08c8` 類型 2／3，這時角色才換成坐姿（玩家動作 2，頭部方向的處理和站立相同）。其他玩家坐下也會看到：`0x08c8` 會廣播給周圍，站著進入視野的玩家則看 `0x09ff` 的 `state` 欄位（偏移 68，2＝坐著、1＝死亡，rathena `clif_set_unit_idle` 的 `vd->dead_sit`）。
  - 坐下需要基本技能（Basic Skill，`NV_BASIC`）3 級，因為 `upstream/rathena/conf/battle/player.conf` 的 `basic_skill_check: yes`。等級不夠時伺服器回 `0x0110`（`ZC_ACK_TOUSESKILL`，技能 1），視窗標題顯示 `Basic Skill level 3 needed`。client 還不能點技能，測試角色是直接改資料庫的 `skill` 表學的。
  - 坐著時點地面或點魔物，程式會先送站起來再送移動／攻擊，因為 rathena 不讓坐著的角色移動（`unit_can_move`，`upstream/rathena/src/map/unit.cpp`）。
  - rathena 收到坐下或站起的請求時會先停下走路（`clif_parse_ActionRequest_sub` 的 `unit_stop_walking`，`upstream/rathena/src/map/clif.cpp`），所以站起的請求在伺服器回覆前只送一次（最多等 2 秒），不然多送的那次會把接著的移動停掉。
  - 2026-12-05 實測：沒有基本技能時收到 `0x0110`；學會後 `--sit-test 4 --walk-to 160,185` 依序坐下、站起，最後走到 (160, 185)。
- **撿東西**：地上的物品來自 `0x009d`（`ZC_ITEM_ENTRY`，進入視野時已經在地上，19 bytes）和 `0x0add`（`ZC_ITEM_FALL_ENTRY5`，剛掉落，24 bytes），離開視野或被撿走時伺服器送 `0x00a1`（`ZC_ITEM_DISAPPEAR`）。欄位位置一樣是在 rathena 容器裡以 `PACKETVER=20260219` 編譯 `PACKET_ZC_ITEM_ENTRY`、`packet_dropflooritem`、`PACKET_ZC_ITEM_PICKUP_ACK` 算出來的。
  - 圖：`data/sprite/아이템/{identifiedResourceName}.spr/.act`，名稱取自外觀表 `items` 的 `resource` 和 `name`（同 roBrowserLegacy `src/DB/Items/ItemDatabase.js` 的 `getItemPath`）。外觀表只記 identified 的資源名稱，所以未鑑定的物品也畫成已鑑定的樣子。物品在格子裡的位置用封包的 `subX`／`subY`（十二分之一格；rathena `map_addflooritem` 給 3、6、9、12）。物品上方顯示淡黃色名稱，數量大於 1 時加 `x數量`。
  - 左鍵點到物品的圖送 `CZ_ITEM_PICKUP`（`0x0362`，`upstream/rathena/src/map/clif_shuffle.hpp` 的 `PACKETVER > 20180307` 區段）。rathena 只讓角色撿 2 格內的物品，距離算 max(|dx|, |dy|)（`pc_takeitem`、`check_distance`，`upstream/rathena/src/map/pc.cpp`、`path.cpp`），所以太遠時程式先走到物品那一格，停下後再送。同一個物品在伺服器回覆前只送一次。
  - 結果是 `0x0b41`（`ZC_ITEM_PICKUP_ACK7`）。成功時角色頭上浮出淡綠色的 `+物品名`；失敗時浮出 `Can't pick up`（超重是 `Too heavy`），視窗標題顯示結果代碼。代碼就是 rathena 的 `e_additem_result`（`upstream/rathena/src/map/pc.hpp`），`clif_parse_TakeItem` 不管失敗原因（太遠、別人的戰利品、死亡）都回 6。
  - 撿的時候伺服器送 `0x08c8` 類型 1，角色播撿東西的動作（玩家動作 3）。
  - 背包還沒有畫面，撿到的東西只顯示在頭上和視窗標題。
  - 2026-12-05 實測（prt_fild08）：`--auto-attack --auto-pickup` 打怪時撿到 7 個掉落物（三葉幸運草、蒼蠅翅膀、柔毛、毛、綠色藥草）；另外讓角色在離物品 7 格的地方進場，只開 `--auto-pickup`，角色走過去把兩個物品都撿起來，每個只送一次請求。手動點擊沒有實測。
- **基本資訊與能力值**：線上模式左上角固定顯示基本資訊框，Alt+A 開關能力值視窗。兩者的樣式都是本專案自己設計的，背包視窗改到右上角。
  - 基本資訊框：名字、職業、Base／Job 等級和經驗值百分比、HP、SP、Zeny、重量。職業名稱是本專案自己的中文寫法，職業 ID 對照 `upstream/rathena/src/common/mmo.hpp` 的 `e_job`，表外的職業顯示 `Job N`。
  - 初始值取自選角時的 `CHARACTER_INFO`：base 經驗 4、zeny 12、job 經驗 16、job 等級 24、剩餘能力點 48、SP 66／74、技能點 94、STR～LUK 132～137（以 `PACKETVER=20260219` 編譯 `upstream/rathena/src/common/packets.hpp` 算出）。rathena 進場時不送 job 等級，所以要靠這份資料。
  - 之後由伺服器更新：`0x00b0`（一般參數）、`0x00b1`（zeny）、`0x0acb`（經驗值，int64）、`0x00be`（下一點的花費）、`0x00bd`（整份能力值，進場時送一次）、`0x0141`（STR～LUK 本體與加成）。參數 ID 照 `upstream/rathena/src/map/map.hpp` 的 `enum _sp`，送法見 `upstream/rathena/src/map/clif.cpp` 的 `clif_updatestatus`、`clif_initialstatus`。
  - 能力值視窗：左邊六項能力（本體、黃色的加成、下一點花費），剩餘點數夠時「+」才會亮；右邊是 ATK、MATK、DEF、MDEF、HIT、FLEE、CRIT、ASPD。rathena 預設是 Renewal（`upstream/rathena/src/config/renewal.hpp`），所以 ATK、DEF、MDEF、MATK 都顯示「基本 + 裝備」。ASPD 照 roBrowserLegacy `src/UI/Components/WinStats/WinStatsCommon.js` 換算成 `200 - amotion / 10`。
  - 按「+」送 `CZ_STATUS_CHANGE`（`0x00bb`，每次 1 點），伺服器回 `0x00bc`；超過 255 的值另外由 `0x0141` 送（`upstream/rathena/src/map/pc.cpp` 的 `pc_statusup`）。
  - 升級：伺服器送 `ZC_NOTIFY_EFFECT`（`0x019b`，效果 0 是 base、1 是 job，見 `upstream/rathena/src/map/clif.hpp` 的 `e_notify_effect`），頭上會冒出「Base Level Up!」或「Job Level Up!」。
  - 到職業等級上限時，rathena 送的下一級經驗值是 999999999（實測初心者 job 10），畫面顯示 `MAX`。把 999999999 當成上限標記是推論。
  - 2026-12-05 實測：`--stat-test 13` 讓 STR 從 5 變 6，剩餘點數從 9 變 7，資料庫一致。把 base 經驗值改成 2165（下一級 2173）後到 prt_fild08 打怪，收到 `0x019b`，等級 4 變 5，經驗條歸零重算，剩餘點數從 7 變 10。
- **聊天**：左下角是聊天框（本專案自己的樣式），按 Enter 開始輸入，再按 Enter 送出，Esc 取消，滾輪捲動舊訊息。輸入 `/w 名字 訊息` 是密語。
  - 送出：一般聊天 `CZ_REQUEST_CHAT`（`0x00f3`），內容必須是「自己的名字 : 文字」，rathena 的 `clif_process_message`（`upstream/rathena/src/map/clif.cpp`）會檢查；密語 `CZ_WHISPER`（`0x0096`，名字 24 bytes 從 4 開始，訊息從 28 開始）。
  - 接收：別人說話 `0x008d`、自己說話的回音和伺服器訊息 `0x008e`（rathena 的 `clif_displaymessage` 也用這個封包，所以用開頭是不是「自己的名字 : 」來分）、公告 `0x009a`（開頭 `blue` 是藍色公告）／`0x01c3`（帶顏色）、NPC 和魔物說話 `0x02c1`（顏色是 BGR）、密語 `0x09de`、密語結果 `0x09df`（1 不在線上、2 被拒絕、3 拒絕所有人）、訊息表 `0x0291`／`0x09cd`。欄位位置以 `PACKETVER=20260219` 編譯算出。
  - 訊息表：`0x0291` 只帶編號，文字在 client 的 `data/msgstringtable.csv`（每行「Base64 鍵,Base64 的 UTF-8 文字」，行號就是編號）。roBrowserLegacy 從 PACKETVER 20230302 起改讀這個檔（`src/DB/Bootstrap/DBLoadPlan.js`），舊的 `msgstringtable.txt` 在 twRO 是 CP950。
  - 說話的內容會在說話者頭上顯示 5 秒。
  - 表情：在聊天框輸入 `/ho`、`/!`、`/lv` 這類指令，送 `CZ_REQ_EMOTION`（`0x00bf`，3 bytes：type 2）。伺服器廣播 `ZC_EMOTION`（`0x00c0`，7 bytes：GID 2、type 6），收到後在那個單位頭上播 `data/sprite/이팩트/emotion.spr`／`.act` 的動畫 3 秒。表情編號照 rathena `emotion_type`（`upstream/rathena/src/map/clif.hpp`）；編號對應的動作和指令表從 roBrowserLegacy `src/DB/Emotions.js` 轉成 `ro_client/src/world/emotions.hpp`（共 81 個，動作編號和表情編號有幾個不同，例如 4 號用動作 5、14 號用動作 4）。用 Git Bash 執行測試時要加 `MSYS_NO_PATHCONV=1`，不然 `/ho` 會被轉成 Windows 路徑。
  - 2026-12-05 實測：`--chat-test /ho` 送出 `0x00bf`、收到 `0x00c0` type 2，`/lv` 在角色頭上畫出愛心，有截圖確認。
  - 文字一律當 UTF-8 送出與顯示。官方 twRO client 可能送 CP950，混用時對方的中文會變亂碼（推論，沒有實測）。
  - 2026-12-05 實測：`--chat-test "hello 大家好"` 收到 `0x008e` 回音，頭上和聊天框都正確顯示中文；`--whisper-test Nobody:hi` 收到 `0x09df` 結果 1，聊天框顯示「對方不在線上」；進場時伺服器的兩行歡迎訊息也有顯示。
- **NPC 對話**：點 NPC 會送 `CZ_CONTACTNPC`（`0x0090`，type 1），畫面中央出現對話視窗（本專案自己的樣式）。
  - 伺服器送來的內容：說話 `ZC_SAY_DIALOG`（`0x00b4`）、等「下一步」`0x00b5`、等「關閉」`0x00b6`、選單 `ZC_MENU_LIST`（`0x00b7`，選項用 `:` 分隔，空字串的選項不顯示）、輸入數字 `0x0142`、輸入文字 `0x01d4`、清空 `0x08d6`。欄位位置以 `PACKETVER=20260219` 編譯 rathena `src/map/packets.hpp` 算出。
  - 回覆：下一步 `0x00b9`、選單 `0x00b8`（從 1 開始，`0xff` 是取消，rathena `clif_parse_NpcSelectMenu`）、數字 `0x0143`、文字 `0x01d5`、關閉 `0x0146`。
  - 操作：點按鈕或選項，也可以用 Enter／空白鍵按按鈕、↑↓ 選選項、Esc 取消。按「下一步」之後，下一句話會換新的一頁。
  - 文字裡的 `^RRGGBB` 會換顏色。`^000000` 在 rathena 腳本裡通常表示「顏色恢復」，這個視窗背景是深色，所以把它當成預設顏色處理（推論，依腳本寫法判斷）。英文在空白處換行，中文可在任一字換行。
  - NPC 要在 15 格內才能對話（rathena `npc_checknear` 用 `AREA_SIZE + 1`，`upstream/rathena/src/map/npc.cpp`）。client 不會先走過去，太遠時伺服器不會回應。
  - 2026-12-05 實測（Prontera Guide）：`--npc-test Guide:1,1` 依序收到說話、下一步、主選單，選 1 後出現第二層選單，再選 1 後收到 `0x0144`（小地圖標記）和 `0x01b3`（NPC 立繪），最後回到選單並用 `0xff` 取消；`--npc-test Guide:4` 選「Cancel」後收到「Enjoy your stay.」和關閉，按關閉送出 `0x0146`。
  - NPC 立繪：收到 `ZC_SHOW_IMAGE`（`0x01b3`，67 bytes：image 2（64 bytes）、type 66）時，讀 `data/texture/유저인터페이스/illust/<名稱>`（沒有副檔名就補 `.bmp`），洋紅色當透明，依 type 放在畫面左下（0）、正下（1）、右下（2）或正中央（3、4）；type 255 或空名稱就收掉（`upstream/rathena/src/map/clif.cpp` 的 `clif_cutin` 說明）。關閉對話（送 `0x0146`）或在選單按取消（`0xff`）時也會收掉立繪，跟 roBrowserLegacy `src/UI/Components/NpcBox/NpcBox.js` 關閉對話框時的做法一樣。立繪畫在對話視窗下面。
  - 2026-12-05 實測（Prontera 北邊的 Kafra Employee，152,326，`upstream/rathena/npc/kafras/kafras.txt:233` 的 `cutin "kafra_06",2`）：測試前在資料庫把測試角色移到 152,321。`--npc-test "Kafra Employee:4"` 收到 `0x01b3`（kafra_06、type 2），畫面右下出現 Kafra 立繪，對話視窗疊在上面，有截圖確認（選 4「Rent a Pushcart」回答只有商人能租）。`--npc-test "Kafra Employee:6"` 選 Cancel 後收到關閉，送出 `0x0146`，伺服器再送一次 `0x01b3`（空名稱、type 255），截圖上立繪已消失。測完已把位置改回 156,191。
  - 小地圖標記：見下面的「小地圖」。
  - 數字／文字輸入 2026-12-05 實測：prontera 裡會走到 `input` 的 NPC 都要先有條件（例如 Milk Vendor 要有空瓶），所以在本機伺服器加了一個測試 NPC「Input Tester」（prontera 150,186，`server/npc/ro_client_test.txt`，透過 `server/conf/map_conf.txt` 的 `npc:` 載入，rathena 讀這行的地方是 `upstream/rathena/src/map/map.cpp:4172`）。`--npc-test "Input Tester" --npc-input "42|hello world"`：收到 `0x0142` 送 `0x0143`，NPC 回「Number: 42」；收到 `0x01d4` 送 `0x01d5`（20 bytes），NPC 回「Text: hello world」。
- **NPC 商店**：點商店 NPC 時，伺服器送 `ZC_SELECT_DEALTYPE`（`0x00c4`，npcId 2），畫面中央出現商店視窗（本專案自己的樣式），先選「購買」或「賣出」，回 `CZ_ACK_SELECT_DEALTYPE`（`0x00c5`，GID 2、type 6：0 買、1 賣）。
  - 購買清單 `0x0b77`：從 4 開始每筆 19 bytes（itemId 0、price 4、discountPrice 8、itemType 12），顯示的價格用 discountPrice（有折扣技能時就是打折後的價）。賣出清單 `0x00c7`：每筆 10 bytes（index 0、price 2、overcharge 6），顯示 overcharge（有加價技能時的價）。結構以 `PACKETVER=20260219` 編譯 `upstream/rathena/src/map/packets.hpp`、`packets_struct.hpp` 算出。
  - 點一列跳出數量視窗（和丟東西共用），數量放進購物車，該列變亮並顯示 `x數量`；下方顯示合計和持有的 Zeny，買的時候錢不夠會變紅。按「購買／賣出」一次送出整個購物車：`CZ_PC_PURCHASE_ITEMLIST`（`0x00c8`，每筆 6 bytes：amount 0、itemId 2）、`CZ_PC_SELL_ITEMLIST`（`0x00c9`，每筆 4 bytes：index 0、amount 2）。
  - 結果 `0x00ca`／`0x00cb`（result 2，0 成功）寫進聊天框後關掉視窗。購買失敗的代碼照 rathena `e_purchase_result`（`upstream/rathena/src/map/clif.hpp`）：1 Zeny 不夠、2 超重、3 種類太多、4 庫存不足。Esc 或「取消」關閉視窗。
  - 2026-12-05 實測（Prontera 的 Chef Assistant，156, 212，`upstream/rathena/npc/re/merchants/shops.txt`）：測試前在資料庫把測試角色移到 156, 205、給 1000 Zeny。`--npc-test "Chef Assistant" --shop-test sell:909:1` 收到 8 種可賣物品，賣出一個 Jellopy 後收到 `0x00cb` 結果 0，Zeny 變 1,003；`--shop-test buy:581:2` 收到 20 種商品（清單有截圖確認），買兩個食用香菇送出 `0x00c8`，收到 `0x0b41`（進背包）和 `0x00ca` 結果 0，資料庫的 Zeny 變 923、多了兩個 581。測完已把位置、Zeny 和物品改回原狀。
  - 還沒做：NPC 要在視野內（15 格）才能點，client 不會先走過去；買東西後視窗標題的「picked up item 581」還沒換成物品名稱。
- **倉庫**：跟 Kafra 對話（或 GM 用 `@storage`）打開倉庫時，伺服器用跟背包一樣的 `ZC_INVENTORY_START`／`ZC_STORE_ITEMLIST_*`／`ZC_INVENTORY_END`，只是 type 是 2（`upstream/rathena/src/map/clif.cpp` 的 `e_inventory_type`、`clif_storagelist`），另外送 `ZC_NOTIFY_STOREITEM_COUNTINFO`（`0x00f2`，6 bytes：amount 2、max_amount 4）。畫面上多一個「倉庫」視窗，外觀和背包視窗相同（同一個 `InventoryWindow`），底下顯示「數量 n / 上限」。
  - 存入：倉庫開著時雙擊背包裡的物品，或把物品拖到倉庫視窗上。送 `CZ_MOVE_ITEM_FROM_BODY_TO_STORE`（`0x0364`，8 bytes：index 2、amount 4），成功時收到 `ZC_ADD_ITEM_TO_STORE`（`0x0b44`，58 bytes：index 2、amount 4、itemId 8、itemType 12、identified 13、refine 56）。
  - 取出：雙擊倉庫裡的物品，送 `CZ_MOVE_ITEM_FROM_STORE_TO_BODY`（`0x0365`，8 bytes），收到 `ZC_DELETE_ITEM_FROM_STORE`（`0x00f6`，8 bytes：index 2、amount 4）。一疊多個時兩邊都會先跳出數量輸入框。
  - 關閉：按 Esc，送 `CZ_CLOSE_STORE`（`0x0193`，2 bytes），收到 `ZC_CLOSE_STORE`（`0x00f8`）後視窗消失。
  - 注意：舊表 `upstream/rathena/src/map/clif_packetdb.hpp:97` 寫的關倉庫是 `0x00f7`，但到 20260219 這個號碼已經被改成 17 bytes 的 MoveFromKafra，送 2 bytes 會被伺服器斷線（實測 log：`Received packet 0x00f7 with expected packet length 17, but only 2 bytes remaining`）。正確號碼是把 `clif_packetdb.hpp` 和 `clif_shuffle.hpp` 用 `-DPACKETVER=20260219` 編譯、印出最後留下的對照表查到的，一般 client 封包都可以用這個方法查。
  - 2026-12-05 實測：測試前暫時把測試帳號設成 GM（group 99）。`--chat-test @storage --storage-test 909` 依序送出 `0x0364`、收到 `0x0b44`，送出 `0x0365`、收到 `0x00f6`，送出 `0x0193`、收到 `0x00f8`；倉庫視窗有截圖確認。`--storage-test 705`（背包有 5 個）走數量輸入框，存入取出各 1 個。測完 group 改回 0，資料庫的倉庫是空的、背包和測試前一樣。
- **隊伍**：在聊天框輸入指令（指令名稱照 roBrowserLegacy `src/Controls/ProcessCommand.js:410-438`）。
  - `/organize 隊名`：送 `CZ_MAKE_GROUP2`（`0x01e8`，28 bytes：name 2、item_pickup 26、item_share 27，目前兩個分配選項都送 0）。結果是 `ZC_ACK_MAKE_GROUP`（`0x00fa`，3 bytes：0 成功、1 隊名重複、2 已在隊伍、3 這張地圖不能組隊），聊天框會顯示對應訊息。rathena 要求 Basic Skill 7 級才能建隊（`upstream/rathena/src/map/clif.cpp` 的 `clif_parse_CreateParty2`），不夠時伺服器回技能失敗。
  - `/invite 名字`：送 `CZ_PARTY_JOIN_REQ`（`0x02c4`，26 bytes：name 2）。對方的回應是 `ZC_PARTY_JOIN_REQ_ACK`（`0x02c5`，30 bytes：characterName 2、result 26），result 照 `upstream/rathena/src/map/clif.hpp` 的 `e_party_invite_reply`（2 是加入，7 是不在線上）。
  - 被邀請時收到 `ZC_PARTY_JOIN_REQ`（`0x02c6`，30 bytes：GRID 2、groupName 6），畫面中央跳出「組隊邀請」框，有「加入」「拒絕」兩個按鈕，按下送 `CZ_PARTY_JOIN_REQ_ACK`（`0x02c7`，7 bytes：party_id 2、flag 6，1 是加入）。
  - `/leave`：送 `CZ_REQ_LEAVE_GROUP`（`0x0100`，2 bytes）。有人離開或被踢時收到 `ZC_DELETE_MEMBER_FROM_GROUP`（`0x0105`，31 bytes：AID 2、characterName 6、result 30）；離開的是自己就清掉隊伍。
  - 隊伍聊天：開頭打 `%`（例如 `%大家好`）。送 `CZ_REQUEST_CHAT_PARTY`（`0x0108`，格式跟一般聊天一樣是「名字 : 內容」），收到 `ZC_NOTIFY_CHAT_PARTY`（`0x0109`：AID 4、內容從 8 開始），用粉紅色顯示。`%` 這個前綴是本專案自己定的。
  - 隊伍視窗（Alt+Z，本專案自己的樣式）：標題是隊名，每個成員一列，隊長前面有 ★，右邊是等級和職業，下面是所在地圖和 HP 條，離線的成員變暗並寫「離線」。成員名單來自 `ZC_GROUP_LIST`（`0x0ae5`，長度不固定：partyName 4，之後每人 54 bytes：AID 0、GID 4、playerName 8、mapName 32、leader 48（0 是隊長）、offline 49、class 50、baseLevel 52）和 `ZC_ADD_MEMBER_TO_GROUP`（`0x0ae4`，89 bytes）。別人的 HP 來自 `ZC_NOTIFY_HP_TO_GROUPM`（`0x080e`，14 bytes：AID 2、hp 6、maxhp 10），自己那列直接用角色狀態的 HP。結構都是對 rathena 標頭用 `-DPACKETVER=20260219` 編譯算出來的。
  - 2026-12-05 實測：先用 `--skill-up-test 1` 把 Tester 的 Basic Skill 從 4 點到 7（剩 2 點技能點）。`--chat-test "/organize TestParty||%hello party"` 送出 `0x01e8`，收到 `0x0ae4`、`0x07d8`、`0x0ae5`、`0x00fa` 結果 0；隊伍聊天收到自己的 `0x0109`，隊伍視窗有截圖確認。接著兩個 client 同時開：Tester2 用 `--party-test 1` 等著，Tester 打 `/invite Tester2`，Tester2 收到 `0x02c6` 後自動送出 `0x02c7`，兩邊都收到 2 人的 `0x0ae5`，Tester 收到 `0x02c5`（顯示「Tester2：加入了隊伍」）和 `0x080e`；`%hi Tester2` 兩邊都收到 `0x0109`。最後兩人各打一次 `/leave`，都收到 `0x0105`，資料庫的 `party` 表變空、兩個角色的 `party_id` 都是 0。
- **交易**：在聊天框輸入 `/trade 名字`（本專案自己的指令；目前沒有點玩家叫出選單的功能），從畫面上的玩家裡找同名的那位，送 `CZ_REQ_EXCHANGE_ITEM`（`0x00e4`，6 bytes：AID 2）。rathena 要求提出的一方 Basic Skill 1 級以上，兩人距離 2 格以內（`upstream/rathena/src/map/clif.cpp` 的 `clif_parse_TradeRequest`、`upstream/rathena/src/map/trade.cpp` 的 `trade_traderequest`）。
  - 對方收到 `ZC_REQ_EXCHANGE_ITEM`（`0x01f4`，32 bytes：requesterName 2、targetId 26、targetLv 30），畫面中央跳出「交易請求」框，按「接受」或「拒絕」送 `CZ_ACK_EXCHANGE_ITEM`（`0x00e6`，3 bytes：result 2，3 接受、4 拒絕）。兩邊都收到 `ZC_ACK_EXCHANGE_ITEM`（`0x01f5`，9 bytes：result 2），3 就打開交易視窗，其他值（0 太遠、1 找不到、2 失敗、4 拒絕、5 對方在忙）顯示在聊天框。
  - 交易視窗（本專案自己的樣式）：左邊是對方放的東西，右邊是自己的，各自下面有 Zeny，確定後框線變金色並標「已確定」。下面四個按鈕：Zeny、確定、交易、取消；Esc 也是取消。
  - 放物品：交易中雙擊背包裡的物品（一疊多個會先問數量），送 `CZ_ADD_EXCHANGE_ITEM`（`0x00e8`，8 bytes：index 2、amount 4）。伺服器回 `ZC_ACK_ADD_EXCHANGE_ITEM`（`0x00ea`，5 bytes：index 2、result 4，0 成功、1 對方超重、2 已取消、3 對方背包滿、4 超過堆疊上限），對方收到 `ZC_ADD_EXCHANGE_ITEM`（`0x0b42`，62 bytes：itemId 2、itemType 6、amount 7、identified 11、damaged 12、卡片 13、refine 60）。放 Zeny 一樣用 `0x00e8`，index 填 0；rathena 不回應放錢的一方（`trade_tradeaddzeny`），所以 client 送出就直接顯示，對方收到的 `0x0b42` itemId 是 0、amount 是金額。
  - 物品被伺服器接受放上交易時，client 就把它從背包扣掉。原因：交易完成時 rathena 用 `pc_delitem(..., type 1, ...)` 刪掉給出的物品，type 1 是不通知 client（`upstream/rathena/src/map/pc.cpp:6103` 的說明）；交易取消時則用 `clif_additem` 把東西加回去（`trade_tradecancel`）。兩者都表示伺服器預期 client 在放上交易時就先扣掉。
  - 確定：送 `CZ_CONCLUDE_EXCHANGE_ITEM`（`0x00eb`），兩邊收到 `ZC_CONCLUDE_EXCHANGE_ITEM`（`0x00ec`，3 bytes：who 2，0 自己、1 對方）。兩邊都確定後「交易」按鈕才能按，送 `CZ_EXEC_EXCHANGE_ITEM`（`0x00ef`），兩人都按了伺服器才交換，回 `ZC_EXEC_EXCHANGE_ITEM`（`0x00f0`，3 bytes：0 完成、1 失敗），收到的物品用一般的 `0x0b41` 進背包。取消送 `CZ_CANCEL_EXCHANGE_ITEM`（`0x00ed`），兩邊收到 `ZC_CANCEL_EXCHANGE_ITEM`（`0x00ee`）。
  - 2026-12-05 實測（兩個 client 同時開，Tester 在 156,191、Tester2 在 158,191）：Tester 用 `--chat-test "/trade Tester2" --trade-test 909`，Tester2 用 `--trade-test 0`。Tester2 收到 `0x01f4` 後送 `0x00e6`，兩邊收到 `0x01f5`；Tester 送 `0x00e8`、收到 `0x00ea`，Tester2 收到 `0x0b42`（909）；兩邊各送 `0x00eb`、各收到兩次 `0x00ec`，再各送 `0x00ef`，Tester2 收到 `0x0b41`，兩邊收到 `0x00f0` 結果 0。資料庫的 Jellopy 從 Tester 移到 Tester2。再反過來讓 Tester2 放 909 交易一次，物品回到 Tester，Tester2 背包的截圖是空的。第三次讓 Tester 放 1 個 705（走數量輸入框），在兩邊都確定時截圖，交易視窗和背包剩 4 個都正確；之後 Tester 的 client 結束，伺服器取消交易，Tester2 收到 `0x00ee`。測完資料庫兩個角色的背包和測試前一樣。
- **聊天室**：在聊天框輸入 `/chatroom 標題`（本專案自己的指令），送 `CZ_CREATE_CHATROOM`（`0x00d5`，長度不定：limit 4、type 6、password 7（8 bytes）、title 從 15 開始），目前固定 20 人、公開、不設密碼。rathena 要求 Basic Skill 4 級，而且 3 格內不能有 NPC（`upstream/rathena/src/map/clif.cpp` 的 `clif_parse_CreateChatRoom`，距離設定是 `upstream/rathena/conf/battle/player.conf` 的 `min_npc_vendchat_distance: 3`）。
  - 別人的聊天室會在對方頭上出現招牌（標題和「人數／上限」），來自 `ZC_ROOM_NEWENTRY`（`0x00d7`）和 `ZC_CHANGE_CHATROOM`（`0x00df`），格式相同：owner 4、id 8、limit 12、users 14、type 16、title 從 17 開始；`ZC_DESTROY_ROOM`（`0x00d8`，chatId 2）把招牌拿掉。點招牌送 `CZ_REQ_ENTER_ROOM`（`0x00d9`，14 bytes：chat_id 2、password 6），type 3 的招牌不能點。
  - 進去以後收到 `ZC_ENTER_ROOM`（`0x00db`：chatId 4，之後每人 28 bytes：flag 0（0 是房主）、name 4），畫面左上開一個聊天室視窗，列出成員（★ 是房主），按「離開」送 `CZ_EXIT_ROOM`（`0x00e3`）。有人進出收到 `ZC_MEMBER_NEWENTRY`（`0x00dc`，28 bytes）、`ZC_MEMBER_EXIT`（`0x00dd`，29 bytes，kicked 在 28），換房主收到 `ZC_ROLE_CHANGE`（`0x00e1`，30 bytes），進不去收到 `ZC_REFUSE_ENTER_ROOM`（`0x00da`，原因代碼照 `clif_joinchatfail` 的說明翻成中文）。
  - 房主自己只收到 `ZC_ACK_CREATE_CHATROOM`（`0x00d6`，0 是成功），收不到聊天室編號：`clif_dispchat` 用 `AREA_WOSC` 送，不包含房主本人（`upstream/rathena/src/map/chat.cpp:108-109`）。所以 client 收到 0 就自己開聊天室視窗、在自己頭上畫招牌。
  - 技能失敗訊息順便修正：以前 Basic Skill 相關的失敗一律顯示「等級不足」，現在照 `ZC_ACK_TOUSESKILL` 的 btype 說明是哪個功能等級不夠（`upstream/rathena/src/map/clif.cpp` 的 `clif_skill_fail` 說明：1 表情、2 坐下、3 聊天室、4 隊伍），cause 83 顯示「附近有 NPC」，訊息也會出現在聊天框。
  - 2026-12-05 實測：第一次在 156,191 開，伺服器回 cause 83（158,193 有 NPC）。把兩個角色移到 156,145、158,145 再測：Tester 用 `--chat-test "/chatroom Hello room"`，收到 `0x00d6` 結果 0，截圖上有自己的聊天室視窗和頭上的「Hello room (1/20)」招牌；Tester2 用 `--room-test`，收到 `0x00d7` 後點招牌，送 `0x00d9`、收到 `0x00db`（2 人），4 秒後送 `0x00e3`、收到 `0x00dd` 後關掉視窗；Tester 那邊依序收到 `0x00dc`、`0x00dd`。Tester 下線後 Tester2 收到 `0x00d8`。測完把兩個角色的座標改回 156,191、158,191。
  - 在聊天室裡說話不需要另外的封包：一般聊天 `0x00f3` 送出後，rathena 只轉給聊天室成員。2026-12-05 實測：Tester 用 `--chat-test "/chatroom Hi room||||||hello inside"`（空行是每 2 秒的間隔），Tester2 在房內收到 `0x008d`「Tester : hello inside」。
  - 房主指令（本專案自己的指令；房主的聊天室視窗最下面會列出來）：已經是房主時 `/chatroom 標題` 改標題；`/roomlimit 人數`（2～20）；`/roompass 密碼` 設密碼，只打 `/roompass` 取消密碼。這三個都送 `CZ_CHANGE_CHATROOM`（`0x00de`，格式和建立相同，有密碼時 type 0），伺服器回 `ZC_CHANGE_CHATROOM`（`0x00df`）給房內所有人，房主也從這裡拿到聊天室編號。`/roomowner 名字` 送 `CZ_REQ_ROLE_CHANGE`（`0x00e0`，30 bytes：role 2、name 6），`/roomkick 名字` 送 `CZ_REQ_EXPEL_MEMBER`（`0x00e2`，26 bytes：name 2），欄位位置照 `upstream/rathena/src/map/clif_packetdb.hpp:84-85`。`/roomleave` 等於按「離開」。
  - 密碼聊天室的招牌前面標「[密]」，點下去會提示輸入 `/roompass 密碼`，再用這個密碼送 `0x00d9`。
  - 換房主時 rathena 會對周圍送 `ZC_DESTROY_ROOM`（`clif_clearchat`）再送新招牌（`upstream/rathena/src/map/chat.cpp` 的 `chat_changechatowner`），新房主也會收到 `0x00d8`。所以房內的人收到 `0x00d8` 只拿掉招牌，不關聊天室視窗；離開一律看 `ZC_MEMBER_EXIT` 裡是不是自己的名字。
  - 2026-12-05 實測（兩個角色暫時移到 156,145、158,145，測完改回）：
    - 密碼、人數、換房主：Tester 依序 `/chatroom Pw room`、`/roompass 1234`、`/roomlimit 5`、`/roomowner Tester2`、`/roomleave`，每次 `0x00de` 都收到 `0x00df`；Tester2 用 `--room-test --room-pass-test 1234` 進房（`0x00db`），換房主時兩邊各收到兩次 `0x00e1`，Tester 離開後 Tester2 收到 `0x00dd`。
    - 錯誤密碼：Tester2 用 `--room-pass-test 9999`，送 `0x00d9` 後收到 `0x00da`（結果 1，密碼錯誤）。
    - 踢人：Tester `/roomkick Tester2` 送 `0x00e2`，Tester2 收到 `0x00dd` 後關掉聊天室視窗。
- **狀態（buff／debuff）**：自己身上的狀態列在畫面上方正中，一行一個：▲ 是增益、▼ 是減益，名稱取自外觀表的 `statuses`。有時限的狀態在後面顯示剩下幾秒；外觀表沒有的狀態和手推車（673）不顯示。資料來自三種狀態圖示封包：`0x0196`（沒有時間）、`0x0983`（剩餘毫秒在 9）、`0x0984`（進場時送，時間在 8）。格式見下面「手推車圖」那段，時間欄位照 `upstream/rathena/src/map/clif.cpp` `clif_status_change_sub`。
  - 2026-12-05 實測：Tester 背包暫時放 LV10 天使之賜福卷軸（12215）和 LV10 加速術卷軸（12216），`--inventory --use-test 12215` 送 `0x0439`，收到 `0x0983` type 10、240000 ms。登出再用 `--use-test 12216` 登入時，又收到 type 10（剩 235345 ms），用卷軸後收到 type 12、240000 ms。截圖上方是「▲ 天使之賜福(Blessing) 228s」「▲ 加速術(Increase agility) 234s」。測完兩個卷軸已用掉，`sc_data` 清空。一開始想用 GM 的 `@useskill`，但 Tester 的 SP 只有 15，不夠放技能，伺服器也沒有任何回應，所以改用卷軸。
  - 每一行前面畫狀態圖（`data/texture/effect/` 的 TGA，外觀表的 `icon`）；滑鼠移到某一行上，下面會出現那個狀態的完整說明。測試用參數 `--hover-at X,Y` 可以讓滑鼠一開始就停在那裡。2026-12-05 實測：`--inventory --use-test 12215 --hover-at 520,15`，截圖上有天使之賜福的圖示、「▲ 天使之賜福(Blessing) 239s」，下面是說明「DEX, INT, STR增加／使用後可從詛咒或石化狀態恢復」。測完卷軸已用掉，`sc_data` 清空。
- **身體狀態的外觀**：單位進場封包（`0x09fd`／`0x09fe`／`0x09ff`）的 bodyState（15）、healthState（17）、effectState（19，u32），以及之後變化時的 `ZC_STATE_CHANGE`（`0x0229`，15 bytes：AID 2、body 6、health 8、option 10，`upstream/rathena/src/map/clif.cpp` `clif_changeoption_target`），會改變角色的顏色或透明度。顏色照 roBrowserLegacy `src/Renderer/Entity/EntityState.js`：石化 0.1 灰、石化中 0.3、冰凍 (0, 0.4, 0.8)、中毒 ×(0.9, 0.4, 0.8)、詛咒 ×(0.5, 0.15, 0.1)；數值見 `src/DB/Status/StatusState.js`。roBrowserLegacy 直接把顏色乘上去，本專案改成「保留 35% 原色再乘」，免得石化變成全黑。隱匿、披風、隱形、追蹤步行（option 0x2、0x4、0x40、0x4000）的別人不畫，名字、血條和手推車也不畫；自己畫成 40% 透明，讓玩家還看得到自己在哪（本專案的選擇，roBrowserLegacy 是全透明）。
  - 2026-12-05 實測（Tester3 暫時設成 group 99）：Tester3 走到 152,193 後下 `@option 2 1 0`（冰凍＋中毒），收到 `0x0229` body 2、health 1；Tester 之後進場，從進場封包拿到狀態，截圖上 Tester3 是藍色調。再測 `@option 0 0 4`（披風）：Tester 的截圖上看不到 Tester3、它的名字和手推車；Tester3 自己的截圖是半透明。測完 group 改回 0，位置移回 154,191，`option` 是 0；Tester 的 HP 補回上限（測試過程中 Tester 的 HP 從 63 掉到 50，沒查出原因，推論和這次的測試無關）。
  - 睡眠（body 4）和暈眩（body 3）時，頭上畫 `data/sprite/이팩트/status-sleep` 和 `status-stun` 的 spr/act（roBrowserLegacy `EntityState.js` 的 attachments），用 action 0 循環播放。twRO 的 GRF 有這兩組檔案。roBrowserLegacy 冰凍時另外掛一個「얼음땅」的冰塊圖，但 twRO 的 `data.grf`、`data0.grf` 都找不到這個檔，所以冰凍只有變色。石化（body 1）和冰凍（body 2）時角色停在目前動作的第一格，不再播動畫（roBrowserLegacy 石化時設 `animation.play = false`，冰凍時換成 FREEZE2 動作並停住；本專案沒有換動作，只停在第一格）。
  - 2026-12-05 實測（Tester3 暫時設成 group 99）：`--chat-test "||@option 4 0 0"`，收到 `0x0229` body 4，截圖上頭頂有淡淡的白色「Z」。status-sleep 的 33 格裡，有幾格的圖層 alpha 是 0（淡入淡出），所以截圖剛好落在那幾格時看不到。`@option 3 0 0` 的截圖上，頭頂有一顆黃色星星。測完 group 改回 0，資料庫的 `option` 是 0。
  - 狀態造成的畫面特效見下方「技能特效」的「狀態特效」（2026-12-05）。還沒做：冰凍的冰塊圖（twRO 沒有檔案）。
- **手推車**：有手推車的角色按 Alt+W 開手推車視窗（沿用背包視窗的樣式，標題「手推車」，下面一行是數量和重量）。手推車開著時雙擊背包物品、或把物品拖到手推車視窗，送 `CZ_MOVE_ITEM_FROM_BODY_TO_CART`（`0x0126`，8 bytes：index 2、amount 4）；雙擊手推車裡的物品送 `CZ_MOVE_ITEM_FROM_CART_TO_BODY`（`0x0127`，格式相同）。數量大於 1 時會先跳數量輸入框。
  - 伺服器送來的：手推車清單沿用背包清單的封包，inventory type 1（`upstream/rathena/src/map/clif.cpp` 的 `clif_cartlist`）；`ZC_ADD_ITEM_TO_CART`（`0x0b45`，58 bytes）和 `ZC_DELETE_ITEM_FROM_CART`（`0x0125`，8 bytes）的欄位位置和倉庫的 `0x0b44`、`0x00f6` 完全一樣（docker 裡用 rathena 標頭編譯確認），所以共用解碼函式；`ZC_NOTIFY_CARTITEM_COUNTINFO`（`0x0121`，14 bytes：數量 2、上限 4、重量 6、重量上限 10，重量是 0.1 單位）；放不進去時 `ZC_ACK_ADDITEM_TO_CART`（`0x012c`，0 太重、1 種類已滿）；手推車拿掉時 `ZC_CARTOFF`（`0x012b`）。
  - 測試角色：新增第三個測試帳號 `tester3`／`tester`，角色 Tester3 是商人（class 5），Basic Skill 9、Pushcart（技能 39）10 級，有 5 個 Jellopy（909）和 3 個紅色藥水（501）。rathena 預設開 `NEW_CARTS`，手推車不是存在 `char.option` 的 0x8，而是狀態 `SC_PUSH_CART`（編號 518，用 rathena 標頭編譯查到）存在 `sc_data` 表，val1 是手推車樣式（`upstream/rathena/src/map/pc.cpp` 的 `pc_setcart` 與 1361-1366 行）。第一次照 option 設定，登入後完全沒有手推車的封包，改成寫 `sc_data` 才有。
  - 手推車圖：自己有手推車時，在角色背後一格畫手推車。圖依手推車種類（`EFST_ON_PUSH_CART` 的 val1，0–13）選 `data/sprite/이팩트/` 下的檔案，對照依 roBrowserLegacy `src/DB/Items/EquipmentRules.js:909-925` 的 `getCartPath`：0 `슈노손수레`、1 `손수레`、2–9 `손수레1`–`손수레8`、10 `선물상자카트`、11 `포링싣은카트`、12 `포링카트`、13 `마도카트`。自己的種類從自己的狀態圖示封包取，沒收到時當 1（「背後一格」照 `src/Renderer/Entity/Entity.js:539-590` 的 `setCart`）。方向跟角色一樣，站著用 action 0–7，走路用 8–15 並播放動畫；和其他單位一起依深度排序，所以角色面向鏡頭時手推車在後面、背對鏡頭時手推車在前面。2026-12-05 實測：`--user tester3 --walk-to 148,191`，角色往西走，截圖上手推車在角色東邊。別的玩家的手推車：手推車在 rathena 是狀態 `Push_Cart`，狀態圖示是 `EFST_ON_PUSH_CART`，並設了 `DisplayPc`（`upstream/rathena/db/re/status.yml:5460-5471`），所以周圍的人會收到狀態圖示封包。這個值在 docker 用 `PACKETVER=20260219` 編譯確認是 673。client 處理三種封包：玩家進入視野時的 `ZC_EFST_SET_ENTER`（`0x0984`，28 bytes：unit ID 2、type 6、val1 16），以及狀態開關的 `0x0196`（9 bytes）和 `0x0983`（29 bytes），這兩個都是 type 2、unit ID 4、開關 8（`upstream/rathena/src/map/clif.cpp` `clif_status_change_sub`、`clif_efst_status_change`）。收到 673 就記下這個玩家有手推車，用同一套方式畫在他背後；多台手推車也一起依深度排序。2026-12-05 實測：Tester3 `--walk-to 151,193` 往西走，Tester 進場時收到 `0x0984`（type 673，unit 2000002），截圖上 Tester3 背後（東邊）有手推車。測完 Tester3 移回 154,191。同日再測種類：暫時把 Tester3 的 `sc_data` val1 改成 5，Tester 收到 `0x0984` val1 5，截圖上的手推車換成另一種樣式；測完改回 1、位置移回 154,191。一開始自己的手推車誤用 `손수레1`（其實是 2 號），已改正。還沒做：超級初心者固定用 0 號（roBrowserLegacy `isSuperNovice`）、騎乘時把距離拉到 1.6 格，以及其他狀態圖示（client 目前只看 673）。
  - 倉庫和手推車之間：兩個視窗都開著時，把手推車的物品拖到倉庫視窗，送 `CZ_MOVE_ITEM_FROM_CART_TO_STORE`（`0x0129`）；把倉庫的物品拖到手推車視窗，送 `CZ_MOVE_ITEM_FROM_STORE_TO_CART`（`0x0128`）。兩個都是 8 bytes：index 2（手推車或倉庫的位置）、amount 4，數量大於 1 時先跳數量輸入框（`upstream/rathena/src/map/packets.hpp:1864-1908`、`upstream/rathena/src/map/clif.cpp` `clif_parse_MoveToKafraFromCart`／`clif_parse_MoveFromKafraToCart`）。倉庫開著時，背包和手推車之間不能搬：`clif_parse_PutItemToCart`、`clif_parse_GetItemFromCart` 都會先檢查 `pc_cant_act2`，伺服器不回任何封包。推論：`pc_cant_act2` 把開著倉庫也算成不能行動。
  - 2026-12-05 實測（倉庫和手推車之間，測試時暫時把 tester3 設成 group 99）：`--user tester3 --chat-test "||||@storage" --storage-cart-test 909`，送 `0x0126` 收到 `0x0b45`；倉庫打開後拖手推車物品到倉庫，送 `0x0129` 收到 `0x0b44`、`0x0125`、`0x0121`；從倉庫拖回手推車，送 `0x0128` 收到 `0x0b45`、`0x00f6`；關倉庫後送 `0x0127` 收到 `0x0125`。測完 group 改回 0，倉庫和手推車都是空的，背包仍是 909×5、501×3。
  - 2026-12-05 實測：`--user tester3 --cart-test 909`，登入收到 `0x0121`；送 `0x0126` 收到 `0x0b45`（909 x1）和 `0x0121`；送 `0x0127` 收到 `0x0125` 和 `0x0121`，背包拿回 909。截圖上手推車視窗顯示「數量 0 / 100　重量 0 / 8000」。
- **露天商店**：商人用技能「露天商店」（MC_VENDING，41），伺服器回 `ZC_OPENSTORE`（`0x012d`，4 bytes：可上架種類數 2），client 用 NPC 商店視窗（改標題和按鈕文字）列出手推車裡的東西，點一項先問數量再問單價，按「開店」送 `CZ_REQ_OPENSTORE2`（`0x01b2`：title 4（80 bytes）、result 84（1 開店），之後每項 8 bytes：手推車 index、數量、單價 4 bytes；`upstream/rathena/src/map/clif_packetdb.hpp:203` 的欄位位置 2,4,84,85）。商店名稱預設「角色名 的商店」，可先用 `/vend 名稱` 改（本專案自己的指令）。
  - 開店成功收到 `ZC_PC_PURCHASE_MYITEMLIST`（`0x0b40`：AID 4，之後每項 58 bytes：price 0、index 4、amount 6、type 8、itemId 9）和 `ZC_ACK_OPENSTORE2`（`0x0a28`，0 成功）。畫面左邊出現「我的商店」，列出剩下的東西，按「收攤」或打 `/closeshop` 送 `CZ_REQ_CLOSESTORE`（`0x012e`）。有人買走時收到 `ZC_DELETEITEM_FROM_MCSTORE2`（`0x09e5`，18 bytes：index 2、amount 4、買家 CID 6、時間 10、zeny 14）。
  - 別人的商店在頭上顯示「[商店] 名稱」招牌，來自 `ZC_STORE_ENTRY`（`0x0131`，86 bytes：AID 2、title 6），`ZC_DISAPPEAR_ENTRY`（`0x0132`）拿掉。點招牌送 `CZ_REQ_BUY_FROMMC`（`0x0130`，AID 2），收到 `ZC_PC_PURCHASE_ITEMLIST_FROMMC`（`0x0b3d`：AID 4、venderId 8，之後每項 64 bytes：price 0、amount 4、index 6、type 8、itemId 9、identified 13、refine 62），用購買模式的商店視窗顯示。按「購買」送 `CZ_PC_PURCHASE_ITEMLIST_FROMMC2`（`0x0801`：AID 4、UniqueID 8，之後每項 4 bytes：amount、index）。成功時伺服器不回結果，買到的東西直接進背包；失敗才收到 `ZC_PC_PURCHASE_RESULT_FROMMC`（`0x0135`，result 在 6，代碼照 `clif_buyvending` 的說明）。所以送出後就關掉商店視窗。以上結構的欄位位置都用 rathena 標頭在 docker 裡編譯 `PACKETVER=20260219` 取得。
  - 測試資料：Tester3 加了露天商店 1 級。第一次只給手推車使用和露天商店，登入後這兩個技能被伺服器刪掉並存回資料庫：技能樹要求先有負重量上升（MC_INCCARRY，36）5 級才能學手推車（`upstream/rathena/db/re/skill_tree.yml:249-253`），所以 `03-test-account.sql` 補上 36 級 5。露天商店要 30 SP，這個角色的 SP 上限由伺服器算成 40。
  - 2026-12-05 實測（Tester3 在 156,145、Tester 在 158,145，Tester 暫時給 100 Zeny，手推車放 2 個 Jellopy）：Tester3 用 `--skills --skill-use-test 41 --vend-test 10`，收到 `0x012d`（3 種），送 `0x01b2`（93 bytes），收到 `0x0b40`、`0x0a28`。Tester 用 `--vend-buy-test 1`，收到 `0x0131`「Tester3 的商店」，點招牌送 `0x0130`、收到 `0x0b3d`，送 `0x0801`；Tester3 收到 `0x09e5`（1 個、10 Zeny）。資料庫：Tester 的 Zeny 100→90、Jellopy 1→2，Tester3 的 Zeny 0→10、手推車剩 1 個。再跑一次賣完最後 1 個，Tester 收到 `0x0132`（全部賣完商店自動關閉），Tester3 的截圖有「我的商店：Tester3 的商店／全部賣完了」和頭上的招牌。測完 Zeny、背包、座標都改回原狀。
  - 搜尋商店見下面「商店搜尋」。
- **收購商店**（buying store，跟露天商店相反：開店的人出錢收東西）：用「簡易採購商店執照」這類道具（`upstream/rathena/db/re/item_db_usable.yml` 12548 `Buy_Market_Permit2`，script `buyingstore 2;`）或技能 ALL_BUYING_STORE 開。`buyingstore` 指令在 NPC 3 格內不會動作（`upstream/rathena/src/map/script.cpp` `npc_isnear`，距離是 `upstream/rathena/conf/battle/player.conf` 的 `min_npc_vendchat_distance`）。封包格式在 PACKETVER 20260219 下用 rathena `packets_struct.hpp` 編譯確認：
  - 伺服器回 `ZC_OPEN_BUYING_STORE`（`0x0810`，3 bytes：可收種類數 2），client 開設定視窗（沿用 NPC 商店視窗），列出背包裡的非裝備物品，每種只列一次。只能收背包裡已經有的物品，因為 `buyingstore_create` 會到背包裡找這個物品（`upstream/rathena/src/map/buyingstore.cpp`）。點物品先問收幾個、再問單價，按「開店」送 `CZ_REQ_OPEN_BUYING_STORE`（`0x0811`：長度 2、Zeny 上限 4、result 8、店名 9（80 bytes），之後每項 10 bytes：itemId u32、amount u16、price u32）。Zeny 上限 client 自動填成「清單總價」和「身上 Zeny」兩者取小，因為伺服器拒絕超過身上 Zeny 的上限（`buyingstore_create`）。店名預設「角色名 的收購店」，可以先用 `/buystore 名稱` 改（本專案自己的指令）。
  - 開店成功收到 `ZC_MYITEMLIST_BUYING_STORE`（`0x0813`：AID 4、Zeny 上限 8，之後每項 11 bytes：price u32、amount u16、type、itemId u32），左邊出現「我的收購店」小視窗，列出還要收的物品和還能付的 Zeny，按「收攤」送 `CZ_REQ_CLOSE_BUYING_STORE`（`0x0815`）。失敗收到 `0x0812`（result 2 超重、8 沒有資料）。
  - 別人的收購店在頭上顯示「[收購] 名稱」招牌，來自 `ZC_BUYING_STORE_ENTRY`（`0x0814`，86 bytes：AID 2、店名 6），`0x0816` 拿掉。點招牌送 `CZ_REQ_CLICK_TO_BUYING_STORE`（`0x0817`），收到 `ZC_ACK_ITEMLIST_BUYING_STORE`（`0x0818`：AID 4、storeId 8、Zeny 上限 12，之後每項 11 bytes，格式同 `0x0813`）。視窗只列對方要、自己背包也有（沒穿在身上）的物品，最多可賣「自己有的」和「對方還要的」兩者較少的數量。按「賣出」送 `CZ_REQ_TRADE_BUYING_STORE`（`0x0819`：AID 4、storeId 8，之後每項 8 bytes：背包 index u16、itemId u32、amount u16）。
  - 成交後，賣的人收到 `ZC_ITEM_DELETE_BUYING_STORE`（`0x081c`：背包 index 2、數量 4、單價 6），client 自己從背包扣掉（rathena 註解說這個封包取代一般的刪除物品封包）；收的人收到 `ZC_UPDATE_ITEM_FROM_BUYING_STORE2`（`0x09e6`，24 bytes：itemId 2、這次收到的數量 6、付出的 Zeny 8、剩下的 Zeny 上限 12），client 從「我的收購店」扣掉數量。全部收齊或 Zeny 用完時收到 `0x081a`（3 Zeny 用完、4 收齊），店會自動關閉；賣的人失敗時收到 `0x0824`（6 數量太多、7 對方 Zeny 不夠）。
  - 2026-12-05 實測（Tester 在 158,145、Tester3 在 156,145，Tester 暫時給 1000 Zeny 和一張 12548）：Tester 用 `--inventory --use-test 12548 --buystore-test 909,10`，收到 `0x0810`（2 種），送 `0x0811`（99 bytes），收到 `0x0813`（要 2 個 Jellopy、每個 10 Zeny）。Tester3 用 `--inventory --buystore-sell-test 1`，收到 `0x0814`「Tester 的收購店」，點招牌送 `0x0817`、收到 `0x0818`（上限 20），送 `0x0819`、收到 `0x081c`；Tester 收到 `0x09e6`（1 個、10 Zeny）。資料庫：Tester 的 Zeny 1000→990、Jellopy 1→2，Tester3 的 Zeny 0→10、Jellopy 5→4。再賣最後 1 個，Tester 收到 `0x081a`，Tester3 收到 `0x0816`（招牌消失），`buyingstores` 表清空。另外截了一張 Tester 開店後的畫面，有「我的收購店：Tester 的收購店／傑勒比結晶 x2　10 z／還能付 20 Zeny／收攤」。測完 Zeny、Jellopy、座標都改回原狀，執照刪掉。
- **商店搜尋**：用「露天商店檢索卡」這類道具開（`upstream/rathena/db/re/item_db_usable.yml` 12580 `Vending_Search_Scroll`，script `searchstores 10, SEARCHSTORE_EFFECT_NORMAL;`；12581 用 `SEARCHSTORE_EFFECT_REMOTE`）。封包格式在 PACKETVER 20260219 下用 rathena `packets_struct.hpp` 編譯確認：
  - 伺服器回 `ZC_OPEN_SEARCH_STORE_INFO`（`0x083a`，5 bytes：effect 2（0 看位置、1 直接開店）、剩餘次數 4），聊天框提示用法。官方 client 有一個輸入條件的視窗；本專案改用指令：`/search 物品名稱或編號`，後面加「 收購」改找收購商店（本專案自己的指令）。打名稱時，從外觀表找出名稱含這段文字的物品，最多 50 個；打數字就直接當物品編號。送 `CZ_SEARCH_STORE_INFO`（`0x0835`：長度 2、type 4（0 露天商店、1 收購商店）、最高價 5、最低價 9（0 代表不限，`upstream/rathena/src/map/vending.cpp`、`buyingstore.cpp` 的 searchall）、物品數 13、卡片數 14，之後每個物品編號 4 bytes）。價格範圍寫在最後：`/search 909 收購 5-10`，兩邊都可以留空（`100-`、`-500`）。rathena 在最高價小於最低價時會把兩者對調（`upstream/rathena/src/map/searchstore.cpp` `searchstore_query`），所以只給最低價時，client 會把最高價填成 1000000000（`upstream/rathena/conf/battle/items.conf` 的 `vending_max_value`）；不然「11-」會變成 0～11。卡片條件見下一點。
  - 結果是 `ZC_SEARCH_STORE_INFO_ACK`（`0x0b64`：第一頁 4、還有下一頁 5、剩餘次數 6，之後每筆 142 bytes：storeId 0、AID 4、店名 8（80 bytes）、itemId 88、type 92、price 93、amount 97、卡片 99、refine 140、grade 141）。每頁最多 10 筆（`upstream/rathena/src/map/searchstore.hpp` `SEARCHSTORE_RESULTS_PER_PAGE`）。結果用 NPC 商店視窗列出「物品 x數量　店名」和價格；有下一頁時主按鈕是「下一頁」（送 `0x0838`），沒有時是「關閉」；關閉或取消送 `CZ_CLOSE_SEARCH_STORE_INFO`（`0x083b`）。失敗收到 `0x0837`（0 找不到、1 太多、2 次數用完、3 還要等、4 那家店已經沒有這個）；`upstream/rathena/conf/battle/misc.conf` 設了兩次搜尋至少隔 10 秒、最多 30 筆結果。
  - 點一筆結果送 `CZ_SSILIST_ITEM_CLICK`（`0x083c`，14 bytes：AID 2、storeId 6、itemId 10）。effect 0 時收到 `ZC_SSILIST_ITEM_CLICK_ACK`（`0x083d`：x 2、y 4；不在同一張地圖時是 -1），聊天框顯示座標，小地圖上畫一個黃點。effect 1 時伺服器直接送那家店的物品清單（`upstream/rathena/src/map/searchstore.cpp` `searchstore_click`），沿用露天商店和收購商店的視窗。
  - 2026-12-05 實測（Tester 在 158,145 開收購商店收 Jellopy，Tester3 拿一張 12580）：Tester3 用 `--inventory --use-test 12580 --chat-test "||||||/search 傑勒比結晶 收購"`，收到 `0x083a`（effect 0、10 次），送 `0x0835`（31 bytes，名稱比對到 4 個物品編號），收到 `0x0b64`（1 筆「傑勒比結晶 x2　Tester 的收購店」、10 z、剩 9 次），截圖上有搜尋結果視窗。再用 `/search 909 收購` 加 `--store-search-test`，送 `0x083c`、收到 `0x083d`（158, 145）。Tester3 站在 156,145 時，黃點被自己的白點蓋住；移到 156,175 再測，小地圖上自己的白點下方有黃點。再用金色檢索卡 12581（effect 1）：`/search 909 收購 5-10` 找到同一筆，點下去送 `0x083c`，直接收到 `0x0818`，收購商店視窗打開。`/search 909 收購 11-` 送出 11～1000000000，收到 `0x0837`（0 找不到）和沒有結果的 `0x0b64`（伺服器在失敗後還是會送一次，用來更新剩餘次數）。修正前 client 送 11～0，伺服器把它對調成 0～11，結果找到 10 z 那一筆。
  - 卡片條件：在指令裡加 `卡:卡片名稱或編號`（可以加好幾個），會放在封包的卡片清單（物品編號後面，數量寫在 offset 14）。露天商店的結果必須至少插了其中一張卡（`upstream/rathena/src/map/vending.cpp` `vending_searchall`）；收購商店不看卡片（`upstream/rathena/src/map/buyingstore.cpp` `buyingstore_searchall` 註解「there cannot be any」）。完整寫法：`/search 物品 [卡:卡片] [收購] [最低價-最高價]`。
  - 2026-12-05 實測（Tester3 的手推車暫時放一把插了 Poring Card 4001 的 Knife 1201，用 `--skills --skill-use-test 41 --vend-test 10` 在 156,145 開露天商店；Tester 在 158,145 用 12580）：`/search 1201 卡:4001` 送 `0x0835`（23 bytes，1 個物品、1 張卡），找到 1 筆；`/search 1201 卡:4002` 收到 `0x0837`（0 找不到）。測試時發現 `--chat-test` 裡的空行不會多等 2 秒，所以兩次搜尋要分兩個 client 跑，不然第二次會因為 10 秒的搜尋間隔收到 `0x0837`（3）。測完手推車清空，Zeny、座標改回原狀，檢索卡和執照刪掉，`buyingstores` 表是空的。
- **公會**：指令 `/guild 公會名`（建立，背包要有華麗金屬 714，建立時會用掉）和 `/guildinvite 名字` 照 roBrowserLegacy `src/Controls/ProcessCommand.js:493-507`；`/gleave`（離開）、`/breakguild`（會長解散，成員要先都離開）、`$文字`（公會聊天）、Alt+G 公會視窗是本專案自己的。公會視窗（本專案自己的樣式）顯示公會名、等級、人數、會長、經驗條、公告標題，以及成員（線上的排前面）。
  - 送出的封包：建立 `CZ_REQ_MAKE_GUILD`（`0x0165`，30 bytes：CID 2、name 6）；邀請 `CZ_REQ_JOIN_GUILD2`（`0x0916`，26 bytes：name 2）；回覆邀請 `CZ_JOIN_GUILD`（`0x016b`，10 bytes：guild ID 2、answer 6，1 加入）；離開 `CZ_REQ_LEAVE_GUILD`（`0x0159`，54 bytes：guild ID 2、AID 6、CID 10、理由 14）；解散 `CZ_REQ_DISORGANIZE_GUILD`（`0x015d`，42 bytes：key 是公會名）；要資料 `CZ_REQ_GUILD_MENU`（`0x014f`，type 0 基本資料、1 成員）；聊天 `CZ_GUILD_CHAT`（`0x017e`，格式同一般聊天）。
  - 收到的封包（版本差異多，都用 rathena 標頭在 docker 裡以 `PACKETVER=20260219` 編譯確認）：`ZC_RESULT_MAKE_GUILD`（`0x0167`，0 成功、1 已在公會、2 名稱重複、3 沒有華麗金屬）；`ZC_UPDATE_GDID`（`0x02f7`，47 bytes：guild ID 2、會長旗標 14、名稱 19）；`ZC_GUILD_INFO`（`0x0b7b`，118 bytes：等級 6、人數 10、上限 14、經驗 22、經驗上限 26、名稱 46、會長名 94）；`ZC_MEMBERMGR_INFO`（`0x0b7d`，每人 58 bytes：AID 0、CID 4、職業 14、等級 16、狀態 22、職位 26、名字 34；PACKETVER 20200902 起才帶名字）；邀請 `ZC_REQ_JOIN_GUILD`（`0x016a`，30 bytes）；邀請結果 `ZC_ACK_REQ_JOIN_GUILD`（`0x0169`，2 是對方加入）；離開 `ZC_ACK_LEAVE_GUILD2`（`0x0a83`，46 bytes：CID 2、理由 6）；解散結果 `0x015e`；公告 `0x016f`；成員上下線 `ZC_UPDATE_CHARSTAT2`（`0x01f2`）；聊天 `ZC_GUILD_CHAT`（`0x017f`）。
  - 新成員加入時收不到 `ZC_UPDATE_GDID`：`clif_guild_belonginfo` 在 `guild_getposition` 找不到這個人時直接 return（`upstream/rathena/src/map/clif.cpp:8648-8658`、`upstream/rathena/src/map/guild.cpp:592-602`）。推論：`guild_member_added` 執行時，map server 手上的公會資料還沒有新成員。所以 client 沒有公會時，從 `0x0b7b` 取公會編號。另外離開公會之後伺服器還會再送一次成員清單，沒有公會時忽略它。
  - 2026-12-05 實測（兩個 client，Tester 背包暫時放一個華麗金屬）：Tester 用 `--guild-test 1 --chat-test "/guild Testers||/guildinvite Tester2||||$hello guild"`，送 `0x0165` 收到 `0x0167` 結果 0、`0x0b7b`、`0x02f7`（會長），再要資料收到 `0x0b7d`（1 人）；送 `0x0916` 收到 `0x0169` 結果 2，成員清單變 2 人；送 `0x017e`，兩邊都收到 `0x017f`「Tester : hello guild」。Tester2 用 `--guild-test 1` 收到 `0x016a`，送 `0x016b`。公會視窗截圖顯示「公會：Testers／Lv 1　人數 2 / 16　會長 Tester」和兩個成員。重新登入時 Tester2 收到 `0x02f7`，`/gleave` 送 `0x0159` 收到 `0x0a83`；Tester `/breakguild` 送 `0x015d` 收到 `0x015e` 結果 0。測完資料庫 `guild`、`guild_member` 是空的，兩個角色的 `guild_id` 是 0，華麗金屬已在建立時用掉。
  - 開除與公告（本專案自己的指令）：`/gkick 名字` 從成員清單找到 AID、CID，送 `CZ_REQ_BAN_GUILD`（`0x015b`，54 bytes：guild ID 2、AID 6、CID 10、理由 14），伺服器會檢查開除權限（`upstream/rathena/src/map/guild.cpp` `guild_expulsion`）。全公會收到 `ZC_ACK_BAN_GUILD3`（`0x0a82`，46 bytes：理由 2、CID 42）。這個封包的 CID 排在最後，和離開用的 `0x0a83`（CID 在 2）相反；`upstream/rathena/src/map/clif.cpp` 的註解寫 `<CID>.L <reason>.40B`，跟結構不一樣，這裡以 docker 編譯 `offsetof` 的結果為準。`/gnotice 標題|內文` 送 `CZ_GUILD_NOTICE`（`0x016e`，186 bytes：guild ID 2、標題 6（60 bytes）、內文 66（120 bytes），位置照 `clif_packetdb.hpp:161`），全公會收到 `0x016f`，聊天框顯示「[公會公告] 標題：內文」，公會視窗顯示標題。
  - 2026-12-05 實測（開除與公告）：Tester 用 `--chat-test "/guild Testers||/guildinvite Tester2||||/gnotice Meeting|Tonight at 9||||/gkick Tester2||||/breakguild"`，送 `0x016e`，兩邊都收到 `0x016f`「Meeting / Tonight at 9」；送 `0x015b`，兩邊都收到 `0x0a82`，CID 150001；最後解散收到 `0x015e` 結果 0。測完 `guild`、`guild_member`、`guild_expulsion` 都是空的，兩個角色的 `guild_id` 是 0，位置沒變。
  - 頭上的公會名：看到其他玩家時送一次 `CZ_REQNAME`（`0x0368`，6 bytes：unit ID 2；號碼照編譯後的 packet db，對應 `clif_parse_GetCharNameRequest`）。伺服器回 `ZC_ACK_REQNAMEALL2`（`0x0a30`，106 bytes：ID 2、名字 6、隊伍名 30、公會名 54、職位 78、稱號 102，`upstream/rathena/src/map/packets_struct.hpp:3558-3567`、`upstream/rathena/src/map/clif.cpp` `clif_name`）。名字下面多一行淡藍色「公會名 [職位]」。加入、離開、解散時伺服器也會主動送 `0x0a30`，名字下的公會行會跟著更新；自己離開公會時 client 也會先清掉。新成員剛加入那次職位是空的（和收不到 `0x02f7` 是同一個原因），重新登入後才有。
  - 2026-12-05 實測（頭上的公會名）：Tester 建立「Testers」並邀請 Tester2。Tester 的畫面依序收到 Tester2 的 `0x0a30`（沒有公會）、自己的「Testers / GuildMaster」、Tester2 的「Testers」，截圖上 Tester 名字下面是「Testers [GuildMaster]」。Tester2 重新登入後是「Testers / Newbie」；`/gleave` 之後收到公會名是空的 `0x0a30`。Tester 解散之後也一樣，截圖上名字下面沒有公會行。測完 `guild`、`guild_member` 是空的，兩個角色的 `guild_id` 是 0。
  - **職位**：client 要公會資料時，除了 type 0、1，也送 type 2（`CZ_REQ_GUILD_MENU` `0x014f`；`upstream/rathena/src/map/clif.cpp` `clif_parse_GuildRequestInfo`：1 回職位名稱和成員，2 回職位名稱和職位設定）。收到的封包（格式在 PACKETVER 20260219 下用 rathena `packets_struct.hpp` 編譯確認）：
    - `ZC_POSITION_ID_NAME_INFO`（`0x0166`，564 bytes）：20 個職位，每個 28 bytes（id、名稱 24）。
    - `ZC_POSITION_INFO`（`0x0160`）：每個 16 bytes（id、權限 mode、ranking、稅率）。權限是 `GUILD_PERM_INVITE` 0x01、`GUILD_PERM_EXPEL` 0x10、`GUILD_PERM_STORAGE` 0x100（`upstream/rathena/src/common/mmo.hpp`）。
    - 成員清單 `0x0b7d` 每筆 58 bytes，職位在 offset 26（`GUILD_MEMBER_INFO.positionID`）。公會視窗每一列顯示「名字 [職位]」。
  - 會長可以改職位（伺服器只接受會長送的，`clif_parse_GuildChangePositionInfo`、`clif_parse_GuildChangeMemberPosition` 都先檢查 `gmaster_flag`）。下面三個是本專案自己的指令：
    - `/gposname 編號 名稱`：改職位名稱。
    - `/gposright 編號 權限 稅率`：權限用字母，i 邀請、e 開除、s 倉庫，`-` 代表都沒有；稅率 0～50，伺服器用 `upstream/rathena/conf/battle/guild.conf` 的 `guild_exp_limit` 50 再夾一次。
    - 這兩個指令都送 `CZ_REG_CHANGE_GUILD_POSITIONINFO`（`0x0161`：每個 40 bytes，id、mode、ranking、稅率、名稱 24），沒改的欄位沿用目前的值。全公會收到 `ZC_ACK_CHANGE_GUILD_POSITIONINFO`（`0x0174`，格式同上）。
    - `/gpos 名字 職位`：把成員換到某個職位，職位可以寫編號或名稱。送 `CZ_REQ_CHANGE_MEMBERPOS`（`0x0155`：每筆 12 bytes，AID、CID、職位），全公會收到 `ZC_ACK_REQ_CHANGE_MEMBERS`（`0x0156`，格式相同）。職位 0 是會長，換到 0 等於讓出會長（`guild_gm_change`）。
  - 修了一個重新登入的問題：登入時 `0x0b7b` 比 `0x02f7` 先到，`0x0b7b` 的處理已經先記下公會 ID，所以 `0x02f7` 不算「新公會」，client 就沒去要成員清單，視窗只有人數、沒有成員。現在成員清單還是空的時候也會去要。
  - 2026-12-05 實測（Tester 背包暫時放一個華麗金屬）：Tester2 用 `--guild-test 1`；Tester 用 `--guild-test 1 --chat-test "/guild Testers||/guildinvite Tester2||/gposname 1 Officer||/gposright 1 ie 5||/gpos Tester2 1"`。結果：
    - 收到 `0x0166`（20 個職位）和 `0x0160`。
    - `/gposname` 送 `0x0161`（44 bytes），兩個 client 都收到 `0x0174`「1 Officer mode 0 tax 0」。`/gposright` 之後收到「mode 17 tax 5」（0x11 = 邀請＋開除）。
    - 那次 Tester 跑到設定的截圖格數就結束了，沒來得及送 `/gpos`。重新登入時發現上面那個成員清單的問題，修好再測：`/gpos Tester2 Officer` 送 `0x0155`，兩邊都收到 `0x0156`（150001 → 1）。公會視窗截圖是「Tester [GuildMaster]」「Tester2 [Officer]」。
    - 測完 Tester2 `/gleave`（`0x0159` → `0x0a83`），Tester `/breakguild`（`0x015d` → `0x015e`）。資料庫的 `guild`、`guild_member`、`guild_position`、`guild_expulsion` 是空的，兩個角色的 `guild_id` 是 0，華麗金屬已經用掉。
  - **公會技能**：要公會資料時也送 type 3，收到 `ZC_GUILD_SKILLINFO`（`0x0162`：技能點 4，之後每個 37 bytes：id u16、inf u32、level 6、sp 8、range 10、name 12（24）、up flag 36；`upstream/rathena/src/map/clif.cpp` `clif_guild_skillinfo`，只有會長拿得到 up flag，條件不夠的技能不送）。公會視窗的成員下面列出「公會技能　剩 N 點」和每個技能。名稱和最高等級來自外觀表（技能編號從 10000 開始，`GD_SKILLBASE`）。還有點數、可以升的技能右邊有「+」，點下去送一般的 `CZ_UPGRADE_SKLVL`（`0x0112`，`upstream/rathena/src/map/pc.cpp` 對公會技能轉給 `guild_skillup`）。
    - 伺服器會先送一個一般的技能更新（`0x010e`，`guild_skillupack` 呼叫 `clif_skillup`），再送新的 `0x0162`。client 不把 10000～10099 放進自己的技能清單，否則公會技能會跑進個人技能視窗。
    - 公會等級變了（`0x0b7b` 的 level 跟之前不同）時，client 重新要一次技能，因為升級會多 1 點技能點（`upstream/rathena/src/char/int_guild.cpp`）。
    - 測試用參數 `--guild-skill-test 技能ID`：那個技能的「+」出現時點一次。
  - 2026-12-05 實測（Tester 暫時設成 group 99，背包放一個華麗金屬）：`--guild-test 1 --guild-skill-test 10004 --chat-test "/guild Testers||@guildlvup 1"`。
    - 建立後收到 `0x0162`（7 個技能、0 點）。`@guildlvup 1` 後收到 `0x0b7b`，client 重新要技能，收到「7 個技能、1 點」。
    - 自動點「+」送 `0x0112`，收到 `0x0b7b`、`0x0162`（0 點）、`0x010e`（10004 Lv 1）。
    - 截圖上「擴充組合體制 Lv 1 / 10」，人數上限從 16 變 22（`guild_calcinfo`：每級 +6）。
    - 公會等級在 `@guildlvup 1` 之後還是顯示 1，因為伺服器送來的 level 就是 1；資料庫的 `guild_lv` 是 0（推論：新公會在 char server 裡的等級是 0，`guild_calcinfo` 只在計算時當成 1，所以加 1 級後是 1；下面同盟測試剛建立的公會，視窗也顯示「Lv 0」）。
    - 測完 `/breakguild`，`guild`、`guild_skill`、`guild_member` 是空的，group 改回 0。
  - **同盟與敵對**：要公會資料 type 0 時，伺服器也送 `ZC_MYGUILD_BASIC_INFO`（`0x014c`：每筆 32 bytes，relation 0 同盟／1 敵對、公會 ID、公會名 24）。公會視窗的公告下面顯示「同盟 …　敵對 …」。以下三個是本專案自己的指令，只有會長能用，對象要在視野內（`upstream/rathena/src/map/clif.cpp` 的 parse 函式先檢查 `gmaster_flag`，再用 `map_id2sd` 找人）：
    - `/gally 名字`：送 `CZ_REQ_ALLY_GUILD`（`0x0170`，14 bytes：對方 AID 2、自己 AID 6、自己 CID 10）。對方收到 `ZC_REQ_ALLY_GUILD`（`0x0171`：邀請人 AID 2、公會名 6），畫面中間出現「結盟邀請」框，按「同意」或「拒絕」送 `CZ_ALLY_GUILD`（`0x0172`：邀請人 AID 2、答案 6）。結果是 `ZC_ACK_REQ_ALLY_GUILD`（`0x0173`：0 已經是同盟、1 被拒絕、2 成功、3 對方同盟太多、4 我方同盟太多、5 不能結盟）。成功後兩邊的所有成員都會再收到一次 `0x014c`（`upstream/rathena/src/map/guild.cpp` `guild_allianceack`）。
    - `/genemy 名字`：送 `CZ_REQ_HOSTILE_GUILD`（`0x0180`，6 bytes：對方 AID 2），結果是 `ZC_ACK_REQ_HOSTILE_GUILD`（`0x0181`：0 成功、1 太多、2 已經是、3 不能設）。敵對是單方面的，只有自己的公會會更新清單。
    - `/gunally 公會名`：送 `CZ_REQ_DELETE_RELATED_GUILD`（`0x0183`：公會 ID 2、relation 6），收到 `ZC_DELETE_RELATED_GUILD`（`0x0184`，欄位相同）。
    - `--guild-test 1|0` 也會自動回答結盟邀請。
  - 2026-12-05 實測（Tester、Tester3 背包各暫時放一個華麗金屬）：
    - Tester3 用 `--guild-test 1 --chat-test "/guild Others"`；Tester 用 `--chat-test "/guild Testers||/gally Tester3"`，送 `0x0170`。Tester3 收到 `0x0171`「Testers」，自動送 `0x0172`。Tester 收到 `0x0173`（2）。兩邊都收到 `0x014c`（36 bytes），Tester 的公會視窗顯示「同盟 Others　敵對 無」。
    - Tester 重新登入後 `/gunally Others` 送 `0x0183`、收到 `0x0184` 和空的 `0x014c`。`/genemy Tester3` 送 `0x0180`、收到 `0x0181`（0）和「敵對 Others」。再 `/gunally Others` 收到 `0x0184`。
    - 測完兩邊 `/breakguild`，`guild`、`guild_alliance`、`guild_member` 是空的，華麗金屬已經用掉。
  - **公會徽章**：
    - 2019-07-24 以後的官方 client 改成透過 rathena 的 web-server 上傳徽章，map server 只收版本號（`CZ_REQ_ADD_NEW_EMBLEM` `0x0b46`，`upstream/rathena/src/map/clif.cpp` `clif_parse_GuildChangeEmblem2`；上傳介面在 `upstream/rathena/src/web/emblem_controller.cpp`）。本專案的 docker 建置是 `-DENABLE_WEB_SERVER=OFF`（`server/rathena.Dockerfile`），所以改走 map server 仍保留的舊路徑：
    - 上傳：`/emblem 檔案路徑`（本專案自己的指令，只有會長能用）。client 讀 24x24 的 BMP，用 zlib 壓縮後送 `CZ_REGISTER_GUILD_EMBLEM_IMG`（`0x0153`：長度 2，資料從 4 開始）。伺服器端 `clif_validate_emblem` 會把資料解壓到最多 1800 bytes，並檢查 BMP 標頭的檔案大小欄位；所以 client 先擋掉不是 24x24 或超過 1800 bytes 的檔案。24 位元的 24x24 BMP 是 1782 bytes。
    - 成功後，公會成員各收到一次 `ZC_GUILD_EMBLEM_IMG`（`0x0152`：公會 ID 4、徽章版本 8、壓縮 BMP 從 12 開始），周圍的人收到 `ZC_CHANGE_GUILD`（`0x0b47`，14 bytes：公會 ID 2、版本 6、AID 10）（`upstream/rathena/src/map/guild.cpp` `guild_emblem_changed`）。
    - 下載：角色出現的封包裡有公會 ID（`GUID`，偏移 49）和徽章版本（`GEmblemVer` u16，偏移 53；走路中的封包往後 4 bytes）。偏移是用 rathena 標頭在 PACKETVER 20260219 編譯取得的。client 第一次要畫某個公會、或版本變了時，送一次 `CZ_REQ_GUILD_EMBLEM_IMG`（`0x0151`，6 bytes：公會 ID 2）。伺服器在公會沒有徽章時不回應（`clif_guild_emblem` 在 `emblem_len <= 0` 時直接 return）。
    - 顯示：解壓後用 BMP 讀取器讀，洋紅色 `#FF00FF` 當透明。徽章畫在頭上公會名稱的左邊，公會視窗的人數那一列右邊也有一份。
  - 2026-12-05 實測（Tester 背包暫時放一個華麗金屬，徽章是用 PIL 畫的 24x24、1782 bytes 測試圖，藍底黃十字、四角洋紅）：
    - Tester `--chat-test "/guild Testers||/emblem <檔案>"`：送 `0x0153`（85 bytes），收到 `0x0152`（93 bytes，版本 1，解出 24x24）和 `0x0b47`。截圖上 Tester 頭上「Testers [GuildMaster]」左邊有徽章，四角是透明的。
    - 已在旁邊的 Tester2（不在公會裡）收到 `0x0b47` 後送 `0x0151`、收到 `0x0152`。之後 Tester2 重新登入，從角色出現封包的版本號送 `0x0151`，截圖上 Tester 頭上也有徽章。
    - Tester 重新登入後，公會視窗右邊也畫出徽章。
    - 測完 `/breakguild`，`guild`、`guild_member` 是空的，華麗金屬已經用掉。
- **好友**：Alt+H 開好友視窗（本專案自己的樣式），線上的排前面，綠點是線上。`/friend 名字` 送 `CZ_ADD_FRIENDS`（`0x0202`，26 bytes：name 2），`/unfriend 名字` 從名單找到對方再送 `CZ_DELETE_FRIENDS`（`0x0203`，10 bytes：AID 2、CID 6）。兩個都是本專案自己的指令。
  - 登入時收到 `ZC_FRIENDS_LIST`（`0x0201`，每人 32 bytes：AID、CID、name；PACKETVER 20200902 以後又帶名字，`upstream/rathena/src/map/packets.hpp` 的 `PACKET_ZC_FRIENDS_LIST_sub`），線上的好友再各收到一個 `ZC_FRIENDS_STATE`（`0x0206`，35 bytes：AID 2、CID 6、offline 10、name 11）；好友上下線時也是這個封包。結構大小在 docker 裡用 rathena 標頭編譯確認。
  - 被邀請時收到 `ZC_REQ_ADD_FRIENDS`（`0x0207`，34 bytes：AID 2、CID 6、name 10），畫面中間跳出「同意／拒絕」，回 `CZ_ACK_REQ_ADD_FRIENDS`（`0x0208`，14 bytes：AID 2、CID 6、reply 10 是 4 bytes，1 同意）。結果是 `ZC_ADD_FRIENDS_LIST`（`0x0209`，36 bytes：result 2、AID 4、CID 8、name 12；result 0 成為好友、1 被拒絕、2 自己名單滿、3 對方名單滿，見 `clif_friendslist_reqack` 的說明），兩邊都會收到。被刪除時收到 `ZC_DELETE_FRIENDS`（`0x020a`，10 bytes）。
  - 2026-12-05 實測（兩個 client）：Tester `/friend Tester2`，Tester2 用 `--friend-test 1` 收到 `0x0207`、送 `0x0208`，兩邊收到 `0x0209` 結果 0，資料庫 `friends` 表兩個方向各一筆。重新登入兩邊都收到 36 bytes 的 `0x0201`（1 人）和 `0x0206`（對方線上），好友視窗顯示「好友 1/1」、Tester2 綠點「線上」。Tester2 `/unfriend Tester` 送 `0x0203`，兩邊收到 `0x020a`；另外在 Tester2 離線時由 Tester `/unfriend Tester2`，也刪得掉（rathena 改經 char server 處理）。測完 `friends` 表是空的。
- **小地圖**：畫面右上角（本專案自己的外框，Ctrl+Tab 開關），底圖是 `data/texture/유저인터페이스/map/<地圖名>.bmp`。這些圖是正方形，地圖保持長寬比置中，旁邊用洋紅色補滿（prontera 312×392 的圖左右兩側是洋紅色），所以洋紅色當透明，座標換算也照同樣的方式：長邊撐滿、短邊置中。找不到圖時改用 GAT 的可走格子畫一張灰階圖。圖上有自己（白點）、同地圖的隊友（粉紅點）和 NPC 標記，下面一行是地圖名稱和自己的座標。
  - NPC 標記來自 `ZC_COMPASS`（`0x0144`，23 bytes：npcId 2、type 6、xPos 10、yPos 14、id 18、color 19），type 0 顯示 15 秒、1 一直顯示到換地圖、2 移除（`upstream/rathena/src/map/clif.cpp` 的 `clif_viewpoint` 說明），以 (npcId, id) 當索引，顏色 0x00RRGGBB。
  - 隊友位置來自 `ZC_NOTIFY_POSITION_TO_GROUPM`（`0x0107`，10 bytes：AID 2、xPos 6、yPos 8）和 `ZC_ADD_MEMBER_TO_GROUP` 的 x 18、y 20。2026-12-05 兩個 client 實測：Tester 在 156,145、Tester2 在 168,145，Tester 用 `--chat-test "/organize DotTest||/invite Tester2"`、Tester2 用 `--party-test 1`，Tester 收到兩次 `0x0107`，小地圖上白點右邊約 6 像素有粉紅點（12 格 × 160/392 ≈ 4.9 像素，加上兩個點的寬度），位置正確。測完兩人都 `/leave`，`party` 資料表是空的，座標改回原位。
  - 2026-12-05 實測：`--npc-test "Guide:1,1"`（Prontera Guide 的「Main Facilities」→「Tool Shop」）收到 `0x0144`：type 1、134,221、id 0、紅色（`upstream/rathena/npc/re/guides/guides_prontera.txt:29` 的 `viewpoint 1,134,221,0,0xFF0000`），截圖上小地圖對應位置有紅點。`--npc-test "Guide:1,1,12,3"` 再選「Remove Marks from Mini-Map」，收到 id 0～8 的 type 2，紅點消失。原本做了閃爍效果，但截圖剛好都落在熄滅的時候，不好驗證，改成一直顯示。
- **快捷列**：畫面下方、聊天框右邊（本專案自己的樣式），一排 9 格對應 F1～F9，左邊的數字是目前第幾排，點它換下一排（共 4 排）。
  - 進場時伺服器送兩次 `ZC_SHORTCUT_KEY_LIST`（`0x0b20`，271 bytes：rotate 2、tab 3，從 5 開始 38 格、每格 7 bytes：isSkill 0、id 1、count 5），只用 tab 0。結構在 `upstream/rathena/src/map/packets_struct.hpp` 的 `HOTKEY_SAVING` 段，以 `PACKETVER=20260219` 編譯算出。
  - 設定：把背包的格子或技能視窗的技能列拖到快捷列上，送 `CZ_SHORTCUT_KEY_CHANGE2`（`0x0b21`，13 bytes：tab 2、index 4、格子 6）；技能存當下的等級，被動技能不能放。右鍵清空一格。換排送 `CZ_SHORTCUTKEYBAR_ROTATE2`（`0x0b22`，5 bytes：tab 2、rowshift 4）。
  - 使用：按 F1～F9 或點格子。物品找背包裡同 ID 的第一格，消耗品就使用，裝備就穿或脫；技能照技能視窗雙擊的流程走。物品格右下角是背包裡的總數，技能格是等級。
  - 技能視窗的技能列改成：單擊開始拖曳，雙擊使用。
  - 2026-12-05 實測：在資料庫給測試角色 3 瓶紅色藥水（501），`--hotkey-test 501` 拖到 F1 送出 `0x0b21`，按 F1 送出 `0x0439`、收到 `0x01c8`，F1 格的數量變成 2，有截圖確認；重新登入後 `0x0b20` 的 tab 0 有 1 格，表示伺服器有存。測試角色現在留著 2 瓶紅色藥水和這格快捷鍵。
- **技能**：Alt+S 開關技能視窗，樣式是本專案自己設計的。
  - 清單來自伺服器：`0x010f`（`ZC_SKILLINFO_LIST`，進場時送）、`0x0111`（新增）、`0x010e`／`0x07e1`（等級變動）、`0x0441`（刪除）。PACKETVER 20260219 的 Main client 低於 `PACKETVER_RE_NUM >= 20190807`，所以 rathena 用的是帶 24 bytes 名稱的 `SKILLDATA`（每筆 37 bytes）和舊的封包 ID（`upstream/rathena/src/map/packets_struct.hpp`）。
  - 每列顯示圖示、名稱、等級、SP、目標類型（被動／自身／攻擊／輔助／地面，依 `upstream/rathena/src/map/skill.hpp` 的 `e_skill_inf`）。名稱、最高等級、說明取自 twRO 的 `skillinfolist.lub`、`skilldescript.lub`，由 `build_appearance.py` 寫進外觀表（§5）；圖示是 `data/texture/유저인터페이스/item/{技能英文代號}.bmp`，跟 roBrowserLegacy `src/UI/Components/SkillList/SkillListCommon.js` 一樣。滑鼠移到列上會顯示說明（去掉 `^RRGGBB` 顏色碼）。
  - 有技能點、伺服器標記可升級（`upFlag`）時「+」會亮，按下送 `CZ_UPGRADE_SKLVL`（`0x0112`）。
  - 雙擊使用：自身技能直接送 `CZ_USE_SKILL`（`0x0438`）；攻擊、輔助技能要再點一個單位（玩家也可以），地面技能要再點地面（`0x0366`），Esc 取消。目標太遠時，rathena 的 `unit_skilluse_id2`（`upstream/rathena/src/map/unit.cpp`）會直接丟掉請求，但角色在走路時會先記下來，進入範圍再放（`stepaction`）。所以 client 先送走路，緊接著送技能請求。
  - 伺服器回覆：`0x0b1a` 開始詠唱（有詠唱時間時頭上畫詠唱條）、`0x01de` 傷害技能（施放者做攻擊動作、目標受傷、冒數字）、`0x09cb` 無傷害技能（治癒術的治療量在等級欄位，冒綠色數字）、`0x0117` 地面技能、`0x01b9` 詠唱被打斷、`0x043d` 技能後延遲、`0x0a27` 回復量、`0x0110` 失敗原因。
  - rathena 開啟 `skillup_limit` 時，一轉職業要把初心者的 9 點技能點用完，伺服器才會用一轉的技能樹計算（`upstream/rathena/src/map/pc.cpp` 的 `pc_calc_skilltree_normalize_job`）；沒用完的話，技能清單只有初心者技能。
  - 技能樹檢視（2026-12-05）：技能視窗底部的「技能樹」按鈕切換成樹狀檢視，再按「清單」切回。
    - 版面照 client 的 `skillinfoz/skilltreeview.lub`：`SKILL_TREEVIEW_FOR_JOB[職業] = {[格子] = 技能}`，一列 7 格（格子 7 是第二列第一格）。
    - 上方一個分頁對應一個職業，從初心者排到自己的職業（照 `skillinfoz/jobinheritlist.lub` 的 `JOB_INHERIT_LIST`／`JOB_INHERIT_LIST2` 往上找），預設打開最後一頁。分頁名稱是 `datainfo/pcjobname.lub` 的英文職業名。
    - 每格畫技能圖示和「目前等級/最高等級」。學過的技能框是金色；伺服器沒有列出（還不能學）的技能圖示變暗、等級顯示「-」；可以點時右上角有小「+」。點「+」加點，雙擊使用，拖曳放到快捷列，滾輪捲動，和清單檢視相同。
    - 技能之間的前置條件線（`skillinfolist.lub` 的 `_NeedSkillList`）沒有畫。
    - 2026-12-05 實測（Tester3，商人）：
      - `--skills --skill-tree` 截圖有 Novice、Merchant 兩個分頁，商人頁的格子位置照 `skilltreeview.lub`。
      - `--skill-tab-test 0` 點 Novice 分頁，畫面換成初心者頁（基本技能 9/9）。
      - `--skill-toggle-test` 從清單點「技能樹」按鈕，切成樹狀檢視。
      - 暫時把技能點設成 1，`--skills --skill-tree --skill-up-test 37`：點樹狀檢視裡降價（37）的「+」，送出 `0x0112`，收到 `0x010e`，等級變成 1/10。測完刪掉這筆技能、技能點改回 0。
      - `--skills --skill-tree --skill-use-test 41`：在樹狀檢視雙擊露天商店（41），送出 `0x0438`；伺服器回 `0x0110`「附近有 NPC，不能在這裡做」，表示請求有送到。
      - `--skills --skill-tree --skill-hotkey-test 41`：從樹狀檢視按住露天商店拖到 F1 放開，再按 F1。資料庫 `hotkey` 多了一筆（slot 0、type 1、技能 41、等級 1），按 F1 送出 `0x0438`。測完刪掉這筆（原本沒有快捷鍵）。
      - 捲動：樹狀檢視一次顯示 4 列。暫時把 Tester3 的 `class` 改成 10（鐵匠，5 列），`--skills --skill-tree --skill-scroll-test` 在視窗上滾一格，截圖上的格子往上移一列、捲軸跟著移動；分頁是 Novice、Merchant、Blacksmith 三頁。測完 `class` 改回 5。
- **技能特效**（2026-12-05）：
  - 對照表：外觀表的 `effects` 和 `skill_effects`，由 `build_appearance.py --effect-reference` 從 roBrowserLegacy 的 `src/DB/Effects/EffectTable.js`、`src/DB/Skills/SkillEffect.js` 取出（§5）。只取 STR、SPR、CYLINDER、3D、QuadHorn、2D 六種，加上 FUNC 裡的 BoltRain、IceSpikes、LockOnTarget；roBrowserLegacy 表裡其他的 FUNC（145 列，每列呼叫一段 JavaScript，交給 CastCone、CastRing、CastCircle、SpiritSphere、IceSpikes、LockOnTarget 等類別）、RSM、PRIM、WATERFALL、TRAIL，本專案還沒畫。
    - 3D 列收有貼圖檔（`file`）或精靈圖（`spriteName`）的列。2026-12-05 起也收 `spriteName` 的列，共 30 列（例如效果 22 視線術的 `sight`、24 的 `fireball`、怪物的 `../npc/*_bullet` 投射物）；兩者都有時用精靈圖，和 `ThreeDEffect.js` 相同。
  - 什麼時候播放（照 `SkillEffect.js` 開頭的說明）：
    - 攻擊技能 `ZC_NOTIFY_SKILL`：施放者身上播 `effectIdOnCaster`、`damageEffectIdOnCaster`；目標身上播 `damageEffectIdOnTarget`；有傷害時，再在目標身上播 `hitEffectId`。
    - 輔助技能 `ZC_USE_SKILL`：目標身上播 `effectId`，施放者身上播 `effectIdOnCaster`；成功時，再各自播 `successEffectId` 和 `successEffectIdOnCaster`。
    - 地面技能 `ZC_NOTIFY_GROUNDSKILL`：在格子上播 `groundEffectIdByLevel`，依等級選，超過的用最後一個。`groundEffectId` 不在這裡播，地上留下的效果改由下一點的技能物件負責。
    - 技能物件（安全之壁、火牆、聖域、陷阱等留在地上的效果）：
      - `ZC_SKILL_ENTRY5`（`0x09ca`，23 bytes）：長度 2、物件 ID 4、施放者 8、x 12、y 14、物件種類（`UNT_*`）16、範圍 20、看得見 21、技能等級 22（`upstream/rathena/src/map/clif.cpp` 的 `clif_getareachar_skillunit`）。
      - `ZC_SKILL_DISAPPEAR`（`0x0120`，6 bytes）：物件 ID 2。
      - 物件種類對應的效果照 roBrowserLegacy `src/DB/Skills/SkillUnit.js`，由 `build_appearance.py` 寫進外觀表的 `skill_units`（§5）。
      - 第一次看到看得見的物件時，在它的格子上播放這些效果，播完從頭再播，直到收到 `0x0120` 或換地圖。看不見的物件（藏起來的陷阱）不播。
      - 地圖格子變更：`ZC_UPDATE_MAPINFO`（`0x0192`，24 bytes）：x 2、y 4、格子種類 6、地圖名 8（16 bytes，含 `.gat`）（`upstream/rathena/src/map/clif.cpp` 的 `clif_changemapcell`）。冰牆放下時每格送種類 5（牆），消失時送回原本的種類。client 只改目前地圖的格子（`ro_core` 新增 `GatMap::set_terrain`），之後的走路與尋路都照新的種類。
    - 伺服器直接指定的效果：`ZC_NOTIFY_EFFECT2`（`0x01f3`，10 bytes：AID 2、效果 6）和 `ZC_NOTIFY_EFFECT3`（`0x0b69`，18 bytes，多一個 u64 數值在 10）。效果編號同 `upstream/rathena/doc/effect_list.txt`，例如 GM 指令 `@effect`。
  - STR（`data/texture/effect/*.str`）：讀法照 roBrowserLegacy `src/Loaders/Str.js`，新增在 `ro_core` 的 `ro/str.hpp`，有單元測試 `ro_str`。
    - 檔案格式：「STRM」、版本 0x94、fps、最後一格、圖層數，再跳過 16 bytes。每個圖層有貼圖數、每張 128 bytes 的貼圖名，以及每格 124 bytes 的關鍵格。
    - 每個圖層在某一格的樣子照 `src/Renderer/Effects/StrEffect.js` 的 `calculateAnimation`：找到不晚於這一格的最後一個來源格（type 0），再加上緊接在後的變化格（type 1）乘以經過的格數。
    - 畫法：每個圖層畫成一個面向鏡頭的四邊形，大小是 35 像素一格。用關鍵格的角度旋轉，再以 (320, 320) 為原點位移。沒有跟著單位的效果往下移半格（`StrEffect.vs`）。混色用關鍵格的 D3DBLEND 值，但不改畫面的 alpha（很多關鍵格用 DST_ALPHA，改了會讓後面的效果變暗）；不寫入深度；只丟掉透明或全黑的像素。
    - 效果跟著單位時，位置每格更新。播到最後一格就結束。
  - CYLINDER（圓柱，照 roBrowserLegacy `src/Renderer/Effects/Cylinder.js`、`Cylinder.vs`）：
    - 貼圖是 `data/texture/effect/<textureName>.tga`。圓周分成 `totalCircleSides` 段（預設 20），畫其中 `circleSides` 段；底圈半徑 `bottomSize`、頂圈半徑 `topSize`、高度 `height`，單位都是格。
    - `animation` 1～5 依播放進度改變高度或半徑（例如 1 是前 1 秒從 0 長到 `height`）；`fade` 在前 1/4 淡入、後 1/4 淡出，最大 alpha 是 `alphaMax`；顏色是 `red`／`green`／`blue`。
    - `rotate` 會依時間繞直立軸旋轉（每毫秒 1/4 度）；`angleX`／`angleY`／`angleZ` 是固定角度，`posX`／`posY`／`posZ` 是位移（格）。
    - 混色：來源固定 SRC_ALPHA，目的是 `blendMode` 對到的值（`Cylinder.js` 自己的編號，1 ZERO、2 ONE……15 SRC_ALPHA_SATURATE）。
    - 沒有 `duration` 的列當成 1 秒。`rotateToTarget`、`rotateWithSource`、`rotateWithCamera`、`fixedPerspective`、`zIndex` 還沒照做。
  - 3D（貼圖粒子，照 roBrowserLegacy `src/Renderer/Effects/ThreeDEffect.js`）：
    - 貼圖是 `data/texture/<file>`。每列產生 `duplicate` 個（-1 當成 999），相隔 `timeBetweenDupli` 毫秒（預設 200）；每個在產生時各自抽隨機值。
    - 位置（格，x、y 是地圖平面，z 往上）：`posx`、`posxStart`／`posxEnd`、`posxRand`、`posxRandDiff`、`posxStartRand`（＋`Middle`）、`posxEndRand`（＋`Middle`），y、z 同樣；從開始到結束線性移動，`posxSmooth` 等改用 log10 曲線。`rotatePosX`／`rotatePosY`、`nbOfRotation`、`rotateLate`、`rotationClockwise` 繞圈；`arc` 往上拱。
    - 大小（35 像素一格）：`size`、`sizeDelta`、`sizeStart`／`sizeEnd`、`sizeX`／`sizeY`、`sizeStartX` 等、`sizeRand`、`sizeRandX`／`sizeRandY`（＋`Middle`，預設 100）、`sizeSmooth`。
    - 透明度：`alphaMax`（＋`alphaMaxDelta`）、`fadeIn`（前 1/4）、`fadeOut`（後 1/4）、`sparkling`（`sparkNumber`）。顏色 `red`／`green`／`blue`。角度 `angle`，`rotate` 時轉到 `toAngle`。
    - 混色：來源 SRC_ALPHA，目的是 `blendMode`（和 CYLINDER 同一套編號）。
    - 會飛的列：效果在目標身上時，另一端是施放者，反過來也一樣（照 `EffectManager.js` 的 `otherAID`）。`fromSrc` 從這一端飛到另一端，`toSrc` 反過來；起訖點加上 `xOffset`／`yOffset`／`zOffset`、`zOffsetStart`／`zOffsetEnd`，再各自加上 `posxStartRand`、`posxEndRand` 等對稱的隨機偏移。`retreat` 在路徑中段往回拉，`rotateToTarget` 讓貼圖朝向飛行方向，`endCellOffset` 把終點移幾格。找不到另一端的單位時不畫。
    - 精靈圖的 3D（`spriteName`，2026-12-05）：讀 `data/sprite/이팩트/<spriteName>` 的 spr/act，用 action 0；有 `playSprite` 時照 action 的間隔換格，沒有時固定第 0 格（`ThreeDEffect.js` 的 render）。那一格先畫成一張圖，再當成這顆粒子的貼圖：寬高是圖的像素乘上 size／100（`ThreeDEffect.js` 的 `width *= scale / 100 * sizeX`），中心放在精靈圖的原點，顏色、透明度、混色和旋轉照一般 3D 粒子。`ro_client` 新增 `MapRenderer::add_texture`，把畫好的格子以「路徑#格數」當貼圖名稱存起來。
      - 2026-12-05 實測：`--effect-test 22`（視線術，`sight` 10 顆）截圖上角色旁有一團火焰精靈圖；`--effect-test 62`（`sight` 8 列各 4 顆）截圖上角色周圍有好幾個小火焰。沒有和官方 client 對照大小。
    - 還沒照做：`fileList`（換貼圖動畫）、`track`（函式）、`rotateWithCamera`、`overlay`、`zIndex`、`shadowTexture`；精靈圖只用 action 0，沒有照 `ThreeDEffect.js` 依鏡頭方向選 action。
  - FUNC 的 BoltRain（2026-12-05，冰箭術效果 26、火箭術效果 31，照 roBrowserLegacy `src/Renderer/Effects/BoltRainSim.js`、`BoltRain.js`）：
    - FUNC 列會執行一段 JavaScript。`build_appearance.py` 只認得把工作交給 `new BoltRain(..., 'cold'|'fire')` 的列，寫成 `{type: "FUNC", func: "BoltRain", arg}`；其他 FUNC 列還是略過。
    - 箭數是技能傷害封包 `0x01de` 的次數（`count`，上限 50），所以 `damageEffectIdOnTarget` 的效果多帶一個次數。
    - 照 `BoltRainSim.js`：第 12 tick 射出第一支，之後每 10 tick 一支（60 tick 一秒）。起點在目標旁 (25 + r(10), 15 + r(10)) 高 60，朝腳邊 (r(4) − 2, r(4) − 2) 每 tick 飛 2.75 單位（5 單位一格，等於本專案的世界單位）。落地後剩 25 tick，最後 20 tick 淡出。
    - 每支箭是沿飛行線交叉的兩片四邊形（一平一直），冰箭用 `icearrow.tga`（半長 11.5、半寬 3.8），火箭每 tick 換 `불화살1`–`6.tga`（半長 14、半寬 3.5）。
    - 落地時在腳下開一個圈（primitive 12：30 tick，半徑速度 1.2、每 tick 減 1.2／70×2，寬 10，10 段，透明度每 tick 加 25.4，第 20 tick 起淡出），冰箭用 `ring_blue.tga`、火箭用 `ring_yellow.tga`。混色是一般的 SRC_ALPHA／1−SRC_ALPHA。
    - 沒有照做：火箭的火花（`planSparks`，用 `particle4` 精靈圖往回飛）、音效。
    - 2026-12-05 實測：`--effect-test 26`、`--effect-test 31` 截圖上角色腳邊有藍色／黃色的圈和斜插下來的箭。Tester 和 Tester3 同時上線，Tester3 暫時設成 group 99，`@pvpon` 後 `@useskill 14 2 Tester`（冰箭術 2 級）：兩個 client 都收到 `0x01de`，都播放效果 26、2 支箭。測完 `@pvpoff`、group 改回 0、Tester3 的 SP 改回 37；Tester 的 HP 仍是 63。
  - FUNC 的 IceSpikes（2026-12-05，冰凍術效果 27、28，照 roBrowserLegacy `src/Renderer/Effects/IceSpikesSim.js`、`IceSpikes.js`）：
    - `build_appearance.py` 把用 `new IceSpikes` 的 FUNC 列寫成 `{func: "IceSpikes", arg: "path"|"shards"}`：用 `planIcePath` 的是 `path`（效果 27，在施放者身上），用 `planIceShards` 的是 `shards`（效果 28，在目標身上）。
    - `path`：從施放者往目標的直線上，從 5 單位開始每 2 單位、每 tick 一根，離目標 2.5 單位內停；每根偏離直線 (5 + r(10))／10，底面半寬 (60 + r(40))／100，高 (150 + r(30))／10，仰角 75 + r(30) 度。效果共 150 tick。沒有另一端（目標）時不播。
    - `shards`：腳下 8 根，偏離 (1 + r(4))／10，半寬 (100 + r(250))／100，高 (200 + r(100))／10，仰角 80 + r(20) 度，透明度 200。效果共 100 tick。
    - 每根是四個三角面的尖錐，從地下 30 單位沿自己的軸往上推（第一個 tick 3 單位、逐漸變慢、第 20 tick 停），活 40 tick、第 30 tick 起淡出。貼圖 `ice.tga`，每面 U 佔 0.25，一般 alpha 混色。
    - 2026-12-05 實測：`--effect-test 28` 截圖上角色腳邊有幾根往上的白色冰錐。Tester 和 Tester3 同時上線，Tester3 暫時設成 group 99，`@pvpon` 後 `@useskill 15 1 Tester`（冰凍術）：兩個 client 都收到 `0x01de`，播放效果 27（3 根，兩人相距 2 格）和 28（8 根）。測完 `@pvpoff`、group 改回 0、Tester3 的 SP 改回 37；Tester 的 HP 是 63，沒有留下冰凍狀態。
  - FUNC 的 LockOnTarget（2026-12-05，詠唱鎖定圈效果 60，照 roBrowserLegacy `src/Renderer/Effects/LockOnTarget.js`、`.vs`、`.fs`）：
    - 觸發照 `src/Engine/MapEngine/Entity.js` 的詠唱處理：收到 `0x0b1a`（`ZC_USESKILL_ACK`，詠唱開始）、有詠唱時間、目標是別的單位時，在目標身上播放效果 60，持續整段詠唱時間。
    - 貼地畫一張 `lockon128.tga`：寬 (6 − t) × 3 格，t = 經過毫秒／50 限制在 1～5（250 ms 內從 15 格縮到 3 格）；每 4 ms 轉 1 度；綠、藍兩色每 20 ms 降一階、400 ms 一輪（紅色閃爍）。roBrowserLegacy 先把貼圖本身轉 45 度再上傳，本專案改成把四邊形多轉 45 度（推論：圖是圓形準星，看起來相同；四角裁切的差異沒有對照）。
    - 2026-12-05 實測：Tester 和 Tester3 同時上線，Tester3 暫時設成 group 99、SP 200，`@pvpon` 後 `@useskill 14 10 Tester`（冰箭術 10 級）。兩個 client 都播放效果 60（3,733 ms），截圖上 Tester 腳下有白色的旋轉圓圈、Tester3 頭上有詠唱條；詠唱完播放效果 26，10 支箭。測完 `@pvpoff`、group 改回 0、Tester3 的 SP 改回 37、Tester 的 HP 從 59 改回 63。
  - 詠唱光環（2026-12-05，照 roBrowserLegacy `src/Engine/MapEngine/Entity.js` 的詠唱處理與 `src/DB/Skills/CastAuraRule.js`）：
    - 收到 `0x0b1a` 且有詠唱時間時，在施放者身上依封包的屬性欄位播放光環：0 → 12、1 → 54、2 → 57、3 → 55、4 → 56、5 → 59、6 與 8 → 58、7 與 9 → 454。技能 5401～5507、6001～6006 不播。
    - 這些效果是 CYLINDER 列，本身沒寫 duration 時改用詠唱時間當壽命（roBrowserLegacy `src/Renderer/EffectManager.js` 的 `Params.Inst.duration` 也是這樣取值）。
    - 個別技能的設定（`SkillEffect.js`，`build_appearance.py` 寫進 `skill_effects` 的 `castAuraEffectId`、`hideCastAura`、`beginCastEffectId`）：有 `castAuraEffectId` 的技能改播它（清單就逐一播放，73 個技能）；`hideCastAura` 的不播（15 個）；5401～5507、6001～6006 沒有自己的光環也不播。`beginCastEffectId`（24 個）在詠唱開始時播在施放者身上，同 `EffectManager.spamSkillCast`。
    - 2026-12-05 實測：Tester3 以 group 99 對 Tester `@useskill 62 1 Tester`（狂擊，`hideCastAura`）：兩個 client 只播鎖定圈（350 ms）和效果 149，沒有光環；接著 `@useskill 14 1 Tester` 照樣播效果 54。測完狀態都改回。
    - FUNC 的 CastCircle 魔法陣（照 roBrowserLegacy `src/Renderer/Effects/CastCircleSim.js`、`CastCircle.js`）：`build_appearance.py` 把 `new CastCircle(...)` 寫成 `{func: "CastCircle", arg: "貼圖" 或 "貼圖:模式"}`，目前有 6 個（1449、1709、`ef_cast_circle_blue`、`_red`、`_violet`、`_yellow`）。三條傾斜的帶子（腳半徑 4.5／5／5.5 單位、仰角 70／57／45 度、315 度弧、每 tick 轉 3／4／5 度、高 25／22／19）加一條直立脈動的帶子（半徑 4、高 250、alpha 70），各 21 點，90 tick 長高；總長 = 詠唱毫秒／16（至少 70 tick），最後 40 tick 淡出。模式 1 粉紅、加法混色；模式 2 淡藍；其餘白色、一般 alpha。
    - 2026-12-05 檢查：`--effect-test ef_cast_circle_blue` 和沒有效果的截圖比對，差異只在角色周圍約 190×200 像素，放大後看得到淡藍的光柱與環。在普隆德拉的淺色石板上很淡，沒有跟官方畫面比對。
    - 2026-12-05 實測：同上面 LockOnTarget 的冰箭術 10 級測試，兩個 client 都播放效果 54（`ring_blue.tga` 三層圓柱），截圖上 Tester3 身邊有藍色光柱。測完 Tester 的存檔座標變成 151,191，已改回 156,191。
  - FUNC 的 CastRing、CastCone（2026-12-05，照 roBrowserLegacy `src/Renderer/Effects/CastRingSim.js`、`CastRing.js`、`CastConeSim.js`、`CastCone.js`）：
    - `build_appearance.py` 的寫法：CastRing 是 `arg: "貼圖|參數1|參數2|cycle"`（6 列：1556、1565、1938、2367、2369、911）；CastCone 是 `arg: "pulse|variant|ground"`（8 列：830、831、840～843、845、2368）。都在詠唱期間播放，總長 = 詠唱毫秒／16，CastRing 至少 56 tick、CastCone 至少 120 tick（pulse 至少 100）。
    - CastRing：兩圈（alpha 基數 45、25），每圈 4 條帶子（起點 180／270／0／90 度，alpha 再加 135／90／45／0）。每 tick 腳半徑從 4.1 加 0.07、傾角從 80 減 1；腳半徑小於 4 時變亮，之後每 tick 淡 3，淡完再從 3.37 重來（最後 30 tick 不重來）。帶長 20～17（參數 2 是 25～22，參數 22 是 15～12 且變亮較慢），上下起伏 30%。顏色由參數查 `ARG_MODE`／`RING_MODES`，`cycle` 每 25 tick 換一次色。本專案每畫面都從第 0 tick 重算到目前的 tick，結果相同，只是不保留狀態。
    - CastCone：`w_bubble01.tga`～`w_bubble27.tga` 每 tick 換一張，4 條帶子（傾角 75／63／52／40 度、每 tick 轉 3 度、長 23、起伏 30%），先畫一層白色一般混色，再畫一層變體顏色（alpha × 2 或 3、加法混色；2368 黑色用一般混色）。`ground` 加兩張 `cir0002.bmp` 方塊（藍色、加法、會脈動）。`pulse`（830）是淡藍與白兩頂冠，帶子照 CastRing 的方式長大淡出。
    - 2026-12-05 檢查：`--effect-test` 播 831、830、2367 截圖：831 是藍色泡泡錐加地上的藍色方塊，830 是淡藍白色的冠，2367 在淺色石板上加法混色後幾乎全白。三者都還沒在實際詠唱中看過，也沒跟官方畫面比對。
- **音效**（2026-12-05，照 roBrowserLegacy `src/Audio/SoundManager.js`、`src/Renderer/Entity/EntitySound.js`、`src/Renderer/Effects/Damage.js`）：
  - `ro_client/src/audio/audio.cpp`：用 SDL3 開預設播放裝置，WAV 從 GRF 的 `data/wav/` 讀（SDL 解 PCM 與 ADPCM），每個聲音一條 audio stream。同一個聲音 100 ms 內不重播、最多同時 10 個，音量乘 0.5（`Preferences.Sound.volume` 預設值）。依和主角的距離 d（格）調整：max(1 − |(d − 1) × 0.99／24 + 0.01|, 0.1)。`--mute` 不開裝置；`--trace` 印出 `audio device open` 和每個 `sound 檔名 volume`。
  - 技能特效的聲音：`build_appearance.py` 把效果列的 `wav`（`%d` 依 `rand`）另外寫成 `{type: "WAV", wav, delayStart}` 列，`delayStart` = 原列的 `delayStart` + `delayWav`；任何類型的列都保留聲音，即使畫面沒做。目前 701 列、686 個效果。
  - 動作聲音：身體 ACT 的影格有聲音編號時播放，同一單位同一（動作、影格）只播一次（`ro_core` 新增 `ro::body_frame` 與 `ResolvedAppearance::body_frame`）。名稱是 `atk` 時改播武器揮擊聲（`WeaponSoundTable.js`）。石化、冰凍時不播。
  - 受擊聲音：普通攻擊與技能傷害大於 0 時播放。目標是玩家就依職業（`JobHitSoundTable.js`，沒列的用 0），其餘依攻擊者武器類型（`WeaponHitSoundTable.js`，同一類型有多個時隨機挑）。三張表由 `build_appearance.py` 寫進 `sound_tables`（武器 31、武器受擊 31、職業 141 筆，另有武器外觀換算）。武器外觀 ID 照 `WeaponQueries.js` 的 `getWeaponType(id, true)` 換成武器類型：0～30 照用，31～102 的特定武器外觀查 `WeaponTypeExpansion.js`（`build_appearance.py` 寫進 `sound_tables.weapon_type`，`AppearanceDb::weapon_type`），其餘當空手（roBrowserLegacy 對物品 ID 還會查物品表與 ID 範圍，本專案沒做，因為伺服器送的是外觀 ID）。傷害數字的延遲（`attackMT`）沒有套用，聲音在收到封包時就播。
  - 沒做：背景音樂。本機 `assets/twro/` 沒有 BGM 資料夾，只有 GRF。`DMG_ENDURE` 的額外聲音、寵物不發聲的判斷、UI 音效也還沒做。
  - 2026-12-05 實測：`--effect-test` 播 26、12、344，trace 印出 `ef_icearrow1／3.wav`、`ef_beginspell.wav`、`ef_portal.wav`，距離 0 時音量 0.96875，和公式相符。Tester3 暫時設成 group 99，`@warp prt_fild08 170 375`、`@monster poring 3` 後 `--auto-attack`：播出 `poring_move.wav`、`poring_attack.wav`、`poring_damage.wav`、`poring_die.wav`、`attack_fist.wav`、`_hit_fist1.wav`。測完 group 改回 0，位置、HP、SP 改回；打死 Poring 拿到的經驗值沒有還原（不知道原本的數值，目前 base_exp 142）。
  - FUNC 的 CastFunnel（2026-12-05，照 roBrowserLegacy `src/Renderer/Effects/CastFunnelSim.js`、`CastFunnel.js`）：`build_appearance.py` 寫成 `arg: "貼圖|tick 數"`，tick 數是數字或 `cast`（詠唱毫秒／16）；目前 2 列（934 `ring_white.tga|300`、2373 `ring_black.tga|cast`）。4 條帶子起點相差 90 度、每 tick 轉 5 度，腳半徑 1～4 單位、每 tick 外擴 0.3，傾角從 80 每 tick 減 1 到 40；凸起高 25、起伏 15%；alpha 前 10 tick 每 tick 加 20，之後每 tick 減 5；白色、一般混色。只確認編譯與資料產生，還沒看過畫面。
  - 氣彈（2026-12-05，照 roBrowserLegacy `src/Engine/MapEngine/Skill.js` 的 `onSpiritSphere` 與 `src/Renderer/Effects/SpiritSphere.js`）：
    - 收到 `0x01d0`（`ZC_SPIRITS`）或 `0x01e1`（`ZC_SPIRITS2`），8 bytes：AID、數量（u16）。號碼與長度對照 `upstream/rathena/src/map/clif_packetdb.hpp`、`upstream/rathena/src/map/packets_struct.hpp` 的 `HEADER_ZC_SPIRITS`。數量 0 就移除；單位消失或換地圖也清掉。
    - roBrowserLegacy 依職業播效果 228／504（武僧）／629（槍手）／833（皇家衛士），四個都是 FUNC `SpiritSphere`，只有槍手（`src/DB/Jobs/JobGroups.js` 的 `S_JOBS_GS`：24、4215、4306、4228、4229、4115、4216、4313、4236、4237）畫成金幣。本專案直接在封包處理記下數量，不經效果表。
    - 畫法：最多 5 個位置，離角色 1 格、高 2 格，每 64 ms 轉 1 度；`thunder_center.bmp` 面向鏡頭、加法混色。1～5 顆是半徑 0.25 格的藍光加 0.15 格的白芯，6～10 顆 0.35 格（alpha 0.6），10 顆以上 0.55 格（alpha 0.2）；金幣小一號、金色。alpha 從 0 開始每畫面加 0.005，本專案換成 200／60 秒（約 3.3 秒）長滿（推論：roBrowserLegacy 依畫面數累加，畫面更新率不同，長滿的速度就不同）。旋轉方向照 `vec * mat` 的轉置推得（推論）。
    - 2026-12-05 實測：Tester3 暫時設成 group 99，連下 5 次 `@useskill 261 5 Tester3`（聚氣），收到 1～5 的 `0x01d0`，截圖上角色胸口高度圍了 5 顆藍白光球。另一個 client（Tester）也收到並畫出，但它的截圖畫面數設得較早，trace 只錄到前 2 次。測完 group 改回 0、SP 改回 37；氣彈不存檔，下線就沒了。
  - 2D（2026-12-05，照 roBrowserLegacy `src/Renderer/Effects/TwoDEffect.js`）：
    - 和 3D 粒子用同一套計算方式（位置、大小、角度、淡入淡出、混色），差別是 x、y 位置會跟著鏡頭的水平角度轉，所以圖案在畫面上維持同樣的形狀。
    - 另外照做 2D 專用的欄位：`angleRand`、`circlePattern`（沿著角度從內圈 `circleInnerSize` 移到外圈 `circleOuterSizeRand`）、`sizeRandStartX/Y`、`sizeRandEndX/Y`、`durationRand`，都是 [最小, 最大] 的亂數。`alphaMax` 超過 1 時當 1。
    - 外觀表收 15 列（表裡 16 列，有一列沒有 `file`），用在效果 1（一般攻擊命中的光芒，8 列）、5、50、51、274、309 和 `ef_c_marker2`。
    - 鏡頭角度的正負方向是照本專案 `camera.yaw` 的定義，沒有和 roBrowserLegacy 的 `Camera.angle[1]` 對過（推論：效果 1 的光芒是隨機角度放射，方向反過來看起來差不多）。`overlay`（畫在最上層、不做深度測試）沒有照做。
    - 2026-12-05 實測：`--effect-test 1` 在兩個時間點截圖，角色周圍有從中心往外放射的長條光芒（`lens1.tga`、`lens2.tga`）。沒有和官方 client 對照長度。
  - 狀態特效（2026-12-05，照 roBrowserLegacy `src/Engine/MapEngine/StatusEffects.js`）：
    - 任何單位（自己或別人）收到狀態開啟（`0x0196`、`0x0983`、`0x0984`），而外觀表的 `status_effects` 有這個狀態時：`start` 的效果每次開啟都播一次；`loop` 的效果只在原本沒開時開始，之後一直循環，直到這個狀態關閉、單位離開視野或換地圖。
    - `status_effects` 讀自 roBrowserLegacy `src/DB/Status/StatusEffectTable.js`，目前 20 個狀態，大多是四轉技能（無限、活力、守護姿態等）。表裡的效果名稱（例如 `unlimit_loop`）不在 `EffectTable.js`，而是來自 client 的 `data/contentdata/effectdata/ez2streffect.bson`，見 §5。
    - ez2 的 STR 效果照 `StrEffect.js` 的 `layout`：`PosX`／`PosY` 一個單位等於 7 個 STR 像素（5 個單位一格）；掛在單位身上時以 (320, 320) 為中心，沒掛在單位上時以 (320, 240) 為中心。
  - 進出場特效（照 roBrowserLegacy `src/Engine/MapEngine/Entity.js`）：
    - 別的玩家用 `0x09fe`（NEWENTRY，登入或傳送進來）出現、而且沒有隱藏（option 的 0x2、0x4、0x40）時，在他身上播放效果 344（`EF_ENTRY2`）。
    - 單位因登出或傳送離開（`0x0080` 種類 2、3）時，在他最後的位置播放效果 304（`EF_TELEPORTATION2`）。
    - 傳送點（job 45）第一次出現時，在它身上循環播放效果 321（`EF_WARPZONE2`），直到它離開視野。這一項沒有實際在畫面上確認過。
  - QuadHorn（四角錐，照 roBrowserLegacy `src/Renderer/Effects/QuadHorn.js`、`QuadHorn.vs`；冰牆的冰柱用這種）：
    - 貼圖是 `data/texture/<textureFile>`。`height`、`bottomSize`、`offsetX`／`offsetY`／`offsetZ`、`rotateX`／`rotateY`／`rotateZ` 可以是數字或 `[最小, 最大]`，產生時抽一次。
    - 形狀：一個頂點加一個正方形底面（四個三角形）。中心往上 `height × 0.9 + offsetZ` 格。`animation` 1 讓高度以每 `animationSpeed` 毫秒 1 格長到 `height`，2、3 改 `offsetZ`，4 照 `riseDistance` 往上浮。顏色 `color`，混色 `blendMode`（和 CYLINDER 同一套編號）。
    - 照 `QuadHorn.vs` 的計算方式、用和 `Cylinder.vs` 同樣的上下方向（y 往下為正）直接算的話，頂點會在地面附近、底面在上方，冰錐是倒立的（推論：兩個 shader 的上下方向寫法不一致；roBrowserLegacy 實際畫面沒有驗證）。2026-12-05 依使用者決定，改成以中心上下鏡像：頂點朝上，底面在地面下約 0.1 × 高度。
    - 跟著技能物件出現的冰錐，物件消失前不會結束；其他情況沒有 `duration` 就當成 1 秒。`animationOut`、`fadeOut` 還沒照做。
  - SPR（`data/sprite/이팩트/*.spr`）：
    - 播 action 0，每格的時間是 act 的 interval。`repeat` 的效果重複播放到 `duration` 為止，其他的播完一次就結束。
    - 位置照 `src/Renderer/Entity/EntityAttachments.js`：有 `xOffset`、`yOffset` 時照它們的像素位移，否則 `head` 的效果往上 100 像素。
  - 2026-12-05 實測：
    - 對照表：產生的外觀表有 889 個效果、1,121 列（STR 1,052、SPR 69），858 個技能有效果編號。
      - 1,111 列的檔案在 twRO 的 `data.grf`／`data0.grf` 裡找得到。
      - 找不到的 10 列是 roBrowserLegacy 寫成 `../npc/` 相對路徑、`effect/` 重複一層，或編碼不對的檔名。
    - `--effect-test`：
      - 29（`lightning.str`）有截圖，閃電打在 Tester 身上。
      - 30（`thunderstorm.str`）有截圖，光柱和地面爆炸。
      - 42（`축복` SPR）有截圖，頭上有天使。
      - 312（治癒術）有截圖：兩個圓柱（`ring_white.tga`）是角色周圍的淡綠色光柱，3D 列（`pok3.tga`）是一圈往上飄的光點，記錄顯示產生 15 個和 7 個粒子。
      - 37（增加敏捷）有截圖：`ac_center2.tga` 的細長光線往上升。這些特效都是加亮混色，在淺色石板地上要和沒有特效的截圖相減才看得清楚。
    - 實際技能：Tester3 暫時設成 group 99，用 `@useskill` 施放：
      - 34（天使之賜福）收到 `0x09cb`，播放效果 42。
      - 21（雷爆術，地面）收到 `0x0117`，播放效果 30。
    - `@effect 29` 收到 `0x01f3`，播放 `lightning.str`。
    - 技能物件：Tester3 暫時給 group 99 和 1 個藍色魔力礦石，`@useskill 12 1 Tester3` 放安全之壁。收到 `0x0117`、`0x09ca`（物件 859，種類 126，在 (154, 191)），播放效果 315（`safetywall.str`）；物件消失時收到 `0x0120`。`--effect-test 315` 連續截圖看得到角色周圍淡粉紅色的光柱。這個效果是加亮混色，在淺色石板地上不太明顯。
    - 會飛的 3D：Tester 和 Tester3 同時上線，Tester3 用 `@pvpon` 後 `@useskill 84 1 Tester` 放雷鳴術（等詠唱完才 `@pvpoff`）。兩個 client 都收到 `0x01de`，播放效果 93（`thunder_center.bmp`，`fromSrc`）。Tester 被擊退到 (158, 191)，測完改回 (156, 191)。
    - 冰牆：Tester3 暫時設成 group 99，`@useskill 87 1 Tester3`。收到 5 個 `0x09ca`（種類 141）和 5 個 `0x0192`（(154, 189)～(154, 193) 改成種類 5），播放效果 74（QuadHorn，`ice.tga`）；冰牆消失時收到 `0x0120` 和把格子改回種類 0 的 `0x0192`。
    - 治癒術：Tester3 暫時設成 group 99，`@useskill 28 1 Tester3`，收到 `0x09cb`，播放效果 312 的兩個圓柱。
    - 狀態特效：Tester3 暫時設成 group 99，`--chat-test "@scstart 561 20000"`（`@scstart` 是測試 NPC 加的指令，見 §4.1 末的伺服器說明；561 是 `SC_UNLIMIT`）。收到狀態 722 開啟，載入 `RANGER/UNLIMIT/unlimit_loop_bottom` 和 `unlimit_loop` 兩個 STR，截圖上角色身體周圍有綠色光圈。另一次用 4000 ms，收到狀態 722 關閉後的截圖上光圈已經消失。
    - 進出場特效：Tester3 上線觀察，Tester 登入後再登出。Tester3 那邊在 Tester 出現時播放效果 344（四層 `ring_blue` 圓柱），Tester 離開（`0x0080` 種類 2）時在原地播放效果 304。
    - 攻擊技能：Tester 和 Tester3 同時上線，Tester3 用 `@pvpon` 開 PvP，再 `@useskill 42 1 Tester` 對 Tester 放金錢攻擊（0 傷害）。兩個 client 都收到 `0x01de`，都播放效果 10（`maemor.str`）。測完 `@pvpoff`。
    - 測完 group 改回 0，SP、HP、Zeny、背包都改回原值。
  - 2026-12-05 實測：初心者 `--skill-up-test 1` 讓基本技能 3 變 4、技能點 6 變 5；`--skill-use-test 142`（在資料庫暫時加上緊急治療）收到 `0x0b1a`、`0x09cb`，HP 從 30 回升。暫時把 Tester 改成劍士並給狂擊 3 級，在 prt_fild08 `--skill-use-test 5`：client 先走過去，伺服器回 `0x0b1a`、`0x01de`，一次 Miss，一次打出 72。測完已改回初心者。
- **背包**：Alt+E 開關視窗。視窗的樣式是本專案自己設計的，不照官方 client。
  - 內容來自進場時的 `0x0b08`（開始）、`0x0b09`（可堆疊物品，每筆 34 bytes）、`0x0b39`（裝備，每筆 68 bytes）、`0x0b0b`（結束），只收背包本身（類型 0）。之後依 `0x0b41`（撿到）、`0x00af`／`0x07fa`（減少）、`0x01c8`（使用結果，帶剩餘數量）更新。欄位位置是在 rathena 容器裡以 `PACKETVER=20260219` 編譯 `NORMALITEM_INFO`、`EQUIPITEM_INFO` 等結構算出來的。
  - 分成「道具／裝備／其他」三頁，分法照 roBrowserLegacy `src/UI/Components/Inventory/InventoryCommon.js` 的 `getItemTab`：道具是類型 0、2、11、18，裝備是 4、5、7、8、12，其餘放其他（類型定義見 `upstream/rathena/src/common/mmo.hpp` 的 `item_types`）。
  - 每格畫物品圖示（`data/texture/유저인터페이스/item/{resource}.bmp`，洋紅色透明）和數量，已裝備的左上角標黃色 `E`。滑鼠移到格子上會顯示名稱、精煉值、「已裝備」「未鑑定」。滾輪捲動，拖標題列移動視窗，下方顯示重量（`0x00b0` 參數 24、25，伺服器送的是十分之一單位）。
  - 雙擊類型 0、2、18 的物品送 `CZ_USE_ITEM2`（`0x0439`）對自己使用。雙擊裝備：沒穿就穿上，已穿就脫下。
  - 丟東西：把格子拖到所有視窗以外的地方放開。只有一個就直接丟；整疊會先跳出數量視窗（預設全部，Enter 或「確定」送出，Esc 取消）。送 `CZ_ITEM_THROW`，20260219 是 `0x0363`（index 2、數量 4，`upstream/rathena/src/map/clif_shuffle.hpp` 的 `PACKETVER > 20180307` 那段）。穿著的裝備不能拖出去丟。
  - 還沒做：卡片插槽顯示、背包和裝備視窗之間的拖放。
- **裝備**：Alt+Q 開關裝備視窗（本專案自己的樣式），一列一個部位：頭上、頭中、頭下、鎧甲、武器、盾牌、披肩、鞋子、左右飾品、箭矢，加上四個造型欄。部位位元照 rathena `equip_pos`（`upstream/rathena/src/common/mmo.hpp`），雙手武器會同時出現在武器和盾牌兩列。在列上雙擊就脫下。
  - 穿：`CZ_REQ_WEAR_EQUIP`（`0x0998`，index 2、部位 4，部位填物品本身能穿的位置，由伺服器決定實際位置）。回覆 `0x0999`：result 0 成功、1 等級不足、2 失敗（`upstream/rathena/src/map/clif.hpp` 的 `clif_equipitemack_flag`）。成功時，原本在同部位的裝備先清掉。
  - 脫：`CZ_REQ_TAKEOFF_EQUIP`（`0x00ab`，index 2）。回覆 `0x099a` 的 flag 在這個版本是 0 代表成功（`clif_unequipitemack` 在 `PACKETVER >= 20110824` 時把值反過來）。
  - 箭矢：`ZC_EQUIP_ARROW`（`0x013c`）。
  - 外觀：`ZC_SPRITE_CHANGE`（`0x01d7`，15 bytes：AID 2、type 6、val 7、val2 11）。type 照 rathena `enum _look`（`upstream/rathena/src/map/map.hpp`），武器那筆的 val 是武器、val2 是盾牌（`clif_changelook`）。自己的換了就重建角色圖，別人的換了就重建那個人的圖。
  - 2026-12-05 實測：`--equip-test 2301`（棉襯衫）收到 `0x0999` 部位 16（鎧甲）、result 0，再脫下收到 `0x099a` 成功；`--equip-test 1201`（+4 短劍）先脫再穿，伺服器依序送 `0x01d7` 武器 `0/0`、`1201/0`，角色手上的短劍跟著消失、出現，裝備視窗的武器列也有截圖確認；`--drop-test 705` 跳出數量視窗輸入 1 後送出 `0x0363`，地上出現一個三葉幸運草（`0x0add`），背包少一個（`0x00af`），再用 `--auto-pickup` 撿回來，背包即時加回，資料庫恢復 5 個。
  - 2026-12-05 實測（Prontera）：背包 5 格正確分頁、重量 17 / 2150；`--use-test 511` 雙擊綠色藥草，伺服器回 `0x01c8`，格子消失、重量變 14，資料庫也少了這筆；滑鼠提示、裝備頁（測試時在資料庫加了 +4 短劍並裝備，另加一件棉襯衫）都有截圖確認。撿東西時背包即時更新，在下面「裝備」的丟棄實測裡用 `--auto-pickup` 確認過。
- **換地圖**：走進傳送點時伺服器送 `0x0091`，程式重新載入新地圖再回報載入完成。
- **斷線**：map server 斷線（socket 關閉、讀寫錯誤、被踢線）時會自動重新登入、選同一個角色、回到地圖，畫面中央顯示重連提示；細節與選項見 §4.2 和 [ro-client-features/session-hud.md](../archive/ro-client-features/session-hud.md)。`--no-reconnect` 可關掉，關掉時畫面停在最後狀態，要重開程式才能再連。

地圖、座標、FPS、視野內單位數和連線狀態畫在畫面左上角（`--no-hud` 可關），視窗標題只留 `ro_client - 角色名`。關掉視窗就是斷線，rathena 會讓角色在原地多留 10 秒（見 §11.2 的 `--reconnect-wait`），太快重開會登入失敗。

### 4.2 2026-12-05 加入的功能與選項

這一批分十一輪、共三十五條分支平行開發後合併進 `feature/ro-client-systems`，每條的對照來源、數值、測法和實測結果寫在 [ro-client-features/](../development/ro-client-features/README.md)。這裡只列選項和重點。

| 功能 | 新增選項 | 重點 | 詳細說明 |
|------|---------|------|---------|
| 地圖繪製 | `--map-time MS`、`--no-fog`、`--no-shadows`、`--occluder-fade off\|dither\|alpha` | RSM 模型動畫、水面波動與水紋貼圖、霧（`data/fogparametertable.txt`）、角色腳下陰影（`data/sprite/shadow.spr`）、建築擋住角色時淡出（預設關閉，和 roBrowserLegacy `OccluderFade.js` 相同）。載入地圖時 stderr 會印出 `N animated models, M water regions[, fog]`。 | [map-render.md](../archive/ro-client-features/map-render.md) |
| PRIM／WATERFALL／TRAIL／AREA_SPAWN 效果列 | 無（沿用 `--effect-test ID`） | 例如 Magnum Break（17）的火球與環、Grimtooth（123）的石刺、瀑布（349–356）。繪製在 `ro_client/src/effects/prim_effects.cpp`。 | [prim-trail.md](../archive/ro-client-features/prim-trail.md) |
| FUNC 效果 | 無（沿用 `--effect-test ID`） | 新增 MagicTarget（地面詠唱的方陣，效果 513）、PropertyGround、MagicRing、歌舞地板（FlatColorTile、HoveringTexture）、FlatTexture（蜘蛛網等）、SwirlingAura、GroundAura、RotateLine、CasterStrobe／CasterMarks（角色變色）、Quake（鏡頭晃動）。繪製在 `ro_client/src/effects/func_effects.cpp`。 | [func-effects.md](../archive/ro-client-features/func-effects.md) |
| 背景音樂 | `--bgm-dir DIR`、`--no-bgm`（`--mute` 也會靜音） | 依 GRF 的 `data/mp3nametable.txt` 選曲並循環，換地圖才換曲，同一首不重播；預設資料夾是 `C:/Program Files (x86)/Gravity/RagnarokOnline/BGM`（存在才用）。關視窗時立刻停止並結束行程。 | [bgm.md](../archive/ro-client-features/bgm.md) |
| 畫面 HUD | `--no-hud` | 左上角顯示地圖、座標、FPS、單位數、連線狀態。 | [session-hud.md](../archive/ro-client-features/session-hud.md) §1 |
| 斷線自動重連 | `--no-reconnect`、`--disconnect-test SECONDS` | 依序等 3／6／12／24／30／30 秒，最多 6 次；同帳號在別處登入（BAN code 2）不重試；F12 立即再試。重連後重建整個線上狀態。 | [session-hud.md](../archive/ro-client-features/session-hud.md) §2 |
| PIN 碼 | `--pincode NNNN`、`--new-pincode NNNN` | 照 rathena `char_pincode_decrypt` 與 roBrowserLegacy `PincodeWindow.js` 加密；沒給時第一次登入在 console 詢問。2026-12-05 暫時開啟伺服器的 pincode 實測過：設定新 PIN、錯的 PIN、對的 PIN 都照預期。 | [session-hud.md](../archive/ro-client-features/session-hud.md) §3 |
| RSM 效果列（陷阱模型） | `--effect-cell X,Y`（`--effect-test` 改在指定格子播） | `ef_trap_*` 19 列照 `RsmEffect.js` 播 RSM 模型。舊格式 RSM 的關鍵影格照 JS 以每秒 30 格推進，`ef_trap_01` 合上要約 48 秒；地圖模型的換算是 1.44 秒，兩種讀法並列在說明裡，還沒決定用哪一種。 | [rsm-effects.md](../archive/ro-client-features/rsm-effects.md) §1 |
| 地圖上的效果物件（瀑布、煙囪的煙等） | `--no-map-effects` | 依 RSW 的效果物件，角色 25 格內開始循環播放、離開就停。全部 1041 張 RSW 用到 67 種效果 ID，本專案效果表有的只有 18 種。**效果現在離線也會播**（原本只在連線時），離線截圖會多出瀑布、煙等。 | [rsm-effects.md](../archive/ro-client-features/rsm-effects.md) §2、§3 |
| 角色身體效果 | `--aura 0\|1\|2`、`--effect-shot-ms MS` | 26 列變色、閃爍、淡入淡出、轉向、縮放、殘影；等級 99 光環與 Level99Bubble（預設只顯示泡泡）；CasterMarks 的加亮身體與發光分身；WarlockSphere。 | [body-effects.md](../archive/ro-client-features/body-effects.md) |
| 畫面效果與天氣 | 無 | 中毒（紫色）、黑暗（只看得到中間）、幻覺（畫面上下顛倒）；雨、雪、櫻花、落葉、煙火、雲。觸發來源是狀態、效果列，以及伺服器的天氣效果。關天氣時伺服器不會通知，畫面上的天氣會留到換地圖為止，這點和 rathena 的行為一致。 | [screen-weather.md](../archive/ro-client-features/screen-weather.md) |
| NPC 指定的音樂與音效 | 無 | `ZC_PLAY_NPC_BGM`（`0x0b8c`，舊版 `0x07fe`）換背景音樂、`ZC_SOUND`（`0x01d3`）播或停音效。測試用 NPC 在 `server/npc/ro_client_bgm_test.txt`，預設不載入。 | [npc-bgm-pin.md](../archive/ro-client-features/npc-bgm-pin.md) §1 |
| 視窗內登入與 PIN 數字鍵盤 | `--pincode-ui-test SEED[:STATE[:DIGITS]]`、`--pincode-console` | 先開視窗、畫面顯示「登入中」；伺服器要 PIN 時跳出隨機排列的數字鍵盤。2026-12-05 實機測過在鍵盤上設定新 PIN、輸錯再輸對、PIN 過期改 PIN（`--login-script` 的 `pin:DIGITS`）。 | [npc-bgm-pin.md](../archive/ro-client-features/npc-bgm-pin.md) §2 |
| 登入、伺服器選擇、選角畫面 | `--char-select`、`--server-list-test`、`--login-script STEPS` | 登入畫面（GRF 的 `t_login.jpg` 背景、`01.mp3`）、登入失敗時顯示 twRO 的訊息並可重試、多個 char server 的清單、15 格選角畫面（紙娃娃與能力值）、建立角色（名字、髮型、髮色、性別）、預約刪除／取消／正式刪除。**`--online` 沒給帳號時改成顯示空白登入表單**，不再自動用 tester。 | [login-screens.md](../archive/ro-client-features/login-screens.md) |
| 效果補完 | `--blur-test 1\|3\|4\|5`、`--status-test EFST,...`、`--skill-ground-test ID:DX,DY\|...` | 火把（效果 47，`absoluteSpriteName`）等 8 列；修正效果精靈沒套 ACT 圖層位置的錯（影響所有 SPR 列）；殘影 blur 類型 3／4／5 與 ASSUMPTIO 光暈；QuadHorn 的升起、淡出、下沉；AREA_SPAWN 的 `scaleRange`；陷阱技能實機施放。陷阱 RSM 動畫依使用者決定改用地圖模型的毫秒讀法（`ef_trap_01` 約 1.44 秒合上）。 | [effects-extra.md](../archive/ro-client-features/effects-extra.md) |
| 天空、夜晚、雨的補完 | 無（遊戲內 `/weather` 指令） | `WeatherEffect.js` 表上 12 張地圖的天空與雲，**其他地圖的背景改成黑色**（照 `Sky.js`）；夜晚色調（狀態 149、160 觸發，roBrowserLegacy 沒有自動日夜循環）；雨的閃電與水窪；雨聲、雷聲（照 roBrowserLegacy 用合成的方式，不是 WAV）、煙火聲 `effect/폭죽.wav`；`/weather` 只影響自己的畫面。 | [weather-extra.md](../archive/ro-client-features/weather-extra.md) |
| 遊戲內視窗補完 | `--ui-test "say /quest;wait 2000;shot q.bmp;quit"` | 任務（Alt+U，需要 `build/quest_db.tsv`）、寵物（Alt+J）、生命體（Alt+R）、傭兵（Ctrl+R）、鑑定／插卡／精煉／修理／選蛋的物品對話框、設定（Alt+O：音量、BGM、效果音、`/aura`、霧、陰影、地圖效果）、表情選單（Alt+L）、指令說明（Alt+/）。背包裡雙擊卡片會開插卡對話框。設定不會存檔。roBrowserLegacy 98 個介面元件的盤點表在說明 §1。 | [ui-windows.md](../archive/ro-client-features/ui-windows.md) |

| 郵件與新式精煉 | 無（遊戲內 `/mail`、Esc；精煉視窗由伺服器開，例如 `@refineui`） | 信箱三個分頁與搜尋、讀信、領取附件與 Zeny、刪信、寫信（收件人檢查、最多 5 件附件、手續費）；新式精煉的材料清單、成功率、鐵匠的祝福，以及成功、失敗、降級、損毀四種結果。`--ui-test` 多了 `type`、`enter`、`backspace`、`bag` 步驟。 | [mail-refine.md](../archive/ro-client-features/mail-refine.md) |
| 生命體、傭兵、寵物補完 | 無（`/homskill`、`/merskill`；Alt+右鍵指揮生命體、Alt+左鍵指揮傭兵） | 生命體與傭兵的技能清單、升級、使用技能；攻擊、移動、跟隨、待命（client 端 AI，twRO 沒有 AI 腳本）；生命體自動餵食；寵物捕捉、自動餵食、進化。進化配方要 `build/pet_db.tsv`，用 `tools/datagen/build_pet_db.py` 產生。 | [companions.md](../archive/ro-client-features/companions.md) |
| 喵族、改名、換欄位、設定存檔 | `--prefs FILE`、`--no-prefs`、`--on-disconnect reconnect\|login`、`--on-disconnect-script STEPS` | 建立喵族（召喚師）；改名與換欄位（伺服器的可用次數預設是 0，按鈕平常停用）；**設定、視窗位置、快捷鍵存到 `%APPDATA%\ro-research\ro_client\preferences.ini`**，命令列參數優先；快捷鍵設定視窗；斷線時可選擇回登入畫面（預設仍自動重連）。人類髮型上限改成 23。 | [char-manage.md](../archive/ro-client-features/char-manage.md) |
| 效果收尾 | 無 | 殘影 blur 類型 5 線上確認；`soulStrikePattern`／`drainPattern`、箭的飛行時間；效果表欄位盤點（`tools/datagen/effect_table_keys.py`），補上 `shadowTexture`、`fileList`、`rotateLateDelta` 等欄位；`--auto-attack` 不再點正在倒下的魔物。 | [effects-final.md](../archive/ro-client-features/effects-final.md) |
| Esc 選單、裝備與雜項視窗 | `--resume-script STEPS`；`--ui-test` 多了 `rskill`、`rbag`、`sbag` | Esc 選單（回儲存點、回選角、離開）、看裝備與開放設定、裝備切換、裝備比較與預覽、技能說明、聊天框分頁與 22 種過濾（存進設定檔）、表情圖示、製作箭矢／物品清單、讀書。 | [ui-equip-misc.md](../archive/ro-client-features/ui-equip-misc.md) |
| 世界地圖、導航、成就等 | 無（`Alt+0`、`/navi`、`/questhelp`、`Alt+K`、`Ctrl+B`、`Ctrl+G`、`/reputation`） | 世界地圖、跨地圖導航與 NPC 的 `<NAVI>` 連結、任務小幫手、成就與領獎、銀行、公會聯盟、聲望、Sense、PvP 排名與計時、防外掛驗證。需要 `build/world_info.tsv`，用 `tools/datagen/build_world_info.py` 產生。 | [ui-world-info.md](../archive/ro-client-features/ui-world-info.md) |
| 商城、附魔、手推車 | 無（`/cashshop`、`/changecart`、`/guildcreate`、`/guildbreak`） | 現金商城、輪盤、等級強化、附魔、改造、拉菲因合成與升級、換手推車與外觀、擺攤紀錄、公會建立解散。需要 `build/shop_enchant_db.tsv`，用 `tools/datagen/build_shop_enchant_db.py` 產生。 | [ui-shop-enchant.md](../archive/ro-client-features/ui-shop-enchant.md) |
| 技能命中效果、弓、物品欄位 | 無 | `SkillEffect.js` 的命中前、命中、施放者身上等效果；弓的普通攻擊時序（箭飛行後才算命中）；撿到、背包、裝備、倉庫、手推車、交易封包的精煉、卡片、選項等欄位；效果表的淡入、縮放、隨機角度等欄位。 | [skill-hit-items.md](../archive/ro-client-features/skill-hit-items.md) |
| 別名地圖 | 無 | `pvp_y_1-1` 等沒有自己地圖檔的地圖，照 `data/resnametable.txt` 讀對應地圖（roBrowserLegacy `MapLoader.js` `getFilePath`）。原本傳送過去會斷線。 | `ro_client/src/world/map_alias.cpp` |
| 廣播、物品資訊、密語視窗等 | 無（`/iteminfo ID`、`/wbox`、`/leave`、`/unfriend 名字`） | 畫面上方的廣播（顏色照封包）、獲得物品提示、進地圖的地名橫幅、物品詳細資訊視窗、獨立密語視窗、私人飛行船、鍛造第二步（星星角、屬性石）、寵物捕捉拉霸機；商城、輪盤按鈕改畫在其他視窗下面。需要 `build/ui_partials.tsv`，用 `tools/datagen/build_ui_partials.py` 產生。 | [ui-partials.md](../archive/ro-client-features/ui-partials.md) |
| 武器外觀、手推車、效果順序 | `--effect-cast-ms MS` | 武器的物品 ID 照 roBrowserLegacy 轉成外觀（拿弓看得到弓），攻擊動作照職業與武器選 5／10／11，命中音效照武器類型；商人系角色身後畫手推車並跟著走；效果表的 `zIndex`、`renderBeforeEntities`、`castLoop`、`repeatDelay`、`delayOffset`／`delayLate`、SPR 不疊加。 | [render-gaps.md](../archive/ro-client-features/render-gaps.md) |
| 生命體自動戰鬥與技能細修 | `--homun-ai 0\|1\|2`；遊戲內 `/homai` | 生命體自動戰鬥（照 Gravity 預設 `AI.lua` 與 openkore，預設關閉，存進設定檔）；取消詠唱時移除 `castLoop` 效果；3D 列的 `renderBeforeEntities`；技能命中照 `SkillAction.js` 選動作；連續攻擊的揮動音效不再被當成重複略過。 | [skill-polish.md](../archive/ro-client-features/skill-polish.md) |
| 介面細修 | 無（F12 切換快捷列排數） | 物品資訊的預覽／閱讀按鈕；密語提示音與陌生人、好友開視窗設定；背包拖放到郵件、精煉、倉庫、裝備、快捷列；快捷列 4 排（F1–F9、1–9、Q–O、A–L）；記住視窗開關、背包分頁、帳號；BasicInfo 選單；精煉結果動畫與音效。 | [ui-polish.md](../archive/ro-client-features/ui-polish.md) |
| 商店、社交、角色表現 | `--web-server HOST:PORT`（公會徽章上傳，預設 `127.0.0.1:8888`）；遊戲內 `/graphics`、`/title`、`/guildinfo`、`/chat`、`/emblemweb 檔案` | NPC 市場、以物易物、點數商店、擴充背包、道具清單選擇；隊伍設定、公會邀請與徽章、稱號、右鍵選單、建立聊天室；頭頂文字、頭飾特效、任務圖示等角色表現、畫面設定。頭飾特效需要 `build/hat_effect_db.tsv`，用 `tools/datagen/build_hat_effects.py --lub-tool <ro_lub_dump.exe 絕對路徑> --grf <data.grf> > build/hat_effect_db.tsv` 產生。完整對照見 coverage.md | [shops-inv.md](../archive/ro-client-features/shops-inv.md)、[social.md](../archive/ro-client-features/social.md)、[entity-fx.md](../archive/ro-client-features/entity-fx.md)、[coverage.md](../development/ro-client-features/coverage.md) |
| twRO 中文名稱與對話 | 無（啟動時讀 `build/twro_text.tsv`） | 怪物與 NPC 名稱換成 twRO 中文；伺服器載入的 NPC 腳本對話與選單全部改中文（約 10 萬列，含轉職、任務、副本、初學者學院），以及 NPC 頭上的話、廣播與系統訊息。用 `tools/twro_text/build_twro_text.py --lub-tool <ro_lub_dump.exe 絕對路徑> --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena --out build/twro_text.tsv` 產生；要翻的列用 `tools/twro_text/extract_npc_text.py` 抽出；NPC 頭上的話、廣播、系統訊息、名稱的待翻檔用 `tools/twro_text/twro_text_prepare.py` 產生，`tools/twro_text/twro_text_fill.py` 填入，`tools/twro_text/twro_text_check.py` 檢查 | [twro-text.md](../development/ro-client-features/twro-text.md) · [twro-text-all.md](../development/ro-client-features/twro-text-all.md) |
| 技能／物品／成長盤點 | `python tools/datagen/audit_mechanics.py`（參數見 mechanics-coverage.md）；遊戲內能力值視窗的 3 轉特性 | 從遊戲內容逐項盤點技能、物品、經驗與能力值、職業外觀、狀態圖示，輸出 `build/mechanics_audit/summary.md` 和缺漏 TSV；外觀表產生器多收技能效果與職業名稱，改了產生器後要重跑 `build_appearance.py`（§5） | [mechanics-coverage.md](../development/ro-client-features/mechanics-coverage.md) |
| `main.cpp` 重構的檢查工具 | `python tools/testing/refactor_baseline.py`（用法見 refactor.md §5）；`ro_client --list-handlers [--check 檔案]`；`ro_client --list-modules [--check]` | 改 client 架構時比對行為基準（離線與線上的 trace 和截圖）；列出每個封包由哪個檔案處理、模組的呼叫順序，並對照 `ro_client/tests/` 裡的預期清單。後兩個也在 ctest 裡 | [refactor.md](../archive/ro-client-features/refactor.md) |
| 高 DPI 介面縮放 | `--ui-scale auto\|1.25\|150`；遊戲內設定（Alt+O）的「介面縮放」 | 視窗大小、所有介面元件與字型依 Windows 顯示縮放一起放大（自動），也可固定 100%／125%／150%／175%／200%；字用放大後的點數重新產生，3D 畫面用實際像素畫。設定存進 `Client.uiScale`（`--ui-scale` 優先且不寫回；`--no-prefs` 不寫檔）。換到不同縮放的螢幕或改 Windows 縮放會即時更新 | [dpi-scale.md](../archive/ro-client-features/dpi-scale.md) |
| 坐騎身體 | `--mount-check OUT.tsv`（不開視窗，檢查每個職業的坐騎身體都找得到）；回歸腳本 `tools/mcp/scenarios/mount_case.py` | 大嘴鳥、龍、狼、魔導機甲、獅鷲等職業坐騎，坐騎韁繩的通用坐騎（狀態 613），婚紗與節慶服裝，都會換成對應身體；騎通用坐騎時不畫武器。改了 `build_appearance.py` 要重新產生外觀表（§5） | [mount-bodies.md](../development/ro-client-features/mount-bodies.md) |
| Granny 2 模型 | `--gr2-preview JOB[,JOB...]`、`--gr2-preview-dir N`（離線，在主角南邊放一排單位） | 公會旗、華麗金屬、守護者、寶箱畫成 3D 模型，照方向轉、播待機動畫，守護者走路、攻擊、受擊、死亡換對應的動作庫；檔案缺少或讀不出來時畫色柱。外觀表要重新產生才有 `actor_models`（§5） | [gr2.md](../development/ro-client-features/gr2.md) |
| 冷卻扇形 | 回歸腳本 `tools/mcp/scenarios/cooldown_case.py`；物品延遲表 `python tools/datagen/build_item_delays.py --rathena upstream/rathena > build/item_delay_db.tsv`（放在 `appearance_db.json` 旁邊，`dist/` 要手動複製） | 技能冷卻、施放後延遲與物品延遲會在快捷列、技能視窗、背包的圖示上蓋一層扇形，從 12 點順時針退開 | [cooldown-fan.md](../development/ro-client-features/cooldown-fan.md) |
| 視窗外框與技能樹 | 回歸腳本 `tools/mcp/scenarios/chrome_case.py`、`tree_lines_case.py`（技能前置連線）；全職業技能樹檢查 `python tools/datagen/check_skill_tree.py --appearance build/appearance_db.json --rathena upstream/rathena --out OUT.tsv` | 每個視窗右上角有 X 可以關，外框有旋轉的霓虹光（登入與選角畫面也有）；離開遊戲不再等 10 秒；技能視窗顯示所有轉職前職業的分頁與前置連線，沒排進分頁的技能放在「其他」；裝備視窗是原版的左右兩欄，中間有會動的角色。改了 `build_appearance.py` 要重新產生外觀表（§5） | [window-chrome.md](../development/ro-client-features/window-chrome.md) |
| 控制介面與 MCP（測試用） | `--control FILE [--control-mode observe\|input] [--event-log FILE]`；`python tools/mcp/ro_client_mcp.py --control FILE [--mode observe\|input]`；回歸腳本 `tools/mcp/scenarios/adapter_check.py`、`skill_case.py`、`terrain_case.py` | client 只在 127.0.0.1 開 port，第一行要送 FILE 裡的 token。MCP 提供 `state`、`input`、`wait_event`、`screenshot` 四項工具；技能、效果、音效（播放結果分 8 種）都會留事件，`--skill-sweep` 另寫 `OUT/events.jsonl` | [mcp-control.md](../development/ro-client-features/mcp-control.md) |

冰牆的冰錐（QuadHorn）在同一天改成尖端朝上，見上方 §4.1「技能特效」的 QuadHorn 說明。

## 5. `build_appearance.py`：產生外觀表

外觀表 `appearance_db.json` 告訴 studio、client 和稽核工具：每個職業、髮型、裝備外觀 ID 對應到 GRF 裡哪個 SPR／ACT／PAL，以及每件物品的名稱、`ClassNum`、部位和圖示檔名。它是從本機的 twRO 資源產生的，不進版控。

需要 Python 3，以及 `ro_grf_tool`、`ro_lub_dump`（§6、§7，`dist/` 裡都有）。在 repo 根目錄執行：

```sh
python dist/build_appearance.py \
  --grf-tool dist/ro_grf_tool.exe --lub-tool dist/ro_lub_dump.exe \
  --tables assets/twro/data.grf --job 0:초보자 \
  --job-reference upstream/roBrowserLegacy/src/DB/Jobs --status-reference upstream/roBrowserLegacy/src/DB/Status \
  --effect-reference upstream/roBrowserLegacy/src/DB \
  --skill-effect-extra upstream/rustnarok-client/src/fx/effects.txt \
  --status-effect-extra upstream/rustnarok-client/src/fx/effects.txt \
  --item-info assets/twro/System/iteminfo_new.lub \
  --item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/Hercules/db/re/item_db.conf \
  assets/twro/data0.grf assets/twro/data.grf > build/appearance_db.json
```

| 參數 | 必填 | 說明 |
| --- | --- | --- |
| `GRF...`（最後面） | 是 | 要掃描的 GRF，順序同掛載順序（後面的優先） |
| `--grf-tool` | 是 | `ro_grf_tool` 的路徑 |
| `--lub-tool` | 是 | `ro_lub_dump` 的路徑 |
| `--tables` | 是 | 含 `accname`、`spriterobename`、`npcidentity`、`jobname` 等 LUB 資料表的 GRF（twRO 是 `data.grf`） |
| `--job ID:檔名` | 否，可重複 | 補充或覆寫某個職業 ID 的身體 SPR 檔名，例如初心者 `0:초보자` |
| `--job-reference 資料夾` | 否 | roBrowserLegacy 的職業、髮型、武器繼承表（`upstream/roBrowserLegacy/src/DB/Jobs`）。沒給的話很多職業會缺 |
| `--status-reference 資料夾` | 否 | roBrowserLegacy 的狀態表（`upstream/roBrowserLegacy/src/DB/Status`），補 `stateiconimginfo.lub` 沒列的狀態圖檔名 |
| `--effect-reference 資料夾` | 否 | roBrowserLegacy 的 `src/DB`，讀 `Effects/EffectTable.js`、`Skills/SkillEffect.js`、`Skills/SkillConst.js`，產生技能特效對照表 |
| `--skill-effect-extra 檔案` | 否 | rustnarok-client 的 `src/fx/effects.txt`（MIT 或 Apache-2.0）。只補 `SkillEffect.js` 沒列的技能：`used` 對到 `successEffectId`／`successEffectIdOnCaster`，`struck` 對到 `effectId`／`effectIdOnCaster`，`ground` 的格子效果對到 `effectId`，`hit` 對到 `hitEffectId`（0 與 -1 略過），`skill` 列照原本的鍵名。2026-12-07 補了 204 個技能。其中有些效果 ID（如 `886`、`768`）在 rustnarok 是程式畫的，`EffectTable.js` 沒有，改由 `ro_client/src/effects/fx_procedural.cpp` 畫（見 [fx-procedural.md](../development/ro-client-features/fx-procedural.md)）。同一個檔案的 `str`／`spr`／`wav` 列，以及同資料夾 `world_str.txt` 的具名 STR 檔，也會補成效果列，但只補「目前沒有 STR／SPR 列」的效果；WAV 只補完全沒有列的效果。2026-12-07 補了 1324 個效果，技能用到卻沒列的 209 個效果 ID 中有 46 個因此畫得出來 |
| `--status-effect-extra 檔案` | 否 | rustnarok-client 的 `src/fx/effects.txt`。讀它的 `status <EFST> <效果>` 列補進 `status_effects`，只補 roBrowserLegacy `StatusEffectTable.js` 沒列的狀態（有列的照原樣），而且只收外觀表 `effects` 裡有 WAV 以外的列、畫得出來的效果。rustnarok 每收到一次狀態開啟就重播這些效果：STR 一直重播到狀態結束，標了 `once` 的 STR 只播一次（`upstream/rustnarok-client/src/game.rs` 約 2413–2460 行；`src/fx/effects.rs` `show` 的 `again = lasting && !part.once`）。所以 STR 全標 `once` 的效果放 `start`，其餘放 `loop`。rustnarok 不經 `Effects::play` 的效果一律略過（`src/actor.rs` 的 166、925、792、2277、1004，以及 `src/fx/world_fx/status4.rs` `is_class` 的十個）。程式畫的狀態效果不在外觀表，走 `ro_client/src/effects/fx_procedural.cpp` 的 `fx_proc::status_effects`。2026-12-07 補了 71 個狀態，`status_effects` 從 20 個變成 91 個 |
| `--item-info 檔案` | 否，可重複 | twRO 的 `iteminfo_new.lub`，提供物品名稱、`ClassNum` 和圖示檔名。後面的檔案覆寫前面的 |
| `--item-db 檔案` | 否，可重複 | 伺服器物品資料庫，用來標裝備部位。接受 rathena YAML 和 Hercules `item_db.conf`；**前面的優先**，後面的只補前面沒有的物品。Hercules 只採用武器和防具類型 |

狀態圖示：從 `--tables` 的 GRF 讀 `stateicon/stateiconinfo.lub`（要先載入 `stateicon/efstids.lub`），寫進外觀表的 `statuses`（`[{id, name, debuff, timed, description, icon}]`）。`id` 是 EFST 值；`name` 是說明第一行的標題（CP950）；第一行用 `COLOR_TITLE_DEBUFF` 的顏色就算 debuff；`timed` 是 `haveTimeLimit`；`description` 是其餘說明行，去掉 `^RRGGBB` 顏色碼和顯示時間的 `%s` 行。`icon` 是 `data/texture/effect/` 下的圖檔名：先查 `stateicon/stateiconimginfo.lub` 的 `StateIconImgList`；沒有的話，有給 `--status-reference` 時改用 roBrowserLegacy `src/DB/Status/StatusInfo.js` 寫死的圖名（推論：官方 client 把舊狀態的圖寫在程式裡，所以 lub 沒列）。讀法參考 roBrowserLegacy `src/DB/Status/StatusInfoLoader.js`。2026-12-05 產生時共 740 個狀態，其中 lub 有圖的 467 個，加上 `--status-reference` 後 728 個有圖；例如 10「天使之賜福(Blessing)」、12「加速術(Increase agility)」。

技能特效：有給 `--effect-reference` 時，寫進外觀表的 `effects`（`[{id, rows}]`）和 `skill_effects`（`[{id, effectId, hitEffectId, ...}]`）。
- `effects`：`id` 是字串，可能是 `EffectTable.js` 的數字，也可能是較新技能用的名稱（如 `ef_ss_kagegissen`）。`rows` 只收 `type` 為 STR、SPR、CYLINDER 的列，欄位只讀單行的字串、數字、布林值（`file`、`texturePath`、`attachedEntity`、`duration`、`head`、`xOffset`、`yOffset`、`delayOffset`、`repeat`、`stopAtEnd`、`frame`、`rand`；3D 列保留所有單行的數字、布林值和字串欄位；CYLINDER 另讀 `textureName`、`topSize`、`bottomSize`、`height`、`animation`、`fade`、`rotate`、`alphaMax`、`red`、`green`、`blue`、`blendMode`、`angleX`／`Y`／`Z`、`posX`／`Y`／`Z`、`totalCircleSides`、`circleSides`、`repeatTextureX`）。字串裡的 `\xNN` 是 CP949 位元組，轉成 UTF-8。
- `skill_effects`：`id` 是技能編號（`SkillConst.js` 的 `SK` 值），各欄位是效果編號的字串陣列。讀取的欄位有 `effectId`、`effectIdOnCaster`、`hitEffectId`、`successEffectId`、`successEffectIdOnCaster`、`damageEffectIdOnTarget`、`damageEffectIdOnCaster`、`beginCastEffectId`、`groundEffectId`、`groundEffectIdByLevel`。`= SkillEffect[SK.X]` 的複製也會展開。
- `skill_units`（`[{id, effects}]`）：`id` 是物件種類（`SkillUnitConst.js` 的 `UNT_*` 值），`effects` 是效果編號的字串陣列，讀自 `SkillUnit.js`（`EC.EF_*` 依 `Effects/EffectConst.js` 換成數字，名稱字串照原樣）。
- 開始播放的延遲是 `delayStart`（毫秒）。`delayOffset` 在 roBrowserLegacy 只用在重播（`EffectManager.js` 的 `noDelay`），所以不拿來當延遲。
- 單行的數字陣列（如 `height: [2.8, 3.3]`）也會讀成陣列；3D 和 QuadHorn 列在 `ro_core` 裡存成 `height[0]`、`height[1]` 這樣的鍵。
- 2026-12-05 產生時有 1,021 個效果（STR、SPR、CYLINDER 149 列、3D 222 列、QuadHorn 12 列），858 個技能，121 種技能物件。
- 有 `--tables` 時，另外從 GRF 讀 `data/contentdata/effectdata/ez2streffect.bson`（`build_appearance.py` 內建一個只支援這個檔用到的型別的 BSON 解析器），每一筆照 roBrowserLegacy `src/DB/Effects/Ez2EffectMerge.js` 變成一列 STR 效果，用名稱當效果 ID：`file` 是 `FilePath` 去掉 `.str`，`texturePath` 是它的資料夾，`PosX`／`PosY` 寫成 `xOffset`／`yOffset`，`StartDelayTime` 寫成 `delayStart`，`IsInfinite` 寫成 `repeat`，一律 `attachedEntity`。`EffectTable.js` 已經有同名效果時不覆蓋。2026-12-05 加進 466 個，效果總數變成 1,487。
- `status_effects`（`[{id, start, loop}]`）：`id` 是狀態圖示編號（`StatusConst.js` 的值，例如 722 是 `UNLIMIT`），`start`、`loop` 是效果名稱陣列，讀自 `--effect-reference` 下的 `Status/StatusEffectTable.js`。2026-12-05 有 20 個；加上 `--status-effect-extra` 後是 91 個（2026-12-07）。

技能樹：從 `--tables` 的 GRF 讀 `skillinfoz/skilltreeview.lub`（要先載入 `jobinheritlist.lub`、`skillid.lub`；它會呼叫遊戲本體提供的 `JobSkillTab.ChangeSkillTabName`，所以用 `ro_lub_dump --stub JobSkillTab`）和 `datainfo/pcjobname.lub`，寫進外觀表的 `skill_tree`（`[{job, name, parent, slots: [[格子, 技能], ...]}]`，`parent` 來自 `JOB_INHERIT_LIST`／`JOB_INHERIT_LIST2`）。2026-12-05 產生時有 79 個職業的版面，格子編號最大 66。

技能：從 `--tables` 的 GRF 讀 `skillinfoz/skillinfolist.lub`（要先載入 `datainfo/jobidentity.lub`、`skillinfoz/jobinheritlist.lub`、`skillinfoz/skillid.lub`）和 `skilldescript.lub`，寫進外觀表的 `skills`（`[{id, aegis, name, max_level, sp, range, description}]`，`sp`、`range` 依等級排列）。twRO 2026 的技能字串是 CP950（Big5），和精靈圖用的 CP949 不同。實測 1,605 個技能全部能解碼。

NPC 和魔物的圖：`jobname.lub` 的 `JobNameTable`（先載入 `npcidentity.lub`）給出每個 job ID 的圖檔名，產生器依 roBrowserLegacy 的 ID 範圍（`src/DB/Jobs/JobClassification.js`）決定資料夾：NPC 找 `data/sprite/npc/`，魔物找 `data/sprite/몬스터/`，生命體找 `data/sprite/homun/`，傭兵找 `data/sprite/인간족/몸통/`（同 `ActorResourcePaths.js` 的 `getBodyPath`）。第一個資料夾沒有時再試另一個，檔名比對不分大小寫。結果寫進外觀表的 `actors`（`[{id, spr, act}]`）。twRO 實測找到 5,649 個，另有 222 個 jobname 項目在 GRF 裡找不到 SPR／ACT。玩家職業、傳送點（45）和隱形單位（111、139、2337）不列入。圖檔名以 `.gr2` 結尾、而且 `data/model/3dmob/` 有這個檔的，寫進 `actor_models`（`[{id, model}]`）：2026-12-08 有 86 個，之後找不到圖的項目剩 136 個（[gr2.md](../development/ro-client-features/gr2.md) §2）。

產生過程的訊息寫到 stderr，JSON 寫到 stdout，所以要用 `>` 導到檔案。換了新的 GRF、更新 rathena／Hercules submodule，或改了產生器之後要重跑；跑完建議接著做 §8 的稽核。

## 6. `ro_grf_tool`：GRF 檢視、解出與打包

```text
ro_grf_tool info    ARCHIVE.grf
ro_grf_tool list    ARCHIVE.grf
ro_grf_tool verify  ARCHIVE.grf [VIRTUAL_PATH]
ro_grf_tool extract ARCHIVE.grf VIRTUAL_PATH OUTPUT
ro_grf_tool pack    OUTPUT.grf DIRECTORY [--prefix PREFIX] [--version 0x300|0x200] [--level 0-9]
ro_grf_tool pack    OUTPUT.grf --list FILE [--version 0x300|0x200] [--level 0-9]
ro_grf_tool map-textures --grf ARCHIVE.grf [--grf ...] (--map NAME [--map ...] | --all-maps) [--extract DIRECTORY] [--per-map FILE]
```

| 子命令 | 說明 |
| --- | --- |
| `info` | 印出 GRF 版本與檔案數；有格式壞掉而略過的項目、或檔名不是 CP949 的（保留成 `%XX` 跳脫）也會列出數量 |
| `list` | 每行印一個 GRF 內路徑，可以接 `findstr`／`grep` 過濾 |
| `verify` | 不給路徑時，把每個檔案都解壓一次，印出「N verified, M failed」，失敗的寫到 stderr；給路徑時只驗那一個並印出大小 |
| `extract` | 把一個檔案解出到 `OUTPUT`。`OUTPUT` 已經存在時會拒絕，不會覆蓋 |
| `pack` | 把 `DIRECTORY` 底下所有檔案（含子資料夾）打包成 `OUTPUT.grf`，或依 `--list` 清單打包。說明見下方 |
| `map-textures` | 列出地圖用到的材質，可順便解出。說明見 [§6.3](#63-map-textures列出並解出地圖材質) |

GRF 內路徑的寫法跟 `list` 印出來的一樣，用正斜線，例如 `data/sprite/인간족/몸통/남/검사_남.spr`。參數可以直接打韓文，程式會用 UTF-8 處理。

範例：

```bat
ro_grf_tool.exe info ..\assets\twro\data.grf
ro_grf_tool.exe list ..\assets\twro\data.grf > data_list.txt
ro_grf_tool.exe extract ..\assets\twro\data.grf data/prontera.rsw prontera.rsw
```

回傳值：成功 0；`verify` 有失敗、或讀寫出錯是 1；參數錯誤是 2。

### 6.1 `pack`：打包成 GRF

2026-12-09 加入，是 [HD 材質包計畫](../development/hd-texture-pack.md) 的第一步。寫入程式在 `ro_core/src/grf_writer.cpp`，產出的檔案用同一個 `ro::GrfArchive` 讀得回來。

| 選項 | 預設 | 說明 |
| --- | --- | --- |
| `DIRECTORY` | — | 遞迴打包底下每個一般檔案。GRF 內路徑是 `PREFIX` 加上相對路徑，分隔字元一律存成反斜線（`\`） |
| `--prefix PREFIX` | 空 | 加在每個路徑前面，例如 `--prefix data/`；結尾沒有斜線會自動補。只能配 `DIRECTORY` |
| `--list FILE` | — | 改用清單：每行「磁碟路徑<TAB>GRF 內路徑」，UTF-8，可有 BOM 與 CRLF，空行略過。磁碟路徑可寫相對路徑，以目前工作目錄為準 |
| `--version` | `0x300` | `0x300` 用 64 位元位移，可以超過 4 GB；`0x200` 用 32 位元位移，資料超過 4 GiB 時會停下並說明要改用 `0x300` |
| `--level` | `6` | 每個檔案的 zlib 壓縮等級。`0` 是不壓縮、只包成 zlib 串流，適合 WebP、PNG 這種已經壓過的檔案 |

行為：

- GRF 內路徑的寫法跟 `list`、`extract` 一樣用 UTF-8，存進 GRF 時轉成 CP949 位元組，也就是讀取時解回 UTF-8 的那套編碼。拿 `extract` 解出來的韓文路徑資料夾再打包，表內的檔名位元組會跟原本的 GRF 一模一樣。CP949 沒有的字（例如 emoji）會列出來並停止，不會寫進 GRF。
- 大小寫和斜線方向不同、但 `GrfArchive` 查起來是同一個路徑的，視為重複：後出現的蓋掉先出現的，並在 stderr 印出警告。資料夾模式依路徑排序，清單模式依清單順序。
- 每個檔案邊讀邊壓、直接寫進磁碟，記憶體裡只放檔案表。先寫到 `OUTPUT.grf.partial`，完成後才改名；中途出錯不會留下半個 GRF。`OUTPUT.grf` 已經存在時拒絕，不覆蓋。
- 單一檔案超過 256 MiB 會停止，因為 `GrfArchive` 不讀那麼大的檔案（`ro_core/src/grf.cpp` `inflate_bytes`）。
- 完成時印出檔案數、原始位元組數、GRF 大小與花費秒數。

範例：

```bat
rem extract 出來的資料夾裡已經有 data\ 這一層
ro_grf_tool.exe pack hd.grf work\hd_textures
rem 資料夾裡直接是 texture\...，加上前綴
ro_grf_tool.exe pack hd.grf work\texture_only --prefix data/ --level 0
rem 清單模式
ro_grf_tool.exe pack hd.grf --list hd_list.txt
```

格式細節（標頭、檔案表、各欄位依據）寫在 `ro_core/src/grf_writer.cpp` 開頭的註解。

### 6.2 HD 材質包：打包後給 `ro_client` 讀

2026-12-09 加入（[HD 材質包](../development/hd-texture-pack.md) 第二步）。

1. 用 `extract` 解出要放大的材質，放大後存成 WebP。檔名不用改成 `.webp`，GRF 內路徑沿用原本的 `.bmp`／`.tga`，client 看檔案開頭判斷格式。有透明的圖建議先把洋紅色（255, 0, 255）轉成 alpha 再放大，輸出含 alpha 的 WebP。
2. 用清單模式打包，WebP 已經壓縮過，用 `--level 0`：`ro_grf_tool.exe pack hd_prontera.grf --list hd_list.txt --level 0`。
3. 把 GRF 放進 `assets/hd/`（跟 `assets/twro/` 並排，Git 已忽略）。同一個資料夾有多個包時，依檔名排序，後面的蓋過前面的。
4. 材質包預設不用。在設定視窗（Alt+O）把「HD 材質」切成開，或啟動時加 `--hd-pack on`。

`ro_client` 的相關選項：

| 選項 | 說明 |
| --- | --- |
| `--hd-pack on\|off` | 開關材質包。沒給時看偏好設定 `Client.hdTextures`，預設關（2026-12-09 起；之前預設開）。`--no-prefs` 又沒給這個選項時一律不用材質包 |
| `--hd-pack-dir DIR` | 改從 `DIR` 找 `*.grf`，不找 `assets/hd/` |
| `--no-msaa` | 視窗不開多重取樣（等同驅動不支援 4x MSAA 時的退路）。HD 材質有透明的 mipmap 會改用著色器的 alpha 門檻 0.1 保持覆蓋率，開 MSAA 時用 0.5（`hd_pack::coverage_cutoff`）。用來檢查沒有 MSAA 的畫面 |

材質包只影響地圖材質（地面、模型、水面，以及經地圖材質路線讀取的特效、天空、天氣圖），介面和精靈不會讀它。設定視窗切換後，目前的地圖馬上換圖（`HD pack: 地圖 switched on|off, …, N ms`）。載入地圖時 stderr 會印出 `HD pack 路徑` 和 `N from the HD pack`；HD 檔解不開時印 `HD pack: 路徑: 原因 (original used)`，改讀原檔。

WebP 解碼用 libwebp，configure 時從 GitHub 下載（`ro_core/CMakeLists.txt`）。不想下載時加 `-DRO_WITH_WEBP=OFF`，這時 HD 包裡的 WebP 一律改讀原檔。

### 6.3 `map-textures`：列出並解出地圖材質

2026-12-09 加入（[HD 材質包](../development/hd-texture-pack.md) 第三步）。用 `ro::load_map_scene` 載入地圖，列出 client 會讀的材質：GND 的地面材質、地圖上每個 RSM 模型的材質（`data/texture/` 底下），以及水面 `data/texture/워터/water{種類}{00–31}.jpg` 共 32 張（跟 `MapWater::texture()` 的命名相同）。

| 選項 | 說明 |
| --- | --- |
| `--grf ARCHIVE.grf` | 可給多個，照順序掛載，後面的優先（跟 client 一樣）。twRO 依序給 `data0.grf`、`event.grf`、`data.grf` |
| `--map NAME` | 地圖名稱，不含 `data/` 和 `.rsw`，可給多個 |
| `--all-maps` | GRF 裡 `data/*.rsw` 的每張地圖 |
| `--extract DIRECTORY` | 把找得到的材質解到 `DIRECTORY/GRF 內路徑`。已經存在的檔案跳過，所以中斷後可以再跑。先寫 `.part` 再改名 |
| `--per-map FILE` | 另外把每張地圖自己的材質寫到 `FILE`，每行「地圖<TAB>種類<TAB>GRF 內路徑」（UTF-8）。同一張材質給幾張地圖用就列幾次，缺檔的也列。用來逐圖估顯示卡記憶體（`build_hd_pack.py` 的 `--budget-mb`）。`--all-maps` 共 118,671 行 |

stdout 每行「種類<TAB>GRF 內路徑<TAB>ok 或 missing」，種類是 `ground`、`model`、`water`，同一張材質只列一次（依路徑排序）。stderr 印出地圖數、材質數、缺檔數。`--map` 指定的地圖載不起來時回傳 1；`--all-maps` 時只在 stderr 列出（twRO 有 4 張地圖缺 GND）。

```bat
ro_grf_tool.exe map-textures --grf ..\assets\twro\data0.grf --grf ..\assets\twro\event.grf --grf ..\assets\twro\data.grf --map prontera
```

普隆德拉是 250 張（地面 12、模型 206、水面 32），0.6 秒。`--all-maps` 是 1077 張地圖、10,945 張材質（3 張缺檔），列出約 35 秒，連解出約 50 秒。

### 6.4 `tools/hd/build_hd_pack.py`：用 AI 放大做 HD 材質包

2026-12-09 加入（[HD 材質包](../development/hd-texture-pack.md) 第三步，工具和模型怎麼選的、試做結果都寫在那裡）。流程：`map-textures --extract` 解出材質 → 洋紅色轉 alpha，透明處補上最近的實色 → 四周補邊 → 用 4 倍模型放大 RGB（地面可以另外指定模型），alpha 另外放大 → 顏色校正回原圖 → 鏤空材質的邊緣補上原圖那圈暗邊 → 超過 `--max-side` 或地圖預算（`--budget-mb`）的縮成 2 倍或不做 → 存成 WebP（沿用原本的 `.bmp`／`.tga`／`.jpg` 路徑）→ `pack --list … --level 0`。

**一次性準備**（都放在 repo 外，這裡用 `<hd-tools>/`）：

```sh
"%LOCALAPPDATA%/Programs/Python/Python312/python.exe" -m venv <hd-tools>/venv
<hd-tools>/venv/Scripts/python.exe -m pip install torch torchvision --index-url https://download.pytorch.org/whl/cu128
<hd-tools>/venv/Scripts/python.exe -m pip install spandrel pillow numpy scipy
# 模型（CC0）：https://github.com/Kim2091/Kim2091-Models/releases/tag/4x-PBRify_RPLKSRd_V3
curl -L -o <hd-tools>/models/4x-PBRify_RPLKSRd_V3.pth \
  https://github.com/Kim2091/Kim2091-Models/releases/download/4x-PBRify_RPLKSRd_V3/4x-PBRify_RPLKSRd_V3.pth
sha256sum <hd-tools>/models/4x-PBRify_RPLKSRd_V3.pth
# 應為 1325a08842ebfc18aea90e71594aa9b9e82b9c7e16321dccf5b757884a22daf1（OpenModelDB 記錄的值）
# 地面用的模型（CC0，2026-12-09 起建議）：https://github.com/Kim2091/Kim2091-Models/releases/tag/4x-PBRify_UpscalerDAT2_V1
curl -L -o <hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth \
  https://github.com/Kim2091/Kim2091-Models/releases/download/4x-PBRify_UpscalerDAT2_V1/4x-PBRify_UpscalerDAT2_V1.pth
sha256sum <hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth
# 應為 ff133c35707986e253a9e84aae16ef0295847de41239f1eda53fbbeb0e2243b7（OpenModelDB 記錄的值）
```

**執行**（工作目錄任意；`ro_grf_tool` 預設找 `build/tools/Release/`）：

```sh
<hd-tools>/venv/Scripts/python.exe -I tools/hd/build_hd_pack.py --map prontera \
  --work <hd-tools>/work --model <hd-tools>/models/4x-PBRify_RPLKSRd_V3.pth \
  --model-ground <hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth \
  --assets <repo>/assets/twro --out <repo>/assets/hd/prontera-hd.grf
```

`--model-ground` 可以不給（地面也用 `--model`），但地面會比較像一塊塊的色塊，比較見 [HD 材質包報告 §11.7](../development/hd-texture-pack-report.md#117-第-8-項地面的水彩感)。DAT2 比 RPLKSRd V3 慢約 17 倍，全部地圖多花約一小時。

| 選項 | 預設 | 說明 |
| --- | --- | --- |
| `--map NAME`／`--all-maps` | — | 要做哪些地圖，`--map` 可給多個 |
| `--work DIR` | 必填 | 解出的原圖（`DIR/orig/`）和放大結果快取（`DIR/cache/`）。要放在 repo 外 |
| `--model FILE` | 必填 | spandrel 讀得懂的 4 倍模型（`.pth`／`.safetensors`） |
| `--model-ground FILE` | 同 `--model` | 地面（GND）材質改用這個模型。水面和 RSM 模型材質一律用 `--model` |
| `--out FILE` | `<repo>/assets/hd/<地圖>-hd.grf` | 輸出的 GRF。先寫 `.part`，打包完才換掉舊檔 |
| `--assets DIR` | `<repo>/assets/twro` | 原始 GRF 所在。掛載順序跟 client 的 `hd_pack::order_base_grfs()` 一樣 |
| `--pad N` | `8` | 放大前四周補幾個原圖像素，放大後裁掉 |
| `--pad-ground`／`--pad-model` | `wrap`／`reflect` | 補邊方式（`wrap`、`reflect`、`edge`、`none`）。地面和水面用 `--pad-ground`，模型用 `--pad-model` |
| `--alpha` | `model` | alpha 的放大方式：`model`（灰階圖也交給模型）或 `lanczos` |
| `--rim W` | `0.5` | 洋紅色鍵 BMP 的鏤空邊緣往內 W 個原圖像素加暗，邊上是原色的一半，跟原圖雙線性取樣混到黑色透明像素的樣子相同（樹葉、藤蔓、繩子的深色描邊）。TGA 不加。`0` 關掉 |
| `--color-fix R` | `2` | 顏色校正的模糊半徑（原圖像素），`0` 關掉 |
| `--webp` | `90` | 有損品質 1–100（alpha 一律 `alpha_quality=100`），或 `lossless` |
| `--max-side N` | `2048` | 放大 4 倍後寬或高超過 N 的材質改做 2 倍（4 倍結果用 2×2 平均縮一半），2 倍還超過就不做，留用原圖。N 不要超過 4096（client 解碼上限 4096²） |
| `--budget-mb M` | `1024` | 每張地圖估計的顯示卡記憶體上限（寬 × 高 × 倍數² × 4 B × 4/3，含 mipmap）。超過時從最大的材質開始改 2 倍，全部 2 倍還超過再改成不做。同一張材質取各地圖中最低的倍數，只算這次指定的地圖。`0` 關掉。stdout 的統計會列出最重的 10 張地圖（`vram_worst_mb`）和 4 倍／2 倍／不做的張數 |
| `--tile N` | `512` | 長或寬超過 N 時分塊放大（每塊重疊 16 像素） |
| `--jobs N` | CPU 數 − 2 | 顏色校正與 WebP 編碼的執行緒數 |
| `--limit N`、`--stats FILE` | — | 只做前 N 張（測試用）；把時間、大小寫成 JSON |

快取的鍵是「原圖內容 + 這張用的模型檔 + 各項設定」的 SHA-1，所以中斷後重跑只做還沒做的，改設定也不會拿到舊結果。`--rim` 只寫進它會改到的材質（有色鍵的 BMP）的鍵，所以改 `--rim` 或加 `--model-ground` 時，沒有透明的模型材質還是命中舊快取。普隆德拉全部命中快取時重跑約 0.7 秒。

某張材質讀不到、放大或編碼失敗時，stdout 印一行 `FAILED 路徑: 錯誤`，這張不放進包（client 會讀原圖），其他照做；`--stats` 的 `failed` 列出每一張失敗的路徑和原因。

產出的 GRF 和 `--work` 裡的圖都是 Gravity 素材的衍生物：不進 Git、不放 `dist/`、不分享。

## 7. `ro_lub_dump`：LUB 轉 JSON

```text
ro_lub_dump [--stub NAME]... INPUT.lub...
ro_lub_dump --grf ARCHIVE.grf [--stub NAME]... PATH.lub...
```

執行一或多個 LUB（twRO 的資料表，例如 `iteminfo_new.lub`、`jobname.lub`），把結果印成一行 JSON 到 stdout。第二種寫法直接從 GRF 裡讀 LUB，不用先解出。多個 LUB 依序在同一個環境執行，所以要先給被依賴的那個（例如 `jobname.lub` 要先載入 `npcidentity.lub`）。

輸出格式：

- 頂層是物件，鍵是 LUB 執行後產生的全域變數；LUB 有 `return` 值時放在 `"return"`。
- Lua table 輸出成 `[[鍵, 值], ...]` 的陣列，保留原本的鍵型別；數字一律是浮點數（例如 `2197.0`）。
- 含非 ASCII 的字串輸出成 `{"bytes_hex": "..."}`（原始位元組的十六進位），不轉碼：kRO 資料表多半是 CP949，twRO 2026 的 `iteminfo_new.lub` 是 UTF-8，要由使用的程式依檔案自己解碼（`build_appearance.py` 就是這樣做）。

安全限制：LUB 在只有部分基本函式的環境執行，有指令數與記憶體上限。基本函式庫只留下資料表會用到的 `setmetatable`、`pairs`、`type` 等，能載入程式碼、改環境或輸出的函式（`load`、`loadstring`、`dofile`、`loadfile`、`setfenv`、`getfenv`、`print`、`collectgarbage`、`coroutine` 等）都移除；twRO 的 `jobinheritlist.lub` 需要 `setmetatable`。資料表裡的函式輸出成 `null`，`_G` 不輸出。`--stub NAME` 先定義一個全域表 `NAME`，它的任何欄位都是什麼都不做的函式，給要呼叫遊戲本體函式的 LUB 用（例如 `skilltreeview.lub` 的 `JobSkillTab.ChangeSkillTabName`）；這個表不會輸出。不過 Lua 5.1 不檢查 bytecode，惡意的 LUB 仍可能弄壞記憶體，所以**只能用來讀官方或自己信任的檔案**。

範例：

```bat
ro_lub_dump.exe ..\assets\twro\System\iteminfo_new.lub > iteminfo.json
rem accname.lub 用到 accessoryid.lub 定義的常數，要先給 accessoryid.lub
ro_lub_dump.exe --grf ..\assets\twro\data.grf "data/luafiles514/lua files/datainfo/accessoryid.lub" "data/luafiles514/lua files/datainfo/accname.lub"
```

## 8. `ro_appearance_audit`：外觀稽核

```text
ro_appearance_audit APPEARANCE.json REPORT.tsv ARCHIVE_OR_DIRECTORY...
```

拿外觀表和 GRF 做三項檢查，結果印在畫面上，物品明細寫進 `REPORT.tsv`：

1. **檔案**：外觀表引用的每組 SPR／ACT 和 PAL 都能解析，ACT 圖層指到的圖片都存在。
2. **角色**：每個職業 × 性別，站立和走路在 8 個方向都畫得出身體和頭。
3. **物品**：每件有 `ClassNum` 的物品，在它實際畫出的那一格，至少有一個職業畫得出來。

在 repo 根目錄執行：

```sh
dist/ro_appearance_audit.exe build/appearance_db.json build/appearance_audit.tsv assets/twro/data0.grf assets/twro/data.grf
```

`REPORT.tsv` 是 Tab 分隔、UTF-8，可以用 Excel 開。欄位：

| 欄位 | 說明 |
| --- | --- |
| `item_id`、`name`、`class_num` | 物品 ID、名稱、`ClassNum` |
| `slot` | 檢查的格子 |
| `slot_source` | `item_db`（伺服器資料庫登記的）或 `guessed`（查不到部位，先假設上頭飾） |
| `characters` | 畫得出來的職業 × 性別數 |
| `status` | 見下表 |

| `status` | 意思 |
| --- | --- |
| `ok` | 畫得出來 |
| `blank_in_data` | 檔案在，但官方 ACT 每個圖層都是 −1，本來就不畫（例如拳套） |
| `drawn_as_hat_*` | 披風的 `ClassNum` 超過披風表，改用頭飾表才畫得出來（推論） |
| `no_sprite` | twRO 資料裡找不到對應的 sprite |
| `class_num_0` | 有部位但 `ClassNum` 是 0，沒有外觀 |
| `not_composed`、`error...` | 合成或解析失敗，這是程式要修的問題 |

回傳值：有 `not_composed` 或 `error` 時是 1，否則 0；參數不足是 2。目前的結果見 [11-ro-core-progress.md](../project/11-ro-core-progress.md) 的「已驗證」。

## 9. `ro_map_survey`：地圖普查

```text
ro_map_survey [ASSET_DIRECTORY]
```

掛載資料夾裡的 `data0.grf` 和 `data.grf`，把每個 `.rsw` 地圖（連同 GND、GAT、RSM 模型）都載入一次，最後統計：載入幾張地圖、幾張有缺模型或解析不了的模型、GAT 高度有非數值的有幾張，以及各種錯誤的次數。缺檔的地圖會個別列出來。

資料夾預設是相對於目前工作目錄的 `assets/twro`，所以要在 repo 根目錄執行，或把路徑寫出來：

```bat
cd <repo>
dist\ro_map_survey.exe
rem 或在 dist 裡：
ro_map_survey.exe ..\assets\twro
```

它是開發用的檢查工具，不在 `ctest` 裡（需要本機資源）。改了地圖或模型解析程式後跑一次，確認數字沒有變差。

## 10. 常見問題

- **studio 打開是空的**：狀態列會寫「用「檔案」選單或命令列參數掛載資源」。檢查 `assets/twro/` 有沒有 GRF、`build/appearance_db.json` 在不在；或用「檔案」選單手動掛載。
- **studio 一直載入舊路徑**：用「檔案 → 下次啟動不自動載入（清除記住的路徑）」，下次啟動就會重新搜尋。
- **某件裝備穿了看不到**：先看物品列表的「目前角色可顯示」欄。灰色代表這個職業／性別沒有圖；綠色但看不到，多半是目前動作沒畫它（例如站著時的武器），換成走路或攻擊動作。
- **頭部轉向沒反應**：只在站立（動作 0）和坐下（動作 2）有作用。
- **`--doll` 穿錯東西**：`--doll` 填的是外觀 ID；用物品 ID 要改用 `--equip`。
- **ro_client 說找不到 GRF**：`assets/twro/` 必須在 `dist/` 的上層（或上上層）資料夾裡，或在命令列直接給 GRF 路徑。

## 11. 測試伺服器與 `ro_connect_test`

### 11.1 啟動本機 rathena

`server/` 是一套 Docker 設定：一個 MariaDB 容器，加上一個用 `PACKETVER 20260219` 編譯的 rathena 容器（選擇理由見 [version-matrix.md](../project/version-matrix.md) §7）。rathena 原始碼在建置時從子資料夾複製進容器，子資料夾本身不會被寫入。需要 Docker Desktop。

```sh
cd server
docker compose build      # 第一次或 rathena 子模組更新後；約幾分鐘
docker compose up -d      # 啟動資料庫和 login／char／map 三個伺服器
docker compose logs -f rathena   # 看到 "Map Server is now online." 就可以連
docker compose down       # 停止；資料庫內容保留在 volume db-data
docker compose down -v    # 停止並清空資料庫，下次啟動會重新建表、建測試帳號
```

| 項目 | 內容 |
| --- | --- |
| 連接埠 | login 6900、char 6121、map 5121，只開在本機 127.0.0.1 |
| 測試帳號 | `tester`／`tester`，一個角色 `Tester`（初心者，在 prontera 156,191）；另有 `tester2`／`tester`，角色 `Tester2`（在 prontera 158,191），測組隊這類要兩個玩家的功能用；`tester3`／`tester`，角色 `Tester3`（商人，有手推車，在 prontera 154,191），測手推車用。都定義在 `server/sql/03-test-account.sql`；已經建好的資料庫不會重跑這個檔，要自己把新增的那段 INSERT 灌進去 |
| 測試 NPC | `server/npc/ro_client_test.txt`（prontera 150,186 的「Input Tester」，以及 GM 等級 99 才能用的 `@scstart 狀態ID 毫秒 [val1]`，用 `sc_start` 給自己一個狀態，測狀態圖示和狀態特效），由 `server/docker-compose.yml` 唯讀掛進 `/rathena/npc/custom/`，`server/conf/map_conf.txt` 的 `npc:` 行載入。改了要 `docker compose -f server/docker-compose.yml up -d rathena` 重建容器才會生效；也可以用 GM 帳號下 `@reloadnpcfile npc/custom/ro_client_test.txt` 重新載入（2026-12-05 加 `@scstart` 時就是這樣），或 `@unloadnpcfile` 再 `@loadnpc`（2026-12-08）。另有讓所有角色施法不用魔力礦石的「No Gemstone」（見下方〈不用魔力礦石〉）。檔案最後是 14 個免費服飾商店，一行不要超過約 2000 bytes，否則 map-server 會當機（[test-shops.md](../development/ro-client-features/test-shops.md) §2） |
| 商城清單 | `server/db/import/item_cash.yml`（2181 件服飾，每件 1 點）。沒有掛進容器：用 `docker compose -f server/docker-compose.yml cp server/db/import/item_cash.yml rathena:/rathena/db/import/item_cash.yml` 複製，再用 GM 帳號下 `@reloadcashdb`；重建容器後要再複製一次（[test-shops.md](../development/ro-client-features/test-shops.md) §3） |
| 設定覆寫 | `server/conf/*.txt` 會掛成 rathena 的 `conf/import/`：資料庫主機改成 `db`，對 client 公布的位址是 127.0.0.1，pincode 關閉 |
| 資料庫 | `upstream/rathena/sql-files/main.sql`、`logs.sql` 在第一次啟動時匯入 |

改 `server/conf/` 後，可重新啟動 rAthena 服務套用設定。初始化 SQL 只會在空白資料庫執行，既有資料庫的更新步驟見 [建置指南的日常啟停與更新](25-build-server-and-client.md#22-日常啟停與更新)。

#### 不用魔力礦石（No Gemstone，2026-12-08）

使用者決定本機測試伺服器上所有角色施法都不用藍色、黃色、紅色魔力礦石，效果跟裝了 Mistress 卡片一樣。做法沒有動 `server/conf`，也沒有重啟 rathena：`server/npc/ro_client_test.txt` 加了一個隱形 NPC「No Gemstone」，登入時用 `bonus_script "{ bonus bNoGemStone; }", 2147483, 1544;` 給角色 `bNoGemStone`。

| 項目 | 內容與出處 |
| --- | --- |
| 效果 | `bNoGemStone` 讓 `sd->special_state.no_gemstone = 1`（`upstream/rathena/src/map/pc.cpp:4182-4184`）。`skill_get_requirement` 因此把所有 IG_GEMSTONE 的消耗改成 0（`upstream/rathena/src/map/skill.cpp:9936-9947`） |
| 例外 | 隨機技能（Hocus Pocus，`SA_ABRACADABRA`）和 Ganbantein（`HW_GANBANTEIN`）只少 1 顆，最少仍要 1 顆：隨機技能從 2 顆黃色魔力礦石變 1 顆；Ganbantein 原本就是黃、藍各 1 顆（`upstream/rathena/db/re/skill_db.yml`），等於不變 |
| 什麼時候給 | `OnPCLoginEvent` 每次登入給一次，換地圖不會再跑。`OnInit` 在伺服器啟動和重載檔案時跑，用 `addrid(0)` 補給已經在線上的角色，重載後不用重登 |
| flag 1544 | 8 + 512 + 1024（`upstream/rathena/src/map/status.hpp` 的 `e_bonus_script_flags`）。8 是登出時移除（`upstream/rathena/src/map/chrif.cpp:1626-1632`），所以角色離線後 `bonus_script` 表裡沒有這筆，在線上時 autosave 會暫時寫一筆；512 讓 `bonus_script_clear` 和傳 flag 0 的狀態清除拿不掉它（`upstream/rathena/src/map/pc.cpp:15187-15188`）；1024 讓重複施加只延長時間，不會多出一份（`upstream/rathena/src/map/pc.cpp:15064-15072`） |
| 時間 | 2147483 秒（約 24.8 天）。`upstream/rathena/src/map/script.cpp:23876` 用 int 把秒數乘 1000，再大會溢位。在線超過這個時間就會失效，重登即可 |
| 套用 | GM 帳號下 `@reloadnpcfile npc/custom/ro_client_test.txt`，只重載這個檔，不會像 `@reloadscript` 那樣關掉所有人開著的 NPC 對話（`upstream/rathena/src/map/atcommand.cpp:4391-4405` 的 `ACMD_FUNC(reloadscript)` 會對每個玩家 `pc_close_npc`） |
| 改檔注意 | 容器只單檔掛載這個檔案，掛載跟著 inode 走。要原地修改（例如 Python 用 `r+` 開檔寫回），不要用「寫新檔再取代」的方式，否則容器看不到新內容。改完用 `docker compose -f server/docker-compose.yml exec -T rathena tail /rathena/npc/custom/ro_client_test.txt` 確認 |

實測（2026-12-08，skilltest1，背包沒有魔力礦石）用 `tools/mcp/scenarios/no_gemstone_case.py`，結果在 `assets/nogem/`（不進 git）：

| 時機 | 暗之障壁（Safety Wall `MG_SAFETYWALL` Lv 10） | 隨機技能（Hocus Pocus `SA_ABRACADABRA`） |
| --- | --- | --- |
| 改之前 | 失敗，`cause 8`，聊天框「需要藍色魔力礦石」 | 失敗，「[Item 715]需要 2個」 |
| 線上 `@reloadnpcfile` 之後，沒重登 | 成功，地上出現 Safety Wall（ZC_SKILL_ENTRY） | 失敗，「[Item 715]需要 1個」 |
| 登出再登入 | 成功 | 失敗，「[Item 715]需要 1個」 |

兩次登出後背包都沒有魔力礦石，`bonus_script` 表 0 筆。腳本最後會把角色資料表放回測試前的快照並比對，結果相同（`restored_equal: true`）。


### 11.2 `ro_connect_test`

```text
ro_connect_test [--host 127.0.0.1] [--port 6900] [--user tester] [--password tester]
                [--char NAME] [--stay SECONDS] [--reconnect N] [--reconnect-wait SECONDS]
                [--packet-lengths FILE] [--verbose]
```

依 [M1B 封包表](../research/server-research/m1b-packets-20260219.md) 走完整流程：login 登入 → char 列出角色並選角 → map 進入地圖、送出「地圖載入完成」，然後停留一段時間，每 10 秒送一次時間同步，最後統計收到哪些封包。

| 參數 | 預設 | 說明 |
| --- | --- | --- |
| `--host`、`--port` | `127.0.0.1`、`6900` | login server |
| `--user`、`--password` | `tester` | 帳號密碼（明文，CA_LOGIN `0x0064`） |
| `--char 名稱` | 第一個角色 | 要選的角色 |
| `--stay 秒數` | 15 | 進地圖後停留多久 |
| `--reconnect N` | 0 | 結束後再從登入開始重連 N 次 |
| `--reconnect-wait 秒數` | 15 | 每次重連前等待。rathena 斷線後角色會留 10 秒（`prevent_logout`），太快重連會收到「仍在線上」 |
| `--packet-lengths 檔案` | 自動尋找 | 封包長度表，見下 |
| `--verbose` | 關 | 印出每個收送的封包 ID 與長度 |

**封包長度表**：map server 會送很多沒有長度欄位的固定長度封包，client 必須查表才能切開。程式讀的是從 rathena 產生的 `packet_lengths_20260219.txt`：`cmake --install` 會把它放在執行檔旁邊，在原始碼樹裡則是 `protocol/` 底下；從執行檔旁邊、往上三層和工作目錄依序找。`--packet-lengths` 可以改用別的表，roBrowserLegacy 的 `packets2025_len_main.js` 和 Hercules 的 `packets*_len_*.h` 也讀得懂。產生方式見 [封包表](../development/packet-table.md) §7。M1B 用到的封包另外有內建長度，以 rathena 的結構為準。收到表裡沒有的 ID 會直接中止，不猜長度。

回傳值：每一輪都進到地圖是 0，有任何一輪失敗是 1，參數錯誤是 2。

範例（伺服器啟動後，在 repo 根目錄）：

```sh
dist/ro_connect_test.exe                          # 一次
dist/ro_connect_test.exe --stay 30 --reconnect 2  # 停 30 秒，再重連兩次
dist/ro_connect_test.exe --verbose --stay 5       # 看每個封包
```

常見失敗：

- `login: cannot connect`：伺服器沒啟動，或還在載入地圖（看 `docker compose logs rathena`）。
- `login refused, error 1`：密碼錯；`error 0`：帳號不存在。
- `still logged in`：上一個連線的角色還沒離開，等 10 秒以上再試。
- `Unknown packet 0x....`：長度表缺這個 ID。把 ID 記下來，對照 rathena 的結構補進 `ro_core/src/protocol.cpp` 的 `add_known_lengths`。
