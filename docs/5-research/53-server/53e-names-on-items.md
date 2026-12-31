# 53e 哪些東西是玩家做的，哪些會刻上名字

2026-12-30 整理。使用者記得打造、製水、刻戒都會帶上玩家的名字，要求確認有沒有做完，並查還有哪些東西是玩家自己做得出來的。

結論：原版的打造武器、鍊金術師配的藥水、刻過字的婚戒會顯示名字。`ro_server` 本來就會把製作者寫進武器和藥水，但 `ro_client` 只顯示武器的；婚戒刻字兩邊都沒有。這次把藥水和婚戒補上了。

## 1. 名字怎麼存、怎麼顯示

名字存在物品的四個卡片欄位裡，所以帶名字的東西不能插卡（rAthena `src/map/itemdb.hpp:33-38`）：

| 欄位 | 打造的武器 | 其他有名字的東西 |
| --- | --- | --- |
| 1 | `0x00FF` | `0x00FE` |
| 2 | 星星的角數量 × 5 × 256，加上屬性（1 水、2 地、3 火、4 風） | 0 |
| 3、4 | 製作者的角色編號，低 16 位和高 16 位 | 同左 |

客戶端拿角色編號問伺服器（`CZ_REQNAME_BYGID2` `0x0369`），伺服器回名字（`ZC_ACK_REQNAME_BYGID2` `0x0af7`）。畫面上的字用 twRO 的 `msgstringtable`：

| 東西 | 顯示 | 用到的列 |
| --- | --- | --- |
| 藥水 | 「小明製造物品 白色藥水」 | 450 |
| 沒有屬性的武器 | 「小明製造物品 短劍」 | 450 |
| 屬性武器 | 「小明製造火屬性物品 短劍」 | 451 火、452 冰、453 風、454 地 |
| 加了 1、2、3 個星星的角 | 前面多「一級強悍」「二級強悍」「三級強悍」 | 459、460、461 |
| 刻過字的婚戒 | 「小美新郎婚戒」，名字直接接在前面 | 沒有 |

武器和藥水的排法見 [iRO Wiki 打造](https://irowiki.org/wiki/Forging)（「Yeef's Fire Sword」）和[配藥](https://irowiki.org/wiki/Potion_Creation)（「Fay's Red Potion」）。藥水那一種，roBrowserLegacy 讀了文字卻沒有接到名稱上（`src/DB/Items/ItemDatabase.js:1024`），我們當初照它做，所以漏掉；open-midgard 有做（`src/item/Item.cpp` 的 `GetItemName`，只參考行為）。

同一種藥水，名字不同就疊不起來。iRO Wiki 的[仿生配藥](https://irowiki.org/wiki/Bionic_Pharmacy)提到，背包裡同時有「某某的植物瓶」和「植物瓶」時會出錯，要先拿掉一種。

## 2. 玩家自己做得出來的東西

依據是 rAthena 的 `db/re/produce_db.txt`、`db/create_arrow_db.yml` 和 `src/map/skill.cpp` 的 `skill_produce_mix`、`skill_arrow_create`。會不會寫名字由 `conf/battle/items.conf` 的 `produce_item_name_input` 決定，預設 `0x03`（武器和藥水）。

| 做法 | 誰 | 做得出什麼 | 名字 |
| --- | --- | --- | --- |
| 打造武器（短劍、劍、雙手劍、斧頭、權杖、拳套、長矛製作） | 鐵匠 | 47 把 1～3 級武器 | 有 |
| 配藥、藥水生產 | 鍊金術師 | 21 種：紅黃白藍藥水、三種纖細藥水、火煙瓶、鹽酸瓶、噬人植物瓶、刺錘瓶、護貝藥、四種抵抗藥、曼特療傷藥、蘆薈汁液、酒精、艾普理歐、生命體營養品 | 有 |
| 鐵、鋼、屬性石製造 | 鐵匠 | 鐵、鋼鐵、星星的角、四種屬性原石 | 沒有 |
| 天使之淚、安希拉 | 服事系、大主教 | 聖水、神秘水晶 | 沒有（可開 `0x08`） |
| 毒液製作 | 十字刺客 | 毒藥瓶 | 沒有（可開 `0x10`） |
| 製作箭矢 | 弓箭手 | 136 種材料做成各種箭 | 沒有（可開 `0x04`） |
| 元素肯貝特製作 | 賢者 | 火、水、地、風肯貝特 | 沒有（可開 `0x80`，以下都是） |
| 盧恩精熟 | 盧恩騎士 | 10 種盧恩石 | 沒有 |
| 新毒研究 | 十字切割者 | 8 種毒和解毒劑 | 沒有 |
| 素材變化、調配料理、專門配藥 | 基因學者 | 75 種素材、6 種料理、19 種藥水和種子 | 沒有 |
| 仿生配藥 | 生命締造者 | 14 種：屬性鹽酸瓶、高級護貝藥、高級植物瓶、十全大補丸等 | 沒有 |
| 製造裝置 | 機甲神匠 | 裝置膠囊、ABR 膠囊 | 沒有 |
| 料理工具組 | 誰都可以 | 10 個等級各 6 道，共 60 道加素質的料理 | 沒有 |

iRO Wiki 的料理、聖水、製箭、盧恩、新毒、專門配藥、肯貝特頁面都沒提到名字，和 rAthena 的預設一致。沒有找到官方逐項寫明「不會有名字」的資料。

名人榜前十名的鐵匠和鍊金術師，做的東西比較強：武器多 10 攻擊力，藥水多補 50%（出處同 §1 的兩頁）。這靠的就是上面的角色編號，`ro_server` 在 `Core/Social/Fame.cs`、`Core/Items/ItemUsePort.cs`、`Core/Status/StatusCalcPort.cs` 都有算。

## 3. 不是自己做、但會帶名字的

| 東西 | 名字是誰 | 怎麼來 |
| --- | --- | --- |
| 新郎婚戒 #2634、新娘婚戒 #2635 | 配偶 | 找 NPC 刻，見 §4 |
| 獸人英雄的頭具 #5094、艾斯恩魔女假面 #5121 | 完成任務的人 | rAthena 的頭飾任務（`npc/quests/newgears/`） |
| 石頭 #7049 | 自己 | 太陽與月亮的標誌任務（`npc/quests/the_sign_quest.txt`） |
| 日影忍者、月影忍者的轉職獎勵 | 自己 | `npc/re/jobs/2e/kagerou_oboro.txt` |
| 戰鬥徽章 #7773 | 被打倒的人 | 波利戰爭（`npc/other/poring_war.txt`） |
| 情人節、聖誕節的活動禮物 | 自己 | 活動 NPC |
| 大骷髏頭 #7420 | 死掉的玩家 | PvP 掉落，rAthena 的 `bone_drop` 預設關閉，`ro_server` 沒有做 |

這些都用腳本指令 `getnameditem`，`ro_server` 有，所以伺服器端原本就會寫名字，缺的只有客戶端的顯示。

## 4. 婚戒刻字

- twRO 自己的導航資料有這個 NPC：`Navi_Npc` 27472「證書和婚戒刻字」，`prt_in` 285,167，外觀 `4_DR_F_01`（10165）。旁邊是「家族關係說明」（285,171）和「離婚說明」（285,165）。[韓國 Inven 的結婚指南](https://ro.inven.co.kr/dataninfo/system/view.php?class=1934&idx=7)也提到普隆德拉的「印花和戒指刻字負責人」。
- [iRO Wiki](https://irowiki.org/wiki/Marriage_System) 和 [ROGameFi 的指南](https://rogamefi.gitbook.io/en/game/how-to-play/gameplay/marriage)都寫費用 30,000 Zeny（兩頁都打了問號）、戒指上的附魔全部消失、名稱變成「配偶名字＋Wedding Ring」，中間沒有空格。
- 剛結婚拿到的戒指沒有名字，rAthena 的 `npc/other/marriage.txt` 也是用普通的 `getitem`。GM 指令 `@marry` 給的戒指例外，本來就有配偶的名字，但第一欄是 `0x00FF`（`atcommand.cpp` 的 `getring`）。客戶端兩種都顯示成婚戒，NPC 兩種都當成刻過了。
- rAthena 沒有刻字的 NPC，所以自己寫了 `ro_server/data/import/npc/ring_engraving_tw.txt`。

兩頁都沒寫、由我們決定的：配偶不用在線上；戒指要在背包裡，戴著不能刻；已經刻了現任配偶的名字就不再收錢；離婚時戒指照原本的規則收走，名字也就跟著消失。NPC 的台詞是自己寫的。結婚證書不賣，因為 rAthena 的結婚流程不收證書。

## 5. 改了什麼、測了什麼

| 部分 | 內容 |
| --- | --- |
| `ro_client/src/windows/item_tooltip.cpp` 的 `named` | 組出帶名字的名稱，武器、藥水、婚戒共用 |
| `ro_client/src/windows/social_data.cpp` 的 `name_on` | 向伺服器問名字；還沒回答時先顯示原本的名稱，查不到人時顯示「不明」；自己做的不用問 |
| 顯示的地方 | 滑鼠移上去的說明框（背包、倉庫、手推車、交易、露店、郵件）、物品資訊視窗、物品比較、交易清單、撿到或做出來時頭上的文字和上方的「獲得 N 個」。裝備視窗、郵件和露店的清單列只寫物品名稱，移上去才看得到名字 |
| `ring_engraving_tw.txt` | 刻字 NPC |

- `ro_item_tooltip_test`、`ro_social_test`：各種組合的名稱、只問一次、問不到人的情況。
- `FameTests`：打造的武器和配出來的藥水，四個欄位的值。
- 實機（2026-12-30，自己開的 `ro_server`、兩個 GM 測試角色，`tools/mcp/scenarios/item_names_case.py`）：別人、自己和店裡的藥水各一疊，分成三格，名稱都對；加三個星星的角的火屬性短劍顯示「三級強悍 Fay製造火屬性物品 笨拙短劍」；新郎和新娘各刻一次婚戒，扣 30,000 Zeny，戒指變成「Fay新郎婚戒」「Smith新娘婚戒」。藥水和武器是用 `@item2` 做出來的，沒有在遊戲裡實際配藥、打造。
- `RingEngravingTests`：沒結婚、`@marry` 給的戒指不再收錢、拒絕、戴著戒指、錢不夠、刻好、再刻一次不重複收錢、客戶端問名字、存檔再讀出來。
