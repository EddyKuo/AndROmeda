# session-hud 交接：畫面 HUD、斷線自動重連、PIN 碼

分支 `feature/ro-client-session-hud`。2026-12-05 已合併；選項摘要收在 [../12-tools-usage.md](../../guides/12-tools-usage.md) §4.2，進度收在 [../11-ro-core-progress.md](../../project/11-ro-core-progress.md)。

## 1. 畫面文字 HUD

- 地圖名、座標、FPS 和連線狀態原本寫在視窗標題，現在改畫在畫面左上角。標題只留 `ro_client - <角色名>`（離線時是 `ro_client - <地圖名>`），而且內容變了才呼叫 `SDL_SetWindowTitle`。
- 實作在 `ro_client/src/app/session_hud.hpp`、`session_hud.cpp`（`SessionHud`），用既有的 `TextRenderer`（`ro_client/src/render/text.cpp`）。外觀是本專案自己設計的：半透明深色底、左邊一條 2px 青綠色邊線、12px 字。行內容不變就沿用上一張圖，不重畫。
- 顯示的行：
  - 線上：`<地圖> (x, y)`、`<FPS> FPS · <單位數> units`、`Online::status()` 的字串。
  - 離線：`<地圖> (x, y)`、`<FPS> FPS · <draw calls> draw calls`。
- 位置：線上時放在基本資訊框（`BasicInfo`，`ro_client/src/windows/status_window.hpp`，x=8、寬 240）右邊 8px，所以 BasicInfo 和狀態視窗都不用移動；離線時在 (8, 8)。
- 離線模式本來不載入字型（`text` 只在 `--online` 且有 labels 時建立），所以 HUD 另外載一份系統字型（`hud_font`）。`--no-hud` 可以關掉 HUD。

## 2. 斷線後自動重連

### 行為

- 觸發條件：map server 連線中斷，包括 socket 被關閉、收送錯誤，以及伺服器送 `SC_NOTIFY_BAN`（0x0081）後斷線（`@kick` 送的是 code 15，見 `upstream/rathena/src/map/clif.cpp` `clif_GM_kick` → `clif_authfail_fd(fd, 15)`）。
- 斷線後依序重新登入 login server、char server，選**同一個角色**（用名字比對），再連 map server 送 `CZ_ENTER`。登入流程在背景執行緒（`std::async`）跑，視窗照常繪製。
- 退避：分別等 3、6、12、24、30、30 秒，最多 6 次。登入成功、但地圖還沒讓角色進去之前又斷線的話，次數繼續累加，不會從頭算，避免無限重試。等 `Online::ready()` 之後才把次數歸零。
- 不重試的情況：`SC_NOTIFY_BAN` code 2（同一帳號在別處登入）。這時直接顯示「連線中斷」，避免兩邊互踢。這是本專案自己的判斷。
- 6 次都失敗或不重試時，畫面中央會顯示紅邊橫幅，按 **F12** 可以立刻再試；重試期間按 F12 則會跳過等待。
- 提示：畫面中央偏上有一條橫幅，標題「連線中斷，重新連線中」（琥珀色邊）或「連線中斷」（紅邊），下面是斷線原因和「N 秒後第 k/6 次重試（上次：錯誤訊息）」。
- 重連成功後狀態全部重設：`Online` 整個重建，所以單位、地上物品、技能單位、狀態圖示、隊伍、交易等都清空，由伺服器重新送。主迴圈另外清掉 `playing_effects`、`pending_sounds`、`hits`、瞄準狀態、各種拖曳中的物件；關閉 NPC 對話、商店、交易、倉庫、手推車視窗和各個邀請框；把背包、技能、倉庫、手推車、交易、聊天室的「已顯示版本」重設，讓它們依新資料重建；並依新的角色資料重建主角外觀。換了地圖的話（例如伺服器把角色存檔點換了）會重新 `enter()` 地圖。聊天紀錄保留。

### 對照 roBrowserLegacy

roBrowserLegacy 沒有自動重連。map socket 意外關閉時，`upstream/roBrowserLegacy/src/Network/NetworkManager.js` 的 `onClose` 只會跳出 `Disconnected from Server.`。所以這裡的重試排程（秒數、次數、F12）全是本專案自己的設計。第一次先等 3 秒是推論：char server 可能還留著舊 session，這時 rathena 會回 `SC_NOTIFY_BAN` 8（`ro_core/src/net.cpp` `ban_text`）。實測 `@kick` 後等 3 秒，第一次就登入成功。

### 程式位置

- `ro_client/src/app/reconnect.hpp`、`reconnect.cpp`：`Reconnect`（排程、背景登入、橫幅文字）、`ask_pincode_on_console`。
- `ro_client/src/app/main.cpp`：
  - `Online` 新增建構子 `Online(options, ticket, link)`，可以接收已經送過 `CZ_ENTER` 的連線，原本的建構子改成委派過去。另外新增 `may_retry()`、`drop_link()` 和成員 `ban_code_`、`send_error_`。
  - `Online::send` 送失敗時不再丟例外，而是先記在 `send_error_`，等 `update()` 結束時才關掉連線。原因是 `handle()` 裡還會用到 `link_`，而且輸入處理的程式碼也會呼叫 `send`；原本在這裡丟出的例外會一路傳到 `main()`，直接結束程式。
  - 四個公開方法裡的 `link_->trace` 改成先檢查 `link_`（斷線後 `link_` 是 null）。
  - 主迴圈開頭加了重連處理和 `--disconnect-test`，畫面最後畫 HUD 和橫幅，F12 鍵。
- 注意：`ro::protocol::PacketReader` 會保留 `PacketLengths` 的指標（`ro_core/include/ro/protocol.hpp`），所以 `Reconnect` 用參考持有 `run()` 裡的 `lengths`。第一版在背景執行緒裡複製了一份，執行緒結束後那份就被釋放，指標懸空，重連後就當掉（segfault），已修正。

### 新選項

| 選項 | 說明 |
| --- | --- |
| `--no-reconnect` | 斷線後不重連（舊行為：停在 disconnected）。 |
| `--disconnect-test SECONDS` | 進入地圖（`ready()`）後過指定秒數，主動關閉 map socket 一次，模擬斷線。 |
| `--no-hud` | 不畫左上角 HUD。 |
| `--pincode NNNN` | char server 要求 PIN 時使用（見下節）。 |
| `--new-pincode NNNN` | 伺服器要求設定新 PIN 或更換過期 PIN 時使用的新 PIN。 |

## 3. PIN 碼

### 封包（PACKETVER 20260219）

char server 的封包沒有依 PACKETVER 重新編號，號碼和結構都以 `upstream/rathena/src/common/packets.hpp` 為準：

| 方向 | 號碼 | 名稱 | 結構 |
| --- | --- | --- | --- |
| S→C | 0x08b9 | HC_SECOND_PASSWD_LOGIN | seed.L、AID.L、state.W（12 bytes） |
| C→S | 0x08b8 | CH_SECOND_PASSWD_ACK | AID.L、pin[4]（10 bytes） |
| C→S | 0x08ba | CH_MAKE_SECOND_PASSWD | AID.L、pin[4]（10 bytes） |
| C→S | 0x08be | CH_EDIT_SECOND_PASSWD | AID.L、old_pin[4]、new_pin[4]（14 bytes） |
| C→S | 0x08c5 | CH_AVAILABLE_SECOND_PASSWD | AID.L（6 bytes；20180124 之後的 client 不使用，只提供編碼） |

state 的定義見 `upstream/rathena/src/char/char.hpp` `enum pincode_state`：0 通過或未啟用、1 要輸入、2／4 要設定新 PIN、3 過期要更換、5 新 PIN 不合規則、8 PIN 錯誤。PACKETVER ≥ 20180124 時 `PINCODE_PASSED` 等於 0；7 是舊 client 的通過狀態，`upstream/roBrowserLegacy/src/Engine/CharEngine.js` `onPincodeCheckSuccess` 也把它當作通過。rathena 每送一次 state 都會換一個新 seed（`upstream/rathena/src/char/char_clif.cpp` `chclif_pincode_sendstate`，`rnd() % 0xFFFF`），所以每次回答都要用最新收到的 seed。

### 加密

- rathena 端：`upstream/rathena/src/char/char.cpp` `char_pincode_decrypt`。用 32-bit LCG `seed = 0x881234 + seed * 0x3498` 洗牌 `tab[0..9]`（i = 1..9，`pos = seed % (i+1)`，兩者不同就互換），收到的數字 d 會還原成 `tab[d]`。
- client 端：`upstream/roBrowserLegacy/src/UI/Components/PincodeWindow/PincodeWindow.js` `generateKeypad` 用同樣的洗牌算出 `keypad[tab[i]] = i`（`tab` 的反函數），`encryptPincode` 把每個數字 x 換成 `keypad[x]`。
- 實作：`ro_core/include/ro/pincode.hpp`、`ro_core/src/pincode.cpp`（`pincode_table`、`pincode_keypad`、`encrypt_pincode`、`decrypt_pincode`、`encode_pincode_check/set/change/window_request`、`pincode_step_text`）。PIN 必須剛好 4 位數字（rathena `PINCODE_LENGTH`）。roBrowserLegacy 接受 4 到 6 位，但封包欄位只有 4 bytes，所以這裡限定 4 位。

### 登入流程

`ro_core/src/net.cpp` `select_character` 的 char server 迴圈：

- state 1（要輸入）：用 `Account::pincode` 送 0x08b8。沒有給 PIN 時呼叫 `Account::ask_pincode`；`ro_client` 第一次登入時會在 console 用 stdin 問。
- state 8（錯誤）：再呼叫 `ask_pincode` 問一次。沒有 callback 就丟 `NetError`。
- state 2、4（要設定新 PIN）：用 `new_pincode`，沒有的話用 `pincode`，再沒有就問，然後送 0x08ba。state 5（不合規則）會重新問。
- state 3（過期）：需要 `--pincode 舊 --new-pincode 新`，送 0x08be。
- 總共超過 3 次就放棄。通過的 PIN 記在 `Ticket::pincode`，重連時直接沿用（背景執行緒不會在 console 提問）。

### 沒做的

- 這個分支開發時沒有做實機測試（本機 rathena 的 pincode 是關著的，trace 中 char server 送的 `0x08b9` state 為 0）。2026-12-05 合併後暫時開啟 pincode 實測：設定新 PIN、錯的 PIN、對的 PIN 都照預期，結果見 [npc-bgm-pin.md](npc-bgm-pin.md) §2「伺服器開啟 PIN 的實測」。
- 沒有圖形化的數字鍵盤。官方 client 和 roBrowserLegacy 會依 seed 打亂按鍵位置（`advanceVisualSeed`），目前只有命令列 `--pincode` 和 console 輸入。因為登入是在開視窗之前跑的，要做圖形鍵盤得先把登入流程搬進視窗。

## 4. 測試

### 單元測試

`ro_core/tests/protocol_test.cpp` 新增 `pincode()`：

- 預期值不是用被測程式算的，而是另外用 Python 照 rathena `char_pincode_decrypt` 和 roBrowserLegacy `generateKeypad` 各抄一份（含 32-bit 溢位）算出來。比對 seed 0、12345、0xfffe 的 table／keypad，以及 `1357`、`0000` 在幾個 seed 下的加密結果。
- 在 7 個 seed（含 0xffffffff）× 5 組 PIN 下，確認 rathena 的解密能還原 client 的加密。
- 不是 4 位數字的 PIN 會被拒絕。
- 0x08b8／0x08ba／0x08be／0x08c5 的位元組內容逐一比對，0x08b9 的解碼也有測。

```
$ ctest --test-dir build -C Release
100% tests passed, 0 tests failed out of 11
$ build/ro_core/Release/ro_protocol_test.exe
protocol encode, decode and stream checks passed
```

### 實機（帳號 tester／角色 Tester）

PACKETVER 20260219 Main，本機 rathena docker。

1. 離線 HUD：`ro_client --map prontera --cell 156,191 --screenshot X.bmp --screenshot-frame 60`。左上角顯示 `prontera (156, 191)`、`… FPS · 2758 draw calls`。
2. 模擬斷線：`ro_client --online --user tester --password tester --disconnect-test 4 --screenshot X.bmp --screenshot-frame 950`。截圖時畫面中央是「連線中斷，重新連線中 / disconnected: --disconnect-test closed the socket / 1 秒後第 1/6 次重試」。改用 `--screenshot-frame 2400` 再跑一次，log 如下，截圖裡角色回到 prontera (156, 191)，12 個單位、HUD 顯示 online：
   ```
   disconnected: --disconnect-test closed the socket
   reconnect: try 1/6 in 3 s
   login: account 2000000, sex 1, 1 char server(s)
   char: selected character 150000, map prontera.gat at 127.0.0.1:5121
   reconnect: logged in again on try 1
   Left prontera at (156, 191) with 12 units in sight; online
   ```
3. GM 踢線：暫時把 `login.group_id` 改成 99，執行 `ro_client --online ... --chat-test "@kick Tester" --trace --screenshot-frame 3000`。trace 摘要：
   ```
   [map] -> 0x00f3 (26)          ← 聊天 "@kick Tester"
   [map] <- 0x0081 (3)           ← SC_NOTIFY_BAN 15
   disconnected: map: disconnected by a GM
   reconnect: try 1/6 in 3 s
   [login] -> 0x0064 (55) … [char] <- 0x08b9 (12) … [char] -> 0x0066 (3) [char] <- 0x0ac5 (156)
   reconnect: logged in again on try 1
   [map] <- 0x0283 (6) [map] <- 0x02eb (13) …
   Left prontera at (156, 191) with 12 units in sight; online
   ```
   測完已把 `group_id` 改回 0。

### 沒測到的

- 6 次都失敗後放棄，以及 F12 手動重試：在共用伺服器上沒辦法讓登入失敗又不影響別人，所以只做了程式檢查。
- `SC_NOTIFY_BAN` 2（重複登入）不重試：需要第二個 client 登同一個帳號，沒有測。（2026-12-05 已實測（見 live-verify.md））
- 重連到不同地圖（`enter()` 分支）：Tester 一直在 prontera，沒有走到這個分支。
