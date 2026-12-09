# bugfix：重構期間記下、沒修的四個問題

> 2026-12-06，分支 `feature/ro-client-bugfix`，起點 `394d149`。

`main.cpp` 重構（[refactor.md](refactor.md)）的原則是行為完全不變，所以過程中發現的 bug 只記錄、不修。這一輪把其中四個修掉，每個各一個 commit：

| § | 問題 | commit | 原本的記錄 |
| --- | --- | --- | --- |
| 1 | `ZC_CONFIG`（0x02d9）type 2／3 到不了 `companions` | `daecb88` | refactor.md §10.7 第 1 點、§11.6 第 1 點 |
| 2 | 重疊視窗的點擊順序和繪製順序不一致 | `87c4e31` | refactor.md §7 第 1 點、§11.6 第 3 點 |
| 3 | 商城／輪盤按鈕要等滑鼠移動過才放對位置 | `85b1563` | refactor.md §10.7 第 2 點 |
| 4 | `extras` 的 `ZC_ACK_RANKING2` case 是死碼 | `b704d71` | refactor.md §11.6 第 2 點 |

建置沒有警告；`ctest` 34 個測試全部通過（原本 33 個，新增 `ro_window_layers_test`）。`--list-modules --check` 的結果是 `OK 15 modules, 15 phases, 184 module claims, 4 shared IDs, 0 failures`，`--list-handlers --check` 是 `OK 179 handlers expected, 179 registered, 0 failures`。

## 1. `ZC_CONFIG` type 2／3 到不了 `companions`

### 原因

`Online::handle_unclaimed()` 的 `claim` 順序裡，`equip_misc` 排在 `companions` 前面。`EquipMiscData::handle` 的 `case zc_config:` 只處理 type 0（裝備公開），但不管 type 是多少都 `return true`，所以寵物自動餵食（type 2）和生命體自動餵食（type 3）的封包永遠交不到 `CompanionData::handle`（`ro_client/src/windows/companion_data.cpp:159`）。

### 每個 type 該由誰處理（查證）

- roBrowserLegacy `onConfig`（`upstream/roBrowserLegacy/src/Engine/MapEngine.js:482-506`）依 `pkt.Config` 分派：0 是 `Equipment.setEquipConfig`，訊息 1358／1359；1 是召喚設定 `call_flag`，訊息 2978／2979；2 是 `PetInformations.setFeedConfig`，訊息 2579／2580；3 是 `HomunInformations.setFeedConfig`，訊息 3282／3283；5 是 `Equipment.setCostumeConfig`。每個 type 都會在聊天框印一行（5 除外）。
- rathena 的 type 定義在 `upstream/rathena/src/map/clif.hpp:720-726`（`CONFIG_OPEN_EQUIPMENT_WINDOW = 0`、`CONFIG_CALL`、`CONFIG_PET_AUTOFEED`、`CONFIG_HOMUNCULUS_AUTOFEED`、`CONFIG_DISABLE_SHOWCOSTUMES = 5`）。送出的地方：
  - 切換設定後回覆：`clif_parse_configuration`（`upstream/rathena/src/map/clif.cpp:17725-17764`）處理完 `CZ_CONFIG` 就用同一個 type 回 `clif_configuration`。
  - 進地圖時（`sd->state.changemap`，`upstream/rathena/src/map/clif.cpp:11014-11039`）：`clif_pet_autofeed_status(sd,false)`（type 2）、`CONFIG_CALL`（type 1）、生命體自動餵食（type 3）、PACKETVER 20230419 以後的 `CONFIG_DISABLE_SHOWCOSTUMES`（type 5）。
  - `clif_pet_autofeed_status`（`upstream/rathena/src/map/clif.cpp:8384-8404`）：`pet_autofeed_always` 開啟時，沒有寵物也會送 type 2、值 0。
  - 本機伺服器用 rathena 預設值：`pet_autofeed_always: yes`（`upstream/rathena/conf/battle/pet.conf:101`）、`homunculus_autofeed_always: yes`（`upstream/rathena/conf/battle/homunc.conf:71`）。所以 tester4 這種沒有寵物、沒有生命體的角色，每次登入也會收到 type 2、3（值都是 0）。這就是線上基準 trace 裡那 4 個 `[map] <- 0x02d9 (10)`。

### 修法

照 refactor.md §11.6 的建議：`EquipMiscData::handle` 的 `case zc_config:`（`ro_client/src/windows/equip_misc_data.cpp:133`）只在 type 是 `config_open_equipment` 時處理並 `return true`，其他 type `return false`，讓封包繼續往下交給 `companions`。這和 `world_info` 處理 `zc_ui_open` 的寫法一樣。`claim` 順序沒有動。

type 1（召喚）和 type 5（服裝）兩邊仍然都不處理，會走完 `claim` 清單沒人接手（`handle_unclaimed()` 不會輸出任何東西）。這部分沒有做，見 §5。

### 驗證

- **`--list-modules` 檢查**：`module_check.cpp` 第 4 項原本只把 `02d9 type=2` 照 `claim` 順序交出去。現在 type 0、2、3 各交一次，檢查檔（`ro_client/tests/modules_expected.txt`）的 `finding` 行改成：type 0 由 `equip_misc` 接手且 `show_equip` 變成開；type 2、3 由 `companions` 接手，`pet_autofeed`／`homun_autofeed` 有值；`CompanionData` 單獨處理 type 2 時也會接手。`shared 0x02d9 equip_misc companions` 這行保留，說明改成「equip_misc 只拿 type 0」。
- 探測（第 3 項）裡，`0x02d9` 現在對 `equip_misc` 和 `companions` 都是 `conditional`：全零封包的長度欄位填的是 2,048，所以 `u32(2)` 讀到的 type 是 0x800，兩邊都不接手。差別來自探測封包，和這次的修正無關。
- **線上實測（tester4，只登入）**：修正前後各登入一次，在第 4 秒截圖。修正前聊天框只有伺服器公告和「接受所有加入隊伍的邀請」；修正後多了兩行「寵物自動餵食：關」「生命體自動餵食：關」，也就是伺服器登入時送的 type 2、3（值 0）現在會交到 `companions`。截圖存在暫存資料夾（`bug1_chat.png`、`base_chat.png`），沒有進 repo。
- **沒有實測的部分**：沒有孵寵物、沒有切換自動餵食開關。tester4 的 `pet` 表、背包都是 0 筆，孵寵物要先放寵物蛋和孵化器進背包，還要改 `pet` 表和 `char.pet_id`。上面的登入實測已經證明伺服器送的 type 2、3 會走到 `companions`，所以這次沒有動資料庫。切換開關後伺服器回送的也是同一個封包（`clif_parse_configuration` 最後一行），走的路徑相同。

## 2. 重疊視窗的點擊順序

### 原因

視窗有兩層，兩層各自都有「點擊順序和繪製順序不一致」的問題：

1. **`ClientApp` 自己的視窗**：繪製順序寫在 `render_windows.cpp`，由下到上是 BasicInfo、聊天框、快捷列、能力值、技能、手推車、倉庫、背包、裝備、商店、數量輸入、聊天室、攤販框、收購框、交易邀請、交易、隊伍、公會、同盟框、公會邀請、好友、好友邀請、家族框、組隊邀請、死亡通知、NPC 對話。左鍵判斷寫在 `client_events.cpp`，是另一串手寫順序：聊天室 → … → 數量輸入 → 商店 → NPC → 手推車 → 倉庫 → 背包 → 聊天框 → 快捷列 → 裝備 → 技能 → 能力值 → BasicInfo。所以背包壓在手推車、倉庫上時，點到的是下面的手推車或倉庫；裝備視窗壓在背包上時，點到的是下面的背包。
2. **`GameWindows` 的模組**：`draw` 由下到上是 world_info → graphics → mail_refine → equip_misc → shop_enchant → shops_inv → social → partials，但 `mouse_down` 是 partials → social → mail_refine → shops_inv → equip_misc → shop_enchant → world_info → graphics。郵件或精煉視窗和市場、裝備切換、商城重疊時，點擊會給到畫在下面的郵件視窗。`wheel` 和 `contains` 也一樣。

### 先寫測試重現

- **模組層**：`--list-modules` 加一項檢查：`mouse_down`、`wheel`、`contains`、`bag_drop` 這幾個會做命中判斷的階段，必須等於 `draw` 反過來（只留該階段有的模組）。修正前執行的結果：

  ```
  FAIL contains is not the reverse of draw (top first): partials social shops_inv shop_enchant equip_misc mail_refine graphics world_info
  FAIL mouse_down is not the reverse of draw (top first): partials social shops_inv shop_enchant equip_misc mail_refine graphics world_info
  FAIL wheel is not the reverse of draw (top first): partials social shops_inv shop_enchant equip_misc mail_refine world_info
  ```

  `bag_drop`（partials → shop_enchant → equip_misc → mail_refine）原本就是反向，所以通過。
- **`ClientApp` 層（線上，tester4）**：`--inventory` 開背包（在 (0, 172)），`Alt+Q` 開裝備視窗（預設 (600, 140)，`equip_window.hpp:19`）。`--ui-test` 先把裝備視窗的標題列拖到 (50, 160)，讓它蓋住背包的標題列；再從 (100, 190) 拖到 (400, 500)。這個點在背包的標題列上，也在裝備視窗的內容區（不是標題列）上，裝備視窗畫在上面。
  - 修正前：背包被拖走，跑到裝備視窗下面露出一角。點擊穿過上層的裝備視窗，給了下面的背包。
  - 修正後：背包不動。trace 印出 `ui: click equip`，點在裝備內容區不會拖動任何視窗。
  - 指令（座標用邏輯像素；第一次用實體像素寫座標時點到了地圖，見 §5）：`--inventory --ui-test "move 1100 700;wait 4000;key Alt+Q;wait 500;drag 620 150 70 170;wait 500;shot A.bmp;drag 100 190 400 500;wait 500;shot B.bmp;quit"`。

### 修法

- **`ClientApp` 層**：新增 `ro_client/src/ui/window_layers.hpp/.cpp`，`main_layer_draw_order` 照 `render_windows.cpp` 的繪製順序列出 26 個視窗（`MainLayer`）；`top_layer()` 從最後一個（最上層）往回找第一個包含滑鼠位置的視窗。`ClientApp::layer_contains()`（`ro_client/src/app/client_layers.cpp`）對每個視窗用的判斷式，就是 `client_events.cpp` 原本那個區塊的條件，所以「最上層是哪個視窗」和「哪個區塊會執行」一定對得上。`handle_events()` 左鍵（`client_events.cpp:286`）和滾輪（`:162`）先算出 `top`，每個視窗區塊多加一個條件 `top == MainLayer::xxx`。聊天室和攤販的看板、地圖點擊，只有在 `top` 為空時才會執行（看板畫在視窗下面）。原本那串區塊沒有搬動，只在條件裡加判斷。`--trace` 時會印 `ui: click <視窗>`。
- **模組層**：`phase_names()`（`client_modules.cpp:796` 起）把 `contains`、`mouse_down`、`wheel` 改成 `draw` 的反向：partials → social → shops_inv → shop_enchant → equip_misc → mail_refine → graphics → world_info（`wheel` 沒有 graphics）。`modules_expected.txt` 的三行 `order` 跟著改。
- 兩層之間的順序本來就對：`GameWindows`（自己的面板和模組）畫在所有 `ClientApp` 視窗之後，左鍵也最先問它（`client_events.cpp` 的 `game_windows.mouse_down`）。`GameWindows` 裡面也一樣，模組畫在它自己的面板上面，模組也先問。商城／輪盤按鈕畫在最底層（`draw_under`），所以留在 `GameWindows::mouse_down` 的最後問，被 `ClientApp` 視窗蓋住時不算（`covered_by_main`）。

### 點到的視窗要不要拉到最上層

roBrowserLegacy 會：每個視窗在 `mousedown` 時呼叫 `component.focus()`（`upstream/roBrowserLegacy/src/UI/GUI/MouseMode.js:174-188`），`GUIComponent.focus()`（`upstream/roBrowserLegacy/src/UI/GUIComponent.js:278-320`）把其他視窗的 z-index 重新壓緊，再把自己放到最上面；視窗開啟（`append`）時也會呼叫 `focus()`（`GUIComponent.js:207`）。`needFocus = false` 的元件（公告、取得物品、商城按鈕 `CashShopIcon.js:59`、小地圖等）不參與排序。

這個 client 的現況：

- **已經照做**：`GameWindows` 自己的面板（`order_` 加 `raise()`）、各模組內部的視窗（例如 `ShopEnchantWindows`、`MailRefineWindows` 的 `order_` 加 `raise()`），點擊時都會把該視窗拉到同一組的最上層。
- **這次沒有做**：跨組的拉到最上層。`ClientApp` 的視窗之間、模組和模組之間，順序還是固定的繪製順序。要做的話，`render_windows.cpp` 的繪製要改成「依一份可變的 z-order 逐一畫」，等於要把大約 450 行的繪製區塊搬進以視窗為單位的分派裡。這違反這一輪「不大幅移動既有程式碼」的準則，而且右鍵選單這類「開啟時要在最上面」的元件，還要另外處理開啟時拉到最上層（roBrowserLegacy 的 `append` → `focus`）。現在的 `main_layer_draw_order` 和模組的 `draw` 清單已經是資料，之後要做時可以從這裡開始改。

### 驗證

- ctest `ro_window_layers_test`（`ro_client/tests/window_layers_test.cpp`）：
  - 每個 `MainLayer` 在清單裡剛好出現一次。
  - 用矩形模擬重疊：背包蓋住手推車和倉庫時給背包；裝備蓋住背包時給裝備；技能蓋住能力值時給技能；數量輸入、NPC 對話蓋住商店時給它們；死亡通知蓋住隊伍視窗時給死亡通知。
  - 讀 `render_windows.cpp` 原始碼，檢查每個視窗第一次 `xxx.image(` 出現的位置，順序必須和 `main_layer_draw_order` 相同。反向測試：把一份複本裡的 `cart_window.image(` 換掉、`equip_window.image(` 改名成 `cart_window.image(`，測試報 `FAIL storage is drawn before cart ...` 和 `FAIL equip_window.image( is not drawn ...`。
- ctest `ro_module_order`：上面那項反向檢查，修正後通過。
- 線上重現測試（上面那段），修正前後的截圖對照存在暫存資料夾（`bug2_orig_b.png`、`bug2_new_b.png`），沒有進 repo。

### 沒有涵蓋的部分

- 左鍵放開（`SDL_EVENT_MOUSE_BUTTON_UP`）時，拖曳物品的放置目標（背包、手推車、倉庫、交易、快捷列等）還是原本的判斷順序，沒有改成看 `top`。
- 右鍵（快捷列清除、右鍵選單）沒有改。
- 滾輪停在不會捲動的視窗上（例如能力值視窗）時，還是會照舊縮放鏡頭。

## 3. 商城／輪盤按鈕位置

### 原因

`ShopIcons::refresh` 把商城／輪盤按鈕放在 `screen_w - 260`（`ro_client/src/windows/cash_shop_window.cpp:406`），但 `ShopEnchantWindows::screen_w_` 只在 `mouse_move()` 裡更新，預設值是 1024（`shop_enchant_windows.hpp`）。郵件按鈕也有同樣的問題：`MailRefineWindows::screen_w_` 一樣只在 `mouse_move()` 更新（`mail_refine_windows.cpp:145`），郵件按鈕放在 `screen_w - 260`（`mail_window.cpp:595`）。

### 修法

新增 `GameWindows::set_screen_size(w, h)`（`ro_client/src/ui/game_windows.cpp:329`），把寬度交給 `shop_enchant.set_screen_width()` 和 `mail_refine.set_screen_width()`。`render_windows.cpp:102` 每一幀、在 `draw_under`（畫按鈕）之前呼叫它，傳入 `ClientApp::width`、`height`。這兩個值是 dpi-scale 換算後的邏輯像素（`client_app.hpp`：「window size in logical pixels」），和滑鼠座標（`ui_scale::to_logical`）同一個單位。`mouse_move()` 裡的更新保留，沒有影響。

### 驗證

線上（tester4）不送任何滑鼠移動，第 4 秒截圖。這台機器的 dpi 縮放是 1.5（視窗 1920×1200 實體像素，邏輯寬度 1280）：

- 修正前：按鈕左緣在實體 x≈1146，也就是邏輯 764 = 1024 − 260。
- 修正後：按鈕左緣在實體 x≈1530，也就是邏輯 1020 = 1280 − 260。

基準腳本的線上情境第一步仍然是 `move 1100 700`，只更新了註解：這一步原本是為了繞過這個 bug，現在保留下來，是為了讓遊戲游標畫在固定位置。

## 4. `extras` 的 `ZC_ACK_RANKING2` 死碼

### 哪一邊才是正確的處理者（查證）

- 封包格式：rathena `PACKET_ZC_ACK_RANKING2`（`upstream/rathena/src/map/packets.hpp:1640-1647`）是 `packetType.W type.W CIDs[10].L points[10].L mypoints.L`，共 88 bytes；`clif_ranklist`（`upstream/rathena/src/map/clif.cpp:20095` 起）在 PACKETVER_MAIN_NUM ≥ 20190731 時送這個封包。roBrowserLegacy 的長度表 `length_list[0x0af6] = 88`（`upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js:4284`），結構在 `upstream/roBrowserLegacy/src/Network/PacketStructure.js:14180` 起（`rankType`、`CharID[10]`、`Point[10]`、`myPoints`）。
- 處理方式：roBrowserLegacy `onRank`（`upstream/roBrowserLegacy/src/Engine/MapEngine/Main.js:733-754`）收到 `ACK_RANKING2` 時，會先對每個角色 ID 查名字（`DB.getNameByGID`），最多等 5 秒再交給 `onRankDisplay` 顯示。
- 這個 client 的 `RankNames::handle`（`ro_client/src/effects/rank_names.cpp:61` 起）就是這樣做的：送 `CZ_REQNAME_BYGID` 查名字，最多等 5 秒（`rank_wait_ms`）再印出。`CoverageExtras` 的舊 case 則直接印 `#角色ID`。`docs/development/ro-client-features/coverage.md` 的第 363 列也寫明這個封包由 `rank_names.hpp` 處理。

所以正確的處理者是 `ranks`。`claim` 順序裡 `ranks` 排在 `extras` 前面，而且只要封包 84 bytes 以上就接手（84 是讀到 `points[9]` 為止需要的長度，`mypoints` 沒有用到），伺服器送的 88 bytes 一定會被它接走。

### 修法

刪掉 `CoverageExtras::handle` 的 `case zc_ack_ranking2:` 和 `client_modules.cpp` 的 `RO_CLAIM(coverage, zc_ack_ranking2)`，`modules_expected.txt` 的 `shared 0x0af6 ranks extras` 那行也刪掉（重複登錄的 ID 從 5 個變 4 個）。`extras` 長度表的 `{zc_ack_ranking2, 88}` 保留，因為 `RankNames` 沒有自己的長度表，這是 0x0af6 唯一的長度來源；註解改成註明由 `rank_names.hpp` 處理。`cz_req_ranking`（`/blacksmith` 等指令送出的請求）仍然由 `extras` 負責，沒有變。

### 驗證

`ro_coverage_extras_test` 新增一段（測試執行檔多連結 `rank_names.cpp`）：88 bytes 的 `ZC_ACK_RANKING2` 交給 `CoverageExtras::handle` 時回傳 `false`；交給 `RankNames::handle` 時接手，並送出一個 `CZ_REQNAME_BYGID`；`CoverageExtras::add_lengths` 裡 0x0af6 的長度仍然是 88。`--list-modules` 的探測也確認 `extras` 不再接手 0x0af6（接手但沒登錄的話會報 FAIL）。

## 5. `tools/testing/refactor_baseline.py` 比對

基準：用起點 `394d149` 建置的執行檔（複製到暫存資料夾）錄下所有情境。新版：四個 commit 之後的執行檔。離線情境兩邊在同一時段錄，線上情境用同一個 tester4。

| 情境 | 結果 | 說明 |
| --- | --- | --- |
| `prontera`、`prt_fild08`、`effect17`、`effect_cell`、`walk` | 0.004%–0.093%，PASS | trace 相同 |
| `effect315` | 0.129%，超過 0.1% | 雜訊：同一份原版執行檔跑兩次就差 0.152%（效果影格隨幀率變動，refactor.md §11.1 也記過）。離線情境不會經過這四個修正改到的程式（離線不畫視窗，也沒有 `Online`） |
| `xmas_1`／`xmas_2` | 0.60%／1.25%，PASS | 雪花隨機 |
| `online_tester4` trace | 178 行相同 | |
| `online_1`／`online_2`／`online_3` | 0.56%／0.53%／0.56%，超過門檻 | **預期中的改變（§1）**：聊天框多了「寵物自動餵食：關」「生命體自動餵食：關」兩行，其他行跟著往上移。差異的像素集中在聊天框（左下 0–600、1000–1200 的區域），其他地方只有左上角的 FPS 數字、游標下格子框的動畫，以及右側一個移動中的單位，這些都是時間造成的雜訊 |

§2、§3、§4 不會改變基準畫面：基準情境沒有在重疊的視窗上點擊；線上情境第一步就送了滑鼠移動，按鈕原本就會放到正確位置；排行榜封包不會出現在基準情境裡。§3 的效果改用不送滑鼠移動的線上測試確認（§3「驗證」）。

第一次錄新版時，線上情境的角色位置是 (157, 198)，和基準的 (160, 191) 不同，三張截圖差了 44%–52%。原因是 §2 的重現測試前兩次座標用錯，點到了地圖，tester4 走動了。之後把 `last_x`／`last_y`／`body_direction` 改回測試前的值，再重錄線上情境，才得到上表的結果。

## 6. 資料庫

測試前用 `select * from char where char_id=150003` 存下整列。tester4 在測試中只有登入、開視窗；其中兩次重現測試誤點地圖，角色走到 (157, 198)。最後在角色離線時執行 `update char set last_x=160, last_y=191, body_direction=3 where char_id=150003 and online=0`。最後一次線上測試後，整列和測試前逐欄比對，只有 `last_login` 不同。class 0、Lv 1/1、prontera 160,191、HP 42/42、SP 11/11、`pet_id` 0、`homun_id` 0。`login.group_id` 是 0，背包、`pet` 表都是 0 筆（沒有新增寵物或物品）。

## 7. 沒做的部分

- ~~`ZC_CONFIG` type 1（召喚設定，roBrowserLegacy 印訊息 2978／2979）和 type 5（服裝顯示）沒有模組處理。~~ 已補上，由 `equip_misc` 處理，見 [config-types.md](config-types.md)。另外，郵件退件不必做：rathena `clif_parse_Mail_return`（`upstream/rathena/src/map/clif.cpp:16694`）在 PACKETVER_MAIN_NUM >= 20201104 時註明「not supported for now」，直接 return（見 [ui-finish.md](ui-finish.md) §4）。
- 跨視窗組的「點到就拉到最上層」（§2），以及放開滑鼠、右鍵、滾輪落在不會捲動的視窗時的順序（§2「沒有涵蓋的部分」）。
- 沒有實際孵寵物、切換自動餵食開關（§1「驗證」）。
