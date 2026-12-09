# mouse-walk 交接：點地走路的跳動、格子選取框、按住左鍵持續走

分支 `feature/ro-client-mouse-walk`。使用者實際玩 `ro_client` 時回報了三個問題：

1. 「按下 mouse 行走之後，畫面會有跳動感，很不舒服」
2. 「ro 在 mouse 在地面上會有一個四角方框，你沒做出來」
3. 「mouse 一直按左鍵會一直走，你也沒做出來」

三項都已處理。新程式放在 `ro_client/src/app/mouse_walk.hpp/.cpp`、`ro_client/src/app/grid_selector.hpp/.cpp`、`ro_client/src/app/grid_selector_draw.cpp`，`ro_client/src/app/main.cpp` 只加接點（見 §6）。DPI 縮放由另一條分支處理，這裡沒有動。

## 1. 走路跳動：根因

先加了 `--walk-trace FILE`（每幀記錄時間、dt、主角世界座標、相機目標，另外記錄送出和收到的移動封包），再用 `--walk-test` 模擬連續點地（腳本見 §5），以 Tester4 在 prontera 實測。修改前的紀錄顯示：

- **每幀 dt 很穩定**：平均 8.33 ms（120 Hz vsync），標準差 0.69 ms，最大 11.8 ms。所以跳動不是畫面更新不穩造成的。
- **跳動都發生在收到 `ZC_NOTIFY_PLAYERMOVE`（0x0087）那一幀**。8 次點擊收到 7 個移動封包，其中 6 次主角在一幀內瞬移 2.78–9.78 世界單位（0.6–2 格；一格是 5 單位），還有 5 幀往回退。主角每幀速度最高 1142 單位/秒，正常是 33.3。相機直接鎖在主角身上，所以整個畫面跟著跳。

再往下追，原因有三個，彼此疊加：

### 1.1 伺服器時鐘估計漂移，latency 快轉過頭（主因）

- `Online::skip_walk`（`ro_client/src/app/main.cpp`）照 roBrowserLegacy `src/Renderer/Entity/EntityWalk.js` 的 `computeWalkStartTick`，用「估計的伺服器現在時間 − 封包的 moveStartTime」把新路徑往前快轉。伺服器時間的估計方式照 `src/Engine/MapEngine.js` 的 `onPong`（`Session.serverTick = time + ping / 2`），之後用本機時間累加（`src/Renderer/Renderer.js`；本專案實作在 `ro_client/src/net/server_clock.cpp`）。
- 實測這台 docker 裡的 rathena tick 走得比 client 慢：兩次 `ZC_NOTIFY_TIME` 間隔約 10,000 ms（本機），伺服器 tick 只前進 9,600–9,626 ms，大約慢 4%（紀錄見 `--trace` 的 `server time` 行和 walk trace 的 `pong` 事件）。另外第一次 pong 是在載入地圖時收到的，量到的 ping 是 80–89 ms（之後都是 8 ms），所以起點本來就多算了約 40 ms。
- rathena 是在走路開始的當下送 `ZC_NOTIFY_PLAYERMOVE`（`upstream/rathena/src/map/clif.cpp` `clif_walkok` 用 `gettick()`；呼叫點在 `upstream/rathena/src/map/unit.cpp` `unit_walktoxy_nextcell`），所以封包抵達時其實只過了單程網路延遲（本機約 4 ms）。但估計值隨時間越差越多：實測快轉了 81→187 ms，等於每次換路徑都往前瞬移 0.5–1.9 格（上限是整段路徑長，`walk_skip_ms` 的 `max_ms`）。
- roBrowserLegacy 用的是同一套演算法，遇到同樣漂移的伺服器應該也會跳（推論，沒有實測 roBrowser）。

### 1.2 路徑中途換新路徑時退回格子中心

- 修改前的 `Character::walk` 在新路徑起點等於目前格子時，會「保留位置」，但同時把 `step_elapsed` 歸零。下一幀 `update()` 會從格子中心重新插值，所以主角會被拉回格子中心，最多退回將近一格。
- 伺服器的起點格（`move.from`）和 client 畫的位置差一格時，`Online::walk` 直接用伺服器起點找路，`walk()` 就 `place()` 到那一格（實測一次跳 5.5 單位）。
- roBrowserLegacy `EntityWalk.js` 的 `walkTo` 是這樣做的：在 16 格內時，從實體目前位置四捨五入的格子找路（`PathFinding.search(curCellX, curCellY, ...)`），找不到才退回伺服器起點；第一段從實際浮點位置走到第二個路徑點，時間 = 歐氏距離 × speed（註解寫的是 `CPathFinder::GetSecondNodeArrivalTime`）。

### 1.3 相機比主角晚一幀

- 修改前主迴圈先 `camera.update()`（用上一幀的主角位置），之後才 `hero.update(ms)`。所以畫出來的主角永遠比相機中心多走一幀，而且相機沒有平滑。
- roBrowserLegacy `src/Renderer/Camera.js` 的 `update` 在 `Preferences.smooth` 開啟時（`src/Preferences/Camera.js` 預設 `smooth: true`），每幀讓相機往目標移動 `lerp = min(dt * 0.006, 1)`。`src/Renderer/MapRenderer.js` 的 `onRender` 是先更新實體，再 `Camera.update(tick)`。

## 2. 走路跳動：修正與量測

| 修正 | 內容 | 對照 |
| --- | --- | --- |
| 接續走 | `Character` 新增 `lead_x/lead_z/lead_ms`：新路徑從目前位置所在的格子開始時，第一段改成從實際位置出發，時間 = 距離（格）× speed（`mouse_walk::lead`）。`Online::walk` 先從主角目前所在格找路（離伺服器起點 16 格內），找不到才用伺服器起點。 | `EntityWalk.js` `walkTo` |
| 快轉上限 | 主角自己的 `ZC_NOTIFY_PLAYERMOVE` 快轉量不超過「看過的最短來回時間」的一半（`mouse_walk::RoundTrip`：取 `ZC_NOTIFY_TIME` 的 ping，以及 `CZ_REQUEST_MOVE` 送出到收到回應的時間，兩者取最小）。 | 推論。依據是 rathena 在走路開始時送 `clif_walkok`；roBrowser 沒有這個上限 |
| 相機 | 主角更新後再更新相機，並加上 `Camera.js` 的平滑跟隨（`mouse_walk::CameraFollow`）。一次跳超過 20 格（換地圖、傳送）直接對齊。`--no-smooth-camera` 可關掉平滑。 | `Camera.js` `update`；20 格對齊是推論（roBrowser 載入地圖時會重設相機） |

同一份腳本（8 次點擊、間隔約 400 ms，Tester4，prontera 160,191 附近）的量測結果：

| 指標 | 修改前 | 中間版：接續走＋上限取「最近 ping 的一半」 | 修改後 |
| --- | --- | --- | --- |
| 每幀 dt | 8.33 ms，sd 0.69 | 8.33 ms，sd 0.78 | 8.33 ms，sd 0.73 |
| 主角速度（單位/秒） | 平均 40.0，sd 65.8，最大 1142.3 | 平均 35.0，sd 15.6，最大 188.7 | 平均 33.6，sd 2.3，最大 49.6 |
| 超過 1.6 倍正常速度的幀 | 6 | 5 | 0 |
| 一幀瞬移超過 0.5 單位的次數 | 6 次（2.78–9.78 單位） | 5 次（1.25–1.62） | 0 |
| 每次收到移動封包的快轉 | 2.69–9.62 單位 | 0.14–1.40 | 0.10–0.14 |
| 相機速度（單位/秒） | sd 61.7，最大 1075.9 | sd 5.7，最大 40.8 | sd 6.1，最大 33.1 |
| 往回退的幀 | 5 | 1 | 2（都是點了反方向，正常轉向） |

中間版還會跳 1.25–1.62 單位，原因是第一次 pong 在載入時量到 82 ms，上限變成 41 ms。所以最後改成取看過的最短來回時間（實測 8 ms，上限 4 ms）。

正常速度是 33.3 單位/秒（speed 150 ms/格）。斜走或接續段的速度本來就會高一點，所以修改後最大值 49.6 屬於正常範圍。開了平滑後，主角在畫面上會比中心略為超前（走路時約 1 格），這和 roBrowser 的行為一樣。離線模式（沒有伺服器）本來就不會跳：修改前主角速度 sd 1.9、最大 33.8；修改後 sd 0.9、最大 33.8。

## 3. 格子選取框（GridSelector）

- 照 roBrowserLegacy `src/Renderer/Map/GridSelector.js` 和 `GridSelector.vs/.fs` 實作：
  - 貼圖：`data/texture/grid.tga`（`init` 以 `globalAlpha = 0.6` 畫上去，再用 `rgb(50, 240, 160)` 做 `source-atop` 填色），也就是每個 texel 都變成這個綠色，alpha 乘 0.6（`grid_selector::tint`）。GRF 裡沒有這張圖時，改用同色的實心方塊。
  - 形狀：該格四角用 GAT 的四個高度（`Altitude.getCell`），uv (0,0)(1,0)(0,1)(1,1)，triangle strip SW、SE、NW、NE（`grid_selector::quad`）。
  - 高度：`GridSelector.vs` 的 `position.y -= 0.1`。roBrowser 的高度是檔案值 × 0.2（`src/Loaders/Altitude.js`），而且 Y 朝下，所以這裡等於往上抬 0.5 世界單位。
  - 繪製：深度測試、不寫深度、alpha 混合，`alpha == 0` 時丟棄（`GridSelector.fs`）。用 `MapRenderer::draw_effect_triangles` 畫，順序在地形和模型之後、天空與單位之前（`MapRenderer.js` 的 `onRender` 是 Ground 之後、Models 之前；本專案的 `MapRenderer::draw` 一次畫完地形和模型，所以只能接在它後面）。
- 什麼時候顯示：照 `MapRenderer.js` 的 `onRender`：
  - 游標射線打到地面（`Altitude.intersect`；本專案用 `main.cpp` 的 `pick()`），而且那格可以走（`Altitude.TYPE.WALKABLE`）才畫。
  - 不能走的格子不畫。roBrowser 在 PACKETVER ≥ 20200101 時，會把游標換成「不能走」的樣式（`Cursor.ACTION.NOWALK`）。本專案目前沒有自訂游標，這部分沒做。
  - 指著角色或怪物時照樣畫（roBrowser 沒有排除實體）。
  - 指著介面視窗時，roBrowser 的視窗是蓋在 canvas 上的 DOM，選取框照畫但被視窗擋住。本專案的視窗畫在場景之後，效果相同。
  - 游標離開視窗後，位置停在最後一點，這點也和 roBrowser 一樣（`Mouse.screen` 只在 `mousemove` 時更新，`src/Controls/MouseEventHandler.js`）。
- 截圖（離線，`--map prontera --cell 156,191 --hover-at 760,470`）：主角右下方的石板路上出現四角綠框。`--hover-at 720,250` 指著花圃（不能走）時就沒有框。

## 4. 按住左鍵持續走

- 照 roBrowserLegacy `src/Engine/MapEngine.js` 的 `onRequestWalk`、`walkIntervalProcess`、`onRequestStopWalk`（由 `src/Controls/MapControl.js` 的 `onMouseDown`／`onMouseUp` 呼叫）實作：
  - 左鍵按在地上（沒有被視窗、NPC、怪物、物品吃掉）時，立刻送一次移動，再啟動 500 ms 計時器。按住期間每 500 ms，用**當時**游標所在的格子再送一次。放開左鍵就清掉計時器（`mouse_walk::HoldWalk`）。
  - 防抖：距離上一次送出不到 200 ms 的觸發直接丟掉，而且不再排下一次（`if (_walkLastTick + 200 > Renderer.tick) return;` 在重設計時器之前）。
  - 不送的情況：游標不在地面上，或游標格就是主角所在格（`isCurrentPos`，用 `Math.round(position)`）。不送時計時器照樣繼續。
  - 目標格：`checkFreeCell(x, y, 9, dest)`：以游標格為中心、半徑 0–9 逐圈找可走、而且沒有單位站著的格子（`isFreeCell`），搜尋方向依主角在哪一側決定（`mouse_walk::free_cell`）。找不到就用游標格。點在不能走的格子上時，會走到旁邊可走的格子。
  - 另外保留本專案原有的 30 步裁切（rathena `MAX_WALKPATH` 是 32，`upstream/rathena/src/map/path.hpp`）。roBrowser 會直接送原始目標格。
- 不會每幀狂送：實測按住 5.2 秒、拖過三個位置，總共送出 11 次 `CZ_REQUEST_MOVE`，間隔 500 ms（5293、5793、6293……10293 ms）。放開後就沒有再送。
- 實測時，滑鼠在視窗上的真實移動也會改變游標格（例如 6793 ms 那次送出的格子和腳本的點不同），這是正常的。

## 5. 新增選項與測試方法

| 選項 | 說明 |
| --- | --- |
| `--walk-trace FILE` | 每幀寫一行 `frame t_ms dt_ms hero_x hero_z cell_x cell_y walking cam_x cam_z`，事件寫成 `event t_ms ...`（`send move`、`recv move ... hero/after_walk/after_skip`、`pong server ... ping ...`、`test step`）。 |
| `--walk-test "STEP;..."` | 地圖就緒後（線上 `ready()`，離線第 30 幀後）依序送出滑鼠事件：`down X,Y`、`move X,Y`、`up`、`click X,Y`、`wait MS`、`quit`。 |
| `--no-smooth-camera` | 關掉 `Camera.js` 的平滑跟隨，相機直接鎖住主角。 |

量測用的指令（Git Bash，worktree 根目錄）：

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --no-prefs --online --user tester4 --password tester \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --walk-trace on.txt --walk-test "wait 2000;click 900,330;wait 400;click 900,420;wait 400;click 950,380;wait 400;click 900,300;wait 400;click 380,450;wait 400;click 350,380;wait 400;click 380,300;wait 400;click 400,420;wait 3000;quit"
```

按住測試：`--walk-test "wait 2000;down 1000,330;wait 1600;move 640,150;wait 1600;move 300,400;wait 2000;up;wait 2500;quit"`。

trace 檔用一支小 Python 腳本統計：每幀位移 ÷ dt 得到速度，主角減相機目標得到畫面位移，另外列出 `recv move` 前後的位置差。這支腳本放在暫存區，沒有放進 repo。

單元測試 `ro_mouse_walk_test`（`ro_client/tests/mouse_walk_test.cpp`，已加入 CTest）涵蓋：500 ms 計時器和 200 ms 防抖、目標格（不在地面、原地、30 步裁切、不能走的格子、被佔的格子、`checkFreeCell` 搜尋順序）、相機 lerp、`lead`、`RoundTrip`、選取框的四角高度和 uv、貼圖上色、`--walk-test` 腳本解析。

## 6. 程式位置

- `ro_client/src/app/mouse_walk.hpp/.cpp`：`HoldWalk`、`free_cell`、`walk_goal`、`cell_at`、`lead`、`RoundTrip`、`CameraFollow`、`WalkTrace`（`trace()` 取得全域那一份）、`WalkTest`。
- `ro_client/src/app/grid_selector.hpp/.cpp`（純計算：`tint`、`quad`、`shown`）、`grid_selector_draw.cpp`（`draw`，需要 GL）。
- `ro_client/src/app/main.cpp` 的接點：
  - include、三個選項、usage 說明。
  - `Character`：`lead_*` 欄位，以及 `walk()`、`stop()`、`update()` 裡的接續段。
  - `Online`：`move_to` 記錄送出、`zc_notify_time` 記錄 pong 並餵給 `round_trip_`、`zc_notify_playermove` 計算快轉上限並寫 trace、`skip_walk` 新增 `cap_ms` 參數、`walk()` 改成先從目前所在格找路。
  - 主迴圈：宣告 `hold_walk`、`walk_test`、`camera_follow`，`walk_to_cursor` lambda；開頭的 `camera.update` 改用 `camera_follow.position`；`--walk-test` 事件注入；`hero.update` 之後處理按住計時器、相機跟隨、trace；左鍵點地改呼叫 `hold_walk.press`，放開時 `release`；`world.renderer->draw` 之後畫選取框。
- `ro_client/CMakeLists.txt`：新檔案和 `ro_mouse_walk_test`。

## 7. 沒做或沒測到

- `Cursor.ACTION.NOWALK`（不能走的格子顯示「不能走」游標）：本專案還沒有自訂游標，所以沒做。
- `EntityWalk.js` 的 FixPathTime（依伺服器的 moveEndTime 把各段時間等比例調整）沒有移植。`ZC_NOTIFY_PLAYERMOVE` 只有開始時間，現在 client 和伺服器的路徑終點相同，差距在一格以內。
- 伺服器時鐘的漂移本身沒有修：`ServerClock` 仍照 roBrowser，每 10 秒用 pong 重新對齊一次。其他單位的 `ZC_NOTIFY_MOVE` 快轉也還是用這個估計值，上限照 roBrowser（玩家類是整段路徑，其他是一格的時間）。這裡只對主角自己的移動加了上限。
- `onRequestWalk` 在坐下時改成轉向（`CZ_CHANGE_DIRECTION`），以及按住 Shift 只轉向，這兩項不在這次範圍，都沒有做。
- 選取框在游標指著介面時不會刻意隱藏，與 roBrowser 相同，見 §3。
- 實機只測了 prontera、Tester4 走路。沒有測其他地圖、傳送和換地圖時的相機對齊（20 格對齊只有單元測試）。

## 使用者確認（2026-12-06）

使用者在自己的 4K 螢幕（Windows 縮放 150%）上實際操作後回報：「走路畫面不會跳了，150% 下按按鈕走路也都正常」。走路時的畫面跳動、按住左鍵持續走路都已經由使用者確認修好。
