# 139 組隊練功的證據、副本與來源

2026-12-26。[138](138-party-training-maps.md) 的依據：副本、玩家給的數字、跟這台伺服器對不起來的說法、危險技能、沒查到的東西和來源清單。

## 1. 副本

規則讀自 `upstream/rathena/npc/re/instances/` 和 `db/re/instance_db.yml`。大部分要有隊伍，由隊長開門，一個人也能開一人隊伍。副本開著的時候不能離隊、加人、踢人、換隊長（`conf/battle/instance.conf`）。

「實測」指 438（未公開） 在 ro_server 開成功過，不代表打完。其餘都沒有測。

| Base | 副本 | 入口 | 經驗（Base／Job） | 實測 |
| ---: | --- | --- | --- | --- |
| 30～60 | 波利村 | `prt_fild05` 145,235 | — | 進得去 |
| 50 | 無限之塔 | `alberta` 214,77 | 全部的怪約 2580 萬 Base | 兩人進得去 |
| 50 | 獸人的記憶 | `gef_fild10` 238,202 | 獸人英雄 5.3 萬 | 進得去 |
| 60 | 週末地下城 | `pay_arche` 44,124，星期六日 | 見 §2 | 沒有 |
| 75 | 封印的神殿 | `monk_test` 309,146 | 巴風特 244 萬 | 沒有 |
| 90／140 | 馬蘭多下水道 | `mal_in01` 172,28 | 腔棘魚 50 萬／150 萬 | 沒有 |
| 98 | 迷霧森林 | `bif_fild01` 158,340 | 40 萬／40 萬 | 沒有 |
| 99 | 莎拉的記憶 | `dali` 130,107 | 77 萬／100 萬 | 沒有 |
| 100 | 班古恩戈醫院 | `ma_dun01` 147,10 | 50 萬＋王 78 萬 | 沒有 |
| 120 | 鬼宮殿 | `dali02` 43,129 | 90 萬／50 萬 | 沒有 |
| 120 | 惡夢吉特巴 | `moc_para01` 26,95 | 怪 510 萬＋150 萬／50 萬 | 沒有 |
| 125 | 飛空艇襲擊 | `dali02` 136,79 | 10 萬／6.5 萬 | 沒有 |
| 130 | 舊克雷斯特漢姆 | `glast_01` 204,273 | 怪約 520 萬 | 沒有 |
| 130 | 查爾斯頓危機 | `verus04` 75,114 | 怪 440 萬＋150 萬／50 萬 | 沒有 |
| 130 | 布瓦亞洞窟 | `ma_fild02` 312,317 | 王 300 萬 | 沒有 |
| 130／200 | 星期五地下城 | `gef_tower` 57,170，只有星期五 | 沒算 | 沒有 |
| 140 | 巴可納瓦湖 | `ma_scene01` 174,179 | 王 251 萬 | 沒有 |
| 140 | 恐怖玩具工廠 | `xmas` 237,303 | 怪約 600 萬 | 沒有 |
| 150／180 | 隱藏花園 | `ba_maison` 120,320 | 怪約 2450 萬 | 沒有 |
| 150 | 失落的農場 | `ba_maison` 311,206 | 309 萬 | 沒有 |
| 150 | 最後的房間 | `un_myst` 163,38 | — | 沒有 |
| 160 | 比歐斯之島、摩斯洞窟 | `moro_cav` 50,64、61,69 | 摩斯洞窟的王共 440 萬 | 沒有 |

副本名稱有幾個是照英文翻的，不一定是台服的正式名稱。玩具工廠的賽琳，血量看人數：單人 2000 萬，12 人 6600 萬（S55）。

拿來練等的話，150 級以上掛圖比較快。140 級的 `iz_d04_i` 模型算出來是 4～6 人隊每人每小時約 2600 萬，和隱藏花園整趟全部的怪加起來差不多。副本適合每天解一次的人，或等級差太多、湊不成隊的時候。

日服玩家把 200 級以後的副本寫得很細，六人以上多給 20～50% 經驗，例如每次 24 G 變 30 G（S40）。那些數字是日服的，這台沒核對。

## 2. 週末地下城

`upstream/rathena/npc/re/instances/WeekendDungeon.txt`。星期六 0:00 到星期日 23:59，跟 `pay_arche` 44,124 的 Marry Jae 說話。

- 至少 Base 60，一個人的隊伍也能開。級別由開門的人選，只檢查他自己的等級。
- 一次 1 小時，之後休息 4 小時。
- 大約 100 隻怪，都是暗屬性或不死屬性一級。死掉 10 秒後在隨機位置重生，1% 變成寶箱。

| 選哪一級 | 玩家建議的隊伍等級 | 怪的 HP | Base／隻 |
| ---: | --- | ---: | ---: |
| 60 | 60～64 | 2,250 | 1,240～1,410 |
| 80 | 65～84 | 4,350 | 2,380～2,570 |
| 100 | 85～104 | 1.7 萬 | 3,150～3,370 |
| 120 | 105～124 | 3.2 萬 | 6,220～6,390 |
| 140 | 125～144 | 7.2 萬 | 1.66～1.68 萬 |
| 160 | 145～175 | 12.8～14.6 萬 | 2.90～2.92 萬 |

一點血換到約 0.22 經驗，一般同級地圖約 0.09（用這台的怪物資料算的）。玩家的做法是選高一級的副本，隊伍 3 補 9 打、2 補 10 打、1 補 11 打都有人用（S6、S5、S8）。地圖是一條長通道，一定要分區，不然所有人擠在同一塊（S7、S5）。

兩個人也能去：巴哈有人兩人隊、103 級、不吃加倍，一場拿 30～40% 等級（S5）。

## 3. 互相矛盾的說法

| 說法 | 另一邊 | 這台的情況 |
| --- | --- | --- |
| 各國攻略 38～71 級都推獸人地下洞穴一樓 | 模型把沈船 `treasure01` 排前面 | 沈船的海葵不會動，走得慢的近戰不一定划算。先走獸人洞，差距不到兩成 |
| 韓、葡攻略 83～95 級去 `gl_chyard` 打暗黑祭司 | 模型排 `dew_dun02` 第一 | `gl_chyard` 有黑暗之王，暗黑祭司很痛。沒有聖屬性就去 `dew_dun02` |
| `dew_dun02` 有 140 級的鬼火和小土人（S4） | 這台只有 85～88 級的怪 | 以這台為準 |
| 台、葡、泰攻略 110～125 級去 `ra_san01` | 模型排 `abbey02` 高很多 | `abbey02` 有 304 隻怪，但要有聖或火屬性的範圍技。沒有就去 `ra_san01` |
| 幻影地圖沒有等級懲罰（台、韓都這樣寫） | ro_server 原本沒有做 | 2026-12-26 補上（`a6c8d985`） |
| `ein_fild05` 模型算 78～104 級的第一名 | 沒有任何玩家推薦 | 怪會自爆，人工打了折扣 |
| `jupe_core` 正式服要解長任務 | 免費傳送師直接到 | 可以直接去，小心貝思波 |
| 175 以後只剩火三和古城深淵（2021 年的台灣文章） | 2024 年以後的文章有第二魔力發電廠、尼芙菲姆、研究所 | 這台都有 |
| `party.yaml` 原本寫 216 級後沒有比 `sp_rudus3` 好的圖 | 三國攻略都寫 215 去研究所、230 去二樓、240 去尼芙菲姆二樓 | 地圖和怪都在，見 138 §1 |
| 隊伍越多人經驗越多 | rAthena 的人數加成是 0 | 加成來自「打過那隻怪」，不是人數 |

這台沒有的練功圖，攻略看到就跳過：龍巢四樓、古代奧丁神殿、達納托斯塔 180 級以上的新怪、時鐘塔未知的地下層、韓服第 19 章以後的地圖（기믈레、요르、마왕성）和「유노 환상총서」系列。

## 4. 模型怎麼算

每小時擊殺數取「找怪加打怪的時間」和「重生速度」比較慢的那個，乘上平均經驗、等級懲罰和動手加成，再除以人數。

- 每個打手的傷害是假設的：50 級 400、100 級 4,000、150 級 4 萬、200 級 40 萬、250 級 300 萬。範圍技乘 2.5。
- 走路掃過的面積假設每秒 92 格。
- 自爆、打散陣形、需要特定裝備的圖再打折，折扣在 JSON 的 `practical`。

**模型把四轉的傷害估得太高。** 模型假設 200 級每人每秒 40 萬。實測拿商店武器的四轉，風鷹狩獵者 15 萬，坦克和法師約 3 萬，所以 `iz_d05_i`、`ba_pw03` 在模型裡排第一，實際上打不動。

**數字只能拿來比大小。** 對過一次：台灣玩家說廢棄研究所一樓 12 人隊一小時約 73 億 Base（S1），模型不含任何加倍時每人約 4.1 億。原文寫「整團效率 73 億」，照字面是整隊合計，平分下來每人約 6 億，含多少加倍沒寫。

每個級段 4～6 人的第一名，每人每小時 Base（模型值）：

| Base | 地圖 | 2～3 人 | 4～6 人 | 7～12 人 |
| --- | --- | ---: | ---: | ---: |
| 20～30 | `pay_dun00` | 40 萬 | 45 萬 | 73 萬 |
| 38～48 | `treasure01` | 83 萬 | 93 萬 | 150 萬 |
| 56～68 | `orcsdun02` | 117 萬 | 131 萬 | 211 萬 |
| 68～78 | `yuno_fild07` | — | 179 萬 | 288 萬 |
| 78～85 | `dew_dun02` | 219 萬 | 246 萬 | 395 萬 |
| 85～95 | `dew_dun02` | 223 萬 | 249 萬 | 401 萬 |
| 95～104 | `mag_dun02` | — | 530 萬 | 852 萬 |
| 104～113 | `juperos_01` | — | 590 萬 | 949 萬 |
| 113～125 | `abbey02` | — | 734 萬 | 1,179 萬 |
| 125～132 | `abbey02` | 692 萬 | 774 萬 | 1,245 萬 |
| 132～140 | `ba_lib` | — | 1,718 萬 | 2,760 萬 |
| 140～150 | `iz_d04_i` | 2,283 萬 | 2,557 萬 | 4,109 萬 |
| 150～160 | `tur_d03_i` | 3,914 萬 | 4,383 萬 | 7,044 萬 |
| 160～168 | `tur_d03_i` | 5,058 萬 | 5,664 萬 | 9,104 萬 |
| 168～175 | `ant_d02_i` | 6,144 萬 | 6,881 萬 | 1.1 億 |
| 175～180 | `mag_dun03` | 9,868 萬 | 1.1 億 | 1.8 億 |
| 180～185 | `ba_pw03` | — | 1.5 億 | 2.3 億 |
| 185～200 | `ba_pw03` | 1.5 億 | 1.6 億 | 2.6 億 |
| 200～215 | `iz_d05_i` | 2.1 億 | 2.4 億 | 3.8 億 |
| 215～230 | `iz_d05_i` | 3.0 億 | 3.4 億 | 5.5 億 |
| 230～240 | `amicitia2` | — | 4.5 億 | 7.2 億 |
| 240～250 | `nif_dun02` | — | 5.8 億 | 9.4 億 |
| 250～275 | `nif_dun02` | 5.9 億 | 6.6 億 | 10.6 億 |

`maps-party.json` 每列的欄位：`size`、`roles`、`from`、`to`、`map`、`map_name`、`monsters`（怪物編號）、`rank`（1 最好，0 是週末地下城）、`by`（`model` 或 `players`）、`tactics`、`gear`、`note`、`gate`（`kind`、`how`、`base`）、`attack`、`avoid`、`mob_hp`、`bosses`、`est_base_per_hour_each`、`practical`、`tested`（全部是 `false`）、`sources`。

## 5. 每張圖的危險技能

讀自 `upstream/rathena/db/re/mob_skill_db.txt`。

| 地圖 | 會放什麼 | 對策 |
| --- | --- | --- |
| `mag_dun02` | 火球、火牆、隕石術、暗黑一擊 | 火鎧 |
| `juperos_01` | 暈眩、定位攻擊 | 抗暈眩，不要站定 |
| `abbey02` | 音速投擲、毒、黑暗 | 補師隨時解狀態 |
| `ra_san01` | 音速投擲接天使之怒、沉默、卸除鎧甲 | 綠色藥水，血量留多 |
| `lhz_dun03` | 範圍魔法、隕石攻擊、鎧甲破壞 | 霸邪之陣 |
| `lhz_dun04` | 魔法效果解除、阿修羅霸凰拳、強酸火煙瓶投擲、所有卸除、塔羅牌 | 兩三個人不要去 |
| `ba_bath` | 水球術 | 水鎧 |
| `iz_d04_i` | 霜凍之術、雷鳴術 | 抗凍 |
| `tur_d04_i` | 暴風雪、岩漿噴發、音速投擲 | 抗凍，不要一次引太多。風靈龜會站著丟飛鏢（S18） |
| `mag_dun03` | 大範圍詛咒、地獄審判、連刺攻擊 | 聖水、護貝 |
| `gl_cas01_` | 盾擊、暈眩、詛咒 | 坦和輸出都要有，至少兩人（S39） |
| `ein_dun03` | 石化皮膚、治癒 | 換魔法打 |
| `ba_pw03` | 火球、火箭、暗十字 | 火鎧 |
| `iz_d05_i` | 10 級水球術、暴風雪 | 水鎧和抗凍 |
| `sp_rudus4` | 破壞頭飾、毒雲、石化皮膚 | 頭飾會壞 |
| `nif_dun01` | 出血、致命爆裂、音速投擲、石化、沉默 | 韓國玩家說比 215 級的研究所還難（S25） |
| `amicitia1`、`amicitia2` | 暴風雪、雷鳴術、火柱攻擊、強酸攻擊 | 四種屬性都會來，要減四屬性的披肩（S40） |
| `nif_dun02` | 無影之牙、大範圍出血、暗黑一擊、換屬性、反射 | 遠程物理比較安全（S40） |
| `for_dun01`、`for_dun02` | 資料裡沒有技能 | 攻擊力 2.1 萬，先用小隊試 |

## 6. 玩家的數字

| 誰 | 說什麼 | 來源 |
| --- | --- | --- |
| 台服皇家 | `tur_d04_i` 單練，有一個加倍，一小時約 1.4 億 | S18 |
| 台服拳皇 | 185～192 級奧丁優先於礦山三樓，192～200 級龍巢四樓優先 | S19 |
| 台服隊伍 | 達納托斯塔 10 樓，9 打 3 補，194 級 0% 到 196 級 11%。每人分到近 500 個光粒 | S14 |
| 台服 | 大浴池魚類 124 級就有滿經驗，無形怪要 130 級 | S15 |
| 日服 | 三個近戰打時計塔惡夢，4 樓打不動，想要詩人和像樣的前衛 | S38 |
| 日服官方 | 時計塔惡夢 2～4 人邊走邊打剛好，大鐘的石化皮膚讓物理職業吃虧 | S43 |
| 日服官方 | 生體研究所各層建議 90、95、135 級 | S42 |
| iRO | 古城深淵每日任務三種：810 萬／570 萬、200 萬／140 萬、410 萬／290 萬 | S52 |
| 韓服 | 240 級以後最多隊伍在研究所二樓，通常 1～2 隊 | S30 |
| 韓服 | 220% 經驗，244 練到 250 級約 20 小時（在這台沒有的地圖） | S28 |
| 韓服 | 據點只留 1 主教、1 皇家、1 個供 SP 的，閒人太多經驗會變少 | S24 |

## 7. 沒查到、沒測到

- 130 級以後只有 `ice_d03_i`、`ba_lib`、`iz_d04_i`、`tur_d03_i`、`ant_d02_i`、`com_d02_i`、`iz_d05_i` 用五人隊打過，見 [138 §1.1](138-party-training-maps.md#11-五人隊實測130-級以後)。其餘的入口座標和任務只讀了腳本。最該先走的是 `nif_dun01` 的任務和 `amicitia1` 的拉納。
- 沒找到印尼文的隊伍攻略。Reddit 找到的討論沒有級段和隊伍組成，沒有列入。
- `ragnaplace.com`、`mmorpgs.com.br` 擋自動讀取（403），巴西官方論壇和 iRO 的 `irunaonline` 回傳空白。YouTube 只看得到標題。
- 補師的觸媒由誰付，沒有玩家寫。
- 每種組合在這台打不打得動要靠實測。傷害是假設，四轉後的差距可能到數倍。

## 8. 來源

都在 2026-12-26 讀過。沒有列進來的還有 iRO Wiki 的朱諾和諾可羅德頁、atwiki 的達納托斯任務、Finest、Tranquil、LOKA、Ymir 四個私服 wiki，內容跟表裡的重複或跟隊伍無關。

| 編號 | 語言 | 頁面 | 拿來做什麼 |
| --- | --- | --- | --- |
| S1 | 繁中 | [巴哈：Lv.1~250 練功地區／新手入門](https://forum.gamer.com.tw/C.php?bsn=4212&snA=432859) | 每個等級段的練功圖、藥水、三轉和四轉的隊伍組成 |
| S2 | 繁中 | [巴哈：給新手／回鍋玩家的組隊練功教學](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439145) | 一輪的流程（補狀態→散開打→集結）、隊長要講清楚的事 |
| S3 | 繁中 | [巴哈：組隊隊員該知道的事](https://forum.gamer.com.tw/C.php?bsn=4212&snA=430286) | 隊員禮貌、藥水自備、離隊怎麼講 |
| S4 | 繁中 | [巴哈：組隊、單練、打寶資料統整](https://forum.gamer.com.tw/C.php?bsn=4212&snA=422814) | 各地圖適合組隊還是單練 |
| S5 | 繁中 | [巴哈：週末副本，新的練功聖地](https://forum.gamer.com.tw/C.php?bsn=4212&snA=413995) | 週末地下城的規則和各級怪物 |
| S6 | 繁中 | [巴哈：週末副本組隊配置建議](https://forum.gamer.com.tw/C.php?bsn=4212&snA=414526) | 3 補 9 打、2 補 10 打、1 補 11 打的差別 |
| S7 | 繁中 | [巴哈：數字鍵分區週末副本組隊法](https://forum.gamer.com.tw/C.php?bsn=4212&snA=414541) | 把地圖照鍵盤數字鍵分九區 |
| S8 | 繁中 | [巴哈：週末副本隊長簡易指南](https://forum.gamer.com.tw/C.php?bsn=4212&snA=420978) | 隊長的流程、選低一級的副本 |
| S9 | 繁中 | [巴哈：組隊練功簡單技巧](https://forum.gamer.com.tw/Co.php?bsn=4212&sn=1319360) | 改版前的老文：坦是「拖」怪不是「擋」怪 |
| S10 | 繁中 | [巴哈小屋：給回鍋跟新手的資料](https://home.gamer.com.tw/artwork.php?sn=5870075) | 回鍋整理，組隊只講怎麼邀獨唱 |
| S11 | 繁中 | [Ginyuki：週末副本相關筆記](https://ro.ginyuki.com/2019/09/30/post_2110.html) | 週末地下城的怪、經驗、時段 |
| S12 | 繁中 | [PTT：第一次當隊長就上手，組隊須知](https://www.ptt.cc/bbs/RO/M.1484984279.A.8F2.html) | 散打、繞圈、定點三種團，火二的完整分工 |
| S13 | 繁中 | [PTT：180 後之練功地圖](https://www.ptt.cc/bbs/RO/M.1614313362.A.D75.html) | 火三、深谷、迷藏、礦山 3 樓、奧丁、龍四的比較 |
| S14 | 繁中 | [PTT：達納托斯塔台 10 樓](https://www.ptt.cc/bbs/RO/M.1626594780.A.B59.html) | 九宮格站位，9 打手＋3 主教 |
| S15 | 繁中 | [PTT：冥想大浴池與第二魔力發電廠](https://www.ptt.cc/bbs/RO/M.1624249267.A.3C5.html) | 大浴池魚類的血不到 14 萬，124 級就有滿經驗 |
| S16 | 繁中 | [PTT：Lv.1-185 練等簡要攻略](https://www.ptt.cc/bbs/RO/M.1607929950.A.894.html) | 每級段的地圖，單練和組隊分開列 |
| S17 | 繁中 | [PTT：Lv.1-175 練等簡要攻略](https://www.ptt.cc/bbs/RO/M.1538387569.A.9D1.html) | 上一篇的前一版 |
| S18 | 繁中 | [PTT：皇家 185 心得](https://www.ptt.cc/bbs/RO/M.1592685046.A.4B5.html) | 皇家在烏龜圖怎麼引怪，一小時約 1.4 億 |
| S19 | 繁中 | [PTT：拳皇 200 等心得](https://www.ptt.cc/bbs/RO/M.1615111057.A.34C.html) | 拳皇 175～200 級換圖的順序 |
| S20 | 繁中 | [PTT：從 175 開始的浪跡農夫之路](https://www.ptt.cc/bbs/RO/M.1522281180.A.9EB.html) | 浪跡 175 以後靠副本，隊伍不好找 |
| S21 | 繁中 | [PTT：新手友善百科](https://www.ptt.cc/bbs/RO/M.1502752603.A.1AE.html) | 隊伍視窗的操作 |
| S22 | 繁中 | [PTT：中產皇家練等](https://www.ptt.cc/bbs/RO/M.1467605097.A.B49.html) | 坦克 99 級前單練，火二的團人太多 |
| S23 | 韓文 | [인벤：뉴비를 위한 파티 사냥터](https://www.inven.co.kr/board/ro/1957/1840) | 隊伍路線，從 1 級到 200 級以上 |
| S24 | 韓文 | [인벤：기본육성코스/100이상 사냥터들](https://www.inven.co.kr/board/ro/1957/1209) | 隊伍和單人的地圖，有據點和散開的打法 |
| S25 | 韓文 | [인벤：200레벨 이후의 사냥터](https://www.inven.co.kr/board/ro/1951/5045) | 尼芙菲姆密穴、研究所怎麼進去 |
| S26 | 韓文 | [인벤：원활하고 효율적인 파티사냥을 위해](https://www.inven.co.kr/board/ro/1951/7174) | 隊員禮貌、有人離隊時平均分配會關掉 |
| S27 | 韓文 | [인벤：240레벨 일퀘/니플](https://www.inven.co.kr/board/ro/1951/7207) | 240 級的每日任務和練功效率 |
| S28 | 韓文 | [인벤：240레벨 4종 사냥터](https://www.inven.co.kr/board/ro/1951/7209) | 四張 240 級地圖的每小時經驗和屬性 |
| S29 | 韓文 | [인벤：[250-265] 사냥터](https://www.inven.co.kr/board/ro/1951/7166) | 只講韓服新副本，這台沒有 |
| S30 | 韓文 | [인벤：230-250 구간 팁](https://www.inven.co.kr/board/ro/1951/5410) | 四轉後的裝備，哪張圖最多隊伍 |
| S31 | 韓文 | [인벤：레벨별 사냥터 정리](https://www.inven.co.kr/board/ro/1951/4106) | 新手的分級地圖 |
| S32 | 韓文 | [인벤：무자본 초보·복귀유저](https://www.inven.co.kr/board/ro/1951/4658) | 沒有本錢時怎麼練 |
| S33 | 韓文 | [인벤：레벨별 메모리얼 던전 가이드](https://www.inven.co.kr/board/ro/1951/6649) | 每個副本的等級、位置和獎勵 |
| S34 | 韓文 | [인벤：무명섬 수도원](https://ro.inven.co.kr/dataninfo/area/view.php?class=1934&idx=190) | 修道院要會十字驅魔攻擊的祭司或會暴風雪的巫師 |
| S35 | 韓文 | [Ruliweb：레벨별 사냥터](https://bbs.ruliweb.com/etcs/board/300781/read/58107741) | 2022 年回鍋的分級地圖 |
| S36 | 日文 | [狩場情報：覚醒後の狩場](https://ragnarokonline.blog.jp/archives/4405020.html) | 名無し 2、トール 2/3F、アビス 3、生体 4 的隊伍打法 |
| S37 | 日文 | [狩場情報：時計塔ナイトメア](https://ragnarokonline.blog.jp/archives/13384521.html) | 時計塔惡夢 1～4 樓的怪和裝備 |
| S38 | 日文 | [らぴさん：突撃！時計塔ナイトメア](https://rapismile.exblog.jp/23026573/) | 三個近戰打 4 樓打不動，想要詩人和像樣的前衛 |
| S39 | 日文 | [めっかめか：レベリングと狩場](https://milky.fc2.net/blog-entry-48.html) | 古城深淵要坦和輸出兩人以上；火三最安定 |
| S40 | 日文 | [BAPFIR：200～260lv↑ のレベリング＋MD](https://naonaoo.hatenablog.com/entry/2023/11/24/193600) | 200 級以後的地圖和副本；六人以上副本比較多 |
| S41 | 日文 | [レンジャーで行こう：生体 4F](https://scrapbox.io/ragnarok-trapmaster/%E7%94%9F%E4%BD%93%E5%B7%A5%E5%AD%A6%E7%A0%94%E7%A9%B6%E6%89%804F) | 生體研究所 4 樓的怪和技能 |
| S42 | 日文 | [GungHo 官方：生体工学研究所](https://ragnarokonline.gungho.jp/gameguide/worldmap/lighthalzen-dungeon.html) | 各層建議等級 90、95、135 |
| S43 | 日文 | [GungHo 官方電子報 vol.277](https://ragnarokonline.gungho.jp/fun/mailmagazine/backnumber/2014/vol277/) | 2～4 人邊走邊打剛好，物理職業吃虧 |
| S44 | 日文 | [官方部落格：修道院に通って転生を目指そう](https://ro-blog.livedoor.biz/archives/28709.html) | 修道院的隊伍練法 |
| S45 | 日文 | [4Gamer：名もなき島の修道院](https://www.4gamer.net/games/001/G000183/20080225035/) | 修道院怪物和建議隊伍 |
| S46 | 日文 | [4Gamer：生体工学研究所 4F](https://www.4gamer.net/games/001/G000183/20120609013/) | 4 樓分身各自的攻擊 |
| S47 | 日文 | [GAME Watch：修道院更新](https://game.watch.impress.co.jp/docs/20080226/ragna.htm) | 修道院要法師、盾職、補師平衡的隊伍 |
| S48 | 日文 | [ジェネティックの狩場（後編）](https://nokoriga123.hatenablog.com/entry/2022/10/31/000457) | 基因的地圖和副本，多半講單練 |
| S49 | 英文 | [iRO Wiki：Leveling Spots](https://irowiki.org/wiki/Leveling_Spots) | 每級段的地圖和怪物表 |
| S50 | 英文 | [iRO Wiki：Leveling Spots（舊版）](https://www.irowiki.org/wiki/Leveling_Spots/Old) | 三轉前後的隊伍地圖 |
| S51 | 英文 | [iRO Wiki：Party](https://irowiki.org/wiki/Party) | 怎麼開隊伍、換隊長、分配方式 |
| S52 | 英文 | [iRO Wiki：Glast Heim Abyss](https://irowiki.org/wiki/Glast_Heim_Abyss) | 每日任務 810 萬／570 萬等三種 |
| S53 | 英文 | [iRO Wiki：Magma Dungeon F3](https://irowiki.org/wiki/Magma_Dungeon_F3) | 火三的怪物和任務 |
| S54 | 英文 | [iRO Wiki：Old Glast Heim](https://irowiki.org/wiki/Old_Glast_Heim) | 舊時代的克雷斯特漢姆副本流程 |
| S55 | 英文 | [iRO Wiki：Horror Toy Factory](https://irowiki.org/wiki/Horror_Toy_Factory) | 賽琳的血：單人 2000 萬，12 人 6600 萬 |
| S56 | 英文 | [iRO Wiki：Endless Tower](https://irowiki.org/wiki/Endless_Tower) | 無限之塔每層的怪 |
| S57 | 英文 | [iRO：New 185 Level Cap](https://renewal.playragnarok.com/news/updatedetail.aspx?id=333) | 185 級改版說明，新圖的進入等級 |
| S58 | 英文 | [ChronoRO：New Player Guide](https://chrono-realm.com/wiki/index.php/New_Player_Guide) | 私服的分級地圖 |
| S59 | 英文 | [RevivalRO Freya Wiki：Leveling](https://freyawiki.ragnarevival.com/_export/xhtml/leveling) | 私服的分級地圖 |
| S60 | 英文 | [MuhRO：Newbie Guide To Mid Game](https://wiki.muhro.eu/Penghaw%27s_Newbie_Guide_To_Mid_Game) | 一路到 240 級的地圖 |
| S61 | 英文 | [Hazy Forest：Memories of Thanatos](https://hazyforest.com/instances:thanatos) | 達納托斯副本的站位 |
| S62 | 英文 | [RateMyServer：Instance Dungeon Basic Guide](https://ratemyserver.net/instance_info.php) | 副本系統的規則 |
| S63 | 葡文 | [MeuRag：Guia de UP LatamRO](https://www.meurag.com/guias/up) | 每級段的隊伍和單人路線，2026-12-22 更新 |
| S64 | 葡文 | [myROverse：Rotas de Leveling](https://myroverse.com/ro-latam-guia-de-up-rotas-de-leveling/) | 拉丁美洲服的路線 |
| S65 | 西文 | [AtlantisRO：Guía de Leveo Renewal](https://www.atlantis-ro.com/foro/topic/83-guia-de-leveo-renewal/) | 分級地圖 |
| S66 | 西文 | [AtlantisRO：Guía De Leveo 0-175](https://www.atlantis-ro.com/foro/topic/2354-guia-de-leveo-0-175/) | 分級地圖，到 175 |
| S67 | 泰文 | [Kamonway：แมพเก็บเลเวล Class 3 ช่วง 99-175](https://www.kamonway.com/2021/05/09/ro-ggt-leveling-map-99-175/) | 三轉的地圖 |
| S68 | 泰文 | [This Is Game Thailand：เลเวล 150-200](https://thisisgamethailand.com/games/console-pc/pc/recommended-levels-150-200-ragnarok-class-3-ggt/) | 三轉後段的地圖 |

[回練功地圖](README.md)
