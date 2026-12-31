# 可以重複做的經驗任務

每個檔是一家任務，接和交的對話都一樣。`tools/datagen/build_agent_exp_quests.py` 會讀這裡，產生 `presets/exp_quests.json`，形狀和轉職任務相同，所以由同一套程式去做（`behavior/job_quest/`）。要不要接由 `behavior/job_quest/offers.py` 決定。

| 檔案 | 任務 |
| --- | --- |
| `society.yaml` | 朱諾怪物學會，Base 70–95，22 張地圖各一個 |
| `illusion.yaml` | 幻影調查團，Base 100 起，8 張幻影地圖 |
| `glastheim.yaml`、`nogg.yaml`、`mine.yaml` | Base 175–180 起：克雷斯特漢姆古城深淵、諾可羅德 3 樓、艾音貝赫礦山 3 樓 |
| `ep14_3.yaml` | 火焰盆地（`moro_vol`），Base 140 起，要先做完 [story_quests](../story_quests/README.md) 的 EP14.3 |
| `cor.yaml` | 虛幻浮現（EP17.1）的兩個：特別警戒區歐斯的尤斯蘭、魯杜斯的亞斯，Base 130。都要先做劇情 |
| `maison.yaml` | 賢者遺跡（EP17.2）霸肋門德大宅的：兩座發電廠、污水處理廠、圖書館、大浴池、地下倉庫，Base 130–180。要先做完「故障的中繼器」，有幾個還要做支線 |
| `rudus.yaml`、`niflheim.yaml`、`amicitia.yaml` | Base 200–240 起：魯杜斯 4 樓、尼芙菲姆密穴、廢棄研究所 |
| `wolfvill.yaml` | 灰狼村和灰狼叢林的四個委託，Base 170–200 起，要先做完 [story_quests](../story_quests/README.md) 的 EP18 前幾段 |
| `garden.yaml` | 時間庭園四個精靈的委託，Base 250，八個任務，要先做完 [story_quests](../story_quests/README.md) 的「時間庭園」 |
| `luanda.yaml`、`deep_sea.yaml` | 幻影地圖自己的每日任務，不用先做劇情：盧安達洞穴的布告欄（Base 160，四張）、水路下層的肯納（Base 180，兩個） |
| `moonlight.yaml`、`abyss.yaml`、`teddy.yaml`、`turtles.yaml`、`ant_hell.yaml`、`vampire.yaml`、`vampire_circle.yaml` | 同樣是幻影地圖自己的，要先做完那張地圖的劇情（[story_quests](../story_quests/README.md) 的 `illusion_*.yaml`）：斐揚洞穴（Base 100，一個）、第250頁（130，六個）、深淵（140，兩個）、艾音貝赫礦坑（150，兩個）、死寂良龜村（150，兩個）、螞蟻地獄（160，四個） |
| `dicastes_laponte.yaml`、`dicastes_kalipo.yaml`、`dicastes_pura.yaml`、`dicastes_tragis.yaml` | 艾爾迪卡斯特的公告任務，Base 80 起，四個人每天各給一個，由他們抽籤。要先做完 [story_quests](../story_quests/README.md) 的「艾爾迪卡斯特的邀請」 |
| `eden_b11.yaml`、`eden_b26.yaml`、`eden_b41.yaml`、`eden_b56.yaml`、`eden_b71.yaml`、`eden_b86.yaml`、`eden_b91.yaml` | 伊甸園看板，Base 11–99，檔名是最低等級 |
| `verus.yaml`、`verus_core.yaml` | 夢幻祕境（EP15.1）的打怪任務和收集核心，要先做劇情 |
| `prison.yaml`、`richard.yaml`、`werner.yaml` | 普隆德拉地下監獄、理查家的戰士修練（EP16.1）、維爾納研究所（EP16.2），要先做劇情 |
| `brigan.yaml` | 《布里刊月刊》三位記者的委託，要先替主編把人找到 |
| `rockridge.yaml`、`malaya.yaml`、`eclage.yaml`、`new_oz.yaml` | 洛克理奇岩嶺、馬來港、埃克拉珠、守護精靈之塔 3 樓，都要先做當地的劇情 |
| `nightmare.yaml` | 夢羅克金字塔夢魘的可疑的貓咪，兩層各一個：地下 1 樓 Base 100–140，地下 2 樓 125–165。不用先做劇情 |
| `eden.yaml`、`eden_100.yaml`、`eden_111.yaml` | 伊甸園每日任務裡經驗最多的：拉吉（Base 131–140）、Gelkah（100–110）、Mingmin（111–120） |
| `eden_100b.yaml`、`eden_111b.yaml`、`eden_121.yaml`、`eden_131b.yaml` | 其餘的每日任務。121–130 要先做完 [eden_quests](../eden_quests/README.md) 的 `aigu.yaml` |

伊甸園的課程、教學、運送和搜索步驟比較多，寫在 [eden_quests](../eden_quests/README.md)。

## 欄位

| 欄位 | 內容 |
| --- | --- |
| `family`、`name` | 代號；`name` 會寫在任務名稱前面 |
| `script` | rAthena 腳本，可以寫清單 |
| `way_min` | 專程去接、回來一趟大約幾分鐘，用來算划不划算；單筆不同就寫在那一筆裡 |
| `count` | 要打幾隻；單筆不同就寫在那一筆裡。要打兩種以上寫 `{怪物編號: 幾隻}`；只收東西、不算隻數寫 `0` |
| `answers` | 接任務時選哪一項，中文和英文都要寫，順序不拘。`ask`、`ask_en` 是「問這句話時才這樣答」 |
| `before` | 接之前要先做的步驟，寫法和 [job_quests](../job_quests/README.md) 一樣，例如入團、加入伊甸園 |
| `door` | 寫在 `before` 的步驟裡：這一步是走進房間的門，交任務之前也要做。寫在檔案最外層的 `door: false` 是不走 `join` 那個檔的門，給看板用 |
| `join` | 另一個檔的檔名：先做那個檔的 `before`，再做自己的。伊甸園三個檔共用加入的步驟 |
| `npc`、`town` | 全家共用的發任務 NPC，和他附近的城 |
| `after` | 要先做完哪一段劇情才接得到，寫 [story_quests](../story_quests/README.md) 裡的 `name`，要好幾段就寫清單。沒做完不會跑去問。寫在 `each` 的一筆裡，就只算那一筆的 |
| `one_at_a_time` | `true` 是這塊看板或這個人一次只能接一個。由他抽籤決定給哪一個也寫這個：拿到的不是想接的那一個時，agent 改做拿到的那一個 |
| `asks_from` | 發任務的人開口問的最低等級。抽籤抽到什麼看等級時，`each` 的 `level` 寫抽得到那一筆的最低等級，會比這個高 |
| `asks_level: false` | 發任務的人不問等級，`level`、`until` 照怪的等級寫。腳本裡其實有問的話，產生器會擋下來 |
| `renew` | 隔天要先找誰銷掉舊的紀錄，才能再接新的，寫法和 `hand_in` 一樣。冷卻任務（`again`）的時間一到就先去找他，沒交的舊任務也會一起不見 |
| `wear` | 說話時身上要穿著什麼，寫物品編號的清單。例如異種族只聽得懂戴著戒指的人說話：`[2782]` |
| `hand_in` | 交任務的人或選項和接的時候不同，就寫在這裡 |
| `hand_in_level` | `any` 是交的時候不看等級，`same` 是要和接的時候同一個範圍 |
| `fight_back` | `true` 是發任務的人站在主動怪很多的地方，離入口又遠：用蒼蠅翅膀飛近一點，路上追來的先打掉。沒寫的話一被打就去打怪，走不到他面前 |
| `needs_room` | 接或交之前背包要空幾格、負重要空多少：`{slots: 1, weight: 100}` |
| `by_words` | `true` 是腳本把經驗用算的（例如「每張的數字 × 張數」），只查腳本裡有沒有那幾個數字 |
| `each` | 一個任務一筆 |

`each` 裡面：

| 欄位 | 內容 |
| --- | --- |
| `map` | 打怪的地圖。免費傳送師去不了的會先跳過，產生時會列出來 |
| `at` 或 `npc` | 發任務的 NPC 座標；不在同一張圖就用 `npc: [地圖, x, y]` |
| `comes_out` | 發任務的 NPC 是隱形的：`[x, y]` 是走到哪裡他才會出現 |
| `level`、`until` | Base 幾級到幾級能接。沒寫 `until` 就是往上 25 級；沒有上限、而且一直都划算的寫 `275` |
| `quest` | 任務編號；第一次和之後不同時寫清單 |
| `counts` | 好幾個任務各算各的怪，就不寫 `count`，寫 `{任務編號: {怪物編號: 幾隻}}`，`quest` 要把編號全部列出來。他每次隨便給其中一個 |
| `well_pct` | NPC 站在怪堆裡：先打掉追來的，血補到這個百分比再開口。和劇情任務的 `fight_back` 加 `well_pct` 一樣 |
| `at_once` | `true` 是 `counts` 的任務一次說話就全部給，全部打完才一起交 |
| `town`、`after` | 和最上層的一樣，只管這一筆 |
| `roams`、`wait_s` | 發任務的人會走來走去（寫最遠離原位幾格）；被點到之後要等幾秒才開口。意思和 [job_quests](../job_quests/README.md) 的一樣 |
| `again` | 交完後的冷卻任務，時間沒到不能再接 |
| `exp` | `[Base, Job]` |
| `exp_times` | 腳本把 `exp` 分幾次給（一次給不了那麼多），總共是 `exp` 乘這個數 |
| `items` | 要收的東西：`item`、`count`，和從哪裡掉的 `from`（怪物、地圖、掉率） |
| `gives` | 除了經驗還給什麼 |
| `calls_by` | 目標不在地圖上，要先打倒這些怪他才出現：`[怪物編號]`。兩種都會去打 |
| `exp_more` | 腳本分兩次給經驗時，第二次的 `[Base, Job]`。`exp` 寫第一次的，算划不划算時會加起來 |
| `exp_late`、`job_exp_by_level` | 只是記下來給人看：等級離開範圍才交，或等級不同時，經驗是多少 |

產生器會檢查 NPC 座標、等級、經驗、數量、冷卻、選項的中英文，並從出沒點算出要打哪些怪、每隻多少經驗。要打的怪全部集中在一個角落時（例如洛克理奇下水道的海葵），路線只剩那一點，到了就在那裡等，不用蒼蠅翅膀找。有一項不對就不寫檔。

```bash
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables           # 重建
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables --check   # 只檢查
```
