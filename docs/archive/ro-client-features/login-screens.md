# login-screens 交接：登入畫面、伺服器選擇、選角／建立／刪除角色

分支 `feature/ro-client-login-screens`。上一輪只做到「先開視窗、顯示登入中」（`npc-bgm-pin.md` §2），這一輪把登入前的幾個畫面都補上：

1. 登入畫面：帳號、密碼欄位，背景用 GRF 裡的登入圖，播 `01.mp3`。
2. 登入失敗不再丟例外結束程式，改成跳出訊息框，按確定後可以重新輸入。
3. 有多台 char server 時先顯示伺服器清單。進入 char server 後顯示選角畫面，可以選角色進遊戲、建立角色，也可以預約刪除、取消刪除和正式刪除。
4. 選角畫面跟登入畫面一樣播 `01.mp3`，音樂不中斷。

視窗外觀是本專案自己的設計（沿用 `ro_client/src/ui/ui.cpp` 的面板、標題列和顏色），沒有用官方介面圖。背景直接用 GRF 原圖。

## 1. 對照的 roBrowserLegacy 與 rathena

| 項目 | 依據 |
| --- | --- |
| 背景圖 | `upstream/roBrowserLegacy/src/UI/Background.js` `getLoginBackgroundName`：PACKETVER ≥ 20221207 用 `t_login.jpg`，≥ 20181114 用 `t_배경*.bmp` 的 4×3 拼圖，再更早用 `bgi_temp.bmp`。20260219 用 `data/texture/유저인터페이스/t_login.jpg`（twRO `data.grf` 裡有這個檔）。找不到時退回 `bgi_temp.bmp`。圖片保持比例鋪滿視窗，超出的部分裁掉。 |
| 音樂 | `upstream/roBrowserLegacy/src/Engine/GameEngine.js` 與 `CharEngine.js` `init` 都呼叫 `BGM.play('01.mp3')`，登入和選角畫面播同一首。沿用 `ro_client/src/audio/bgm.cpp`，由 main.cpp 的 `make_bgm` 建立。 |
| 按鈕音效 | `LoginEngine.js` `onConnectionRequest`、`CharEngine.js` `onConnectRequest` 會播 `버튼소리.wav`（twRO `data0.grf` 裡有這個檔）。按下登入、連線伺服器、開始遊戲時播放。 |
| 登入失敗訊息 | `upstream/roBrowserLegacy/src/Engine/LoginEngine.js` `onConnectionRefused`（AC_REFUSE_LOGIN 錯誤碼 → 訊息 ID）、`onServerClosed`（SC_NOTIFY_BAN）。連線失敗用訊息 1。 |
| char server 拒絕 | `CharEngine.js` `onConnectionRefused`（HC_REFUSE_ENTER）、`onSelectionRefused`（選角後被拒）、`onMapUnavailable`（訊息 1811）。 |
| 伺服器清單 | `LoginEngine.js` `onConnectionAccepted`：只有一台（且 `skipServerList`）就直接連，否則顯示 `WinList`，每列是「名稱 + 訊息 483（`- %d名 `）」。`upstream/roBrowserLegacy/src/UI/Components/WinList/WinList.js`：上下鍵、Enter、Esc。 |
| 選角畫面 | 20260219 對應 `CharSelectV4`（`upstream/roBrowserLegacy/src/UI/Components/CharSelect/CharSelect.js` 的版本表，20180124 起），格狀版面，`defaultMaxSlots: 15`（`CharSelectV4/CharSelectV4.js`）。顯示的欄位照 `CharSelectCommon.js` `moveCursorToPaginated`：名字、職業、等級、經驗、HP、SP、地圖、STR～LUK。 |
| 角色動作 | `CharSelectCommon.js`：選中的角色用 READYFIGHT（玩家是動作 4，`upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js`）；預約刪除中的角色坐下（SIT，2）；可以刪除的時候倒地（DIE，8）。 |
| 建立角色 | 20260219 對應 `CharCreatev4`（`CharCreate.js` 版本表）。髮型、髮色範圍照 `CharCreateCommon.js` `CAP[RACE.HUMAN]`：髮型 1～29、髮色 0～8。預設性別是帳號性別（`CharCreate.setAccountSex`）。封包照 `CharEngine.js` `onCharCreationRequest`，PACKETVER ≥ 20151001 送 `CH.MAKE_CHAR3`，職業 0。失敗訊息照 `onCreationFail`。 |
| 刪除 | 預約：`CharSelectCommon.js` `reserve()` 直接送 CH_DELETE_CHAR3_RESERVED，不先確認。正式刪除：`CharEngine.js` `onDeleteRequest` 先用訊息 19 確認，再問生日；PACKETVER ≥ 20180124 不再有 10 秒倒數，直接送出。`Birth = _inputValue.substring(2)`，也就是只送 YYMMDD 六位。結果訊息照 `CharSelectCommon.js` `deleteAnswer`（grid 版）和 `reqdeleteAnswer`。預約中的角色不能進遊戲（V4 的 `connect()`）。 |
| 刪除時間顯示 | `CharSelectCommon.js` `formatDatetime`（訊息 2097）、`formatDuration`（訊息 3349）。`addCharacter`：PACKETVER ≥ 20150513 的 DelRevDate 是「剩幾秒」，加上現在時間才是可刪除的時刻。 |
| 伺服器端 | `upstream/rathena/src/char/char_clif.cpp`：`chclif_mmo_char_send`（PACKETVER ≥ 20130000 依序送 082d、006b、09a0，然後 020d）、`chclif_parse_createnewchar`、`chclif_createnewchar_refuse`、`chclif_parse_char_delete2_req` / `_accept` / `_cancel`、`chclif_delchar_check`（生日比對）、`chclif_parse_charselect`（`delete_date = 0` 的角色才能選）。`upstream/rathena/src/char/char.cpp` `char_mmo_char_tobuf`（`DelRevDate = delete_date - time()`）。設定在 `upstream/rathena/conf/char_athena.conf`：`char_del_delay: 86400`、`char_del_option: 2`（生日）、`char_name_option: 1`、`char_name_letters`（只允許英數字和空白）、`char_name_min_length: 4`。 |

### 訊息文字

訊息從 `data/msgstringtable.csv` 讀取，行號就是訊息 ID（跟遊戲內 ZC_MSG 共用 `ro_client/src/ui/chat_box.cpp` `read_message_table`）。twRO 的表裡已經有繁中文字，例如：1「與伺服器連結失敗」、267「您輸入的帳號或密碼有誤…」、449「%s為止，禁止登入」、10「這個人物名稱已經有人使用」、19「確定要刪除人物嗎？」、1821「不是可刪除的時間」、1822「出生年月日錯誤」。如果某一行不存在，或內容還是 `MSI_` 常數名（例如 703～705），就改用本專案自己寫的說明（`ro_client/src/login/login_messages.cpp` `fallbacks`）。

### 兩邊說法不一致的地方

- 刪除結果 4：rathena 的註解寫「Deleting not yet possible time」（`char_clif.cpp` `chclif_char_delete2_accept_ack`），roBrowserLegacy grid 版把 4 對到訊息 1820（twRO：「此為系統設定，無法刪除」），把 0、2、6 對到 1821（「不是可刪除的時間」）。這裡照 roBrowserLegacy 實作，沒有自行改正。
- 伺服器清單的「新伺服器」標記（訊息 482）和狀態（訊息 484）：rathena 的 `AC_ACCEPT_LOGIN_sub` 有 `type`、`new_` 兩個欄位，但 `ro::protocol::decode_login_accepted` 沒有解出來，所以清單只顯示名稱和人數。

## 2. 封包（PACKETVER 20260219 Main）

都出自 `upstream/rathena/src/common/packets.hpp`，長度也跟 `upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js` 對過。

| 號碼 | 名稱 | 結構／長度 |
| --- | --- | --- |
| 0x083e | AC_REFUSE_LOGIN | error.L（offset 2）、unblock_time[20]（offset 6），26 bytes |
| 0x082d | HC_ACCEPT_ENTER2 | normal、premium、billing、producible、total 各 1 byte（offset 4～8） |
| 0x006b | HC_ACCEPT_ENTER | 表頭 27 bytes（total 在 offset 4），後面每個 CHARACTER_INFO 175 bytes；DelRevDate 在記錄內 offset 158（int32，帶正負號） |
| 0x0a39 | CH_MAKE_CHAR | name[24] 2、slot 26、hair_color.W 27、hair_style.W 29、job.L 31、sex.B 35，共 36 bytes |
| 0x0b6f | HC_ACCEPT_MAKECHAR | CHARACTER_INFO，177 bytes（`PACKETVER_MAIN_NUM >= 20201007`） |
| 0x006e | HC_REFUSE_MAKECHAR | error.B，3 bytes |
| 0x0827 / 0x0828 | CH_/HC_DELETE_CHAR3_RESERVED | CID.L（6）／CID.L、result.L、date.L（14）。date 是剩幾秒 |
| 0x0829 / 0x082a | CH_/HC_DELETE_CHAR3 | CID.L、birthdate[6]（12）／CID.L、result.L（10） |
| 0x082b / 0x082c | CH_/HC_DELETE_CHAR3_CANCEL | CID.L（6）／CID.L、result.L（10） |
| 0x0187 | CH_PING | 在選角畫面每 10 秒送一次，避免閒置太久被 char server 斷線 |

刪除成功後，rathena 會在 HC_DELETE_CHAR3 之前重送一次 082d／006b／09a0（`chclif_char_delete2_accept_ack`）。006b 收到後整份清單直接換新。09a0（HC_CHARLIST_NOTIFY）會被忽略：roBrowserLegacy 收到後會送 CH_CHARLIST_REQ 分頁要清單，但 006b 已經包含全部角色，所以這裡不送。

## 3. 程式位置

- `ro_core/include/ro/char_select.hpp`、`ro_core/src/char_select.cpp`（新檔）：
  - 上表封包的 encode／decode。
  - `ro::net::login`：只做 login server 這一步，失敗時丟 `RefusedError`，裡面的 `Refusal` 記錄來源（連線失敗、逾時、AC_REFUSE_LOGIN、SC_NOTIFY_BAN、HC_REFUSE_ENTER…）、錯誤碼和 unblock_time。
  - `ro::net::CharSession`：保持 char server 連線。`enter()` 會等清單和 PIN，PIN 規則跟原本一樣；`make_char`／`reserve_delete`／`delete_now`／`cancel_delete`／`select` 只負責送出；`poll()` 不會阻塞，負責收回應並送 ping。
- `ro_core/src/net.cpp`：`select_character` 改成呼叫上面兩者的薄包裝（介面沒變，`Reconnect` 和 `--pincode-console` 仍然用它）。原本的 PIN 處理搬到 `CharSession::enter`，trace 印出的字串保持不變。
- `ro_core/tests/char_select_test.cpp`（新的 CTest `ro_char_select`）：檢查封包的位元組配置。
- `ro_client/src/login/login_screen.cpp`／`.hpp`：`LoginFlow` 狀態機，階段有 login、logging-in、servers、entering、chars、create、selecting。會阻塞的步驟（`login`、`CharSession::enter`）放在背景執行緒跑，PIN 鍵盤沿用上一輪的做法。`--pincode-ui-test` 保留不變。
- `ro_client/src/login/login_ui.cpp`／`.hpp`（新檔）：文字欄位、按鈕、面板與可點擊區域，以及角色紙娃娃（`Dolls`，用 `AppearanceDb::resolve` 加 `rasterize`，依外觀和影格快取）。
- `ro_client/src/login/login_messages.cpp`／`.hpp`（新檔）：錯誤碼 → 訊息 ID 的對照表，以及 msgstringtable 讀取。
- `ro_client/src/app/main.cpp` 接點：
  - 新增三個選項。
  - 外觀表改成 `load_db` lambda，選角畫面需要時才載入，之後的程式共用同一份。
  - `LoginScreenOptions` 多傳 VFS、外觀表、BGM 工廠、靜音、自動登入／選角、腳本。
  - 斷線重連改用畫面上實際登入的帳號密碼（`login_account`）。

## 4. 選項與自動化

| 選項 | 行為 |
| --- | --- |
| （沒給 `--user`／`--password`） | 顯示空白的登入表單。**跟以前不同**：以前 `--online` 不給帳號時會用預設的 tester/tester 自動登入。 |
| `--user`、`--password` | 有給任一個就把表單填好並自動登入（保留原本的自動化）。沒給 `--char-select` 時，會照原本的行為自動選第一個角色或 `--char` 指定的角色，直接進地圖。被拒絕時會跳出訊息框並回到表單，不會一直重試。 |
| `--char NAME` | 角色清單一到就選這個角色，手動登入時也一樣。找不到這個名字就顯示訊息，停在選角畫面。 |
| `--char-select` | 自動登入後停在選角畫面，不自動選角。 |
| `--server-list-test` | 在 login server 給的清單後面加一台連不到的「測試用（無法連線）」（127.0.0.1:1），用來測伺服器清單。目前本機只有一台 char server。 |
| `--login-script STEPS` | 測試用腳本，以 `;` 分隔：`wait:N`、`until:login\|servers\|chars\|create\|message`、`shot:FILE`（畫完這一格後存檔）、`click:ID`、`pick:NAME`、`type:TEXT`、`clear`、`key:return\|tab\|escape\|backspace\|left\|right\|up\|down`、`quit`。控制項 ID 見 `login_screen.cpp` `run_script` 的註解。 |

鍵盤：Tab 切換欄位，Enter 送出（登入、連線、開始遊戲或建立）。Esc 在伺服器清單會返回登入；在選角畫面會先問訊息 17 再返回；在建立畫面是取消；在訊息框等同確定或取消。選角畫面的方向鍵用來移動選取格，雙擊格子會開始遊戲（空格則開啟建立畫面）。

每次切換畫面和跳出訊息都會印到 stderr，格式是 `login screen: <stage>` 和 `login screen: message: <文字>`，方便看 log 驗證。

## 5. 實測（2026-12-05，本機 rathena，帳號 tester）

截圖存在暫存資料夾，沒有放進 repo。以下是每張截圖確認過的內容：

1. 空白表單和填好的表單：背景是 `t_login.jpg`，下方置中是「登入」面板，標題列右邊顯示 `127.0.0.1:6900`，密碼欄顯示成 `******`。trace 有 `bgm play …/BGM/01.mp3 (no device)`（加了 `--mute`）。
2. `--password wrong`：跳出訊息框，內容是 twRO 訊息 267「您輸入的帳號或密碼有誤…」。按確定後回到表單，改成正確密碼再按 Enter，就能進入選角畫面。
3. `--port 6999`（沒有伺服器）：訊息 1「與伺服器連結失敗」，回到表單。
4. 被封鎖：暫時把 `login.unban_time` 設成一小時後，rathena 回傳 AC_REFUSE_LOGIN error 6，畫面顯示「2026-12-05 08:38:49為止，禁止登入」（時間字串由 rathena 產生，用的是伺服器容器的時鐘）。測完已把 `unban_time` 改回 0。
5. `--server-list-test`：清單有「rAthena - 0名」和「測試用（無法連線） - 0名」。選測試用那台按連線，跳出訊息 1 並回到登入。選 rAthena 則進入選角畫面。
6. 選角畫面：5×3 格，Tester 在第 1 格；右側面板顯示初心者、Base 5 / Job 10、經驗 292、HP/SP 63/15、prontera、Zeny 0、STR 6 AGI 5 VIT 5 INT 5 DEX 5 LUK 5，紙娃娃是 2 倍大的 READYFIGHT 動作。
7. 建立角色：名字填 `Tester` 時跳出訊息 10「這個人物名稱已經有人使用」；改成 `LsTest`、髮型 5、髮色 3、女性後建立成功（char 150004，第 2 格，地圖 `iz_int01`），預覽和格子裡的紙娃娃都換成女性的 5 號髮型。
8. 預約刪除：伺服器回 result 1、86400 秒。格子顯示「刪除預約中」，角色坐下；右側顯示「可刪除時間：12月 6日 15時 39分 44秒」「剩餘：23時 59分 59秒」，開始遊戲按鈕變成停用。取消刪除回 result 1，再預約一次也是 result 1。
9. 正式刪除：用 DB 把 LsTest 的 `delete_date` 改成過去的時間（等不了 24 小時）。重新登入後角色倒地，顯示「剩餘：已可刪除」。按刪除後出現訊息 19 和生日欄：輸入 `991231` 時伺服器回 result 5，顯示訊息 1822「出生年月日錯誤」；留空再送一次就回 result 1（tester 帳號的 `login.birthdate` 是 NULL，rathena `chclif_delchar_check` 接受空值）。格子變回空欄位，DB 只剩 Tester。
10. 在選角畫面選 Tester 按開始遊戲：收到 HC_NOTIFY_ZONESVR，載入 prontera，第 300 格截圖顯示角色在 156,191，HUD 和小地圖都正常。
11. 沒給 `--char-select` 的 `--user tester --password …`：選完角後直接進地圖，跟以前一樣。
12. `--pincode-ui-test 12345:1:1234`：輸出和上一輪相同（`rathena char_pincode_decrypt -> 1234`）。本機伺服器 `pincode_enabled: no`，所以這一輪沒有實測連線時的 PIN 流程；程式碼是原樣搬到 `CharSession::enter`。
13. `ctest`：13 個全部通過（包含新的 `ro_char_select`）。

DB 還原情況：`char` 表 account 2000000 只剩 Tester（150000），class 0、prontera 156,191、hp 63、sp 15、base_level 5、base_exp 292、zeny 0、delete_date 0、online 0。`login` 的 group_id 0、state 0、unban_time 0。

## 6. 還沒做的部分

- Doram（`CharCreateCommon.js` 的 `RACE.DORAM` 4218，髮型 1～6、髮色 0～7）：建立畫面只有人類。
- 伺服器清單的「新伺服器」和狀態標記（見 §1）。
- 選角畫面的地圖名稱直接顯示檔名（`prontera`），沒有查 `data/mapnametable.txt`（roBrowserLegacy `DB.getMapName`）。
- 改名、換欄位（`CharEngine.js` 末尾列為 TODO 的 rename、change slot、captcha）。
- 連線時的 PIN 流程這一輪沒有實測（理由見 §5 第 12 點）。
- 進遊戲之後如果斷線，不會回到選角畫面，仍然走原本的自動重連（`reconnect.cpp`）。roBrowserLegacy 遇到 SC_NOTIFY_BAN 會回到登入畫面（`LoginEngine.js` `onServerClosed`）。
- 推論：rathena 的 AC_REFUSE_LOGIN error 6 用的 unblock_time 是 login server 的本地時間，Docker 容器預設是 UTC，所以畫面上的時間比台灣時間慢 8 小時。這點沒有查證容器的時區設定。

## 7. 查過的來源

都是本機的唯讀 clone，這一輪沒有用到網路資料：

- `upstream/roBrowserLegacy/src/Engine/LoginEngine.js`、`CharEngine.js`、`GameEngine.js`
- `upstream/roBrowserLegacy/src/UI/Background.js`
- `upstream/roBrowserLegacy/src/UI/Components/WinLogin/WinLogin.js`、`WinList/WinList.js`
- `upstream/roBrowserLegacy/src/UI/Components/CharSelect/CharSelect.js`、`CharSelectCommon.js`、`CharSelectV4/CharSelectV4.js`
- `upstream/roBrowserLegacy/src/UI/Components/CharCreate/CharCreate.js`、`CharCreateCommon.js`、`CharCreatev4/CharCreatev4.js`
- `upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js`
- `upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js`
- `upstream/rathena/src/char/char_clif.cpp`、`upstream/rathena/src/char/char.cpp`、`upstream/rathena/src/common/packets.hpp`
- `upstream/rathena/conf/char_athena.conf`
- `server/conf/char_conf.txt`
- twRO `data/msgstringtable.csv`（`data.grf`）
