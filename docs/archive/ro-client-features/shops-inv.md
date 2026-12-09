# NPC 市場、以物易物、點數商店、擴充背包、背包「最愛」分頁、道具清單選擇

分支 `feature/ro-client-shops-inv`，對應 [coverage.md](../../development/ro-client-features/coverage.md) §8 的第 1、5、6 項。對照的是 roBrowserLegacy 的 `src/Engine/MapEngine/Store.js`、`Item.js`、`src/UI/Components/NpcStore/NpcStore.js`、`Inventory/InventoryCommon.js`，還有 `MakeItemSelection/ItemListWindowSelection.js`（以及同資料夾的 `ItemConvertSelection/ConvertItems.js`）。封包格式以 rathena 在 PACKETVER 20260219 Main 的定義為準。外觀用本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖。

## 1. 做了什麼

### 1.1 商店視窗（NpcStore）

市場、以物易物、擴充以物易物、點數商店四種共用一個視窗，標題依種類顯示。

| 功能 | 說明 |
| :-- | :-- |
| NPC 市場（`marketshop`） | 收到 `0x0b7a` 開窗，每列 19 bytes：物品、單價、庫存、重量。上方顯示持有 Zeny，每列有 −／+／+10，下方顯示合計與購買後的重量。按「購買」送 `0x09d6`；收到 `0x0b4e` 後改成「購買結果」，列出買到的物品、數量與金額（NpcStore.js `onMarketShopResultUI`），按「確定」才送 `0x09d8` 關窗 |
| 以物易物（`barter`） | 收到 `0x0b78` 開窗，每列 31 bytes，每列顯示要交出的物品與數量。按「交換」送 `0x0b0f`，帶上交換物品在背包的位置（Store.js `onBarterBuyList`）。結果用 `ZC_PC_PURCHASE_RESULT` `0x00ca` 回來（rathena `clif_npc_buy_result`）：先顯示訊息再關窗，關窗時送 `0x0b12` |
| 擴充以物易物 | 收到 `0x0b79` 開窗，每列可以有多種交換物品，也可以另外收 Zeny。送 `0x0b57`，結果一樣是 `0x00ca`，關窗送 `0x0b58` |
| 點數商店（`pointshop`、`cashshop`、`itemshop`） | 收到 `0x0287` 開窗，上方顯示「購買者」和點數。送 `0x0288`；收到 `0x0289` 後更新點數並顯示結果訊息，視窗保持開著（Store.js `onBuyCashResult`）。關窗送 `0x09d4` |
| 一般 NPC 商店關窗 | 原本的 `ShopWindow`（`ro_client/src/windows/shop_window.hpp`）在買、賣畫面關閉時，或買完自動關閉時，都補送 `CZ_NPC_TRADE_QUIT` `0x09d4`（NpcStore.js `StoreClosePacket` 的 default 分支）。「買／賣」選擇畫面取消時不送，roBrowser `NPC.js` 的 `onDealSelection` 也不送 |
| 加入時的檢查 | 市場與擴充以物易物檢查 Zeny（NpcStore.js `transferItem`）。以物易物檢查負重（NpcStore.js 的 `data-weight`）。數量最多加到庫存上限，見 §4 |
| 鍵盤 | Esc 關掉最上層的商店視窗 |

### 1.2 擴充背包

| 功能 | 說明 |
| :-- | :-- |
| 背包底部 | 顯示「物品數 / 上限」，右邊多一個「擴充」按鈕。上限是 100 加上 `0x0b18` 給的擴充量（Item.js `onBodyItemSize`、rathena `src/common/mmo.hpp` 的 `INVENTORY_BASE_SIZE` 100） |
| 按「擴充」 | 背包裡沒有擴充道具（25791、25792、25793，rathena `src/map/itemdb.hpp`）時，聊天框顯示錯誤訊息（msg 3564），不送封包。有的話送 `0x0b14` |
| 確認 | 收到 `0x0b15` result 0 後跳出確認框：「要使用某某擴充背包嗎？上限會從 A 增加到 B」（依 msg 3561，用自己的措辭）。確定送 `0x0b16`，取消送 `0x0b19` |
| 結果 | `0x0b17` 依結果顯示訊息，接著 `0x0b18` 更新上限 |

### 1.3 背包「最愛」分頁

| 功能 | 說明 |
| :-- | :-- |
| 分頁 | 背包多一個「最愛」分頁（道具、裝備、其他、最愛）。物品的 `place_etc_tab` 為真時放在這一頁 |
| 拖曳 | 把物品拖到「最愛」分頁送 `0x0907`，favorite 0 表示移進最愛（rathena `clif_parse_MoveItem`）。拖到其他分頁則移出。穿戴中的物品不處理 |
| 伺服器回應 | `0x0908` 改物品的分頁，favorite 0 表示在最愛裡（Item.js `onFavItemList`） |

### 1.4 道具清單選擇（ZC_ITEMLISTWIN_OPEN）

| 功能 | 說明 |
| :-- | :-- |
| 開窗 | 收到 `0x07e3` 打開「選擇材料」。rathena 在 `GN_CHANGEMATERIAL`（type 0）與 `SO_EL_ANALYSIS`（type 1、2）時送這一包（`upstream/rathena/src/map/clif.cpp` `clif_skill_itemlistwindow`） |
| 選材料 | 上半部列出背包物品，點一下放一個進材料。下半部是已選的材料，點一下取回一個 |
| 送出 | 「確定」送 `0x07e4`，內容是 type、action 1 和 {背包位置, 數量} 清單。「取消」或 Esc 送 action 0 加空清單（ConvertItems.js `validItemSend`） |

## 2. 程式放在哪裡

新檔案：

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/shops_inv_data.hpp/.cpp` | `ShopsInvData`：負責上面所有封包的解析和組裝、封包長度（`add_lengths`）、購買清單的檢查，還有擴充、分頁、材料的狀態；另外輸出 outbox、聊天框訊息、trace |
| `ro_client/src/windows/shops_inv_windows.hpp/.cpp` | `ShopsInvWindows`：商店視窗、擴充確認框、材料視窗，加上 `--ui-test` 的名稱 `store`、`expand`、`materials` |
| `ro_client/tests/shops_inv_test.cpp` | 單元測試 `ro_shops_inv_test`：解碼、編碼、購買檢查、擴充流程、分頁、材料 |

改到的既有檔案只有掛勾點，都加了 `shops_inv` 註解：

- `ro_client/src/app/main.cpp`：
  - `Online` 多一個 `shops_inv` 成員。
  - `update()` 送出 outbox。
  - `handle()` 交給 `shops_inv.handle`；`0x00ca` 先問 `purchase_result`。
  - 加上 `add_lengths`。
  - 每個 frame 設定 Zeny、負重、背包。
  - 背包的「擴充」按鈕和拖到分頁的處理。
  - 一般商店關窗時送 `0x09d4`。
- `ro_client/src/ui/game_windows.hpp/.cpp`：轉送事件給 `ShopsInvWindows`。
- `ro_client/src/windows/inventory_window.hpp/.cpp`：
  - `Tab::favorite` 分頁。
  - `set_capacity`。
  - 底部的「N / 上限」和「擴充」按鈕（`Pick::Part::expand`）。
- `ro_client/CMakeLists.txt`：新檔案和測試。

## 3. 封包格式與出處

client → server 的 opcode 取自編譯後的 20260219 封包表（`upstream/rathena/src/map/clif_packetdb.hpp` 加 `clif_shuffle.hpp`，後面的定義蓋過前面的）。

| 封包 | opcode | 格式（PACKETVER 20260219 Main） | 出處 |
| :-- | :-- | :-- | :-- |
| ZC_NPC_MARKET_OPEN | 0x0b7a | len.W，每列 nameid.L type.B price.L qty.L weight.W location.L（19 bytes） | `upstream/rathena/src/map/packets.hpp`、`clif.cpp` `clif_npc_market_open`；Hercules `src/map/packets_struct.h:1592` |
| ZC_NPC_MARKET_PURCHASE_RESULT | 0x0b4e | len.W result.W，每列 ITID.L qty.W price.L | `upstream/rathena/src/map/clif.cpp` `clif_npc_market_purchase_ack` |
| CZ_NPC_MARKET_PURCHASE | 0x09d6 | len.W，每列 itemId.L qty.L | `clif_parse_NPCMarketPurchase` |
| CZ_NPC_MARKET_CLOSE | 0x09d8 | 2 bytes | `clif_parse_NPCMarketClosed` |
| ZC_NPC_BARTER_MARKET_ITEMINFO | 0x0b78 | len.W，每列 31 bytes：nameid.L type.B amount.L currencyNameid.L currencyAmount.L weight.L index.L viewSprite.W location.L | `upstream/rathena/src/map/clif.cpp:23196` `clif_barter_open`；Hercules `packets_struct.h:3990` |
| CZ_NPC_BARTER_MARKET_PURCHASE | 0x0b0f | len.W，每列 itemId.L amount.L invIndex.W shopIndex.L | `clif_parse_barter_buy` |
| ZC_NPC_EXPANDED_BARTER_MARKET_ITEMINFO | 0x0b79 | len.W items_count.L，每列 36 bytes + 12 × 交換物品數 | `upstream/rathena/src/map/packets.hpp:2121`（`PACKETVER_MAIN_NUM >= 20250402` 多了 `refine_level.L`）、`clif.cpp:23350` |
| CZ_NPC_EXPANDED_BARTER_MARKET_PURCHASE | 0x0b57 | len.W，每列 itemId.L shopIndex.L amount.L | `clif_parse_barter_extended_buy` |
| 以物易物關窗 | 0x0b12、0x0b58 | 2 bytes | `clif_parse_barter_close`、`clif_parse_barter_extended_close` |
| ZC_PC_CASH_POINT_ITEMLIST | 0x0287 | len.W cashPoints.L kafraPoints.L，每列 price.L discountPrice.L type.B itemId.L（13 bytes） | `upstream/rathena/src/map/clif.cpp:17411` `clif_cashshop_show` |
| CZ_PC_BUY_CASH_POINT_ITEM | 0x0288 | len.W kafraPoints.L count.W，每列 amount.W itemId.L | `clif_parse_npccashshop_buy` |
| ZC_PC_CASH_POINT_UPDATE | 0x0289 | cashPoints.L kafraPoints.L error.W（12 bytes） | `upstream/rathena/src/map/clif.cpp:17459` `clif_cashshop_ack` |
| CZ_NPC_TRADE_QUIT | 0x09d4 | 2 bytes | `clif_parse_NPCShopClosed` |
| 擴充背包 | CZ 0x0b14、0x0b16、0x0b19（2 bytes）；ZC 0x0b15（result.B itemId.L，7 bytes）、0x0b17（result.B，3 bytes）、0x0b18（expansionSize.W，4 bytes） | | `upstream/rathena/src/map/clif.cpp:23017`、`23038`、`23121`；Hercules `packets_struct.h:3925`、`3934` |
| 最愛分頁 | CZ 0x0907（index.W favorite.B）；ZC 0x0908（index.W favorite.B） | 都是 5 bytes，favorite 0 = 在最愛裡 | `clif_parse_MoveItem`、`upstream/rathena/src/map/clif.cpp:19924` `clif_favorite_item` |
| ZC_ITEMLISTWIN_OPEN | 0x07e3 | type.L（6 bytes） | `upstream/rathena/src/map/clif.cpp:19822` |
| CZ_ITEMLISTWIN_RES | 0x07e4 | len.W type.L action.L，每列 index.W amount.W | `upstream/rathena/src/map/clif.cpp:19047` `clif_parse_ItemListWindowSelected` |

兩邊不一樣的地方：

- 擴充以物易物的每列長度，rathena 在 `PACKETVER_MAIN_NUM >= 20250402` 是 36 bytes（多一個 `refine_level`，`upstream/rathena/src/map/packets.hpp:2114`～`2131`）。
- Hercules `src/map/packets_struct.h:4741` 的同一個結構沒有這個欄位，每列 32 bytes。
- 我們的伺服器是 rathena，所以照 rathena。實測 `0x0b79` 644 bytes、12 項，名稱和交換物品都解析正確（見 §6）。

## 4. 和 roBrowser 不一樣的地方

| 項目 | roBrowser | ro_client |
| :-- | :-- | :-- |
| 數量上限 | NpcStore.js 不限制購買數量（`items[i].count` 不會參考 `qty`） | 最多加到庫存。rathena `src/map/npc.cpp:2837` 會拒絕超過庫存的購買，也另外限制每列最多 30000 |
| 擴充以物易物的 Zeny | 不檢查 | 合計 Zeny 超過持有量時不讓加入。rathena `npc_barter_purchase` 也會擋 |
| 道具清單的 type | 只在 type 0 時開窗，送出時一律填 0 | type 0、1、2 都開窗，送出時填伺服器給的 type。rathena `clif_parse_ItemListWindowSelected` 也接受 1、2（四大精靈分析）。type 1、2 沒有實測 |
| 訊息文字 | 用 msgstringtable | twRO 的 msgstringtable 中文是亂碼（Big5 被換成 U+FFFD），所以用自己的措辭，程式註解標出 msg id（例如 54、55、56、230、3554～3557、3561、3564） |
| 點數商店錯誤 | 依 error 對 msg id | msg id 同 roBrowser，訊息內容依 rathena `clif_cashshop_ack` 的註解 |
| 背包版面 | InventoryV0～V3 依版本切換 | 只有一種版面；「最愛」分頁和擴充按鈕直接放在現有的背包視窗 |

## 5. 怎麼測

單元測試：`ctest --test-dir build -C Release -R ro_shops_inv_test`。

實機測試要一個可以叫出這幾種商店的 NPC。rathena 預設的 `npc/re/merchants/` 有市場和以物易物，但不在 prontera。這次是在 container 裡暫時放 `/rathena/npc/custom/shops_inv_test.txt`：

- `si_market`：市場，賣 501、502、2301。
- `si_shop`：一般商店。
- `si_points`：點數商店，用 `#SIPOINTS` 當點數。
- 一個用 `bindatcmd` 綁的 `@sitest` 指令：
  - `@sitest market`、`@sitest shop`：打開市場、一般商店。
  - `@sitest barter`：`callshop "Gemstone_Bagger"`，一般以物易物。
  - `@sitest ext`：`callshop "barter_Pet_Groomer"`，擴充以物易物。
  - `@sitest points N`：先把點數設成 N，再打開點數商店。
  - `@sitest off`：解除這個指令。

用 `@loadnpc npc/custom/shops_inv_test.txt` 載入，測完 `@unloadnpcfile` 卸載並刪檔。沒有改 host 的 `server/conf/`，也沒有重啟伺服器。

`--ui-test` 的動作：

| 名稱 | 動作 |
| :-- | :-- |
| `store` | 1 −、2 +、3 +10（後面接列號）、4 購買／交換、5 關閉、6 結果「確定」 |
| `expand` | 1 確定、2 取消 |
| `materials` | 1 放入（後面接背包位置；不給就用第一個）、2 取回、3 確定、4 取消 |

範例（市場）：

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user tester4 --password tester \
  --no-prefs --trace --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 4000;say @zeny 100000;say @sitest market;wait 2500;click store 2 0;click store 3 1;click store 4;wait 2000;shot m.bmp;click store 6;quit"
```

道具清單用 `@useskill 2494 1 Tester4`（`GN_CHANGEMATERIAL`）叫出來。這個指令不需要先學技能。

## 6. 實測結果（2026-12-06，rathena 測試伺服器，帳號 tester4、角色 Tester4，prontera 160,191）

每一項都截圖確認過，截圖放在工作暫存資料夾，沒有進 repo。測試期間帳號暫時設成 `group_id` 99。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 市場：開窗 | `@zeny 100000`，`@sitest market` | 收到 `0x0b7a`（61 bytes = 4 + 3 × 19），列出紅色藥水 50 z（庫存 100）、赤色藥水 100 z（庫存 20）、棉襯衫 500 z（庫存 5） |
| 市場：購買 | 紅色藥水 +3、赤色藥水 +10、棉襯衫 +1 | 合計 1,650 z、重量 131 / 2,150。送 `0x09d6`（28 bytes，3 列），收到 `0x0b4e`（36 bytes）result 0。視窗改成「購買結果」，列出三項與金額；Zeny 100,000 → 98,350 |
| 市場：關窗 | 按「確定」 | 送 `0x09d8` |
| 以物易物 | `@item 717 500`，`@sitest barter` | 收到 `0x0b78`（97 bytes = 4 + 3 × 31），3 項，每項要 500 個礦石。藍色魔力礦石錦囊 +1，送 `0x0b0f`（18 bytes）。收到 `0x00ca`，聊天框「交換完成」，送 `0x0b12` 關窗 |
| 擴充以物易物 | `@item 512 4`、`@item 702 2`，`@sitest ext` | 收到 `0x0b79`（644 bytes），12 項，可以捲動（顯示「1-8 / 12」）。第一次按「關閉」送 `0x0b58`。再開一次，魔物飲料（蘋果 ×2、家畜血 ×1）+2，下方顯示「需要 蘋果 ×4、家畜血 ×2」。送 `0x0b57`（16 bytes），收到 `0x00ca`，送 `0x0b58` |
| 點數商店 | `@sitest points 50` | 收到 `0x0287`（51 bytes = 12 + 3 × 13），點數 50。紅色藥水 +2、赤色藥水 +1，送 `0x0288`（22 bytes）。收到 `0x0289`，點數 10，聊天框「購買完成」，視窗仍開著。按「關閉」送 `0x09d4` |
| 一般商店關窗 | `@sitest shop`（`callshop "si_shop", 1` 直接進購買畫面），按 Esc | 送 `0x09d4` |
| 市場用 Esc 關 | `@sitest market`，Esc | 送 `0x09d8` |
| 背包上限 | 登入 | 收到 `0x0b18`，底部顯示「5 / 100」與「擴充」 |
| 擴充：沒有道具 | 按「擴充」 | 聊天框「身上沒有擴充背包需要的道具」，沒有送封包 |
| 擴充：確定 | `@item 25793 2`，按「擴充」→ 確定 | 送 `0x0b14`，收到 `0x0b15` result 0（25793），跳出「上限會從 100 增加到 110」。確定後送 `0x0b16`，收到 `0x0b17` result 0、`0x0b18`，聊天框「背包擴充成功」，底部變成「6 / 110」 |
| 擴充：取消 | 再按「擴充」→ 取消 | 送 `0x0b14`，收到 `0x0b15`，取消送 `0x0b19` |
| 最愛分頁 | 把紅色藥水拖到「最愛」，再拖回「道具」 | 送 `0x0907`，收到 `0x0908`。分頁數字從「道具 4、最愛 0」變成「道具 3、最愛 1」，「最愛」頁裡是紅色藥水；拖回後恢復原狀 |
| 道具清單：送出 | `@useskill 2494 1 Tester4`，紅色藥水放 2 個，按「確定」 | 收到 `0x07e3` type 0，開「選擇材料」，背包列出 6 種物品。送 `0x07e4`（16 bytes，1 列）。紅色藥水 ×2 不是合法的組合，伺服器回「[技能 2494] 不能變換的組合」（rathena 的判定） |
| 道具清單：取消 | 再叫一次，按「取消」 | 送 `0x07e4`（12 bytes，action 0、空清單） |

測試中發現並修正的問題：

- 商店視窗原本固定 8 列高，只有 3 項時下方空一大塊。現在高度依項目數調整（最少 3 列）；超過 8 項時才加上捲動提示。
- 擴充以物易物不收 Zeny 時，下方仍顯示「合計 0 z」。現在只在有 Zeny 時顯示。

建置與測試：

- `cmake --build <worktree>/build --config Release`：沒有錯誤或警告。
- `ctest --test-dir <worktree>/build -C Release`：23 個測試全部通過。

測試前後 Tester4 的資料：

- 測試前用 mariadb-dump 備份 tester4（char_id 150003、account_id 2000003）的 33 張表：
  - `char`、`inventory`、`cart_inventory`、`skill`、`sc_data`、`hotkey`、`achievement`、`char_reg_*`。
  - `login`、`acc_reg_*`、`global_acc_reg_*`、`storage`。
  - `market`、`barter`。
  - 其餘和角色、帳號相關的表。
- 測試改到的資料：
  - `char`：Zeny 98,350、SP 6、`inventory_slots` 110。
  - `inventory`：6 列。
  - `acc_reg_num`：`#SIPOINTS` 10。
  - `market`：`si_market` 3 列。
  - `login`：`group_id` 99。
- 還原方式：
  - `char` 用備份的 INSERT 改成 REPLACE 寫回。
  - 刪掉 `inventory` 的 6 列和 `#SIPOINTS`。
  - 刪掉 `market` 裡 `name='si_market'` 的列。
  - `group_id` 改回 0。
- 重新 dump 後和備份比對：只剩 `login` 的 `logincount`、`lastlogin`、`web_auth_token` 不同，這三個欄位每次登入都會變。
- 還原後的值：class 0、Lv 1、Zeny 0、HP 42、SP 11、prontera 160,191、`inventory_slots` 100、背包 0 列、成就 14 列、`group_id` 0。
- 測試 NPC：
  - 卸載過程：先用 `@sitest off` 解除指令，再 `@unloadnpcfile npc/custom/shops_inv_test.txt`。map-server log 有 `NPC file 'npc/custom/shops_inv_test.txt' was unloaded.`。
  - 刪除：從 container 刪掉 `/rathena/npc/custom/shops_inv_test.txt`，`ls /rathena/npc/custom/` 已經找不到這個檔案。

## 7. 沒測到、沒做的

| 項目 | 說明 |
| :-- | :-- |
| 市場失敗結果 | `0x0b4e` result 不是 0 的情況（Zeny 不足、庫存不足）沒有實測。client 會先擋下 Zeny 和庫存不夠的購買 |
| 以物易物失敗代碼 | 只測到 12（交換完成）。11、13、14 的訊息照 Store.js `onBuyResult` 的對應寫，沒有實測 |
| 點數商店的 Kafra 點數 | `0x0288` 的 kafraPoints 一律送 0；roBrowser 也沒有輸入框。現金商店（`cashshop`，`#CASHPOINTS`）和用物品當點數的 `itemshop` 走同一組封包，沒有分別實測 |
| 擴充失敗 | `0x0b15`／`0x0b17` 的失敗結果（例如已到上限 `MAX_INVENTORY`）沒有實測 |
| 道具清單 type 1、2 | `SO_EL_ANALYSIS` 的四大精靈分析沒有實測，要 Sorcerer 職業與技能 |
| 道具清單成功變換 | 沒有準備 `GN_CHANGEMATERIAL` 的合法材料組合，只測到伺服器拒絕的情況 |
| 背包版面 | InventoryV0～V3 的版面切換沒有做 |

## 8. 完成的元件

對照 [ui-windows.md](ui-windows.md) §1 與 [coverage.md](../../development/ro-client-features/coverage.md) §3：

| 元件 | 狀態 | 位置 |
| :-- | :-- | :-- |
| NpcStore | 部分 → 已實作（市場、以物易物、擴充以物易物、點數商店） | `ro_client/src/windows/shops_inv_windows.cpp:253` |
| Inventory | 已實作（補上擴充背包、最愛分頁） | `ro_client/src/windows/inventory_window.hpp:19` |
| ItemSelection／ItemListWindowSelection | 已實作（補上 ZC_ITEMLISTWIN_OPEN） | `ro_client/src/windows/shops_inv_windows.cpp:375` |

coverage.md 更新的列：§4.1 收到的封包 11 列（#313、314、326、502、503、524、526、527、528、548、549），§4.2 送出的封包 13 列（#45、76、77、107～113、118、194、220），全部改成已實作；§2 統計同步更新。
