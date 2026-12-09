# 商城、輪盤、附魔類視窗與手推車、公會小視窗

分支 `feature/ro-client-ui-shop-enchant`。這次依照 roBrowserLegacy `src/UI/Components/` 補上 12 個元件：CashShop、CashShopIcon、Roulette、Enchant、EnchantGrade、ItemReform、LaphineSys、LaphineUpg、ChangeCart、CartDecoration、VendingReport、GuildCompanion。封包以 rathena 在 PACKETVER 20260219 的定義為準。外觀用本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖。

## 1. 做了什麼

### 1.1 商城與輪盤

| 功能 | 說明 |
| :-- | :-- |
| 商城按鈕（CashShopIcon） | 畫面右上角（郵件按鈕下方）的「商城」「輪盤」兩個按鈕。商城開著時再點一次就關閉 |
| 開商城 | 第一次開啟送 `0x08c9` 取得商品表（每次登入只要一次），接著送 `0x0b6d`（`CZ_SE_CASHSHOP_OPEN2`，tab 0）。收到 `0x0b6e` 後顯示視窗與點數 |
| 商品表 | `0x08ca` 每個分頁送一包：新品、熱門、限時、租借、永久、卷軸、消耗品、其他、特賣（rathena `CASHSHOP_TAB_SALE`；roBrowserLegacy 叫 Account Limited，使用者選了 rathena 的名稱）。每頁 3×3 共 9 項，可以翻頁（第一頁、上一頁、下一頁、最後一頁） |
| 搜尋 | 依名稱找子字串，不分大小寫，跨所有分頁 |
| 購物車 | 最多 8 列，每列數量 1～99，可以加減、刪除，顯示合計 |
| 購買 | 可以填要用多少免費點數（Kafra 點數）。按「購買」後先確認，再送 `0x0848`。rathena 每加入一疊就回一次 `0x0849`，每次都帶最新點數 |
| 前置檢查 | 免費點數超過合計、現金點數不夠時先擋下，不送封包 |
| 特賣 | 解析 `0x09b2`、`0x09b3`、`0x09c4`，記下剩餘時間與數量。已實測（見 live-verify.md §10.2） |
| 輪盤 | 送 `0x0a19`，收到 `0x0a1a` 後如果還沒有獎品表，就自動送 `0x0a1b` 取得 `0x0a1c`。7 排，第 i 排 9−i 格，每格顯示圖示與數量，加碼物品顯示在上方 |
| 轉動 | 送 `0x0a1f`，收到 `0x0a20` 後播放亮框跑動，停在中獎格。訊息依結果顯示可以領獎、硬幣不足、轉動失敗 |
| 領獎 | 送 `0x0a21`，收到 `0x0a22`。結果 0～3 分別顯示領到、失敗、數量已達上限、超過負重 |
| 關閉 | 商城送 `0x084a`，輪盤送 `0x0a1d` |
| 指令 | `/cashshop`、`/roulette`（本專案自訂，roBrowser 沒有這兩個指令） |

### 1.2 附魔、等級強化、改造、拉菲因

| 功能 | 說明 |
| :-- | :-- |
| 附魔（Enchant） | 伺服器送 `0x0b9a`（`ZC_UI_OPEN_V3` type 10，data 是附魔群組）時打開。左邊列出背包裡這個群組可以附魔的物品，點選或在背包雙擊都可以放入。右邊顯示四個插槽目前的附魔、四種模式（隨機、完美、升級、重置），以及下一個插槽的選項機率、材料、費用、成功率 |
| 附魔請求 | 隨機送 `0x0b9b`、完美送 `0x0b9c`、升級送 `0x0b9d`、重置送 `0x0b9e`。收到 `0x0b9f`（msg 3857 成功、3858 失敗）後顯示結果，並把新的附魔寫進插槽顯示。rathena 每次開啟只接受一次請求，所以結果出來後按鈕變成「關閉」 |
| 等級強化（EnchantGrade） | `0x0ae2` type 8 時打開。背包雙擊裝備送 `0x0b59`，收到 `0x0b5a` 後列出材料（背包數量／需求、費用、失敗會不會損毀）、成功率、祝福（每用幾個加幾 %）。按「開始強化」送 `0x0b5b`，收到 `0x0b5d` 顯示結果，並依 EnchantGrade.js 把物品等級改掉、精煉值歸 0。「取出」清掉物品格，關閉送 `0x0b5c` |
| 全服公告 | 收到 `0x0b5e` 時在聊天框顯示「某某的物品 X 級強化成功！」 |
| 改造（ItemReform） | `0x0b8f` 帶開啟用的道具 ID。左邊列出這個道具的改造規則接受的背包物品（精煉範圍、等級範圍），右邊顯示改造後的物品與精煉值、說明文字、材料數量。按「改造」送 `0x0b91`，收到 `0x0b92` 後顯示「改造完成」並送 `0x0b90` 關閉 |
| 拉菲因合成（LaphineSys） | `0x0a4e` 帶開啟用的道具 ID。右邊是背包裡可用的材料，點一下放入；左邊是已放入的，點一下取回。精煉值超出範圍時提示 msg 3644／2899。數量湊齊後按「合成」送 `0x0a4f`，收到 `0x0a50`（0 成功、5 數量不對、7 材料不符）。成功後送 `0x0a70` 關閉，rathena 要收到這一包才會清掉合成狀態 |
| 拉菲因升級（LaphineUpg） | `0x0ab4` 帶開啟用的道具 ID。列出背包裡可升級的目標物品，選一個後按「升級」送 `0x0ab6`。收到 `0x0b43`（物品選項更新）與 `0x0ab7` 後顯示結果並送 `0x0ab5` |
| 背包雙擊 | 這幾個視窗開著時，背包雙擊交給最上層、而且接受這件物品的視窗 |
| 物品附加資料 | 從 `0x0b39`（背包裝備列表）、`0x0b41`（撿到物品）、`0x0b43`（選項更新）、`0x0188`（精煉結果）記下每個背包格的卡片／附魔、隨機選項、等級、精煉值，供這些視窗判斷資格 |

### 1.3 手推車、露天商店報告、公會

| 功能 | 說明 |
| :-- | :-- |
| 更換手推車（ChangeCart） | 有推車時用技能 154（`MC_CHANGECART`），或輸入 `/changecart`，就打開 9 種推車的選單。依 Base Lv 開放：第 1 種一律可選，第 2～9 種要超過 40、65、80、90、100、110、120、130 級。點選送 `0x01af` 後關閉 |
| 推車外觀（CartDecoration） | 用技能 2544（`MC_CARTDECORATE`）後，伺服器送 `0x097f`，列出可選的外觀（rathena 固定給 10、11、12）。點選送 `0x0980` |
| 露天商店報告（VendingReport） | 自己的露天商店賣出東西時（`0x09e5`），記下物品、數量、單價、買家 char_id、時間。商店關閉時，如果有賣出紀錄就自動打開報告，也可以用 `/vendreport` 開關。關閉時清空紀錄 |
| 公會建立／解散（GuildCompanion） | roBrowser 的 GuildCompanion 是建立公會的對話框（官方的 `UICreateGuildWnd`），有實際功能，所以照著做。`/guildcreate` 打開說明畫面，按「建立公會」後輸入名稱，送 `0x0165`；`/guildbreak` 輸入公會名稱，client 先比對名稱是否相符，再送 `0x015d`。結果由 main.cpp 原本處理 `0x0167`、`0x015e` 的程式顯示 |

## 2. 程式放在哪裡

新檔案：

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/shop_enchant_data.hpp/.cpp` | `ShopEnchantData`：解析上面所有封包、組送出的封包（outbox）、聊天框提示（notices）、封包長度（`add_lengths`）、背包格附加資料（`observe`） |
| `ro_client/src/windows/shop_enchant_db.hpp/.cpp` | `ShopEnchantDb`：讀 `shop_enchant_db.tsv`（拉菲因合成／升級、改造、附魔表） |
| `ro_client/src/windows/cash_shop_window.hpp/.cpp` | `CashShopWindow`、`RouletteWindow`、`ShopIcons` |
| `ro_client/src/windows/enchant_window.hpp/.cpp` | `EnchantWindow`、`EnchantGradeWindow`、`ItemReformWindow` |
| `ro_client/src/windows/laphine_window.hpp/.cpp` | `LaphineSysWindow`、`LaphineUpgWindow` |
| `ro_client/src/windows/cart_windows.hpp/.cpp` | `ChangeCartWindow`、`CartDecorationWindow`、`VendingReportWindow`、`GuildCompanionWindow` |
| `ro_client/src/windows/shop_enchant_windows.hpp/.cpp` | `ShopEnchantWindows`：管理 12 個視窗的順序、輸入、拖曳、指令、背包雙擊、`--ui-test` 動作 |
| `ro_client/src/windows/shop_ui_common.hpp` | 共用小工具（千分位、背包數量、物品名稱加精煉值、圖示框） |
| `tools/datagen/build_shop_enchant_db.py` | 從 GRF 的 lub 產生 `shop_enchant_db.tsv` |

改到的既有檔案（只加接點）：

- `ro_client/src/ui/game_windows.hpp/.cpp`：`GameWindows` 多一個 `shop_enchant` 成員。指令、按鍵、文字輸入、滑鼠、繪製都轉給它（標了 `// shop_enchant` 的行）。`--ui-test` 的 `open`、`type`、`enter`、`backspace`、`bag`、`click` 也會轉過去。
- `ro_client/src/ui/window_context.hpp`：多一個 `ShopEnchantData* shop` 欄位。
- `ro_client/src/app/main.cpp`：
  - `Online` 多一個 `ShopEnchantData shop_enchant` 成員。
  - 處理封包前先呼叫 `shop_enchant.observe`；`default:` 分支在 `mail_refine` 之後交給 `shop_enchant.handle`。
  - `update()` 送出 outbox、把 notices 加進聊天框。
  - 註冊封包長度。
  - `0x09e5` 原本的處理之外，多記一筆露天商店賣出紀錄。
  - 使用技能 154 且身上有推車時，通知打開更換推車視窗。
  - `window_context()` 填入 Zeny、Base Lv、推車、公會、聊天室等欄位，並在第一次需要時讀 `shop_enchant_db.tsv`。
  - 背包雙擊時，在 `mail_refine` 之後問 `shop_enchant.bag_double_click`。
- `ro_client/CMakeLists.txt`：加入新檔案。
- `tools/src/lub_dump.cpp`、`tools/CMakeLists.txt`：`ro_lub_dump` 多載入 Lua 的 `table`、`string`、`math` 函式庫，並加上 `--number 名稱 數值` 選項設定全域數字。`enchantlist_f.lub` 用到這些函式庫和 `MAX_SLOT_NUM` 等全域變數。

### 2.1 客戶端資料表

拉菲因、改造、附魔的規則在 client 的 lub 裡，伺服器不會送。用下面的指令從 twRO 的 `data.grf` 產生：

```sh
python tools/datagen/build_shop_enchant_db.py --lub-tool <repo>/build/tools/Release/ro_lub_dump.exe \
  --grf assets/twro/data.grf \
  --item-db <repo>/upstream/rathena/db/re/item_db_equip.yml \
  --item-db <repo>/upstream/rathena/db/re/item_db_usable.yml \
  --item-db <repo>/upstream/rathena/db/re/item_db_etc.yml > build/shop_enchant_db.tsv
```

- 讀的檔案：`data/luafiles514/lua files/datainfo/lapineddukddakbox.lub`、`datainfo/lapineupgradebox.lub`、`itemreform/itemreformsystem.lub`、`enchant/enchantlist_f.lub` 加 `enchant/enchantlist.lub`。
- lub 裡的物品用 AegisName 表示，用 rathena 的 `db/re/item_db_*.yml` 換成物品 ID。這次產生 63,410 行，有 209 個 AegisName 在 rathena 找不到 ID，這些物品會被略過。
- 輸出檔放在 `appearance_db.json` 旁邊（`build/`），不進 repo。沒有這個檔案時，附魔、改造、拉菲因視窗會打開，但列不出可用的物品。

## 3. 參考的 roBrowserLegacy 檔案與數值

| 來源 | 用到的部分 |
| :-- | :-- |
| `upstream/roBrowserLegacy/src/UI/Components/CashShop/CashShop.js` | 分頁、每頁 9 項、購物車最多 8 列、每列 1～99、名稱搜尋、免費點數輸入、購買結果訊息 |
| `upstream/roBrowserLegacy/src/UI/Components/CashShopIcon/CashShopIcon.js` | 開著時關閉、關著時送開啟請求 |
| `upstream/roBrowserLegacy/src/Engine/MapEngine/CashShop.js` | `0x08ca`、`0x0b6e`、`0x0849` 的處理 |
| `upstream/roBrowserLegacy/src/UI/Components/Roulette/Roulette.js` | 7 排格子、轉動、領獎、硬幣顯示 |
| `upstream/roBrowserLegacy/src/UI/Components/Enchant/Enchant.js` | `validateItem`（群組接受的物品）、四種模式、插槽順序、`onEnchantResult`、`Esc` 關閉 |
| `upstream/roBrowserLegacy/src/UI/Components/EnchantGrade/EnchantGrade.js` | 材料、祝福、`onResult`（成功後等級改變、精煉值歸 0） |
| `upstream/roBrowserLegacy/src/UI/Components/ItemReform/ItemReform.js` | `checkReformCriteria`、改造後預覽、材料 |
| `upstream/roBrowserLegacy/src/UI/Components/LaphineSys/LaphineSys.js` | `updateAvailableList`、放入／取回、精煉範圍訊息（473～487 行：msg 3644、2899、2898）、成功後關閉 |
| `upstream/roBrowserLegacy/src/UI/Components/LaphineUpg/LaphineUpg.js` | 目標物品篩選（精煉範圍） |
| `upstream/roBrowserLegacy/src/UI/Components/ChangeCart/ChangeCart.js` | `updateList` 的等級門檻、聊天室開著時不打開 |
| `upstream/roBrowserLegacy/src/UI/Components/CartDecoration/CartDecoration.js` | `onSelectCart`（沒給種類時預設 10、11、12）、關閉時不送封包 |
| `upstream/roBrowserLegacy/src/UI/Components/VendingReport/VendingReport.js` | 賣出紀錄的欄位 |
| `upstream/roBrowserLegacy/src/UI/Components/GuildCompanion/GuildCompanion.js` | 建立公會的說明畫面、名稱輸入、解散時輸入公會名稱 |
| `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js` | 這些視窗開著時，背包雙擊交給它們 |

伺服器端對照（PACKETVER 20260219，這些封包號碼沒有被 shuffle 改掉）：

- `upstream/rathena/src/map/clif.cpp`：`clif_cashshop_*`、`clif_roulette_*`、`clif_parse_roulette_*`、`clif_ui_open`、`clif_enchantgrade_*`、`clif_parse_enchantgrade_*`、`clif_parse_enchant_*`、`clif_parse_item_reform*`、`clif_parse_laphine_*`、`clif_parse_ChangeCart`、`clif_SelectCart`、`clif_parse_SelectCart`。
- `upstream/rathena/src/map/packets_struct.hpp`：`packet_roulette_info_ack` 等結構。輪盤 `0x0a1c` 在 PACKETVER ≥ 20180511 時，物品 ID 是 4 bytes，每格 12 bytes。
- `upstream/rathena/src/map/skills/merchant/decoratecart.cpp`：技能 2544 會呼叫 `clif_SelectCart`。
- 輪盤的硬幣：金幣 671、銀幣 675、銅幣 673 這三個道具使用後，會讓對應的角色變數（`RouletteGold`、`RouletteSilver`、`RouletteBronze`）加 1（`upstream/rathena/db/re/item_db_usable.yml`）。

## 4. 和 roBrowser 不一樣的地方

- 輪盤獎品表：roBrowser 的 Roulette.js 用 2 bytes 讀物品 ID，也沒有送 `0x0a1b` 要獎品表。這裡依 rathena 的結構讀 4 bytes，並在開輪盤時自動要一次。
- 推車選單：roBrowser 畫出每台推車的圖，這裡用文字按鈕列出。
- 開啟方式：roBrowser 的 GuildCompanion 從公會視窗開，VendingReport 從露天商店關閉時開。這裡另外加了 `/guildcreate`、`/guildbreak`、`/vendreport`、`/changecart`、`/cashshop`、`/roulette` 指令。
- 附魔視窗：roBrowser 用拖放放入物品，這裡改成點列表或背包雙擊。
- 訊息文字：twRO 的 `msgstringtable` 在這些編號上是亂碼，所以用本專案自己的中文，程式裡註明對應的 msg 編號。

## 5. 怎麼測

`--ui-test` 可以用的名稱：`shopicons`、`cashshop`、`roulette`、`enchant`、`grade`、`reform`、`laphine`、`laphineupg`、`changecart`、`cartdeco`、`vendreport`、`guildcomp`。動作編號見各視窗 `.hpp` 的 `enum Action`。`open` 可以接 `cashshop`、`roulette`、`changecart`、`vendreport`、`guildcreate`、`guildbreak`。

GM 指令要帳號 `group_id` 夠高（測試時暫時設成 99）。rathena 預設的 `db/import/item_cash.yml` 是空的，商城會沒有商品，要先放測試資料再 `@reloadcashdb`（§6）。

```sh
# 例：商城買 3 瓶紅色藥水、1 瓶藍色藥水，用 20 點免費點數
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user 帳號 --password 密碼 --mute --no-bgm \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 7000;say @cash 1000;say @points 100;wait 1500;click shopicons 1;wait 2500;click cashshop 1 6;\
click cashshop 2 0;click cashshop 2 0;click cashshop 2 0;click cashshop 2 3;click cashshop 12;type 20;\
click cashshop 13;click cashshop 14;wait 2000;shot c.bmp;quit"

# 例：等級強化
--ui-test "wait 7000;say @zeny 2000000;say @item2 400433 1 1 11 0 0 0 0 0;say @item 1000325 1;wait 1000;\
say @enchantgradeui;wait 1500;bag 400433;wait 1500;click grade 1 0;click grade 4;wait 2500;shot g.bmp;quit"

# 例：推車外觀（技能要從技能視窗用）
--skill-use-test 2544 --ui-test "wait 6000;say @questskill 2544;say @cart 1;wait 1500;key Alt+S;wait 3000;\
click cartdeco 1 11;wait 1500;shot d.bmp;quit"
```

## 6. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester3、角色 Tester3，prontera 154,191）

每項都截了圖確認，截圖放在工作暫存資料夾，沒有進 repo。測試時帳號暫時設成 `group_id` 99。

商城的商品是在 rathena container 裡暫時改 `/rathena/db/import/item_cash.yml`（先備份原檔），內容是：新品 2 項（紅色藥水 10、橙色藥水 20）、熱門 1 項（蘋果 5）、消耗品 11 項。沒有改 `server/conf/`，也沒有重啟伺服器，用 `@reloadcashdb` 載入。測完把原檔放回（md5 `c36db2a41894d2d2bdeec137585898c1`，和備份相同）再 `@reloadcashdb` 一次。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 開商城 | 點「商城」按鈕 | 送 `0x08c9`、`0x0b6d`，收到三包 `0x08ca`（80、16、24 bytes，也就是 9、1、2 項）和 `0x0b6e`。現金點數 1,000、免費點數 100 |
| 分頁 | 點「消耗品」 | 列出 9 項。測試資料寫了 11 項，但 `Fly_Wing`、`Butterfly_Wing` 在 rathena 的名稱是 `Wing_Of_Fly` 等（`upstream/rathena/db/re/item_db_usable.yml`），伺服器沒載入，所以只有 1 頁，翻頁沒測到 |
| 購物車 | 紅色藥水加 3 次（合併成一列，數量 3）、藍色藥水 1 個 | 購物車 2 / 8，合計 110 點 |
| 購買 | 免費點數填 20，購買 → 確定 | 送 `0x0848`（30 bytes），收到兩個 `0x0849`。現金 1,000 → 910、免費點數 100 → 80（110 − 20 = 90），顯示「購買成功」，購物車清空 |
| 搜尋 | 搜尋「藥水」 | 「搜尋結果 7 項」，跨分頁列出所有藥水（紅色藥水在新品、消耗品各出現一次） |
| 關商城 | 按 X | 送 `0x084a` |
| 開輪盤 | `@item 673 3` 後使用 2 個，點「輪盤」按鈕 | 送 `0x0a19`，收到 `0x0a1a`；自動送 `0x0a1b`，收到 `0x0a1c`（512 bytes = 8 + 42 × 12）。7 排格子都顯示出來 |
| 轉動 | 按「轉動」 | 送 `0x0a1f`，收到 `0x0a20`。亮框跑完停在第 1 排第 3 格，顯示「抽中 蘋果！可以領獎，或繼續轉下一排」 |
| 領獎 | 等伺服器的冷卻時間後按「領獎」 | 送 `0x0a21`，收到 `0x0a22` result 2，聊天框「物品數量已達上限」。原因見 §7 |
| 等級強化：材料 | `@enchantgradeui`，背包雙擊 +11 墮落羽翼髮夾-LT（400433） | 收到 `0x0ae2` type 8；送 `0x0b59`，收到 `0x0b5a`（68 bytes）。顯示成功率 70%、兩種材料（175,000 z、875,000 z）、祝福 0 個 |
| 等級強化：強化 | 選第 1 種材料，開始強化 | 送 `0x0b5b`，收到 `0x0b5d`（成功）、`0x0b5e`（全服公告）。顯示「等級強化成功！」，聊天框「Tester3 的 墮落羽翼髮夾-LT D 級 等級強化成功！」，Zeny 2,000,000 → 1,825,000。之後物品名稱不再有 +11（精煉值歸 0） |
| 附魔：開啟 | 使用發條調整器（101099） | 收到 `0x0b9a`，群組 #24。背包裡的堅韌十字巨劍（21063）出現在可附魔列表 |
| 附魔：隨機 | 選物品，按「附魔」 | 插槽 4、成功率 100%，材料鐘錶齒輪 1/1、鉛塊 30/30，費用 200,000。送 `0x0b9b`，收到 `0x0b9f`，顯示「附魔成功：附魔發條(CRT)」，Zeny 1,825,000 → 1,625,000 |
| 附魔：重置 | 再開一次，選「重置」 | 插槽 4 顯示「附魔發條(CRT)」，重置費用 50,000、鉛塊 10。送 `0x0b9e`，收到 `0x0b9f`，插槽 4 清空，Zeny → 1,575,000 |
| 改造 | `@item2 560036 1 1 9 …`（+9 惡魔獵爪拳套）、鐵匠的祝福 14 個，使用惡之武器精煉鎚（102073） | 收到 `0x0b8f`，列出「+9 惡魔獵爪拳套」，改造後「+10 惡魔獵爪拳套」，材料 14 / 14。送 `0x0b91`，收到 `0x0b92`（成功），送 `0x0b90` |
| 拉菲因合成 | 使用大型獸人英雄頭盔秘笈（23818），放入鎔金石 ×10、獸人將軍徽章 ×150 | 收到 `0x0a4e`；送 `0x0a4f`（16 bytes），收到 `0x0a50` result 0，送 `0x0a70` |
| 拉菲因升級 | 使用戰鬥器超頻（100481），選戰鬥核心處理器（410017） | 收到 `0x0ab4`；送 `0x0ab6`，收到 `0x0b43`、`0x0ab7`（成功），送 `0x0ab5` |
| 更換推車 | `@questskill 154`、`@cart 1`，`/changecart` | Lv10 只能選第 1 種，其他 8 種顯示需要的等級 |
| 更換推車（換成第 2 種） | `@blvl 31`（暫時升到 Lv41），點「手推車 2」 | 送 `0x01af`，收到 `0x0983`（推車狀態）。再打開時顯示「手推車 2（目前）」 |
| 推車外觀 | `@questskill 2544`，從技能視窗用「改裝手推車II」 | 送 `0x0438`，收到 `0x097f`（11 bytes，3 種），視窗列出 3 種外觀。點第 2 種（type 11）送 `0x0980`，收到 `0x0983` |
| 建立公會 | `@item 714`，`/guildcreate` → 建立公會 → 輸入 `T3ShopTest` → 確定 | 送 `0x0165`（30 bytes），收到 `0x0167` result 0，聊天框「公會建立了」，角色名稱下方出現公會名 |
| 解散公會 | `/guildbreak` → 輸入 `T3ShopTest` → 確定 | 送 `0x015d`（42 bytes），收到 `0x015e`，聊天框「公會解散了」 |

測試中發現並修正的問題：

- 第一次測試時，改造、拉菲因的列表是空的。原因是 `ro_core` 解析撿到物品（`0x0b41`）時沒有讀精煉值，`@item2` 產生的 +9 物品被當成 +0，不符合精煉範圍。現在由 `ShopEnchantData::observe` 自己從 `0x0b39`、`0x0b41`、`0x0b43`、`0x0188` 記精煉值，修正後列表正確。
- 商城下方的點數列和購物車「合計」重疊，已經把視窗加高。

建置與測試：

- `cmake --build <worktree>/build --config Release`：沒有錯誤或警告。
- `ctest --test-dir <worktree>/build -C Release`：16 個測試全部通過。

測試前後 Tester3 的資料：

- 測試前用 mariadb-dump 備份：
  - `char`（char_id 150002）
  - `login`、`acc_reg_num`、`acc_reg_str`（account_id 2000002）
  - `inventory`、`cart_inventory`、`skill`、`sc_data`、`char_reg_num`、`char_reg_str`、`hotkey`（char_id 150002）
- 測試後刪掉這些表裡 Tester3 的資料，再用備份的 INSERT 寫回（`char`、`login` 用 REPLACE）。這樣會一併清掉以下資料：
  - 測試物品
  - 推車
  - `@questskill` 加的技能
  - `#CASHPOINTS`（910）、`#KAFRAPOINTS`（80）
  - `RouletteBronze`（1）
- `@blvl` 造成的等級與能力值變化，由 `char` 列還原。
- 重新 dump 後和備份比對，三份檔案的資料列完全相同。不同的只有 dump 的換行格式，以及兩列背包的順序。
- 還原後的值：`group_id` 0、`pincode` 空白；class 5、Base Lv 10、base_exp 142、Zeny 0、prontera 154,191、HP 118、SP 37；技能 1/9、36/5、39/10、41/1；背包 501×3、909×5；`sc_data` 只有 type 518；帳號與角色變數 0 筆；hotkey 0 筆。
- 測試建立的公會 `T3ShopTest` 已經解散，`guild` 表查不到。

## 7. 沒測到、沒做的、已知問題

| 項目 | 說明 |
| :-- | :-- |
| 露天商店報告實際賣出 | 要有另一個帳號來買，這次只能用 tester3，所以沒有測。`0x09e5` 的解析沿用 main.cpp 原本的處理。報告視窗本身也沒有截圖確認；已實測（見 live-verify.md） |
| 輪盤領獎成功 | 已實測（見 live-verify.md §10.3）：暫時在 SQL `db_roulette` 表放 42 格蘋果，領獎收到 `0x0a22`，背包多 2 個蘋果。以下是原本資料下的情況：rathena 的 `db_roulette` 表沒有內容，伺服器用蘋果填滿。但 `upstream/rathena/src/map/itemdb.cpp` 4021～4033 行用 `RECREATE`（realloc，`upstream/rathena/src/common/malloc.hpp`）放大陣列後，只填 `qty` 為 0 的格子。推論：新配置的記憶體沒有清成 0，所以前 3 排出現 16738、29813 這類數量，還有幾格不是蘋果。這次抽中的是第 1 排數量 21359 的蘋果，`pc_additem` 失敗，回 `RECV_ITEM_OVERCOUNT`（2）。client 顯示的就是伺服器送來的值。要測領獎成功，得設定 `roulette_db`，這次沒改伺服器資料 |
| 輪盤加碼、金幣／銀幣 | 已實測（見 live-verify.md §7）。加碼物品的顯示和金銀銅幣都測了。加倍入帳也已實測（見 live-verify.md §10.3）：轉動後等 7 秒領獎，抽中加碼物品（蘋果 ×1）時入帳 2 個 |
| 商城特賣（`0x09b2`、`0x09b3`、`0x09c4`） | 已實測（見 live-verify.md §10.2）：特賣分頁顯示「價格（剩 N）」。購買、`0x09b3` 特賣結束沒有測；剩餘秒數有存但沒有顯示 |
| 商城翻頁 | 測試資料只載入 9 項，剛好一頁 |
| 附魔的完美、升級模式 | 已實測（見 live-verify.md §7），用群組 #33（rgsr_in 的 Enchant Researcher） |
| 等級強化失敗、祝福 | 失敗、損毀與祝福已實測（見 live-verify.md §7）；降級已實測（見 live-verify.md §10.4）。降級後伺服器不送新的精煉值，視窗要重新登入才會更新（roBrowser 相同） |
| 改造失敗 | rathena 改造失敗時不回封包（只有成功會送 `0x0b92`），視窗會停在「改造中…」，要手動關閉 |
| 推車外觀在角色身上 | 角色身上不會畫出推車（既有的角色繪製沒有推車），所以看不到外觀變化，只能從 `0x0983` 確認伺服器收到 |
| 拖放 | 附魔、拉菲因、改造都用點選或背包雙擊放入物品，沒有做拖放 |
| 商城商品說明、預覽 | 沒有做物品說明視窗與試穿預覽 |
| 209 個找不到 ID 的 AegisName | `tools/datagen/build_shop_enchant_db.py` 略過這些物品，相關的拉菲因、附魔規則可能少列一些材料或目標 |
