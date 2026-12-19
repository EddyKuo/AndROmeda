# 332 視窗半透明

分支 `feature/window-alpha`，2026-12-08。使用者要求所有視窗都改成半透明。

## 1. 做法

所有視窗都在 CPU 上組成一張 RGBA 圖，再交給 `MapRenderer::draw_overlay` 畫出來（`ro_client/src/ui/ui.hpp` 開頭的說明）。幾乎每個視窗都用 `ui::canvas()` 開圖，所以透明度統一在 `ro_client/src/ui/ui.cpp` 這裡處理：

| 畫什麼 | 透明度 |
| --- | --- |
| `canvas()` 的底色，`fill()` 畫的格子、按鈕、標題列、選取列、空的量條 | alpha 乘上「視窗不透明度」 |
| 文字、圖示、角色圖（`blit()`） | 不變，維持不透明 |
| `frame()` 外框、`bar()` 已填滿的部分（HP、SP、經驗） | 不變，維持不透明 |
| 不是用 `canvas()` 開的圖，例如頭上的詠唱條 | 不變 |

`canvas()` 會把當下的不透明度記在圖上（`ro::TextureDetail::opacity`，`ro_core/include/ro/texture.hpp`）。設定改了之後，`ui::stale()` 會把這些圖當成過期，各視窗下一次畫的時候就會重畫，跟改介面縮放時的處理方式一樣（`ui::Panel::width()` 在圖過期時回傳 0）。

## 2. 設定

- 設定視窗（Alt+O）「畫面」下面新增「視窗不透明度」，點一下依序切換 100%、90%、80%、70%、60%、50%。預設 70%。100% 就是改之前的樣子：底色本來是 alpha 235，約 92%。
- 存在偏好設定的 `Client.windowOpacity`（`ro_client/src/app/preferences.cpp`），不在選項裡的值會改回預設。開視窗前就先讀，登入畫面也會套用（`ro_client/src/app/client_run.cpp`）。
- 啟動參數 `--window-opacity 10..100` 優先於偏好設定，測試時可以用來固定外觀。

## 3. 驗證

- `ro_window_alpha_test`（`ro_client/tests/window_alpha_test.cpp`）：切換順序、上下限、底色與填色的 alpha、外框和量條數值維持不透明、`blit` 的文字維持不透明、改設定後過期、非視窗的圖不受影響。
- `ro_dpi_scale_test` 比對的是填色範圍，用的是精確顏色，所以在測試開頭固定成 100%。
- ctest 65/65，`--list-modules --check` 與 `--list-handlers --check` 都通過。
- 實測：`tools/mcp/scenarios/window_alpha_case.py`，帳號 skilltest1，在 prontera 打開背包、能力值、裝備、技能、設定，4 項全過。每一步都量了視窗範圍內的平均像素變化：
  - 70% → 100%：各視窗變化 18.9–35.8。
  - 60% → 50%：各視窗變化 8.7–15.2，代表每次點按鈕所有視窗都重畫了。
  - 點回 70%：basic_info 是 0.0，跟第一張完全一樣；其他視窗 0.9–3.2，是背景地圖上的人物和動畫在動。
  - 截圖看得到地圖從底色透出來，文字、技能圖示、角色和外框都很清楚。

## 4. 已知的取捨

- 視窗疊在一起時，後面視窗的文字也會透出來；不透明度越低越明顯，例如 50% 時設定視窗後面的技能視窗看得到。需要看清楚的時候，可以調回 90% 或 100%。
- 登入、選角畫面也用同一套函式，所以也會套用同一個不透明度。這次只實測了遊戲內的畫面。
