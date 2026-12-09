# 郵件（RODEX）與新式精煉介面

分支 `feature/ro-client-mail-refine`。這次補上 `docs/archive/ro-client-features/ui-windows.md` §7「沒做的」裡的兩項：RODEX 郵件，以及伺服器用 `ZC_OPEN_REFINING_UI` 開的新式精煉視窗。視窗外觀用本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖。

## 1. 做了什麼

### 1.1 郵件

| 功能 | 說明 |
| :-- | :-- |
| 信箱 | 一般、帳號、退回三個分頁，每頁 6 封，可以翻頁。每列顯示未讀／已讀圖示、標題、寄件人、剩餘天數，有附件時標 `Z`（Zeny）或 `物`（物品） |
| 搜尋 | 依標題或寄件人搜尋，結果放在第 4 個「搜尋結果」分頁。關鍵字要超過 2 bytes（照 `Rodex.js`） |
| 重新整理、全部領取、全部刪除 | 全部領取、全部刪除會先跳確認（msg 3594／3590）。全部刪除時會跳過還有附件的郵件，並提示 msg 2612 |
| 讀信 | 點標題開讀信視窗，顯示寄件人、標題、內文（自動換行）、Zeny、附件圖示與數量 |
| 領取 | 「領取 Zeny」送 `0x09f1`，「領取物品」送 `0x09f3`。成功後按鈕消失，聊天框顯示結果 |
| 刪信 | 確認（msg 356）後送 `0x09f5`。還有附件時 client 先擋下，因為 rathena 對這種要求不回應 |
| 回覆 | 讀信視窗的「回覆」或信箱列表裡點寄件人，開寫信視窗並填好收件人 |
| 寫信 | 收件人、標題（預設 `TITLE`，msg 3575）、內文（Enter 換行）、Zeny |
| 收件人檢查 | 按「確認」送 `0x0b97`，找到的話顯示「Lv、職業、#char_id」，找不到時提示 msg 2615。沒檢查過不能寄（msg 2611） |
| 附件 | 寫信視窗開著時，在背包雙擊物品就會附加。單件直接附上；一疊會先問數量。最多 5 格，點附件格可取回。顯示目前重量和 2000 的上限 |
| 手續費 | 每件附件 2500，加上 Zeny 的 2%。不夠付時費用顯示紅字，按寄出時提示 msg 2643 |
| 寄出 | 送 `0x0a6e`，接著送 `0x0a03`（roBrowser 也是寄完就送取消寫信）。收到 `0x09ed` 後關閉寫信視窗，信箱開著的話會重新整理 |
| 新郵件提示 | 收到 `0x09e7`（有未讀）時，右上角出現「新郵件」按鈕，點了打開信箱 |
| 指令 | `/mail` 開關信箱（本專案自訂，roBrowser 沒有這個指令）。`Esc` 關最上層的郵件／精煉視窗 |

### 1.2 新式精煉介面

| 功能 | 說明 |
| :-- | :-- |
| 開啟 | 伺服器送 `0x0aa0` 時打開。rathena 由 `@refineui`、script 指令 `refineui`（NPC 用）觸發，需要 `conf/battle/feature.conf` 的 `feature.refineui` 開著 |
| 放入物品 | 精煉視窗開著時，在背包雙擊武器、防具或影子裝備（沒穿在身上的），送 `0x0aa1` |
| 材料清單 | 收到 `0x0aa2` 後，列出每種材料的圖示、背包數量／需求 1、成功率、費用。背包不夠時數量顯示紅字 |
| 鐵匠的祝福 | 精煉值需要祝福時（`0x0aa2` 的 blessing 欄位不為 0）多一列，可以勾選。數量不夠時提示 msg 2969 |
| 精煉 | 選好材料按「精煉」送 `0x0aa3`。等結果時顯示「精煉中…」 |
| 結果 | 收到 `0x0188` 後顯示「精煉成功！」或「精煉失敗！」，並顯示連續第幾次。降級時加註「精煉值下降」；物品損毀時顯示 msg 3246，並清空物品格 |
| 連續精煉 | 結果出來後可以按「再精煉一次」，用同一種材料繼續（roBrowser 的 hammer 模式），也可以按「返回」回到材料清單。材料、Zeny、祝福不夠時，按下去會提示 msg 3243／3244／3245 |
| 前置檢查 | 材料 0 個、Zeny 不夠、祝福不夠時，client 先擋下並提示，不送封包 |
| 取出、關閉 | 「取出」清掉物品格。關閉送 `0x0aa4` |
| 全服公告 | 收到 `0x0ada` 時，在聊天框顯示 msg 3271／3272（沒有實測，見 §6；2026-12-05 已實測（見 live-verify.md）） |

## 2. 程式放在哪裡

新檔案：

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/mail_refine_data.hpp/.cpp` | `MailRefineData`：解析郵件與精煉封包、組送出的封包（outbox）、聊天框提示（notices）、各封包長度（`add_lengths`） |
| `ro_client/src/windows/mail_window.hpp/.cpp` | `MailBoxWindow`、`MailReadWindow`、`MailWriteWindow`、`MailIcon` |
| `ro_client/src/windows/refine_window.hpp/.cpp` | `RefineWindow` |
| `ro_client/src/windows/mail_refine_windows.hpp/.cpp` | `MailRefineWindows`：管理這 5 個視窗的順序、輸入、拖曳、`/mail` 指令、背包雙擊、`--ui-test` 動作 |

改到的既有檔案（只加接點）：

- `ro_client/src/ui/game_windows.hpp/.cpp`：`GameWindows` 多一個 `mail_refine` 成員。指令、按鍵、文字輸入、滑鼠、滾輪、繪製都轉給它（標了 `// mail_refine` 的行）。`--ui-test` 多了 `type`、`enter`、`backspace`、`bag` 四個動作。
- `ro_client/src/ui/window_context.hpp`：多一個 `MailRefineData* mail` 欄位。
- `ro_client/src/app/main.cpp`：
  - `Online` 多一個 `MailRefineData mail_refine` 成員。
  - 封包 `default:` 分支先交給 `mail_refine.handle`。`0x0188` 會往下傳，原本 `WindowData` 對精煉值和聊天訊息的處理不變。
  - `update()` 送出 outbox、把 notices 加進聊天框。
  - 註冊封包長度。
  - `window_context()` 填入 Zeny、角色名稱、物品名稱函式。
  - 背包雙擊時先問 `mail_refine.bag_double_click`。
- `ro_client/CMakeLists.txt`：加入上面的新檔案。

## 3. 參考的 roBrowserLegacy 檔案與數值

| 來源 | 用到的部分 |
| :-- | :-- |
| `upstream/roBrowserLegacy/src/UI/Components/Rodex/Rodex.js` | 三個分頁加搜尋分頁、每頁 6 封（`pageSize`）、搜尋類型（1 標題、2 寄件人）、關鍵字長度限制、全部領取／全部刪除的確認、`Esc` 關信箱 |
| `upstream/roBrowserLegacy/src/UI/Components/Rodex/ReadRodex.js` | 讀信版面、領取按鈕、刪除確認 msg 356、回覆 |
| `upstream/roBrowserLegacy/src/UI/Components/Rodex/WriteRodex.js` | 手續費 `updateTax`（附件數 × 2500 + Zeny × 2%）、重量上限 2000、5 個附件格、要先檢查收件人（msg 2611）、寄完送取消寫信 |
| `upstream/roBrowserLegacy/src/UI/Components/Rodex/RodexIcon.js` | 未讀郵件圖示，點了開信箱 |
| `upstream/roBrowserLegacy/src/Engine/MapEngine/Rodex.js` | 各封包的處理與結果訊息編號（2587～2597、2611～2615、2643、2907、1038） |
| `upstream/roBrowserLegacy/src/UI/Components/Refine/Refine.js` | 放入物品、材料選擇、祝福（`BSB_ITID` 6635）、hammer 連續精煉、訊息 2967～2972、3242～3246、3285 |
| `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js` | 精煉視窗開著時，雙擊武器、防具、影子裝備會送去精煉 |

伺服器端對照（PACKETVER 20260219）：

- `upstream/rathena/src/map/clif.cpp`：`clif_Mail_*`、`clif_parse_Mail_*`、`clif_refineui_*`、`clif_refine`、`clif_broadcast_refine_result`。
- `upstream/rathena/src/map/packets_struct.hpp`。
- 送給伺服器的封包號碼，用編譯過的封包表（`clif_packetdb.hpp` + `clif_shuffle.hpp`，後定義的覆蓋前面）逐一確認：
  - `0x0ac0`、`0x0ac1`、`0x09e9`、`0x09ea`、`0x09f1`、`0x09f3`、`0x09f5`
  - `0x0a03`、`0x0a04`、`0x0a06`、`0x0a08`、`0x0a6e`、`0x0b97`
  - `0x0aa1`、`0x0aa3`、`0x0aa4`
- `0x09e9`（關信箱）在 rathena 是 `clif_parse_dull`，伺服器收到後不做事。

其他數值：

- `upstream/rathena/conf/battle/misc.conf`：`mail_attachment_price` 2500、`mail_zeny_fee` 2、`mail_attachment_weight` 2000、`mail_daily_count` 100。
- `upstream/rathena/src/common/mmo.hpp`：`MAIL_MAX_ITEM` 5、`MAIL_TITLE_LENGTH` 40、`MAIL_BODY_LENGTH` 500。
- 精煉材料、成功率、費用都由伺服器在 `0x0aa2` 送來，client 不另存一份表。資料來源是 `upstream/rathena/db/re/refine.yml`。

訊息文字：twRO 的 `msgstringtable` 在這些編號上是亂碼，所以用本專案自己的中文，程式裡註明對應的 msg 編號與 MSI 名稱。

## 4. 和 roBrowser 不一樣的地方

- 開信箱的封包：用 `0x0ac0`（`CZ_OPEN_RODEXBOX`），roBrowser 用 `0x09e8`。rathena 在 PACKETVER ≥ 20170419 時，`clif_parse_Mail_refreshinbox` 從 offset 2 讀 mail id，一律用 `0x0ac2` 回整個信箱。
- 新郵件不自動開信箱：伺服器主動送 `0x0ac2` 時，roBrowser 的 `initData` 會把信箱打開。這裡只更新資料並顯示「新郵件」按鈕，由玩家自己點。
- 標題、內文長度：用 UTF-8 bytes 限制（標題 39、內文 499，對應 rathena 的 40／500 減掉結尾 NUL）。roBrowser 用 JS 字元數（標題 23）。中文一個字佔 3 bytes，所以這裡可以打的中文字比較少，但不會被伺服器截斷。
- 開信箱的方式：roBrowser 沒有快捷鍵，也沒有指令，只能從 BasicInfo 的郵件按鈕和 RodexIcon 開。這裡另外加了 `/mail`。
- 精煉動畫：官方視窗會播 `refining_renewal/*.bmp` 動畫。這裡改用文字和色塊顯示狀態。

## 5. 怎麼測

`--ui-test` 新增的動作：

- `type 文字`：在目前焦點的輸入框打字。
- `enter`：在目前焦點的輸入框按 Enter。
- `backspace [N]`：在目前焦點的輸入框按 N 次 Backspace。
- `bag 物品ID`：雙擊背包裡第一個該物品（沒穿著的）。

視窗名稱有 `mail`、`mailread`、`mailwrite`、`refine`、`mailicon`。動作編號見各視窗 `.hpp` 的 `enum Action`；`open mail` 開信箱。

```sh
# 例：寄一封有附件的信給自己，再讀信、領取、刪除
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user 帳號 --password 密碼 --mute --no-bgm \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 7000;say @zeny 100000;say @item 501 5;wait 1500;open mail;wait 1500;click mail 2;wait 1500;\
click mailwrite 1 0;type 自己的角色名;enter;wait 1000;click mailwrite 1 1;backspace 10;type 測試;\
click mailwrite 1 3;type 1000;bag 501;click mailwrite 4;backspace 5;type 3;click mailwrite 6;wait 1000;\
click mailwrite 3;wait 3000;click mail 9 0;wait 1500;click mailread 1;click mailread 2;wait 1500;\
click mailread 3;click mailread 5;wait 1500;shot m.bmp;quit"

# 例：精煉
--ui-test "wait 7000;say @item 1201;say @item 1010 3;wait 1000;say @refineui;wait 1500;bag 1201;wait 1500;\
click refine 1 0;click refine 3;wait 1500;shot r.bmp;quit"
```

GM 指令要帳號 `group_id` 夠高（測試時暫時設成 99）。

## 6. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester4、角色 Tester4，prontera 160,191）

每個功能都截了圖確認。截圖放在工作暫存資料夾，沒有進 repo。郵件只寄給 Tester4 自己（RODEX 允許寄給自己）。帳號、退回分頁的郵件是直接在 `mail` 表插入測試資料。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 開信箱 | `open mail` | 送 `0x0ac0`（26 bytes），收到 `0x0ac2`（5 bytes，空信箱），顯示「沒有郵件」 |
| 收件人檢查（找不到） | 收件人填 `NoSuchName99`，按確認 | 送 `0x0b97`，收到 `0x0a51`（char_id 0），聊天框「找不到這個收件人」 |
| 收件人檢查（找到） | 收件人填 `Tester4`，按 Enter | 收到 `0x0a51`，顯示「Lv1 初心者 #150003」 |
| 附件 | 背包雙擊紅色藥水（數量填 3）、短劍 | 各送 `0x0a04`，收到 `0x0b3f`。附件格顯示 2 個圖示，手續費 5,020（2 × 2500 + 1000 × 2%），重量 61 / 2000 |
| 寄出 | 標題「測試信件」、內文兩行、Zeny 1000 | 送 `0x0a6e`（113 bytes）、`0x0a03`，收到 `0x09ed`（成功）、`0x09e7`。信箱重新整理後列出 1 封，標 `Z+物`，剩 15 天。Zeny 100,000 → 93,980 |
| 新郵件提示 | 寄出後 | 右上角出現「新郵件」按鈕；重新登入後點按鈕送 `0x0ac0`，信箱打開 |
| 讀信 | 點標題 | 送 `0x09ea`，收到 `0x0b63`（176 bytes）。內文兩行、Zeny 1,000、兩個附件都顯示正確 |
| 領取 | 領取 Zeny、領取物品 | `0x09f1` → `0x09f2`、`0x09f3` → `0x09f4`。Zeny 93,980 → 94,980，重量 14 → 75 |
| 刪信 | 刪除 → 確認 | 送 `0x09f5`，收到 `0x09f6`。列表那一列變成「這封郵件已刪除」 |
| 分頁、翻頁 | 插入 7 封一般、1 封帳號（Zeny 500）、1 封退回（紅色藥水 2）測試信 | 一般分頁第 1 頁 6 封、第 2 頁 1 封。帳號、退回分頁各 1 封，讀信和領取都正常 |
| 搜尋 | 標題搜尋「測試」 | 「搜尋結果」分頁只列出「Notice 7 測試搜尋」 |
| 全部刪除 | 全部刪除 → 確認 | 送 9 個 `0x09f5`，收到 9 個 `0x09f6`，最後收到空的 `0x0ac2` |
| 寫信的數量輸入、手續費不足 | 雙擊一疊紅色藥水；Zeny 填 99999999 | 顯示數量輸入列。手續費 1,999,999 顯示紅字，寄出時提示「Zeny 不夠付寄送金額和手續費」，沒有送封包 |
| 取回附件 | 點附件格 | 送 `0x0a06`，收到 `0x0a07` |
| 取消寫信 | 按取消 | 送 `0x0a03` |
| 精煉：開啟 | `@refineui` | 收到 `0x0aa0`，視窗提示「在背包雙擊要精煉的武器或防具」 |
| 精煉：材料不足 | 放入棉襯衫，按精煉 | 送 `0x0aa1`，收到 `0x0aa2`（34 bytes，3 種材料）。材料都是 0 / 1 紅字，提示「精煉材料不足：背包裡沒有 鋁」，沒有送封包 |
| 精煉：成功 | 短劍 + 強化武器金屬-級數一（100%） | 送 `0x0aa3`，收到 `0x07fa`、`0x0188`（成功）、新的 `0x0aa2`。顯示「精煉成功！第 1 次」。按「再精煉一次」成功變 +2，按「返回」回到材料清單 |
| 精煉：Zeny 不足 | +9 笨拙短劍，選高濃縮神之金屬（20,000 z），Zeny 只剩 80 | 提示「Zeny 不足」，沒有送封包 |
| 精煉：失敗（用祝福） | +9 笨拙短劍，高濃縮神之金屬（19%）+ 鐵匠的祝福 4 個，連續 3 次 | 三次都失敗，`0x0188` result 3。仍是 +9，祝福 12 → 0 |
| 精煉：失敗（降級） | 不用祝福再精煉一次 | 失敗，result 2。顯示「精煉失敗！（精煉值下降）」，變成 +8 |
| 精煉：失敗（損毀） | +8 笨拙短劍，強化武器金屬-級數一（Normal，`BreakingRate` 10000） | 失敗，result 1。顯示「物品已損毀」，物品格清空；按「返回」回到等待放入物品 |
| 精煉：連續精煉時材料不足 | 強化武器金屬 1 個，精煉成功後按「再精煉一次」 | 提示「精煉材料不足，請再確認」（msg 3243），沒有送封包 |
| 關閉 | 按 X | 送 `0x0aa4` |

建置與測試：`cmake --build <worktree>/build --config Release` 沒有錯誤或警告；`ctest -C Release` 14 個測試全部通過。

測試前後 Tester4 的資料：

- 測試前用 mariadb-dump 備份 `char`（char_id 150003）與 `login`（account_id 2000003）兩列。`inventory`、`cart_inventory`、`skill`、`quest`、`hotkey`、`sc_data`、`char_reg_num`、`mail`、`mail_attachments` 原本都是 0 筆。
- 測試後刪掉多出來的資料，包括：
  - 背包。
  - `sc_data`：寄信時 rathena 會因 `mail_daily_count` 建立 `SC_DAILYSENDMAILCNT`（type 672）。
  - 所有郵件與附件。
- `char` 列的 `zeny`、`uniqueitem_counter`、`last_login`，以及 `login` 列的 `group_id`、`logincount`、`lastlogin`、`web_auth_token` 都改回原值。重新 dump 後與備份比對，兩列完全相同。
- `mail` 表的 AUTO_INCREMENT 計數器在測試中增加了，沒有改回。

## 7. 沒做的、已知問題

| 項目 | 說明 |
| :-- | :-- |
| 精煉全服公告（`0x0ada`） | 有解析，但 rathena 只在 `refine.yml` 設了 `BroadcastSuccess`／`BroadcastFailure` 的精煉值才會送，這次沒有測到；已實測（見 live-verify.md） |
| 背包撿到物品時的精煉值 | `ro_core/src/protocol.cpp` 的 `decode_pickup_result`（`0x0b41`）沒有讀精煉值，所以用 `@item2` 產生的 +9 物品，剛進背包時名稱沒有 `+9`。精煉結果（`0x0188`）回來或重新登入後就正確。這是既有程式的問題，這次沒有修 |
| 郵件附件拖放 | 附件用背包雙擊加入。roBrowser 用拖放（`WriteRodex` onDrop），這裡沒做拖放 |
| BasicInfo 的郵件按鈕 | 基本資訊框沒有加郵件按鈕，要用 `/mail` 或「新郵件」按鈕開 |
| 舊版郵件（`0x023f` 等，PACKETVER < 20150513） | 不需要，20260219 只用 RODEX |
| 精煉動畫、音效 | 沒做，只用文字顯示 |
| 信箱分段載入 | rathena 在這個版本收到開信箱或重新整理時一律回整個信箱（`0x0ac2`），所以沒有做往下捲動再要舊信的流程 |
