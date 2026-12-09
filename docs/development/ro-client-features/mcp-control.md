# 客戶端控制介面與 MCP（首版）

`ro_client` 多了一個測試用的控制 socket，外面再接一支 stdio MCP 程式，讓 LLM 能看狀態、送輸入、等事件、截圖。這份文件記錄首版 MCP-01 到 MCP-10 的操作、事件欄位及 2026-12-07 實測結果。 [規格與後續項目](../22-client-mcp-implementation-checklist.md)

## 1. 啟動

控制介面預設關閉，要加 `--control FILE` 才會開：

```sh
# 工作目錄要是 <repo>（assets/ 在那裡）
build/ro_client/Release/ro_client.exe --online --user skilltest1 --password tester --no-prefs \
  --control <tmp>/ro_control.json [--control-mode observe|input] [--event-log <tmp>/events.jsonl]
```

- `--control FILE`：只聽 `127.0.0.1` 的隨機 port。啟動時把 `{"port","token","pid","mode"}` 寫進 FILE，token 每個程序不同（`ro_client/src/control/control_server.cpp`）。
- `--control-mode`：`input`（預設）四項工具都能用；`observe` 拒絕 `input`，只能看。
- `--event-log FILE`：每筆事件另外附加一行 JSON 到 FILE。`--skill-sweep` 沒指定時會自動寫到 `OUT/events.jsonl`（見 §4）。

MCP host 的設定範例（以 `.mcp.json` 為例）：

```json
{ "mcpServers": { "ro-client": {
    "command": "python",
    "args": ["<repo>/tools/ro_client_mcp.py", "--control", "<tmp>/ro_control.json", "--mode", "input"] } } }
```

轉接程式在第一次呼叫工具時才連線，斷線後下次呼叫會重讀 FILE 再連，所以 client 重開後不用重開 MCP。

## 2. 協定與執行緒

- 傳輸：一行一個 JSON。連線後第一行必須是 token，錯了回 `bad_token` 並斷線。一次只服務一條連線，第二條會等前一條斷開。Windows 先用 loopback TCP，和 rustnarok-client `src/control.rs` 的做法相同；Unix socket 還沒做。
- 上限（`control_server.hpp` `Limits`）：一行最多 64 KiB，超過回 `too_long` 並斷線。等主執行緒處理的請求最多 16 個，滿了回 `busy`；主執行緒 10 秒沒回就回 `game_thread_timeout`。`wait_event` 最長 60 秒，截圖最大 4096×4096。
- `state`、`input`、`screenshot` 經有界佇列交給主執行緒。`ClientApp::run_control()` 在每個影格的 `handle_events()` 之前處理（`ro_client/src/app/client_app.cpp`），所以 `input` 推進去的 SDL 事件和真實滑鼠、鍵盤走同一段 `handle_events()`。點擊沿用 `--ui-test` 的 `push_click`／`push_release`（`ro_client/src/world/world.cpp`）。
- 截圖在 `present()` 讀 framebuffer，時間點在畫完之後、swap 之前，回傳的 `frame_seq` 就是這一格。
- `wait_event` 在 socket 執行緒上等事件紀錄，不佔主執行緒。等待期間收到 `{"cmd":"cancel"}` 會結束並回 `cancelled`。

## 3. 工具

| 工具 | 輸入 | 回傳 |
| --- | --- | --- |
| `state` | `fields`（可選）：`canvas` `scene` `hero` `windows`（含 `window_frames`：每個視窗的 x、y、w、h，[window-chrome.md](window-chrome.md)；`window_panels`：各視窗內 `ui::Panel` 的框與按鈕 `[x,y,w,h,action,arg]`；`bag`／`storage`／`cart`：是否顯示、分頁、可見格子的 `index`、`item_id`、數量與中心座標；`equip`：裝備視窗是否顯示，以及穿著的物品在視窗裡那一列的 `index`、`item_id` 與中心座標（`tools/mcp/scenarios/item_tooltip_case.py` 用來把滑鼠移到裝備上）；`amount`：數量框是否開著、`purpose`、格子、「確定」的位置；`npc_links`：NPC 視窗裡可點的連結，含種類、INFO 和點擊座標，[npc-markup.md](npc-markup.md) §5；`trade`：交易是否開著、對方名字、雙方放上的物品與數量、雙方是否按了確定、四個按鈕的位置；`trade_box`／`invite_box`：交易請求框、組隊邀請框是否開著，以及「接受」「拒絕」的位置；`party`：隊名，以及這個 client 記錄的各隊員 HP） `focus` `aim` `units` `chat` `scrollbars` `gps` `hd_textures` `weather` | 畫布邏輯尺寸、實際像素與縮放倍率，地圖、載入中、角色格子／HP／詠唱／`body`（實際畫的職業身體，含坐騎與服裝，[mount-bodies.md](mount-bodies.md)）、`cooldowns`（正在冷卻的技能、全域延遲、物品，[cooldown-fan.md](cooldown-fan.md)），最後一格畫出的視窗（由下到上），文字焦點、滑鼠位置、技能瞄準，畫面上單位的框（邏輯像素）、種類、名稱、格子、`class`、`body`，聊天框最後 10 行（2026-12-08 前讀的是每格都會清空的 `online->chat_lines`，幾乎都是空的），`scrollbars`：清單比一頁長的視窗（`inventory`、`storage`、`cart`、`shop`、`skill`）各一筆，含 `track`、`thumb`、`hit` 三個 `[x,y,w,h]`、`total`、`shown`、`first`、`max_first`、`dragging`（[scrollbar.md](scrollbar.md)），`gps`：GPS 是否執行中（`active`）、是否在等選目的地（`armed`）、`phase`（`off`／`walking`／`kafra_walk`／`talking`／`warping`）、狀態列文字 `status`、最後一則訊息 `last_message`、卡普拉的單位 ID `kafra`、對話進度 `talk_stage`、這段走路的終點 `walk_to`、略過的連結 `skipped_links`、導航路線 `route`（`active`、`arrived`、目的地、目前第幾步、每一步的地圖、座標、類型與名稱），以及小地圖左邊按鈕欄 `minimap_buttons`（每顆的 `name`、`rect`、`lit`，[gps.md](gps.md)），`hd_textures`：`enabled`（HD 材質設定，預設 `false`；`--hd-pack on` 或設定視窗打開才是 `true`）、`packs`（掛上的材質包檔名）、`map_uses_pack`（目前地圖是否讀材質包；設定視窗或 `settings` 指令切換後馬上跟著變）、`textures_from_pack`（這張地圖目前來自包裡的材質數，[hd-texture-pack.md](../hd-texture-pack.md)），`weather`：`enabled`（天氣開關）、`active`（目前畫的天氣，例如 `" snow 160"`，沒有時是空字串，[weather-switch.md](weather-switch.md)），`frame_seq`、`event_seq` |
| `input` | `actions`：1 到 32 個，依序在同一格送出。`click`（x, y, button, clicks, mods）、`down`（x, y, button, clicks, mods）／`up`（x, y, button, mods）（按下／放開，各帶一次滑鼠移動，用來拖曳）、`move`（mods）、`wheel`（dy, mods）、`key`（SDL 按鍵名稱與 mods）、`text`、`say`（聊天列送出，GM 指令也走這裡）。`button` 是 `left`／`right`／`middle`，沒寫就是左鍵；滑鼠動作的 `mods` 是這個動作期間按住的 `shift`／`ctrl`／`alt`，鏡頭操作見 §3.1 | `accepted`、`cursor`（送出前的事件序號）、`frame_seq`。遊戲有沒有照做，要另外用 `wait_event(after_seq=cursor)` 確認 |
| `wait_event` | `after_seq`、`types`、`where`（欄位相等）、`action_id`、`timeout_ms` | `status`：`found`／`timeout`／`evicted`（紀錄滿了，游標後的事件被丟掉）／`map_changed`／`closed`／`cancelled`，以及事件本身 |
| `screenshot` | `crop`（邏輯像素）、`scale` 0.1～1、`native` | PNG。預設是邏輯像素大小，和 `input` 座標一致；`native: true` 改用視窗實際像素。另附 `frame_seq`、`event_seq` |

座標一律是邏輯像素（1280×800 乘上縮放前的尺寸，`ui_scale.hpp`）。`state.units[].box` 可以直接拿來點。

### 3.1 滑鼠按鍵與鏡頭

2026-12-09 起，`input` 的滑鼠動作可以指定按鍵和修飾鍵，用法和真的滑鼠一樣。程式在 `ro_client/src/control/mouse_plan.hpp`，`ClientApp::control_input()`（`ro_client/src/app/client_control.cpp`）把它轉成 SDL 事件後推進 `handle_events()`。

- 每個 `click`／`down`／`up`／`move` 先推一次滑鼠移動，`xrel`／`yrel` 是和上一次控制游標位置的差。鏡頭轉向讀的是 `event.motion.xrel`（`client_events.cpp` 的 `rotating`），所以以前推的移動事件沒有相對位移，右鍵拖曳轉不動鏡頭。
- `mods`：`SDL_PushEvent` 不會改鍵盤狀態，鏡頭卻是看 `SDL_GetModState()`。所以動作前後各推一個自訂 SDL 事件（`SDL_RegisterEvents`），`handle_events()` 收到時先用 `SDL_SetModState()` 按住指定的鍵，動作結束再還原。`key` 動作的 `mods` 還是照舊，只寫在按鍵事件上。
- 鏡頭（`camera_tilt.hpp`）：右鍵 `down` → `move` → 右鍵 `up` 會轉向，每像素 0.4 度，往右 112.5 像素就是 45 度。`move` 加上 `mods: ["shift"]` 時改成上下拖曳調傾角，每像素 0.5 度，範圍 5～89 度。滾輪是縮放，距離乘 0.9 或 1.1，限 100～1500；加 Shift 改成每格傾 5 度。右鍵 `click` 帶 `clicks: 2` 會把轉向拉回最近的整圈，加 Shift 時傾角回 50 度，加 Ctrl 時距離回預設值。
- 拖曳要從沒有視窗的地方開始。按在視窗上時，右鍵不會轉鏡頭（MapControl.js 的規則）。
- `state.canvas.camera` 有目前的 `yaw`、`pitch`、`distance`，可以用來確認鏡頭轉到哪裡。
- 2026-12-09 起（[hd2d.md](hd2d.md)），`state.canvas.camera` 另有這一格實際畫出來的 `view_pitch`、`view_distance`、`fov`、鏡頭中心 `aim`（世界座標 x、y、z）和 `close_up`（NPC 對話特寫是否作用中）；`state.hd2d`（和 `canvas` 一起回傳）列出 HD-2D 各開關（`preset`、`vignette`、`grading`、`tone_map`、`bloom_mips`、`smooth_camera`、`dialog_camera`、`camera_shake`、`fov`，第二階段加 `dof`、`dof_focus`（景深焦點離眼睛的距離）、`ambient_dust`、`ambient_sunbeams`、`ambient_by_map`）；`canvas.camera` 第二階段另有 `close_up_pitch`（特寫依視線選到的俯角，沒有特寫時 -1）、`fade_targets`（遮擋物淡化看幾個點，特寫時 4）、`fade_strength`（淡化目前的強度 0～1）；`state.hero.world` 是角色腳底的世界座標 x、z。沒開 HD-2D 鏡頭選項時，`view_pitch`、`view_distance` 等於 `pitch`、`distance`，`fov` 是 15。實機範例：`tools/mcp/scenarios/hd2d_case.py`；特寫遮擋用 `hd2d_closeup_case.py`，逐步聊天指令加 GPU 計時與時脈用 `hd2d_timing_case.py`（步驟寫 `click X,Y` 時改成點擊）。
- `tools/mcp/scenarios/adapter_check.py` 離線檢查三件事：右鍵拖曳轉 45 度、Shift 拖曳加 Shift 滾輪共傾 15 度、右鍵雙擊（含 Shift）復原。單元測試是 `ro_client/tests/mouse_plan_test.cpp`。

檢查分兩層。轉接程式依工具 schema 逐欄檢查，未知欄位、缺欄位、型別、範圍，以及各 `kind` 能帶哪些欄位，任何一項不符都不送出。client 端再檢查一次座標是否在畫布內、按鍵名稱是否存在。只要有一個動作不合格，整批都不送。

### 3.2 控制指令 `settings`（不是 MCP 工具）

2026-12-09 加入，給測試切換 HD 材質用：設定視窗只有連線模式才有，離線看地圖時沒有地方按。

- 2026-12-10 起也收 `weather`：`{"cmd":"settings","weather":false}`，效果等於按設定視窗的「天氣」那一列，可以和 `hd_textures` 一起送，兩個都沒給或型別不對時回 `bad_input`；回傳多一個 `weather`（[weather-switch.md](weather-switch.md)）。
- 寫法：`{"cmd":"settings","hd_textures":true}`（或 `false`），直接送到控制 socket，例如 `ControlClient.call(...)`。轉接程式的工具清單沒有它，`adapter_check.py` 檢查的 4 個工具不變。
- 只在 `--control-mode input` 下可用，`observe` 會回 `not_allowed`（`control_server.cpp` `Server::commands`，`ro_client/tests/control_test.cpp` 有測）。`hd_textures` 不是 `true`／`false` 時回 `bad_input`。
- 效果等於按設定視窗的「HD 材質」那一列：改 `ClientSettings::hd_textures` 並把設定版本加一，下一格 `update_session()` 套用，目前的地圖馬上換材質（[hd-texture-pack.md](../hd-texture-pack.md#設定視窗即時切換2026-12-09)）。回傳 `{"hd_textures": 目前設定}`；換完了沒有，要在之後的影格讀 `state.hd_textures`。
- 沒加 `--no-prefs` 時，這個改動跟設定視窗一樣會寫回偏好設定的 `Client.hdTextures`（給了 `--hd-pack` 就不寫）。
- 用法範例：`tools/mcp/scenarios/hd_toggle_case.py --mode offline`。

## 4. 事件

| 類型 | 何時記錄 | 主要欄位 |
| --- | --- | --- |
| `map` | 地圖換了（這也會讓等待中的 `wait_event` 回 `map_changed`） | `map` |
| `input` | `input` 被接受 | `actions` |
| `skill_use` | 快捷鍵、技能視窗或腳本呼叫 `Online::use_skill`／`use_skill_ground` | `skill` `name` `level` `target` 或 `cell`、`sent`、`action_id`。client 自己擋下時 `sent:false` 加上 `reason`（`not_connected`／`dead`／`not_learned`） |
| `skill_cast` | ZC_USESKILL_ACK | `delay_ms` `target` `cell` |
| `skill_result` | ZC_ACK_TOUSESKILL（失敗：`cause` `btype` `message`）、ZC_USE_SKILL（`ok` `level`）、ZC_NOTIFY_GROUNDSKILL | `ok` |
| `skill_hit` | ZC_NOTIFY_SKILL | `damage` `count` `level` `action` |
| `skill_cancel` | ZC_DISPEL | 自己的詠唱帶技能 ID，其他單位只記來源 |
| `skill_unit` | 新的地面技能單位（ZC_SKILL_ENTRY） | `id` `unit` `source` `cell` `level` `visible` |
| `effect` | `render_effects()` 處理一筆效果事件 | `id` `unit` `skill` `cell` `rows` `files` `sounds` `instances` `status` |
| `effect_draw` | 該效果第一次走到繪製（延遲到了） | `effect_seq`（對應的 `effect` 序號）、`file`、`delay_ms` |
| `asset_missing` | 效果貼圖、STR、SPR／ACT 讀不到或解不開 | `path` `why` |
| `sound` | 每個排定的音效實際嘗試播放 | `name` `path` `result` `volume` `device` `cell` |
| `sweep_start`／`sweep_row` | `--skill-sweep` 開始，以及每寫一列 `raw.tsv` | `raw.tsv` 的全部欄位 |

`effect.status` 的值：`scheduled` 表示已排程，`no_row` 是 EffectTable 沒有這個 ID，`empty` 是有定義但沒有東西可畫，`no_unit` 是對象已不在畫面。沒開出任何實例時，有音效列記 `sound_only`，交給 TrackEffects 的記 `track_only`，其餘記 `nothing_started`。程式繪製的列沒有檔案，`files` 會記成 `func:名稱`。

`sound.result` 對應 `Audio::play_result()`（`ro_client/src/audio/audio.hpp`）。`played` 表示 stream 已綁到裝置。`missing` 和 `decode_failed` 是找不到檔案、解不開。`volume_zero` 是音效音量設為 0。`throttled_same`、`throttled_max` 對應 SoundManager.js 的 100 ms 同音間隔與 10 個同時播放上限。`no_device` 表示沒有裝置或開了 `--mute`，`stream_failed` 是建立或綁定 stream 失敗。原本的 `bool play()` 行為不變：沒有裝置時一樣回 true。`--trace` 的 `sound` 行尾也會加上這個結果。

### 施放歸因（MCP-04）

協定沒有請求 ID：CZ_USE_SKILL 的回應只帶技能與來源（rathena `clif.cpp` 的 `clif_skillcasting`、`clif_skill_fail`、`clif_skill_nodamage`、`clif_skill_damage`）。所以歸因方式如下（`ro_client/src/net/online_control.cpp`）：

- 每次送出都給一個 `action_id`，15 秒內還沒收到最終回應的算「未結」。
- 自己的回應依技能找最早的未結請求。只有一個候選時記 `attribution: matched`。有多個時記 `uncertain`，並在 `candidates` 列出全部候選。
- 結果、命中、取消和失敗都算最終回應。之後 5 秒內同技能的命中（多段、延遲傷害）記 `after_result`。
- 別人放的技能記 `other`，不給 `action_id`。自己沒按卻出現的（自動施法、物品技能）記 `none`。

15 秒與 5 秒是推論值：取比掃描中看過的詠唱加來回時間更長的長度，沒有出處。

## 5. 回歸腳本（MCP-10）

| 腳本 | 做什麼 |
| --- | --- |
| `tools/mcp/scenarios/adapter_check.py` | 不需要伺服器。離線開 client，用最小的 MCP host 走 stdio，檢查列工具、狀態、壞參數不送輸入、輸入加事件、截圖（含裁切與 native）、逾時、取消、錯 token、observe 模式、client 重開後重連，共 18 項 |
| `tools/mcp/scenarios/skill_case.py` | 本機 rathena（PACKETVER 20260219）。角色離線時把技能寫進 `hotkey` 表的 F1，結束後還原。登入後依序 `@jobchange`、`@allskill`，在角色旁 `@monster`（城鎮直接停止），按 F1、點 `state` 給的怪物框，收集事件並截兩張圖，最後 `@jobchange` 回原職業。`--skills 14:10,...` 可以一次測多招 |
| `tools/mcp/scenarios/mount_case.py` | 本機 rathena。兩個 client 站在同一格，騎乘的 GM 測試帳號依序換職業、`@mount2`（通用坐騎）、`@mount`（職業坐騎），旁觀帳號看著它；每一步比對雙方 `state` 的 `body` 並截圖，結束後還原位置與職業（[mount-bodies.md](mount-bodies.md) §4.3） |
| `tools/mcp/scenarios/npc_links_case.py` | 本機 rathena，帳號 skilltest9。NPC 對話連結（[npc-markup.md](npc-markup.md) §5）與 client 自己的封包長度表（[封包表](../packet-table.md) §7）。先確認 log 寫的是 `packet_lengths_20260219.txt`；普隆德拉解說員選到 [ Tool Shop ]，點 `<NAVI>` 連結，導航視窗打開並排好路線；`@warp` 到 pay_arche，禮品包裝員第二頁有兩個 `<ITEM>` 連結，點第一個打開物品說明。兩段對話都照腳本走到結束並按關閉（0x0146），共 23 項，每步截圖。結束後還原角色位置 |
| `tools/mcp/scenarios/npc_markup_case.py` | 本機 rathena。NPC 對話標籤（[npc-markup.md](npc-markup.md)）。依序和汽水販賣機、普隆德拉解說員、岩石鎮警長助理對話，每個都照腳本走到結束並按關閉（0x0146），共 24 項，每步截圖。twRO 表從 `--appearance` 同一資料夾讀取。結束後還原角色位置 |
| `tools/mcp/scenarios/net_layer_case.py` | 本機 rathena。網路層重構用（[封包表](../packet-table.md)）。兩個帳號，第二個先搬到第一個旁邊。依序檢查登入、選角、進圖的封包，點地面走路，聊天，`/leave` 先問再送（先用 `@party` 建臨時隊伍），對另一位玩家按右鍵選「查看裝備」，共 14 項，每步截圖。結束後還原兩個角色的位置並刪掉臨時隊伍 |
| `tools/mcp/scenarios/memorial_case.py` | 本機 rathena。記憶迷宮視窗（[memorial.md](memorial.md)）。兩個帳號組臨時隊伍站到 e_tower，隊長向守護石預約無限之塔，隊員進場，看 `state` 的 `memorial` 欄位與倒數，隊長按「副本關閉」先問再送 `0x02cf`；兩段 NPC 對話都走到結束並送 `0x0146`，每步截圖。結束後還原位置、隊伍，刪掉臨時隊伍與無限之塔的任務和角色變數，並比對前後資料庫 |
| `tools/mcp/scenarios/window_alpha_case.py` | 本機 rathena。視窗半透明（[window-alpha.md](window-alpha.md)）。打開背包、能力值、裝備、技能、設定，點設定的「視窗不透明度」切到 60%、50%、100% 再回 70%，每步截圖並量各視窗範圍的像素變化，共 4 項。用 `--no-prefs`，不開 NPC 或伺服器視窗 |
| `tools/mcp/scenarios/ui_live_checks_case.py` | 本機 rathena，只用一個帳號（預設 `skilltest1`）。補測[修正列表](../issues/ro-client-fix-list-2026-12-06.md)沒測到的項目：頭上表情與一秒內第二個表情被拒；丟棄、倉庫、手推車、寄信附件的數量框在格子被換掉後不送出；寄信改收件人後擋下；隊伍小視窗血條與離隊只問一次；裝備比較與切換；料理清單；鍛造清單在 `@kick` 自己重連前後都會開步驟視窗；`prt_fild08` 的拉霸機；圖形設定疊在任務視窗上時滾輪不縮放地圖。每步截圖，結束後在離線狀態還原角色欄位、技能、背包、倉庫、手推車、寵物與臨時隊伍 |
| `tools/mcp/scenarios/two_account_case.py` | 本機 rathena，兩個帳號（預設 `skilltest3`、`skilltest4`），兩人站在普隆德拉相鄰兩格。交易：A 用 `/trade` 送出請求（0x00e4），B 在請求框按接受（0x00e6），雙方都收到 0x01f5 並打開交易視窗；A 把一疊物品拖進交易視窗，數量框開著時用 `@delitem`／`@item` 換掉同一格，按「確定」什麼都不送，顯示「物品已經變動，請重新操作」；換成新的那疊放 3 個，送出 0x00e8、收到 0x00ea，B 看到同一件物品 ×3（0x0b42）；按「取消」送出 0x00ed，雙方都收到 0x00ee、視窗關閉，A 拿回 5 個。隊伍：A `@party` 建隊、`/invite` B，B 在邀請框按加入；A 從隊伍選單打開 B 的小視窗，B `@heal -3000`，A 這邊的 HP 和小視窗血條跟著變，補回後也跟著回來；B、A 依序從選單離隊（0x0100），B 離隊後 A 的小視窗跟著消失。共 22 項，每步雙方截圖。結束後在離線狀態還原兩個角色的欄位、背包與成就紀錄（加入隊伍會完成成就 220005），並刪掉臨時隊伍 |
| `tools/mcp/scenarios/scrollbar_case.py` | 本機 rathena，只用 skilltest1。捲軸拖曳（[scrollbar.md](scrollbar.md)）：背包放 54 種雜物後拖滑塊、移到視窗外放開、點軌道翻頁；技能視窗清單頁（技能樹頁會捲時也測）；Amatsu Trader 商店的購買清單，最後按「取消」送出 `0x09d4`。依 `state` 的 `scrollbars` 判斷，每步截圖，共 39 項。結束後在離線狀態還原位置、背包和技能，並和快照比對 |
| `tools/mcp/scenarios/gps_case.py` | 本機 rathena，只用 skilltest3。GPS 自動尋路（[gps.md](gps.md)）：小地圖按鈕欄新舊對照、點地面取消、從導航視窗搜尋目的地後只走路到 prt_fild08、卡普拉傳送到 payon 再走進 pay_fild08、Zeny 0 時腳本關窗並停止。依 `state` 的 `gps` 和 client log 判斷，每步截圖，共 27 項。結束後在離線狀態還原地圖、格子、Zeny 和背包，並和快照比對 |
| `tools/mcp/scenarios/gps_maze_case.py` | 本機 rathena，SkillTest1（GM）。GPS 穿過迷宮森林的同圖傳點到 prt_maze03，以及世界地圖「點擊：傳送」送出 `@warp` 後換到 prontera（[gps.md](gps.md) §7）。依 `state` 的 `gps`、`scene` 和 `window_panels` 判斷，結束後離線還原 18 張表並比對；`--skip-maze` 只測世界地圖 |
| `tools/mcp/scenarios/command_menu_case.py` | 本機 rathena，SkillTest3。小地圖旁的「指令」按鈕與選單（`/navi` 直接執行、`/w` 填入聊天框、選完自動關閉），以及快捷列拖曳（[gps.md](gps.md) §8）。依 `minimap_buttons`、`window_panels`、`focus`、`window_frames` 判斷，結束後離線還原 18 張表並比對 |
| `tools/mcp/scenarios/terrain_case.py` | 不需要伺服器。固定地圖、格子、鏡頭、`--no-prefs`、1280×800，滑鼠固定在角落。每個案例拍全畫面、實際像素、中心裁切，再拍一次 `--no-models` 的純地形 |
| `tools/mcp/scenarios/hd_toggle_case.py` | `--mode offline` 不需要伺服器，用 `settings` 指令（§3.2）切換；`--mode online` 用本機 rathena，只用 skilltest1，`@warp` 到 `prontera`、`veins`，Alt+O 點「HD 材質」那一列。HD 材質 關 → 開 → 關 → 開，每步截圖、讀 `state.hd_textures`、client.log 的切換毫秒數和行程記憶體，再多切幾次看記憶體會不會一直長（[hd-texture-pack.md](../hd-texture-pack.md#設定視窗即時切換2026-12-09)）。連線前後對角色資料做快照並還原比對 |
| `tools/mcp/scenarios/weather_switch_case.py` | `xmas` 的雪。`--mode offline` 用 `settings` 指令切換，另外跑一次 `--no-weather` 啟動；`--mode online` 用 skilltest2，Alt+O 點「天氣」那一列，再測開關關著時打 `/weather rain`。每步讀 `state.weather` 並截圖，連線前後對角色資料做快照並還原比對（[weather-switch.md](weather-switch.md)） |

每份 `report.json` 都記 commit、完整指令、事件序列、PNG 檔名與各階段結果。

## 6. 2026-12-07 實測

- 單元測試：`ro_control_test`（JSON、事件等待規則、loopback 伺服器的 token／模式／上限／取消）與 `ro_audio_result_test`（缺檔、解碼失敗、音量 0、同音節流、無裝置）。`ctest` 55 項全過，`--list-modules` 與 `--list-handlers` 檢查都通過。
- `adapter_check.py`：18/18 通過。控制介面在畫布縮放 1.5 與 2 下都實際跑過，狀態與截圖尺寸都對得上。
- `skill_case.py`，skilltest1 在 prt_fild05 對波利放冰箭術 Lv10。F1 後 `aim` 顯示冰箭術，點怪物後依序記到：
  - `skill_use`（action_id 1）、`skill_cast`（matched，詠唱 2004 ms）
  - 詠唱效果 60（`func:LockOnTarget`）與 54（`ring_blue.tga` ×3），同一格首次繪製；`ef_beginspell.wav` 為 `played`
  - `skill_hit`（matched，570 傷害）、效果 26（`func:BoltRain`）、`ef_icearrow3.wav` 為 `played`
  - 10 次命中各有 `_hit_fist*.wav` 和 `poring_damage.wav`，最後是 `poring_die.wav`，全為 `played`；沒有 `asset_missing`
  - 結束後 `hotkey` 已無該列，職業還原為 4046，角色已離線
- `terrain_case.py`：prt_fild05 河邊斷崖（坡面與牆面在同一畫面）和 Payon 石牆兩個案例都拍到了，截圖已人工看過。

## 7. 還沒做到的

- 「聽得到」要人工確認。事件只能證明 stream 已綁到裝置。
- 使用者回報的無聲技能還沒有具體 ID。拿到後用 `skill_case.py --skills` 跑，結果記在這裡。
- 伺服器拒絕、取消詠唱、兩個角色同時放同一招這幾種歸因情境還沒實測。地面單位、缺素材、延遲效果的實機案例也還沒跑。
- `--skill-sweep` 寫 `events.jsonl` 的部分只編譯過，還沒在掃描中實跑（規則是不整批重測，等下次補測時一起看）。
- 沒有和實際的 MCP host 對接過，目前只用腳本模擬 host。
- Unix socket、三種輸入（真實／`--ui-test`／控制命令）的視窗與焦點對照、像素比對還沒做。MCP-11 到 MCP-20 都在後續清單。
