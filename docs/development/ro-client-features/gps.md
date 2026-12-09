# GPS 自動尋路

分支 `feat/gps`，2026-12-08。使用者想要一個「GPS」：選好目的地，角色就自己走過去，遠的地方先找卡普拉職員傳送到最近的城鎮，再走進目標地圖。這次做了兩件事：

1. 小地圖左邊的按鈕改小，貼著小地圖排成一欄，多一顆「GPS」。
2. GPS 依導航路線自己走路、自己跟卡普拉對話、付費傳送，到了就停。

## 1. 小地圖左邊的按鈕欄

原本「商城」「輪盤」兩顆按鈕是 64×28，放在 `screen_w - 260`、y 44 起，離小地圖有 26 px，使用者覺得太大、太遠。現在改成：

| 項目 | 值 | 出處 |
| --- | --- | --- |
| 按鈕大小 | 40×18 邏輯像素，字 12 px（和其他視窗按鈕同一套字） | 本專案自訂 |
| 位置 | 小地圖左緣往左 4 px，頂端和小地圖對齊（y 8） | 小地圖畫在 `width - minimap.width() - 8, 8`（`render/render_windows.cpp`） |
| 順序 | 商城（y 8）、輪盤（y 30）、GPS（y 52）、指令（y 74，2026-12-09 加，見 §8.2），間隔 4 px | 本專案自訂 |
| 圓角 | 每顆按鈕單獨畫成一張小圖，用 `ui::frame` 框整張圖，角就會切掉 | [round-corners.md](round-corners.md) |
| 縮放 | 一律用邏輯像素，介面縮放時跟著放大 | `ui_scale.hpp` |
| GPS 亮起 | GPS 執行中或等待選目的地時，綠底金框 | 本專案自訂 |

幾何集中在 `ro_client/src/ui/minimap_column.hpp`。商城、輪盤仍由 `ShopIcons`（`windows/cash_shop_window.cpp`）畫，GPS 按鈕由 `WorldInfoWindows::draw_under`（`windows/world_info_windows.cpp`）畫，兩者都壓在其他視窗下面。為了讓 GPS 按鈕畫在視窗底下，模組順序的 `draw_under` 加了 `world_info`（`ro_client/tests/modules_expected.txt`）。

「新郵件」按鈕原本也在 `screen_w - 260`、y 8，會和新的按鈕欄重疊，所以移到按鈕欄左邊 6 px（`windows/mail_window.cpp`）。

## 2. 怎麼用

| 操作 | 結果 |
| --- | --- |
| 還沒有導航目的地時按 GPS | 打開導航視窗（`/navi`），「使用服務」自動打開，按鈕亮起等待。在導航視窗搜尋並點一筆結果，或在世界地圖點一張地圖，GPS 就出發 |
| 已有導航目的地時按 GPS | 從目前位置重新規劃（只用步行連結和卡普拉傳送），然後出發 |
| GPS 執行中按 GPS | 停止 |
| `/gps` | 等於按 GPS 按鈕 |
| `/gps 地圖 [x y]` | 設定目的地並直接出發，例如 `/gps pay_fild08 40 74` |
| `/gps stop` | 停止 |
| 世界地圖右上「點擊：導航」切成「點擊：傳送」後點一張地圖 | 送出 `@warp 地圖`，直接傳送過去，不開始導航（2026-12-09 加，見 §7） |

執行中，小地圖下方會有一行狀態，例如「GPS：走向卡普拉職員」「GPS：和卡普拉職員對話」「GPS：傳送到斐揚」「GPS：走向斐揚森林的出口」「GPS：走向目的地」。開始、停止、改道都會在聊天框留一行綠字。

GPS 遇到下列情況會停下來，並在聊天框說明原因：

- 到達：最後一張地圖上離目標格 3 格以內；沒給格子的話，進到那張地圖就算到（沿用 `Navigator::update` 的規則）。
- 玩家自己移動角色：點地面走路、按住滑鼠走路、點怪物攻擊、點地上物品撿取。
- 角色倒下。
- 出現不是 GPS 開的 NPC 對話視窗。
- 找不到路線、走不到下一個地點，或 8 秒沒移動一格。
- 卡普拉的對話不如預期：沒有傳送服務、傳送清單沒有那個地點、要求輸入、Zeny 不夠。

## 3. 路線怎麼選

沿用導航視窗的 `Navigator`（`windows/navigation.cpp`，依 roBrowserLegacy `MapPathFinder.js` 的行為自己寫）。成本依序比：換圖次數、用了幾次服務、步行直線距離。所以只要卡普拉能少換幾張圖，就會選卡普拉；換圖次數相同時，用走的優先。

GPS 只開放兩種連結（`Gps::usable_link`，以 `Navigator::allow` 過濾）：

- `Navi_Link` 類型 200：一般傳點，走進去就好。
- 類型 204、名稱含「卡普拉」、而且目的地是卡普拉傳送選單裡有的地點（`Gps::kafra_menu_name`）。

其他服務（解說員、分流移動器、伊甸園傳送師、類型 201 的卡普拉）都不用，因為 GPS 不會操作那些對話。

twRO 的 `Navi_Link` 和本機 rAthena 的 NPC 位置不一定一樣。例如表裡有 prontera 248,42 的卡普拉，rAthena 沒有這個 NPC（`npc/kafras/kafras.txt` 的 prontera 卡普拉在 152,326、151,29、29,207、282,200、146,89）。走到連結座標 8 格內、2 秒都沒看到卡普拉，GPS 就把這條連結記成略過，從目前位置重新規劃。

用本機資料算出的例子（`build/world_info.tsv`，從 prontera 156,191 出發）：

| 目的地 | 路線 |
| --- | --- |
| `prt_fild08` | 走 prontera 156,22 的南門 |
| `izlude` | prontera 146,89 卡普拉 → izlude 128,98 |
| `pay_fild08` | prontera 146,89 卡普拉 → payon 161,58，走到 267,89 出口 → pay_fild08 |
| `gef_fild07` | prontera 146,89 卡普拉 → geffen 120,39，走到 26,119 出口 |

## 4. 執行步驟

狀態機在 `ro_client/src/windows/gps.{hpp,cpp}`，沒有 GL、SDL，也不送封包，所以可以單元測試（`ro_client/tests/gps_test.cpp`）。`app/client_gps.cpp` 每格把角色、NPC、對話視窗的狀態交給它，再執行它回傳的指令，用的是和手動點擊相同的呼叫。

### 4.1 走路

- 每次只要求走路線上前 14 格。rAthena `unit.cpp` `unit_walktoxy` 會拒絕超過 `max_walk_path`（`conf/battle/client.conf` 是 17）的路；開了 `OFFICIAL_WALKPATH` 時，超過 14 格還必須是直線。
- 角色停下來，或離這一段終點 2 格以內時，送下一段；最快 300 ms 送一次（推論，本專案自訂）。
- 走路被打斷、停在半路時，下一格就會補送。換地圖後依新地圖重新找目前這一步（`Navigator::update`）。
- 傳點那一步直接走進傳點格；傳點格不能走時，走到 3 格內最近的可走格（沿用 `Navigator::walk`）。

### 4.2 卡普拉傳送

1. 走向連結座標。看到 6 格內有名字含「Kafra」或「卡普拉」的 NPC，就以她為準；離她 4 格以內時點她（`CZ_CONTACTNPC`）。rAthena `npc_checknear` 允許 14 格（`AREA_SIZE`），4 格是推論，看起來比較像玩家走過去。
2. 對話依 rAthena `npc/kafras/functions_kafras.txt` 走：
   - 歡迎頁的 `next;`：按下一步（`CZ_REQ_NEXT_SCRIPT`）。
   - `F_Kafra` 的服務選單：選「Use Teleport Service」。伺服器送的是英文；client 顯示的 twRO 中文是「使用傳送服務」（`tools/twro_text/tables/kafra.tsv`），兩種都認。
   - `F_KafTele` 的「Please choose your destination.」：下一步。
   - 目的地選單：`F_KafSet` 組成「Izlude -> 600 z」這種字串。GPS 用地圖名找選單名稱（`F_KafTele` 的 `warp` 對照，例如 `payon` → `Payon`、`cmd_fild07` → `Comodo Pharos Beacon`），比對「 -> 」前面的整段。不靠選項順序，也不會把「Comodo」對到「Comodo Pharos Beacon」。英文對不上時，改用 twRO 地圖名比對畫面上的選項開頭。
   - 每頁收到後等 300 ms 再回應，讓畫面看得到（推論）。
3. 錢夠：rAthena 扣 Zeny（`functions_kafras.txt` `F_KafTele`：`Zeny -= @wrpP[.@j]`），清掉立繪，`warp` 後 `end`。`end` 會送 `ZC_CLOSE_DIALOG`（`0x00b6`），但腳本已經是 `END` 狀態，不等 client 回覆（rAthena `script.cpp` `buildin_end`）。所以換圖後 GPS 只把 client 的對話視窗收起來，不送封包。
4. 錢不夠：腳本說「I'm sorry, but you don't have enough zeny for the Teleport Service...」，然後 `close3`，伺服器送 `0x00b6`，等 client 回 `CZ_CLOSE_DIALOG`（rAthena `script.cpp` `buildin_close`：state 設為 `CLOSE`）。GPS 回 `0x0146` 收掉視窗，聊天框寫「GPS：Zeny 不夠，沒辦法用卡普拉傳送，GPS 已停止」。
5. 選單裡找不到要的選項時，送選單取消（`CZ_CHOOSE_MENU` 0xff，rAthena `clif_parse_NpcSelectMenu` 會結束腳本）後停止。

伺服器和 NPC 腳本都沒改，Zeny 一律由伺服器照腳本扣。

### 4.3 對外介面

| 檔案 | 內容 |
| --- | --- |
| `windows/gps.{hpp,cpp}` | 狀態機、卡普拉選單比對、連結過濾 |
| `windows/navigation.{hpp,cpp}` | `Navigator::allow`（重新規劃時沿用）、`Step::link` |
| `ui/minimap_column.{hpp,cpp}` | 按鈕欄的位置、圓角按鈕、給 MCP 的按鈕清單 |
| `app/client_gps.cpp` | 每格執行、對話封包轉交、狀態列、MCP `gps` 欄位 |
| 掛勾（各一兩行） | `client_update.cpp`（對話封包、`run_gps()`）、`client_actions.cpp` `walk_to_cursor` 與 `client_events.cpp` 攻擊／撿取（玩家自己移動）、`render_windows.cpp`（狀態列）、`client_control.cpp`（MCP）、`client_modules.cpp`（`draw_under`） |

MCP `state` 的 `gps` 欄位會回 GPS 狀態，以及小地圖按鈕欄 `minimap_buttons` 的位置，見 [mcp-control.md](mcp-control.md) §3。

## 5. 驗證

### 5.1 單元測試

`ro_gps_test`，用自製的 `Navi_Link` 表和 40×40 平地：

- 路線選卡普拉（2 次換圖），不選走 3 張圖的路；類型 201 的解說員、目的地不在選單上的卡普拉連結都不會用。
- 每段最多 14 格；離卡普拉 4 格時點她；選單選第 3 項「Use Teleport Service」、目的地照名字選「Izlude」。
- 換圖後收起視窗、走向傳點；到達後停止，`Navigator::allow` 拿掉。
- 錢不夠的頁面回 close 並停止；點地面、別的對話視窗、角色倒下都會停；卡普拉不在時略過那條連結，改用另一位卡普拉。
- `Comodo` 和 `Comodo Pharos Beacon` 分得開；twRO 中文選項也認得。

### 5.2 實機（2026-12-08）

`tools/mcp/scenarios/gps_case.py`，本機 rAthena，只用 skilltest3（char 150011），1280×800。開始前記下角色的地圖、格子、Zeny 和背包，結束後在離線狀態還原並比對。過程沒有召喚怪物。

`report.json` 的 27 項檢查全部通過。截圖在 `<tmp>/gps_case/`（測試機本地，沒進 git）。

| 案例 | 做法 | 結果 | 截圖 |
| --- | --- | --- | --- |
| 按鈕欄 | 同一個位置，舊版和新版各截一張 | 舊版兩顆 64×28 的按鈕離小地圖很遠；新版「商城」「輪盤」「GPS」三顆 40×18 排在小地圖左邊 4 px，頂端對齊 | `0_column_before.png`、`0_column_after.png` |
| (c) 點地面取消 | prontera 156,120，`/navi pay_fild08 40 74` 後按 GPS，走了一段再點地面 | GPS 出發，按鈕亮起，小地圖下方顯示「GPS：走向卡普拉職員」；點地面後停止，聊天框寫「GPS：你自己移動了，GPS 已停止」，導航路線還在 | `c1_started.png`、`c2_cancelled.png` |
| (b) 只走路 | 沒有目的地時按 GPS，在導航視窗搜尋「prt_fild08」，點結果 | 導航視窗打開、按鈕亮起等待；點結果後 GPS 出發，走 prontera 南門，進到 prt_fild08 就停止，路線裡沒有卡普拉 | `b1_armed.png` 到 `b4_arrived.png` |
| (a) 卡普拉加走路 | prontera 156,120，`/navi pay_fild08 40 74` 後按 GPS | 走到 prontera 146,89 的卡普拉，點她，下一步，選「使用傳送服務」，下一步，在目的地清單照名字選「Payon -> 1200 z」，`0x00b8` 剛好送兩次。換圖到 payon 161,58，對話視窗收起，Zeny 少 1200（999,772,411 → 999,771,211）。接著走到 267,89 出口進 pay_fild08，停在 40,74，和目標同一格 | `a1_to_kafra.png` 到 `a6_arrived.png` |
| (d) Zeny 0 | 離線把 Zeny 設 0，prontera 150,96 出發，同一條路線 | 卡普拉說 Zeny 不夠後送 `0x00b6`，GPS 回 `0x0146`，視窗關掉，聊天框寫「GPS：Zeny 不夠，沒辦法用卡普拉傳送，GPS 已停止」，人還在 prontera | `d1_kafra.png`、`d2_stopped.png` |

案例 (a) 換圖後收到兩個 `0x00b6`：一個是卡普拉腳本 `warp` 之後的 `end`，一個是 payon 王室使者（`npc/re/quests/quests_16_1.txt` `Royal Messenger#e16_pa`）OnTouch 的 `end`。兩個都是 `buildin_end` 送的，腳本已經結束，不必回覆，GPS 也沒把它們當成別人的對話而停下。

資料庫還原：測試前後的角色列都是 `prt_fild02 240 101 999772411`，背包 3 列，md5 都是 `e7a825421e03e03d13fa5568e9782fd4`。

## 6. 還沒做的

- 只支援卡普拉傳送。飛空艇、船、分流移動器、伊甸園傳送師等服務 NPC 的對話各不相同，GPS 目前不用。
- 只看得到名字含「卡普拉」或「Kafra」的 NPC。如果卡普拉換了名字，或站得離 `Navi_Link` 座標超過 6 格，GPS 會當成不在，改走別條路。
- 沒處理卡普拉傳送券（物品 7060）：rAthena 會先用券，不扣 Zeny，對 GPS 的流程沒有影響。
- 路上被怪物攻擊時 GPS 不會反擊，只會繼續走；死了就停止。
- 鍵盤移動：目前 client 沒有用鍵盤走路的功能，所以沒有對應的停止掛勾。

## 7. 迷宮森林與世界地圖傳送（2026-12-09）

分支 `feat/gps-maze-warp`。使用者回報兩件事：「用 GPS 導到巴風特，走到一半就停掉」，以及想從世界地圖直接傳送。

### 7.1 GPS 在迷宮森林停下來的原因

巴風特在 `prt_maze03`（普隆德拉迷宮森林 3 樓）。路線是 prt_fild01 → prt_maze01 → prt_maze02 → prt_maze03。迷宮每一層都被牆分成許多小房間，房間之間只能靠傳回同一張地圖的傳點互通（rAthena `npc/warps/dungeons/prt_maze.txt`，例如 `prt_maze01,5,186` 傳到 `prt_maze01,182,88`）。

`Navigator` 只把地圖當成節點，規劃時會略過目的地是同一張圖的連結（`next == map`）。所以在 prt_maze01 的那一步只寫著「走到 85,174 的出口」，可是從入口 99,31 的房間走不到那裡：`navi.walk()` 回傳空路徑，3 秒後 GPS 停下來，聊天框寫「GPS：走不到下一個地點，GPS 已停止」。

twRO 的 `Navi_Link` 有這些同圖傳點（三層共 138 筆，`build/world_info.tsv`），座標和 rAthena 的 warp 一致，例如 5,186 → 182,88、85,174 → prt_maze02 93,20。

### 7.2 做法

`Navigator::walk`（`windows/navigation.cpp`）先照舊找直接走過去的路。找不到時：

1. 把這張地圖的可走格依上下左右相連分成區域（`label_regions`）。`GatMap::find_path` 只有兩個直角鄰格都能走時才斜走，所以兩格之間走得到，就等於它們在同一個區域。結果依地圖快取。
2. 取這張圖上目的地是同一張圖的步行連結（類型 200，GPS 的 `allow` 照樣過濾），對「傳點入口 → 傳出的位置」做 Dijkstra。成本是直線步行距離，每次傳送加 10（推論，本專案自訂：讓傳送比走幾步貴）。只有入口和目前位置在同一個區域時才能用那個傳點。
3. 走到第一個傳點；被傳到別的房間後，角色格子變了，下一格重新算。

換圖規劃（`Navigator::start`）不變，同圖傳點不算換圖次數。沒有任何傳點能接到目標時，行為和以前一樣，3 秒後停下並說明原因。

### 7.3 世界地圖傳送

世界地圖標題列「魔物」左邊多一顆「點擊：導航／點擊：傳送」切換鈕（`windows/world_map_window.cpp`）。切到「傳送」後，點地圖送出 `@warp 地圖名`，跟自己在聊天框打的一樣（`WorldInfoWindows::take_commands`，由 `ClientApp::send_window_commands` 送出）。懸停說明會寫「點一下傳送過去（@warp，需要 GM 權限）」。沒有 GM 權限時伺服器會拒絕，訊息出現在聊天框。roBrowserLegacy 的 WorldMap.js 只有導航，這顆按鈕是本專案自訂。

### 7.4 驗證

- 單元測試 `ro_gps_test` 新增 `maze_portals`：40×40 的地圖在 x 20 有一道牆，出口在東邊房間，西邊房間有一個傳到東邊的同圖傳點，另一個傳點只在西邊繞。GPS 先走向正確的傳點，傳過去後走向出口，換圖後抵達；沒有任何傳點時照樣停下並說「走不到」。
- 本機建置：ctest 94 項全過（`ro_build_hd_pack_selftest` 照例略過），`--list-modules --check` 16 個模組 188 項、`--list-handlers --check` 180 個，0 失敗。
- 實機：`tools/mcp/scenarios/gps_maze_case.py`，本機 rAthena，SkillTest1（char 150008，GM），用 `@hide` 避開魔物，沒有召喚。
  - 迷宮：從 prt_fild01 136,365 下 `/gps prt_maze03`，依序經過 prt_maze01（99,31）、prt_maze02（94,21），抵達 prt_maze03（182,88），聊天框寫「已抵達」。途中 GPS 換了 27 個走路目標。截圖 `m2_maze01.png`：狀態列「GPS：走向普隆德拉迷宮森林 2樓的出口」，角色正走向同圖傳點 mazewarp5120。
  - 世界地圖：Alt+0 打開，按「點擊：傳送」，點普隆德拉的方塊，角色從 prt_fild08 傳到 prontera，導航沒有啟動。截圖 `w1_toggle.png`、`w2_warped.png`。
  - 兩次執行後都在離線狀態把 18 張表放回去，`restored_equal: true`。
  - 截圖在 `<tmp>/gps_maze_case/`、`<tmp>/gps_maze_w/`（測試機本地，沒進 git）。

### 7.5 還沒做的

- twRO `Navi_Link` 只有 138 筆迷宮傳點，rAthena 有 153 個 warp；少的那些房間如果剛好是唯一通道，GPS 會走不到。這次的路線沒遇到。
- 傳點入口用「傳點格或 3 格內最近的可走格」。rAthena 迷宮 warp 的觸發範圍是 1,1，如果最近的可走格在範圍外就踩不到；這次沒遇到。
- 世界地圖傳送不檢查 GM 權限，交給伺服器決定。

## 8. 換圖後中斷、指令按鈕、左上資訊框、快捷列拖曳（2026-12-09）

分支 `feat/ui-commands-gps`。使用者回報「GPS 導航常常換地圖之後就中斷」，另外要三件介面調整：把能用的 `/` 指令做成按鈕放在小地圖旁、拿掉左上的 FPS 框（地圖座標小地圖下面已經有）、快捷列可以移動。

### 8.1 GPS 換圖後中斷

**重現**：用 SkillTest1 跑 8 條跨圖路線，每 0.5 秒記一次 `state` 的 `gps`。4 條停在「卡住走不動」：prontera（起點，要走去卡普拉）、pay_arche 76,74、gef_dun00 104,99、mjolnir_12 64,29。後 3 條都是剛換圖。4 條的共同點是 GPS 一直送移動請求，角色卻完全沒動。client log 裡 `0x035f`（CZ_REQUEST_MOVE）送了十幾次，伺服器一次 `0x0087`（ZC_NOTIFY_PLAYERMOVE）都沒回。

**原因**：client 用 twRO 的 `.gat` 算路，伺服器用 rAthena 的 `db/map_cache.dat`，兩邊的可走格不完全一樣。例如 prontera 155,173–176 在 map_cache 是牆（type 1），client 卻算出直走 14 格。rAthena 的 `unit_walktoxy`（`upstream/rathena/src/map/unit.cpp:860`）遇到路徑超過 `max_walk_path`（17），或開了 `OFFICIAL_WALKPATH`（`src/config/core.hpp:26`，預設有開）時路徑超過 14 格又沒有直線通路，就直接回 0，不送任何封包。GPS 每 300 ms 重送同一格，8 秒後判定卡住。換圖後特別容易遇到，因為傳點出口常在建築或障礙物旁邊。

**做法**（`windows/gps.cpp`）：

1. 送出移動後 900 ms，角色還站在送出時的格子、也沒在走，就當成伺服器拒絕。下一段改短：14 → 7 → 3 → 1 格。這段等待期間不再重送同一格。
2. 1 格也被拒，就往旁邊 1–2 格內可走的格子錯開一步（跳過剛被拒的那格），每次換一格。角色動了以後回到正常走法，每走完一段把長度放寬一級。
3. 已經站在傳點旁（3 格內）、過了 900 ms 還沒換圖時，依序對傳點格和周圍 2 格內的 24 格送移動請求，由近到遠。client 算不出路時也一樣，不會直接說「走不到」。試到第幾格是依路線步驟記的，角色走開再走回來不會從頭試。例子是 gef_dun00 往 gef_dun01：twRO 的 Navi_Link 把傳點記在 105,167（`world_info.tsv`），rAthena 的 warp 在 107,169、範圍 2,1（`npc/warps/dungeons/gef_dun.txt:41`），觸發格從 y 168 開始。GPS 原本在 105,167 和 105,166 之間來回好幾分鐘。
4. 「卡住走不動」的時限從 8 秒放寬到 12 秒，留時間給上面幾步。

這幾步是本專案自訂的補救。

### 8.2 指令按鈕

小地圖左邊按鈕欄多一顆「指令」（GPS 下面，y 74）。按下去開「指令」視窗，上排 6 個分類（視窗、同伴、隊伍・好友、公會、聊天室・商店、設定），下面每個指令一顆按鈕，寫指令和用途，例如「/navi　導航」。

- 不用參數的指令按了直接執行，跟自己在聊天框打的一樣（`WorldInfoWindows::take_commands` → `ClientApp::send_typed`）。
- 要名字或文字的指令（例如 `/w`、`/invite`、`/vend`）會把「/w 」填進聊天框並進入輸入狀態，讓玩家補完再按 Enter（`take_prefill`，`app/client_actions.cpp`）。
- 選了一個指令後選單自動關掉；再按一次「指令」按鈕也能關。
- 指令清單在 `windows/command_table.cpp`，共 50 個，都是 client 已經處理的指令（`send_typed`、`game_windows.cpp`、`social_windows.cpp`、`world_info_windows.cpp`、`equip_misc_windows.cpp`、`weather_command.cpp`）。`@` 開頭的 GM 指令不列。單元測試 `ro_command_table_test` 檢查名稱不重複，以及哪些直接送、哪些只填入。
- MCP：`/commands` 可用 `open` 開啟（`names()` 加了 `commands`），`state` 的 `minimap_buttons` 多一筆 `commands`。

Alt+/ 的「指令說明」（`CommandHelp`）照舊保留，那是快捷鍵和指令的純文字說明。

### 8.3 拿掉左上資訊框

左上原本有一個框，寫地圖與座標、FPS・單位數和連線狀態（`render/render_overlays.cpp` `render_hud`）。地圖和座標小地圖下面已經有，FPS 可以在畫面設定打開「顯示 FPS」（`render_fps`），所以上線後這個框不再畫。斷線時的「連線中斷，重新連線中」橫幅照舊；離線看地圖（`--map`）時還是畫，因為那時沒有小地圖。

### 8.4 快捷列拖曳

在快捷列的空格或框邊按住就能拖著走（`app/client_events.cpp`）；按在有圖示的格子上還是原本的行為：放開使用，拖到別格就搬過去。拖過以後位置固定，會限制在畫面內，存到偏好設定的 `ShortCut.x`、`ShortCut.y`（-1 表示沒動過，照舊置中在下方）。roBrowserLegacy 的 ShortCut.js 位置固定，可以拖是本專案自訂。

### 8.5 驗證

- 單元測試：`ro_gps_test` 加了 `refused_walk`（角色一直不動時依序送 14、7、3、1 格再錯開一步，6 秒內 GPS 不停）和 `blocked_portal`（傳點格在牆上時，輪流請求傳點格和周圍的格子；角色被放到旁邊的格子再走回來，也會繼續試新的格子，20 秒內 GPS 不停）。新增 `ro_command_table_test`。
- 本機建置：ctest 95 項全過（`ro_build_hd_pack_selftest` 照例略過），`--list-modules --check` 16 個模組 188 項，`--list-handlers --check` 180 個，0 失敗。
- 實機 GPS：先修第 1、2 步，重跑原本失敗的 4 條。
  - prontera → gef_fild07：經 geffen 抵達。
  - aldebaran → mjolnir_09：抵達。
  - payon → pay_dun03：pay_arche、pay_dun00–02 一路走到 pay_dun03，腳本 400 秒的上限到了才結束，GPS 沒有停。
  - geffen → gef_dun01：先過了原本卡住的 104,99，又停在 gef_dun00 105,167，於是加了第 3 步。加完後 80 秒抵達 gef_dun01 115,236。
  - 每次執行後都在離線狀態把 18 張表放回去，`restored_equal: true`。
- 實機介面：`tools/mcp/scenarios/command_menu_case.py`，SkillTest3（char 150011），7 項檢查全過。
  - 「指令」按鈕在 GPS 下面。
  - 選單打得開，按 `/navi` 會開導航視窗，選完選單自動關掉。
  - `/w` 讓焦點跳到聊天框。
  - 快捷列從下方拖到畫面中間。
  - 截圖裡左上不再有資訊框。
  - 結束後離線還原 18 張表，`restored_equal: true`。
- 截圖在 `<tmp>/gps_routes*`、`<tmp>/command_menu_case/`（測試機本地，沒進 git）。

### 8.6 還沒做的

- client 和伺服器地圖不一致的格子沒有逐張比對。補救只在「送出卻沒動」時才觸發，每次會多花 1–4 秒。
- 指令選單的清單是手寫的，新增 `/` 指令時要記得一起加。
