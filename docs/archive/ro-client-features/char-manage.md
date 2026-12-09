# char-manage 交接：Doram 角色、改名、換欄位、設定存檔、斷線回登入

分支 `feature/ro-client-char-manage`。延續 [login-screens.md](login-screens.md)（登入與選角）和 [session-hud.md](session-hud.md)（斷線自動重連），這一輪做了四件事：

1. 建立角色可以選種族，人類或喵族（Doram，職業召喚師 4218）。
2. 選角畫面多了「變更名稱」和「移動」（換欄位）。
3. 設定、視窗位置、相機距離和自訂快捷鍵存到使用者資料夾，下次啟動時讀回；命令列參數優先。另外新增快捷鍵設定視窗。
4. 進遊戲後斷線，可以選擇回到登入畫面（`--on-disconnect login`）。預設仍是自動重連。

畫面外觀沿用本專案的面板樣式，沒有用官方介面圖。

## 1. Doram 角色建立

### 依據

| 項目 | 出處 |
| --- | --- |
| 種族與職業 | `upstream/roBrowserLegacy/src/UI/Components/CharCreate/CharCreateCommon.js` `RACE = { HUMAN: 0, DORAM: 4218 }`。`create()` 送出 `_model.entity.job`，人類是 0，喵族是 4218（`upstream/rathena/src/common/mmo.hpp` `JOB_SUMMONER = 4218`）。 |
| 20260219 用的版本 | `CharCreate.js` 版本表對到 `CharCreatev4`。`CharCreatev4/CharCreatev4.js` 設定 `hasRace: true`、`gridHairstyle: true`。 |
| 髮型、髮色範圍 | V4 用格狀清單，不用 `CAP` 表。`CharCreatev4.html` 的 `#human_male`／`#human_female` 各有髮型 1～23，`#doram_male`／`#doram_female` 各有 1～6，髮色 `#0_color`～`#8_color` 兩個種族共用（0～8）。V3 的 `CAP` 是人類 1～29、髮色 0～8，喵族 1～6、髮色 0～7，V4 不會用到。**跟上一輪不同**：上一輪照 `CAP` 讓人類髮型可選到 29，這一輪改成照 V4 的 1～23。 |
| 換種族時 | `CharCreateCommon.js` `updateRace`：`_curhead = 1`，`updateCharacterGrid('race', …)` 把 `head` 設回 1。這裡同樣把髮型重設為 1，髮色超出新範圍時夾到上限。 |
| 預設值 | `cleanup()`（V4）：人類、髮型 1、髮色 0。性別沿用上一輪的做法，預設帳號性別。 |
| 文字 | twRO `msgstringtable` 3016「人類」、3018「喵族」、3020／3021 種族說明（`applyRaceMessages` 用 `DB.getMessage(3017 - 1)` 這種寫法，ID 就是表的列號）。 |
| 封包 | 跟上一輪相同，`CH_MAKE_CHAR` 0x0a39 的 `job` 欄位（offset 31，4 bytes）送 4218。`upstream/rathena/src/char/char_clif.cpp` `chclif_parse_createnewchar`（PACKETVER ≥ 20151001 直接讀 `p->job` 和 `p->sex`）。 |
| 伺服器端 | `upstream/rathena/src/char/char.cpp` `char_make_new_char`：只接受 `JOB_NOVICE`（`allowed_job_flag & 1`）和 `JOB_SUMMONER`（`& 2`），預設值 3（`upstream/rathena/conf/char_athena.conf` 的註解寫「renewal default」）。召喚師改用 `start_point_doram`（`lasa_fild01,48,297`）和 `start_items_doram`。 |

職業名稱：`ro_client/src/windows/status_window.cpp` `job_name` 加了 4218「召喚師」（twRO msgstringtable 3019 的說法）。

### 程式位置

- `ro_client/src/login/char_manage_ui.hpp`／`.cpp`（新檔）：`Race`、`job_of`、`hair_range`、訊息 ID 常數、改名結果對照。
- `ro_client/src/login/login_screen.cpp`：建立面板加上「種族」兩個按鈕和說明文字，預覽紙娃娃改用 `job_of(race_)`。`make_char` 送出對應的職業。

## 2. 角色改名與換欄位

roBrowserLegacy 沒有做這兩個功能（`upstream/roBrowserLegacy/src/Engine/CharEngine.js` 檔尾寫著 `TODO: Add support for captcha, rename, changeslot and pincode.`），所以封包照 rathena，介面流程是本專案自己設計的。

### 封包（PACKETVER 20260219 Main）

出自 `upstream/rathena/src/common/packets.hpp`，長度跟 `upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js` 對過（0x08fc 30、0x08fd 6、0x08d4 8、0x0b70 可變長度）。

| 號碼 | 名稱 | 結構 |
| --- | --- | --- |
| 0x08fc | CH_REQ_CHANGE_CHARACTERNAME（rathena 叫 `PACKET_CH_REQ_CHANGE_CHARNAME`，PACKETVER ≥ 20111101） | CID.L（2）、new_name[24]（6） |
| 0x08fd | HC_ACK_CHANGE_CHARACTERNAME | result.L（2） |
| 0x08d4 | CH_REQ_CHANGE_CHARACTER_SLOT | slot_before.W（2）、slot_after.W（4）、remaining.W（6） |
| 0x0b70 | HC_ACK_CHANGE_CHARACTER_SLOT（`PACKETVER_MAIN_NUM >= 20201007`，舊版是 0x08d5） | len.W、reason.W（4）、moves.W（6） |

`CHARACTER_INFO` 尾端的三個欄位（`upstream/rathena/src/char/char.cpp` `char_mmo_char_tobuf`，記錄內 offset）：

- 140 `bIsChangedCharName`（int16）：`rename` 欄位為 0 時是 1。
- 166 `chr_slot_changeCnt`（int32）：`char_move_enabled` 關閉時是 0；`char_moves_unlimited` 開啟時是 1；其餘情況是 `moves` 欄位的值。
- 170 `chr_name_changeCnt`（int32）：`rename` > 0 時是 1，否則是 0。

`remaining` 欄位：roBrowserLegacy 註解寫成 `<unk>.W`，rathena `chclif_parse_moveCharSlot` 也沒有讀它。這裡送該角色剩下的移動次數（推論）。

### 伺服器實際行為（照 rathena 程式與實測）

- **改名**：`char_rename_char_sql` 要求 `char.rename` > 0，否則回 1（「已經改過名」）。新角色的 `rename` 預設是 0，所以本機伺服器上的角色預設都不能改名，選角畫面顯示「角色名稱可變更(0)」，按鈕也是停用的。改名成功後 `rename` 減 1。在隊伍或公會中的角色，依 `char_rename_party`／`char_rename_guild`（預設 no）回 6 或 5。
  - PACKETVER ≥ 20111101 時，`chclif_parse_ackrename` 直接從 0x08fc 拿新名字，不需要先送 0x028d（CH_REQ_IS_VALID_CHARNAME）檢查。
  - 新名字跟舊名字相同時直接回 0，不會扣次數。
  - 成功後 rathena 會重送 082d／006b／09a0 角色清單，畫面上的名字就是從這份清單更新的。
- **換欄位**：`chclif_parse_moveCharSlot` 要求 `char_move_enabled`，而且 `char_moves_unlimited` 開啟或 `moves` > 0。新角色的 `moves` 預設 0，所以本機預設也不能換欄位。目標欄位已經有角色、而且 `char_movetoused: yes`（預設）時，兩個角色會互換。成功回 reason 0、扣 1 次，再重送角色清單；失敗回 1。
- Hercules 的做法不同：成功後送 `HC_ACK_CHARINFO_PER_PAGE`，不是整份清單（`upstream/Hercules/src/char/char.cpp` `char_parse_char_move_character`）。這裡只對 rathena 實測過。

### 介面流程

- 選角畫面的右側面板顯示 msgstringtable 2025「角色欄位可變更(%d)」和 2026「角色名稱可變更(%d)」，按鈕列多了一排：2165「變更名稱」、2164「移動」。次數為 0 時按鈕停用。預約刪除中的角色不能改名。
- 改名：輸入框 → 確認框（1213「請問你要把角色名更改為 '%s'嗎?」）→ 送出 0x08fc。結果 0 顯示 1214「角色名已成功的更改了」，其他結果照下表顯示。
- 換欄位：按「移動」後進入選目標模式。畫面上方出現提示框，原欄位加框並標「移動中」。點目標欄位後跳出 2016「確定要移動嗎?」，確定才送出 0x08d4。Esc 或「取消」可以退出選目標模式。失敗時顯示 2017「角色欄位移動失敗了」。
- 改名結果對照（`char_manage_ui.cpp` `rename_failed_message`）：結果的意思照 rathena `chclif_rename_response` 的註解，對到哪一列訊息是依 twRO 表裡的 `MSI_` 名稱判斷的（推論）。

| result | rathena 註解 | 訊息 ID（MSI 名稱） |
| --- | --- | --- |
| 1 | 已經改過名 | 1218 MSI_ALREADY_CHANGED_NAME |
| 2 | 使用者資料不正確 | 1219 MSI_NOTREGISTED_USER |
| 3 | 改名失敗 | 1215 MSI_CHANGE_NAME_FAILURE |
| 4 | 名字已有人使用 | 1220 MSI_DUPLICATED_CHAR_NAME |
| 5 | 需要先退出公會 | 2022 MSI_FAILED_RENAME_BELONGS_TO_GUILD |
| 6 | 需要先退出隊伍 | 2023 MSI_FAILED_RENAME_BELONGS_TO_PARTY |
| 7 | 名字太長 | 2027 MSI_FAILED_RENAME_OVER_LENGTH |
| 8 | 含有不允許的字元 | 2028 MSI_FAILED_RENAME_PREVENTNAM |
| 9 | 禁止改名 | 2029 MSI_FAILED_RENAME_FORBIDDEN |
| 10 及其他 | 不明錯誤 | 2024 MSI_FAILED_RENAME_UNKOWN |

### 程式位置

- `ro_core/include/ro/char_manage.hpp`、`ro_core/src/char_manage.cpp`（新檔）：上面四個封包的 encode／decode，以及 `CharAddons`（`decode_char_addons`、`decode_list_addons`）。
- `ro_core/include/ro/char_select.hpp`、`ro_core/src/char_select.cpp`：`CharEntry` 多了 `addons`，清單和新建角色都會解出來；`CharSession` 新增 `rename`、`move_slot`，`poll()` 多兩種事件 `renamed`、`slot_moved`。
- `ro_core/tests/char_select_test.cpp`：新增 `test_char_manage`，檢查位元組配置。
- `ro_client/src/login/login_screen.cpp`：`ask_rename`、`start_move`、`ask_move`，事件處理和畫面。`--login-script` 新增可點的控制項：`rename`、`move`、`move-cancel`（按 `move` 後，`slotN` 是選目標），建立畫面有 `human`、`doram`。

## 3. 設定存檔與快捷鍵

### roBrowserLegacy 存了哪些東西

`upstream/roBrowserLegacy/src/Core/Preferences.js` 把每一組設定以 JSON 存進 `localStorage`，key 就是組名（`Preferences.get(key, defaults, version)`）：

- `Audio`（`src/Preferences/Audio.js`）：`BGM.play`、`BGM.volume`、`Sound.play`、`Sound.volume`（音量 0～1，預設 0.5）。
- `Map`（`Map.js`）：`fog`、`aura`（0／1／2）、`effect`、`lightmap`、`miss` 等。
- `Camera`（`Camera.js`）：`smooth`、`zoom`。
- `Graphics`（`Graphics.js`）、`Controls`（`Controls.js`）、`UI`（`UI.js`）：本 client 大多沒有對應功能。
- `ShortCutControls`（`ShortCutControls.js`）：每個快捷鍵有 `init`（預設組合鍵）和 `cust`（使用者設定，沒有就是 false）。
- 各視窗用自己的元件名稱當 key，存 `x`、`y` 等欄位，例如 `ShortCutOption.js` 的 `Preferences.get('ShortCutOption', {x: 300, y: 300})`，`Inventory/InventoryCommon.js` 存 `x`、`y`、`width`、`height`、`show`、`tab` 等。

### 這個 client 存的項目

檔案：`SDL_GetPrefPath("ro-research", "ro_client")` 底下的 `preferences.ini`。在 Windows 上是 `%APPDATA%\ro-research\ro_client\preferences.ini`，不會寫進 repo。格式是一行一個 `組.名稱=值`，`#` 開頭是註解。

| key | 對應 | 備註 |
| --- | --- | --- |
| `Audio.BGM.play`、`Audio.BGM.volume`、`Audio.Sound.play`、`Audio.Sound.volume` | Audio.js | 音量照 roBrowserLegacy 存 0～1，設定視窗內部用 0～100 |
| `Map.aura`、`Map.fog` | Map.js | |
| `Client.shadows`、`Client.mapEffects` | 本專案自己的開關（設定視窗的「地面陰影」「地圖特效」） | |
| `Camera.distance` | 對應 Camera.js 的 `zoom`，但單位不同 | 存本 client 的相機距離（100～1500） |
| `ShortCutControls.<名稱>` | ShortCutControls.js 的 `cust` | 只存有改過的；空值代表清除（N/A） |
| `Window.<元件>.x`、`.y` | 各視窗的 Preferences | 名稱盡量用 roBrowserLegacy 的元件名：`Inventory`、`WinStats`、`SkillList`、`Equipment`、`Party`、`Friends`、`Guild`、`CartItems`、`Storage`、`Quest`、`PetInformations`、`HomunInformations`、`MercenaryInformations`、`Emoticons`、`Option`、`CommandHelp`、`ShortCutOption` |

- 什麼時候寫入：設定視窗或 `/bgm` 等指令改了設定時、在快捷鍵視窗按「套用」時，以及離開遊戲迴圈時（視窗位置、相機距離）。
- 什麼時候讀取：進入遊戲迴圈時讀設定與快捷鍵，建立視窗後讀位置。位置會夾在畫面內，至少保留左上角可見。背包有存檔位置時，就不再自動放到右上角。
- **命令列優先**：`--no-bgm`、`--aura`、`--no-fog`、`--no-shadows`、`--no-map-effects`、`--distance` 有給的話，檔案裡的值不會覆蓋，而且結束時也不會把命令列的值寫回檔案，檔案保留原本的值。實作是在 `parse` 記下所有出現過的 `--` 旗標（`Options::given`）。
- 沒有存的：視窗開關狀態（roBrowserLegacy 的 `show`）、視窗大小、商店／NPC／交易這類每次自動置中的視窗、小地圖開關、登入畫面。視窗開關不存，是為了不跟 `--inventory`、`--status` 這類測試旗標衝突，屬於本專案的選擇。

### 快捷鍵自訂

roBrowserLegacy 有這個功能：`src/UI/Components/ShortCutOption/ShortCutOption.js`，從 Esc 選單開啟（`src/UI/Components/Escape/Escape.js`）。這裡照它的規則做：

- 點選某個快捷鍵的欄位後，按下新的組合鍵（Alt／Ctrl／Shift 單獨按不算，`onKeyDown` 忽略 16／17／18）。按 Esc 是清除，顯示 `N/A`。
- 新組合鍵已經被別的快捷鍵使用時，那個快捷鍵改成這個快捷鍵原本的組合鍵（`tempMatch`，等於兩者互換）。
- 「套用」寫入並存檔（`applySettings` → `ShortCutControls.save()`），「重設」把全部改回預設（`resetKeysToDefault`），「取消」放棄還沒套用的變更（`cancelSettings`）。還沒套用的項目以黃字顯示。
- 生效方式照 `src/Controls/BattleMode.js` `getKeyTable`：有 `cust` 就用 `cust`，不再理會 `init`。實作上，按下的組合鍵如果是某個快捷鍵的自訂鍵，就先換成它的預設鍵，再交給原本的按鍵處理；按下的是某個已經改過的快捷鍵的預設鍵，就忽略（`KeyBindings::translate`）。聊天輸入中、寵物／生命體改名框、數量輸入框和 NPC 對話開著的時候不轉換。
- 可以改的項目：`ShortCutControls.js` 裡本 client 有做的功能，包括 `F1_1`～`F1_9`（快捷列第一排）、`Inventory`、`PushCart`、`Guild`、`PetInfo`、`Emotions`、`Equipment`、`WinStats`、`SkillList`、`Friends`、`Party`、`HomunInfo`、`MercInfo`、`Quest`、`Sit`，另外加上本專案自己的 `Option`（Alt+O）、`CommandHelp`（Alt+/）、`Minimap`（Ctrl+Tab）。
- 開啟方式：設定視窗（Alt+O）最下面的「快捷鍵設定…」。這個 client 沒有 Esc 選單。

### 程式位置

- `ro_client/src/app/preferences.hpp`／`.cpp`（新檔）：`Preferences`（讀寫檔案）、`load_settings`／`store_settings`、`restore_windows`／`store_windows`。
- `ro_client/src/app/key_bindings.hpp`／`.cpp`（新檔）：`KeyCombo`、`KeyBindings`（快捷鍵表、`translate`、讀寫）。
- `ro_client/src/ui/shortcut_window.hpp`／`.cpp`（新檔）：快捷鍵設定視窗。
- `ro_client/src/game_windows.*`：多了 `bindings`、`translate_key`、`placements()` 和快捷鍵視窗。`--ui-test` 新增兩個步驟：`key COMBO`（例如 `key Alt+E`，用 `SDL_PushEvent` 送出，所以會經過快捷鍵轉換）和 `drag X1 Y1 X2 Y2`。`open shortcut` 可以直接開快捷鍵視窗。
- `ro_client/src/settings_window.*`：多了「快捷鍵設定…」按鈕。
- `ro_client/src/app/main.cpp` 接點：選項、讀取設定、視窗位置清單與 `save_prefs`、設定變更時存檔、按鍵轉換、離開時存檔。
- `ro_client/tests/preferences_test.cpp`（新的 CTest `ro_preferences_test`）。

## 4. 進遊戲後斷線

roBrowserLegacy 的行為：map socket 意外關閉時，`src/Network/NetworkManager.js` `onClose` 呼叫 `UIManager.showErrorBox('Disconnected from Server.')`。按確定（或 Enter／Esc）後執行 `GameEngine.reload()`（`src/UI/UIManager.js`），回到伺服器清單或登入畫面（`src/Engine/GameEngine.js` `reload` → `onReload`），需要重新登入。它沒有自動重連。

做法：新增 `--on-disconnect reconnect|login`，**預設仍是 `reconnect`**（上一輪的自動重連）。保留預設的理由：自動重連是 session-hud 那一輪已經實測過的行為，其他測試流程（例如 `--disconnect-test`）也依賴它；roBrowserLegacy 的做法改成選項提供。

`--on-disconnect login` 的行為：

- 斷線時在同一個視窗開啟登入畫面，先跳出「與伺服器的連線中斷。」和斷線原因（文字是本專案自己寫的，roBrowserLegacy 是英文的 `Disconnected from Server.`），按確定後是空白的登入表單。
- 登入、選角（可以選別的角色）之後，直接連 map server，沿用重連時的重建流程（`Online` 重建、各視窗重設、換地圖、主角外觀重建）。
- 在登入畫面關閉視窗或腳本 `quit` 時，結束程式。
- 登入畫面播 `01.mp3`；回到地圖時，主迴圈會依設定重新建立地圖音樂。
- `--on-disconnect-script STEPS`：給這個登入畫面用的 `--login-script`，測試用。

程式：`ro_client/src/app/reconnect.hpp`／`.cpp` 新增 `use_login_screen`、`window_closed`（有設定時 `lost()` 不排程重試，改由 `update()` 呼叫登入畫面）。`login_screen.hpp` 的 `LoginScreenOptions` 多了 `initial_message`。`main.cpp` 只加了設定 callback 和檢查 `window_closed` 兩處。

## 5. 新增的選項

| 選項 | 行為 |
| --- | --- |
| `--prefs FILE` | 改用指定的設定檔（測試用，避免動到使用者資料夾） |
| `--no-prefs` | 不讀也不寫設定檔 |
| `--on-disconnect reconnect\|login` | 斷線後自動重連（預設），或回到登入畫面 |
| `--on-disconnect-script STEPS` | 回到登入畫面時使用的 `--login-script` |

## 6. 實測（2026-12-05，本機 rathena，帳號 tester）

截圖放在暫存資料夾，沒有放進 repo。測建立、改名、換欄位時都是另建測試角色，Tester 本身沒有改名、也沒有移動。

1. **Doram 建立**：在欄位 2 選「喵族」、髮型 3、髮色 1、女性，名稱 `DoramT1`。建立畫面的預覽是喵族女性紙娃娃，說明文字是 3021 的喵族介紹。log 是 `make "DoramT1" slot 1 hair 3 colour 1 sex 0 job 4218`，伺服器回 HC_ACCEPT_MAKECHAR（char 150005）。選角格子和右側面板顯示「Lv 1 召喚師」，地圖 `lasa_fild01`，HP/SP 40/11。DB：`class 4218, hair 3, hair_color 1, sex F, last_map lasa_fild01 48,297`。
2. **改名**：一開始畫面顯示「角色欄位可變更(0)　角色名稱可變更(0)」，兩個按鈕都停用，符合 rathena 預設（`rename`、`moves` 都是 0）。用 DB 把這個測試角色的 `rename`、`moves` 設成 1 後重新登入，顯示 (1)／(1)。
   - 改成 `Tester`：確認框是 1213「請問你要把角色名更改為 'Tester'嗎?」，伺服器回 result 4，顯示 1220「其它使用者已先使用過這角色名了，請使用別的角色名」。
   - 改成 `DoramR1`：伺服器回 result 0，顯示 1214「角色名已成功的更改了」。重送的清單裡名字已更新，「角色名稱可變更」變成 0，按鈕停用。DB：`name DoramR1, rename 0`。
3. **換欄位**：按「移動」後，畫面上方出現「請選擇要移到的欄位（欄位 2 →）」，原欄位標「移動中」。點欄位 8 後出現「確定要移動嗎?（欄位 2 → 8）」，確定後伺服器回 reason 0、moves 0，角色出現在欄位 8。DB：`char_num 7, moves 0`。
4. **換到已有角色的欄位**：另建人類測試角色 `SwapT1`（欄位 3，也順便確認人類建立照常運作），把 DoramR1 的 `moves` 設成 1，再從欄位 8 移到欄位 3。伺服器回 reason 0，DB 變成 DoramR1 `char_num 2`、SwapT1 `char_num 7`，兩者互換（`char_movetoused: yes`）。
5. **設定存檔**（`--prefs` 指到暫存檔，用 SwapT1 進 `iz_int04`）：
   - `--ui-test` 依序：開設定視窗，把霧關掉，開快捷鍵視窗，把「背包」改成 Alt+I（截圖中該列是黃字、欄位顯示 Alt + I），按套用，把快捷鍵視窗拖到 (500, 300)，按 Alt+I（背包打開），再按 Alt+E（背包沒有關，代表預設鍵已停用）。log 有三次 `preferences: saved`（關霧、套用、離開）。
   - 檔案內容包含 `Map.fog=false`、`ShortCutControls.Inventory=Alt+I`、`Window.ShortCutOption.x=500`、`Window.ShortCutOption.y=300`，而且沒有 `Audio.BGM.play`（因為有給 `--no-bgm`）。
   - 第二次加上 `--aura 0` 啟動：log 是 `preferences: 17 window position(s)`，快捷鍵視窗出現在 (500, 300)，Alt+I 可以打開背包。設定視窗的 99 級光環顯示「關閉（/aura2）」（命令列優先），霧顯示「關」（來自檔案）。結束後檔案裡仍是 `Map.aura=1`，沒有被 `--aura 0` 覆蓋。
   - 手動把檔案裡的 `Window.Option` 改成 (60, 300)、`Window.Inventory` 改成 (600, 200) 再啟動，兩個視窗都出現在那兩個位置。
   - 沒有給 `--prefs` 的離線執行（`--map prontera`）會寫到 `%APPDATA%\ro-research\ro_client\preferences.ini`。確認後已刪除這個測試用的資料夾。
6. **斷線回登入**（`--on-disconnect login --disconnect-test 4`，用 SwapT1 進遊戲）：斷線後出現登入畫面，訊息框是「與伺服器的連線中斷。／disconnected: --disconnect-test closed the socket」，下面是空白的登入表單。腳本輸入帳號密碼、在選角畫面選 DoramR1 後開始遊戲，log 是 `reconnect: entered again from the login screen as "DoramR1"`。30 秒時的截圖是 DoramR1（召喚師）站在 `lasa_fild01 (48, 297)`，HUD 顯示 online，周圍有 10 個單位。
7. **在回到的登入畫面關閉**（`--on-disconnect-script "until:message;click:ok;quit"`）：log 是 `login screen: window closed`，程式正常結束（exit 0）。
8. **預設行為沒變**：不給 `--on-disconnect` 的 `--disconnect-test 4`，log 是 `reconnect: try 1/6 in 3 s`、`reconnect: logged in again on try 1`，跟上一輪相同。
9. `ctest`：15 個全部通過（包含新的 `ro_preferences_test`，`ro_char_select` 也多了改名、換欄位的檢查）。

DB 還原：測試角色 DoramR1（150005）和 SwapT1（150006）都用 client 先預約刪除，再用 DB 把 `delete_date` 改成過去的時間，最後在選角畫面正式刪除（生日留空，result 1）。`inventory` 裡這兩個角色已沒有資料。`char` 表 account 2000000 只剩 Tester，用 `mariadb-dump` 比對測試前後的 INSERT 內容完全相同（class 0、base_level 5、base_exp 292、zeny 0、prontera 156,191、hp 63、sp 15、rename 0、moves 0、delete_date 0、online 0）。`login` 的 group_id 0、state 0、unban_time 0。

## 7. 還沒做的部分

- 改名前的名稱檢查（0x028d CH_REQ_IS_VALID_CHARNAME／0x028e）沒有使用。20111101 之後 rathena 不需要它，官方 client 的實際流程沒有查證。
- 改名結果和訊息的對應是依 `MSI_` 名稱推論的，沒有官方 client 或 roBrowserLegacy 可對照。
- 換欄位失敗（reason 1）：介面會擋住次數為 0 和超出欄位數的情況，所以另加 `--login-script` 的 `rawmove:F,T` 步驟，略過介面檢查直接送 `CH_REQ_CHANGE_CHARACTER_SLOT`。2026-12-06 用 tester4（`moves` 0）實測：`--online --user tester4 --password tester --char-select --login-script "until:chars;wait:1000;rawmove:0,5;until:message;..."`，送出 `0x08d4`（8 bytes），收到 `0x0b70`（8 bytes），log 為 `move result 1, moves left 0`，畫面跳出「角色欄位移動失敗了」。伺服器拒絕的條件是 `char_moves_unlimited` 關閉且 `moves` ≤ 0（`upstream/rathena/src/char/char_clif.cpp` `chclif_parse_moveCharSlot`）。DB 的 `char_num` 仍是 0、`moves` 仍是 0。
- Hercules 換欄位後送的 `HC_ACK_CHARINFO_PER_PAGE`（0x0b72）沒有處理。
- 視窗開關狀態、視窗大小、背包分頁沒有存（見 §3）。Graphics、Controls、UI 這幾組 roBrowserLegacy 設定，本 client 沒有對應功能，所以也沒有存。
- 背包等視窗標題列右邊的提示（例如「Alt+E」）不會跟著自訂快捷鍵改變。
- 快捷列只能改第一排的 F1～F9（`F1_1`～`F1_9`）。`ShortCutControls.js` 的 `F2_*`～`F4_*`、`ChatRoom`、`WorldMap`、`ShortCuts`、`BasicInfo`、`HomunState`、`MercState`、`ChatSize`、`SkillBarSize`、`Bank`、`ClanChat`、`Achievement` 和巨集／旗標，本 client 沒有對應功能，所以不列出。
- 斷線回登入時，帳號欄是空的。roBrowserLegacy 的 WinLogin 有「記住帳號」，這裡沒有做。

## 8. 查過的來源

都是本機的唯讀 clone，這一輪沒有用到網路資料：

- `upstream/roBrowserLegacy/src/UI/Components/CharCreate/CharCreate.js`、`CharCreateCommon.js`、`CharCreatev4/CharCreatev4.js`、`CharCreatev4/CharCreatev4.html`
- `upstream/roBrowserLegacy/src/Engine/CharEngine.js`、`GameEngine.js`、`MapEngine.js`
- `upstream/roBrowserLegacy/src/Network/NetworkManager.js`、`src/Network/PacketVerManager.js`、`src/Network/Packets/packets2025_len_main.js`
- `upstream/roBrowserLegacy/src/UI/UIManager.js`、`src/UI/Components/Escape/Escape.js`、`src/UI/Components/ShortCutOption/ShortCutOption.js`、`src/UI/Components/Inventory/InventoryCommon.js`
- `upstream/roBrowserLegacy/src/Core/Preferences.js`、`src/Preferences/*.js`、`src/Preferences/AGENTS.md`、`src/Controls/BattleMode.js`
- `upstream/rathena/src/char/char_clif.cpp`（`chclif_parse_createnewchar`、`chclif_parse_ackrename`、`chclif_rename_response`、`chclif_parse_reqrename`、`chclif_parse_moveCharSlot`、`chclif_moveCharSlotReply`）、`upstream/rathena/src/char/char.cpp`（`char_make_new_char`、`char_rename_char_sql`、`char_mmo_char_tobuf`）、`upstream/rathena/src/common/packets.hpp`、`upstream/rathena/src/common/mmo.hpp`、`upstream/rathena/conf/char_athena.conf`
- `upstream/Hercules/src/char/char.cpp`（`char_parse_char_move_character`）、`upstream/Hercules/src/char/packets_hc_struct.h`
- twRO `data/msgstringtable.csv`（`data.grf`）
