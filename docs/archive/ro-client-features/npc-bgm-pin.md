# npc-bgm-pin 交接：NPC 背景音樂與音效、PIN 碼圖形鍵盤

分支 `feature/ro-client-npc-bgm-pin`。

## 1. NPC 指定的背景音樂與音效

### 封包（PACKETVER 20260219）

| 號碼 | 名稱 | 結構 | 出處 |
| --- | --- | --- | --- |
| 0x0b8c | ZC_PLAY_NPC_BGM | type.W、len.W、playType.B、bgm[]（以 NUL 結尾，長度不固定） | `upstream/rathena/src/map/packets_struct.hpp`（`PACKETVER_MAIN_NUM >= 20220504`） |
| 0x07fe | ZC_PLAY_NPC_BGM（舊版） | type.W、bgm[24] | 同上（`PACKETVER >= 20091201` 的分支） |
| 0x01d3 | ZC_SOUND | type.W、name[24]、act.B、term.L、AID.L（35 bytes） | 同上 |

- 20260219 用的是 0x0b8c。roBrowserLegacy 只定義了舊的 0x07fe（`upstream/roBrowserLegacy/src/Network/PacketStructure.js` `PACKET.ZC.PLAY_NPC_BGM`），長度表裡 0x0b8c 是 -1（`upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js`），但沒有對應的解析函式。這裡兩個號碼都接。
- rathena 的 `clif_playBGM`（`upstream/rathena/src/map/clif.cpp`）固定送 `playType = 0`，註解是「TODO: implement, send loop for the time being」。所以 0 代表循環播放，其他值的意義不明。這裡一律循環（`Bgm` 本來就會循環），trace 會印出 playType。
- 0x01d3 由 `clif_soundeffect` 送出，`term` 固定是 0。`soundeffect` 指令的 AID 是玩家自己（`upstream/rathena/src/map/script.cpp` `BUILDIN_FUNC(soundeffect)` 傳入的是 `*sd`）。

### 行為（對照 `upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js`）

- `onBGM`：名稱不是以 `.mp3` 結尾（不分大小寫）就補上 `.mp3`，再交給 `BGM.play`。`BGM.play`（`upstream/roBrowserLegacy/src/Audio/BGM.js`）遇到含 `bgm` 的字串會取第一個 `\w+\.mp3`，所以 `bgm\125.mp3` 會變成 `125.mp3`。這裡用 `npc_media::npc_bgm_file` 補副檔名，再套用上一輪的 `ro::bgm_file_name`，最後呼叫 `Bgm::play`。同一首歌正在播的話不會重播。
- `onSound`：act 0、1 播一次（`SoundManager.play(fileName)`，音量 1，再乘偏好設定的 0.5），act 2 停掉同名音效（`SoundManager.stop(filename)`）。JS 沒有用到 `term`，也沒有依 NPC 位置調整音量，這裡也一樣。其他 act 值只寫進 trace。
- NPC 指定的 BGM 會一直播到換地圖。換地圖時 `Bgm::enter_map` 改播該地圖的音樂。roBrowserLegacy 是在每次地圖載入完成時（`MapRenderer.js` `onMapComplete`）呼叫 `BGM.play`，所以在同一張地圖內傳送也會換回地圖音樂；這裡的 `enter_map` 只在地圖名稱改變時才換曲，同地圖傳送後會繼續播 NPC 指定的那首。

### 程式位置

- `ro_client/src/ui/npc_media.hpp`、`npc_media.cpp`（新檔）：`npc_media::decode_npc_bgm`、`decode_sound`、`npc_bgm_file`，以及 `NpcMedia`（`handle()` 收封包，`play()` 在主迴圈播放）。
- `ro_client/src/audio/audio.hpp`、`audio.cpp`：新增 `Audio::stop(name)`，停掉同名的所有串流並回傳停了幾個。
- `ro_client/src/app/main.cpp` 接點：`Online` 多了成員 `npc_audio`；`handle()` 多了三個 `case`；音效處理段（`online->sound_events` 之後）呼叫 `online->npc_audio.play(bgm.get(), audio, now, options.trace)`。斷線重連時 `Online` 會整個重建，佇列也跟著清空。
- 注意：這段音效處理和既有的打擊音效一樣，位在 `if (online && db)` 區塊內，所以沒有外觀表（`--appearance`）時不會播。

### trace

`--trace` 會多印出：

- `npc bgm "<原字串>" type <playType> -> <檔名>`，接著是 `Bgm` 原有的 `bgm play <路徑>`（`--mute` 時結尾會加 `(no device)`）
- `npc sound <檔名> act <n> unit <AID>`，結尾 `(no device)`（靜音但檔案有讀到）或 `(skipped)`（檔案不存在或受同音效 100 ms／10 個的上限擋下）
- `npc sound <檔名> stop (<n> playing)`

注意：`--mute` 在 ro_client 的意思是**不開音效裝置**（`ro_client/src/audio/audio.cpp` 建構子），不是開了裝置再把音量調成 0。WAV 照樣會讀取和解碼，BGM 也照樣會檢查檔案是否存在，所以 trace 能確認要播的是哪個檔案。

### 測試用 NPC

`server/npc/ro_client_bgm_test.txt`（新檔，保留在 repo 當測試資產）：`prontera,158,193` 的「BGM Tester#roc」。第一頁執行 `playBGM "101"` 和 `soundeffect "humming.wav", 0`，第二頁執行 `playBGM "bgm\\125.mp3"` 和 `soundeffect "humming.wav", 2`。

這個檔案**不在** `server/docker-compose.yml` 的掛載清單裡，伺服器啟動時不會載入，也不會動到既有的 `ro_client_test.txt`。要測的時候：

```
docker cp server/npc/ro_client_bgm_test.txt ro-research-server-rathena-1:/rathena/npc/custom/ro_client_bgm_test.txt
# 帳號暫時改成 GM 99，然後在遊戲裡：
@loadnpc npc/custom/ro_client_bgm_test.txt
# 測完：
@unloadnpc BGM Tester#roc
docker exec ro-research-server-rathena-1 rm /rathena/npc/custom/ro_client_bgm_test.txt
```

### 實測（2026-12-05，帳號 tester／角色 Tester，本機 rathena docker）

1. 暫時把 `login.group_id` 改成 99，`--chat-test "@loadnpc npc/custom/ro_client_bgm_test.txt"`。rathena log：`[Status]: NPC file 'npc/custom/ro_client_bgm_test.txt' was loaded.`
2. `ro_client --online ... --mute --trace --npc-test "BGM Tester" --screenshot-frame 900`，trace 摘要：
   ```
   bgm map prontera -> 08.mp3
   bgm play C:/Program Files (x86)/Gravity/RagnarokOnline/BGM/08.mp3 (no device)
   [map] -> 0x0090 (7)
   npc say: playBGM "101" and soundeffect "humming.wav", 0.
   [map] <- 0x0b8c (9)
   [map] <- 0x01d3 (35)
   npc bgm "101" type 0 -> 101.mp3
   bgm play C:/Program Files (x86)/Gravity/RagnarokOnline/BGM/101.mp3 (no device)
   npc sound humming.wav act 0 unit 2000000 (no device)
   npc say: playBGM "bgm\\125.mp3" and soundeffect "humming.wav", 2.
   [map] <- 0x0b8c (17)
   [map] <- 0x01d3 (35)
   npc bgm "bgm\125.mp3" type 0 -> 125.mp3
   bgm play C:/Program Files (x86)/Gravity/RagnarokOnline/BGM/125.mp3 (no device)
   npc sound humming.wav stop (0 playing)
   ```
   0x0b8c 的長度 9 = 5 + `"101"` + NUL，和 `clif_playBGM` 的算法一致。act 2 停掉的數量是 0，因為 `--mute` 沒有裝置，也就沒有正在播的串流。
3. `--chat-test "@unloadnpc BGM Tester#roc"`，接著從容器刪掉檔案。之後再用 `--npc-test "BGM Tester"` 登入，已經找不到這個 NPC（視野內單位從 13 個變回 12 個）。
4. `group_id` 已改回 0。

## 2. PIN 碼圖形數字鍵盤

### 選擇：(a) 登入改在視窗開好之後執行

`run()`（`ro_client/src/app/main.cpp`）原本的順序是「登入 → 讀外觀表 → 開視窗」，現在改成先開視窗。開視窗的程式整段搬進 `open_window` lambda，內容沒有改。連線模式下，登入改由 `login_on_screen`（`ro_client/src/login/login_screen.cpp`）負責：

- `ro::net::select_character` 在 `std::async` 背景執行緒執行，主執行緒一邊處理事件，一邊畫「登入中：<帳號>」狀態框，框裡是最新 6 行登入 log（同時照樣印到 stderr）。
- char server 要 PIN 時，背景執行緒透過新的 `Account::ask_pincode_keypad(what, state, seed)` 把要求交給畫面，然後等 `std::promise`。畫面依 state 開出鍵盤，按下確定就回傳 4 位數字；按取消、Esc 或關掉視窗就回傳空字串，`select_character` 會因此丟出錯誤並結束。
- 登入途中關掉視窗：先放棄還沒回答的 PIN，等背景執行緒結束後，不進入地圖，直接結束程式。
- 找不到字型時退回舊做法：直接執行 `select_character`，PIN 由 console 輸入（`ask_pincode_on_console`）。
- `--pincode-console`：維持舊順序（先登入、後開視窗，PIN 由 console 輸入）。
- 斷線重連（`Reconnect`）沒有改，仍然沿用第一次登入時通過的 PIN，不會再跳出鍵盤。

`ro_core` 的改動（`ro_core/include/ro/net.hpp`、`ro_core/src/net.cpp`）：

- `Account` 新增 `ask_pincode_keypad`。設定之後就優先用它，取代 `ask_pincode`。
- state 3（PIN 過期）原本一定要同時給 `--pincode` 和 `--new-pincode`；現在設定了 `ask_pincode_keypad` 時，缺的部分會分別用 state 1（舊 PIN）和 state 4（新 PIN）來問。這個流程沒有實測（理由見 §2 結尾）。

### 鍵盤（`ro_client/src/login/pincode_pad.hpp`、`pincode_pad.cpp`）

對照 `upstream/roBrowserLegacy/src/UI/Components/PincodeWindow/PincodeWindow.js` 和 `PincodeWindow.css`：

| 項目 | roBrowserLegacy | 這裡 |
| --- | --- | --- |
| 按鍵位置 | `.btn.num1`～`num9` 排成 3×3，`num0` 在 `num1` 正下方，`.numReset` 在 `num0` 右邊（`PincodeWindow.css`） | 同樣的十個位置加上重設鍵，尺寸自訂（按鍵 64×44，間距 8） |
| 數字排列 | `setUserSeed(seed)` 得到 `_keypad = generateKeypad(seed)`；`shuffleUsingKeypad` 把數字 `keypad[loc]` 的按鍵移到第 `loc` 個位置 | 第 n 個位置顯示 `ro::protocol::pincode_keypad(seed)[n]` |
| 按下數字 | `keyNum` 加上明碼數字 | 同上，最多 4 位 |
| 加密 | `encryptPincode`：每個數字 x 換成 `_keypad[x]` | 沿用上一輪的 `encode_pincode_*`，用伺服器的 seed 加密（不是畫面用的 seed） |
| 重設鍵 | `clearPin()` 加上 `advanceVisualSeed()`（`seed = 0x881234 + seed * 0x3498`，32-bit），重新排列 | 同上 |
| 新 PIN | 新 PIN 和確認欄位分開輸入，換欄位時呼叫 `advanceVisualSeed` | state 2、4、5 顯示「新 PIN」和「再輸入一次」兩欄；第一欄按「下一步」後換欄並重新排列，兩次不同時清空確認欄並重新排列 |
| 長度 | 4 到 6 位 | 剛好 4 位（rathena `PINCODE_LENGTH`，封包欄位也只有 4 bytes） |

外觀是本專案自己設計的：沿用 `ui::window` 的深色面板，目前欄位用金色框，已輸入的位數畫成白色方塊，確定鍵綠色、取消鍵紅色，滑鼠移到按鍵上會變亮。除了點擊，也支援 Enter（確定）和 Esc（取消）。鍵盤刻意不接受實體數字鍵，因為打亂按鍵位置就是為了防止側錄鍵盤（推論，roBrowserLegacy 同樣只能用點的）。

### 離線測試選項 `--pincode-ui-test SEED[:STATE[:DIGITS]]`

不連線，開視窗後顯示一個假的 HC_SECOND_PASSWD_LOGIN（STATE 預設 1，SEED 可以寫 `0x` 開頭的十六進位）。如果給了 DIGITS，每 10 個 frame 自動點一下「目前顯示該數字的按鍵」，最後按確定（新 PIN 模式會輸入兩輪），然後印出會送出的 wire 數字，以及 rathena `char_pincode_decrypt` 會還原成什麼。兩者一致時 exit code 是 0，否則是 1。可以搭配 `--screenshot` 和 `--screenshot-frame`（這裡的 frame 指這個畫面自己的 frame）。

### 實測

```
$ ro_client --pincode-ui-test 12345:1:1357 --screenshot pin_enter.bmp --screenshot-frame 45
pincode-ui-test: seed 12345 state 1 (PIN required), one field
pincode-ui-test: visual seed 12345, keys by slot (0, then 1-9): 1 3 5 9 7 2 6 8 4 0
pincode-ui-test: click 1 (slot 0 at 46, 280)
pincode-ui-test: click 3 (slot 1 at 46, 124)
pincode-ui-test: click 5 (slot 2 at 118, 124)
pincode-ui-test: click 7 (slot 4 at 46, 176)
pincode-ui-test: OK -> accepted
pincode-ui-test: PIN 1357 -> wire 3928 (CH_SECOND_PASSWD_ACK 0x08b8), rathena char_pincode_decrypt -> 1357
exit 0

$ ro_client --pincode-ui-test 0xfffe:4:2580 --screenshot pin_create.bmp --screenshot-frame 75
pincode-ui-test: seed 65534 state 4 (no PIN yet; a new one must be set), new PIN and confirmation
pincode-ui-test: visual seed 65534, keys by slot (0, then 1-9): 1 3 7 5 6 0 8 4 9 2
...
pincode-ui-test: OK -> next field
pincode-ui-test: visual seed 891267332, keys by slot (0, then 1-9): 1 7 3 9 6 8 5 4 2 0
...
pincode-ui-test: PIN 2580 -> wire 7091 (CH_MAKE_SECOND_PASSWD 0x08ba), rathena char_pincode_decrypt -> 2580
exit 0
```

- 按鍵排列、wire 數字和 `advanceVisualSeed` 之後的 seed，另外用 Python 照 `PincodeWindow.js` 的 `generateKeypad` 重算過，結果一致：seed 12345 → `[1,3,5,9,7,2,6,8,4,0]`，`1357` → `3928`；seed 65534 → `[1,3,7,5,6,0,8,4,9,2]`，`2580` → `7091`；下一個 seed 是 891267332 → `[1,7,3,9,6,8,5,4,2,0]`。
- 截圖：第一張是單欄模式，4 位都已輸入，滑鼠停在「7」上；第二張是新 PIN 模式，第一欄已滿，第二欄輸入到第 2 位，按鍵已經重新排列過。
- 實機（pincode 關閉）：一般登入（走 `login_on_screen`）和 `--pincode-console` 都正常進入 prontera (156, 191)。trace 裡 char server 送出 `0x08b9 (12)` 之後直接是 `0x0066`、`0x0ac5`，沒有跳出鍵盤（沒有 `login screen: keypad` 這行）。
- `ctest`：12/12 通過。離線 `--map prontera` 也照常啟動。

### 伺服器開啟 PIN 的實測（2026-12-05，合併後）

合併進 `feature/ro-client-systems` 之後，暫時把 `server/conf/char_conf.txt` 的 `pincode_enabled` 改成 `yes`、重啟 rathena 容器，用帳號 tester4（account 2000003，原本沒有 PIN）測了四次：

| 測法 | trace | 結果 |
| :-- | :-- | :-- |
| `--new-pincode 1357`（還沒有 PIN） | `0x08b9` → `char: no PIN yet; a new one must be set` → `-> 0x08ba` → `0x08b9` → `PIN passed` | 進入 prontera 160,191；DB 的 `login.pincode` 變成 `1357`，`pincode_change` 有值 |
| `--pincode 2468 --pincode-console`（錯的 PIN） | `0x08b9` → `PIN required` → `-> 0x08b8` → `0x08b9` → `char: wrong PIN` | console 再問一次；stdin 是空的，程式結束 |
| `--pincode 1357`（對的 PIN） | `0x08b9` → `PIN required` → `-> 0x08b8` → `0x08b9` → `PIN passed` | 進入 prontera |
| 不給 PIN（圖形鍵盤） | `PIN required` → `login screen: keypad for state 1` | 視窗跳出 PIN 鍵盤，數字依伺服器 seed 打亂（截圖確認），沒有實際點按 |

測完把 tester4 的 `pincode` 清空、`pincode_change` 設回 0，`char_conf.txt` 用 `git checkout` 改回 `no`，再重啟 rathena。

### 圖形鍵盤點按的實測（2026-12-05，第五輪合併後）

`--login-script` 新增 `pin:DIGITS`：在開著的鍵盤上依畫面位置點數字，再按確定（新設定時點兩輪），走的是和滑鼠相同的 `PincodePad::click`。暫時把 `server/conf/char_conf.txt` 改成 `pincode_enabled: yes`、`pincode_changetime: 1`，重啟 rathena，用 tester4 測：

| 測法 | trace | 結果 |
| :-- | :-- | :-- |
| 還沒有 PIN：`pin:2580` | `keypad for state 4` → `pin 2580 -> OK` → `-> 0x08ba` → `PIN passed` | 進入 prontera；DB `login.pincode` 是 `2580` |
| 輸錯再輸對：`pin:1111`、`pin:2580` | `-> 0x08b8` → `wrong PIN` → `keypad for state 8` → `-> 0x08b8` → `PIN passed` | 第二次進入 prontera |
| PIN 過期：DB 把 `pincode_change` 改成 3 天前，`pin:2580`、`pin:3690` | `PIN expired` → `keypad for state 1` → `keypad for state 4` → `-> 0x08be` → `PIN passed` | 進入 prontera；DB 的 PIN 變成 `3690` |

測完清空 tester4 的 `pincode`、`pincode_change` 設回 0，`char_conf.txt` 用 `git checkout` 改回，再重啟 rathena。

### 沒測到、沒做的

- 這個分支開發時沒有實機測 pincode（任務規定不能改伺服器設定），合併後的實測見上一節。圖形鍵盤點按與 state 3 過期改 PIN 在第五輪合併後也實測過，見上一節。
- 重設鍵、Enter／Esc、登入中關閉視窗，都沒有自動化測試（`--pincode-ui-test` 只會點數字鍵和確定）。
- 沒有做登入畫面背景圖或 `01.mp3`（`upstream/roBrowserLegacy/src/Engine/LoginEngine.js`、`CharEngine.js` 的 `BGM.play('01.mp3')`），也沒有選角畫面，角色一樣由 `--char` 或「第一個角色」決定。
- 登入失敗（帳密錯誤等）時，錯誤訊息不會顯示在畫面上，例外照舊往外丟，程式直接結束。
- roBrowserLegacy 的「更換 PIN」按鈕（`userChangePin`，使用者主動改 PIN）沒有做。

## 新選項

| 選項 | 說明 |
| --- | --- |
| `--pincode-ui-test SEED[:STATE[:DIGITS]]` | 離線顯示 PIN 鍵盤；給了 DIGITS 就自動點擊，並驗證加密結果。 |
| `--pincode-console` | 照舊在開視窗前登入，PIN 由 console 輸入。 |
