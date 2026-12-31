# 105 本機伺服器的免費服飾商店與商城

2026-12-08 為了讓測試帳號直接拿到 twRO 的服飾，在本機 rathena 加了兩種店：用 zeny 買、價格 0 的 NPC 商店，以及用點數買、每件 1 點的商城。兩邊放的是同一批服飾。

## 1. 放了哪些物品

twRO 真正的商城清單由 twRO 的伺服器送出，client 資料裡沒有。GRF 只有橫幅設定 `data/luafiles514/lua files/datainfo/tb_cashshop_banner.lub`；rathena 的 `upstream/rathena/db/item_cash.yml` 是空的，Hercules 的 `cashshop_db.conf` 只有範例。所以改放 twRO 物品表裡的所有服飾：`assets/twro/System/iteminfo_new.lub` 有名稱、而且 rathena `upstream/rathena/db/re/item_db_equip.yml` 的 `Locations` 是 `Costume_*` 的物品。

| 部位 | 件數 | NPC 商店 | 商城分頁 |
| --- | --- | --- | --- |
| 頭上 | 903 | 免費頭上1–5 | 新品（`NEW`） |
| 頭中 | 404 | 免費頭中1–3 | 熱門（`HOT`） |
| 頭下 | 513 | 免費頭下1–3 | 限時（`LIMITED`） |
| 披肩 | 246 | 免費披肩1–2 | 永久（`PERMANENT`） |
| 多個部位 | 115 | 免費多部位 | 其他（`OTHER`） |
| 合計 | 2181 | 14 個 | 5 個分頁 |

商城分頁名稱是 client 原本的名稱（`ro_client/src/windows/cash_shop_window.cpp` `tab_names`），跟內容的部位沒有關係。

## 2. NPC 商店（zeny，價格 0）

`server/npc/ro_client_test.txt` 最後 14 行，在 prontera 140–158、181–184。Docker 的 rAthena、在 repo 裡執行的 ro_server，還有裝進 `dist/server/` 的 ro_server 都有。

- **`dist/server/`**：安裝程式把這 14 行寫成 `data/import/npc/costume_shops_tw.txt`。不想要就刪掉那個檔再重開伺服器，但下次重裝會再出現。
- **伺服器開著時補回來**：GM 帳號下 `@loadnpc <repo 的完整路徑>/server/npc/ro_client_test.txt`。重開伺服器後要再下一次。2026-12-31 在 ro_server 試過，商店馬上出現。

- **為什麼用 zeny 商店**：商城和 `cashshop` 類 NPC 都不收價格 0。商城讀檔時會擋（`upstream/rathena/src/map/cashshop.cpp` 「Price has to be greater than zero」），`cashshop` NPC 購買時會擋（`upstream/rathena/src/map/npc.cpp` `npc_cashshop_buylist` 的 `value <= 0`）。一般 zeny 商店只算 `value * amount`（`npc_buylist`），0 就是免費。
- **`no`**：精靈圖後面寫 `,no,`，關掉購買折扣。不關的話 `pc_modifybuyvalue` 會把 0 拉到 `min_shop_buy`（1 zeny，`upstream/rathena/conf/battle/items.conf:134`）。rathena 自己的 `upstream/rathena/npc/re/merchants/3rd_trader.txt` 也這樣寫。
- **一行最多 190 件**：`npc_parsesrcfile` 只保留 `w4` 的 2047 bytes（`upstream/rathena/src/map/npc.cpp` 的 `char w4[2048]`）。第一版把 903 件放在同一行，載入時印出「w4 truncated, too much data (7391)」，接著 map-server segmentation fault。分成每行最多 190 件後，最長一行 1724 bytes。
- **名稱不超過 23 bytes**：NPC 名稱上限是 `NAME_LENGTH` 24。第一版「免費服飾（頭上1）#ro_cs1」超過上限，中文字被切在中間，控制介面回報的 JSON 不是合法 UTF-8。
- **載入**：GM 帳號下 `@unloadnpcfile npc/custom/ro_client_test.txt` 再 `@loadnpc npc/custom/ro_client_test.txt`，不用重啟。每件物品會印一行「being sold for FREE」（2181 行），有賣價的再多一行折扣價低於賣價的警告；不影響使用。

**那次當機**：map-server 停掉後，整個 rathena 容器結束，只剩資料庫。修好檔案後用 `docker compose -f server/docker-compose.yml start rathena` 重新啟動原本的容器（沒有重建）。啟動紀錄裡 2181 件都載入，沒有截斷，最後是「Map Server is now online.」。當機時在線的 `skilltest1` 由 rathena 自動存檔。

## 3. 商城（點數，每件 1 點）

`server/db/import/item_cash.yml`，格式照 `upstream/rathena/db/import-tmpl/item_cash.yml`。

- **放進容器**：`db/` 是建映像時複製進去的，沒有掛載（`server/rathena.Dockerfile`）。所以用 `docker compose -f server/docker-compose.yml cp server/db/import/item_cash.yml rathena:/rathena/db/import/item_cash.yml` 複製，再用 GM 帳號下 `@reloadcashdb`。原本的空白檔留在 `/rathena/db/import/item_cash.yml.orig`。容器停止再啟動檔案還在；**重建容器（`up -d` 遇到設定變動、`down`、`build`）就會不見，要再複製一次**。
- **只能用點數**：購買時扣的是商城點數，可以搭配 Kafra 點數，不能用 zeny（`upstream/rathena/src/map/cashshop.cpp` `cashshop_buylist`）。要用 zeny 買請到第 2 節的 NPC 商店。
- **開啟**：聊天框輸入 `/cashshop`（`ro_client/src/windows/shop_enchant_windows.cpp`）。物品清單每次登入只要一次（`ro_client/src/windows/shop_enchant_data.cpp` `cash_open` 的 `list_asked`），所以商城更新前就登入的 client 要重新登入才看得到。

## 4. 給玩家帳號的資料

為了測試，直接寫進一個玩家帳號的資料庫；寫的時候該帳號的角色都離線：

| 帳號／角色 | 欄位 | 值 |
| --- | --- | --- |
| 玩家帳號 | `acc_reg_num` `#CASHPOINTS`（`upstream/rathena/src/map/pc.hpp:51` `CASHPOINT_VAR`） | 2,147,483,647 |
| 同上 | `acc_reg_num` `#BANKVAULT`（`pc.hpp:53` `BANK_VAULT_VAR`），按 Ctrl+B 的銀行 | 2,147,483,647 |
| 該帳號的樞機主教角色 | `char.zeny` | 2,147,483,647 |
| 同上 | `inventory` | 19 件服飾與附魔，見下 |

zeny、銀行、點數的上限都是 `INT_MAX`（`upstream/rathena/src/common/mmo.hpp:82-85`），所以原本想放的 100 億放不進去，改成兩處都放到上限。

放進包包的物品（附魔先放 `card3`，再放 `card2`）：
- 使用者截圖裡的裝扮：
  - 19718 (服飾)哥德式髮圈
  - 400684 跳鼠耳朵頭帶（310191、310322）
  - 420360 鈴鐺貓咪假髮（311435）
  - 410277 超大布偶貓（29514、300385）
  - 31934 魅力眨眼(粉)（29514、300385）
  - 480429 貓咪甜甜圈（310188、311354）
  - 19437 花園髮圈（310705）
- 巴哈姆特文章（`https://home.gamer.com.tw/artwork.php?sn=6138827`）裡多出來的：420340 (服飾)快閃餐車。
- 「星星月亮太陽」，不確定是哪件，候選全放：
  - 19507、410338、19538、19289、19777、410170、420162、18742
  - 附魔 311313–311315
  - 18742 在外觀表裡沒有圖，畫不出來。

## 5. 驗證

- **NPC 商店**：`skilltest1` 點免費頭上1 → 購買，清單價格都是 0 z。買 (服飾)巴基利羽翼髮箍（5909）一件，聊天框顯示「購買完成」，資料庫裡物品進了背包、zeny 沒變。測完刪掉物品、角色移回 prt_fild05 200,198。
- **商城**：`@reloadcashdb` 後 log 是「Done reading '5' entries in 'db/import/item_cash.yml'」，沒有警告。`/cashshop` 打開後新品分頁有 101 頁，每件「1 點」。沒有實際購買，因為 `skilltest1` 沒有點數。

- **ro_server（2026-12-31）**：用安裝程式裝到測試資料夾，14 個商店都在。用真的 client 在「免費頭上1」買 (服飾)天使面紗（5915）一件，清單 190 件都是 0 z，物品進了背包，Zeny 沒變。


**商店不見過一次（2026-12-27～31）**：12-25 整理 `dist/` 時，安裝程式把整個 `ro_client_test.txt` 當成測試用的東西略過。12-26 手動補進 `dist/server/`，但安裝程式每次都整個換掉 `data/import/npc/`，12-27 重裝伺服器就把補的檔案清掉了，之後每次重裝都一樣，也沒有任何提示。現在商店由安裝程式負責，自己加的檔案會留著，`tools/testing/test_install_server.py`（ctest `ro_install_server_selftest`）會檢查這兩件事。

## 6. ro_server 的商城

第 3 節的清單只放進 rAthena，所以 ro_server 的商城原本是空的。2026-12-20 補上 `ro_server/data/import/db/item_cash.yml`，共 2304 件，每件 1 點。改完要重啟伺服器，玩家重新登入後才會拿到新的清單。

| 分頁 | 件數 | 內容 |
| --- | --- | --- |
| 新品、熱門、限時、永久、其他 | 2181 | 跟第 3 節相同的服飾 |
| 租借 | 35 | 限時武器、頭飾、戒指的箱子，還有坐騎用韁繩箱子 |
| 卷軸 | 28 | 天使之賜福、加速術、隕石術、洞穴瞬間移動等 |
| 消耗品 | 60 | 經驗值倍增書、掉寶率倍增糖、原地復活之證、料理、藥水、精煉材料等 |
| 特賣 | 0 | ro_server 沒有做特賣 |

- **怎麼選的**：後三類主要參考 rAthena 的 Kafra 商城 NPC（`upstream/rathena/npc/merchants/cash_trader.txt`、`upstream/rathena/npc/re/merchants/cashmall.txt`），再加上同類的道具。只放 twRO 物品表有的；抽獎類的箱子也確認過，可能開出的東西 twRO 都有。
- **坐騎**：在「租借」分頁買「坐騎用韁繩箱子」（16682），打開會拿到沒有期限的「坐騎用韁繩」（12622）。點兩下韁繩就騎上去，再點兩下下來，韁繩不會消耗。騎著時移動速度加快 25%（走路間隔從 150 變 112，數字越小越快；設定是 `rental_mount_speed_boost`），實測走 14 格從 1.95 秒變 1.45 秒。已經騎著職業坐騎（大嘴鳥、龍、狼、魔導機甲）時不能用。2026-12-20 用真的 client 測過初心者和 4256 兩個職業。
- **自己增減**：在檔案裡照 `- Item: 英文代號`、`Price: 點數` 的格式改，價格最低 1。每一行後面的註解是道具編號（公開的版本沒有附中文名稱）。代號寫錯時，啟動畫面會出現 `cash shop:` 開頭的訊息。
- **點數**：存在資料庫 `account_var` 的 `#CASHPOINTS`。ro_server 還沒有加點數的 GM 指令（rAthena 的 `@cash`），新帳號是 0 點。
- **驗證**：用測試伺服器和真的 client，從新品、租借、卷軸、消耗品各買一件，東西都進背包，扣了 4 點。35 個租借箱由整合測試逐一打開（`M5Tests.EveryRentalBoxOfTheCashShopOpens`）。其他商品沒有逐一使用。

## 7. 還沒做

- NPC 商店買裝備時，數量框預設 30000（價格 0 時上限算成 30000），要自己改成 1。裝備伺服器本來就只給 1 件（`npc_buylist`）。
- `server/db/import/item_cash.yml` 沒有掛進容器，重建容器就要重新複製。要固定下來，得在 `server/docker-compose.yml` 加一行掛載，再重建 rathena 容器。
