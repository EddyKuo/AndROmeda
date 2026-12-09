# 生命體／傭兵快捷鍵與鎖定箭頭實測（verify-companions）

分支 `feature/ro-client-verify`。之前的文件把三件事列成「沒測到」：生命體快捷鍵 Alt+R／Alt+T（[hotkeys.md](hotkeys.md)）、傭兵快捷鍵 Ctrl+R／Ctrl+T（同上），以及鎖定目標時頭上的 LOCK 箭頭（[ui-finish.md](ui-finish.md) §3）。這次在本機 rathena 上都實測過了。測的過程中發現 Alt+T／Ctrl+T 的行為和 roBrowserLegacy 不一樣，已照 roBrowser 修正（§1）。

- 時間：2026-12-06，rathena docker（PACKETVER 20260219 Main）。
- 帳號：只用 tester4（Tester4，char_id 150003）。測試期間暫時把 `login.group_id` 設成 99，才能用 GM 指令。
- 沒有重啟 rathena，也沒有改 `server/conf/`。
- 截圖放在工作暫存資料夾 `<tmp>/verify/`，沒有放進 repo。下面提到的檔名都在這個資料夾裡。

## 1. 修正：Alt+T／Ctrl+T 改成切換主動攻擊

### 1.1 roBrowserLegacy 的做法

- `src/Preferences/ShortCutControls.js` 把 HomunState（Alt+T）、MercState（Ctrl+T）的 `cmd` 設成 `'AGGRESSIVE'`。
- `src/UI/Components/HomunInformations/HomunInformations.js` 的 `onShortCut`（215～235 行）收到 `AGGRESSIVE` 時呼叫 `toggleAggressive()`（538～542 行），把 `AIDriver.HOM_AGGRESSIVE` 反過來。傭兵在 `src/UI/Components/MercenaryInformations/MercenaryInformations.js`，`onShortCut` 在 143 行，`toggleAggressive` 在 357～359 行，切換的是 `AIDriver.MER_AGGRESSIVE`。
- `src/Core/AIDriver.js` 的 `GetActors`（243～283 行）：旗標打開時，會在可見的魔物（`TYPE_MOB`、`TYPE_NPC_ABR`、`TYPE_NPC_BIONIC`）裡找離生命體／傭兵最近、距離小於 32 的一隻，用 `setmsg(..., '3,' + closest)` 下攻擊指令。旗標關掉時，Lua AI 仍照常執行（協助主人、反擊），只是不主動找怪打。
- 右鍵點自己的生命體／傭兵時，選單裡的「Assist」／「Stand By」也是呼叫同一個 `toggleAggressive`（`src/Controls/EntityControl.js` 540～565 行）。
- roBrowser 切換時畫面上沒有任何提示。另外，`toggleAggressive` 拿 `localStorage.getItem(...)`（字串）和數字 `0` 用 `===` 比較，結果永遠是 false，所以存進 localStorage 的值永遠是 0。真正生效的是 `AIDriver` 的靜態旗標，不是 localStorage。

### 1.2 本專案原本的做法

`game_windows.cpp` 把 Alt+T／Ctrl+T 做成「跟隨／待命」切換（`CompanionData::set_mode`，`companion_data.hpp`）。這和 roBrowser 不一樣，而且按了畫面上看不出變化，只有生命體技能視窗裡的「目前：跟隨／待命」會改。

### 1.3 改成

- 本專案沒有 Lua AI，取而代之的是 `homun_ai.hpp` 的客戶端 AI，有三種模式：0 關閉、1 協助主人、2 協助主人並主動攻擊附近魔物（mode 2 的「附近」原本是主人 10 格內，2026-12-06 改成生命體／傭兵自己距離小於 32 格，見 §8）。mode 2 對應 roBrowser 的 `HOM_AGGRESSIVE = true`，mode 1 對應 false。
- Alt+T：`settings.homun_ai` 在 2 和 1 之間切換；原本是 0（關閉）時，按下去直接變 2（`game_windows.cpp:172`）。
- Ctrl+T：傭兵原本沒有 AI。新增 `settings.merc_ai`（`settings_window.hpp:21`，偏好設定 `Client.mercAI`，`preferences.cpp:134`、`153`）和 `Online::merc_ai`（`online.hpp:193`），用同一個 `HomunAi` 類別帶傭兵。`client_update.cpp:1189` 起，每個畫面對生命體、傭兵各跑一次，傭兵用 `wd.merc` 的 HP 判斷撤退；`online_units.cpp`、`online_skills.cpp` 把命中事件也交給 `merc_ai`。
- 新增指令 `/mercai [0|1|2]`（`game_windows.cpp:112`，本專案自己的指令，和 `/homai` 一樣），用來把傭兵 AI 完全關掉。
- 切換時聊天框會出現「生命體主動攻擊：開（協助主人並攻擊附近魔物）」或「…：關（只協助主人）」，這是本專案自己加的（roBrowser 沒有提示）。`--trace` 之外，stderr 也會印 `hotkeys: HomunState ai N`／`hotkeys: MercState ai N`。
- 跟隨／待命沒有拿掉，還是可以用生命體／傭兵技能視窗裡的「跟隨」「待命」按鈕切換。技能視窗標題旁的提示改成「Alt+T 主動攻擊」／「Ctrl+T 主動攻擊」（`companion_windows.cpp:55`），快捷鍵設定裡的名稱改成「生命體主動攻擊」「傭兵主動攻擊」（`key_bindings.cpp:131`、`133`）。
- 為了實測，`--trace` 時會在鎖定目標改變時印 `lock-on: target N`／`lock-on: none`（`render_world.cpp:185`～`188`）。

## 2. 生命體與傭兵快捷鍵

### 2.1 準備

1. `@job 18` 轉成鍊金術士（`upstream/rathena/src/map/atcommand.cpp:1203` 的 `ACMD_FUNC(jobchange)`），再 `@makehomun 6001` 做出 Lif（`ACMD_FUNC(makehomun)`，8388～8412 行，呼叫 `hom_create_request`，`upstream/rathena/src/map/homunculus.cpp:1242`）。伺服器送來 `ZC_PROPERTY_HOMUN`（`0x0230`）、`ZC_HOSKILLINFO_LIST`（`0x0235`），以及 `SC_HOMUN_TIME`（`0x0983`，type 1303，1800000 ms，`homunculus.cpp:1327`）。
2. `@item 12153` 拿一張「弓傭兵召喚書1級」（`Bow_Mercenary_Scroll1`，`upstream/rathena/db/re/item_db_usable.yml` 的 Script 是 `mercenary_create 6017,1800000;`），再用 `--ui-test "use 12153"` 使用：client 送 `0x0439`，收到 `0x029b`（`ZC_MER_INIT`），召喚出 Lv 20 的弓傭兵 Mina。

### 2.2 `--ui-test` 的按鍵

| 測試 | 步驟 | 結果 | 截圖 |
| :-- | :-- | :-- | :-- |
| Alt+R（修正前的 exe） | `key Alt+R`、`key Alt+R` | 第一次打開「生命體」視窗（Lif，Lv 1，HP 150/150、SP 40/40，飽食度 32、親密度 21），第二次關掉 | `h1.png`、`h2.png` |
| Ctrl+R（修正前的 exe） | 召喚傭兵後 `key Ctrl+R`、`key Ctrl+R` | 第一次打開「傭兵」視窗（Mina，Lv 20，HP 256/256，剩餘時間 0 小時 29 分），第二次關掉 | `m1.png`、`m2.png` |
| Alt+T（修正前的 exe） | `key Alt+T` 兩次 | 畫面沒有變化；第二次按下後送出 `0x0234`（`CZ_REQUEST_MOVETOOWNER`），代表切回了「跟隨」。這就是 §1.2 的舊行為 | `h3.png`、`h4.png` |
| Alt+R、Ctrl+R、Alt+T、Ctrl+T（修正後） | `key Alt+R;key Ctrl+R;key Alt+T;key Ctrl+T;key Alt+T;key Ctrl+T` | 兩個視窗並排打開。log 依序是 `hotkeys: HomunState ai 2`、`MercState ai 2`、`HomunState ai 1`、`MercState ai 1`；聊天框出現四行對應的提示 | `t0.png`、`t1.png`、`t2.png` |

### 2.3 真實按鍵訊息

用 `sendkeys.ps1` 對視窗送 `WM_SYSKEYDOWN`／`WM_KEYDOWN`：`alt+R,wait:500,alt+T,ctrl+R,ctrl+T`。結果是生命體、傭兵兩個視窗都打開，log 有 `hotkeys: HomunState ai 2`、`hotkeys: MercState ai 2`，聊天框出現「生命體主動攻擊：開…」「傭兵主動攻擊：開…」兩行（`k1.png`）。用 PostMessage 送出的 Ctrl 也有被當成修飾鍵。

## 3. 野外的主動攻擊

在 `prt_fild08` 用 `--ui-test` 按 Alt+T、Ctrl+T（兩者都切到 2），接著左鍵點最近的 Poring。`--trace` 摘錄：

```
hotkeys: HomunState ai 2
homun ai: attack 110043408 (attacks the owner)
hotkeys: MercState ai 2
merc ai: attack 110043408 (attacks the owner)
lock-on: target 110043408
lock-on: none
merc ai: attack 110043385 (nearby)
homun ai: attack 110043385 (nearby)
homun ai: attack 110043317 (nearby)
merc ai: attack 110043317 (nearby)
homun ai: attack 110043397 (nearby)
merc ai: attack 110043397 (nearby)
```

第一隻 Poring 正在打主人，所以兩邊都先打牠（`attacks the owner`）。牠死掉之後，生命體和傭兵開始自己去找主人 10 格內最近的魔物打（`nearby`），20 秒內連續換了三隻（`f4.png`、`f5.png`）。

## 4. 鎖定箭頭（LOCK）

同一次執行裡，`@warp prt_fild08` 之後（落在 93,336）：

| 步驟 | 結果 | 截圖 |
| :-- | :-- | :-- |
| `target monster`（左鍵點最近的 Poring） | log `lock-on: target 110043408`。Poring 頭上出現白色的向下箭頭（`cursors.act` action 3）。0.6 秒後主角已走近，再截一張，箭頭仍在同一隻 Poring 頭上，換成帶黃色的另一格（動畫） | `f1.png`、`f1_crop.png`（放大 3 倍）、`f2.png` |
| `target cell 2 2`（點地面走開，`Online::request_move` 會送停止攻擊並清掉目標） | log `lock-on: none`，Poring 頭上沒有箭頭了 | `f3.png` |
| 再點 Poring，讓生命體和傭兵把牠打死 | 先是 `lock-on: target 110043408`，牠被打死時收到 `0x0080`（`ZC_NOTIFY_VANISH`，接著播 `poring_die.wav`），`online_units.cpp` 的 `on_zc_notify_vanish` 把 `target_` 清成 0，下一行 log 就是 `lock-on: none`，箭頭消失 | `f4.png` |

觀察：箭頭畫在腳下往上固定 80 px（cursors.act 的 layer 位移，見 [ui-finish.md](ui-finish.md) §3.2），不會依單位高度調整。Poring 很矮，所以箭頭會浮在名字上方一段距離；人物大約 80 px 高，箭頭就剛好疊在頭頂。roBrowser 的 attachment 也是固定位移（`EntityControl.js` 286～293 行），這點兩邊一致。

## 5. 資料庫還原

測試前用 `dump.sh` 把 tester4 的資料全部 dump 下來（`before.txt`）：`char` 整列、`login` 該列，以及 inventory、cart_inventory、skill、hotkey、sc_data、homunculus、skill_homunculus、mercenary、mercenary_owner、achievement、elemental、memo、quest、skillcooldown、bonus_script、char_reg_num、char_reg_str、acc_reg_num、acc_reg_str、storage 中屬於 char_id 150003／account_id 2000003 的資料。另外用 `mariadb-dump --no-create-info` 存下 `char`、`login`、`achievement` 的 INSERT。

測完（角色離線後）的變化（`mid.txt`）：class 18、Lv 2、base_exp 52、job_exp 160、hp 49、sp 19、status_point 3、homun_id 7、`prt_fild08` 93,340，`login.group_id` 99；多了 sc_data type 755、homunculus 7（Lif）、mercenary 4（6017）、mercenary_owner、achievement 200008 與 230201、char_reg_num `jobchange_level`。

還原方式是 `restore.sql`：先刪掉上面那些表中屬於 tester4 的資料列，再寫回測試前的 achievement 14 筆，`char` 與 `login` 用 `REPLACE INTO` 寫回原本的整列。還原後再 dump 一次（`after.txt`），`diff before.txt after.txt` 沒有任何差異，兩個檔案的 md5 都是 `05fd98affc7658e08af540b1428c3c79`。`char` 回到 class 0、Lv 1/1、prontera 160,191、hp 42/42、sp 11/11、zeny 0，`login.group_id` 0，`last_login` 等欄位也和測試前一樣。

## 6. 沒做或沒測到

- 右鍵選單和設定視窗的傭兵 AI 已在 2026-12-06 補上，見 §7。
- AI 的撤退（HP 低於 25% 回到主人身邊）這次沒有觸發到，傭兵的撤退只靠程式碼對照。
- 「附近」的範圍已在 2026-12-06 照 roBrowserLegacy 改掉，見 §8。

## 7. 右鍵選單與設定視窗（2026-12-06 補）

### 右鍵點自己的生命體／傭兵

照 `upstream/roBrowserLegacy/src/Controls/EntityControl.js` 529～566 行 `onContextMenu` 的 `TYPE_HOM`／`TYPE_MERC`，只對自己的那隻（`Session.homunId`／`Session.mercId`）開選單：

| 項目 | 生命體 | 傭兵 | 做什麼 |
| --- | --- | --- | --- |
| 觀看狀態（View Status） | 有 | 有 | 打開生命體／傭兵視窗（已開著就不動） |
| 餵食（Feed） | 有 | 沒有 | 和生命體視窗的「餵食」按鈕一樣，送 `CZ_COMMAND_MER`（`0x022d`）type 1 |
| 協助（主動攻擊）（Assist）／待命（停止主動攻擊）（Stand By） | 有 | 有 | 和 Alt+T／Ctrl+T 相同（§1）；目前是主動攻擊時顯示「待命」，否則顯示「協助」 |

roBrowserLegacy 這幾個選項的文字是寫死的英文，中文是本專案自己的翻譯。

程式位置：
- 命中範圍：`render_world.cpp` 把自己的生命體、傭兵放進 `own_companion_hit[2]`，跟自己的寵物一樣，只給右鍵選單用，不會被當成攻擊目標。
- 開選單：`client_events.cpp` 右鍵處理；選單項目在 `social_windows.cpp` `open_unit_menu`（`Target::companion`、`Target::aggressive`）。
- 執行：`game_windows.cpp` `after_social_click`；Alt+T／Ctrl+T 和選單共用 `GameWindows::toggle_companion_ai`。
- 測試用：`--ui-test` 的 `rtarget homun`、`rtarget merc` 對自己的生命體／傭兵按右鍵；選單項目代號是 `click context 1 24`（觀看狀態）、`25`（餵食）、`26`（協助／待命）。

### 設定視窗（Alt+O）

「生命體」底下新增「傭兵 → 自動戰鬥（/mercai）」一列，選項和生命體相同：關閉、協助主人、協助＋主動（`settings_window.cpp`）。

### 實測（tester4，prontera 160,191，沒移動）

- 生命體：`@job 18`、`@makehomun 6001` 之後右鍵點 Lif，選單有三項（log `companion-menu: homunculus 110043762`）。點「協助」後 log `hotkeys: HomunState ai 2`，再開選單文字變成「待命（停止主動攻擊）」；再點一次是 `ai 1`。「餵食」送出 `0x022d`，伺服器回覆顯示在聊天框；「觀看狀態」打開生命體視窗（Lif、Lv 1、飽食度 32/100）。
- 傭兵：同時有生命體和傭兵時兩隻站在同一格，右鍵會點到畫在前面的那隻，所以先還原資料，只召喚傭兵（`@item 12153` 後使用）再測。選單只有「觀看狀態」和「協助（主動攻擊）」兩項；點「協助」後 log `MercState ai 2`，「觀看狀態」打開傭兵視窗（Mina Lv 20）。
- 設定視窗：線上 Alt+O 截圖看到新的「傭兵」一列。
- 資料庫：測試前後用 `dump.sh` 輸出 tester4 的全部相關資料表，還原後和測試前的輸出 `diff` 完全相同；`login.group_id` 已改回 0。

## 8. 主動攻擊的範圍改照 roBrowserLegacy（2026-12-06）

使用者決定：生命體／傭兵開主動攻擊（mode 2）時，「附近的魔物」照 `upstream/roBrowserLegacy/src/Core/AIDriver.js` 237～283 行 `GetActors` 的規則，以生命體／傭兵自己的位置為中心，取距離 `sqrt(dx² + dy²)` 小於 32（`lastDist = 32`）的最近一隻活著的魔物，不再限制在主人 10 格內（原本是 openkore `control/config.txt` `homunculus_followDistanceMax 10`）。

- 程式：`homun_ai.cpp` `HomunAi::update`、`homun_ai.hpp` `aggressive_reach = 32`。
- 協助主人的部分（攻擊主人的魔物、主人打的魔物、打生命體的魔物）不變，仍限制在 `sight_cells` 20 格內（`AI/Util.lua` `IsOutOfSight`）。
- 測試：`ro_client/tests/skill_polish_test.cpp` 加了兩項，主人 26 格外、生命體 25 格內的魔物會去打；剛好 32 格的不打。
- 野外實測（tester4，`@job 18`、`@makehomun 6001`、`@warp prt_fild08 170 375`、`/homai 2`，主人站著不動 30 秒）：log 出現兩次 `homun ai: attack … (nearby)`。第一隻死掉後在 (161, 364) 掉出物品（log `item 8954 (909 傑勒比結晶) at (161, 364)`），離主人所在的 (170, 375) 約 14 格，超過舊規則的主人 10 格，所以新範圍有生效。測完照 §5 的方式還原，`dump.sh` 前後 `diff` 相同。
- client 只看得到畫面範圍內的魔物，實際能打的距離也受這個限制（推論）。

