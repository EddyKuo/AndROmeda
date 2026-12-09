# ui-finish：視窗疊放順序、其他視窗的 CLICK 游標、鎖定箭頭

> 2026-12-06，分支 `feature/ro-client-ui-finish`，起點 `4738355`。

這一輪補上之前文件記為「沒做」的三件 client 端功能，另外更新 bugfix.md §7 的一行：

| § | 項目 | 原本的記錄 |
| --- | --- | --- |
| 1 | 跨視窗組「點到就拉到最上層」，以及放開滑鼠、右鍵、滾輪的順序 | [bugfix.md](bugfix.md) §2「點到的視窗要不要拉到最上層」「沒有涵蓋的部分」、§7 第 2 點 |
| 2 | 非 Panel 視窗的按鈕顯示 CLICK 游標 | [cursor.md](cursor.md) §2.4、§5 第 2 點 |
| 3 | 鎖定目標時頭上的 LOCK 箭頭 | [cursor.md](cursor.md) §1.3、§5 第 4 點 |
| 4 | bugfix.md §7：`ZC_CONFIG` type 1／5 已補、郵件退件不必做 | [bugfix.md](bugfix.md) §7 第 1 點 |

下面的 roBrowserLegacy 路徑都相對於 `upstream/roBrowserLegacy/src/`。

## 1. 跨視窗組的疊放順序

### 1.1 roBrowserLegacy 怎麼做

- 每個元件只有一個 z-index。任務說明提到的 `UIComponent.js` 在目前這版已經不存在，對應的是 `UI/GUIComponent.js`（第 567 行註解寫明它和舊的 `UIComponent.focus()` 相容）。
- 按下滑鼠就拉到最上面：`UI/GUI/MouseMode.js` `setupMouseMode`（第 174-188 行）在 `mousedown` 時呼叫 `component.focus()`。`mousedown` 不分左右鍵。
- `GUIComponent.focus()`（`UI/GUIComponent.js:284-320`）：把其他元件的 z-index 重新壓緊（拿掉空號），其他元件的先後不變，自己放到最上面。`needFocus = false` 的元件不參與，例如 `Announce.js:31`、`ItemObtain.js:35`、`CashShopIcon.js:59`、`MiniMapCommon.js:56`。
- 開啟時也拉到最上面：`append()` 最後呼叫 `this.focus()`（`UI/GUIComponent.js:207`）。
- 滑鼠事件交給誰，是瀏覽器依 z-index 判斷：點擊、放開、拖放，都交給滑鼠底下最上層的元素。
- 滾輪：`Controls/MapControl.js:70` 只在 `Renderer.canvas` 上聽 `wheel`。視窗是蓋在 canvas 上的 DOM 元素，滑鼠停在任何視窗上，滾輪事件都到不了 canvas，所以不會縮放鏡頭，即使那個視窗不能捲動也一樣。
- 右鍵：`MapControl.js` 的 `onMouseDown`（第 104-111 行）在 `!Mouse.intersect` 時直接 return。滑鼠進入 `mouseMode` 為 STOP 的視窗時，`Mouse.intersect` 會設成 false（`MouseMode.js:139-149`），所以在視窗上按右鍵不會轉鏡頭，也不會對地圖上的單位開選單。
- NPC 插圖（cutin）的 z-index 是 40（`Engine/MapEngine/NPC.js` `onCutin`，`img.style.zIndex = 40`），比一般視窗的起始值 50 低（`GUIComponent.js` `focus` 以 50 為底）。

### 1.2 這個 client 原本的情況

[bugfix.md](bugfix.md) §2 已經讓「點擊交給最上層」在同一組內成立，但組和組之間的順序是固定的：`ClientApp` 自己的 26 個視窗（`window_layers.hpp`）一律畫在下面，`GameWindows` 自己的面板（任務、寵物、設定等）和 8 個視窗模組一律畫在上面。也就是說，背包永遠蓋不過任務視窗或 Esc 選單，點了也一樣。

### 1.3 做法（最小改法）

`render_windows.cpp` 那 450 行繪製程式不搬動，改成「照原本順序畫，但先記下來，最後依疊放順序一次畫出」：

- **一份疊放順序**：新檔 `ro_client/src/ui/window_stack.hpp/.cpp` 的 `ui_stack::WindowStack`，由下到上列出所有視窗組的 key：
  - `ClientApp` 的 26 個視窗各一個 key（名稱同 `layer_name()`，例如 `inventory`、`equip`）；
  - `GameWindows` 自己的面板合成一組 `game_windows`；
  - 每個有 `draw` 的模組各一組（`world_info`、`graphics`、`mail_refine`、`equip_misc`、`shop_enchant`、`shops_inv`、`social`、`partials`）。
  
  初始順序就是原本的繪製順序（`ClientApp::init_window_stack`，`ro_client/src/app/client_stack.cpp`）。`raise(key)` 照 `GUIComponent.focus()` 的做法：其他 key 的先後不變，這個 key 移到最上面。
- **繪製**：`ui_stack::LayerRecorder`。`render_windows.cpp` 在小地圖之後呼叫 `recorder().begin()`（第 88 行），每個視窗畫之前呼叫 `tag_layer(MainLayer::xxx)`，說明接下來的圖屬於哪個視窗。`GameWindows::draw` 自己標 `game_windows` 和各模組名稱（`game_windows.cpp`）。這段期間 `MapRenderer::draw_overlay` 不直接畫，而是把圖複製一份交給 recorder（`map_renderer.cpp:457`）。最後 `flush()`（`render_windows.cpp:596`）依序畫出 `#under`、疊放順序由下到上的每一組、`#over`。
  - `#under`（所有視窗下面）：商城／輪盤按鈕與地圖名稱（`draw_under`，`needFocus = false`）、頭上的詠唱條與進度條、NPC 插圖（z-index 40）。
  - `#over`（所有視窗上面）：技能與背包的滑鼠提示、拖曳中的物品／技能圖示、選目標提示。背包和技能的提示改成只在該視窗是滑鼠底下最上層時才顯示，避免被蓋住的格子還跳出提示。
  - 小地圖仍然在 `begin()` 之前直接畫，維持在所有視窗下面（`MiniMapCommon.js` `needFocus = false`）。
- **開啟就拉到最上層**：`flush()` 時，這一幀有畫、上一幀沒畫的 key 會依畫出的先後拉到最上面（對應 `append()` → `focus()`）。`GameWindows::raise()`（面板被點到或開啟時）也會把 `game_windows` 這組拉上來。
- **點擊判斷**：`ClientApp::top_window_at(x, y)`（`client_stack.cpp`）從疊放順序最上面往下找第一個包含該點的 key。`ClientApp` 的視窗用原本的 `layer_contains()`；BasicInfo 的選單按鈕（`basic_menu`）算在 `basic_info` 裡，跟著 BasicInfo 一起上下；`GameWindows` 的組用新的 `GameWindows::layer_contains()`（`game_windows_stack.cpp`），其中 `shop_enchant` 不含商城按鈕（按鈕在 `#under`）。
- **左右鍵按下**（`client_events.cpp:195` 起）：先算 `top_window_at`，左鍵或右鍵都把它拉到最上面（`MouseMode.js` 的 `mousedown` 不分按鍵），再照原本的流程分派：
  - `GameWindows::mouse_down`（`game_windows.cpp:239`）透過 `top_window` 回呼知道最上層是誰。如果是 `ClientApp` 的視窗就不接手（例外是 BasicInfo 的選單按鈕），但仍用畫面外的座標通知每個模組「點在別處」，保留原本的副作用（`ContextMenu.js` 點別處關閉選單、密語框失去游標）。如果是自己的組，就依疊放順序由上往下問 `game_windows` 和各模組。商城按鈕只在滑鼠底下沒有任何視窗時才接手。
  - `ClientApp` 自己的區塊沿用 bugfix §2 的 `top == MainLayer::xxx`，`top_layer_at()`（`client_layers.cpp`）改成依疊放順序找。
- **組內順序**：沒有改。`GameWindows` 的面板仍由 `order_` 排序，各模組內部仍由自己的 `order_`／`raise()` 排序。

### 1.4 bugfix §2「沒有涵蓋的部分」

| 情況 | 改法 | 依據 |
| --- | --- | --- |
| 放開左鍵（拖放） | `client_events.cpp:765` 起先算 `released_top`。快捷列、交易、裝備、手推車、倉庫、背包（含分頁）各自多一個條件：放開的位置最上層就是它。`game_windows.bag_drop` 只在最上層是 `GameWindows` 的組或沒有視窗時呼叫。丟到地上的判斷多了「任何視窗都不算地上」，包括 `GameWindows` 的視窗（原本只檢查 7 個 `ClientApp` 視窗）。 | 瀏覽器把 drop 交給最上層元素 |
| 右鍵 | 快捷列清除格子、隊伍選單、技能說明、背包物品說明：只有該視窗是最上層時才處理。`social.right_down` 只在最上層是 `GameWindows` 的組或沒有視窗時呼叫。對地圖上的玩家／寵物開選單、Alt＋右鍵指揮生命體、按住右鍵轉鏡頭：滑鼠底下有任何視窗時都不做。取消選目標（右鍵）不受影響。 | `MapControl.js` `onMouseDown` 的 `!Mouse.intersect` |
| 滾輪停在不會捲動的視窗 | `GameWindows::wheel`（`game_windows.cpp:368`）只在最上層是自己的組時處理，並依疊放順序問。`ClientApp` 的捲動區塊照舊，但滑鼠底下有任何視窗時就不縮放鏡頭。 | `MapControl.js:70` 只在 canvas 上聽 `wheel` |

### 1.5 `--list-modules` 與模組順序表

`module_order()` 的各階段清單和 `ro_client/tests/modules_expected.txt` 都沒有改，`--list-modules --check` 照樣通過。疊放順序是執行時的狀態，不是固定清單。清單裡的 `draw` 順序現在是「還沒有任何視窗被點過時」的初始順序；`mouse_down`、`wheel`、`contains` 仍是 `draw` 的反向（bugfix §2 的檢查），`GameWindows::layers_top_first()` 在疊放順序還沒建立時（例如測試）退回這份 `mouse_down` 順序。

## 2. 非 Panel 視窗的 CLICK 游標

### 2.1 規則

照 [cursor.md](cursor.md) §1.3：`MouseMode.js` 的 `CLICKABLE_SELECTOR`（第 38-54 行）是 `a`、`button`、`ui-button`、`input`、`label`、`select`、`textarea`、`.checkbox`、`.item-link`、`.draggable`、捲軸。物品格與技能列的圖示只有 `draggable="true"` 屬性，沒有 `draggable` class（例如 `Inventory/InventoryCommon.js:785`、`ShortCut/ShortCut.js:628`），標題列和清單文字也不在其中，所以這些地方維持 DEFAULT。

### 2.2 做法

- `ClientApp::layer_clickable(layer, x, y)`（`client_stack.cpp`）：用各視窗既有的 `pick()`／`on_xxx()` 判斷滑鼠是否在按鈕、分頁或欄位上：

  | 視窗 | CLICK 的部分 | 對照 |
  | --- | --- | --- |
  | 背包、手推車、倉庫 | 分頁、擴充按鈕 | `Inventory/InventoryV3/InventoryV3.html` 的 `button.tab`、`button.extend` |
  | 聊天框 | 分頁、「+」、設定 | `ChatBox.js:209` |
  | 快捷列 | 關閉、展開 | `ShortCut/ShortCut.html` 的 `button.close`、`button.resize` |
  | 技能 | 「+」、切換檢視、分頁 | `SkillList/SkillListV2/SkillListV2.html` 的 `ui-button`、分頁 |
  | 能力值 | 可以按的「+」 | |
  | 裝備 | 卸下手推車等按鈕（`on_off_button`） | |
  | 商店 | 買、賣、確定、取消 | |
  | 數量輸入 | 確定、取消 | |
  | 交易 | Zeny、鎖定、確定交易、取消 | |
  | 公會 | 技能「+」 | |
  | NPC 對話 | 下一步／關閉、取消（選單項目是一般 `div`，維持 DEFAULT） | `NpcBox/NpcBox.html`、`NpcMenu/NpcMenu.html` |
  | 各種提議框、死亡通知、聊天室、攤販框 | 按鈕 | |
  | BasicInfo | 本體沒有按鈕；選單按鈕是 `basic_menu`（`ui::Panel`），原本就會顯示 CLICK | |
  | 隊伍、好友 | 沒有按鈕 | |

- 畫的時候 `tag_layer()` 把結果交給 recorder，flush 時 `game_cursor::probe::note(..., clickable)` 帶進去。原本「最後畫、滑鼠底下有不透明像素的圖說了算」的規則不變，所以被蓋住的按鈕不會顯示 CLICK。`ui::Panel` 的按鈕要在 panel 剛交出圖片時判斷（`game_cursor_ui.cpp` 比對 `ui::last_image`），所以改在 `draw_overlay` 收圖的當下問 `probe::clickable_now()`，結果存進記錄。
- PIN 鍵盤：`PincodePad::on_button()`（`pincode_pad.cpp`）判斷數字鍵、重設、確定、取消。登入畫面在鍵盤開著時用它決定 CLICK（`login_screen.cpp:1668`，`PincodeWindow/PincodeWindow.html` 的按鍵都是 `ui-button`）。

## 3. 鎖定箭頭（LOCK）

### 3.1 roBrowserLegacy

- 出現：`Controls/EntityControl.js` `onFocus`（第 286-293 行）對可攻擊的單位（魔物、`TYPE_UNIT`、`NPC_ABR`、`NPC_BIONIC`；玩家、元素、生命體要按 Shift 或可攻擊時）加一個 attachment：`{ uid: 'lockon', spr: 'data/sprite/cursors.spr', act: 'data/sprite/cursors.act', frame: Cursor.ACTION.LOCK, repeat: true, depth: 10.0 }`。`onFocus` 在左鍵按到單位時呼叫（`MapControl.js:146`），也在 `ZC_ATTACK_FAILURE_FOR_DISTANCE` 時呼叫（`Engine/MapEngine/Main.js:89`）。
- 消失：`onFocusEnd`（`EntityControl.js:365-387`）`attachments.remove('lockon')`。呼叫時機有三個：左鍵按到別的單位或地面（`MapControl.js:136-139`）、放開左鍵時（`MapControl.js:230-238`，但 `Preferences.Controls.noctrl` 預設為 true（`Preferences/Controls.js:19`），魔物、`NPC_ABR`、`NPC_BIONIC` 這時不會結束 focus），以及單位移除時（`Renderer/EntityManager.js:478-483`、`Entity.js:451` `clean()`）。
- 畫法：`Renderer/Entity/EntityAttachments.js` `renderAttachment`：有 `frame` 就不看方向（`direction = false`），用 action 3（`frame %= act.actions.length`）；`delay = attachment.delay || action.delay || 100`，`repeat` 時畫第 `floor((tick - startTick) / delay) % 格數` 格；位置 (0, 0)（`head` 為 false），每個 layer 經 `renderLayer` 畫在單位腳下加上 layer 位移（`EntityRender.js` `offset = layer.pos + pos`）；`depth 10` 加上 `zIndex 500`，在 shader 裡把深度往鏡頭拉（`SpriteRenderer.vs:90`），所以會畫在單位前面。
- twRO 的 `cursors.act` action 3 有 21 格，每格 100 ms，第 0 格的 layer 在 (0, -80)（[cursor.md](cursor.md) §1.1、§1.3）。

### 3.2 本專案的實作

- `ro_client/src/app/lock_on.hpp/.cpp` 的 `LockOnArrow`：讀 `data/sprite/cursors.spr`／`.act`，把 action 3 每一格的 layer 依 layer 位移光柵化成原點在腳下的圖；`delay = interval × 25`（`Action.js`）；`frame_at()` 照上面的公式；目標換了就從第 0 格重新開始（`attachments.add` 設 `startTick`）。
- 「focus 中的單位」對應 `Online::target()`：左鍵點魔物時設定（`Online::attack`），點地面、撿物品、單位消失時清除（`online.hpp`、`online_units.cpp:193`）。這和 noctrl 預設開啟時魔物維持 focus 的行為一致。這個 client 不會左鍵攻擊玩家（`client_events.cpp` 的 `if (hit.player && !any_aim) continue;`），所以只有魔物會出現箭頭。
- 畫：`render_world.cpp:234`，畫完目標單位的身體後呼叫 `ClientApp::draw_lock_on`（`client_stack.cpp`），用 `draw_billboard` 畫在腳下，縮放和單位一樣（`sprite_scale`）。深度往鏡頭拉 5 格（`set_depth_pull(5 * cell_size)`），讓箭頭蓋在單位和比它近的單位前面。拉多少是**推論**：roBrowser 的 depth 10 是 clip space 的位移，這裡的 depth pull 是世界單位，換算方式沒有查到。
- 新選項 `--lock-on-test`：離線時把箭頭畫在主角身上，用來看圖（`client_options.cpp`）。

## 4. bugfix.md §7 的更新

- `ZC_CONFIG` type 1（召喚）和 type 5（服裝）已經在 main 補上，由 `equip_misc` 處理，說明見 [config-types.md](config-types.md)。
- 郵件退件不必做：rathena `clif_parse_Mail_return`（`upstream/rathena/src/map/clif.cpp:16694-16703`）在 `PACKETVER_MAIN_NUM >= 20201104 || PACKETVER_RE_NUM >= 20211103 || PACKETVER_ZERO_NUM >= 20201118` 時讀出 `msgId` 後，註解寫「not supported for now」就直接 return。本專案的 PACKETVER 是 20260219 Main（`docs/project/version-matrix.md`），伺服器收到退件請求什麼都不做。
- [bugfix.md](bugfix.md) §7 只改了第 1 點那一行，並在同一行加上郵件退件的說明。

## 5. 新增的選項與測試指令

- `--lock-on-test`：見 §3.2。
- `--ui-test` 新增兩個步驟（`game_windows.cpp`）：
  - `wheel X Y DY`：在視窗邏輯座標送一次滾輪。
  - `rpoint X Y`：在視窗邏輯座標按一下右鍵（按下＋放開）。
- `--trace` 新增兩種輸出：`ui: press [right ]<最上層 key>|map`（左右鍵按下時的最上層）、`ui: wheel <key>|map`（滾輪沒被 `GameWindows` 接走時的最上層）。
- ctest `ro_ui_finish_test`（`ro_client/tests/ui_finish_test.cpp`）：
  - `WindowStack`：拉到最上層後其他 key 的先後不變；最上層再拉一次不變；不認識的 key；背包與郵件視窗重疊時，誰最後被點就給誰。
  - `LayerRecorder`：`#under`／疊放順序／`#over` 的繪製順序；`clickable` 來自 `tag()` 或 panel；被拉上來的背包最後畫；新出現的組拉到最上面，已經開著的不會再被拉；疊放順序裡沒有的 key 仍會畫。
  - 讀 `render_windows.cpp`：26 個視窗的 `xxx.image(` 都在 `begin()` 和 `flush()` 之間，而且前面最近的一個 `tag_layer(` 就是它自己。
  - `LockOnArrow`：換格公式、用假的 SPR／ACT 確認取的是 action 3、`interval × 25`、layer 位移、沒有目標時不畫、換目標從頭播、action 不夠時取餘數。

## 6. 實測結果

### 6.1 建置與 ctest

`cmake --build <worktree>/build --config Release` 沒有警告（建置記錄 grep `warning` 為 0）。`ctest --test-dir build -C Release`：`100% tests passed, 0 tests failed out of 35`（原本 34 個，多了 `ro_ui_finish_test`）。`--list-modules --check ro_client/tests/modules_expected.txt`：`OK 15 modules, 15 phases, 184 module claims, 4 shared IDs, 0 failures`；`--list-handlers --check`：`OK 179 handlers expected, 179 registered, 0 failures`。

### 6.2 線上（tester2，prontera 158,191，只登入、開視窗、點視窗，沒有點地面、沒有移動、沒有叫魔物）

這台機器的 dpi 縮放是 1.5，座標都用邏輯像素。截圖存在暫存資料夾 `<tmp>/ui-finish/`，沒有進 repo。

- **ClientApp 視窗與 GameWindows 面板**（`--inventory`；`open quest` 後把任務視窗從 (400, 132) 拖到 (200, 250)，讓它蓋住背包右半）：
  - 拖完：任務視窗在背包上面（`z1`）。
  - `point 50 300`（背包露出的左側）：trace 是 `ui: press inventory`、`ui: click inventory`，背包整個蓋到任務視窗上面（`z2`）。接著 `point 200 300`（兩者重疊處）也是 `ui: press inventory`。
  - `point 450 600`（任務視窗露出處）：`ui: press game_windows`，任務視窗又回到上面（`z3`）。
  - 同一段腳本用改動前的執行檔跑：點背包之後，任務視窗仍然蓋在背包上（`b1`、`b2` 兩張相同），trace 只有 `ui: click inventory`。
- **ClientApp 視窗與模組**（`key Escape` 開 Esc 選單（`equip_misc`），把背包從 (40, 183) 拖到 (380, 423) 蓋住選單左半）：背包在上（`m1`）→ `point 680 465`（選單標題列）：`ui: press equip_misc`，選單蓋到背包上（`m2`）→ `point 560 470`（重疊處）：`ui: press equip_misc` → `point 400 650`（背包露出處）：`ui: press inventory`，背包回到上面（`m3`）。
- **開啟就拉到最上層**：任務視窗開著時按兩次 Alt+E（關掉再打開背包），重新打開的背包畫在任務視窗上面（`r1`）。
- **滾輪**：背包在最上層時 `wheel 200 300 1`：`ui: wheel inventory`（背包捲動）；`wheel 450 600 1`（任務視窗）：被 `GameWindows` 接走，沒有 `ui: wheel` 輸出；BasicInfo 上連送 5 次 `wheel 80 53 1`：每次都是 `ui: wheel basic_info`，前後兩張截圖（`z4`、`z5`）只有右側一條 x 647–926 的區域不同（走動中的 NPC），鏡頭沒有縮放；地圖上 `wheel 900 650 ±1`：`ui: wheel map`。
- **右鍵**：`rpoint 200 300`（背包上）：`ui: press right inventory`，沒有轉鏡頭，也沒有開選單。
- **CLICK 游標**：背包「道具」分頁 (40, 207)、背包「擴充」(227, 439)、聊天框「一般」分頁 (24, 617)、技能視窗「技能樹」按鈕 (527, 432)、快捷列關閉鈕 (504, 750) 都是手指（CLICK）；背包空格 (120, 300)、能力值視窗的文字 (200, 300) 是 DEFAULT。改動前的執行檔在「道具」分頁上是 DEFAULT 箭頭（`bc1`）。
- 技能視窗右上角的「+」(532, 181) 是 DEFAULT，同時跳出「基本技能」的說明：tester2 沒有技能點，`SkillWindow::pick` 把那裡算成技能列（`row`），不是 `plus`，所以不算可點。

### 6.3 離線

`--map prontera --cell 156,191 --lock-on-test`，第 60、75、90 幀：主角頭上出現白色的向下箭頭（cursors.act action 3），各幀位置略有不同（動畫）；不加選項時沒有箭頭（`lock_compare.png`）。箭頭的 layer 在腳下往上 80 px，主角大約 80 px 高，所以箭頭疊在頭頂。

### 6.4 資料庫

測試前、後都查 `char` 150001：class 0、Lv 1/1、base_exp 0、job_exp 0、zeny 0、hp 42/42、sp 11、prontera 158,191、body_direction 0、online 0、pet_id 0、homun_id 0；`login.group_id` 0；inventory、skill、hotkey、sc_data 各 0 筆。整列 `select *` 前後逐欄比對，只有 `last_login` 不同。這次只有登入、開關視窗、點視窗，沒有改任何資料，不需要還原。

## 7. 沒做到、沒測到的部分

- **鎖定箭頭已線上實測**（verify-companions，Tester4 在 `prt_fild08`）：左鍵點 Poring 後箭頭出現在牠頭上，點地面取消、或目標被打死消失後，箭頭都跟著消失，見 [verify-companions.md](verify-companions.md) §4。深度往前拉 5 格仍是推論（§3.2）。
- **組內與組間的細節**：
  - 一個模組（例如 `world_info`）裡有好幾個視窗，整組一起上下。模組裡新開一個視窗時，如果這個模組本來就有東西在畫，整組不會因此被拉上來，要點一下才會。
  - `partials` 也包含公告、取得物品這類 `needFocus = false` 的元件，跟著 `partials` 這組一起上下，沒有固定在最上層或最下層。
  - 右鍵選單（`social`）在開啟時會出現，所以會被拉到最上層；但如果 `social` 本來就有東西在畫（例如隊伍成員小框），新開的選單不會因此被拉上來。
- **拖放沒有實測**：tester2 背包是空的，放開滑鼠的那些條件（§1.4）只有程式碼和 ctest 的順序測試，沒有實際拖物品。
- **右鍵轉鏡頭**：只確認 trace 和「沒有開選單」，`rpoint` 是立刻放開，看不出轉鏡頭與否；實際按住右鍵拖曳要使用者手動確認。
- **PIN 鍵盤的 CLICK**：本機伺服器 `pincode_enabled: no`（`server/conf/char_conf.txt:4`），登入時不會出現鍵盤；`--pincode-ui-test` 的測試畫面沒有遊戲游標。只有程式碼，沒有實測。
- **其他非 Panel 視窗**：商店、交易、數量輸入、NPC 對話、各種提議框、公會技能「+」的 CLICK 沒有實際開出來看過（需要 NPC 商店、交易對象或公會）。
- `.denied` 按鈕的 NOWALK、聊天框輸入欄的 CLICK 沒有做（聊天框沒有輸入欄的範圍可以判斷）。
- 沒有跑 `tools/testing/refactor_baseline.py`。改動會影響的畫面差異有兩個：商城／輪盤按鈕從 BasicInfo、聊天框、快捷列上面移到 `#under`（三者不重疊，預期沒有差異）；詠唱條與 NPC 插圖改到所有視窗下面。
