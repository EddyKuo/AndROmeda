# ro_client/src/ui

視窗框架和常駐介面。每個視窗在 CPU 上畫成一張 RGBA 圖，再由 `MapRenderer::draw_overlay` 貼上；`ui::Panel` 畫按鈕時同時記下位置，點擊用同一份資料判斷。

## 內容

- 框架：`ui.hpp`／`.cpp`（繪圖輔助）、`ui_panel.*`、`ui_scale.*`（高 DPI 縮放）、`window_chrome.*`（外框、關閉鈕）、`window_context.hpp`、`text_colour.hpp`、`scroll_bar.*`。
- 前後順序：`window_stack.*`（所有視窗共用一個前後順序）、`window_layers.*`（`ClientApp` 自己的視窗的點擊順序）。
- 常駐介面：`chat_box.*`、`chat_tabs.*`、`hotkey_bar.*`、`hotkeys.*`、`shortcut_window.*`、`notice_window.*`、`game_cursor.*`、`game_cursor_ui.cpp`。
- 小地圖：`minimap.*`、`minimap_column.*`（小地圖左邊的按鈕列）、`minimap_marks.*`、`minimap_npcs.*`、`boss_radar.*`（`ro_server` 送的全圖 BOSS 標記）。
- NPC：`npc_dialog.*`、`npc_dialog_rules.hpp`（Esc 和對話中收到封包時怎麼處理）、`npc_markup.*`（`<b>`、`<i>`、`<font>`、連結標籤）、`npc_media.*`（NPC 要求的音樂和圖片）。
- 其他視窗的共用部分：`game_windows.*`、`game_windows_stack.cpp`、`window_data.*`、`ui_polish*.cpp`、`ui_polish.hpp`。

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
