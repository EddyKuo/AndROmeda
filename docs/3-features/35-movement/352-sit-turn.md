# 352 坐著點地面改成轉向

2026-12-18 修正。使用者回報：角色坐下後用滑鼠點地面，角色會站起來，不會像原版一樣只轉向。

## 1. 改了什麼

| 項目 | 做法 | 程式 |
| --- | --- | --- |
| 坐著點地面 | 不走路也不站起來。角色轉向點到的那格，送 `CZ_CHANGE_DIRECTION2`（身體方向與頭的方向） | `ro_client/src/app/client_events.cpp`、`ClientApp::turn_to_cursor`（`ro_client/src/app/client_actions.cpp`）、`Online::change_direction`（`ro_client/src/net/online.hpp`） |
| 按住 Shift 點地面 | 站著時也一樣只轉向，不走路 | 同上，`look_to::click_turns` |
| 坐著按住滑鼠 | 只在按下時轉一次，不會每 500 ms 走路或站起來 | 轉向時不啟動 `hold_walk`；坐下前就按住的話，下一次計時到時停止按住，不站起來（`ro_client/src/app/client_update.cpp`） |
| 身體與頭的方向 | 照 roBrowserLegacy `Entity.js` `lookTo`：目標在 1～3 格方向差以內時先轉頭（頭 1 或 2，身體偏一格），同一邊再點一次才轉身體並把頭轉正；點身體正對的方向會把頭轉正 | `ro_client/src/world/look_to.hpp` |
| 頭的方向畫出來 | 自己的角色多了 `Character::head_direction`，坐著和站著時畫頭的方向；開始走路時歸零（`EntityWalk.js` `walkTo` 設 `headDir = 0`）。收到自己的 `ZC_CHANGE_DIRECTION` 時也更新 | `ro_client/src/world/world.hpp`、`ro_client/src/render/render_world.cpp`、`ro_client/src/net/online_units.cpp` |
| 封包編碼 | `ro::protocol::encode_change_direction(head_dir, server_direction)`，用 `protocol/packets.yaml` 產生的 `CzChangeDirection` | `ro_core/include/ro/protocol.hpp`、`ro_core/src/protocol.cpp` |
| 控制介面 | `state` 的 `hero` 多了 `sitting`、`direction`（圖檔方向，0 朝南、順時針）、`head_direction` | `ro_client/src/app/client_control.cpp`、[MCP 控制介面](../../2-dev/21-client/214-mcp-control.md) |

## 2. 封包

- `CZ_CHANGE_DIRECTION2`：`0x0361`，5 bytes，`<head dir>.W <dir>.B`。
- 來源：rAthena `src/map/clif_shuffle.hpp:4731`，在 `#elif PACKETVER > 20180307` 區塊裡，是整份表最後一個 `0x0361` 定義。`clif.cpp:25841-25842` 先載入 `clif_packetdb.hpp` 再載入 `clif_shuffle.hpp`，後面的定義會蓋掉前面的，所以 PACKETVER 20260219 用的就是這一筆。`protocol/packets.yaml` 的 `CZ_CHANGE_DIRECTION` 和 ro_server 產生的 `CzChangeDirection`（`ro_server/src/RoServer.Protocol/Generated/Packets.g.cs`）也是同一筆。
- rAthena `clif_parse_ChangeDir`（`clif.cpp:11608-11619`）在第 2 和第 4 byte 各讀一個 byte，呼叫 `pc_setdir`（`pc.hpp:1170`，只設定 `ud.dir` 和 `head_dir`），再用 `clif_changed_dir(..., AREA_WOS)` 通知旁邊的人。沒有檢查是否坐著，所以坐著也收；回覆不會送給自己，所以 client 要自己轉。
- 方向：封包的 `dir` 是 rAthena 方向（0 朝北、逆時針），client 的 `Character::direction` 是圖檔方向（0 朝南、順時針）。兩者用同一張表互換（`ro::protocol::sprite_direction`，跟 roBrowserLegacy `PacketStructure.js` `CHANGE_DIRECTION2` 的 `servDirection` 一樣）。
- ro_server 的處理在 `ro_server/src/RoServer.Modules.Network/MapServer.Routes.cs`（`CzChangeDirection`），一樣只設方向並通知旁邊的人。

## 3. 來源

- roBrowserLegacy `src/Engine/MapEngine.js` `onRequestWalk`：坐著（`ACTION.SIT`）或按住 Shift 時，呼叫 `lookTo` 再送 `CHANGE_DIRECTION2`（PACKETVER 20180307 以後），然後直接結束，不會啟動 `walkIntervalProcess` 的 500 ms 計時。
- roBrowserLegacy `src/Renderer/Entity/Entity.js` `lookTo`：方向與轉頭規則。點自己腳下那格時方向是 0（朝南），這裡照做。
- roBrowserLegacy 是 GPL-3.0，只參考行為，程式是自己寫的。

## 4. 跟 roBrowserLegacy 不一樣的地方（沒改）

坐著時點其他東西，這次維持原本的做法：

| 動作 | 這個 client | roBrowserLegacy |
| --- | --- | --- |
| 點魔物 | 先送站起來，再攻擊 | 直接送 `CZ_REQUEST_ACT`（`EntityControl.js` `onMouseDown`） |
| 點地上物品 | 先送站起來，再撿 | 轉向物品，直接送撿取或走過去（`EntityControl.js`） |
| 點 NPC | 只送 `CZ_CONTACTNPC`，不轉向 | 送 `CZ_CONTACTNPC` 之後轉向 NPC，再送 `CHANGE_DIRECTION2`（`EntityControl.js`） |
| Insert | 坐下或站起來 | 一樣 |

- 坐下前就按住滑鼠、坐下後放著不放：roBrowser 會繼續每 500 ms 送 `CZ_REQUEST_MOVE2`，rAthena 坐著時不准移動（`unit_can_move`），所以角色還是坐著。這裡改成停止按住，不送移動，結果一樣（推論：沒有在 roBrowser 實測）。

## 5. 驗證（2026-12-18）

### 單元測試

- `ro_look_to_test`（`ro_client/tests/look_to_test.cpp`）：8 個方向與自己那格、從朝南轉到 8 個方向各自的身體與頭、同一邊點第二次會轉身體、轉 180 度時保留轉頭、所有組合的結果都在目標一格以內、坐著或 Shift 時只轉向不走路。
- `ro_protocol`（`ro_core/tests/protocol_test.cpp`）：`encode_change_direction(2, 5)` 是 `61 03 02 00 05`，方向超過 7 時取 0～7。
- 完整建置後 `ctest` 107 個全過（`ro_packet_lengths_vs_robrowser`、`ro_build_hd_pack_selftest` 因為工作目錄沒有 `upstream/` 而略過）。`--list-modules` 17 個模組、`--list-handlers` 184 個 handler，都沒有錯誤。

### 本機 ro_server 實測

- 環境：獨立 clone 建的 ro_server，連接埠 8590～8592，資料庫 `ro_sitturn`（在 `ro-server-pg-1` 裡，測完已刪除），GM 帳號 `sitgm`，地圖 `prt_fild08` 171,368。腳本 `<work>\par\sitturn\sit_live.py`，用 server MCP `packet_stream` 看 client 送了什麼。
- Insert 坐下（`CZ_REQUEST_ACT2` action 2）後，在角色周圍 8 個方向點地面 10 次：每次只送一個 `0x0361`，例如 `61 03 02 00 00`（頭 2、朝北）、`61 03 00 00 05`（頭 0、朝東南），沒有 `CZ_REQUEST_MOVE2` 也沒有站起來，角色一直坐在 171,368。封包的 `dir` 都等於 client 身體方向換算回 rAthena 方向。
- 坐著按住滑鼠 1.6 秒：只送一個 `0x0361`，沒有移動。
- Insert 站起來（action 3）後按住 Shift 點地面：只送 `0x0361`，不走路。之後不按 Shift 點地面：送 `CZ_REQUEST_MOVE2`，走到 168,369。
- 截圖在 `<work>\par\sitturn\shots\`（`00_sitting.png` 到 `12_shift_click_east.png`，`montage_hero.png` 是各張的角色特寫）。坐著的角色看得出轉向。

## 6. 順便看到的問題（沒改）

- 設定視窗（Alt+O）在預設的 1280×800 視窗裡，框是 x 420、y 160、寬 300、高 692，底部到 852，超出畫面 52 px，最後的「密語視窗」幾列被切掉。`a507acc` 新加的「操作」兩列（`/snap`、`/itemsnap`）本身在畫面裡，y 約 545～600。截圖：`<work>\par\sitturn\shots\20_settings_alt_o.png`。1280×720 時要把視窗拖到 y 28 以內才放得下。推論：加「操作」之前高度約 614，剛好放得下，是這次加列之後才超出。要改的話可以讓視窗開啟時把 y 往上移到放得下，或讓內容可以捲動。
