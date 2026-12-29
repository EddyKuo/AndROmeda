# ro_client/src/ui

視窗框架和常駐介面。每個視窗在 CPU 上畫成一張 RGBA 圖，再由 `MapRenderer::draw_overlay` 貼上；`ui::Panel` 畫按鈕時同時記下位置，點擊用同一份資料判斷。

![8 種視窗光框](../../../docs/images/window_glow.jpg)

## 內容

同一列寫 `*.*` 的是一對 `.hpp`／`.cpp`。

### 視窗框架

| 檔案 | 實作的功能 |
| --- | --- |
| `ui.hpp`、`ui.cpp` | 在 CPU 圖上畫底色、外框、切角、文字、長條、圖示和冷卻扇形；視窗不透明度的設定 |
| `ui_panel.*` | `ui::Panel`：有標題、按鈕、關閉鈕的視窗，畫的時候記下每顆按鈕的位置，點擊時查回來 |
| `ui_scale.*` | 高 DPI 螢幕的介面縮放：版面用邏輯像素排，依 Windows 縮放比例或設定值放大 |
| `window_chrome.*` | 每個視窗右上角的關閉鈕，以及八種霓虹光框（彩虹、呼吸、流星、雙色、閃爍、極光、火焰、輪播） |
| `scroll_bar.*` | 清單捲軸：滑塊大小與位置、拖曳、點軌道翻頁 |
| `text_colour.hpp` | 把 NPC 對話、物品說明裡太暗的字色提亮，在深色底上才看得清楚 |
| `window_context.hpp` | 視窗繪製時讀的共用資料：字型、連線狀態、背包、物品名稱與圖示 |
| `window_data.*` | 任務、寵物、生命體、傭兵和「選一個物品」視窗的封包與狀態 |

### 視窗前後順序

| 檔案 | 實作的功能 |
| --- | --- |
| `window_stack.*` | 全部視窗共用一個前後順序：點到或新開的視窗移到最上面，點擊、滾輪和繪製都照這個順序 |
| `window_layers.*` | `ClientApp` 自己那些視窗的預設繪製順序，以及重疊時由哪個收到點擊 |
| `game_windows.*` | `GameWindows`：持有任務、寵物、生命體、設定、表情等視窗和各功能模組的視窗，統一處理快捷鍵、指令、滑鼠 |
| `game_windows_stack.cpp` | 把 `GameWindows` 裡的每組視窗登記進共用的前後順序 |

### 常駐介面

| 檔案 | 實作的功能 |
| --- | --- |
| `chat_box.*` | 左下角聊天框和輸入列；讀 `msgstringtable.csv` 顯示系統訊息 |
| `chat_tabs.*` | 聊天分頁，以及每個分頁要顯示哪些種類的訊息 |
| `hotkey_bar.*` | 快捷列：四列、每列九格，F12 切換顯示列數 |
| `hotkeys.*` | 聊天輸入歷史（上下鍵）、聊天框高度（F10）、巨集視窗（Alt+M）、文字輸入焦點、截圖檔名 |
| `shortcut_window.*` | 自訂快捷鍵視窗：按下新組合就改，和別的功能重複時兩者對調 |
| `notice_window.*` | 畫面中央的提示框，例如死亡後回儲存點、隊伍邀請的接受與拒絕 |
| `game_cursor.*`、`game_cursor_ui.cpp` | 遊戲的動畫滑鼠游標：對話、點擊、攻擊、撿取、傳點、瞄準等圖案；後者判斷游標是不是停在按鈕上 |
| `ui_polish.hpp`、`ui_polish.cpp` | 快捷列拖放規則、標題列的快捷鍵提示、記住視窗位置與帳號、密語視窗的開啟規則、精煉動畫時間 |
| `ui_polish_ui.cpp` | 基本資訊框的功能按鈕列 |
| `ui_polish_windows.cpp` | `GameWindows` 的物品拖曳，以及視窗開關狀態的存取 |

### 小地圖

| 檔案 | 實作的功能 |
| --- | --- |
| `minimap.*` | 小地圖（Ctrl+Tab）：地圖圖片、主角、隊員和 NPC 標記；沒有圖片時用可走的格子畫 |
| `minimap_column.*` | 小地圖左邊的按鈕：商城、輪盤、GPS、指令、NPC 標記開關 |
| `minimap_marks.*` | 要標哪些東西（NPC、傳點、MVP、小 BOSS、隊員、導航目標等）、各用什麼顏色，滑鼠下是哪一個 |
| `minimap_npcs.*` | 讀 `map_npcs.tsv`，標出整張地圖的 NPC 和傳點，以及城鎮設施圖示 |
| `boss_radar.*` | `ro_server` 送的全圖 MVP 與 BOSS 標記；連 rAthena 時不會有 |

### NPC 對話

| 檔案 | 實作的功能 |
| --- | --- |
| `npc_dialog.*` | NPC 對話視窗：內文、下一頁、關閉、選單（長選單可捲動）、數字與文字輸入 |
| `menu_labels.hpp` | 選項畫出來時去掉「名稱（地圖代號）」的代號，同名的改成編號。外掛讀到的選項不變 |
| `npc_dialog_rules.hpp` | 每個步驟按 Esc 要做什麼，以及視窗關著時收到對話封包怎麼處理 |
| `npc_markup.*` | 解析 `^RRGGBB` 顏色碼、`<b>`、`<i>`、`<font>` 和導航、物品等連結標籤 |
| `npc_media.*` | NPC 腳本要求播放的背景音樂和音效（NPC 圖片在 `../net/online_npc.cpp`） |

## 從哪裡開始看

`ui.hpp` → `ui_panel.hpp` → `window_stack.hpp` → `game_windows.hpp`。輸入焦點的順序是：功能視窗的輸入框、聊天列、數量框、NPC 對話。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。具體的遊戲視窗放在 `../windows/`。
- 伺服器打開、等待回覆的視窗或選單，關閉時一定要送取消，否則伺服器會一直等。
- 相關 CTest：`ro_window_alpha_test`、`ro_round_corners_test`、`ro_window_chrome_test`、`ro_dpi_scale_test`、`ro_scroll_bar_test`、`ro_hotkeys_test`、`ro_ui_polish_test`、`ro_window_layers_test`、`ro_ui_finish_test`、`ro_game_cursor_test`、`ro_npc_markup_test`、`ro_npc_dialog_rules_test`、`ro_npc_menu_scroll_test`、`ro_minimap_marks_test`、`ro_minimap_npcs_test`、`ro_boss_radar_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(window|round_corners|dpi_scale|scroll_bar|hotkeys|ui_|game_cursor|npc_|minimap|boss_radar)"
```

## 相關文件

- [253 ro_client 設計 §4.8](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [331 視窗外框、關閉鈕](../../../docs/3-features/33-ui/331-window-chrome.md)
- [332 視窗半透明](../../../docs/3-features/33-ui/332-window-alpha.md)
- [334 捲軸拖曳](../../../docs/3-features/33-ui/334-scrollbar.md)
- [335 小地圖標記](../../../docs/3-features/33-ui/335-minimap-markers.md)
- [343 NPC 對話裡的標籤](../../../docs/3-features/34-text/343-npc-markup.md)
