# 隊伍、公會、右鍵選單與其他社交功能（social）

分支 `feature/ro-client-social`。這一輪做的是 `docs/development/ro-client-features/coverage.md` §8 的第 2 項（隊伍）、第 3 項（公會）、第 7 項（零散項目，不含卸下手推車）和第 8 項的 ContextMenu、ChatRoomCreate、PartyMemberExternal。對照 roBrowserLegacy，協定版本是 PACKETVER 20260219 Main。封包格式查的是 rathena `src/map/packets.hpp`、`clif.cpp` 和 Hercules `src/map/packets_struct.h`；送出封包的 opcode 用編譯過的封包表（`upstream/rathena/src/map/clif_packetdb.hpp` 加 `clif_shuffle.hpp`，後面的定義蓋掉前面的）確認。視窗外觀用本專案自己的 `ui::Panel`，沒有用官方介面圖。

## 1. 做了什麼

### 1.1 隊伍（roBrowserLegacy `src/Engine/MapEngine/Group.js`、`src/UI/Components/PartyFriends/`）

| 項目 | 封包 | 做法 |
| :-- | :-- | :-- |
| 隊伍設定 | CZ_GROUPINFO_CHANGE_V2 `0x07d7`（8 bytes：exp.L、pickup.B、division.B，`clif_parse_PartyChangeOption`） | 隊伍視窗按右鍵 →「隊伍設定」，或打 `/partysetting`。視窗分三組：經驗值分配（msg 292，287 各自取得／288 均等分配）、道具蒐集（293，289／290）、物品分配（738，739／740），選中的按鈕前面加「●」。只有隊長能改，其他人看到的是灰色按鈕 |
| 設定結果 | ZC_REQ_GROUPINFO_CHANGE_V2 `0x07d8`（8 bytes，`clif_party_option`） | 照 `Group.js` onPartyOption 在聊天框印三行「隊伍設定 - 項目 : 值」（msg 291 加上面的字串） |
| 拒絕邀請設定 | ZC_PARTY_CONFIG `0x02c9`（3 bytes：denyPartyInvites.B） | 登入時 rathena 會送。印 msg 1325（拒絕）或 1326（接受） |
| 成員死亡 | ZC_GROUP_ISALIVE `0x0ab2`（7 bytes：AID.L、isDead.B，`clif_party_dead`） | 隊伍視窗和浮動框在成員那一列標紅字「死亡」，血條變灰。rathena 在死亡（`pc.cpp:9880`）和復活（`pc.cpp:13114`）時都會送 |
| 隊長轉移 | CZ_CHANGE_GROUP_MASTER `0x07da`（6 bytes：AID.L，`clif_parse_PartyChangeLeader`） | 隊長在成員列按右鍵 → msg 1532「隊伍長委任」，跳出確認框，按「確定」才送 |
| 建立／邀請（PartyHelper） | CZ_MAKE_GROUP2（沿用 `ro_core` 的 `encode_party_create`）、`/invite` | 沒有隊伍時，在隊伍視窗按右鍵 →「組隊」（msg 2054），輸入隊名（2057）、選道具規則後送出。隊長多一項「邀請加入隊伍」（2056），輸入角色名稱（2058） |
| 浮動框（PartyMemberExternal） | — | 成員列右鍵 → msg 3101「新增小隊伍視窗」，左側跳出 190×58 的小框：隊長星號、名字、等級和職業、地圖、血條、死亡狀態。可以拖動，按 x 或右鍵選 3102「刪除小隊伍視窗」關掉。成員離開隊伍時自動關掉 |
| 成員右鍵選單 | — | `PartyFriendsCommon.js` 的項目：寄信（98）、自己的那列有退出隊伍（2055，先問 msg 357）、別人的那列有 1:1 聊天（360），隊長另有踢人（97）和轉移隊長（1532），上線成員可以加或拿掉浮動框 |

### 1.2 公會（`src/Engine/MapEngine/Guild.js`）

| 項目 | 封包 | 做法 |
| :-- | :-- | :-- |
| 權限查詢 | CZ_REQ_GUILD_MENUINTERFACE `0x014d`（2 bytes）、ZC_ACK_GUILD_MENUINTERFACE `0x014e`（6 bytes：menuFlag.L） | 加入公會（或換公會）後自動查一次，跟 `Guild.requestAccessIfUnknown` 一樣。rathena 回會長 `0xd7`、一般成員 `0x57`（`clif_guild_masterormember`） |
| 邀請入會 | CZ_REQ_JOIN_GUILD `0x0168`（14 bytes：對方 AID、自己 AID、自己 CID） | 角色右鍵選單的 msg 382「邀請(%s)(先生／小姐)加入公會」。條件和 `EntityControl.js` 一樣：自己有公會、權限 `& 0x01`、對方沒有公會 |
| 成員位置 | ZC_NOTIFY_POSITION_TO_GUILDM `0x01eb`（10 bytes：AID、x、y） | 同地圖的公會成員在小地圖畫藍點；座標 -1 時拿掉（`Guild.js` onMemberMove）。換地圖時清空 |
| 驅逐名單 | ZC_BAN_LIST3 `0x0b7c`（每筆 68 bytes：char_id.L、理由 40B、名字 24B） | 新的公會資訊視窗（`/guildinfo`）列出名字、CID、理由，按「更新」送 CZ_REQ_GUILD_MENU 類型 4 |
| 據點 | ZC_GUILD_AGIT_INFO `0x0b27`（變動長度，每個據點一個 int8 client ID） | 存起來，在公會資訊視窗列出 castle_db 的 client_id。roBrowser 的 onGuildCastleInfo 是空的 TODO，沒有可以照抄的顯示方式 |
| 徽章上傳 | CZ_REQ_ADD_NEW_EMBLEM `0x0b46`（10 bytes：guild_id、version） | `/emblemweb 檔案路徑`。照 `Guild.js:572-640`：先用 multipart POST 到 web server 的 `/emblem/upload`，欄位 GDID、WorldName、AuthToken、AID、Img、ImgType（開頭是 `GIF` 就是 GIF，否則 BMP），收到 `{"Type":1,"version":N}` 再送 0x0b46。只有會長能用；檔案不是 BMP／GIF 或超過 50000 bytes（rathena `src/web/emblem_controller.cpp`）就不送。上傳在背景執行緒跑，逾時 5 秒（`Guild.js` 的 `xhr.timeout`）。舊的 `/emblem`（CZ_REGISTER_GUILD_EMBLEM_IMG）還在 |
| 同盟／敵對 | 沿用 `/gally`、`/genemy` | 會長對別公會的角色按右鍵，多 msg 399、403 兩項 |

### 1.3 零散項目

| 項目 | 封包 | 做法 |
| :-- | :-- | :-- |
| 稱號 | CZ_REQ_CHANGE_TITLE `0x0a2e`（6 bytes）、ZC_ACK_CHANGE_TITLE `0x0a2f`（7 bytes：result.B、title_id.L） | `/title` 開稱號視窗：第一列是 msg 2686「取消稱號」，下面列出已完成而且有稱號獎勵的成就（rathena `achievement_get_titles` 只認這些）。名字用成就名稱加稱號編號，因為這個 client 沒讀 `titletable.lub`。目前使用中的稱號從 ZC_ACK_REQNAMEALL2 第 102 byte 讀（開視窗時對自己送一次 CZ_REQNAME） |
| 寵物表演 | CZ_PET_ACT `0x01a9`、ZC_PET_ACT `0x01aa` | 餵食成功（ZC_FEED_PET 結果 1）時，用 `DB/Pets/PetEmotionTable.js` 的表（飢餓 5 級 × 親密 5 級 × 動作 7 種）查表情，送 `表情 × 10 + 2`。親密度超過 900 再送台詞號碼 `寵物 job × 1000 + 飢餓等級 × 10`（`Pet.js` onFeedResult）。收到 ZC_PET_ACT 時，data 小於 5000 就在那個單位頭上顯示表情（data ÷ 10） |
| 原地復活 | CZ_STANDING_RESURRECTION `0x0292`（2 bytes，`clif_parse_AutoRevive`） | 死亡時，背包裡有齊格弗里德之證（7621），Esc 選單多一個「原地復活」（`Escape.showDeathMenu`）。也可以打 `/resurrect` |
| 郵件退件 | CZ_RODEX_RETURN `0x0b98`（6 bytes：msgId.L）、ZC_ACK_MAIL_RETURN `0x0274`（8 bytes） | 讀信視窗多一顆「退件」。收到 0x0274 時，MailID 不是 0 且結果是 0 就印 msg 1176（`Mail.js` mailReturn） |
| 製作者名稱 | CZ_REQNAME_BYGID2 `0x0369`（6 bytes：CID.L，`clif_parse_SolveCharName`）、ZC_ACK_REQNAME_BYGID `0x0af7`（32 bytes：flag.W、CID.L、名字 24B） | ItemInfo 遇到製作武器（card1 = `0x00ff`）時，照 `DB/Items/ItemDatabase.js` getItemName 組出「強度 製作者屬性 名稱」：強度看 card2（≥ 3840 是 msg 461，≥ 2560 是 460，≥ 1024 是 459），屬性看 card2 % 10（1 冰 452、2 地 454、3 火 451、4 風 453，其他 450），製作者 CID 是 `(card4 << 16) + card3`。名字還沒拿到時先顯示 Unknown，同時送 0x0369 查詢，回來後重畫。製作品也照 roBrowser 不顯示插槽數 |
| 地圖屬性 | ZC_NOTIFY_MAPPROPERTY2 `0x01d6`（4 bytes：type.W） | 跟 `MapState.js` onMapType 一樣，只把類型記下來（`SocialData::map_type`）。rathena 只在戰場地圖送（`clif.cpp:11072` 附近） |
| 超級初心者祈禱 | CZ_CHOPOKGI `0x01ed`（2 bytes） | 照 `MapEngine.js` onRequestTalk：公開聊天超過 7 句、職業是超級初心者（23、4045、4190、4191、4307）、`floor(經驗 / 下一級 × 1000) % 100 == 0` 時，依序說出 msg 790、「791 名字 792」、793，下一句就送 0x01ed |
| 讀圖完成 | CZ_BLOCKING_PLAY_CANCEL `0x0447`（2 bytes） | 每次進地圖送完 CZ_NOTIFY_ACTORINIT 之後送一次（`MapEngine.js:773`）。rathena 回 ZC 0x0b1b（`clif_loadConfirm`） |
| 登入伺服器保持連線 | CA_CONNECT_INFO_CHANGED `0x0200` | **不適用**，沒有做。roBrowser 在顯示伺服器清單時每隔一段時間送一次（`LoginEngine.js:419`），但 `ro_core` 收到 AC_ACCEPT_LOGIN 就結束登入連線（`ro_core/src/char_select.cpp:154`），沒有閒置的連線要保持 |

### 1.4 介面元件

| 元件 | 開啟方式 | 說明 |
| :-- | :-- | :-- |
| ContextMenu | 對其他角色、自己的寵物、隊伍成員按右鍵 | 角色（`EntityControl.js` onContextMenu）：查看裝備（msg 1360）、交易、邀請入公會（382）、同盟／敵對（399／403）、1:1 聊天（360）、加好友（358，已經是好友就不列）、邀請入隊（隊長才有）。寵物：觀看狀態（596）、餵食（592）、表演（593）、移除裝飾品（595）、回到蛋（594）。點選單以外的地方就關掉。交易和邀請入隊這兩個標籤是本專案自己的字，因為 twRO 的 msg 87、88 是「對方提出請求」的句子 |
| ChatRoomCreate | Alt+C、`/chat` | 標題 msg 125「做聊天室」。名稱（36 bytes）、人數 20／12／8／4／2、公開（201）或未公開（200）加密碼（8 bytes）。名稱空白時顯示 msg 13。送出沿用 `ro_core` 的 `encode_chatroom_create`。`/chatroom 名稱` 仍然可以用 |
| 公會資訊 | `/guildinfo` | 本專案自己加的小視窗，顯示權限位元（0x01 成員、0x02 職位、0x04 技能、0x10 驅逐名單、0x40 公會列表、0x80 公告，`Guild.js` updateTabAccess）、驅逐名單和據點 |

## 2. 程式放在哪裡

新程式放在新檔案，接 `game_windows` 架構；main.cpp 只加接點（搜尋 `social`）。

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/social_data.hpp/.cpp` | `SocialData`：所有封包常數與長度（`add_lengths`）、`observe`（ZC_ACK_REQNAMEALL2 的稱號、ZC_FEED_PET 的寵物表情）、`handle`、各動作的封包、徽章上傳的 HTTP 請求、名字快取、寵物表情表、超級初心者祈禱的判斷 |
| `ro_client/src/windows/social_windows.hpp/.cpp` | `SocialWindows`：右鍵選單和確認框、PartyHelper、PartyMemberExternal、ChatRoomCreate、稱號視窗、公會資訊視窗；指令 `/chat`、`/title`、`/partysetting`、`/guildinfo`、`/emblemweb`、`/resurrect` |
| `ro_client/tests/social_test.cpp` | 單元測試 `ro_social_test`：編碼、寵物表情表、徽章表單、各 ZC 封包的解析、祈禱流程 |
| `ro_client/src/ui/game_windows.hpp/.cpp` | 多一個 `social` 成員，轉指令、按鍵、滑鼠、繪製和 `--ui-test` |
| `ro_client/src/ui/window_context.hpp` | 多一個 `SocialData* social` |
| `ro_client/src/windows/party_window.hpp/.cpp` | 成員多 `dead`，畫「死亡」；新增 `member_at()` 給右鍵選單用 |
| `ro_client/src/windows/misc_windows.hpp/.cpp`、`equip_misc_windows.cpp` | Esc 選單的「原地復活」 |
| `ro_client/src/windows/mail_window.hpp/.cpp` | 讀信視窗的「退件」 |
| `ro_client/src/windows/partials_ui.hpp/.cpp` | ItemInfo 的製作者名稱 |
| `ro_core/include/ro/protocol.hpp`、`ro_core/src/protocol.cpp` | `LoginAccepted::web_token`：AC_ACCEPT_LOGIN 第 47 byte 起的 17 bytes（rathena `src/common/packets.hpp` PACKET_AC_ACCEPT_LOGIN），徽章上傳的 AuthToken |
| `ro_client/src/app/main.cpp` | 接點：`Online` 多 `SocialData social` 和 `room_create_with()`；`observe`／`handle`／`tick`／送出／聊天框／表情；進地圖時 `map_loaded()`；`add_lengths`；`window_context` 填 `ctx.social`；公開聊天先給 `said()`；右鍵選單（角色、自己的寵物、隊伍視窗）；小地圖公會成員藍點；選單排進來的指令交給 `send_typed`；`--web-server` 選項；`--ui-test` 的 `rtarget` |

## 3. 新增的選項與指令

- `--web-server HOST:PORT`：徽章上傳用的 web server，預設 `127.0.0.1:8888`（rathena `conf/web_athena.conf` 的預設埠）。
- 指令：`/chat`、`/title`、`/partysetting`、`/guildinfo`、`/emblemweb 檔案`、`/resurrect`。快捷鍵 Alt+C 開關 ChatRoomCreate（`ShortCutControls.js` ChatRoom）。
- `--ui-test` 新增：`open chatroom|title|guildinfo|partysetup|partycreate|partyinvite|mini AID`；`click context|confirm|partysetup|mini|chatroom|title|guildinfo 動作 [參數]`；`rtarget player [名字]|pet|party 列|cell DX DY`（對那個位置按右鍵）。`type`、`enter`、`backspace` 會送到這些視窗正在輸入的欄位。

## 4. 測試

### 4.1 建置與單元測試

`cmake --build build --config Release` 沒有錯誤也沒有警告；`ctest -C Release` 23 個測試全部通過（新的是 `ro_social_test`）。

### 4.2 實機（rathena 測試伺服器，Tester（tester）與 Tester2（tester2），prontera）

兩個帳號同時登入，測試期間暫時把 `login.group_id` 改成 99 好用 GM 指令，並替 Tester2 加一筆成就 130000（稱號 1034），測完都還原（§4.3）。截圖和 trace 在暫存資料夾，沒有進 repo。

| 項目 | 結果 |
| :-- | :-- |
| PartyHelper 建隊 | `open partycreate` 輸入 SocialPT 後送出，隊伍建立。聊天框依序出現 msg 1326（ZC_PARTY_CONFIG）和三行隊伍設定（0x07d8） |
| 角色右鍵選單 | 對 Tester2 按右鍵，選單列出查看裝備、交易、1:1、加好友、邀請入隊；選邀請入隊後 Tester2 自動接受（`--party-test 1`），兩人同隊 |
| 隊伍設定 | 改成經驗均等、物品均等，送 0x07d7，回來的 0x07d8 印出「均等分配」 |
| 成員右鍵選單、浮動框 | 選單有寄信、1:1、刪除姓名、隊伍長委任、新增小隊伍視窗；浮動框顯示 Lv1 初心者、prontera、42/42 |
| 公會 | `@guild SocialGD` 建公會後，trace 有 `-> 0x014d`、`<- 0x014e`；右鍵選單多出邀請入會，送 0x0168 後 Tester2 加入（「對方加入了公會」）。公會資訊視窗顯示權限 0xd7。兩人同地圖時收到 0x01eb |
| 徽章上傳 | 本機沒有跑 rathena web server，改用暫存資料夾裡的小型 Python HTTP 服務代替。它收到的欄位是 `GDID 10、WorldName rAthena、AuthToken（16 字元）、AID 2000000、Img 1782 bytes（開頭 424d）、ImgType BMP`；client 接著送 0x0b46，聊天框印「徽章已上傳（版本 1）」，伺服器的 `guild.emblem_id` 變成 1 |
| 驅逐名單 | `/gkick Tester2` 後按「更新」，收到 0x0b7c，視窗列出 Tester2、CID 150001、理由 expelled |
| 隊長轉移 | 右鍵 →「隊伍長委任」→ 確認框 → 確定，送 0x07da，隊伍視窗的星號移到 Tester2 |
| 成員死亡與復活 | Tester2 用 `@die` 後，Tester 的隊伍視窗和浮動框都顯示「死亡」；Tester2 從 Esc 選單按「原地復活」（送 0x0292，消耗 7621）後，兩邊都收到第二個 0x0ab2，「死亡」消失，血量 42/42 |
| 稱號 | Tester2 的 `/title` 列出「取消稱號」和「#1034 初登社交圈」，點了送 0x0a2e，收到 0x0a2f，視窗顯示目前 #1034 |
| 寵物 | `@makeegg 1002`、`@hatch` 孵出波利，右鍵選單列出五項；選餵食後 trace 依序是 `<- 0x01a3`、`-> 0x01a9`、`<- 0x01aa`，附近的 Tester2 也收到 0x01aa |
| 製作者名稱 | `@produce 1207 3 1` 做出一把武器。重新登入（名字快取是空的）後按右鍵看 ItemInfo，trace 有 `-> 0x0369`、`<- 0x0af7`，標題是「一級強悍 Tester製造火屬性物品 笨拙短劍」，沒有插槽數 |
| 郵件退件 | 在資料庫放一封 Tester2 寄給 Tester 的信，讀信視窗按「退件」，送出 0x0b98（6 bytes）。rathena 沒有回應，符合 `clif_parse_Mail_return` 在這個版本直接 return 的寫法 |
| ChatRoomCreate | Alt+C 開視窗，輸入名稱，選 4 人和未公開、密碼 1234 後送出。在 prontera 156,191 和 163,177 時，伺服器回「附近有 NPC，不能在這裡做」（rathena `min_npc_vendchat_distance` 3）；走到 157,150 後收到 0x00d6，聊天室「社交測試 (1/4)」建立。Tester2 沒有基本技能 Lv4，伺服器回「基本技能等級不足」，所以改用 Tester 測 |
| 讀圖完成 | 每次進地圖都有 `-> 0x0447`，接著 `<- 0x0b1b` |

### 4.3 資料還原

測試前把兩個角色相關的表 dump 下來（`char`、`login`、`party`、`guild`、`guild_member`、`guild_expulsion`、`mail`、`pet`、`achievement`、`inventory`、`skill`、`hotkey`、`sc_data`、`friends`、`memo`、`char_reg_num`、`char_reg_str`、`acc_reg_num`、`quest`、`cart_inventory`、`storage`）。測完刪掉新建的隊伍（party_id 3）、公會（guild_id 10，連同 `guild_position`、`guild_skill`、`guild_member`、`guild_expulsion`）、寵物（pet_id 7）、信件（id 13）、新增的物品（蛋、蘋果汁、製作的武器）、成就 130000、Tester2 的 `PC_DIE_COUNTER`、Tester 的 sc_data 672，並把 `char` 的隊伍、公會、寵物、稱號、位置和 `login.group_id` 改回原值。再 dump 一次和測試前逐表比對，完全一樣。資料表的 AUTO_INCREMENT 計數沒有調回去。

## 5. 沒測到的

- ZC_GUILD_AGIT_INFO（0x0b27）：rathena 只在公會擁有據點時送（`clif_guild_castle_list` 在 `castle_count <= 0` 時直接 return），要有攻城資料才能測，只有單元測試。
- ZC_NOTIFY_MAPPROPERTY2（0x01d6）：只在戰場地圖送，只有單元測試。
- ZC_ACK_MAIL_RETURN（0x0274）：rathena 在這個版本不處理 RODEX 退件，收不到回應，只有單元測試。
- 超級初心者祈禱（0x01ed）：msg 790 的內容有 `;`，而 `--ui-test` 用 `;` 分隔步驟，沒辦法用腳本打出來；另外伺服器會檢查經驗百分比不是 0。只有單元測試。
- 寵物表情顯示：trace 有收到 0x01aa，但截圖的時間點沒拍到頭上的表情圖。
- ZC_PARTY_CONFIG 的「拒絕邀請」那一種：測試帳號都是接受，只看到 msg 1326。

## 6. 還沒做的

- 寵物台詞（ZC_PET_ACT data ≥ 5000）：roBrowser 用 `pettalktable.xml` 對應魔物名稱和台詞，這個 client 沒有讀那份表，所以只顯示表情（coverage.md 標「部分」）。（final-polish 已補上，見 [final-polish.md](final-polish.md) §3.2。）
- CZ_PET_ACT 的其他觸發點：roBrowser 在打獵、瀕死、升級等 6 個地方也會送，這裡只做了餵食（coverage.md 標「部分」）。（final-polish 已補上，見 [final-polish.md](final-polish.md) §3.1。）
- 稱號名稱：沒有讀 `data/luafiles514/lua files/datainfo/titletable.lub`，視窗用成就名稱代替。
- 據點名稱：0x0b27 只顯示 client_id，沒有對應到城名。
- 原地復活的地圖限制：roBrowser `haveSiegfriedItem` 在 PK、攻城、活動 PvP 地圖不顯示按鈕，這裡沒檢查地圖種類。
- 公會資訊視窗只放了權限、驅逐名單和據點；roBrowser 的完整公會視窗分頁仍由既有的 `guild_window` 負責。

## 7. 查過的資料

- roBrowserLegacy：`src/Controls/EntityControl.js`、`src/Controls/ProcessCommand.js`、`src/Controls/ShortCutControls.js`、`src/Engine/MapEngine.js`、`src/Engine/LoginEngine.js`、`src/Engine/MapEngine/{Group,Guild,Pet,Entity,Mail,MapState}.js`、`src/UI/Components/{PartyFriends,ChatRoomCreate,Escape,ContextMenu,Equipment}/`、`src/DB/Pets/PetEmotionTable.js`、`src/DB/Pets/PetDatabase.js`、`src/DB/Items/ItemDatabase.js`、`src/DB/System/OwnerNameResolver.js`
- rathena：`src/map/packets.hpp`、`packets_struct.hpp`、`clif.cpp`（`clif_party_option`、`clif_party_dead`、`clif_guild_masterormember`、`clif_guild_castle_list`、`clif_parse_GuildRequestInfo`、`clif_change_title_ack`、`clif_parse_Mail_return`）、`clif_packetdb.hpp`、`clif_shuffle.hpp`、`pc.cpp`、`npc.cpp`（`npc_isnear_sub`）、`achievement.cpp`（`achievement_get_titles`）、`src/web/emblem_controller.cpp`、`src/common/packets.hpp`、`db/re/achievement_db.yml`、`conf/battle/player.conf`
- Hercules：`src/map/packets_struct.h`
- twRO `data/msgstringtable.csv`（隊伍、公會、寵物、聊天室各項的字串編號）
