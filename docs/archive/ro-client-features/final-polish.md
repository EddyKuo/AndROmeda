# 最後收尾：繪製順序、寵物表演與三個只登記長度的封包（final-polish）

這一輪把 [coverage.md](../../development/ro-client-features/coverage.md) 最後五個「部分」補完，順便修兩個繪製順序的問題：

1. 地名橫幅蓋在視窗上面
2. 背包視窗的預設位置和小地圖重疊，而且被小地圖蓋住
3. 寵物表演：CZ_PET_ACT 的 7 個觸發點，以及 ZC_PET_ACT data ≥ 5000 的寵物台詞
4. HC_CHARLIST_NOTIFY 0x09a0、ZC_AID 0x0283、ZC_NOTIFY_TIME 0x007f

協定版本以 PACKETVER 20260219 Main 為準（`docs/project/version-matrix.md`）。

## 1. 地名橫幅放到視窗底下

**roBrowser 的做法**

- `upstream/roBrowserLegacy/src/UI/GUIComponent.js:97`：每個元件建立時 `zIndex = '50'`。
- `upstream/roBrowserLegacy/src/UI/Components/MapName/MapName.js`：`mouseMode = CROSS`，沒有改 z-index。
- `upstream/roBrowserLegacy/src/Engine/MapEngine.js:703`：進地圖時先 `MapName.append()`，之後才 append ChatBox、BasicInfo、Inventory 等元件。z-index 一樣時，DOM 裡後加入的元件畫在上面。
- `GUIComponent.js:278` 起的 `focus()`：視窗被點到或打開時，z-index 會調到比其他元件都高。

所以橫幅一定在視窗底下。

**這裡的改法**

- 橫幅原本在 `PartialsWindows::draw` 的最後才畫，等於壓在所有視窗上面。現在移到新的 `PartialsWindows::draw_under`（`ro_client/src/windows/partials_windows.cpp:573`），由 `GameWindows::draw_under`（`ro_client/src/ui/game_windows.cpp:423`）呼叫。`main.cpp` 在畫完基本資訊、聊天框、快捷列之後，畫狀態、技能、背包這些視窗之前，呼叫這個函式。
- 公告列、獲得物品提示和拉霸機仍然畫在最上層，沒有動。

## 2. 小地圖與背包

**roBrowser 的做法**

- `upstream/roBrowserLegacy/src/UI/Components/MiniMap/MiniMapV2/MiniMapV2.css`：小地圖在右上角（`top: 16px; right: 16px`）。
- `upstream/roBrowserLegacy/src/UI/Components/MiniMap/MiniMapCommon.js:56`：`needFocus = false`，永遠不會被提到最上層；而且 `MapEngine.js:701` 最先 append 它，所以其他視窗都蓋在它上面。
- `upstream/roBrowserLegacy/src/UI/Components/Inventory/InventoryCommon.js:122`：背包預設 `x: 0`，`y` 在 InventoryV1 以後是 172（V0 是 120）。20260219 用的是 InventoryV3（`Inventory.js` 的 `20181219: InventoryV3`）。

**這裡的改法**

- 小地圖原本在背包、裝備、商店之後才畫，背包又預設在右上角（`width - 寬 - 8, 8`），剛好整個被小地圖蓋住。現在小地圖那一段移到所有視窗之前（`ro_client/src/app/main.cpp:9804`），也就是比基本資訊更早畫。
- 背包第一次出現時放在 `x 0, y 172`（`main.cpp:9880`），超出畫面時往上夾。有偏好設定檔的位置時，照舊用設定檔的位置。

## 3. 寵物表演

### 3.1 送出 CZ_PET_ACT 的 7 個地方

roBrowser 有 7 個 `new PACKET.CZ.PET_ACT()`。條件都是「自己的寵物親密度 > 900」：

| # | roBrowser 位置 | 時機 | 送的值 | 冷卻 | ro_client |
| --: | :-- | :-- | :-- | :-- | :-- |
| 1 | `Engine/MapEngine/Pet.js:139` | 餵食成功（ZC_FEED_PET） | 表情 × 10 + 2 | 無 | `social_data.cpp`（上一輪做好） |
| 2 | `Engine/MapEngine/Pet.js:144` | 餵食成功 | 台詞號碼（PM_FEEDING） | 無 | `social_data.cpp`（上一輪做好） |
| 3 | `Engine/MapEngine/Entity.js:900` | 自己普攻（ZC_NOTIFY_ACT 類型 0、4、8、9、10、11、13） | PM_HUNTING | 10 秒；擲 0～9，小於 3 才說 | `pet_talk.cpp` |
| 4 | `Engine/MapEngine/Entity.js:1627` | 自己用攻擊技能（ZC_NOTIFY_SKILL），不在死亡或坐下狀態 | PM_HUNTING | 同上 | `pet_talk.cpp` |
| 5 | `Engine/MapEngine/Main.js:273` | HP 更新後 HP ≤ 最大 HP 的 25 % | PM_DANGER | 10 秒 | `pet_talk.cpp` |
| 6 | `Engine/MapEngine/Main.js:286` | HP 更新後 HP ≤ 1 | PM_DEAD | 不檢查，但會更新冷卻時間 | `pet_talk.cpp` |
| 7 | `Engine/MapEngine/Main.js:347` | 收到 base level（CLEVEL） | PM_LEVELUP | 不檢查，但會更新冷卻時間 | `pet_talk.cpp` |

- 台詞號碼照 `DB/Pets/PetDatabase.js` getPetTalkNumber：`寵物 job` 接兩位數的飢餓等級，再接一位數的動作。例如波利（1002）、飢餓等級 3、打獵（1），號碼是 1002031。
- 動作代號照 `DB/Pets/PetMessageConst.js`（FEEDING 0、HUNTING 1、DANGER 2、DEAD 3、NORMAL 4、PERFORMANCE_S 5、LEVELUP 6、PERFORMANCE1～3 為 7～9、CONNECT 10）。
- 飢餓等級用 `Session.pet.oldHungry`，也就是上一次的飽食度：收到 ZC_PROPERTY_PET 時是 `hungry || nFullness`（`Pet.js:102`），收到 ZC_CHANGESTATE_PET type 2 時是舊的 `hungry`（`Pet.js:235`）。`PetTalk` 自己記這兩個值。等級的換算沿用 `social::pet_hunger_state`（getPetHungryState）。
- rathena 收到後原樣廣播 ZC_PET_ACT（`upstream/rathena/src/map/clif.cpp:14760` clif_parse_SendEmotion → `clif.cpp:8358` clif_pet_emotion），不做檢查。
- 餵食那兩處沒有改；`social_data.cpp` 的餵食台詞用的是目前的飽食度，不是 oldHungry（和 roBrowser 不同，沒改，記在 §6）。

### 3.2 寵物台詞（ZC_PET_ACT data ≥ 5000）

- roBrowser `Engine/MapEngine/Pet.js:284` onPetAction：data < 5000 是表情；否則呼叫 `DB.getPetTalk(data)`，有台詞就走 petTalk（`Pet.js:155`）：聊天框加一行 `名字 : 台詞`（PUBLIC），同時 `entity.dialog.set(台詞)` 顯示在寵物頭上。名字取 `entity.display.name`，沒有就用 `Session.pet.name`，都沒有就先不顯示。
- 台詞檔：`DB/Bootstrap/DBLoadPlan.js:447` 讀 `data/pettalktable.xml`，取根節點 `monster_talk_table`。twRO 的 `assets/twro/data.grf` 裡有這個檔（586,840 bytes，`<?xml version="1.0" encoding="BIG5" ?>`），結構是 `<魔物>` / `<飢餓>` / `<動作>台詞</動作>`。
- getPetTalk（`DB/Pets/PetDatabase.js:174`）：把 data 轉成十進位字串，前 4 碼是魔物 ID，接著 2 碼是飢餓等級，再 1 碼是動作；飢餓 ≥ 5 或動作 ≥ 11 就不說話。魔物 ID 要在 1000～3999 之間，名稱取 `MonsterTable[ID]`（找不到用 1001）轉小寫。飢餓標籤：hungry、bit_hungry、noting、full、so_full；動作標籤：feeding、hunting、danger、dead、stand、connect、levelup、perfor_1～3、perfor_s。同一格有好幾句時隨機挑一句。
- ro_client：
  - `pet_talk::TalkTable`（`ro_client/src/windows/pet_talk.hpp:52`）讀這個 XML。先用 code page 950 轉成 UTF-8，再把 `&#9829;` 這類字元參照轉回字元（twRO 檔裡有 110 個）。
  - 魔物名稱用 appearance_db.json `actors` 表的 sprite 檔名（例如 1002 → `poring`），新增 `ro::AppearanceDb::actor_sprite`。推論：MonsterTable.js 也是 jobname 的 sprite 名稱，所以兩邊一致。
  - 第一次上線的那一格畫面讀檔，`--trace` 會印出 `pettalktable.xml: 122 monsters`。twRO 檔裡有 123 組，`teddy_bear` 出現兩次，這裡合併成一組。推論：roBrowser 的 xml2json 遇到重複元素會變成陣列，getPetTalk 就查不到，所以 roBrowser 的泰迪熊不會說話。
  - 顯示：`main.cpp` 把台詞加到聊天框（白色，PUBLIC_CHAT 過濾），也放進頭頂對話（`speech`，5 秒），和玩家公開聊天用同一套。名字取單位名稱，沒有就用自己寵物的名字，兩者都沒有就跳過。
- rathena 進地圖時會送一個 `(寵物 class − 100) × 100 + 50 + 飢餓值` 的 ZC_PET_ACT（`upstream/rathena/src/map/clif.cpp:10939`），例如波利是 90253。拆開後魔物 ID 是 9025，不在 1000～3999 之間，roBrowser 和這裡都不顯示。

## 4. 三個只登記長度的封包

### 4.1 HC_CHARLIST_NOTIFY 0x09a0

- roBrowser `src/Engine/CharEngine.js:803` onCharListNotify：送 `max(TotalCnt, 1)` 次 CH_CHARLIST_REQ 0x09a1。回來的 HC.ACCEPT_ENTER_NEO_UNION_LIST 由 onCharacterListChunk（`CharEngine.js:156`）逐筆 `CharSelect.addCharacter`，依欄位號（`_slots[CharNum]`）放進去（`UI/Components/CharSelect/CharSelectCommon.js:540`）。
- rathena：`chclif_mmo_char_send` 依序送 HC_ACCEPT_ENTER2、HC_ACCEPT_ENTER、HC_CHARLIST_NOTIFY（`upstream/rathena/src/char/char_clif.cpp:478`）。頁數是 `max(char_slots / 3, 1)`（`char_clif.cpp:393`）。每收到一次 CH_CHARLIST_REQ，就回一個 HC_ACK_CHARINFO_PER_PAGE（`char_clif.cpp:893` → `chclif_mmo_send099d`），在這個 PACKETVER 是 0x0b72（`upstream/rathena/src/common/packets.hpp:619`）。剛好 3 個角色時會多送一個空的。開了 PIN 碼時，CH_CHARLIST_REQ 也在免檢查清單裡（`char_clif.cpp:1670`）。
- ro_core：`CharSession` 在進選角流程（`ro_core/src/char_select.cpp:271`）和之後的 `poll()`（`char_select.cpp:401`）收到 0x09a0 就送請求；收到 0x0b72 時用 `apply_page` 依欄位號合併。新檔 `ro_core/src/char_list_pages.cpp` 放 `decode_charlist_notify`，以及把 0x0b72 包成 HC_ACCEPT_ENTER 格式、沿用既有解碼的 `charinfo_page_as_list`。`add_known_lengths` 補上 0x0b72（-1）和 0x09a1（2）。

### 4.2 ZC_AID 0x0283

- roBrowser `src/Engine/MapEngine.js:545` onReceiveAccountID：`Session.AID = pkt.AID; Session.Entity.GID = pkt.AID`。
- rathena 在 clif_parse_WantToConnection 送（`upstream/rathena/src/map/clif.cpp:10735`）。
- ro_client：`main.cpp:1952` 把 AID 寫回 `ticket_.login.account_id`。`self()` 就是讀這個值，等於 roBrowser 的 Session.AID。`--trace` 印 `aid N`。

### 4.3 ZC_NOTIFY_TIME 0x007f

- roBrowser `src/Engine/MapEngine.js:459` onPong：`Session.serverTick = pkt.time + ping / 2`。`src/Renderer/Renderer.js:398` 每格畫面依經過時間往前推；`src/Renderer/Entity/EntityWalk.js:89` computeWalkStartTick 用 `serverTick − moveStartTime` 算出單位已經走了多久，讓走路從中途開始。
  - 玩家、偽裝、寵物、生命體、傭兵最多快轉整段路，其他單位最多快轉一步（`EntityWalk.js:238`）。
  - 差距超過整段路程的 4 倍就當作時鐘沒對齊，不快轉。
- roBrowser 的 ping 值：`SP.pongTime = 0; SP.value = SP.pongTime - SP.pingTime`（`MapEngine.js:463`），算出來不是來回時間。推論：原意是來回時間，這裡改用「送出 CZ_REQUEST_TIME 到收到回覆」的時間。
- ro_client：
  - `ServerClock`（`ro_client/src/net/server_clock.hpp:10`）記錄伺服器時間；`main.cpp:1958` 收到封包時更新，送 CZ_REQUEST_TIME 時記下送出時間。
  - `walk_skip_ms`（`server_clock.hpp:32`）照 computeWalkStartTick 計算。
  - `skip_walk`（`main.cpp:3919`）在 ZC_NOTIFY_PLAYERMOVE（自己）和走路中的單位進入畫面（ZC_NOTIFY_MOVEENTRY）之後，用 `Character::update` 把路走掉那段時間。單位類型 0、7、8、9 算玩家類（推論：7、8、9 是 rathena 的 BL_PET、BL_HOM、BL_MER）。
  - `--trace` 印 `server time T ping P`。

## 5. 檔案

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/pet_talk.hpp/.cpp` | `pet_talk::talk_number`、`split`、標籤名稱、`TalkTable`（讀 XML），`PetTalk`（5 個觸發點、oldHungry、ZC_PET_ACT 台詞） |
| `ro_client/src/net/server_clock.hpp/.cpp` | `ServerClock`、`walk_skip_ms` |
| `ro_core/src/char_list_pages.cpp` | `decode_charlist_notify`、`charinfo_page_as_list` |
| `ro_client/tests/final_polish_test.cpp` | 單元測試 `ro_final_polish_test` |
| `ro_core/src/char_select.cpp`、`include/ro/char_select.hpp` | 0x09a0、0x0b72 的處理和 `apply_page` |
| `ro_core/src/protocol.cpp` | 0x0b72、0x09a1 的長度 |
| `ro_core/src/appearance.cpp`、`include/ro/appearance.hpp` | `AppearanceDb::actor_sprite` |
| `ro_client/src/windows/partials_windows.hpp/.cpp`、`game_windows.cpp` | 橫幅移到 `draw_under` |
| `ro_client/src/app/main.cpp` | 接點：`Online` 多 `PetTalk pet_talk`、`ServerClock server_clock`；ZC_AID、ZC_NOTIFY_TIME 兩個 case；`skip_walk`；寵物台詞進聊天框和頭頂；每格設定 `pet_talk`（第一次讀 XML）；小地圖那一段移到視窗前面；背包預設位置 |

沒有新增命令列選項。

## 6. 測試

### 6.1 單元測試

`ro_final_polish_test` 測這些項目：

- 台詞號碼和拆解
- XML 讀取：字元參照、`&amp;`、重複的魔物合併
- 普攻：別人打的不算、擲到 5 不說、坐下不算攻擊、10 秒冷卻
- 技能攻擊，以及死亡或坐下時不說
- HP 50 % 不說、25 % 危險、HP 1 不等冷卻、升級
- 親密度 900 時全部不說
- ZC_PET_ACT 的台詞和找不到的情況、MonsterTable 找不到時改用 1001
- 伺服器時間、走路快轉的四種情況
- 0x0b72 轉成角色清單、空頁、CH_CHARLIST_REQ 編碼

`ctest` 26 項全部通過。

### 6.2 實機（rathena 測試伺服器，Tester4，prontera 160,191）

```
ro_client.exe --mute --no-bgm --online --user tester4 --password tester --no-prefs --trace \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "…"
```

截圖都在暫存資料夾 `<tmp>/final-polish/`，沒有進 repo。

| 項目 | 步驟 | 結果 |
| :-- | :-- | :-- |
| 地名橫幅 | 一登入就截圖；另一次先 `open graphics` 再截圖 | `03_banner_alone`：「普隆德拉」橫幅單獨出現。`01b_banner`：畫面設定視窗蓋住橫幅，透過半透明的視窗底色看得到底下的字 |
| 背包與小地圖 | `--inventory` 登入；`drag 100 180 1150 30` 把背包拖到右上角 | `01b_banner`：背包在左側 (0, 172)，基本資訊選單下面，和小地圖分開。`02_inventory_minimap`：背包拖到右上角後蓋在小地圖上面 |
| HC_CHARLIST_NOTIFY | 登入 | trace 依序是 `<- 0x09a0`、`-> 0x09a1` × 5（char_slots 15 ÷ 3）、`<- 0x0b72 (179)` × 5，每次 `char: page of 1 character(s)`，選角畫面還是只有 Tester4 一個角色 |
| ZC_AID | 登入地圖 | `aid 2000003` |
| ZC_NOTIFY_TIME | 每 10 秒 | `server time 116600998 ping 3` 之類（登入當下那次是 109～115 ms，因為和讀地圖重疊） |
| 寵物準備 | GM 99；`@makeegg 1002`、`@hatch`、選蛋、`@petfriendly 1000`、`@pethungry 80` | 孵出波利，親密度 1000 |
| 瀕死（Main.js:273） | `@heal -35`（42 → 7） | `-> 0x01a9` `pet talk -> 1002042 (danger)`，`<- 0x01aa`，`pet talk <- 1002042 救人喔!我們被怪物包圍了...`。`04_danger`：寵物頭上和聊天框都出現「Poring : 救人喔!…」 |
| 升級（Main.js:347） | `@blvl 1` | `pet talk -> 1002046 (levelup)`、`<- 1002046 發光之路是如此艱辛...我會陪你撐下去的!` |
| 死亡（Main.js:286） | `@heal -46`（HP 剩 1） | `pet talk: hp 1/47 (loyal)`，接著送 `1002032 (danger)` 和 `1002033 (dead)`，台詞「主人你趴在地上是要挖地瓜給我吃嗎?…」。`06_dead` 頭上有這句 |
| 打獵（Entity.js:900） | `@warp prt_fild08 170 375`，`--auto-attack` 打波利約 50 秒 | 送了 3 次 `1002031 (hunting)`，間隔都超過 10 秒，例如「主人衝!衝!衝!努力升級去嚕!」、「女神之吻!聖母之祈福!通通給我上呀!」 |

測試前 dump 了 `char`、`inventory`、`cart_inventory`、`skill`、`hotkey`、`sc_data`、`pet`、`memo`、`char_reg_num`、`char_reg_str`、`quest`、`achievement`、`friends`、`skillcooldown`、`bonus_script`、`mail`、`guild_member`、`elemental`、`homunculus`、`mercenary`、`storage`、`acc_reg_num`、`acc_reg_str`、`login`。測完的處理：

- `char` 整列改回測試前的值（等級、經驗、HP、SP、位置、pet_id 等）
- 刪掉寵物蛋（inventory id 184）、寵物（pet_id 8）、`PC_DIE_COUNTER`、成就 230201
- `login.group_id` 改回 0

再 dump 一次逐表比對，和測試前完全一樣（14 筆成就都在）。AUTO_INCREMENT 計數沒有調回去。

## 7. 沒測到的

- 技能攻擊觸發（Entity.js:1627）：Tester4 是初心者，沒有攻擊技能；只做了單元測試。
- `@die` 不會觸發死亡台詞：這台 rathena 在 `@die` 後送來的 SP_HP 是 23，不是 0，roBrowser 收到同樣的值也不會觸發（HP ≤ 1 才觸發）。實機改用 `@heal -46` 把 HP 降到 1。
- 角色超過一頁（多於 3 個角色）時的分頁：Tester4 只有一個角色，5 頁回來的都是同一個角色，合併後還是一個。
- 走路快轉：本機伺服器延遲只有幾毫秒，看不出差別；只做了單元測試，trace 沒有另外印。

## 8. 和 roBrowser 不同的地方

- 餵食台詞（上一輪的 `social_data.cpp`）用目前的飽食度，roBrowser 用 oldHungry。
- 泰迪熊重複的兩組台詞合併（§3.2），roBrowser 推論是查不到。
- ping 用真正的來回時間（§4.3）。
