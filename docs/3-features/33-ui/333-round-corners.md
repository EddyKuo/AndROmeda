# 333 視窗圓角（2026-12-08）

使用者要求 client 的視窗和原版 RO 一樣有圓角。分支 `feature/round-corners`。

## 1. 原版的角是什麼形狀

原版視窗的標題列和底列是貼圖拼出來的，角落用洋紅色（透明色）切掉。從 twRO 的 `data.grf` 解出 `data/texture/유저인터페이스/basic_interface/` 底下的四張圖，逐像素看洋紅色的位置：

| 貼圖 | 尺寸 | 角落 |
| --- | --- | --- |
| `titlebar_left.bmp` | 12×17 | 第 0 列左邊 2 個、第 1 列左邊 1 個透明 |
| `titlebar_right.bmp` | 12×17 | 同上，右邊 |
| `btnbar_left.bmp` | 21×21 | 最後一列左邊 2 個、倒數第 2 列左邊 1 個透明 |
| `btnbar_right.bmp` | 21×21 | 同上，右邊 |

所以原版的角是切掉 3 個像素的小斜角，不是大圓弧。roBrowserLegacy 的 CSS 也是同樣大小：標題列 `border-radius: 3px 3px 0 0` 出現 56 次，底列 `0 0 3px 3px` 出現 17 次（`upstream/roBrowserLegacy/src/UI/Components/**/*.css`）。

## 2. 做法

- **視窗本體**：`ui::frame` 畫的框如果剛好是整張圖的外圈（`x == 0`、`y == 0`、寬高等於圖的寬高），就同時把四個角照上表切掉，邊框線沿著斜邊畫（`ro_client/src/ui/ui.cpp` 的 `cut_corner`、`round_corners`，切的大小是 `ui::corner_cut = 2`）。每個視窗原本就用這種方式畫外框，所以不用一個一個改，GameWindows 的面板、背包、聊天框、快捷列、小地圖、對話泡泡、關閉鈕都會切角。畫在視窗裡面的框（格子、按鈕、輸入框）不切；小於 7×7 的圖也不切。
- **介面縮放**：高解析副本用像素中心換回邏輯座標判斷，中心座標相加小於 2.5 的透明、小於 3.5 的畫邊框，所以 150% 時角的形狀不變。
- **霓虹外框**：原本每個角是一個點，改成兩個點，分別落在斜邊兩端（離角 `window_chrome::corner_cut` 像素），法線偏向相鄰的邊。光帶因此沿著斜角繞過去，不會在切掉的角外面留下方角（`ro_client/src/ui/window_chrome.cpp`）。

## 3. 驗證

- 單元測試 `ro_round_corners_test`：四個角切掉和畫邊框的像素位置；邊框中段不變；畫在視窗裡的框不切；太小的圖不切；150% 副本的角；霓虹線在斜邊兩側都有頂點。`ro_window_alpha_test` 原本檢查右下角像素不透明，現在那一格被切掉，改成檢查邊框中段。
- 全部 81 項 ctest 通過；`--list-modules --check`、`--list-handlers --check` 都通過。
- 實測：skilltest1，`tools/mcp/scenarios/window_alpha_case.py`（開背包、能力值、裝備、技能、設定），4 項全過。截圖 `<tmp>/round_corners/4_100.png`，角落放大圖 `<tmp>/round_corners/corners_zoom.png`：視窗四角都切成斜角，霓虹光帶跟著繞。

- 登入前的畫面（2026-12-08）：控制介面要進遊戲後才啟動，所以改用 client 自己的登入腳本 `--login-script` 的 `shot:FILE`（`ro_client/src/login/login_screen.cpp` 的 `run_script`）。用 skilltest4 跑 `--online --server-list-test --login-script "…shot:…"`，拍了登入、選伺服器、選角、建立角色四個畫面，建立角色按取消離開，沒有建角。PIN 畫面沒在伺服器開啟，改用離線的 `--pincode-ui-test 12345:1 --screenshot …` 拍。截圖和四角放大圖在 `<tmp>/login_corners/`（`*_corners.png`）。每個面板四角都切成斜角，霓虹光帶也跟著繞過去，不用改程式。

## 4. 還沒做的

目前沒有。
