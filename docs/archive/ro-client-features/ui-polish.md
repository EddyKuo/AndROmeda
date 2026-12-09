# 介面細節補完（ui-polish）

分支 `feature/ro-client-ui-polish`。前幾輪文件「還沒做」裡的介面細節，這次逐項對照 roBrowserLegacy：它有的照做，沒有的寫進 §7 並附原因。外觀一樣是本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有拿官方介面圖來用。封包以 rathena、PACKETVER 20260219 Main 為準。

## 1. 做了什麼

| 項目 | 原本記在哪裡 | roBrowserLegacy 依據 | 這次的做法 |
| :-- | :-- | :-- | :-- |
| ItemInfo「預覽」按鈕 | `ui-partials.md` §7 | `src/UI/Components/ItemInfo/ItemInfo.js` 562～582 行：`.btn_mounting`，`canPreviewItem` 通過才顯示 | 物品資訊視窗圖片下方加「預覽」，按了在視窗右邊打開既有的 ItemPreview（`ui-equip-misc.md`）。能不能預覽用 `EquipMiscWindows::can_preview` 判斷：頭上／中／下、造型頭飾、造型披肩，而且外觀表有這件的 `view_id` |
| ItemInfo「閱讀」按鈕 | `ui-equip-misc.md` §7 | `ItemInfo.js` 515 行 `.event_view`：雜項物品有書就能從物品資訊打開 | 雜項物品有 `data/book/<ID>.txt` 時多一顆「閱讀」，打開既有的書本視窗 |
| ItemInfo「比較」按鈕 | `ui-partials.md` §7 | roBrowser 的 ItemInfo 沒有比較按鈕；比較視窗是 `InventoryCommon.js` 在背包右鍵時打開 | 不加按鈕。背包右鍵本來就會同時開物品資訊和比較視窗，和 roBrowser 一樣 |
| 密語提示音 | `ui-partials.md` §4、§7 | `src/UI/Components/WhisperBox/WhisperBox.js` 88～97 行：`show(name, true)` 在開新視窗、`alarm1to1` 為真時播 `버튼소리.wav`。254～255 行的 `addText` 一律用 `show(name, true)`，所以收到或送出都會響 | 密語讓新視窗打開時播 `버튼소리.wav`（`partials_windows.cpp` `follow_server`），音量照主角位置算 |
| `open1to1Stranger`／`open1to1Friend` | `ui-partials.md` §7 | `WhisperBox.js` 46～49 行的三個偏好設定；`src/Engine/MapEngine/PrivateMessage.js` 26 行 `getShouldOpenWhisperBox`：已開的視窗一律收，好友看 `open1to1Friend`，其他人看 `open1to1Stranger` | `ui_polish::whisper_to_box` 照同樣規則判斷。不進視窗的密語回到聊天框，顯示 `(To …)`／`(From …)`。設定視窗多一節「密語視窗（WhisperBox）」，三個開關，存成 `WhisperBox.open1to1Stranger`、`WhisperBox.open1to1Friend`、`WhisperBox.alarm1to1` |
| 拖放 | `mail-refine.md` §7、`ui-shop-enchant.md` §7 | `WriteRodex` onDrop、`Refine` onDrop、`EnchantGrade`／`LaphineSys`／`LaphineUpg`／`ItemReform` onDrop、`Storage`／`CartItems` onDrop、`ShortCut.js` 778 行 `onDrop`、`Equipment` onDrop | 從背包拖物品放開時，依視窗由上而下找接收者（`GameWindows::bag_drop`）：打造材料、附魔類視窗（照背包雙擊的處理）、裝備切換、寫信附件（跳數量框）、精煉。main.cpp 另外接了交易視窗、裝備視窗（直接穿上）、倉庫、手推車，以及倉庫／手推車拖回背包（跳數量框） |
| 快捷列多排 | `char-manage.md` §7 | `src/UI/Components/ShortCut/ShortCut.js`：4 排 × 9 格（286 行 `_rowCount` 最多 4）；237～240 行 `EXTEND` 是 `(size + 1) % (rows + 1)`；942 行關閉設成 0。`src/Preferences/ShortCutControls.js`：`F1_*` F1～F9、`F2_*` 1～9、`F3_*` Q～O、`F4_*` A～L，`SkillBarSize` F12 | 快捷列改成 4 排疊起來，F12 或左邊的「＋」輪流顯示 0～4 排，「x」收起。每排有自己的按鍵，格子下方寫目前綁定的鍵。排數存成 `ShortCut.size` |
| 快捷列拖放 | — | `ShortCut.js` 750 行 `removeElement`、778 行 `onDrop`：放下前先清掉目標那一排裡同一個物品／技能（技能還要同等級） | `ui_polish::hotkey_drop` 照做：同一排裡拖是「移動」，拖到別排是「複製」。物品、技能從背包或技能視窗拖上來也走這條。按住不動放開就是使用 |
| 快捷鍵設定 | `char-manage.md` §7 | `ShortCutControls.js` | 快捷鍵設定視窗多了 `F2_1`～`F4_9` 和 `SkillBarSize`。視窗每欄改成 19 列才放得下（`shortcut_window.cpp`） |
| 視窗開關狀態、背包分頁 | `char-manage.md` §7 | 各元件 `_preferences.show`；`InventoryCommon.js` 140 行的 `Preferences.get`（含 `tab`） | 存成 `Window.<名稱>.show` 與 `Inventory.tab`。讀回時只會「打開」視窗，命令列已經打開的不會被關掉。快捷鍵設定視窗是對話框，不存 |
| 視窗大小 | `char-manage.md` §7 | `InventoryCommon.js` 有 `width`／`height` | 不做。本專案的視窗都不能拉大小，沒有東西可存 |
| 標題提示跟著自訂快捷鍵 | `char-manage.md` §7 | `ShortCut.js` 的 `updateAllTooltips` 只處理快捷列；視窗標題的提示是本專案自己加的 | `ui_polish::translate_hint`：標題提示開頭若是某個可自訂快捷鍵的初始組合（例如 `Alt+E`），就換成目前的組合；清空的快捷鍵就拿掉組合。`ui::window`、`ui::Panel::begin` 和背包視窗都會套用 |
| 斷線回登入時記住帳號 | `char-manage.md` §7 | `src/UI/Components/WinLogin/WinLoginCommon.js` 24 行 `Preferences.get('WinLogin', {saveID: true, ID: ''})`、91 行填入帳號、139 行切換、153～163 行連線時存檔 | 登入畫面多一顆「記住帳號」勾選鈕。勾著時帳號欄自動填上次的帳號，密碼留空。存成 `WinLogin.saveID`、`WinLogin.ID` |
| BasicInfo 選單（含郵件按鈕） | `mail-refine.md` §7 | `src/UI/Components/BasicInfo/BasicInfoV5.html`（PACKETVER ≥ 20200520 顯示）；`BasicInfoCommon.js` 101 行 `dispatchButton`，137 行郵件按鈕 `Rodex.toggle()`；163～181 行 `btn_open`／`btn_close` 存 `_preferences.buttons` | 基本資訊框下方加 15 顆按鈕：能力、裝備、背包、技能、隊伍、公會、任務、地圖、導航、選單、銀行、郵件、成就、簽到、聲望，最後一顆「收合」。V5 隱藏的 battle、replay、tipbox、shortcut、agency 沒放。收合狀態存成 `BasicInfoV5.buttons` |
| 精煉動畫 | `mail-refine.md` §7 | `src/UI/Components/Refine/Refine.js` 1178～1212 行 `onAnimateResult`：收到結果後先播 process（14 張，每張 50 ms），再播 success（9 張）或 fail（15 張），播完才更新畫面 | 不用官方圖，改畫一條金色進度條：700 ms 填滿，接著成功閃綠、失敗閃紅（成功共 1150 ms、失敗 1450 ms）。動畫期間橫幅寫「精煉中…」，「再精煉一次」停用 |
| 精煉音效 | `mail-refine.md` §7 | `Refine.js` 本身沒有音效。音效來自 `ZC_NOTIFY_EFFECT`：`src/Engine/MapEngine/Skill.js` 63 行 `onSpecialEffect` 把 effect 0～9 對到 `EF_ANGEL`、`EF_JOBLVUP`、`EF_REFINEFAIL`、`EF_REFINEOK` 等；`src/DB/Effects/EffectTable.js` 4100～4115 行，154 帶 `effect/bs_refinesuccess`、155 帶 `effect/bs_refinefailed` | main.cpp `case zc_notify_effect` 照同一張表送出特效 371、158、155、154、305、306、338、582（8 號在 roBrowser 是 undefined，跳過）。精煉成功就會出現 154 的特效與音效 |

## 2. 程式放在哪裡

新程式都放在新檔案，接 `game_windows`；main.cpp 只加接點（搜尋 `ui-polish` 或 `ui_polish`）。

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/ui/ui_polish.hpp`、`ui_polish.cpp` | 不碰視窗的函式：`hotkey_drop`、`hotkey_index_of_key`、`hotkey_control_name`、`translate_hint`、`push_key`、`restore_shown`／`store_shown`、`load_login`／`store_login`、`whisper_to_box`、`refine_progress`／`refine_animation_ms` |
| `ro_client/src/ui/ui_polish_ui.cpp` | `install_hint_filter` 與 `BasicInfoMenu`（選單按鈕的版面、名稱、對應的快捷鍵） |
| `ro_client/src/ui/ui_polish_windows.cpp` | `GameWindows` 新增的成員：`bag_drop`、`shown_windows`、`polish_mouse_down`（選單按鈕）、`polish_after_click`（物品資訊的預覽、閱讀）、`polish_draw` |
| `ro_client/src/ui/hotkey_bar.hpp/.cpp` | 改寫成 4 排、加關閉與擴充鈕、格子下方的鍵名 |
| `ro_client/src/app/key_bindings.hpp/.cpp` | 新增 `F2_1`～`F4_9`、`SkillBarSize`；`find(名稱)`、`current(名稱)` |
| `ro_client/src/partials_*`、`equip_misc_windows.*`、`mail_refine_windows.*` | 各自的 `bag_drop`、物品資訊的按鈕、密語判斷與提示音 |
| `ro_client/src/windows/refine_window.hpp/.cpp` | 精煉動畫 |
| `ro_client/src/settings_window.*`、`preferences.cpp` | 密語的三個開關與存檔 |
| `ro_client/src/login/login_screen.hpp/.cpp` | 「記住帳號」鈕 |
| `ro_client/src/ui/ui.hpp/.cpp`、`ui_panel.cpp`、`inventory_window.cpp` | 標題提示經過 `filter_hint` |
| `ro_client/tests/ui_polish_test.cpp` | `ro_ui_polish_test`：快捷列拖放、按鍵對應、標題提示、偏好設定、密語規則、精煉時間 |

## 3. 跟 roBrowserLegacy 不一樣的地方

- 快捷列的按鍵：F1～F9 一定給快捷列。1～9、Q～O、A～L 只有在那一格有東西、而且沒按 Alt／Ctrl／Shift 時才算快捷列，空格就照原本的用途（例如 R 原本是死亡時回儲存點，只有 `F3_4` 那格放了東西才會被快捷列拿走）。roBrowser 是在聊天框沒焦點時把這些鍵一律交給快捷列（推論，依 `ShortCutControls.js` 的定義，沒有逐行追 `KeyEventHandler`）。
- 快捷列右鍵：沿用本專案原本的做法，右鍵清掉那一格。roBrowser 右鍵是顯示物品／技能資訊。
- 伺服器的快捷列換排：快捷列直接顯示伺服器清單的 0～35 格，不再用原本的「換排」位移。
- 標題提示：視窗重畫時才會換成新的組合，改完快捷鍵要等視窗下次重畫。
- 記住帳號的存檔時機：roBrowser 按下連線就存（`WinLoginCommon.js` 153～163 行）；這裡要登入成功後才存，斷線回到登入畫面時也會存一次。所以在登入畫面取消勾選後直接結束，設定檔裡仍是勾選。
- BasicInfo 選單：按鈕沒有圖示，用文字。能力、裝備、背包、技能、隊伍、公會這幾顆是送出對應的快捷鍵（`ui_polish::push_key`，所以自訂快捷鍵後一樣有效）；其他直接打開視窗。選單畫在其他視窗下面，被蓋住的地方點不到。
- 精煉動畫：roBrowser 的 waiting、ready、success_wait、fail_wait 循環圖沒有做，只做收到結果後的那一段。

## 4. 怎麼測

在 worktree 根目錄，偏好設定檔放在工作暫存資料夾（不寫 `%APPDATA%`）：

```sh
T=<暫存資料夾>
C="MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user tester4 --password tester \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js"

# 快捷列 4 排（F12 三次）、偏好設定檔
$C --prefs $T/prefs1.ini --inventory --ui-test "wait 6000;say @item 501 5;say @item 2220 1;say @item 1201 1;\
say @item 11000 1;wait 1500;key F12;key F12;key F12;wait 800;shot $T/s1.bmp;quit"

# 快捷列拖放、自訂鍵（prefs2 多了 ShortCutControls.Inventory=Alt+I、ShortCutControls.F1_1=Z）、BasicInfo 選單
$C --prefs $T/prefs2.ini --trace --ui-test "wait 7000;drag 1043 77 537 621;wait 1200;drag 1043 77 571 667;\
wait 1200;drag 537 621 639 621;wait 1200;shot $T/s2a.bmp;key 2;wait 1000;key Z;wait 800;key F4;wait 1000;\
drag 115 138 115 138;wait 800;drag 114 158 114 158;wait 1500;shot $T/s2c.bmp;quit"

# 物品資訊預覽、背包拖到裝備視窗
$C --prefs $T/prefs2.ini --ui-test "wait 7000;key Ctrl+Tab;drag 1145 42 1145 42;key Alt+Q;wait 800;\
drag 1043 75 650 250;wait 1500;rbag 2220;wait 1000;click iteminfo 4;wait 1500;shot $T/s3c.bmp;quit"

# 拖到倉庫、從倉庫拖回、拖到精煉、精煉動畫、拖到寫信附件（要 GM 權限）
$C --prefs $T/prefs2.ini --trace --ui-test "wait 7000;say @zeny 10000;say @item 1010 2;wait 800;\
drag 1145 42 1145 42;say @storage;wait 1500;drag 1077 75 450 250;wait 1500;drag 457 174 457 174;\
shot $T/s4b.bmp;drag 355 207 1150 150;wait 1500;key Escape;say @refineui;wait 1500;drag 1145 42 1145 42;\
drag 1077 75 400 300;wait 1500;click refine 1 0;click refine 3;wait 350;shot $T/s4e.bmp;wait 2000;\
shot $T/s4f.bmp;key Escape;drag 114 158 114 158;wait 1500;drag 463 190 463 190;wait 1500;\
drag 1065 42 1065 42;drag 1043 75 800 250;wait 1500;shot $T/s4g.bmp;quit"

# 密語提示音、斷線回登入畫面、記住帳號
$C --prefs $T/prefs4.ini --trace --on-disconnect login --disconnect-test 20 \
  --on-disconnect-script "wait:90;click:ok;wait:5;click:saveid;wait:10;shot:$T/s5c.bmp;quit" \
  --ui-test "wait 7000;say /w Tester4 hello3;wait 1500;shot $T/s5d.bmp"
```

座標是 1280×800 視窗下的位置。登入腳本多了 `click:saveid`；`click iteminfo 4` 是物品資訊的「預覽」，`click iteminfo 5` 是「閱讀」。

## 5. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester4、角色 Tester4）

| 項目 | 結果 |
| :-- | :-- |
| 快捷列 4 排 | F12 按三次，從 1 排變成 4 排，左邊寫「4」。每排下方的鍵名是 F1～F9、1～9、Q～O、A～L；`ShortCut.size=4` 存進設定檔 |
| 自訂鍵顯示 | `ShortCutControls.F1_1=Z` 之後，第一格下方顯示「Z」 |
| 快捷列拖放 | 紅色藥水拖到 F1（`hotkey 0 = item 501`）、拖到第二排 2（`hotkey 10`）；再把 F1 拖到 F4：log 是 `hotkey 0 = item 0`、`hotkey 3 = item 501`，同一排是移動，第二排那格保留 |
| 快捷列按鍵 | 按 `2` 用掉一瓶（`used 紅色藥水, 4 left`）；按 `Z`（F1 已空）沒有動作；按 `F4` 又用一瓶 |
| BasicInfo 選單 | 基本資訊框下方兩排按鈕。按「技能」打開技能視窗；按「郵件」打開信箱；按「任務」打開任務視窗；按「收合」只剩一顆「選單 ▼」，`BasicInfoV5.buttons=false` 存進設定檔 |
| 標題提示 | 背包改成 `Alt+I` 後，背包標題右邊由「Alt+E」變成「Alt+I」 |
| ItemInfo 預覽 | 漁夫帽（2220）右鍵，物品資訊下方出現「預覽」；按下後右邊打開「預覽：漁夫帽」，主角戴著帽子 |
| 背包拖到裝備視窗 | 漁夫帽拖到裝備視窗，log `wear 3 at 256 result 0`，頭上欄出現漁夫帽 |
| 背包拖到倉庫、拖回背包 | 短劍拖進倉庫後，倉庫「裝備 1」格子裡有短劍；從倉庫拖回背包，log `taken from storage index 1` |
| 拖到精煉、精煉動畫 | 短劍拖進 `@refineui` 視窗；精煉送出後 350 ms 的截圖是「精煉中…」加金色進度條、「再精煉一次」停用，2 秒後變成綠底「精煉成功！」。log 有 `effect 154: data/texture/effect/bs_refinesuccess.str` 和 `sound effect/bs_refinesuccess.wav` |
| 拖到寫信附件 | 紅色藥水拖到寫信視窗，下方出現「附加 紅色藥水」與數量框 |
| 密語提示音 | 對自己密語，新視窗打開時 log 有 `sound 버튼소리.wav volume 0.96875`；視窗裡黃色的自己那行、淺藍色收到那行都有 |
| `open1to1Stranger` | 關掉時對自己密語，沒有開視窗，聊天框出現 `(To Tester4) : hello1`、`(From Tester4) : hello1`；在設定視窗打開後再密語，視窗就打開了 |
| 記住帳號 | 斷線回登入畫面，帳號欄是 `tester4`、密碼空白、「[v] 記住帳號」；按一下變成「[  ] 記住帳號」 |
| 視窗開關狀態 | 設定檔有 `Window.Inventory.show=true`、`Inventory.tab`；下次用同一個設定檔登入，背包和設定視窗自己打開 |

建置：`cmake --build <worktree>/build --config Release` 沒有錯誤。`ctest --test-dir <worktree>/build -C Release`：20/20 通過（含新的 `ro_ui_polish_test`）。

### 資料庫還原

測試前用 `mariadb-dump` 備份 Tester4 在 `char`、`login`、`inventory`、`hotkey`、`sc_data`、`skill`、`cart_inventory`、`quest`、`storage` 的資料列（測試前這些表除了 `char`、`login` 都沒有資料）。GM 指令期間把 `group_id` 暫時改成 99。結束後刪掉測試產生的 `inventory`、`hotkey`、`sc_data` 列，用備份的 `char`、`login` 列 `REPLACE` 回去，再重新 dump 和備份比對，九個表完全相同（`group_id` 0、zeny 0、prontera 160,191）。`achievement` 有 14 列，完成時間都在這輪測試之前（最晚 10:02 UTC，這輪 GM 指令從 11:41 UTC 開始），沒有動。`atcommandlog`、`picklog`、`charlog`、`feedinglog` 是伺服器紀錄，沒有刪。

## 6. 測試時注意

- 用 `--prefs` 時視窗開關會被記住，下一次登入會自己打開上次開著的視窗，座標腳本要算進去。
- 對自己密語時，rathena 先回 `ZC_ACK_WHISPER` 再送 `ZC_WHISPER`（`upstream/rathena/src/map/clif.cpp` 11972、11975 行），所以是送出那行先開視窗。

## 7. 沒做的、已知問題

| 項目 | 原因 |
| :-- | :-- |
| ItemInfo 比較按鈕 | roBrowser 的 ItemInfo 沒有這顆按鈕（見 §1），不做 |
| 視窗大小 | 本專案視窗不能拉大小，沒有東西可存 |
| 卡片插圖（CardIllustration） | roBrowser 的 ItemInfo 有「看插圖」，要讀 `cardpost` 圖，這輪沒做 |
| 精煉的等待、待命循環圖 | 只做結果動畫，見 §3 |
| Esc 選單的齊格飛之證復活 | roBrowser 有：`Escape.js` 155～161 行 `showDeathMenu(hasSiegfried)`，`Entity.js` 2871 行 `haveSiegfriedItem` 看背包有沒有 7621，`MapEngine.js` 920 行送 `CZ_STANDING_RESURRECTION`（rathena `src/map/clif_packetdb.hpp` 813 行 `0x0292`）。`ro_core` 還沒有這個封包的編碼，而且要讓角色死亡才能測，規定不能 PvP，這輪沒做 |
| 選角畫面的地圖名稱 | roBrowser 用 `DB.getMapName` 查 `mapnametable.txt`。本專案登入流程還沒有讀這個檔，這輪沒做 |
| 生命體技能拖到快捷列 | 屬於生命體功能，這輪規定不碰 |
| 交易視窗、手推車、附魔類、裝備切換、打造材料的拖放 | 程式有接，但沒有實測：交易要第二個角色；手推車要轉職商人；附魔、裝備切換、打造各要特定道具或 NPC；已實測（見 live-verify.md） |
| 快捷列右鍵顯示資訊 | 沿用原本的右鍵清除，見 §3 |
| 書本的螢光筆、自動朗讀 | roBrowser 的 MakeReadBook 有，和這輪的項目無關，沒做 |

## 8. 參考來源

都是本機唯讀 clone：

- roBrowserLegacy：
  - `src/UI/Components/ShortCut/ShortCut.js`、`src/Preferences/ShortCutControls.js`
  - `src/UI/Components/WhisperBox/WhisperBox.js`、`src/Engine/MapEngine/PrivateMessage.js`
  - `src/UI/Components/ItemInfo/ItemInfo.js`、`src/UI/Components/Inventory/InventoryCommon.js`
  - `src/UI/Components/BasicInfo/BasicInfoCommon.js`、`BasicInfoV5.html`
  - `src/UI/Components/Refine/Refine.js`、`src/Engine/MapEngine/Skill.js`、`src/DB/Effects/EffectTable.js`
  - `src/UI/Components/WinLogin/WinLoginCommon.js`
  - `src/UI/Components/Escape/Escape.js`、`src/Engine/MapEngine.js`、`src/Engine/MapEngine/Entity.js`
- rathena：`src/map/clif.cpp`（`clif_wis_message`、`clif_wis_end`、`clif_misceffect`）、`src/map/clif_packetdb.hpp`
