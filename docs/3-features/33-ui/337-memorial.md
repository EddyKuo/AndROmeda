# 337 記憶迷宮（副本）視窗

分支 `feature/memorial`，2026-12-08。

## 1. 問題

rathena 建立、等候、計時、刪除副本時都會送封包給隊伍，可是 client 原本一個都沒處理：看不到副本名稱、排隊順序、還剩多少時間，也沒辦法從介面刪掉副本。

## 2. 封包

PACKETVER 20260219 的最後長度，是在 rathena 的 docker 映像裡把 `upstream/rathena/src/map/clif_packetdb.hpp` 和 `clif_shuffle.hpp` 一起編譯、取最後一次註冊的值得到的。結果和 `upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js` 一致。

| ID | 方向 | 長度 | 內容 | rathena 出處 |
| --- | --- | --: | --- | --- |
| `0x02cb` ZC_MEMORIALDUNGEON_SUBSCRIPTION_INFO | 收 | 65 | 名稱 61B、等候順序 W | `clif_instance_create`（`upstream/rathena/src/map/clif.cpp:18792`） |
| `0x02cc` ZC_MEMORIALDUNGEON_SUBSCRIPTION_NOTIFY | 收 | 4 | 等候順序 W（`0xffff` 表示沒有順序） | `clif_instance_changewait`（同檔 `:18818`） |
| `0x02cd` ZC_MEMORIALDUNGEON_INFO | 收 | 71 | 名稱 61B、限制時間 L、進場期限 L（都是 Unix 秒數，0 表示沒有） | `clif_instance_status`（同檔 `:18840`） |
| `0x02ce` ZC_MEMORIALDUNGEON_NOTIFY | 收 | 10 | 類型 L、時間 L | `clif_instance_changestatus`（同檔 `:18874`），類型見 `upstream/rathena/src/map/instance.hpp:48` `e_instance_notify` |
| `0x02cf` CZ_MEMORIALDUNGEON_COMMAND | 送 | 6 | 指令 L，只有 3（`COMMAND_MEMORIALDUNGEON_DESTROY_FORCE`）有作用 | `clif_parse_MemorialDungeonCommand`（同檔 `:18897`），`upstream/rathena/src/map/packets_struct.hpp:3686`，指令值見 `upstream/rathena/src/map/clif.hpp:729` |

封包名稱取自 `upstream/roBrowserLegacy/src/Network/PacketRegister.js:409-412`。roBrowserLegacy 只有封包結構，沒有對應的介面元件（`src/UI/Components/` 底下沒有 MemorialDungeon），所以行為改參考 rustnarok-client 的 `src/events.rs`（`MapEvent::Instance*`，約 4582 行）和 `src/ui/memorial.rs`（MIT OR Apache-2.0）。

`0x02ce` 的類型：

| 類型 | 意思 | client 做什麼 |
| --: | --- | --- |
| 0 | 進場期限變了（有人進去時 `instance_stopidletimer` 送 0） | 更新進場期限，視窗留著 |
| 1 | 超過限制時間 | 聊天列顯示 msgstringtable 1346，關掉視窗 |
| 2 | 沒在期限內進場 | 1347，關掉視窗 |
| 3 | 隊長按了刪除 | 1348「記憶迷宮已刪除」，關掉視窗 |
| 4 | 建立失敗 | 1333「記憶迷宮 '%s'創立失敗」（填副本名稱），關掉視窗 |

rathena 在每次讀完地圖、送出 ZC_NOTIFY_ACTORINIT 之後會重送目前的副本狀態（`clif_loadConfirm` 呼叫 `clif_instance_info`，`upstream/rathena/src/map/clif.cpp:19999-20009`），所以換地圖時 client 不清掉資料。

`0x02cf` 在以下情況會被 rathena 忽略：玩家人在副本地圖裡、正在交易、已死亡（`clif_parse_MemorialDungeonCommand`），或不是隊長、副本設成不可刪除（`instance_destroy_command`，`upstream/rathena/src/map/instance.cpp:850`）。

## 3. 做法

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/windows/memorial_data.hpp/.cpp` | 解碼四個 ZC 封包、組 `0x02cf`、倒數文字、視窗要顯示的幾行字（`MemorialData`），沒有 GL，可以單獨測 |
| `ro_client/src/windows/memorial_window.hpp/.cpp` | 視窗（`MemorialWindow`，用 `ui::Panel` 畫） |
| `ro_client/src/app/client_modules.cpp` | `MemorialModule`：登記四個 ZC 封包、把要送的封包、聊天訊息、trace 送出去，視窗的點擊與繪製 |
| `ro_client/src/app/module_check.cpp` | `--list-modules` 的 probe |
| `ro_client/src/app/client_control.cpp` | 控制介面 `state` 多一個 `memorial` 欄位 |
| `ro_client/tests/memorial_test.cpp` | 單元測試（ctest `ro_memorial_test`） |

封包走模組（`ClientModule`）登記，不是 `RO_ONLINE_HANDLER`：新功能都這樣放，`Online` 的 handler 表不用改，所以 `ro_client/tests/packet_handlers_expected.txt` 沒有變；`ro_client/tests/modules_expected.txt` 各階段加上 `memorial`。繪製放在最上層（`draw` 最後一個），`contains`、`mouse_down`、`wheel` 依規定是 `draw` 的反向，所以排第一個。

### 3.1 視窗內容

標題是 msgstringtable 1336「記憶迷宮」。內容：

- 等候中（收到 `0x02cb`）：「%s 等候中」（1337）、「等候順序 : N」（1342，`0xffff` 時不顯示這行）。
- 建立好（收到 `0x02cd`）：
  - 第一行：進場期限還在跑時寫「%s 開放進場」（1338），進場期限是 0 時寫「%s 進行中」（1339）。推論：rathena 在沒人進去時才跑進場期限（`instance_startidletimer`），有人進去就清掉（`instance_stopidletimer`）；rustnarok-client 一律顯示 1339。
  - 「迷宮任務限制時間: 3小時 59分 56秒」（1344 加倒數）。
  - 「4分 56秒 時間內未進場時所申請之迷宮就會刪除」（1343）。
  - 「副本關閉」按鈕（3270）。
- 倒數每秒重畫一次，以本機 Unix 時間計算（client 和伺服器在同一台機器上）。格式是「N小時 N分 N秒」：有小時才寫小時，有小時或分鐘才寫分鐘，秒一定寫，0 時顯示「0秒」。單位取 2851「%d小時」、1807「分」、1808「秒」。推論：官方視窗的數字格式不在 msgstringtable 裡，rustnarok-client 也是自己組的。
- `^RRGGBB` 色碼拿掉（同 rustnarok-client `plain`）。

### 3.2 互動

- 視窗只在兩個時候自己打開：預約副本（`0x02cb`）和副本建好（第一個 `0x02cd`），跟 rustnarok-client `events.rs` 的 InstanceCreate、InstanceStatus 呼叫 `show_memorial` 一樣。之後同一個副本的更新（等候順序、進場期限、每次換地圖重送的 `0x02cd`）只在視窗開著時重畫，關著就不打開，也不搶焦點。2026-12-12 以前是每個更新都重新打開，驗收時蓋在生命體技能視窗上，點「使用」點到了「副本關閉」（見 2026-12-12 修正（未公開） AA）。
- 關閉鈕或 Esc 把視窗收起來；正在問「副本關閉？」時，Esc 先當成「取消」。`/memorial` 可以叫回來。
- 按「副本關閉」先在視窗裡問「副本關閉？」，按「確定」才送 `0x02cf` 3，按「取消」不送任何東西。rustnarok-client 是跳出訊息框，問句也是用按鈕本身的字，因為表裡沒有對應的問句。
- 等候中沒有「副本關閉」按鈕（rustnarok-client 也是 `made_up()` 之後才有）。

### 3.3 控制介面

`state` 的 `memorial` 欄位：沒有副本時是 `null`；有的話是 `phase`（`waiting`／`made`）、`name`、`place`、`time_limit`、`idle_limit`、`time_left`、`idle_left`、`lines`（視窗上的字）、`visible`、`asking`、`buttons`（`destroy`、`yes`、`no` 的螢幕座標）。

## 4. 測試

### 4.1 單元測試

`ro_client/tests/memorial_test.cpp`：用照 rathena 寫法排出來的位元組測四個解碼器（含 60 字元名稱、長度不足、ID 不對）、`0x02cf` 的 6 個位元組、倒數格式、色碼、各類型的聊天訊息、等候→建立→有人進入→刪除的狀態變化，以及視窗：等候中沒有刪除鈕、按刪除先問、取消不送、確定才送、關閉後下一個封包再出現、刪除後消失。

### 4.2 實測（2026-12-08）

腳本 `tools/mcp/scenarios/memorial_case.py`，本機 rathena，帳號 `skilltest3`（隊長，char_id 150011）與 `skilltest4`（隊員，150012）。副本選無限之塔（`upstream/rathena/npc/instances/EndlessTower.txt`，e_tower 81,105「Tower Protection Stone」）：只要求隊伍有 2 人上線，沒有等級限制。

1. 兩個角色離線時，在 `party` 表加一列臨時隊伍 `MemorialCase`，兩人的 `party_id` 設成它，位置搬到 e_tower 75,108／77,108（腳本自己把人送到 75,108）。
2. 隊長點 NPC，按下一頁，選「Generate dungeon」，收到 `0x02cb`（等候順序 1）和兩次 `0x02cd`，按關閉送出 `0x0146`。視窗顯示「Endless Tower 開放進場」、限制時間約 4 小時、進場期限約 5 分鐘。
3. 隊員點 NPC，選「Enter the Endless Tower」，進到 1@tower，伺服器送 `0x00b6`，按關閉送 `0x0146`。兩邊都收到 `0x02ce` 類型 0，第一行改成「進行中」，進場期限那行消失。
4. 4 秒後再讀一次，限制時間確實減少。
5. 隊長（在副本外）按「副本關閉」，視窗問「副本關閉？」，此時沒送 `0x02cf`；按「確定」送出 `0x02cf`，收到 `0x02ce` 類型 3，聊天列出現「記憶迷宮已刪除」，視窗消失。隊員被送出 1@tower（回到儲存點 prt_fild08）。
6. 還原：兩人的位置與 `party_id` 改回原值，刪掉隊員的任務 60200、60201 與角色變數 `etower_timer`、`etower_partyid`（無限之塔進場時腳本設的），刪掉臨時隊伍。腳本前後各查一次資料庫並比較。

等候中的畫面沒有拍到：rathena 在 `instance_create` 裡送完 `0x02cb` 就立刻檢查並建立地圖（`instance_subscription_timer(0,0,0,0)`，`upstream/rathena/src/map/instance.cpp:699-700`），同一個 tick 接著送 `0x02cd`，視窗來不及畫出等候狀態。等候畫面由單元測試涵蓋，實測只確認 trace 有「memorial: reserved Endless Tower place 1」。

### 4.3 結果

`memorial_case.py` 26 項全部通過，資料庫前後一致（`report.json` 的 `db_restored` 為 true）。截圖放在執行時給的 `--out` 資料夾（這次是 `<tmp>/memorial_case/`，沒有進 repo），都人工看過：

| 截圖 | 看到什麼 |
| --- | --- |
| `2_leader_made.png` | 隊長畫面：「Endless Tower 開放進場」「迷宮任務限制時間: 3小時 59分 55秒」「4分 55秒 時間內未進場時所申請之迷宮就會刪除」、「副本關閉」按鈕 |
| `3_member_made.png` | 隊員畫面同樣的視窗（隊伍封包） |
| `4_member_inside.png` | 隊員在 1@tower：「Endless Tower 進行中」，進場期限那行不見了 |
| `6_countdown.png` | 隊長畫面 4 秒後，限制時間繼續往下數 |
| `7_ask.png` | 按「副本關閉」後視窗多出「副本關閉？」與「確定」「取消」 |
| `8_destroyed.png` | 按「確定」後視窗消失，聊天列「記憶迷宮已刪除」 |
| `9_member_out.png` | 隊員回到 prt_fild08，視窗消失 |

隊長 client 的 trace（`client_leader.log`）依序是：`<- 0x02cb`、`<- 0x02cd` 兩次（第一次限制時間是 0，接著 `instance_startkeeptimer` 補上）、`-> 0x0146`、`<- 0x02ce`（類型 0）、`<- 0x02cd`、`-> 0x02cf`、`<- 0x02cd`（隊員被送出後進場期限重新開始）、`<- 0x02ce`（類型 3）。

第一次執行時腳本漏了隊員收到 `0x00b6` 後按關閉（那時 NPC 腳本已經結束，伺服器端沒有留下等待中的對話），補上後重跑，上面是第二次的結果。兩次結束後都已還原。

## 5. 還沒做的

- 公會、氏族、個人副本也會送同樣的封包，這次只測了隊伍副本。
- 多個副本同時排隊時 `0x02cc` 順序的變化沒有實測（本機只有一組隊伍）。
- 視窗外觀是本專案自己的樣式，沒有使用官方的圖。
