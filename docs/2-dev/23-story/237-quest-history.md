# 237 twRO 版本與任務年表

2026-12-15 整理。用途是讓新加入的人查兩件事：某個時期 twRO 加了哪些任務，以及那些任務的腳本在 rathena 的哪個檔。攻略來源見 [twRO 任務攻略的線上來源](236-quest-sources.md)。

rathena 基準：`upstream/rathena` 在 `1c3305835`（2026-12-03），版本紀錄見 [501-repos.md](../../5-research/501-repos.md)。下文的路徑都在 `upstream/rathena/npc/` 底下，除非另外寫明。

## 1. 日期從哪來

| 來源 | 內容 | 可信度 |
| --- | --- | --- |
| [銀雪 TwRO 版本](https://ro.ginyuki.com/ep) | 2002 封測到 2026-08 CH1，每版一行日期與重點 | 主要依據。至少一處筆誤：EP21 寫 2025/01/23，官方公告是 2025-12-23 |
| [MeiBe' 歷代版本](https://ao30626.pixnet.net/blog/posts/5057532290) | 2002–2018，作者註明整理自維基百科等處 | 與銀雪有 1～7 天的差距，見下表「差異」欄 |
| GNJOY 官方公告與專頁 | 2016 直營後的維護公告、EP 專頁 | 有公告的版本以公告為準 |
| － | 本專案先前整理的台服里程碑 | 與本表一致 |

標「推論」的日期是只有單一非官方來源，或來源互相矛盾、未能用官方公告確認。

## 2. 年表

「rathena」欄列主要的檔案或資料夾。`quests/` 是經典版共用，`re/` 是 Renewal 專用；同名檔兩邊都有時，伺服器只載入 `re/scripts_athena.conf` 指到的那份。

| EP | twRO 日期 | 差異 | 主要新增的任務家族 | rathena |
| --- | --- | --- | --- | --- |
| EP1.0 | 2002-08-06 上市（封測 06-29） | MeiBe' 寫 2002-10 | 一轉、城鎮基本任務 | `jobs/novice/`、`re/jobs/1-1/`、`quests/quests_<城市>.txt` |
| EP1.5 愛情競技場 | 2002-12-05 | — | 古城周邊地圖、PvP | `quests/quests_geffen.txt`、`other/pvp.txt` |
| EP2.0 口袋情人 | 2003-01-23 | — | 寵物 | — |
| EP3.0 夢幻之島 | 2003-05-28 | — | 克魔島、技能任務 | `quests/quests_comodo.txt`、`quests/skills/`、`re/quests/skills/` |
| EP4.0 傾城之戰 | 2003-07-21 | — | 烏龜島、攻城、頭飾製作、二轉任務 | `jobs/2-1/`、`jobs/2-2/`、`quests/newgears/` |
| EP5.0 夢想天空 | 2003-12-15 | — | 朱諾、2-2 職 | `quests/quests_yuno.txt` |
| EP6.0 櫻之花嫁 | 2004-03-31 | MeiBe' 寫 03-29 | 結婚、超級初心者、天津、崑崙 | `other/marriage.txt`、`quests/quests_amatsu.txt`、`quests_gonryun.txt` |
| EP8.0 黑色派對 | 2004-08-04 | — | 尼芙菲姆、汶巴拉、轉生 | `quests/quests_niflheim.txt`、`quests_umbala.txt`、`jobs/valkyrie.txt`、`jobs/2-1a/`、`2-2a/` |
| EP8.5 你今天微笑了嗎 | 2005-02-03 | — | 夏威夷、龍之城、競技場、神器 | `quests/quests_louyang.txt`、`quests/okolnir.txt`（推論：神器腳本所在，未逐條核對） |
| EP10.1 新世代的誕生 | 2005-07-01 | — | 鋼鐵之都、哎喲泰雅、養子 | `quests/quests_ayothaya.txt`、`quests_ein.txt` |
| EP10.2 人工生命體 | 2005-12-14 | — | 里希塔樂鎮、人工生命體 | `quests/quests_lighthalzen.txt`、`re/quests/quests_lighthalzen.txt`、`re/quests/homun_s.txt` |
| EP10.3 天使想念的季節 | 2006-07-13 | — | 天津塔、龍洞、料理、跆拳 | `re/quests/cooking_quest.txt`、`re/jobs/1-1e/taekwon.txt` |
| EP10.4 愛情忍法＆甜蜜左輪 | 2007-01-10 | — | 毀葛、奧丁神殿、槍手、忍者 | `quests/quests_hugel.txt`、`quests/gunslinger_quests.txt`、`ninja_quests.txt` |
| EP11.1 聖域拉赫 | 2007-07-10 | MeiBe' 寫 07-11 | 拉赫 | `quests/quests_rachel.txt` |
| EP11.2 烈焰峽谷菲音斯 | 2007-12-13 | — | 菲音斯、托爾火山、讀書 | `quests/quests_veins.txt`、`re/quests/quests_veins.txt`、`re/quests/magic_books.txt` |
| EP11.3 特務傭 | 2008-06-16 | — | 無名島、傭兵 | `quests/quests_nameless.txt`、`re/quests/quests_nameless.txt` |
| EP12.0 榮耀戰場 | 2008-11-26 | MeiBe' 寫 11-28 | 戰場、巴風特記憶、任務視窗 | `battleground/`、`re/battleground/` |
| EP13.1 聖戰乂黑幕 | 2009-07-22 | — | 異世界營區、獸人記憶、二期神器、SE 密穴 | `re/quests/quests_13_1.txt`、`instances/OrcsMemory.txt`、`re/quests/seals/` |
| EP13.2 未知的遭遇 | 2009-12-22 | MeiBe' 寫 12-23 | 附魔、新地圖 | `quests/quests_13_2.txt` |
| Renewal 新仙境傳說 | 2010-09-29 | MeiBe' 與 2010 公告寫 09-28 維護 | 三轉、伊甸園、新手修練場 | `re/jobs/3-1/`、`3-2/`、`re/quests/eden/`、`re/jobs/novice/` |
| EP13.2+ 勇闖貓咪島 | 2011-05-25 | MeiBe' 寫 05-16 | 綿綿島、德瓦他 | `re/quests/quests_malangdo.txt`、`quests_dewata.txt`、`re/cities/malangdo.txt` |
| EP13.3 巨人國都 | 2011-08-17 | MeiBe' 寫 08-18 | 艾爾迪卡斯特、超級初心者二轉 | `re/quests/quests_dicastes.txt`、`re/jobs/novice/supernovice_ex.txt` |
| EP14.1 彩虹時光機 | 2012-07-18 | MeiBe' 寫 07-25 | 彩虹橋、穆拉村 | `re/quests/quests_mora.txt` |
| EP14.1+ 影＆朧 | 2013-01-30 | — | 忍者二轉 | `re/jobs/2e/kagerou_oboro.txt` |
| EP14.1+ 怪物來敲門 | 2013-04-24 | — | 深淵迴廊、菲律賓（馬來亞） | `re/quests/quests_malaya.txt` |
| EP14.2 精靈的3個願望 | 2013-10-14 | — | 埃克拉珠、古城記憶、TE 攻城、等級上限 175 | `re/quests/quests_eclage.txt`、`re/instances/OldGlastHeim.txt`、`re/quests/woe_te/`、`re/quests/quests_exp_175.txt` |
| 台灣特別版 幸福起飛 | 2014-06-18 | — | 活動性質 | — |
| EP14.3 夢羅克魔王覺醒 | 2014-10-06 | — | 夢羅克重建、伊甸 140、英雄痕跡、恐怖玩具工廠 | `re/quests/quests_14_3.txt`、`quests_14_3_bis.txt`、`quests_morocc.txt`、`re/instances/SaraMemory.txt`、`AirshipAssault.txt`、`HorrorToyFactory.txt`、`TempleOfDemonGod.txt`、`IsleOfBios.txt`、`MorseCave.txt` |
| EP15.1～15.2 夢幻祕境 | 2015-11-11 | — | 反叛者（槍手二轉）、夢幻祕境 | `re/quests/quests_15_1.txt`、`quests_15_2.txt`、`re/jobs/2e/rebellion.txt` |
| 回歸原廠經營 | 2016-06-07 | MeiBe' 寫 06-01 | 代理轉直營 | — |
| 夢魘鐘塔 | 2016-11-08 | — | 鐘塔副本 | 未對到 rathena 檔（推論：在 `re/instances/` 的其他名稱） |
| 甜蜜大陸的召喚新生 | 2017-01-10 | — | 喵族（Doram） | `re/jobs/doram/`、`re/cities/`（推論） |
| EP16.1 幻色童話 | 2017-07-04 | 官方專頁網址日期 `20170623_EP16.1update`（預告頁） | 七王家、成就、普隆德拉監獄與入侵副本、天空要塞 | 見 §3 |
| EP16.2 星火同盟 | 2017-12-05 | 官方專頁網址日期 `ACT_20171128_EP16_2`（預告頁） | 泰拉格洛利亞、邪心獵人基地、維納斯研究所 | 見 §3 |
| EP17.1 虛幻浮現 | 2020-03-17 | 官方公告 [id=3661](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=3661) 於 2020-03-10 預告 | 魯德斯、歐斯地圖與副本 | 見 §3 |
| EP17.2 賢者遺跡 | 2021-06-01 | 銀雪寫「賢者遺產」；GNJOY 專頁網址日期 2021-05-26 | 霸肋門德大宅一帶 | 見 §3 |
| EP18 祈禱的方向 | 2023-01-17 | 官方專頁網址 `ACT_20230117_ep18` 一致 | 聖域淨化、欺瞞別墅 | 見 §3 |
| EP19 雪花之地 | 2024-05-08 | GNJOY 專頁 `ACT_20240508_ep19` 一致 | 伊斯加爾特、巴哥研究所、飛空艇破壞 | 見 §3 |
| EP20 不死者 | 2025-01-21 | 官方公告 [id=217222](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217222) 一致 | 蛇神副本 | 見 §3 |
| EP21 英雄的時代 | 2025-12-23 | 官方公告 [id=218076](https://ro.gnjoy.com.tw/notice/Notice_View?id=218076)；銀雪寫 2025/01/23。2026-03-24 公告 [id=218280](https://ro.gnjoy.com.tw/Notice/Notice_View?id=218280) 標題是「英雄的時代－耶斯卡夫」（推論：EP21 的後段） | 凱波系列裝備、森之魔法珠附魔 | 見 §3 |
| CH1 天地樹之歌 | 2026-08-25 | 官方公告 [id=219060](https://ro.gnjoy.com.tw/Notice/Notice_View?id=219060) 為 2026-08-24 發布的維護公告；天空公會選單寫「世界樹之歌」 | 平行米德加德新主線、黑暗低語副本復刻 | 沒有 |

`re/jobs/3-1/`、`3-2/` 是三轉；四轉（twRO 2022-03-22 開放）在 rathena 沒有轉職腳本。擴充職業之外的特殊系統（拍賣、郵件、成就）不是任務，不列。

## 3. EP16～EP21 主線

### 3.1 接續關係

```mermaid
flowchart TD
    EP13["EP13 進入異界<br/>ep13_ryu 或 ep13_start ≥ 100"] --> E161
    E161["EP16.1 七王（幻色童話）<br/>Lv100+<br/>quests_16_1.txt"] -->|"ep16_royal = 17<br/>完成 7698 Heine Now、接 7699 To the Past"| E162
    E162["EP16.2 星火同盟<br/>quests_16_2.txt"] -->|"terra_gloria_main = 25～26"| E171
    E171["EP17.1 虛幻浮現<br/>Lv110+<br/>quests_17_1.txt"] -->|"完成 16360 Pure Facts<br/>Lv130+"| E172
    E172["EP17.2 賢者遺跡<br/>quests_17_2.txt"] -->|"完成 18018<br/>Lv170+，ep18_main = 0"| E18
    E18["EP18 祈禱的方向<br/>quests_18.txt<br/>ep18_main 0→57"] -->|"灰狼村最終任務<br/>Lv200+（GNJOY）"| E19
    E19["EP19 雪花之地<br/>rathena 無腳本"] -->|"EP19 主線<br/>Lv215+（iRO）"| E20
    E20["EP20 不死者<br/>rathena 無腳本"] -->|"EP20 主線<br/>Lv230+（GNJOY）"| E21
    E21["EP21 英雄的時代<br/>rathena 無腳本"]
```

### 3.2 各 EP 細節

| EP | 前置（rathena 的寫法與位置） | 線上說法 | 每日與副本 | rathena 腳本 | 最佳來源 |
| --- | --- | --- | --- | --- | --- |
| EP16.1 七王 | `BaseLevel >= 100`，且 `ep13_ryu` 或 `ep13_start` ≥ 100（`re/quests/quests_16_1.txt:20`、`:127`）。主變數 `ep16_royal` | 巴哈、flyrabt：Lv100，向王室侍者接宴會請帖 | 七王家各有支線與每日（推論：在同檔各王家 NPC）；副本：`re/instances/EddaHalfMoonInTheDaylight.txt`、`InfiniteSpace.txt`（檔頭寫 Episode 16.1）、`RoomOfConsciousness.txt`、`SkyFortress.txt` | `re/quests/quests_16_1.txt`（18,841 行） | 巴哈 [snA=410691](https://forum.gamer.com.tw/C.php?bsn=4212&snA=410691)、flyrabt [sn=5936014](https://home.gamer.com.tw/artwork.php?sn=5936014)；iRO Wiki `16.1` |
| EP16.2 星火同盟 | `ep16_royal >= 17`（`re/quests/quests_16_2.txt:14`、`:39`，註解寫 access to room of consciousness）。`ep16_royal` 在 `quests_16_1.txt:5742` 設成 17，同一段發 7699 To the Past、清掉 7698 Heine Now。也就是說，七王**不必做完**，做到 Kronecker 那段、第一次能進意識之間就能接星火。入口在 `prt_cas_q,29,28`（`quests_16_2.txt:11`）和 Nihil M. Heine `prt_cas_q,21,39`（`:38`） | flyrabt 寫「主線結束後到 4 號房間與尼西對話接 16.2」。和 rathena 的說法不同：rathena 只要求 `ep16_royal` 到 17，`ep16_royal` 之後還會繼續到 24（`quests_16_1.txt:5329`）。twRO 實際是哪一種，要在 twRO 或 rathena 實測確認 | 幻影系列副本（Illusion of Moonlight、Vampire、Frozen、Turtle、Luanda、Underwater、Twins）在 `re/quests/quests_illusion_dungeons.txt`，附魔商人 `re/merchants/enchan_illusion_dungeons.txt`；副本 `re/instances/HeartHunterWarBase.txt`、`WernerLaboratoryCentralRoom.txt`、`CentralLaboratory.txt` | `re/quests/quests_16_2.txt`（14,727 行，檔頭標 Walkthrough Conversion，部分 NPC 名照 iRO） | 銀雪、卡哞哞；MuhRO `16.2_Terra_Gloria`；Inven |
| EP17.1 虛幻浮現 | `terra_gloria_main == 25`、`== 26`（`re/quests/quests_17_1.txt:16`、`:106`），也就是星火主線接近尾聲 | iRO 更新頁 id=324：Lv110+ 且完成 16.2。MuhRO 寫不必先做 EP16。兩邊說法不同，rathena 站在 iRO 這邊 | 副本 `re/instances/CorOperation.txt`、`OsOccupation.txt`、`Regenschirm.txt`、`SealedOs.txt`（檔頭都寫 Episode 17.1）；附魔 `re/merchants/enchan_illusion_17_1.txt` | `re/quests/quests_17_1.txt`（8,962 行） | iRO 更新頁 [id=324](https://renewal.playragnarok.com/news/updatedetail.aspx?id=324)；PTT 圖文（人工）；twRO 沒有找到專串 |
| EP17.2 賢者遺跡 | `isbegin_quest(16360) == 2`（Pure Facts 完成）且 `BaseLevel >= 130`（`re/quests/quests_17_1.txt:6913`、`:7034`）。主變數 `ep17_2_main` | 巴哈：完成 17.1 主線、Lv130；儲藏室建議 160、第二發電廠 180 | 每日：`QTYPE_DAILYQUEST`，例如 `quests_17_2.txt:7332`（Lv170）；`:9139` 要 Lv180。副本 `re/instances/HiddenGarden.txt`、`LostFarm.txt`、`TwilightGarden.txt`、`WaterGarden.txt`；附魔 `re/merchants/enchan_sage_legacy_17_2.txt`。銀雪提到的亡者之塔（Dead Tower）在 rathena 沒找到對應副本 | `re/quests/quests_17_2.txt`（10,609 行） | 巴哈 [snA=429498](https://forum.gamer.com.tw/C.php?bsn=4212&snA=429498)、卡哞哞 [EP17.2](https://s010381.blogspot.com/2021/10/ep172.html)、jay2310；GNJOY [EP17.2 專頁](https://roland.gnjoy.com.tw/Event/ACT_20210526_newUpdate/update) |
| EP18 祈禱的方向 | `ep18_main == 0 && BaseLevel >= 170`（`re/quests/quests_17_2.txt:4151`），驚嘆號條件要 `isbegin_quest(18018) == 2`（`:4343`）。起點寫在 17.2 的檔裡。`ep18_main` 最後是 57（`quests_18.txt:8`） | 巴哈、flyrabt：Lv170 | 單人與每日副本：`re/instances/VillaofHighPriest.txt`、`VillaofDeception.txt`、`ThorGunsuBase.txt`、`MazeofOz.txt`、`Wolves.txt`（含每日的 Sanctuary Purification） | `re/quests/quests_18.txt`（13,109 行） | 巴哈 [snA=431256](https://forum.gamer.com.tw/C.php?bsn=4212&snA=431256)、flyrabt [sn=5936089](https://home.gamer.com.tw/creationDetail.php?sn=5936089)、jay2310 [sn=6334844](https://home.gamer.com.tw/artwork.php?sn=6334844) |
| EP19 雪花之地 | — | GNJOY：完成 EP18 灰狼村最終任務、Lv200；起點霸肋門德大宅 | iRO 更新頁：Airship Infiltration（Lv200、60 分、冷卻 1 天）、Iwin Patrol（`icecastle 23/115`）、Battle Simulation；雪花、冰河裝備兌換 | **沒有任務腳本**。`db/re/instance_db.yml` 有 Id 74–78（Bagot Laboratory、Confused Snake's Nest、Iwin Patrol、Airship Destruction、Simulation Battle）的進場資料，`db/map_index.txt:1146` 有 `icecastle`，但 `npc/` 底下沒有 NPC。`quest_db.yml` 也沒有 EP19 任務 | 巴哈精華 [sn=16596](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=16596)、GNJOY [EP19 專頁](https://event.gnjoy.com.tw/Ro/ACT_20240508_ep19/ep19_UpdateInformation)；iRO 更新頁 [id=405](https://renewal.playragnarok.com/news/updatedetail.aspx?id=405)、408–410 |
| EP20 不死者 | — | iRO：Lv215、完成 EP19 主線；flyrabt：Lv215 | 蛇神副本；EP21 開放時官方削弱了 EP20 副本王（公告 218076） | **沒有** | 巴哈 [snA=436659](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436659)（已換台服版本）、flyrabt [sn=6264388](https://home.gamer.com.tw/artwork.php?sn=6264388)；iRO 更新頁 [id=422](https://renewal.playragnarok.com/news/UpdateDetail.aspx?id=422)；第三方整理站 [3ddy.qzz.io](https://3ddy.qzz.io/)（未查來歷） |
| EP21 英雄的時代 | — | GNJOY 公告 218076：Lv230、完成 EP20 主線，部分地圖 Lv220 | 每日：露那佛瑪的委託（每日擇一組，給聲望與商隊兌換證）；每日副本分簡單、普通、困難三種難度（困難在開放半年後加入） | **沒有** | 巴哈 [snA=438145](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438145)（1F 已換台服譯名）、jay2310 [sn=6307767](https://home.gamer.com.tw/artwork.php?sn=6307767)、flyrabt [sn=6266925](https://home.gamer.com.tw/artwork.php?sn=6266925)；Inven |

### 3.3 對走查的意義

- EP16.1～EP18 五個檔合計約 66,000 行，加上十幾個副本檔，是 rathena 裡最大的一塊連續任務。走查要從 EP13 的前置變數開始，一路設好 `ep16_royal`、`terra_gloria_main`、`ep17_2_main`、`ep18_main`。可以用 GM 指令直接設變數跳段，分段寫走查。
- EP16.2 的進入點是最容易弄錯的地方：rathena 只看 `ep16_royal >= 17`，網路攻略寫「七王主線結束」。走查先照 rathena 寫，另開一筆待確認。
- 天空公會任務資料站（見來源目錄 §2.1）2026-12-15 用瀏覽器確認過，EP16.1～EP21 和 CH1 都有，每筆帶座標。EP18～EP21 收的多是每日和支線，主線只有幾筆，例如 EP18「祈禱的方向」、EP21「英雄的時代」。
- EP19～EP21 與 CH1 在 rathena 沒有 NPC 腳本，寫走查不會增加覆蓋率。twRO 的來源已列在上表，等之後要自己移植時再用。

## 4. 怎麼用這張表找腳本

1. 從年表找到 EP，看「rathena」欄的檔名。
2. 確認伺服器有載入：`rg "quests_16_1" upstream/rathena/npc/re/scripts_athena.conf`（例如 `quests_16_1.txt` 在第 245 行）。沒有被 conf 指到的檔不會執行，走查也跑不到。
3. 用檔頭的 `[Official Conversion]`、`[Walkthrough Conversion]` 判斷腳本可信度，詳見 [來源目錄 §5.3](236-quest-sources.md#53-twro-和-kroiro-的差異)。
4. 用 `questinfo(` 找每個 NPC 什麼時候會出驚嘆號，這通常就是那段任務的前置條件。
