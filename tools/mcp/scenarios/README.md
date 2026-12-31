# tools/mcp/scenarios

實機情境腳本。每支啟動真的 `ro_client`，透過控制介面送出操作、截圖，再檢查狀態，用來驗證某個功能或拍文件用的圖。多數需要伺服器（本機 rAthena 或 `ro_server`），少數可以離線。

## 內容

沒有特別註明的，都是針對本機 rAthena 寫的，要先啟動 `server/` 的容器。

### 地圖與畫面

| 腳本 | 驗證的功能 |
| --- | --- |
| `terrain_case.py` | 離線。固定鏡頭拍斜坡和牆邊，檢查地形接縫；兩個版本各跑一次就能比對 |
| `camera_hd_case.py` | 開關 HD 材質包時轉鏡頭、調仰角、縮放，並量測慢速轉動時的閃爍 |
| `hd_toggle_case.py` | 地圖上即時開關 HD 材質，記錄切換時間和記憶體。`--mode offline` 不需要伺服器 |
| `weather_switch_case.py` | 設定視窗的天氣開關，以及關閉時 `/weather` 指令的回應。`--mode offline` 不需要伺服器 |
| `hd2d_case.py` | HD-2D 畫面：GPU 時間、平滑鏡頭、點地走到正確的格子、對話特寫 |
| `hd2d_closeup_case.py` | HD-2D 跟 NPC 對話時的特寫鏡頭有沒有被遮住，在三座城市的卡普拉職員各試一次 |
| `hd2d_timing_case.py` | HD-2D 開關前後的 GPU 繪圖時間與時脈 |
| `supersample_case.py` | 超取樣 1～3 倍：畫面大小、點地和點 NPC 的位置不變、關閉後釋放緩衝區 |
| `mount_case.py` | 兩個 client 互看騎乘外觀：全職業坐騎和職業專屬坐騎 |

### 視窗與操作

| 腳本 | 驗證的功能 |
| --- | --- |
| `chrome_case.py` | 視窗外框、關閉按鈕、技能樹分頁，施放技能後立刻離開遊戲 |
| `window_alpha_case.py` | 設定視窗的不透明度：背景變透明，文字、圖示和外框不變 |
| `tree_lines_case.py` | 技能樹的前置技能連線與滑鼠停留時的顯示 |
| `scrollbar_case.py` | 背包、技能視窗、NPC 商店的捲軸拖曳和按軌道翻頁 |
| `item_tooltip_case.py` | 背包和裝備視窗的物品提示，以及說明裡的 `<NAVI>` 連結 |
| `item_names_case.py` | 物品上的玩家名字：藥水、打造的武器、婚戒刻字 |
| `command_menu_case.py` | 指令按鈕的選單、把指令填進聊天框、拖動快捷列 |
| `ui_live_checks_case.py` | 表情、丟棄、倉庫、手推車、信件、組隊小視窗、裝備切換、製作、捕捉寵物、滾輪等視窗的連線檢查。數量框開著時物品被換掉就不能送出 |
| `login_control_case.py` | 登入和選角畫面能用控制介面操作，生命體列在單位清單裡，成就日期正確 |

### GPS、小地圖與世界地圖

| 腳本 | 驗證的功能 |
| --- | --- |
| `gps_case.py` | GPS 自動走路：走出城、搭卡普拉傳送再走到目的地、點地取消、錢不夠時停止 |
| `gps_buttons_case.py` | GPS 按鈕的開始、暫停、繼續和取消；被其他視窗蓋住時不會誤按 |
| `gps_maze_case.py` | GPS 走過迷宮森林的傳點，以及點世界地圖傳送 |
| `minimap_marks_case.py` | 小地圖的 NPC、傳點、中型魔物與 MVP 標記，滑鼠停留顯示名稱，凸面鏡的首領位置 |
| `world_map_monsters_case.py` | 世界地圖的魔物卡片，以及依角色等級為地圖上色 |
| `map_drops_case.py` | 世界地圖上的掉落物和機率 |

### NPC 對話與副本

| 腳本 | 驗證的功能 |
| --- | --- |
| `npc_markup_case.py` | 對話裡的 `<b>`、`<i>`、`<font>`、`<NAVI>` 標籤顯示成樣式 |
| `npc_links_case.py` | 點對話裡的導航連結和物品連結；client 讀到自己的封包長度表 |
| `npc_menu_scroll_case.py` | 針對 `ro_server`。免費傳送師的長選單可以捲動，點選後傳送 |
| `tower_trial_case.py` | 針對測試用的 `ro_server`（不接受 7900）。無限之塔試煉：入口、進塔、女神像三選一 |
| `memorial_case.py` | 兩人組隊進出記憶迷宮：建立、進入、倒數、解散視窗 |
| `bgqueue_case.py` | 自己啟動一個 `ro_server` 和機器人。戰場排隊視窗的申請、取消、入場 |
| `job_paths_case.py` | 自己啟動多個暫用的 `ro_server`。照 `job_paths.json` 走完轉職路線，拍下每個 NPC 和每頁對話，給轉職指南用 |

### 技能與物品

| 腳本 | 驗證的功能 |
| --- | --- |
| `skill_case.py` | 單一技能從快捷鍵、施放、伺服器回應到特效和音效的每一步 |
| `cooldown_case.py` | 快捷列的冷卻扇形：技能冷卻、施放後延遲、物品延遲 |
| `item_use_case.py` | 使用藥水等物品時播放正確的特效。rAthena 和 `ro_server` 都能跑 |
| `no_gemstone_case.py` | 測試用 NPC「No Gemstone」讓施法不消耗魔力礦石，重新登入後仍有效 |
| `clientfix_case.py` | 換地圖後的陷阱、超出距離的地面技能和指定目標技能、PvP 游標與攻擊、卡普拉傳送後關閉對話 |
| `clientfix3_case.py` | 影狼的火符咒、拳聖的感應地點、靈魂連結的狀態特效、連鎖閃電、反叛者的彈藥技能 |
| `clientfix4_case.py` | 武器精煉、修理武器、露天商店的視窗有沒有打開，以及幾個技能的特效 |

### 兩個玩家的互動

| 腳本 | 驗證的功能 |
| --- | --- |
| `two_account_case.py` | 交易（開著數量框時物品被換掉、取消交易）和組隊小視窗的 HP。也能對 `ro_server` 跑 |
| `m43_flows_case.py` | 登入、商店、卡普拉、組隊、交易、擺攤，記錄每一步的封包，用來比較 rAthena 和 `ro_server` |
| `m43_social_case.py` | 公會、聊天室、好友、收購商店、商店搜尋、公會倉庫的步驟，由 `m43_flows_case.py --steps` 載入，不能單獨執行 |
| `net_layer_case.py` | 產生的封包編解碼在線上可用：登入、走路、聊天、離開隊伍的確認框、右鍵選單、查看裝備 |

### 截圖與共用工具

| 腳本 | 用途 |
| --- | --- |
| `readme_shots_case.py` | 重拍 `docs/images/` 的 README 圖片。會建立暫用的 `ro_server` 資料庫和角色，`--publish` 才寫進 `docs/images/` |
| `manual_shots_case.py` | 使用手冊的截圖，包含 client 的登入畫面、各視窗和 `ro_studio`。其他腳本也用它的資料備份函式 |
| `adapter_check.py` | 離線檢查 `ro_client_mcp.py`：工具清單、錯誤輸入、等待事件、`observe` 模式、錯誤權杖、重新連線 |
| `test_backend.py` | 測試資料的備份與還原，支援 rAthena 的 MariaDB 和 `ro_server` 的 PostgreSQL（環境變數 `RO_TEST_BACKEND`），不能單獨執行 |

預設帳號、角色和額外參數列在 [257 §8.2](../../../docs/2-dev/25-programs/257-data-generators-design.md) 的表格。

## 怎麼使用與修改

- 共同參數：`--client`（`ro_client` 執行檔）、`--cwd`（有 `assets/` 的資料夾，通常是 repo 根目錄）、`--out`（截圖和報告）、`--user`、`--password`、`--char-name`、`--char-id`。沒有預設值的要自己給。
- 只用專門的測試帳號，不要拿平常玩的角色。會改角色資料的腳本在開始前存一份，結束後還原。
- 多數腳本寫死了測試帳號、角色和地點，資料庫沒有這些角色時要先建立，或用參數指定。
- 新增一支情境時，沿用 `ro_client_mcp.py` 的 `ControlClient` 和 `test_backend.py` 的備份還原，完成後在 257 §8.2 的表格加一列。
- `test_backend.py` 的自我測試：`python tools/testing/test_test_backend.py --offline`。

## 相關文件

- [107 用 MCP 操作 client 與 server](../../../docs/1-guide/107-mcp.md)
- [214 控制介面與 MCP](../../../docs/2-dev/21-client/214-mcp-control.md)
