# dpi-scale 交接：高 DPI 螢幕的視窗、介面與字型縮放

分支 `feature/ro-client-dpi-scale`。起因是使用者的主螢幕 3840×2160、Windows 顯示縮放 150%（AppliedDPI 144），原本的 1280×800 視窗和裡面的字都太小。這一輪讓 `ro_client` 依 DPI 把視窗、所有介面元件和字型一起放大。字會用放大後的點數重新產生字形，不是把點陣圖拉大。

## 1. 做法

### 1.1 SDL 3 在 Windows 的座標

- 用的 SDL 版本是 3.4.22：`ro_client/CMakeLists.txt` 的 `FetchContent_Declare(SDL3 ... GIT_TAG release-3.4.22)`，原始碼在 `build/_deps/sdl3-src`，`include/SDL3/SDL_version.h` 是 `3.4.22`。
- SDL 3 預設就把程序宣告成 per-monitor DPI aware v2：`sdl3-src/src/video/windows/SDL_windowsvideo.c` 的 `WIN_InitDPIAwareness` 在沒設 `SDL_WINDOWS_DPI_AWARENESS` hint 時呼叫 `WIN_DeclareDPIAwarePerMonitorV2`（`SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)`）。所以不需要另外加 manifest 或 hint。
- `sdl3-src/docs/README-highdpi.md` 的表格說明：在 Windows 上，`SDL_GetWindowSize()` 和 `SDL_GetWindowSizeInPixels()` 都是實際像素，`SDL_GetWindowPixelDensity()` 是 1.0，`SDL_GetDisplayContentScale()`／`SDL_GetWindowDisplayScale()` 才是縮放比（200% → 2.0）。「Ignoring this scale factor results in graphics appearing tiny」，這正是原本的狀況：程式忽略了縮放，畫面就變小。
- 建立視窗時加上 `SDL_WINDOW_HIGH_PIXEL_DENSITY`（README-highdpi.md 的 Solution 段建議這樣做）。這個旗標在 Windows 上沒有作用，在 macOS／Wayland 上會拿到 Retina 解析度。滑鼠座標換算有乘上 `SDL_GetWindowPixelDensity`，所以兩種平台都對（推論：macOS 沒實測）。
- 視窗被拖到不同 DPI 的螢幕時，SDL 收到 `WM_DPICHANGED`。可縮放的視窗會照 Windows 建議的大小重設（`SDL_windowsevents.c` `case WM_DPICHANGED`：`SDL_WINDOW_RESIZABLE` 時用 `suggestedRect`），所以邏輯大小不變。程式每一格都呼叫 `ui_scale::update(window)` 重讀 `SDL_GetWindowDisplayScale`（變了就會有 `SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED`，`SDL_events.h`），所以換螢幕或改 Windows 縮放都會在下一格生效。

### 1.2 邏輯像素與實際像素

全部介面的排版仍然用「邏輯像素」（原本 1280×800 設計的單位），程式碼裡寫死的座標、尺寸一個都沒改。縮放比 `s = ui_scale::current()`：

| 項目 | 單位 | 位置 |
| --- | --- | --- |
| 3D 場景、`glViewport`、後製（`post_process.begin`）、畫面效果（`screen_effects.draw`）、截圖 | 實際像素 `pixel_w`×`pixel_h` | `ro_client/src/app/main.cpp` 主迴圈 |
| 介面排版、`draw_overlay` 的位置、世界座標投影到畫面（名字、血條）、攝影機 picking | 邏輯像素 `width = pixel_w / s` | 同上，`width`／`height` 從這裡起是邏輯值 |
| 滑鼠事件（移動、按鍵、滾輪） | 收到時換成邏輯像素 | `ui_scale::to_logical`，在 `main.cpp` 和 `login_screen.cpp` 兩個 `SDL_PollEvent` 迴圈的第一行 |

- 3D 畫面用實際像素畫，畫質會變清楚，不是放大後變糊。攝影機只看長寬比，所以視野和原本一樣。
- `--ui-test` 自己推的滑鼠事件（`windowID` 是 0）本來就是邏輯座標，`to_logical` 不會再換一次。所以測試腳本的座標和縮放無關。
- roBrowserLegacy 的做法一樣：`src/Renderer/Renderer.js` `resize()` 用 CSS 像素當 `Mouse.screen` 和排版大小，canvas 和 `gl.viewport` 則乘上 `window.devicePixelRatio`；名字字型 `src/Renderer/Entity/EntityDisplay.js` 用 `12 * dpr`，傷害數字 `src/Renderer/Effects/Damage.js` 的 canvas 也乘 `dpr`。

### 1.3 清楚的字：每張介面圖多一份放大版

介面原本是在 CPU 上把每個視窗畫成一張 RGBA 圖，再用 `MapRenderer::draw_overlay` 貼上去（`ro_client/src/ui/ui.hpp` 開頭的說明）。如果直接把這張圖放大 1.5 倍，字一定會糊。所以這次的做法是：

- `ro::TextureImage` 加一個欄位 `detail`（`ro_core/include/ro/texture.hpp` 的 `TextureDetail`：`scale`、`width`、`height`、`pixels`），存同一張圖放大 `scale` 倍的版本。縮放 100% 時是空的，行為和以前完全相同。
- 文字：`TextRenderer::render`（`ro_client/src/render/text.cpp`）除了原本的點數，還會用「點數 × s」再用 stb_truetype 點陣化一次，放進 `detail`。外框寬度 175% 起變 2 px，留白跟著放大，讓字的位置和 100% 的圖對齊。
- 繪圖函式（`ro_client/src/ui/ui.cpp`）：`fill`、`frame`、`blit`、`bar`、`text_*`、`window`、`tooltip` 在圖有 `detail` 時，會用同樣的位置乘上 s 再畫一次。`blit` 的來源如果有同倍率的 `detail`（文字），就直接貼那一份；沒有的話（物品圖示、精靈圖）就把來源放大後貼上：整數倍用最近點，其他倍率用 premultiplied 雙線性。1～2 px 的線（框線）在放大版裡保持同一個粗細（`ui::detail_span`）。
- 新增的輔助函式：`ui::canvas`（建立空白圖，100% 以外會一起建 `detail`）、`ui::add_detail`（從已畫好的圖產生放大版，給逐像素畫的圖用）、`ui::blit_part`（裁切貼上，也裁 `detail`）、`ui::shade`（變暗）、`ui::fade`（淡出）、`ui::stale`。原本直接 `pixels.assign` 的介面圖都改成 `ui::canvas`：聊天框、快捷列、背包、BasicInfo 選單、HUD、斷線橫幅、partials 的 canvas、小地圖。直接改像素的地方也改用輔助函式：技能視窗的變暗圖示（`shade`）、登入欄位過長時的裁切（`blit_part`）、物品說明捲動（`partials_ui.cpp` `blit_rows`）、world_info 的 `tint`／`blit_scaled`、地名橫幅的漸層帶與淡出。
- 貼到畫面：`MapRenderer::draw_overlay`（`ro_client/src/render/map_renderer.cpp`）和登入畫面的 `ScreenOverlay::draw`（`login_screen.cpp`）收到的是邏輯座標。圖有同倍率的 `detail` 時，就上傳 `detail`，四邊對齊實際像素，一個 texel 對一個螢幕像素；沒有 `detail` 的圖（地上的血條、精靈、過場圖）用 `GL_LINEAR` 放大，不會出現大小不一的方塊。
- 小地圖的放大版直接從原始地圖圖片縮放到 `side × s`（`minimap.cpp`），不是把 128 px 的圖再放大。

### 1.4 縮放比改變時重畫

各視窗會快取畫好的圖（例如 `if (drawn_ == version && image_.image.width) return image_;`）。縮放比改變後，`ui::stale(image)` 就會成立，代表 `detail` 的倍率和現在的不一樣：

- `ui::Panel::width()`／`height()` 在 stale 時回傳 0。大多數視窗的「已畫好」判斷都會檢查 `panel.width()`，所以下一格就會重畫。
- 沒用 Panel 的快取（聊天框、裝備、好友、公會、快捷列、公告、NPC 對話、隊伍、HUD、商店、技能、狀態、背包）在判斷式裡加了 `&& !ui::stale(image_.image)`。
- `main.cpp` 在縮放比改變時清掉名字圖快取 `name_images`。

## 2. 設定與命令列

- 遊戲內設定（Alt+O）的「畫面」段多了一列 **介面縮放**，按一下依序切換 `自動（150%）` → 100% → 125% → 150% → 175% → 200% → 自動（`ui_scale::choices`、`ui_scale::next`）。自動就是依 Windows 的顯示縮放（`SDL_GetWindowDisplayScale`，取到 0.05，最小 100%）。
- 手動改縮放時，視窗會跟著調整大小，讓邏輯大小保持不變；超出螢幕工作區就縮小，維持長寬比。視窗最大化或全螢幕時不調整（`ui_scale::apply_setting`）。
- 存進 preferences 的 `Client.uiScale`：0 是自動，或 100／125／150／175／200，其他值當成自動（`preferences.cpp` `read_ui_scale`）。視窗在讀完整個設定檔之前就要開，所以 `main.cpp` 會在開視窗前先讀這一個值。
- 命令列 `--ui-scale auto|1.5|150|150%`：可以寫倍率（≤ 4 當倍率）或百分比，範圍 50%～400%（`ui_scale::parse`）。有給時優先於設定檔，也不會寫回去（和 `--aura` 等參數同一套規則，`GivenFlags`）。`--no-prefs` 時完全不讀也不寫設定檔。
- 視窗初始大小：1280×800 × 縮放比，依主螢幕的 `SDL_GetDisplayContentScale` 計算，並放進 `SDL_GetDisplayUsableBounds` 的範圍（再留約 40 邏輯 px 給標題列，這個數字是推論）。150% 時是 1920×1200。視窗建立後如果它所在螢幕的縮放不同，會再調整一次並置中（`ui_scale::create_window`）。
- 遊戲游標（`SDL_CreateColorCursor`）：設定 `SDL_HINT_MOUSE_DPI_SCALE_CURSORS=1`（`SDL_hints.h`，SDL 3.4 起，目前只有 Windows 實作），讓 SDL 依螢幕縮放放大游標。游標跟的是螢幕縮放，不是手動選的介面縮放。

## 3. 新檔與改動

- 新檔：`ro_client/src/ui/ui_scale.hpp`、`ui_scale.cpp`（設定、換算、建立視窗、滑鼠座標），`ro_client/tests/dpi_scale_test.cpp`（ctest `ro_dpi_scale_test`）。
- `ro_core/include/ro/texture.hpp`：`TextureDetail` 與 `TextureImage::detail`。
- `main.cpp` 的接點：`--ui-scale` 參數與 usage、開視窗前讀設定、`ui_scale::create_window`、主迴圈的 `pixel_w`／`pixel_h` 與邏輯 `width`／`height`、`to_logical`、設定套用時呼叫 `apply_setting`、兩處視窗大小改成邏輯值（`misc.screen_w`、還原視窗位置）。

## 4. 測試

### 4.1 ctest

`ro_dpi_scale_test` 驗證：`--ui-scale` 解析、設定循環、自動縮放取值；1280×800 在 150% 是 1920×1200，在 1920×1080 的螢幕上會縮小並維持長寬比；滑鼠事件換算（`windowID` 0 的事件不換、像素密度 2 時也正確）；`fill`／`frame`／`blit` 在放大版的位置；縮放比改變後 `stale` 成立；文字放大版的尺寸約 1.5 倍（13 px「Prontera 普隆德拉」從 85×18 變成 128×26），而且有貼進視窗的放大版；`Client.uiScale` 讀寫和 `--ui-scale` 優先。全部 28 個 ctest 通過（2026-12-06）。

### 4.2 實機（2026-12-06，3840×2160、Windows 150%）

- 離線 `--map prontera --cell 156,191`：`--ui-scale 1` 截圖 1280×800，`--ui-scale 1.5` 和 `--ui-scale auto` 都是 1920×1200，HUD 的字清楚，3D 畫面用 1920×1200 畫。FPS 和 1x 一樣（垂直同步上限）。
- 線上（tester3，只登入看畫面，沒有移動）：
  - `--ui-scale 1.5`：BasicInfo、選單按鈕、小地圖、聊天框、快捷列、設定視窗的位置比例都和 1x 截圖相同，字清楚。`--ui-test "click option 16"`（介面縮放按鈕）命中，切到 175% 後視窗自動變成 2240×1400，所有視窗用 1.75 倍重畫。
  - `--ui-scale auto`：判定為 150%（設定列顯示「自動（150%）」）。背包、技能、狀態、設定視窗一起開著截圖，位置與 1x 相同；`click option 9`（地面陰影）在 1x 和 auto 下都命中，按鈕從「開」變「關」。
  - 登入畫面（`--login-script "until:login;click:user;type:abc;shot:..."`）、選角畫面（`--char-select`）在 1.5 倍下面板置中，輸入框的字清楚。
- 測後 DB：`char` 150002 為 class 5、base_level 10、base_exp 142、prontera 156,183、hp 118、sp 40、zeny 0、online 0；`sc_data` 只有 518；物品 909×5、501×3；技能 4 筆合計 25 級；hotkey 0 筆；`login.group_id` 0。和測試前的查詢完全相同（任務說明寫的是 154,191、sp 37，但測試前實際查到的就是 156,183、sp 40，這次沒有改動）。

## 5. 沒做到或沒測到

- 真實滑鼠的換算只有 ctest 和程式碼保證；實機測試用的是 `--ui-test` 推的事件（已經是邏輯座標）。實際用滑鼠在 150% 下點選，建議使用者手動確認一次。
- 沒有第二台不同 DPI 的螢幕，所以「拖到另一個螢幕」與「執行中改 Windows 縮放」沒實測。這部分依靠每格呼叫 `ui_scale::update` 和 SDL 的 `WM_DPICHANGED` 處理（§1.1）。
- macOS／Wayland（像素密度大於 1）沒有實測。
- 沒有 `detail` 的圖只能平滑放大，例如物品與技能圖示、精靈、NPC 過場圖、地上的血條。這些本來就是點陣圖，不影響字的清晰度。
- 縮放改變後，透過 Panel 或已加 `stale` 檢查的視窗會重畫。其他自己快取圖片、但沒有檢查的地方（例如地名橫幅，只顯示 6 秒），在下次內容改變前會先用平滑放大顯示。
- 遊戲游標跟著螢幕縮放，不跟手動選的介面縮放（§2）。

## 文字垂直位置修正（2026-12-06）

使用者回報介面上的字都有點偏上。量測結果顯示偏差和縮放無關：1 倍與 1.5 倍下，「Base Lv 1」標籤都在第 38～44 列（換算成邏輯像素），旁邊的條則在第 41～48 列；選單按鈕（第 131～148 列）的字上方只留 2 像素、下方留 5 像素。

原因：`ro_client/src/render/text.cpp` 的 `raster()` 為外框在文字圖上下各留 `pad`（100% 時 2 像素），`origin_y` 卻設成整張圖的高度 `h`。`ui::text_at`／`text_left`／`text_right`（`ro_client/src/ui/ui.cpp`）用 `bottom - origin_y` 定位，所以每段字都被往上推了 `pad` 像素。

修法：`origin_y = h - pad`，底邊改成行框的底，不含外框空白。放大版（`detail`）的 pad 是 `round(2 × 縮放)`，和邏輯座標一致，不用另外調整。修正後按鈕的字上方 4 像素、下方 3 像素，標籤在第 40～46 列，和條對齊；聊天框分頁的字原本貼著上緣，現在置中。頭上名字等所有用 `TextRenderer::render` 的文字都一起下移 2 像素。

## 用真實滑鼠訊息驗證的嘗試（2026-12-06）

- 這台機器的主螢幕是 3840×2160、DPI 144（Windows 縮放 150%）。`--ui-scale` 為自動時，視窗客戶區是 1920×1200 實際像素，介面座標是 1280×800（用 `GetClientRect`、`GetDpiForWindow` 量到的）。
- 試著用 `PostMessage` 對視窗送 `WM_MOUSEMOVE`／`WM_LBUTTONDOWN`／`WM_LBUTTONUP`，點基本資訊框的按鈕。150% 和 100% 縮放的結果都一樣，log 只有 `ui: press map`，點擊都落在地圖上，沒有點到按鈕。100% 時按鈕的位置已用截圖確認過，所以問題出在這個測試方法：SDL 沒有照 PostMessage 給的座標處理按鍵。這次的結果不能用來判斷 150% 縮放對不對。
- 推論：SDL 的按鍵事件用的是游標的實際位置，不是訊息裡的座標，所以不移動真的游標就測不準。真的移動游標會干擾使用者的桌面，所以沒做。150% 縮放下的實際點擊仍要請使用者手動確認。
- 送出的點擊讓 tester4 走到 (172, 186)，已用 `restore.sql` 還原，前後的 dump 相同。

## 使用者確認（2026-12-06）

使用者在 3840×2160、Windows 縮放 150% 的螢幕上手動操作後回報：「150% 下按按鈕走路也都正常」。150% 縮放下用滑鼠點按鈕已經由使用者確認沒有問題，上一節自動測試沒測出結果的部分，以這次手動確認為準。
