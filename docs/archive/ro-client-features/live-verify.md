# 實機補測（live-verify）

分支 `feature/ro-client-live-verify`。把 `docs/development/ro-client-features/` 各文件裡寫著「沒有實測」「沒測到」的項目，在本機 rathena 上用兩個 client 同時上線補測一遍。測的過程中發現 4 個 bug，都已修正，修正內容見 §3。

第二次補測在分支 `feature/ro-client-live-verify2`，把 §5 原本列的項目再測一輪，又找到 4 個 bug，結果與修正見 §7。

第三次補測在分支 `feature/ro-client-live-verify3`。這次允許暫時修改 rathena container 裡的 `db/import/*.yml` 與 `conf/battle/*.conf`，再用 GM 重新載入指令生效，所以能測寵物技能、商城特賣、輪盤加倍、等級強化降級和聲望即時變動。找到 1 個 bug，結果與修正見 §10。

- 時間：2026-12-05，rathena docker（PACKETVER 20260219 Main）。
- 帳號：tester2（Tester2，char_id 150001）、tester4（Tester4，char_id 150003）。需要 GM 指令時，暫時把 `login.group_id` 設成 99。
- 沒有重啟 rathena，也沒有改 `server/conf/`。
- 截圖放在工作暫存資料夾 `<tmp>/live-verify/shots/`，沒有放進 repo。下面寫的檔名都是這個資料夾裡的檔案。

## 1. 測試方式

兩個 client 都從 worktree 根目錄啟動。共同參數如下，各項另外加 `--trace`、`--inventory`、`--ui-test "..."`：

```sh
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user 帳號 --password tester --no-prefs \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js
```

兩個 client 在背景同時啟動，彼此的先後靠 `--ui-test` 裡的 `wait` 錯開。拖放用 `drag X1 Y1 X2 Y2`；起點和終點相同時，就等於點一下。座標以 1280×800 視窗為準，背包的格子位置先截一張圖量出來：第 0 格在 (1043, 75)，往右每格 +34，往下每列 +34。分頁按鈕的位置是：道具 (1065, 42)、裝備 (1145, 42)、其他 (1222, 42)。

## 2. 各項結果

| # | 項目（原文件） | 測法 | 結果 | 截圖 |
| :-- | :-- | :-- | :-- | :-- |
| 1 | 看別人的裝備（`ui-equip-misc.md` §7） | Tester4 先把漁夫帽（2220）從背包拖到裝備視窗穿上。這時 Tester2 執行 `/viewequip Tester4`。接著 Tester4 在裝備視窗下方按「開放裝備查看」（`click equipbar 1`），Tester2 再查看一次 | 第一次：Tester2 送出 `0x02d6`，聊天框出現 msg 1357「對方的裝備視窗未開放」。Tester4 送出 `0x02d8` 後，聊天框出現「其他玩家可以查看你的裝備」，按鈕變成 `[v]`。第二次：Tester2 收到 `0x0b37`（115 bytes，也就是 47 + 68 × 1），跳出「Tester4 的裝備」，上段頭飾欄是漁夫帽，角色站姿也戴著帽子 | `r1_t2_denied.bmp`、`r1_t4_public.bmp`、`r1_t2_view.bmp`、`r1_t2_view2.bmp` |
| 2 | 擺攤購買、擺攤紀錄（`ui-shop-enchant.md` §7） | Tester2 用 GM 指令 `@job 5`、`@allskill`、`@blvl 40`、`@cart 1`、`@item 909 5`，再把 909 拖進手推車。之後換到 prontera 156,145（3 格內沒有 NPC），用 `--skills --skill-use-test 41 --vend-test 10` 開店。Tester4 站在 158,145，用 `--vend-buy-test` 購買 | 共開了 3 次店。第 1 次因為測試程式點錯位置，沒有開成（§3.3）。第 2 次 Tester4 買 2 個：Tester4 送 `0x0130`，收到 `0x0b3d`，再送 `0x0801`；Tester2 收到 `0x09e5`，聊天框出現「賣出 2 個，得到 20 Zeny」。Tester2 按「收攤」送出 `0x012e`。修正前，「我的商店」和頭上的招牌都不會消失（§3.1）；修正後兩者都消失，並且自動打開「販賣紀錄」。第 3 次把最後 1 個也買走，畫面顯示「全部賣完了」，按「收攤」後的紀錄是「傑勒比結晶 x1／Tester4／12/05 - 22:16:22／10 Zeny」。修正前，買家欄一律顯示「不明」（§3.2） | `r9_t2_report.bmp`（修正買家名稱前）、`r10_t2_sold.bmp`、`r10_t2_report.bmp`、`r8_t2_sold.bmp`（§3.3 的錯誤畫面） |
| 3 | 外掛檢測作答（`ui-world-info.md` §7） | rathena 的 `captcha_db` 是空的，所以先由 Tester4（GM）上傳驗證圖片：用 Python 自己畫一張 220×90、24 位元的 BMP，內容是文字「R0B26」，答案也設成 `R0B26`。之後 Tester4 用 `/macro_detector`，範圍調到 4 格，搜尋附近玩家，勾選 Tester2 後送出檢測。Tester2 第一次故意答錯（`WRONG1`），第二次輸入 `R0B26` | Tester4 依序送出 `0x0a52`、`0x0a54`（361 bytes），分別收到 `0x0a53`、`0x0a55`；預覽時送 `0x0a69`，收到 `0x0a6a`、`0x0a6b`；接著送 `0x0a6c` 收到 `0x0a6d`，再送 `0x0a56` 收到 `0x0a57`。Tester2 收到 `0x0a58`、`0x0a59`（圖片），回 `0x0a5a`，再收到 `0x0a5b`。作答視窗顯示圖片、「剩餘 3 次・53 秒」和倒數條。答錯時送 `0x0a5c`，收到 `0x0a5b`，畫面變成「剩餘 2 次・57 秒」。答對時送 `0x0a5c`，收到 `0x0a5d`，視窗關閉，聊天框出現「驗證成功」 | `r11_t4_preview.bmp`、`r11_t4_select.bmp`、`r11_t2_captcha.bmp`、`r11_t2_retry.bmp`、`r11_t2_done.bmp` |
| 4 | 水球、火球、無影之牙（`skill-hit-items.md` §7、`effects-final.md` §2.3、`effects-extra.md`） | 水格的位置用 rathena 的規則算出來（`upstream/rathena/src/map/map.cpp` `map_readgat`：cell 的高度大於 RSW 水位就算水格；水位的位移見 `upstream/rathena/src/common/grfio.cpp` `grfio_read_rsw_water_level`）。依這個規則，`moc_fild01` 32,226 一帶有成片的水格。Tester4 用 `@warp moc_fild01 32 226`、`@job 9`、`@allskill`、`@blvl 98`、`@dex 99`、`@int 50`，再 `@monster 1008` 叫出 Pupa。快捷列先在 DB 放好技能：F1 水球 Lv5、F2 火球 Lv10、F3 隱匿、F4 無影之牙 Lv5。無影之牙另外用 `@job 12`，並裝備 Jur（1250） | 水球：伺服器在角色周圍 5×5 放了 23 個水球單位（type 134）。每一下命中都有 `skill cue 116 on caster +0 ms`、`skill cue 117 on caster +430 ms`；116 是施放者身上的水花，117 是 20 顆水球。117 帶 `retreat: 5`，對 1 格外的目標來說，水球會先往目標的反方向退到約 5 格遠，再回到目標（`ThreeDEffect.js` 第 612～637 行）。截圖裡看得到這段先退後回的路徑。火球：`skill cue 49,1 on target +430 ms`，只出現一次（`hitEffectOnce`），施放者身上有 24（4 顆火球）。無影之牙：`skill cue 123 on target +0 ms`（`releaseEffectId`），目標周圍出現 5 根尖刺，角色呈隱匿的半透明狀態 | `r12_grid.png`、`r13_grid.png`（水球每 150 ms 一張）、`r12_fgrid.png`、`r14_grid.png` |
| 5 | 拉霸機成功動畫（`ui-partials.md` §7） | rathena 沒有能直接指定捕捉成功的 GM 方式。成功率是 `pet_db` 的 Capture 值加上魔物缺血的加成（`upstream/rathena/src/map/pet.cpp` `pet_catch_process_end`），波利的成功率是 20%。所以改用多試幾次的方式：Tester4 在 moc_fild01 試 14 次，每次都 `@monster 1002`、使用 619、點波利、點拉霸機 | 第 2、8、10 次成功：收到 `0x01a0` 之後，背包多了 9001 波利寵物蛋。截圖可以看到先播動作 1（轉動），接著是動作 2：畫面中間的星星亮起，下方出現「Success」。失敗的那幾次則出現「Failure」 | `r15_grid.png`（第 2、8 次） |
| 6a | 交易視窗拖放（`ui-polish.md` §7） | Tester2 用 `--trade-test 0` 自動接受交易。Tester4 先 `@allskill`（發起交易需要基本技能 1 級），再 `/trade Tester2`，把棉襯衫（2301）從背包拖進交易視窗，然後按「確定」「交易」 | 放開滑鼠時送出 `0x00e8`，收到 `0x00ea`，右邊「自己」那一欄出現「棉襯衫 ×1」。之後送 `0x00eb`、`0x00ef`，收到 `0x00f0`。Tester2 收到 `0x0b42`、`0x0b41`，背包裡多了棉襯衫 | `r2_t4_added.bmp`、`r2_t4_locked.bmp`、`r2_t2_after.bmp` |
| 6b | 手推車拖放 | Tester2（商人）把 909 ×5 從背包拖進手推車，跳出數量框後按 Enter。棉襯衫直接拖進去。之後再從手推車拖回背包：909 會跳出「取出」數量框；棉襯衫直接送出 | 放進手推車時送 `0x0126`，log 為 `cart got 909 x5`、`cart got 2301 x1`；手推車的「其他 1」「裝備 1」。棉襯衫拖回背包時送 `0x0127`，log 為 `taken from cart index 3`，背包的裝備欄又出現棉襯衫 | `r6_prompt.bmp`、`r6_cart_in.bmp`、`r6_cart_out.bmp`、`r7_cart_out.bmp` |
| 6c | 附魔類（等級強化）拖放 | 先 `@item2 400433 1 1 11 0 0 0 0 0`、`@item 1000325 1`、`@zeny 2000000`，再用 `@enchantgradeui`，把 +11 墮落羽翼髮夾-LT 拖進視窗 | 送出 `0x0b59`，收到 `0x0b5a`（68 bytes）。畫面顯示成功率 70%、兩種材料（175,000 z、875,000 z）和「庇佑乙太星塵」的數量選擇。這次只測拖放，沒有按「開始強化」 | `r3_grade.bmp`（拖之前）、`r4_grade.bmp` |
| 6d | 裝備切換拖放 | 在裝備視窗按「裝備切換」，把紫蝶髮帶（2208）拖進裝備切換視窗 | 上段頭飾欄出現紫蝶髮帶，聊天框出現「已加入裝備切換」 | `r3_switch.bmp`（拖之前）、`r4_switch.bmp` |
| 6e | 打造材料拖放 | 用 `@job 10`、`@allskill`，背包放入 613、998、909×10、1000×2、994。使用鋼鐵錘子後，在清單選短劍。接著從「其他」分頁把星星角拖兩次、火靈原石拖一次，拖進「短劍 製作」視窗 | 收到 `0x018d`（20 bytes）。附加材料欄出現 3 格，文字是「星星角 x2・火靈原石」。這次沒有按「確定」；送出的部分在 `ui-partials.md` §6 已經實測過 | `r4_etc.bmp`、`r4_forge.bmp` |
| 7 | 出席簽到（`ui-world-info.md` §7） | 合併後補測，做法見 §4.1：在 container 裡的 `db/import/attendance.yml` 暫時加 2026-12-01～12-31 的期間（第 1 天 501、第 2 天 502），Tester4 用 `@reloadattendancedb` 重新載入，`/attendance` 打開視窗後按第 1 天的「領取」 | `/attendance` 送 `CZ_OPEN_UI`，收到 `0x0ae2`（7 bytes），視窗打開，第 1 天的格子有「領取」。按下送 `0x0aef`，收到 `0x0af0`（10 bytes）和兩次 `0x09e7`（新郵件）。聊天框出現「已領取出席獎勵，請到信箱（RODEX）收取」，右上方跳出「新郵件」提示。伺服器寄出一封附 501 的郵件 | `att/a1.bmp`、`att/a2.bmp` |
| 8 | 精煉全服公告 `0x0ada`（`mail-refine.md` §6、§7） | `upstream/rathena/db/re/refine.yml` 的 Armor 群組在精煉 +13 時有 `BroadcastSuccess: true`、`BroadcastFailure: true`。所以用 `@item2 2301 1 1 12 0 0 0 0 0` 做出 +12 棉襯衫，再加 `@item 6223 1`（Carnium），開 `@refineui`，拖進去精煉 | 送出 `0x0aa3`，收到 `0x0ada`（32 bytes）、`0x0188`、`0x0aa2`。這次精煉失敗，降到 +9。聊天框出現「[Teste**] 精煉 [+12 棉襯衫] 失敗了」（msg 3272，名字遮了一部分），也播出 155 的失敗效果和音效。注意：這是全服廣播，同時在線的其他角色也會收到這則訊息 | `r17_refine2.bmp` |
| 9 | 重複登入 `SC_NOTIFY_BAN` 2（`session-hud.md`） | 讓 tester4 先登入（A），15 秒後用同一個帳號再登入一次（B） | A 收到 `0x0081`，log 為 `disconnected: map: someone has already logged in with this ID` 和 `reconnect: not retrying (...)`。畫面中央顯示「連線中斷／不再自動重試；按 F12 重試，Esc 結束」，沒有自動重連。B 在登入伺服器收到 `0x0081`，停在登入畫面，顯示 msg「當於伺服器斷線時……請於20秒後再進行登入」。B 停在登入畫面不會自己結束，這次是手動結束程序 | `r18_a.bmp` |
| 10 | 聊天分頁存進偏好設定檔（`ui-equip-misc.md` §7） | 用 `--prefs <暫存>/prefs_chat.ini` 登入，按聊天框的「+」新增分頁，再把新分頁的「一般聊天」關掉，然後結束。之後用同一個設定檔再登入一次 | 設定檔有 `ChatBox.tabs=3`、`ChatBox.tab.2.name=新分頁`、`ChatBox.tab.2.filters=` 少了 1，以及 `ChatBox.activeTab=2`。重新登入後，聊天框有三個分頁，選取的是「新分頁」；訊息設定視窗裡「一般聊天」是關閉的 | `r19_set.bmp`、`r19_reload.bmp` |
| 11 | 收購商店收攤（§3.1 修正後補測） | Tester2 用 `@zeny 1000`、`@item 909 1`、`@item 12548 1`，再用 `--inventory --use-test 12548 --buystore-test 909,10` 開收購店，然後按「收攤」 | 送出 `0x0815`。「我的收購店」小視窗和頭上的「[收購]」招牌都消失 | `r20_open.bmp`、`r21_closed.bmp` |
| 12 | 轉職後基本資訊框的職業名稱（§3.4 修正後補測） | Tester4 以刺客身分登入，執行 `@job 0` | 修正前，職業名稱要重新登入才會更新。修正後，基本資訊框右上角在同一個 session 裡就從「刺客」變成「初心者」 | `r16_job.png` |

## 3. 測試中發現並修正的問題

### 3.1 收攤後「我的商店」不消失（露天商店與收購商店）

原因：rathena 收攤時送的 `ZC_DISAPPEAR_ENTRY` 只送給周圍的其他人（`AREA_WOS`），開店的人自己收不到。見 `upstream/rathena/src/map/vending.cpp` `vending_closevending` → `clif_closevendingboard(*sd, AREA_WOS, nullptr)`；收購商店是 `upstream/rathena/src/map/clif.cpp` `clif_buyingstore_disappear_entry`，同樣是 `AREA_WOS`。原本的程式要等這個封包回來才清掉自己的商店，所以按「收攤」或 `/closeshop` 之後，畫面上一直留著「我的商店」和招牌；擺攤紀錄依賴「商店關閉」這件事，所以也不會自動打開。

roBrowserLegacy 的做法：`src/UI/Components/VendingShop/VendingShop.js` `onSubmit` 送出 `CZ_REQ_CLOSESTORE` 或 `CZ_REQ_CLOSE_BUYING_STORE` 後，直接 `onRemove()`；PACKETVER ≥ 20141016 時再 `VendingReport.append()`。

修正：`main.cpp` 的 `Online::vend_close()`、`Online::buystore_close()` 在送出封包後，直接清掉 `my_vend`／`my_buystore` 和自己的招牌，並把版本號加一。擺攤紀錄沿用原本的判斷：商店關閉，而且有賣出紀錄，就自動打開。

### 3.2 擺攤紀錄的買家一律顯示「不明」

原因：`ShopEnchantData::char_name` 從來沒有被設定過，`VendingReportWindow` 每次都查不到名字。

roBrowserLegacy 的做法：`src/UI/Components/VendingReport/VendingReport.js` `add`：收到那一筆紀錄時，用 `EntityManager.getByCID(pkt.CID)` 找買家的名字，找不到就寫 `Unknown`。

修正：`VendingSale` 新增 `buyer_name`。`main.cpp` 收到 `ZC_DELETEITEM_FROM_MCSTORE2` 時，用 char_id 在視野內的單位（`UnitEntry::char_id`）裡找名字。`cart_windows.cpp` 優先顯示這個名字，沒有的話才照舊查 `char_name`。

### 3.3 `--vend-test`／`--buystore-test` 點到 BasicInfo 選單

這是測試程式的問題，不影響玩家。開店設定視窗第一次畫出來時才會置中（`shop.placed`），但測試程式在同一個畫格裡就用尚未置中的座標 (0, 0) 點了第一列。這時數量框跟著出現在 (60, 80)，而 ui-polish 加的 BasicInfo 選單剛好在那個位置上方，所以「確定」被選單的「簽到」吃掉，結果打開了出席視窗（`r8_t2_sold.bmp`）。

修正：四個測試步驟（`--vend-test`、`--vend-buy-test`、`--buystore-test`、`--buystore-sell-test`）的第一步，都改成等 `shop.placed` 之後才點。

### 3.4 轉職後基本資訊框的職業名稱不更新

原因：`sheet_.job` 只在登入時設定一次。

roBrowserLegacy 的做法：`src/Engine/MapEngine/Entity.js` 第 1298～1312 行：自己收到 `ZC_SPRITE_CHANGE` type 0（LOOK_BASE）時，執行 `BasicInfo.update('job', pkt.value)`。

修正：`main.cpp` 的 `zc_sprite_change` 在自己的 type 0 時，更新 `sheet_.job` 並把版本號加一。基本資訊框、技能樹頁籤、`misc.job` 都會跟著改。

### 程式改動

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/app/main.cpp` | `vend_close`、`buystore_close`（§3.1）；`zc_deleteitem_from_mcstore2` 查買家名字（§3.2）；`zc_sprite_change` 更新職業（§3.4）；四個測試步驟等 `shop.placed`（§3.3）。都是在原本的位置加幾行，註解標 `live-verify` |
| `ro_client/src/windows/shop_enchant_data.hpp` | `VendingSale::buyer_name` |
| `ro_client/src/windows/cart_windows.cpp` | 擺攤紀錄的買家優先用 `buyer_name` |

## 4. 出席簽到：伺服器端的設定方法

這次規定不能改 `server/conf/`、也不能重啟伺服器，所以只記錄設定方法：

1. rathena 預設的 `db/re/attendance.yml` 裡，Body 只有註解掉的範例，所以 `clif_parse_open_ui` 走到 `MSI_CHECK_ATTENDANCE_NOT_EVENT`（`upstream/rathena/src/map/clif.cpp` `IN_UI_ATTENDANCE`）。`feature.attendance` 預設是 `on`（`upstream/rathena/conf/battle/feature.conf`），也要看帳號群組有沒有 `PC_PERM_ATTENDANCE`。
2. 在 `db/import/attendance.yml` 加一個 Body，格式照 `upstream/rathena/db/re/attendance.yml` 開頭的說明：`Start`／`End`（YYYYMMDD，要包含今天）和 `Rewards`（每天的 `Day`、`ItemId`、`Amount`）。
3. 用 GM 指令 `@reloadattendancedb`（`upstream/rathena/src/map/atcommand.cpp` `atcommand_reloadattendancedb`，`attendance_db.reload()`）重新載入，不必重啟。
4. 簽到進度存在帳號變數 `#AttendanceDate`、`#AttendanceCounter`（`upstream/rathena/src/map/pc.hpp` 第 64、65 行），也就是 `acc_reg_num` 表。測完要刪掉這兩筆。
5. 本機 docker 的 `db/import/` 沒有掛到 host（`server/docker-compose.yml` 只掛了 conf 的三個檔和一個 NPC 檔）。所以要嘛在 container 裡直接改檔案（container 重建後就會消失），要嘛在 compose 加一個掛載，但後者需要重啟。
6. 另外，client 的 `CheckAttendance.lub` 期間是 7/28～8/24。伺服器開了別的期間時，視窗上的日期與獎勵仍然顯示 lub 裡的內容（`ui-world-info.md` §7 已經記過）。

### 4.1 合併後的實測（2026-12-05）

照上面第 2、3 步，在 container 裡直接改檔，沒有重啟、沒有動 `server/conf/`：

- 先存下 container 原本的 `db/import/attendance.yml`（1379 bytes），以及 Tester4 在 `char`、`login`、`acc_reg_num`、`acc_reg_str`、`global_acc_reg_*`、`char_reg_*`、`mail`、`mail_attachments`、`inventory`、`sc_data`、`achievement` 的資料。
- 加的 Body：`Start: 20261201`、`End: 20261231`，`Rewards` 第 1 天 `ItemId: 501`、第 2 天 `ItemId: 502`。map-server log 顯示 `Loading '1' entries in 'db/import/attendance.yml'`。
- 領取後，`acc_reg_num` 多了 `#AttendanceCounter`=1、`#AttendanceDate`=20261205；`mail` 多一封、`mail_attachments` 多一筆 501；`sc_data` 多一筆 type 672。
- 還原：把原檔寫回 container（`cmp` 相同），再用 `@reloadattendancedb` 重新載入，log 沒有再列出 entries；刪掉上面新增的資料，`char`、`login` 用備份 REPLACE 回去。重新 dump 後 13 個表都和備份相同，`group_id` 改回 0。
- 視窗上的日期仍是 lub 的 7/28～8/24，獎勵名稱也是 lub 的（第 1 天「世界地圖移動券」），伺服器實際寄的是 501。這和第 6 點一致。

## 5. 這次也沒測到的

第三次補測（§10）之後，還剩下這些沒測到：

| 項目（原文件） | 原因 |
| :-- | :-- |
| 貓草果實確認 msg 4033（`ui-partials.md`） | twRO 資料沒有 6909，見 §7.7 |
| PCGoldTimer（`ui-world-info.md`） | rathena 不送 `ZC_GOLDPCCAFE_POINT`，第三次再確認一次，見 §10.6 |
| 雨聲、雷聲的實際聽感（`weather-extra.md`） | 雨聲、雷聲都已由使用者聽過（2026-12-06；雷聲改播 `ef_thunderstorm.wav` 後），見 §10.5 |

換欄位失敗 reason 1 也不在上表：2026-12-06 用新增的 `rawmove:F,T` 登入腳本步驟實測過，見 [char-manage.md](char-manage.md)。連線時的 PIN 流程不在上表：第五輪合併後已暫時開啟 `pincode_enabled` 實測過建立、輸錯、輸對、過期換新四種情況，見 [npc-bgm-pin.md](npc-bgm-pin.md)「伺服器開啟 PIN 的實測」。

## 6. 順帶觀察到、沒有處理的事

- 外掛檢測答錯後，rathena 重送的 `ZC_REQ_ANSWER_MACRO_DETECTOR` 一律帶 `macro_detection_timeout` 的完整秒數（`upstream/rathena/src/map/clif.cpp` `clif_macro_detector_request_show`），但伺服器端的計時器沒有重設（`pc_macro_detector_process_answer` 只扣次數）。所以 client 的倒數會重新從 60 秒開始，實際剩下的時間比畫面上少。client 是照封包顯示的。
- 無影之牙第一個 `0x01de` 的傷害值是 -30000（trace：`無影之牙 hit for -30000`），第二個才是 446。client 不會為負的傷害顯示數字，但命中效果的 cue 兩個封包都有排。這次沒有查 rathena 為什麼會送 -30000。
- 第 2 項測試開店時，因為 `@job 5` 是在同一個 session 裡執行的，那時基本資訊框還顯示「初心者」，這就是 §3.4 的問題。

## 7. 第二次補測

- 分支 `feature/ro-client-live-verify2`，時間 2026-12-05，同一台 rathena docker（PACKETVER 20260219 Main）。
- 帳號一樣是 tester2、tester4，需要 GM 指令時暫時把 `group_id` 設成 99。沒有重啟 rathena，也沒有改 `server/conf/` 或 container 裡的檔案。
- 啟動參數和 §1 相同。截圖放在 `<tmp>/live-verify2/shots/`，沒有放進 repo，下面的檔名都在這個資料夾。
- 每一項都先查 rathena 的觸發條件，出處寫在各小節。

### 7.1 回角色選擇被拒、離開遊戲被拒（`ui-equip-misc.md`）

觸發條件：`upstream/rathena/src/map/clif.cpp` 的 `clif_parse_Restart`（第 11847 行）和 `clif_parse_QuitGame`（第 11453 行）都會比對 `canlog_tick` 和 `prevent_logout`。`upstream/rathena/conf/battle/player.conf` 裡 `prevent_logout` 是 10000 ms，`prevent_logout_trigger: 14` 代表攻擊、施法、被打都算。被拒時兩者都回 `clif_disconnect_ack(sd, 1)`，也就是 `0x018b` 帶 1，不會回 `ZC_RESTART_ACK`。所以不必 PvP，打魔物就能觸發。

測法：Tester2 `@warp prt_fild01 200 208`、`@monster 1002 1`，點波利攻擊，接著從 Esc 選單按「回角色選擇」，再按「離開遊戲」。最後 `@killmonster2`，等 12 秒再按一次「回角色選擇」。

結果：
- 回角色選擇送 `0x00b2`，收到 `0x018b`；離開遊戲送 `0x018a`，也收到 `0x018b`。兩次都被拒（`t1.log`、`t1b.log`）。
- 等 12 秒後送 `0x00b2`，收到 `0x00b3`，回到角色選擇畫面。
- 截圖：`t1_fight.bmp`、`t1_charsel_refused.bmp`（修正文字前）、`t1_quit_refused.bmp`、`t1_charsel_ok.bmp`、`t1b_charsel_refused.png`、`t1b_quit_refused.png`（修正後，聊天框依序是「現在無法回到角色選擇，請等 10 秒後再試」「現在無法離開遊戲，請等 10 秒後再試」）。

這項找到兩個 bug，見 §7.8 的 1、2。

### 7.2 傭兵、元素、寵物的動作分類（`skill-polish.md`）

觸發條件：
- 元素：叫出 Agni 要用 SO_SUMMON_AGNI（2457），材料是 Boody_Red（990）。SO_EL_CONTROL（2456）Lv3 切成攻擊模式後，AI 每個 tick 有 2% 機率自己放技能（`upstream/rathena/src/map/elemental.cpp` 約第 600～640 行）。Agni 攻擊模式的技能是 EL_FIRE_ARROW（8425，`upstream/rathena/db/re/elemental_db.yml`）。
- 傭兵：用傭兵卷軸叫出來，再從傭兵技能視窗放技能。
- 寵物：寵物要放攻擊技能，需要 `pet_status_support: yes`（`upstream/rathena/conf/battle/pet.conf` 第 62 行，預設 `no`），而且 `upstream/rathena/db/re/pet_db.yml` 裡沒有任何寵物有 `petskillattack`。不改伺服器就測不到。

測法：Tester2 `@job 4071`、`@allskill`、`@blvl 98`、`@int 99`、`@dex 99`、`@item 990 10`，再 `@useskill 2457 1 Tester2` 叫出 Agni、`@useskill 2456 3` 切攻擊模式、`@monster 1002 3`。傭兵用 `@item 12153` 後使用，在傭兵技能視窗按 8207 的「使用」，再點魔物。

結果（`t2.log`）：
- 元素送了兩次 `0x01de`，技能 8425，trace 是 `skill 8425 action idle`。`upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js`的元素類型沒有 SKILL 動作，所以播 IDLE，兩邊一致。
- 傭兵（6017）送 `0x01de`，技能 8207，trace 是 `skill 8207 action 12`，和 EntityAction.js 傭兵 6017 的 SKILL = 12 一致。
- 寵物：沒測，原因見上面。
- 截圖：`t2_summon.bmp`、`t2_elem_auto.bmp`、`t2_merc1.bmp`～`t2_merc3.bmp`。畫面比較擠，傭兵有一部分被擋住。

### 7.3 生命體地面技能（`companions.md`）

觸發條件：Dieter（6051）有 MH_VOLCANIC_ASH（8043，RequiredLevel 102）和 MH_LAVA_SLIDE（8041，RequiredLevel 109）（`upstream/rathena/db/re/homunculus_db.yml`）。`@hommutate` 要求已進化、等級 99 以上的生命體（`upstream/rathena/src/map/atcommand.cpp` 約第 8358 行）。

測法：Tester2 `@makehomun 6001`、`@homlevel 98`、`@homfriendly 1000`、`@homevolution`、`@hommutate 6051`、`@homlevel 30`，在生命體技能視窗學火山灰 Lv1、熔岩滑動 Lv2（送 `0x0112`）。到 moc_fild01，在技能視窗按「使用」再點地面。

結果：
- 熔岩滑動：送 `0x0366`，收到 `0x0117` 和 49 個 `0x09ca`（type 246）（`t3b.log`）。
- 火山灰：送 `0x0366`，收到 `0x0117` 和 9 個單位（type 134 ×8，中心是 type 247）。
- 第一次（`t3.log`）目標格剛好在生命體技能視窗底下，點到的是視窗，所以沒有送出。這不是 bug。
- 這項找到一個 bug：落地時沒有播技能本身的效果，見 §7.8 的 3。修正後重測（`t3c.log`、`t3d.log`）出現 `effect 964: data/texture/effect/lava_slide.str` 和 `effect 975: data/texture/effect/vash00.str`。
- 截圖：`t3b_lava1.bmp`～`t3b_lava3.bmp`、`t3b_ash1.bmp`、`t3b_ash2.bmp`（修正前）、`t3c_lava1.png`（修正後，生命體身上的熔岩效果）、`t3d_ash1.png`。
- 地面單位本身（`UNT_LAVA_SLIDE`、`UNT_VOLCANIC_ASH`）在 `upstream/roBrowserLegacy/src/DB/Skills/SkillUnit.js` 第 121、122 行是 `EF_NONE`（註明 Todo），所以兩邊都不畫單位效果。

### 7.4 效果 216、217、451（`effects-extra.md`、`effects-final.md`）

觸發條件（`upstream/rathena/db/re/mob_skill_db.txt`；效果號碼見 `upstream/roBrowserLegacy/src/DB/Skills/SkillEffect.js` 第 337、338、472、498 行）：
- 216：NPC_BLOODDRAIN（199），Hunter Fly（1035）、Drainliar（1111）會用，機率 5%。
- 217：NPC_ENERGYDRAIN（200），Bathory（1102）、Wraith（1192）會用；或 HW_SOULDRAIN（364）。吸魂術是用單體魔法殺死目標時，以 `clif_skill_nodamage` 送出（`upstream/rathena/src/map/skill.cpp` 第 1750～1756 行）。
- 451：NPC_DARKSTRIKE（340），Fake Angel（1371）、Anubis（1098，`mob_skill_db.txt` 第 478 行）會用。

結果：
- 217（吸魂術）：Tester2 轉成 4010，F1 放冰箭 Lv10 打死魔物，收到 `0x09cb`（used 吸魂術），trace 有 `effect 217: data/sprite/이팩트/particle1 x5` 和 `Body 217`（`t4.log`、`t4b.log`）。
- 216、217（魔物技能）：`t4c.log` 裡技能 199 觸發了 4 次 216，技能 200 觸發了 217。
- 451：Tester4 在 moc_fild01 叫出 Fake Angel ×4 和 Anubis，技能 340 出現 `skill cue 451 on target +720 ms`、`effect 451: data/texture/effect/pok3.tga x1` 和 `particle5 x5`（`t4d.log`）。截圖 `t4d/17.png` 看得到紫色粒子；`t4c/18.png` 畫面太擠。
- 意外：`t4c` 這次 Tester4 先前死亡，回到存檔點 prontera 160,191，`@monster` 就叫在主城裡（12 隻）。之後用 `@killmonster2` 清掉，這個指令會殺掉整張 prontera 的魔物。當時查 DB，沒有其他角色在線。

### 7.5 隨機選項（`skill-hit-items.md`）

觸發條件：沒有 GM 指令能設隨機選項。魔物掉落帶 RandomOptionGroup 的裝備時才會有，例如 B_YGNIZEM（1658）掉 Scarlet_Twohand_Sword（21015），Rate 500（5%），選項群組 Group_5（`upstream/rathena/db/re/mob_db.yml`）。`@killmonster` 會掉落物品，`@killmonster2` 不會（`upstream/rathena/src/map/atcommand.cpp` 第 2420～2459 行）。等級（grade）可以用 `@grade <位置> <等級>` 改穿著中的裝備，伺服器會送 `0x0b41`（`atcommand.cpp` 約第 2561 行）。

測法：Tester4 在 moc_fild01 `@hide`、`@str 99`，`@monster 1658 20` 加 `@killmonster` 做 5 輪，用 `--auto-pickup` 撿。之後在角色離線時用 DB 把 class 改成 7、把一把劍的 `equip` 改成 34，上線後 `@grade 2 1`，再用 `--drop-test 21015 --auto-pickup` 丟下撿起。

結果：
- 撿到 3 把 21015，trace 都是 `options 1`。DB 裡 inventory id 145、148 是選項 179，id 146 是選項 178，值都是 0（`t5.log`）。
- `@grade` 後丟下撿起，trace 是 `pickup 21015 … options 1 179=0/0 grade 0` 和 `options 1 178=0/0 grade 1`，和 DB 一致（`t5b.log`）。聊天框出現「1 items have been graded」（`t5b_grade.png`）。
- 為了這項，撿起物品的 trace 多印了選項內容（`索引=值/參數`），見 §7.8。

### 7.6 附魔完美／升級、等級強化失敗與祝福、輪盤加碼、商城特賣（`ui-shop-enchant.md`）

**附魔的完美與升級**

觸發條件：群組 33 的插槽有完美和升級，由 rgsr_in 112,167 的 NPC「Enchant Researcher#rg02-1」開啟（`upstream/rathena/npc/re/merchants/rgsr_in.txt` 的 `item_enchant(33)`）。目標是 Beam_Claymore_AD（600028），材料是 EP17_1_EVT02（25669）（`upstream/rathena/db/re/item_enchant.yml`）。

測法：Tester2 帶 600028、25669 ×200 和約 895 萬 Zeny，用 `--npc-test "Enchant Researcher:1"` 跟 NPC 說話，在附魔視窗選劍。

結果：
- 第一次 NPC 點不到。原因是這個 NPC 用魔物外觀，伺服器送的 objecttype 是 0xC，client 不把它當 NPC，見 §7.8 的 4。修正後重測。
- 完美（`t6b.log`）：收到 `0x0b9a` 開窗，按「完美附魔」送 `0x0b9c`，收到 `0x0b9f`。插槽 4 變成「攻擊後延遲Lv.1」，Zeny 8,950,000 → 8,850,000，材料 200 → 180（`t6_e1.png`、`t6_e2.png`）。
- 升級（`t6c.log`）：送 `0x0b9d`，收到 `0x0b9f`。插槽 4 變成「攻擊後延遲Lv.2」，Zeny 8,850,000 → 8,650,000，材料 180 → 140。視窗接著顯示下一階「Lv.2 → Lv.3，300,000 Zeny、60 個」（`t6_u2.png`）。

**等級強化的失敗與祝福**

觸發條件（`upstream/rathena/db/re/enchantgrade.yml`）：防具等級 2、grade 無、精煉 +9 時，基本成功率 10%。選項 0 是 Etel_Skyblue_Jewel（1000325）×1、175,000 Zeny，BreakingRate 10000（失敗必損毀）；選項 1 是 ×5、875,000 Zeny，不會損毀。祝福材料 Blessed_Etel_Dust（1000337）每個 +1%，最多 10 個。

結果（`t6a.log`）：
- +9 400433 用選項 0：送 `0x0b5b`，收到 `0x0b5d`，視窗顯示「等級強化失敗，物品損毀」（`t6_g1.png`）。
- 另一把用選項 1 加祝福 ×10：畫面成功率 20%（`t6_g2.png`）。失敗，顯示「等級強化失敗」，物品保留，Zeny 9,825,000 → 8,950,000，星塵也扣掉了（`t6_g3.png`）。

**輪盤加碼**

觸發條件：`feature.roulette_bonus_reward` 預設開啟；`roulette_generate_bonus` 決定加碼物品，抽中時數量加倍（`upstream/rathena/src/map/clif.cpp` 約第 20832～21010 行）。

結果（`t6a.log`）：
- 用掉金幣、銀幣、銅幣（673、671、675）後開輪盤，收到 `0x0a19`～`0x0a1c`（512 bytes）。視窗顯示「加碼物品：蘋果（抽中數量加倍）」（`t6_r1.png`）。
- 轉一次送 `0x0a1f`，收到 `0x0a20`，抽中蘋果（`t6_r2.png`、`t6_r3.png`）。
- 領獎送 `0x0a21`，伺服器沒有回應。`clif_parse_roulette_item`（`clif.cpp` 第 21108 行）在 `roulette.tick` 還沒到時直接 return；這個 tick 在轉完時設成 (MAX_ROULETTE_COLUMNS − prizeStage − 3) × 1000 ms 之後（第 21083 行）。推論：這次轉完約 1 秒就按領獎，還在鎖定時間內。所以「數量加倍」實際入帳沒有確認到；而且 roulette_db 前幾排的數量本來就不正常（見 `ui-shop-enchant.md` §7）。

**商城特賣：沒測**

特賣分頁要有 `CASHSHOP_TAB_SALE` 的商品（`upstream/rathena/src/map/cashshop.cpp` 第 153、259 行）和 SQL 的 `sales` 表。container 的 `db/import/item_cash.yml` 沒有特賣商品，規定不能改；`@limitedsale` 只會打開 GM 的特賣設定工具。

### 7.7 貓草果實、PCGoldTimer、聲望

- 貓草果實 msg 4033：rathena 的 `PRIVATE_AIRSHIP` 群組是 Nyangvine_Fruit（6909）和 World_Tour_Ticket（`upstream/rathena/db/re/item_group_db.yml` 第 24373～24382 行）。twRO 的 `assets/twro/System/iteminfo_new.lub` 沒有 `[6909]`，`PrivateAirplane_True.lub` 列的是 6417。視窗照 twRO 資料列道具，所以 msg 4033 那一支走不到。沒測。
- PCGoldTimer：rathena 只在 `upstream/rathena/src/map/packets_struct.hpp` 第 5740～5748 行定義 `ZC_GOLDPCCAFE_POINT`（0x0a15），`src/map/` 裡沒有任何地方送它。沒測。
- 聲望：點數只會被腳本的 `add_reputation_points`、`set_reputation_points` 改動（例如 `upstream/rathena/npc/re/quests/quests_18.txt`），變數名稱是 `RepPointsOrc` 等（`upstream/rathena/db/re/reputation.yml`）。這次改用 `@set` 補測登入列表：Tester4 `@set RepPointsOrc 1500`，聊天框出現「RepPointsOrc value is now: 1500」，DB 的 `char_reg_num` 多了一列。`@set` 之後伺服器沒有再送 `0x0b8d`，所以「即時變動」的通知還是沒測到。重新登入時收到 `0x0b8d`（69 bytes），聲望視窗的「獸人部落」顯示 1500，綠色條從中線往右（`t7_rep0.png`、`t7_rep1.png`）。`ZC_REPUTE_OPEN` 也沒測到。

### 7.8 找到並修正的問題

1. **回角色選擇後當掉**（exit 139）。收到 `ZC_RESTART_ACK` 1、畫面切到角色列表後就當掉。原因是 `ui_polish::install_hint_filter` 設的全域 `ui::hint_filter` 還指著上一輪 `run()` 裡已經銷毀的 `GameWindows::bindings`。修正：`ro_client/src/ui/ui_polish.hpp` 新增 RAII 的 `ScopedHintFilter`，`run()` 結束時自動清掉；`main.cpp` 只把原本那一行換成這個物件。
2. **回角色選擇被拒時顯示「無法離開遊戲」**。兩種要求被拒都是 `0x018b` 帶 1，client 原本一律顯示離開遊戲的文字。修正：`ro_client/src/windows/equip_misc_data.cpp` 記下最後送的是 `restart(1)` 還是 `quit()`，被拒時顯示對應的文字。roBrowser 的 `upstream/roBrowserLegacy/src/Engine/MapEngine.js`（第 933、956 行）兩者都顯示 msg 502。
3. **地面技能落地時沒有播技能的 `effectId`**。roBrowser 的 `Skill.js` `onSkillToGround` 會呼叫 `EffectManager.spamSkill`，用施放者當 owner、目標格當位置播放 `effectId`（`upstream/roBrowserLegacy/src/Renderer/EffectManager.js` 第 968～1027 行）。原本 client 在 `ZC_NOTIFY_GROUNDSKILL` 只播 `groundEffectIdByLevel` 和 `effectIdOnCaster`。修正：`main.cpp` 的 `zc_notify_groundskill` 補上 `effectId`（位置是目標格，帶 `attachedEntity` 的列跟著施放者）。這對所有地面技能都適用，不只生命體。
4. **用魔物外觀的 NPC 點不到、不能對話**。PACKETVER 20170726 以後，rathena 對用魔物外觀的 NPC 送 objecttype 0xC（NPC2）（`upstream/rathena/src/map/clif.cpp` 第 344～373 行 `clif_bl_type`），roBrowser `upstream/roBrowserLegacy/src/Controls/EntityControl.js` 第 85、189 行把 TYPE_NPC2 當 NPC 處理。修正：`ro_core/include/ro/protocol.hpp` 的 `UnitKind` 加 `npc2 = 0xC`，`main.cpp` 頭上名牌與點擊判斷把 npc2 也當 NPC。

另外，撿起物品的 trace 多印了每個隨機選項的 `索引=值/參數`（`main.cpp`），方便對照 DB。

### 7.9 順帶觀察到、沒有處理的事

- 第 2 項的 `t2.log` 裡，F1 快捷鍵放 SO_EL_ACTION（2461）時送出的是普通攻擊 `0x0437`，不是技能。之後重測（`t2b.log`）按 F1 沒有送任何封包。`@allskill` 給的技能沒有存進 DB 的 `skill` 表，推論是重新登入後角色不會這個技能，所以 `start_skill` 直接返回。這次沒有再查。
- 輪盤在鎖定時間內按領獎，伺服器不回應，client 也沒有任何提示（§7.6）。
- `@killmonster2` 會殺掉整張地圖的魔物。這次在 prontera、prt_fild01、moc_fild01 都用過，野外的魔物會自己重生。

### 7.10 資料庫還原

測試前用 `mariadb-dump --skip-extended-insert` 備份 35 個表：§8 列的 34 個表，加上 `skill_homunculus`（以 homun_id 篩選）。`pet`、`homunculus`、`skill_homunculus`、`mercenary`、`mercenary_owner`、`elemental` 測試前都是空的。

還原方式和 §8 相同。另外用 id 刪掉這次新增的生命體 5、6（連同 `skill_homunculus`）、傭兵 3、元素 1。Tester4 的 class 和那把劍的 `equip` 是直接改 DB 的，也一起寫回。重新 dump 後，35 個表的 INSERT 排序後都和備份相同。最後的狀態：

- 兩個帳號 `group_id` 0、`pincode` 空、`pincode_change` 0。
- Tester2：class 0、Lv 1/1、exp 0、zeny 0、prontera 158,191、HP 42/42、SP 11/11。
- Tester4：class 0、Lv 1/1、exp 0、zeny 0、prontera 160,191、HP 42/42、SP 11/11。
- `achievement` 分別是 3 筆和 14 筆。
- `pet`、`homunculus`、`skill_homunculus`、`mercenary`、`mercenary_owner`、`elemental` 全表 0 筆；兩人的 `char_reg_num`、`inventory`、`skill`、`hotkey`、`sc_data` 都是 0 筆。

沒有還原的：`atcommandlog`、`picklog`、`zenylog` 等紀錄表。

## 8. 資料庫還原

測試前用 `mariadb-dump --skip-extended-insert` 備份兩個角色在 34 個表裡的資料列：

- 以 char_id 篩選：`achievement`、`bonus_script`、`buyingstores`、`cart_inventory`、`char`、`char_reg_num`、`char_reg_str`、`elemental`、`friends`、`guild`、`guild_member`、`homunculus`、`hotkey`、`inventory`、`memo`、`mercenary`、`mercenary_owner`、`party_bookings`、`quest`、`sc_data`、`skill`、`skillcooldown`、`vendings`。
- 以 account_id 篩選：`acc_reg_num`、`acc_reg_str`、`global_acc_reg_num`、`global_acc_reg_str`、`login`、`storage`、`guild_expulsion`。
- 另外三個：`pet`（char_id 或 account_id）、`mail`（dest_id／send_id）與 `mail_attachments`、`vending_items`。

還原方式：先刪掉這些表裡屬於兩個角色的資料列，再把備份的 INSERT 寫回去（`char`、`login` 整列寫回，所以登入次數、最後登入時間也一起回到測試前）。捕捉成功產生的 pet 3、4、5 在蛋的狀態下 account_id、char_id 都是 0，篩選條件找不到，所以另外用 pet_id 刪除。

兩次還原（第 11 項之前和之後各一次）後重新 dump，34 個表的 INSERT 排序後都和備份相同。最後的狀態：

- 兩個帳號 `group_id` 0、`pincode` 空、`pincode_change` 0。
- Tester2：class 0、Lv 1/1、exp 0、zeny 0、prontera 158,191、HP 42/42、SP 11/11。
- Tester4：class 0、Lv 1/1、exp 0、zeny 0、prontera 160,191、HP 42/42、SP 11/11。
- 兩人的 `show_equip` 都是 0。`achievement` 分別是 3 筆（220003、240000、240001）和 14 筆。
- `inventory`、`skill`、`hotkey`、`sc_data`、`cart_inventory`、`vendings`、`buyingstores`、`mail`、`char_reg_num`、`storage`、`quest` 都是 0 筆。

沒有還原、也不在資料庫裡的東西：

- 上傳的驗證圖片（答案 `R0B26`）留在 map-server 的記憶體裡，重啟後就會消失。
- `atcommandlog`、`picklog`、`zenylog` 等伺服器紀錄表沒有刪。
- moc_fild01 叫出來的魔物，最後已經用 `@killmonster2` 清掉。

## 9. 建置與測試

- `cmake --build <worktree>/build --config Release`：沒有錯誤。
- `ctest --test-dir <worktree>/build -C Release`：21/21 通過。
- 第二次補測（§7）：`cmake --build <worktree>/build --config Release` 沒有錯誤，`ctest --test-dir <worktree>/build -C Release` 21/21 通過。

## 10. 第三次補測

- 分支 `feature/ro-client-live-verify3`，時間 2026-12-05～06，同一台 rathena docker（PACKETVER 20260219 Main）。
- 帳號一樣是 tester2、tester4，需要 GM 指令時暫時把 `group_id` 設成 99。沒有重啟 rathena，也沒有改 host 的 `server/conf/`。
- 啟動參數和 §1 相同，另外加 `--trace`。截圖放在 `<tmp>/live-verify3/shots/`，log 在上一層資料夾，都沒有放進 repo。

### 10.0 暫時改了哪些伺服器資料

這次可以改 container 裡沒有掛載到 host 的檔案（`server/docker-compose.yml` 只掛了 `conf/import/` 的三個檔、`start.sh` 和一個 NPC 檔），改完用 GM 重新載入指令生效。每個檔案改之前先用 `cat` 存下原檔，測完寫回去，再用 `cmp` 確認和原檔相同，然後再重新載入一次，讓 map-server 記憶體裡的資料也回到原狀。

| 對象 | 暫時的內容 | 生效的指令（`upstream/rathena/src/map/atcommand.cpp`） | 還原 |
| :-- | :-- | :-- | :-- |
| `conf/battle/pet.conf`（CRLF，4306 bytes） | `pet_status_support: yes`、`pet_attack_support: yes`、`pet_equip_required: no` | `@reloadbattleconf`（第 4436 行，`battle_config_read`） | 寫回後 `cmp` 相同，再 `@reloadbattleconf` |
| `db/import/pet_db.yml` | `PORING` 加 `AttackRate: 10000`、`ChangeTargetRate: 10000`、`SupportScript: petskillattack "SM_BASH",1,100,0;`，第二輪換成 `"NPC_WATERATTACK"` | `@reloadmobdb`（第 4368 行，內含 `pet_db.reload()`；`upstream/rathena/src/map/pet.cpp` 第 547～583 行 `pet_reload_sub` 會對已孵化的寵物重跑 SupportScript） | 寫回後 `cmp` 相同，再 `@reloadmobdb`；log 沒有再列出 import 的 entries |
| `db/import/item_cash.yml` 與 SQL `sales` 表 | `Tab: Sale` 放紅色藥水（501，5 點）、橙色藥水（502，8 點）；`sales` 插入兩列（開始時間是 5 分鐘前，結束時間是 2 小時後，數量 30、12） | `@reloadcashdb`（第 4350 行） | 寫回檔案、刪掉 `sales` 那兩列，再 `@reloadcashdb`，log 為 `Done reading '0' entries in 'sales'` |
| `db/import/enchantgrade.yml` | 防具 Level 2、Grade None 的 Option 1 加 `DowngradeAmount: 1` | `@reloadstatusdb`（第 4488 行，`status_readdb(true)` → `upstream/rathena/src/map/status.cpp` 第 16476 行 `enchantgrade_db.reload()`） | 寫回後 `cmp` 相同，再 `@reloadstatusdb` |
| `db/import/item_db.yml` | 新增兩個測試道具：64990（`add_reputation_points 1,700;`）、64991（`reputationui 1,1;`），兩個都是 Usable | `@reloaditemdb`（第 4359 行） | 寫回後 `cmp` 相同，再 `@reloaditemdb` |
| SQL `db_roulette` 表 | 原本是 0 列，暫時放 42 列（7 排，每格都是蘋果 512 ×1、flag 0） | `@reloaditemdb`（`upstream/rathena/src/map/itemdb.cpp` 第 4978 行 `itemdb_reload` → `itemdb_read` → 第 4924 行 `itemdb_parse_roulette_db`） | 刪掉這 42 列再 `@reloaditemdb`，log 出現 7 行 `Filling with Apples...` 和 `Done reading '0' entries in 'db_roulette'`，和開機時相同 |

最後五個檔案從 container 再讀一次，用 `cmp` 和原檔比對，五個都相同。原檔的 md5 是：`pet.conf` bf43be87…、`pet_db.yml` b68e13e7…、`item_cash.yml` c36db2a4…、`enchantgrade.yml` 23d3eaa9…、`item_db.yml` f43ff8d3…。

注意：這些重新載入指令影響整台伺服器，不只測試角色。測試期間（約 15:50～16:30，伺服器時間）同時在線的其他角色，也會套用到暫時的寵物設定、商城商品和輪盤資料。

### 10.1 寵物的技能動作（`skill-polish.md`）

觸發條件（都在 rathena）：
- `upstream/rathena/src/map/pet.cpp` `pet_attackskill`（第 708～737 行）：要 `pet_status_support` 開、寵物有 `a_skill`；`pet_equip_required` 開的話還要裝寵物飾品。機率是 `rate + intimate × bonusrate / 1000`（百分比），這次 rate 設 100，所以每次都放。
- `a_skill` 由腳本指令 `petskillattack` 設定（`upstream/rathena/src/map/script.cpp` 第 15392 行），寫在 pet_db 的 `SupportScript`，孵化時（`pet.cpp` 第 1045～1047 行）或重新載入時執行。
- 寵物要先開打才會放技能：主人攻擊時，`pet_attack_support` 開才會呼叫 `pet_target_check`（`upstream/rathena/src/map/unit.cpp` 第 3311～3312 行）；寵物自己攻擊時，先呼叫 `pet_attackskill`（同檔第 3305 行）。`pet_target_check` 要求親密度 ≥ `pet_support_min_friendly`（900），而且目標不能和寵物同種，所以打的是 Lunatic（1063），不是波利。

測法：Tester4 `@makeegg 1002`、`@hatch`，在選蛋視窗雙擊波利蛋（`dclick pick 1 0`），`@petfriendly 1000`，`@monster 1063 4`，再用 `target monster` 普攻。

結果：
- `SM_BASH`（5）：收到 `0x01de`，trace 是 `skill 5 action 2 (unit kind 7)`，出現 5 次（`p2.log`）。`upstream/roBrowserLegacy/src/DB/Skills/SkillAction.js` 第 138 行 `SM_BASH` 是 ATTACK；`upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js` 第 232～242 行 `TYPE_PET` 的 ATTACK 是 2。兩邊一致。
- `NPC_WATERATTACK`（184）：trace 是 `skill 184 action idle (unit kind 7)`，出現 2 次（`p3.log`）。這個技能不在 SkillAction 表裡，所以用 `DEFAULT`，也就是 SKILL（`SkillAction.js` 第 94 行）；寵物沒有 SKILL 動作，`setAction` 改播 IDLE。兩邊一致。
- unit kind 7 就是 rathena `clif_bl_type` 給寵物的 objecttype。為了確認施放者是寵物，trace 這一行多印了 `(unit kind N)`。
- 截圖：`p2_a.png`、`p2_b.png`（普隆德拉，波利在 Lunatic 旁邊）、`p3_a.png`（prt_fild01，被樹擋住一部分）。

過程中的意外：第一次（`p1.log`）Tester4 是初心者，在 prt_fild01 被 Lunatic 打死，回到存檔點普隆德拉。第二次沒注意到這件事，`@monster 1063 4` 就叫在普隆德拉 160,191 附近。這 4 隻在第二、三次測試中都打死了，後來用 Tester2 在普隆德拉執行 `@mobsearch Lunatic`，沒有列出任何一隻。prt_fild01 那邊叫出來的 Lunatic 沒有全部清掉。

### 10.2 商城特賣（`ui-shop-enchant.md`）

觸發條件：
- 特賣商品要同時在商城的 Sale 分頁（`CASHSHOP_TAB_SALE`，`upstream/rathena/src/map/cashshop.hpp` 第 36 行，值是 8）和 SQL `sales` 表裡（`upstream/rathena/src/map/cashshop.cpp` 第 141～223 行 `sale_parse_dbrow`、`sale_read_db_sql`；不在 Sale 分頁的會被略過）。
- 載入時，已經開始的特賣直接呼叫 `sale_start_timer`，對全服送 `0x09b2`、`0x09c4`（`cashshop.cpp` 第 239～243 行、第 419～428 行）。
- 商品表每次登入只送一次（`upstream/rathena/src/map/clif.cpp` 第 17398～17402 行 `cashshop_sent`）。送商品表的同時會呼叫 `sale_notify_login`，再送一次特賣資訊。所以要在開商城之前先 `@reloadcashdb`。

結果（`s1.log`）：
- `@reloadcashdb` 之後收到 `0x09b2`、`0x09c4` 各兩次（10 bytes）。點「商城」送 `0x08c9`、`0x0b6d`，收到 `0x08ca`（24 bytes，2 項）、再一輪 `0x09b2`／`0x09c4`，最後是 `0x0b6e`。
- 第 9 個分頁（index 8）出現兩項：「紅色藥水 5 點（剩 30）」「赤色藥水 8 點（剩 12）」（`s1_sale.png`）。
- 這次沒有測購買。

觀察到、沒有處理的事：
- 分頁名稱：client 照 `upstream/roBrowserLegacy/src/UI/Components/CashShop/CashShop.html` 第 94 行，把 index 8 寫成「帳號限定」（Account Limited）；rathena 的 index 8 是 Sale（`upstream/rathena/src/map/cashshop.hpp` `CASHSHOP_TAB_SALE`）。2026-12-06 使用者決定照 rathena 改叫「特賣」（`ro_client/src/windows/cash_shop_window.cpp` `tab_names`）。
- `0x09b2` 帶的剩餘秒數有存下來，但畫面上沒有顯示。roBrowserLegacy 的 `src/Network` 完全沒有處理 `0x09b2`、`0x09b3`、`0x09c4`，沒有可以對照的畫法。

### 10.3 輪盤加倍實際入帳（`ui-shop-enchant.md`）

先查清楚兩件事：

1. **鎖定時間**：`clif_parse_roulette_item`（`upstream/rathena/src/map/clif.cpp` 第 21099 行）在 `roulette.tick` 還沒到時直接 return；轉動時把 tick 設成 `max(1, 9 − prizeStage − 3)` 秒之後（第 21083 行），從第 1 排開始轉就是 6 秒。client 的「領獎」按鈕也會等 `max(1, 6 − step)` 秒加 200 ms 才能按（`ro_client/src/windows/cash_shop_window.cpp` `RouletteWindow::refresh`），和伺服器一致。這次在轉動後等了 7 秒才領獎，伺服器有回 `0x0a22`。§7.6 那一次為什麼沒有回應，這次沒有再查到原因。
2. **原本的伺服器資料不可能加倍**：本機的 `db_roulette` 表是 0 列。`itemdb.cpp` 第 4019～4033 行用 `RECREATE`（realloc）放大陣列後，只在 `qty` 為 0 的格子填蘋果，新配置的記憶體沒有先清成 0。這次第一輪（`r2.log`，沒有改資料）開出來的輪盤：前三排數量是 16738、29813 等亂數，加碼物品是「item 1」。領獎時收到 `0x0a22`，聊天框出現「物品數量已達上限」，map-server log 印出 `itemdb_search: Item ID 0／1／32542／3779243396 does not exists`。加碼物品必須等於抽中的物品，數量才會乘 2（`clif.cpp` 第 20979～20983 行），在這種資料下幾乎不可能成立。推論：§7.6 看到的「數量本來就不正常」也是同一個原因。

所以暫時在 `db_roulette` 放 42 列「蘋果 ×1、flag 0」，再用 `@reloaditemdb` 重新載入（見 §10.0）。這樣每一格都是蘋果，加碼物品也一定是蘋果。

結果（`r3.log`）：Tester2 `@item 673 2` 後使用兩個銅幣，打開輪盤，所有格子都是蘋果 ×1，上方顯示「加碼物品：蘋果（抽中數量加倍）」。轉一次（`0x0a1f` → `0x0a20`），等 7 秒後領獎：送 `0x0a21`，收到 `0x0b41`（trace `picked up item 512 x2`）和 `0x0a22`。畫面上方出現「蘋果 獲得 2 個」，聊天框出現「領到輪盤獎品」。DB 的 inventory 也是 512 ×2。截圖 `r3_open.png`、`r3_claim.png`。

### 10.4 等級強化降級（`ui-shop-enchant.md`）

觸發條件：`upstream/rathena/db/re/enchantgrade.yml` 預設沒有任何 `DowngradeAmount`。暫時在 import 檔讓防具 Level 2、Grade None 的 Option 1（Etel_Skyblue_Jewel ×5、875,000 Zeny，不會損毀）加上 `DowngradeAmount: 1`（解析見 `upstream/rathena/src/map/status.cpp` 第 923～938 行）。失敗、而且沒有損毀時，精煉值會減 1，並回傳 `ENCHANTGRADE_UPGRADE_DOWNGRADE`（`clif.cpp` 第 24224～24232 行）。基本成功率是 +10 20%、+9 10%。

測法：Tester2 `@item2 400433 1 1 10 0 0 0 0 0`、`@item 1000325 15`、`@zeny 3000000`，`@enchantgradeui`，在背包雙擊放入，選第 2 個材料，按「開始強化」三次。

結果（`g1.log`）：
- 放入後收到 `0x0b5a`。第 2 個材料那一列顯示「失敗會降精煉」（`g1_ready.png`）。
- 第一次：送 `0x0b5b`，收到 `0x0b5d`，結果 2，視窗顯示「等級強化失敗，精煉值下降」（`g1_r1.png`）。第二次也是降級（`g1_r2.png`）。DB 的精煉值是 10 → 8。
- 第三次在 +8：Option 1 在 +8 沒有設定成功率（Chances 從 Refine 9 開始），伺服器回的 `0x0b5a` 成功率是 0。這時 client 還是能按「開始強化」，送出 `0x0b5b` 後伺服器直接 return、不回應（`clif.cpp` 第 24104～24106 行），視窗就一直停在「強化中…」（`g1_r3.png`）。這是 bug，已修正，見下面第 2 點。Zeny 沒有被扣（3,000,000 − 2 × 875,000 = 1,250,000）。

找到的問題：
1. **降級後視窗裡的精煉值沒有更新**（沒有修）。伺服器降級時只送 `0x0b5d`（index、grade、result，`clif.cpp` 第 24030～24041 行），不送物品的精煉值，所以 client 一直顯示 +10，重新登入後才變成 +8。roBrowser 的 `EnchantGrade.js` 第 916 行也是只有結果 0 才改 `RefiningLevel`，行為一樣。client 不知道伺服器設定的降級數，自己減的話是猜測，所以沒有改。
2. **成功率 0 時還能按「開始強化」**（已修正）。roBrowser `EnchantGrade.js` 第 427 行 `EnchantGrade_can_cont = success_chance > 0`，0 的時候顯示 `cannot_proceed`（msg 3821），開始按鈕保持停用（第 739～749 行）。修正：`ro_client/src/windows/enchant_window.cpp` 在成功率 0 時，於「成功率 0%」旁邊用紅字顯示 msg 3821，並停用「開始強化」（按鈕和 `on_hot` 都檢查）。重測（`g2.log`）：重新登入後顯示「+8 …」「成功率 0%　這件裝備不能強化等級」，按「開始強化」沒有送出任何封包（`g2_zero.png`）。

### 10.5 雨聲、雷聲與天氣音效（`weather-extra.md`）

觸發條件：rathena 的 `@rain` 被註解掉（`atcommand.cpp` 第 7231～7244 行），`clif_weather_check`（`clif.cpp` 第 1587～1618 行）也沒有雨，所以伺服器沒辦法讓 client 下雨。伺服器能開的是 `@snow`、`@sakura`、`@clouds`、`@fog`、`@leaves`、`@fireworks`（第 7249～7378 行），各自送 EF_SNOW（162）、EF_SAKURA（163）、EF_CLOUD3（233）、EF_MAPLE（333）；煙火是 EF_POKJUK（297）、EF_THROWITEM2（299）、EF_POKJUK_SOUND（301）。雨只能用 client 的 `/weather rain`。

測法：Tester4 到人少的 prt_fild08 170,370，依序開關 `@fireworks`、`@snow`、`@sakura`、`@leaves`、`@clouds`，最後 `/weather rain`、`/weather off`。這些是地圖旗標，同地圖的其他人也會看到；每一個都有關回去（聊天框依序出現「Fireworks have ended.」「Snow has stopped falling.」「Cherry tree leaves no longer fall.」「Leaves no longer fall.」「The clouds has disappear.」）。

結果（`w1.log`）：
- 煙火：收到三個 `0x01f3`（297、299、301）。client 只對 297 建立天氣（`effect 297: Weather PokJuk`），299、301 沒有東西，和 `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js` 第 6475、6484 行把這兩個註解掉一致。煙火聲是 `weather sound effect/폭죽.wav`，log 裡共 8 次。roBrowser 是 `src/Renderer/Effects/PokJukWeatherEffect.js` 第 166 行 `Sound.play('effect/\xc6\xf8\xc1\xd7.wav')`，這串 CP949 位元組就是「폭죽」，檔名一致。
- 雪（162）、櫻花（163）、落葉（333，`Weather Sakura`）、雲（233，`Weather Cloud`）：都沒有 `weather sound` 行。EffectTable.js 這幾號只有 `FUNC`，沒有 `wav`，一致。
- 雨：`/weather rain` → `effect 161: Weather Rain`、`weather sound rain loop on (synthesized: RainWeather.js initRainSound, no WAV)`，12 秒內雨滴聲計數 131，沒有打雷（間隔 6～25 秒）。roBrowser 的雨聲、雷聲是 `RainWeather.js` 用 Web Audio 即時合成的，本來就沒有檔名可以比對。
- 關掉 `@fireworks` 之後，煙火聲還會繼續。原因是伺服器關掉旗標時什麼都不送（`clif_weather_check` 只在旗標開著時送效果），client 會一直放到換地圖為止。推論：roBrowser 也一樣，因為 EffectTable 的 `startOrRestart` 也沒有對應的停止封包。這次沒有實際比對。
- 依規定用 `--mute` 執行，所以當時實際聽感沒驗證。2026-12-06 拿掉 `--mute` 用 tester3 跑：log 有 `audio device open`、`bgm play .../08.mp3`、`weather sound rain loop on`，使用者回報「有聲音了」，背景音樂與雨聲的播放已由人耳確認。那次 8 秒內沒有打雷；雷聲改播遊戲音檔後，使用者回報聲音正常（見 weather-extra.md）。

### 10.6 PCGoldTimer、聲望即時變動（`ui-world-info.md`）

**PCGoldTimer：還是測不到。** 在 `upstream/rathena/src/` 全部搜尋 `GOLDPCCAFE`，只有 `src/map/packets_struct.hpp` 第 5740～5748 行的結構定義，沒有任何地方送 `0x0a15`，也沒有相關的 GM 指令或腳本指令。Hercules 有完整的功能（`upstream/Hercules/src/map/goldpc.h`、`clif.h` 第 2057 行 `goldpc_info`），但本機伺服器是 rathena。

**聲望：已實測。**
- 觸發條件：只有腳本指令會改點數並送單筆的 `0x0b8d`，也就是 `set_reputation_points`、`add_reputation_points`（`upstream/rathena/src/map/script.cpp` 第 27212、27305 行 → `clif.cpp` 第 24251 行 `clif_reputation_type`）。`reputationui`（第 27240 行）送 `0x0b8e`。`atcommand.cpp` 裡沒有聲望相關的指令，所以暫時新增兩個道具，把這兩個指令寫在道具腳本裡（§10.0）。
- 即時變動（`r3.log`）：Tester2 先 `/reputation` 打開視窗，「獸人部落」是 0（`q3_before.png`）。使用 64990 後收到 `0x0b8d`（21 bytes = 5 + 16，一筆），長條立刻變成 700（`q3_after.png`）。
- `ZC_REPUTE_OPEN`：使用 64991 後收到 `0x0b8e`（18 bytes），視窗切到第 1 組「魔物朋友們」（`q3_open.png`）。另外測了視窗關著的情況（`q4.log`）：收到 `0x0b8e` 時會打開視窗並切到該組（`q4_open.png`）。
- 重新登入時的 `0x0b8d`（69 bytes）也帶著 700，DB 的 `char_reg_num` 有 `RepPointsOrc`=700，測完已刪除。

### 10.7 程式改動

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/enchant_window.cpp` | 等級強化視窗在成功率 0 時顯示 msg 3821，並停用「開始強化」（§10.4 第 2 點，對照 `EnchantGrade.js`） |
| `ro_client/src/app/main.cpp` | `ZC_NOTIFY_SKILL` 的 trace 多印 `(unit kind N)`，用來確認施放者是寵物（只改 trace 字串） |

### 10.8 資料庫還原

測試前用和 §7.10 相同的 `dump.sh` 備份 35 個表。測完比對，有差異的是 `achievement`、`char`、`char_reg_num`、`inventory`、`login`、`pet`：先刪掉兩個角色在這幾個表裡的資料，再把備份寫回，另外用 pet_id 刪掉寵物 6。重新 dump 後，35 個表的 INSERT 排序後都和備份相同。最後的狀態：

- 兩個帳號 `group_id` 0、`pincode` 空、`pincode_change` 0。
- Tester2：class 0、Lv 1/1、exp 0、zeny 0、prontera 158,191、HP 42/42、SP 11/11、pet_id 0。
- Tester4：class 0、Lv 1/1、exp 0、zeny 0、prontera 160,191、HP 42/42、SP 11/11、pet_id 0、STR／AGI／VIT 5。
- `achievement` 分別是 3 筆和 14 筆；兩人的 `inventory`、`char_reg_num` 都是 0 筆；`pet` 全表 0 筆。
- 全域的 `sales`、`db_roulette` 都是 0 列。

沒有還原的：`atcommandlog`、`picklog`、`zenylog` 等紀錄表；prt_fild01 上叫出來、沒打死的 Lunatic。輪盤資料重新載入後走回開機時那條「用蘋果填滿」的路徑，但未初始化記憶體裡的值不一定和測試前相同（推論）。

### 10.9 建置與測試

- `cmake --build <worktree>/build --config Release`：沒有錯誤。
- `ctest --test-dir <worktree>/build -C Release`：21/21 通過。
