# cursor 交接：遊戲游標（cursors.spr／cursors.act）

分支 `feature/ro-client-cursor`。使用者回報 client 指著不能走的格子時沒有「不能走」的游標。原因是 `ro_client` 一直用系統箭頭（之前 entity-fx 只用 `SDL_CreateColorCursor` 換成 action 0 的第一格靜態圖，而且沒加上 layer 位移）。這一輪照 roBrowserLegacy `src/UI/CursorManager.js` 移植了整套遊戲游標：讀 GRF 的 `data/sprite/cursors.spr`／`cursors.act`，依情境切換動作、播放動畫、算熱點。系統游標在視窗內隱藏，遊戲游標畫在所有東西上面，登入畫面和選角畫面也一樣。

下面的 roBrowserLegacy 路徑都相對於 `upstream/roBrowserLegacy/src/`。

## 1. roBrowserLegacy 的做法

### 1.1 動作表與每個動作的資料

`UI/CursorManager.js:94-105` 的 `Cursor.ACTION`：

| 名稱 | 號碼 | `ActionInformations`（`UI/CursorManager.js:317-323`）drawX, drawY, startX, startY, delayMult |
| --- | --- | --- |
| DEFAULT | 0 | 1, 19, 0, 0, 2.0（第 317 行） |
| TALK | 1 | 20, 40, 20, 20, 1.0（第 318 行） |
| CLICK | 2 | 沒有，用 DEFAULT 那列 |
| LOCK | 3 | 沒有，用 DEFAULT 那列 |
| ROTATE | 4 | 18, 26, 10, 0, 1.0（第 320 行） |
| ATTACK | 5 | 沒有，用 DEFAULT 那列 |
| WARP | 7 | 10, 32, 0, 0, 1.0（第 319 行） |
| PICK | 9 | 20, 40, 15, 15, 1.0（第 321 行） |
| TARGET | 10 | 20, 50, 20, 28, 0.5（第 322 行） |
| NOWALK | 13 | 13, 25, 14, 6, 1.0（第 323 行） |

- 沒有列在表裡的動作，用的是 `ActionInformations[_type] || ActionInformations[Cursor.ACTION.DEFAULT]`（第 230 行 `render`、第 500 行 `preCompiledAnimations`）。
- 任務說明提到的 `SKILL_TARGET_*` 在 roBrowserLegacy 裡沒有這些名字，技能選目標只用 `TARGET`（10），見 §1.3。
- twRO 的 `cursors.act`（`assets/twro/data0.grf`）實測是 ACT 0x205、14 個 action。各 action 的格數與 ACT delay（interval × 25）如下：0：11 格、50 ms；1：9 格、100 ms；2：3 格；3：21 格；4、5、6、8：1 格；7：10 格、50 ms；9：3 格；10、11：20 格；12：2 格；13：22 格（2–13 都是 100 ms，7 除外）。這是用暫存腳本直接解析檔頭得到的，不是 roBrowser 的資料。

### 1.2 畫法、熱點、動畫

- 讀檔：`Cursor.init` 讀 `data/sprite/cursors.spr`、`data/sprite/cursors.act`（`UI/CursorManager.js:143`），在 `Engine/GameEngine.js:99` 啟動時呼叫。
- 預先畫好：`preCompiledAnimations`（`UI/CursorManager.js:483` 起）每一格都畫在 50×50 的 canvas 上（第 489 行 `canvas.width = 50`），先 `SpriteRenderer.bind2DContext(ctx, info.drawX, info.drawY)`（第 506 行），再畫該格所有 layer。
- layer 位置：`Renderer/SpriteRenderer.js:359-360` 的 `RenderCanvas2D`：`_x = _pos[0] + offset[0]`、`_y = _pos[1] + offset[1] - 0.5 * 35`，第 383 行 `translate(_x | 0, _y | 0)`，第 386 行以 layer 中心畫圖（`-_size[0] >> 1`）。offset 是 layer 的 ACT 位置（`Renderer/Entity/EntityRender.js:1146-1147`）。JS 的 `| 0` 是往 0 截斷，不是 floor。
- 熱點：游標 div 放在滑鼠位置，再 `translate(-startX px, -startY px)`（`UI/CursorManager.js:302`），div 大小 50×50、`overflow: hidden`（第 334 行），所以超出 canvas 的部分會被裁掉。
- 動畫：`Cursor.render`（第 217-305 行）：`delay = action.delay * info.delayMult`（第 233 行），`frame = floor((tick - _tick) / delay)`，`norepeat` 時停在最後一格，否則循環（第 239 行）。ACT 的 delay 是 `readFloat() * 25`（`Loaders/Action.js:60`）。動作不存在時用 `_action.actions[DEFAULT]`（第 231 行）。
- `setType(type, norepeat, animation)`（第 171-187 行）：`Cursor.freeze` 為真時什麼都不做（第 172 行）；有給 `animation` 就停在那一格（`_play = false`），否則從 0 開始播。
- 什麼時候畫：場景在跑時由 `Renderer/Renderer.js:431` 每格呼叫 `Cursor.render`；場景停止（登入、伺服器列表）時 `setSceneDriven(false)`（`Renderer/Renderer.js:487`）改用自己的 `renderLoop`（`UI/CursorManager.js:473`），所以登入畫面也有遊戲游標。
- 開關：`Preferences/Graphics.js:27` `cursor: true`；關掉時隱藏 div（`UI/CursorManager.js:218-224`）。開著時 `.custom-cursor * { cursor: none!important; }`（第 331 行）把系統游標藏起來。

### 1.3 呼叫 `Cursor.setType` 的地方

| 情境 | roBrowserLegacy | 設定 |
| --- | --- | --- |
| 指著魔物、`TYPE_UNIT`、`NPC_ABR`、`NPC_BIONIC` | `Controls/EntityControl.js:78-82` | ATTACK |
| 指著玩家（含生命體、傭兵、元素） | `Controls/EntityControl.js:61-75` | 按 Shift（或 `/noshift`）且不是自己 → ATTACK；否則 `canAttackEntity()` ? ATTACK : DEFAULT |
| 指著寵物 | `Controls/EntityControl.js:55-59` | 沒在轉鏡頭時 DEFAULT |
| 指著 NPC | `Controls/EntityControl.js:84-90` | NpcBox 沒開時 `TALK`，norepeat |
| 指著傳點（job 45 → `TYPE_WARP`，`Renderer/Entity/Entity.js:288`） | `Controls/EntityControl.js:92-94` | WARP |
| 指著地上物品 | `Controls/EntityControl.js:96-98` | PICK，停在第 0 格 |
| 離開單位 | `Controls/EntityControl.js:132-138` | 轉鏡頭中 ROTATE，否則 DEFAULT |
| 按下物品 | `Controls/EntityControl.js:160` | PICK，停在第 2 格 |
| 按下 NPC（開始對話） | `Controls/EntityControl.js:208-209` | DEFAULT |
| 右鍵按在地圖上（轉鏡頭） | `Controls/MapControl.js:200-201` | ROTATE |
| 右鍵放開 | `Controls/MapControl.js:94`、`248-249` | DEFAULT |
| 地面可走／不能走（PACKETVER ≥ 20200101） | `Renderer/MapRenderer.js:365-372` | 目前是 NOWALK 且可走 → DEFAULT；目前是 DEFAULT 且不能走 → NOWALK |
| 換地圖 | `Renderer/MapRenderer.js:176`、`299` | DEFAULT |
| 開始選技能目標 | `UI/Components/SkillTargetSelection/SkillTargetSelection.js:212-213` | TARGET，然後 `freeze = true` |
| 結束選技能目標 | `SkillTargetSelection.js:159-161` | `freeze = false`，DEFAULT |
| 滑鼠進入介面視窗（mouseMode STOP） | `UI/GUI/MouseMode.js:139-149` | DEFAULT，`setOverEntity(null)` |
| 指著可點的元素（按鈕、輸入框、連結、捲軸…） | `UI/CursorManager.js:408-431`、`UI/GUI/MouseMode.js:66-91` | 記下原本的動作，改成 CLICK；離開時恢復 |
| 在可點元素上按下／放開 | `UI/CursorManager.js:434-458`、`UI/GUI/MouseMode.js:101-130` | 按下：CLICK 停在第 1 格；放開：還在元素上就維持 CLICK，否則恢復 |
| 被標成 `.denied` 的可點元素 | `UI/GUI/MouseMode.js:63-64` | NOWALK |
| 聊天框分頁、物品說明的移動資訊 | `UI/Components/ChatBox/ChatBox.js:209`、`510`；`UI/Components/ItemInfo/ItemInfo.js:305`、`315`、`867` | DEFAULT／CLICK |

- **LOCK（3）不是游標狀態。** roBrowserLegacy 沒有任何地方 `setType(LOCK)`。它是鎖定目標時掛在目標頭上的箭頭（`Controls/EntityControl.js:286-293`：`attachments.add({ spr: 'data/sprite/cursors.spr', frame: Cursor.ACTION.LOCK, ... })`）。twRO 的 action 3 第 0 格 layer 在 (0, -80)，畫在 50×50 的游標框裡會完全被裁掉。
- 吸附（magnetism）：`UI/CursorManager.js:252-283` 會把游標吸到魔物或物品中心，但只在 `Preferences.snap`／`itemsnap` 打開時才生效，兩者預設都是 `false`（`Preferences/Controls.js:21-22`）。

## 2. 本專案的實作

### 2.1 新檔

- `ro_client/src/ui/game_cursor.hpp`、`game_cursor.cpp`
  - `Type`（ACTION 表）、`info()`／`has_info()`（ActionInformations，`game_cursor.cpp:20-37`）。
  - `layer_centre()`（`game_cursor.cpp:39`）：`(drawX + x)`、`(drawY + y - 17.5)` 往 0 截斷。`canvas_origin()`／`canvas_origin_pixels()`（第 48、53 行）：游標框左上角 = 滑鼠 − (startX, startY)，乘上介面縮放後四捨五入到實際像素（和 `MapRenderer::draw_overlay` 一樣）。
  - `State`（第 59-84 行）：`setType`、`freeze`、`render` 的換格公式。
  - `Controller`（第 86-224 行）：把 §1.3 的呼叫做成「每格比較前後狀態」：換地圖、選技能目標開始／結束、右鍵轉鏡頭開始／結束、進入視窗、可點元素 hover、單位 over／out（同一個單位且 Shift 沒變就不動，照 `Renderer/EntityManager.js:257-277` `setOverEntity`）、DEFAULT↔NOWALK。左鍵按下／放開另外處理（`left_down`／`left_up`）。
  - `Frames`（第 226-307 行）：用 `ro::rasterize` 把每格畫成 50×50 的圖，原點設成 (startX, startY)，畫的時候對準滑鼠就是熱點。ACT 沒有的動作退回 DEFAULT。
  - `probe`（第 309-344 行）：介面視窗畫的時候順便記下「滑鼠底下有沒有不透明的視窗像素」，最後畫的（最上層）決定是否可點。
  - `Runtime`（第 346-398 行）：載入、隱藏／顯示系統游標（`SDL_HideCursor`／`SDL_ShowCursor`）、進出視窗、按鍵。
- `ro_client/src/ui/game_cursor_ui.cpp`：判斷 `ui::Panel` 視窗的可點區（`Panel::hot_at`，即 `Panel::button`／`field`／`area` 登記的區塊）。
- `ro_client/tests/game_cursor_test.cpp`：ctest `ro_game_cursor_test`。

### 2.2 既有檔案的接點

- `ro_client/src/app/main.cpp`
  - 第 4146-4157 行：開視窗前先讀偏好設定的 `Graphics.cursor`，給登入／選角畫面用。
  - 第 4524 行：`game_cursor::Runtime cursor_rt` 取代原本的 `SDL_Cursor* game_cursor`。
  - 第 5999-6002 行：套用 GraphicsOption 時，原本建立靜態彩色游標的程式改成 `cursor_rt.enabled = g.cursor; cursor_rt.apply(&files);`。
  - 第 7005 行：事件迴圈第一行把事件交給 `cursor_rt.event`。
  - 第 10084 行、第 10626 行：開始收集介面視窗（小地圖之前；離線時沒有那段，就在 HUD 前開始）。名字、血條、看板在這之前畫，不算介面。
  - 第 10723-10768 行：每格最後組 `Scene`（介面、滑鼠底下最近的單位、NPC 對話是否開著、右鍵轉鏡頭、技能或同伴選目標、Shift、地面格子能不能走），更新後把游標畫在最上層（FPS 之後、`--ui-test` 截圖之前）。
  - 第 10790、10816、10840 行：`--ui-test` 的 `hover npc|item`、`hover` 只移動滑鼠、`cursor N`。
- `ro_client/src/render/map_renderer.cpp:456`：`draw_overlay` 呼叫 `probe::note`。
- `ro_client/src/ui/ui_panel.hpp:29-56`：`Panel::image()` 記下最後交出圖片的 panel（`last_image_panel`／`last_image`），讓 `game_cursor_ui.cpp` 在那張圖畫出來的當下查它的按鈕。
- `ro_client/src/login/login_screen.cpp`：第 513 行 `cursor_`；第 1522、1532 行載入與事件；第 1660 行起在每格最後畫游標，指著最上層面板的可用控制項時是 CLICK（和點擊判斷同一套 `Panel::at`）；第 1427-1436 行 `--login-script` 新增 `move:X,Y`、`hover:ID`。
- `ro_client/src/ui/game_windows.cpp`：第 676 行 `move X Y`、第 774-786 行 `hover ...`、第 787 行 `cursor N`；`game_windows.hpp` 的 `TestStep` 加 `hover` 與 `Kind::cursor`。
- `ro_client/CMakeLists.txt`：加入新檔與 `ro_game_cursor_test`。

### 2.3 單位種類怎麼對應

`main.cpp` 的 `hits`（每格畫單位時建立的可點範圍）挑滑鼠底下最近的一個，和左鍵點擊用的規則一樣：

- `item` → Over::item（PICK）
- `player` → Over::player；是自己時 `self = true`（Shift 也不會變 ATTACK）
- `npc` → `look.job == 45` 時 Over::warp（`Renderer/Entity/Entity.js:288`），否則 Over::npc
- 其他（活著的魔物）→ Over::monster（ATTACK）
- 自己的寵物（`own_pet_hit`）→ Over::pet

### 2.4 本專案的決定（roBrowser 沒有對應，或做不到完全一樣）

- **介面縮放**：roBrowser 是 CSS 像素，沒有另外的 DPI 處理。這裡游標的大小和熱點都用邏輯像素算，畫的時候和其他介面一樣乘上 `ui_scale::current()`，所以 150% 時游標是 75×75 實際像素。放大用**平滑（GL_LINEAR）**：沒有 `detail` 的圖交給 `MapRenderer::draw_overlay`／登入畫面的 `ScreenOverlay::draw` 時本來就是這樣（`docs/archive/ro-client-features/dpi-scale.md` §1.3）。選平滑是因為 125%、150%、175% 這種非整數倍，用最近鄰會出現大小不一的像素塊。代價是 200% 時邊緣略軟。1x 時用最近鄰，和原圖一樣。
- **以前的 `SDL_HINT_MOUSE_DPI_SCALE_CURSORS`**（`ui_scale.cpp:103-105`）只影響系統游標，現在遊戲游標自己畫，跟著「介面縮放」，不是螢幕縮放。
- **可點元素（CLICK）**：只有 `ui::Panel` 做的視窗（設定、圖形設定、任務、寵物等）和登入／選角畫面知道按鈕在哪裡。背包、聊天框、快捷列、技能、狀態、BasicInfo 這些自己畫的視窗只能判斷「在視窗上」，所以是 DEFAULT，不會變 CLICK。`.denied` → NOWALK 也沒有對應。
- **進入視窗與按鈕的先後**：DOM 裡 `mouseover` 先於 `mouseenter`，roBrowser 直接從地圖移到按鈕上時，可能被 `MouseMode.js` 的 `setType(DEFAULT)` 蓋掉 CLICK。這裡先處理「進入視窗」再處理「按鈕」，所以一定是 CLICK（推論：roBrowser 的實際順序沒有實機確認）。
- **canAttackEntity**：本 client 還沒有 PvP／攻城判斷，玩家一律當成不能攻擊（DEFAULT），只有 Shift 時才是 ATTACK。
- **吸附**：`snap`、`itemsnap` 預設都關，本 client 沒有這兩個設定，所以沒做。
- **滑鼠離開視窗**：`SDL_EVENT_WINDOW_MOUSE_LEAVE` 時不畫遊戲游標，視窗外本來就是系統游標；`SDL_HideCursor` 只影響滑鼠在本視窗上的時候。視窗失焦但滑鼠還在視窗上時照樣畫（和瀏覽器分頁失焦時 roBrowser 的 div 游標一樣）。`--ui-test`／`--walk-test` 推的移動事件沒有 windowID，這種「測試滑鼠」不會被真正滑鼠的離開事件關掉，直到真的滑鼠再移進視窗。
- **延遲一格**：遊戲游標跟著畫面更新，比硬體游標慢一格（vsync 60 Hz 約 16 ms）。roBrowser 的 div 游標也是在 render 裡更新位置與圖。

## 3. 測試選項

- `--ui-test` 新增：
  - `move X Y`：滑鼠移到視窗邏輯座標（不點擊），游標畫在那裡。
  - `hover npc|item|monster|player [NAME]|cell DX DY`：和 `target` 一樣找位置，但只移動滑鼠（需要 `--online`）。`npc`、`item` 是這次新增的目標種類（最近的一個）。
  - `cursor N`：直接把游標設成 `Cursor.ACTION` 的 N，用來截各動作的圖。下一次情境改變（移動到別的單位、地面可走性改變）就會被改掉。
- `--login-script` 新增 `move:X,Y`、`hover:控制項ID`。

## 4. 實測

### 4.1 ctest

`ro_game_cursor_test` 檢查：ACTION 號碼、ActionInformations 各列與沒有列的動作退回 DEFAULT；layer 中心（含負數往 0 截斷：-72.5 → -72）；熱點換算（TARGET 在 (100, 200) → 框左上角 (80, 172)；NOWALK 在 125% → 實際像素 (108, 243)；TARGET 在 150% → (120, 258)）；換格（DEFAULT 每格 100 ms、11 格循環；TALK norepeat 停在最後一格；TARGET delayMult 0.5；PICK 停在指定格；freeze）；用假的 SPR／ACT 建框，確認 50×50、圖放在 drawX／drawY、原點是 startX／startY、少了的動作退回 DEFAULT；`Controller` 的整串情境（地面、魔物、NPC 與對話、物品按下、傳點、玩家與 Shift、自己、轉鏡頭、技能目標凍結、視窗與按鈕的 CLICK 按下／恢復、換地圖）；probe 的不透明像素判斷。

建置與 ctest（2026-12-06）：`cmake --build ... --config Release` 無錯誤；`ctest --test-dir build -C Release`：`100% tests passed, 0 tests failed out of 30`。

### 4.2 實機（2026-12-06，主螢幕 Windows 150%，視窗 1920×1200）

截圖存在 `<tmp>/cursor/`（暫存，沒有進 repo）。

離線：

- `--map prontera --cell 156,191`：`move 640 400`（人物腳邊的石板路）是 DEFAULT 箭頭，綠色格子選框同時出現；`move 300 200`（花圃邊）是 NOWALK（紅圈斜線），沒有格子選框。`--ui-scale 1` 同一位置截圖是 1280×800，游標的邏輯大小相同。
- `--map prt_fild08 --cell 170,370`：草地兩處是 DEFAULT；左上 HUD 文字上是 DEFAULT（後面的牆是不能走的格子，但在介面上不切 NOWALK）。`cursor 10/5/1/9/7/4/2/3` 依序截到 TARGET（圈＋箭頭，靠上邊時上半被視窗邊裁掉）、ATTACK（劍）、TALK（對話泡泡）、PICK（手）、WARP（門）、ROTATE（左右箭頭）、CLICK（手指）、LOCK（框內空白，見 §1.3）。
- 離線沒有單位（`hits` 只在線上建立），所以魔物的 ATTACK 只用 `cursor 5` 看圖，切換邏輯由 ctest 驗證。依規定沒有在 prontera 或線上叫魔物。

線上（tester4，Tester4，prontera 160,191，只登入看畫面，沒有移動、沒有點地面、沒有叫魔物）：

- `hover npc`：最近的 NPC 上是 TALK 泡泡。
- `hover cell 0 2`：落在自己身上，DEFAULT（自己算玩家，可走地面），有格子選框。
- `move 300 200`：花圃，NOWALK。
- `open option` 後 `move 647 357`（「地面陰影」按鈕）：CLICK 手指；`move 507 533`（同一視窗的文字列）：DEFAULT；`move 80 53`（BasicInfo，非 Panel 視窗）：DEFAULT。
- 登入畫面（`--online` 不給帳號，`--login-script "until:login;hover:login;...;move:300,200;..."`）：「登入」按鈕上是 CLICK，背景上是 DEFAULT。
- 選角畫面（`--char-select`，`move:924,616`）：「開始遊戲」按鈕上是 CLICK，`move:100,700` 背景上是 DEFAULT。沒有選角進入遊戲。

測後 DB（全部和測試前的查詢相同）：`char` 150003：class 0、base_level 1、job_level 1、base_exp 0、job_exp 0、zeny 0、hp 42、sp 11、prontera 160,191、online 0；`login.group_id`（2000003）0；inventory、skill、hotkey、sc_data 都是 0 筆。

## 5. 沒做到或沒測到

- 魔物（ATTACK）、地上物品（PICK）、傳點（WARP）、技能選目標（TARGET）、右鍵轉鏡頭（ROTATE）在線上沒實際指過：prontera 160,191 附近沒有魔物或物品，依規定不叫魔物、不移動角色。切換邏輯只有 ctest，圖只用 `cursor N` 看過。
- 背包、聊天框、快捷列、技能、狀態、BasicInfo 等非 Panel 視窗沒有逐個按鈕的 CLICK；PIN 鍵盤也一樣。
- `.denied` 按鈕的 NOWALK、吸附（snap／itemsnap）、PvP 的 `canAttackEntity` 沒做。
- 鎖定目標時頭上的 LOCK 箭頭（`EntityControl.js:286-293` attachment）不屬於游標，這一輪沒做。
- 真正用滑鼠移出／移入視窗、切換焦點的行為只有程式碼保證（測試用的是 `--ui-test` 推的事件），建議使用者手動確認一次。
