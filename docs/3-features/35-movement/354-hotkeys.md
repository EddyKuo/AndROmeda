# 354 快捷鍵補齊（hotkeys）

分支 `feature/ro-client-hotkeys`。使用者回報「快鍵都沒有實作」，實測後發現 Alt+E、Alt+S、Alt+A 這類早就能用，真正的問題是 roBrowserLegacy 的快捷鍵表有一部分沒接，而且有些沒接的也沒辦法在設定裡改鍵。這一輪對照 `upstream/roBrowserLegacy/src/Preferences/ShortCutControls.js`，把整張表逐項補齊，並讓每一項都能在「快捷鍵設定」裡改。

本文的 roBrowserLegacy 路徑都相對於 `upstream/roBrowserLegacy/src/`，ro_client 路徑都相對於 `ro_client/src/`。行號以本分支 commit 當下為準。

## 1. 做了什麼

| 項目 | roBrowserLegacy 依據 | 做法 |
| :-- | :-- | :-- |
| 快捷鍵表補齊 | `Preferences/ShortCutControls.js` 全表（15～498 行） | `KeyBindings::defs()`（`key_bindings.cpp`）照 ShortCutControls.js 的順序列出全部 84 項：原本的 54 項加上 ChatRoom、WorldMap、ShortCuts、BasicInfo、HomunState、MercState、ChatSize、Bank、ClanChat、Achievement、Macro1～10、Flag1～9，以及 `Controls/ScreenShot.js` 的 Alt+P。全部都能在快捷鍵設定視窗改鍵 |
| 同組合時後者優先 | `Controls/BattleMode.js` 131～171 行 `getKeyTable`：用目前的組合當索引建表，後面的項目蓋掉前面的 | `KeyBindings::match()` 用同樣規則。預設 WorldMap 和 Macro10 都是 Alt+0，Macro10 排在後面，roBrowserLegacy 因此是 Alt+0 執行巨集 0、不開世界地圖。**2026-12-06 使用者決定：Alt+0 維持開世界地圖，Macro10 預設不綁鍵**（`key_bindings.cpp`），要用的話在設定裡自己綁 |
| 修飾鍵精確比對 | `BattleMode.js` 29～43 行 `getKeyName`：按住的 Shift／Alt／Ctrl 全部寫進索引 | `KeyBindings::translate()` 改成：表裡有這個組合才轉成初始組合；Alt 或 Ctrl 組合不在表裡就丟掉。以前 Alt+Shift+E、Ctrl+Alt+E 也會開背包，因為各處判斷只看「有沒有按 Alt」 |
| 依名稱處理的快捷鍵 | — | `translate_key` 回傳對到的項目，`ClientApp::hotkey_by_name`（`client_hotkeys.cpp`）依名稱處理 ShortCuts、BasicInfo、ChatSize、WorldMap、Macro*、Flag*、ScreenShot。這樣 WorldMap 和 Macro10 共用 Alt+0 初始組合，也分得出是哪一個 |
| Alt+M 巨集視窗 | `UI/Components/ShortCuts/ShortCuts.js`、`ShortCuts.html` | 新視窗「巨集」（`hotkeys::MacroWindow`，放在 `GameWindows`）：Macro 1～9、Macro 0 十個輸入框，下方一顆「表情」按鈕開關表情視窗（`ShortCuts.js` 124～131 行）。輸入框失去焦點時存檔（`addValuesAlt`，416～425 行），存成 `_MACRO_CMD.Num_0`～`Num_9`。Esc 離開輸入框（`onKeyDown`，101～116 行）；Enter 也一樣（推論：單行輸入框）。開著巨集輸入框時點表情，會把 `/指令` 填進輸入框，不直接送出（`Emoticons/Emoticons.js` 235～253 行 `onSelectEmoticon`）。預設位置 x 0、y 172（`_preferences`，76～89 行） |
| Alt+1～Alt+0 巨集 | `ShortCuts.js` 226～255 行 `EXECUTE_MACRO_*`；374～389 行 `executeCmd` | 空字串或 `/hide` 什麼都不做；其他內容照聊天輸入送出（`/` 開頭走指令，否則當一般對話）。預設值照 `_MACRO_INIT`（33～48 行）：1 `/hide`、2 `/?`、3 `/ho`、4 `/lv`、5 `/swt`、6 `/ic`、7 `/an`、8 `/ag`、9 `/$`、0 `/...` |
| Ctrl+1～Ctrl+9 旗幟 | `ShortCuts.js` 51～61 行 `_FLAG_INIT`；258～284 行 `EXECUTE_FLAG_*`；391～403 行 `executeFlag` | 固定送 `CZ_REQ_EMOTION`，type 依序是 13、35、48、49、50、51、64、66、67（`hotkeys::flag_emotions`）。不能改內容，只能改鍵 |
| Alt+V 基本資訊大小 | `UI/Components/BasicInfo/BasicInfoCommon.js` 301～307 行 `EXTEND` → 312 行 `toggleMode`；縮小版版面在 `BasicInfoV5/BasicInfoV5.html` 72～90 行 | `BasicInfo::small`（`status_window.hpp`）。縮小時只剩名字、`Lv.X / 職業 / Lv.Y`、`HP. a / b  | Exp. x%`、`SP. a / b` 三行。在基本資訊框上雙擊也會切換（`BasicInfoCommon.js` 203 行 dblclick）。BasicInfo 選單跟著移到框的下方。存成 `BasicInfoV5.reduce`（`BasicInfoCommon.js` 287 行 `_preferences.reduce`） |
| F10 聊天框高度 | `UI/Components/ChatBox/ChatBox.js` 1112～1119 行 `KEYS.F10`；1460～1509 行 `updateHeight` | `HeightList = [0, 0, 42, 84, 126, 168, 210]`，`MAGIC_NUMBER = 3 * 14`。F10 依序切換：0 隱藏、1 只剩輸入列、2～6 顯示 3／6／9／12／15 行，再回到 0（`hotkeys::next_chat_height`）。存成 `ChatBox.height`。預設值照 `_preferences.height = 2`（71～87 行；`init` 在 181～182 行先減一再呼叫 `updateHeight`），roBrowserLegacy 預設是 3 行。**2026-12-06 使用者決定預設 6 行**（`hotkeys::chat_height_default = 3`） |
| 聊天輸入的上／下鍵 | `ChatBox.js` 1074～1110 行；`UI/Components/ChatBox/History.js` | `hotkeys::ChatHistory` 照 History.js：最多 50 筆（`CACHE_SIZE`），和最新一筆相同就不重複存；上鍵往回、到最舊停住，下鍵往後、超過最新變空字串。Enter 送出非空字串時存入（`ChatBox.js` 1223 行）。密語對象欄的歷史（`_historyNickName`）本專案沒有對象欄，沒做 |
| 打字時快捷鍵照常 | `ChatBox.js` 967～1045 行：輸入框有焦點時，F1～F24（F11、F12 除外）、Ctrl＋非編輯鍵（C、V、X、A、Z、Y 以外）、Alt＋非編輯鍵（方向鍵、Backspace、Delete、Home、End 以外）都交給 `processBattleMode` | `hotkeys::chat_passes_shortcut`。以前聊天輸入中所有按鍵都只給輸入列，Alt+E、F10、F1 這些都沒反應 |
| Alt+P 截圖 | `Controls/ScreenShot.js` 116～122 行（按鍵）、38～79 行 `process`、87～110 行 `display` | 在 `present()` 換緩衝區前讀畫面，左下角（x 20、底線 height − 5）寫時間戳記，白字黑邊；右下角貼 `data/texture/scr_logo.bmp`（距右 20、距下 5）。存成 PNG，聊天框顯示存檔路徑（roBrowser 是顯示下載連結）。時間戳記格式 `YYYY-MM-DD HH:MM:SS.mmm (GMT +8)` |
| R 鍵復活（本專案） | roBrowserLegacy 沒有這個鍵 | 原本 `client_events.cpp` 對任何修飾鍵的 R 都會呼叫 `respawn()`。`Online::respawn()`（`online.hpp` 1098 行）只在死亡時送 `CZ_RESTART`，所以平常按 R 沒事；但死亡時按 Shift+R 也會回儲存點。改成只認沒有修飾鍵的 R。Alt+R／Ctrl+R 本來就先被生命體／傭兵視窗吃掉，不會衝突。快捷列 F3_4（R）有東西時，會先使用快捷列，不會復活 |
| Insert 坐下 | `ShortCutControls.js` 345 行 `Sit`：只有 Insert，沒有修飾鍵 | 原本 Shift+Insert 也會坐下，改成只認單獨的 Insert |
| 快捷鍵設定視窗 | `UI/Components/ShortCutOption/ShortCutOption.js` | 84 項放不下，改成每欄 22 列、4 欄（`shortcut_window.cpp`），視窗約 900 × 630 |
| 聊天框重畫 | — | 順手修掉：從外部把 `chat.typing` 設成 true 時，聊天框不會重畫，要打第一個字才看得到輸入列。現在記住上次畫的時候是不是在輸入中（`chat_box.cpp`） |

### 截圖存在哪裡、檔名

- 位置：有給 `--screenshot-dir DIR` 就存那裡；否則存「圖片」資料夾底下的 `ro_client`（`SDL_GetUserFolder(SDL_FOLDER_PICTURES)`，Windows 通常是 `%USERPROFILE%\Pictures\ro_client\`）；拿不到圖片資料夾時改存 `%APPDATA%\ro-research\ro_client\ScreenShot\`（`SDL_GetPrefPath`）。資料夾不存在會自動建立。
- 檔名：照 `ScreenShot.js` 104 行 `ScreenShot (<時間戳記>).png`。Windows 檔名不能有冒號，所以 `:` 換成 `-`，例如 `ScreenShot (2026-12-06 11-47-20.358 (GMT +8)).png`。
- 時區：照 `ScreenShot.js` 45～46 行，`getTimezoneOffset()` 是「比 UTC 慢幾分鐘」，台灣是 −480，換算後寫成 `GMT +8`。

## 2. 完整快捷鍵對照表

「處理位置」是 ro_client 實際判斷按鍵的地方。所有按鍵先經過 `client_events.cpp` 50～55 行的 `translate_key`（自訂鍵轉回初始組合），依名稱處理的再交給 `client_hotkeys.cpp` 的 `hotkey_by_name`。

「實測」欄：**ui** 是 `--ui-test "key …"`（推 SDL 事件），**真鍵** 是用 `PostMessage` 送 `WM_KEYDOWN`／`WM_SYSKEYDOWN`（`sendkeys_hotkeys.ps1`），**單元** 是 `ro_hotkeys_test`。全部在 2026-12-06 用 tester3（Tester3，商人 Lv10）連本機 rathena 測。

### 2.1 roBrowserLegacy `ShortCutControls.js` 的項目

| 按鍵 | 功能 | roBrowserLegacy 出處 | ro_client 處理位置 | 實測 |
| :-- | :-- | :-- | :-- | :-- |
| F1～F9 | 快捷列第 1 排（`F1_1`～`F1_9`，`EXECUTE0`～`8`） | `ShortCutControls.js:15`～`63`；`UI/Components/ShortCut/ShortCut.js` | `client_events.cpp:97`（`ui_polish::hotkey_index_of_key`） | 沿用 ui-polish 的實測；本輪真鍵送 F10 確認 F 鍵在打字時會傳出去 |
| 1～9 | 快捷列第 2 排（`F2_*`） | `ShortCutControls.js:69`～`117` | 同上 | 單元（`F2_*` 仍在表中） |
| Q～O | 快捷列第 3 排（`F3_*`） | `ShortCutControls.js:123`～`171` | 同上 | 單元：R 對到 `F3_4` |
| A～L | 快捷列第 4 排（`F4_*`） | `ShortCutControls.js:177`～`225` | 同上 | 單元 |
| Alt+C | 建立聊天室（ChatRoomCreate） | `ShortCutControls.js:231` | `social_windows.cpp:296` | ui：視窗打開 |
| Alt+E | 背包 | `ShortCutControls.js:237` | `client_events.cpp:171` | ui：打開；真鍵：打開 |
| Alt+W | 手推車 | `ShortCutControls.js:243` | `client_events.cpp:112` | ui：打開（Tester3 有手推車） |
| Alt+G | 公會 | `ShortCutControls.js:249` | `client_events.cpp:117` | ui：打開 |
| Alt+J | 寵物 | `ShortCutControls.js:255` | `game_windows.cpp:172` | ui：打開 |
| Alt+L | 表情 | `ShortCutControls.js:261` | `game_windows.cpp:175` | ui：打開 |
| Alt+0 | 世界地圖（WorldMap） | `ShortCutControls.js:267` | `client_hotkeys.cpp:35`（`world_info.open("worldmap")`） | 預設 Alt+0（使用者決定，見 §1）。ui：WorldMap 改成 Shift+M 後按 Shift+M，世界地圖打開，標題提示顯示 `Shift+M` |
| Alt+Q | 裝備 | `ShortCutControls.js:273` | `client_events.cpp:130` | ui：打開 |
| Alt+A | 能力值 | `ShortCutControls.js:279` | `client_events.cpp:168` | ui：打開 |
| Alt+M | 巨集視窗（ShortCuts） | `ShortCutControls.js:285`；`ShortCuts.js:208`～`224` | `client_hotkeys.cpp:18` | ui、真鍵：log `hotkeys: ShortCuts shown`／`hidden`，截圖看得到視窗 |
| Alt+S | 技能 | `ShortCutControls.js:291` | `client_events.cpp:154` | ui：打開 |
| Alt+V | 基本資訊大／小（BasicInfo EXTEND） | `ShortCutControls.js:297`；`BasicInfoCommon.js:301`～`330` | `client_hotkeys.cpp:24` → `toggle_basic_info` | ui、真鍵：log `hotkeys: BasicInfo small`／`large`，截圖看到縮小版，選單跟著上移 |
| Alt+H | 好友 | `ShortCutControls.js:303` | `client_events.cpp:122` | ui：打開 |
| Alt+Z | 隊伍 | `ShortCutControls.js:309` | `client_events.cpp:126` | ui：打開 |
| Alt+R | 生命體資訊 | `ShortCutControls.js:315` | `game_windows.cpp:188` | ui、真鍵：Tester4 有生命體（Lif）時按一下打開「生命體」視窗、再按一下關掉（verify-companions.md（未公開） §2） |
| Alt+T | 生命體 AGGRESSIVE | `ShortCutControls.js:321`；`HomunInformations/HomunInformations.js:231`、`539`～`541`（切換 AI 的 `HOM_AGGRESSIVE`） | `game_windows.cpp:172` | 已照 roBrowser 改成切換主動攻擊（`homun_ai` 2 ↔ 1，原本是跟隨／待命）。ui、真鍵：log `hotkeys: HomunState ai 2`／`ai 1`，聊天框出現提示；野外實測生命體會自己攻擊附近魔物（verify-companions.md（未公開） §2、§3） |
| Ctrl+R | 傭兵資訊 | `ShortCutControls.js:327` | `game_windows.cpp:189` | ui、真鍵：召喚傭兵（Mina）後按一下打開「傭兵」視窗、再按一下關掉 |
| Ctrl+T | 傭兵 AGGRESSIVE | `ShortCutControls.js:333`；`MercenaryInformations/MercenaryInformations.js:143`、`357`～`359` | `game_windows.cpp:172` | 同 Alt+T，改成切換傭兵的主動攻擊（新增 `merc_ai`）。ui、真鍵：log `hotkeys: MercState ai 2`／`ai 1`；野外實測傭兵會自己攻擊附近魔物 |
| Alt+U | 任務 | `ShortCutControls.js:339` | `game_windows.cpp:171` | ui：打開 |
| Insert | 坐下／站起（`/sit`） | `ShortCutControls.js:345` | `client_events.cpp:165` | ui：Insert 坐下，Shift+Insert 不動，再按 Insert 站起 |
| F10 | 聊天框高度（ChatBox updateHeight） | `ShortCutControls.js:351`；`ChatBox.js:1112`～`1119`、`1460`～`1509` | `client_hotkeys.cpp:28` | ui、真鍵：log 依序 `ChatSize index 3, 4, 5, 6, 0, 1, 2`；截圖看到 6 行、15 行、隱藏、只剩輸入列 |
| F12 | 快捷列排數（ShortCut EXTEND） | `ShortCutControls.js:357` | `client_events.cpp:102` | ui：排數變多 |
| Ctrl+B | 銀行 | `ShortCutControls.js:363` | `world_info_windows.cpp:266` | ui：打開 |
| Ctrl+G | 氏族 | `ShortCutControls.js:369` | `world_info_windows.cpp:267` | ui：打開 |
| Alt+K | 成就 | `ShortCutControls.js:375` | `world_info_windows.cpp:265` | ui：打開 |
| Alt+1～Alt+9（巨集 0 預設不綁鍵） | 巨集 1～9、巨集 0（`EXECUTE_MACRO_*`） | `ShortCutControls.js:389`～`443`；`ShortCuts.js:226`～`255`、`374`～`389` | `client_hotkeys.cpp:44` | ui：Alt+4 送 `/lv`、Alt+0 送 `/...`、Alt+1（`/hide`）不送；真鍵：Alt+3 送 `/ho`。伺服器回「基本技能等級不足（表情）」，表示表情請求確實送到了（Tester3 的基本技能不夠，表情本身被拒） |
| Ctrl+1～Ctrl+9 | 旗幟表情（`EXECUTE_FLAG_*`） | `ShortCutControls.js:450`～`498`；`ShortCuts.js:51`～`61`、`391`～`403` | `client_hotkeys.cpp:53` | ui、真鍵：log `hotkeys: Flag1 emotion 13`，伺服器同樣回「基本技能等級不足（表情）」 |

### 2.2 不在 `ShortCutControls.js`、但 roBrowserLegacy 有的按鍵

| 按鍵 | 功能 | roBrowserLegacy 出處 | ro_client 處理位置 | 實測 |
| :-- | :-- | :-- | :-- | :-- |
| Alt+P | 截圖 | `Controls/ScreenShot.js:116`～`122`（自己掛 keydown，不在快捷鍵表） | `client_hotkeys.cpp:40` → `present()` 裡的 `take_screenshot`。本專案把它加進可改鍵的表（`ScreenShot`） | ui、真鍵：存出 1920×1200 PNG，左下角有時間戳記、右下角有 `scr_logo.bmp`；聊天框打字中按也有效 |
| ↑／↓（聊天輸入中） | 叫出之前送出的訊息 | `ChatBox.js:1074`～`1110`；`ChatBox/History.js` | `client_events.cpp:43`～`46` | ui：送出 `/bgm`、`/sound` 後，↑ 顯示 `/sound`、再 ↑ 顯示 `/bgm`、↓ 顯示 `/sound`、再 ↓ 變空白 |
| Ctrl+V、Shift+Insert（輸入框有焦點時） | 貼上剪貼簿的文字 | 瀏覽器的輸入框本來就有 | `client_events.cpp` 的 `clipboard`；登入畫面在 `login_screen.cpp`。規則見表格下方 | 單元測試 `test_clipboard` |
| Ctrl+C、Ctrl+Insert／Ctrl+X（聊天輸入中） | 複製／剪下整行輸入 | 同上 | `client_events.cpp` 的 `clipboard` | 按鍵判斷有單元測試 |
| Enter | 開始／送出聊天 | `ChatBox.js` `KEYS.ENTER` 分支 | `client_events.cpp`（原有） | 真鍵：輸入列出現 `> |` |
| Esc | 關掉最上層視窗等 | 各元件 `onKeyDown` | 原有 | 原有功能，本輪沒改 |

貼上的規則（2026-12-25 新增）：

- 聊天、數量、NPC 輸入、各視窗的輸入框和登入畫面都能貼。數字欄只收數字，長度照各欄原本的上限。
- 只貼第一個不是空白的行，不會自動送出。剪貼簿有兩行指令時，要分兩次複製。
- 輸入框沒有選取功能，所以複製和剪下都是整行。聊天以外的輸入框不能複製，因為裡面可能是密碼。

### 2.3 本專案自訂（roBrowserLegacy 沒有）

| 按鍵 | 功能 | ro_client 處理位置 | 實測 |
| :-- | :-- | :-- | :-- |
| Alt+O | 設定視窗 | `game_windows.cpp:176` | ui：打開 |
| Alt+/ | 指令說明 | `game_windows.cpp:177` | ui：打開 |
| Ctrl+Tab | 小地圖顯示／隱藏 | `client_events.cpp:108` | ui：切換 |
| R（死亡時） | 回儲存點（`CZ_RESTART`） | `client_events.cpp:161` | 這輪沒有讓角色死亡，**沒實測**；只確認活著按 R 沒反應 |

這三項（Alt+O、Alt+/、Ctrl+Tab）列在快捷鍵設定裡，標「（本專案）」。R 鍵復活不在表裡，原因是它和快捷列 F3_4 的初始鍵相同，放進表裡後只要改了 F3_4，R 就會被當成「已移走的初始組合」而丟掉。

## 3. 程式放在哪裡

| 檔案 | 內容 |
| :-- | :-- |
| `hotkeys.hpp`／`hotkeys.cpp`（新） | `ChatHistory`、聊天框高度循環、`chat_passes_shortcut`、`MacroWindow`、旗幟表、巨集預設值、截圖檔名與存檔（含 stb_image_write） |
| `client_hotkeys.cpp`（新） | `ClientApp::hotkey_by_name`、`toggle_basic_info`、`take_screenshot` |
| `key_bindings.cpp`／`.hpp` | 完整表、`match()`、`translate()` 的新規則與 `matched` 輸出 |
| `client_events.cpp` | 聊天輸入中放行快捷鍵、↑／↓ 歷史、依名稱處理的接點、R／Insert 的修飾鍵檢查、基本資訊雙擊 |
| `game_windows.cpp`／`.hpp` | 巨集視窗接進 GameWindows（`macro_id`），表情填入巨集，`--ui-test` 的 `open macro`、`click macro`、`type`／`enter`／`backspace`、`text` |
| `chat_box.cpp`／`.hpp` | 高度可變、只剩輸入列、隱藏、歷史、輸入中狀態變更時重畫 |
| `status_window.cpp`／`.hpp` | `BasicInfo` 縮小版 |
| `shortcut_window.cpp` | 每欄 22 列 |
| `client_app.cpp`／`.hpp`、`render_windows.cpp` | 偏好設定讀寫、`present()` 截圖接點、隱藏時不畫聊天框 |
| `client_options.cpp`／`.hpp` | `--screenshot-dir DIR` |
| `tests/hotkeys_test.cpp`（新） | `ro_hotkeys_test` |

`modules_expected.txt` 沒有改：巨集視窗是 GameWindows 自己的面板，不是新模組，`--list-modules --check` 照樣通過。

2026-12-23 起另外多了一項：緊急停止所有外掛，預設 Ctrl+Shift+F12（`PluginEmergencyStop`，本專案自己加的）。正在打字時也有效，可以在快捷鍵設定改鍵，見 [262 §3](../../2-dev/26-agent/262-client-plugin-platform.md)。

## 4. 新增的選項與偏好設定

- 命令列：`--screenshot-dir DIR`，Alt+P 的存檔資料夾。
- `--ui-test` 步驟：`text TEXT`（推一個 `SDL_EVENT_TEXT_INPUT`，可以在聊天輸入列打字）；`open macro`／`click macro ACTION ARG`；巨集輸入框有焦點時，`type`／`enter`／`backspace` 先給它。
- `preferences.ini`：`_MACRO_CMD.Num_0`～`Num_9`、`ChatBox.height`、`BasicInfoV5.reduce`、`Window.ShortCuts.x`／`.y`／`.show`，以及新項目的 `ShortCutControls.<名稱>`（例如 `ShortCutControls.Macro3=Alt+F3`）。

## 5. 怎麼測

```
# 單元測試
ctest --test-dir build -C Release -R hotkeys

# 連線測試（Git Bash；tester3）
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester3 --password tester --char Tester3 \
  --no-prefs --mute --no-bgm --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --screenshot-dir <暫存資料夾> \
  --ui-test "wait 9000;key Alt+M;click macro 1 3;type x;enter;key F10;key Alt+V;key Alt+4;key Ctrl+1;key Alt+0;key Alt+P;quit"

# 聊天歷史
--ui-test "wait 9000;key Return;text /bgm;key Return;key Return;key Up;shot a.bmp;key Down;shot b.bmp;quit"

# 改鍵：ShortCuts（第 45 列）改成 Alt+N、WorldMap（第 42 列）改成 Shift+M
--ui-test "wait 9000;open shortcut;click shortcut 1 45;key Alt+N;click shortcut 1 42;key Shift+M;click shortcut 2;open shortcut;key Alt+M;key Alt+N;key Shift+M;quit"
```

真鍵測試用 PowerShell：`Start-Process` 開 client（`--ui-test "wait 60000;quit"` 讓它自己結束），再跑 `sendkeys_hotkeys.ps1 -ProcessId <pid> -Keys "alt+M,wait:500,F10,alt+V,alt+P,ctrl+1,alt+3"`。用 `PostMessage` 送的按鍵不會產生 `WM_CHAR`，所以打字內容要用 `--ui-test` 的 `text` 測。

## 6. 實測結果（2026-12-06）

- `ro_hotkeys_test`、`ro_preferences_test`、`ro_ui_polish_test` 通過；ctest 35 項全過。`--list-modules --check ro_client/tests/modules_expected.txt` 回 `OK 15 modules, 15 phases, 184 module claims, 4 shared IDs, 0 failures`。
- ui-test log 摘錄：

  ```
  ui-test: key Alt + M
  hotkeys: ShortCuts shown
  hotkeys: ChatSize index 3 … 6, 0, 1
  hotkeys: BasicInfo small
  hotkeys: Macro4 '/lv'
  hotkeys: Flag1 emotion 13
  hotkeys: Macro1 '/hide' (nothing to send)
  hotkeys: Macro0 '/...'
  hotkeys: screenshot saved …\ScreenShot (2026-12-06 11-47-20.358 (GMT +8)).png
  ```
  巨集視窗點第 3 格、打 `x`、按 Enter 後，畫面上 Macro 3 變成 `/hox`。Alt+Shift+E 沒有打開背包，Alt+0 沒有打開世界地圖（執行了巨集 0）。
- 真鍵（`WM_SYSKEYDOWN`／`WM_KEYDOWN`）：Alt+M、F10、Alt+V、Alt+P、Ctrl+1、Alt+3、Alt+E 都有反應，log 與截圖都對得上。聊天輸入中按 Alt+P 也能截圖，截下來的畫面看得到輸入列。
- 改鍵：ShortCuts 改成 Alt+N、WorldMap 改成 Shift+M 並套用後，Alt+M 沒反應、Alt+N 開巨集、Shift+M 開世界地圖（標題提示也變成 `Shift+M`），Alt+0 仍是巨集 0。
- 測完 DB：Tester3 的 SP 因為坐著回到 40，已改回 37；其他欄位和 `sc_data` 518 都和測試前一樣。

## 7. 沒做或沒測到

- 預設 Alt+0：roBrowserLegacy 的表會讓 Alt+0 執行巨集 0；使用者 2026-12-06 決定維持開世界地圖，Macro10 預設不綁鍵。上面 ui 測試的 Alt+0 結果是改之前的行為。
- 聊天框預設高度：`ChatBox.js` 預設 3 行；使用者 2026-12-06 決定改成 6 行（原本固定 8 行）。按 F10 切換，高度會存進偏好設定。
- HomunState／MercState：已在 verify-companions 改成和 roBrowserLegacy 一樣切換主動攻擊，Alt+R、Alt+T、Ctrl+R、Ctrl+T 都用 Tester4 實測過，見 verify-companions.md（未公開）。
- 死亡時 R 鍵復活沒實測（沒有讓 Tester3 死亡）。
- 巨集輸入框點下去不會全選（roBrowser 是 `input.select()`，本專案的輸入框沒有選取功能），打字會接在原本的內容後面。
- 密語對象欄的歷史（`_historyNickName`）沒做，本專案的聊天框沒有獨立的對象欄。
- 聊天框的「大小」按鈕（`ChatBox.js` 478～487 行 `updateHeight(true)`）沒有加；`hotkeys::next_chat_height` 已經支援 `always_visible`。
- 截圖的時間戳記用本專案的字型，不是 `bold 16px Arial`。
- `world_info_windows.cpp:264` 的 Alt+0 判斷保留沒刪：一般情況下 Alt+0 已在 `hotkey_by_name` 處理掉，只有世界資訊類視窗的輸入框有焦點時才會走到它。
