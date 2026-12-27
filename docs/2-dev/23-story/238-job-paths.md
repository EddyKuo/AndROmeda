# 238 每個職業從初心者到四轉的流程與測試

2026-12-19 整理。這份文件寫 20 條路線，每個四轉職業一條。每條都由同一個角色從初心者開始，照 NPC 任務一路轉到四轉，可以重跑，也會自動檢查結果。

- 流程檔：`ro_server/tools/gate/npc_walks/job_paths.json`
- 走查工具的欄位說明：[235](235-npc-quest-walkthrough-tests.md)
- 任務攻略的網站：[236](236-quest-sources.md)
- 給玩家看的步驟與截圖：[111](../../1-guide/11-job-change/111-job-change-basics.md)

## 1. 先看這裡：哪些是真的任務，哪些是 GM 指令

| 部分 | 怎麼走 |
| --- | --- |
| 新手、一轉、二轉、轉生、進階二轉、三轉的任務 | 跟 NPC 對話，伺服器自己轉職 |
| 中間的等級、技能點、材料 | GM 指令（`@blvl`、`@jlvl`、`@allskill`、`@item`）。**沒有測練功** |
| 部分試煉的打怪、等待室、任務進度 | 用測試工具直接設成完成，細節在各走查檔的註解 |
| 拳皇（4239）、獵靈士（4240） | `@job`。rAthena 沒有轉職腳本 |
| 四轉 | 魂靈師用 rAthena 的任務，生命締造者用我們自己寫的（239 §7.3（未公開））。其他 18 個都用 `@job`，因為 rAthena 沒有四轉的轉職腳本；ro_server 後來加了直接轉職的 NPC（[536](../../5-research/53-server/536-fourth-job-change.md)），這份測試還沒用到他 |

所以「通過」的意思是：任務對話走得完、條件檢查會放行、轉出來的職業正確，而且前一個任務留下的狀態不會卡住下一個。用 `@job` 的 18 個四轉還沒有任務，要自己寫 NPC，做法見 [231](231-adding-story-quests.md)。

## 2. 怎麼跑

PostgreSQL 容器（`ro-server-pg-1`）要先開著，並建置 Debug 版：

```
dotnet build ro_server/RoServer.slnx -c Debug
```

跑全部 20 條：

```
python ro_server/tools/gate/npc_coverage.py --work <work>/jobpath --config Debug --shards 10 --port-base 8900 --db ro_jobpath --no-crawl --walks ro_server/tools/gate/npc_walks/job_paths.json --split-walks
```

每條路線會印一行 JSON，`errors` 是空的、`done` 等於 `steps` 就是通過；`jobs` 列出沿路的職業代號。

- `--split-walks` 把路線分給各個 shard，並讓 `rand` 的輪替在每條路線開始時歸零，這樣結果不受前一條影響。
- 只想跑一條時，把那條複製到另一個 JSON 檔，放在同一個資料夾。
- Git Bash 會改寫指令裡的 `F:/...` 路徑，逗號隔開的清單尤其容易壞。請用相對路徑。

改了流程檔之後，重新產生第 4 節的表：

```
python tools/docs/build_job_paths.py
```

## 3. 每一段要什麼條件

| 段落 | 條件 | 走查怎麼準備 |
| --- | --- | --- |
| 新手 → 一轉 | 職業等級到上限，技能點用完 | `@jlvl 9`、`@allskill` |
| 一轉 → 二轉 | 職業等級 40 以上。50 級時多數公會免收材料 | 等級調滿，材料用 `@item` |
| 二轉 → 轉生 | 基本 99、職業 50，付 1,285,000 zeny 讀尤彌爾之書。見到女武神時身上不能有東西、錢、手推車、獵鷹或坐騎，技能點也要用完 | `!unequip`、`@itemreset`、`@zeny -2000000000` |
| 進階初學者 → 進階一轉 | 跟一轉同一個公會，只要對話 | `@jlvl 9`、`@allskill` |
| 進階一轉 → 進階二轉 | 職業等級 40 以上，到瓦爾基里找對應的 NPC | 等級調滿 |
| 進階二轉 → 三轉 | 基本 99、職業 50 以上，多數要技能點用完 | `!unequip`、`@itemreset`、`@jlvl 69`、`@allskill` |
| 三轉 → 四轉 | 生命締造者：基本 200、職業 70，技能點用完，不能騎乘。魂靈師：基本 200、職業 60。其他沒有轉職任務 | 等級調滿後走任務，沒有任務的用 `@job` |

擴充職業（超級初學者、跆拳、忍者、神槍手、召喚師）不轉生，直接從一轉往後走。

## 4. 各職業流程

這一節由 `tools/docs/build_job_paths.py` 產生，不要手改。

- NPC 依走查第一次遇到的順序排，同一個 NPC 回頭再找不重列。完整步驟與答案看流程檔。
- 名稱開頭是 `#` 的是踩上去就觸發的隱形 NPC。英文名稱是對照表裡沒有中文的。

<!-- job-paths:begin -->

### 4.1 盧恩龍爵

走查：`path-dragon-knight`，140 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 劍士（1） | 劍士公會服務人員（izlude_in 74,172） |
| 二轉 | 騎士（7） | 普隆德拉 騎士團長（prt_in 88,101）、忠實的 騎士（prt_in 75,107）、名譽的 騎士（prt_in 71,91）、武藝的 騎士（prt_in 79,94）、Knight Windsor（job_knt 89,106）、有禮貌的 騎士（prt_in 69,107）、虔誠的騎士（prt_in 70,99）、謙讓的騎士（prt_in 87,92） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階劍士（4002） | 劍士公會服務人員（izlude_in 74,172） |
| 進階二轉 | 騎士領主（4008） | Lord Knight（valkyrie 44,39） |
| 三轉 | 盧恩騎士（4060） | 敢死隊隊員（gl_knt02 150,55）、紅蓮盧恩騎士 雷諾亞（job3_rune01 55,50）、Runes and Rune Knights（job3_rune01 40,54）、The Principles of Runes（job3_rune01 43,44）、Runes, Make & Use（job3_rune01 50,36）、Rune Furnace（job3_rune01 58,51）、漆黑盧恩騎士 貝皮諾（job3_rune01 114,50）、賢者的守護盧恩騎士（mid_camp 238,250）、賢者 塞爾培奧尼（mid_camp 235,250）、盧恩騎士的引導者 隆貝爾戈（glast_01 44,363）、裝扮華麗的騎士（prt_in 162,24）、#Barricade1（spl_fild02 13,241）、敢死隊隊長底格里斯（job3_rune01 80,60）、盧恩騎士 盧納里亞（job3_rune01 90,50）、派駐盧恩騎士幹員（mid_camp 13,138）、派駐盧恩騎士幹員（spl_fild01 361,327） |
| 四轉 | 盧恩龍爵（4252） | `@job 4252`（沒有轉職腳本） |

### 4.2 帝國聖衛軍

走查：`path-imperial-guard`，74 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 劍士（1） | 劍士公會服務人員（izlude_in 74,172） |
| 二轉 | 十字軍（14） | 十字軍 領袖（prt_cas 251,75）、受苦難 者（prt_cas 238,94）、聖堂 騎士（prt_church 95,127）、守護 騎士（prt_cas 261,101）、Patron Knight（job_cru 24,187） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階劍士（4002） | 劍士公會服務人員（izlude_in 74,172） |
| 進階二轉 | 聖殿十字軍（4015） | Paladin（valkyrie 53,39） |
| 三轉 | 皇家禁衛隊（4073） | 中年紳士（prt_cas 172,275）、#Clue of traces（gl_church 158,100）、Delicate trace（gl_church 173,88）、Delicate trace（gl_church 158,103）、Delicate trace（gl_church 139,90）、Delicate trace（gl_church 126,62）、Memory of King Schmidtz（glast_01 240,366） |
| 四轉 | 帝國聖衛軍（4258） | `@job 4258`（沒有轉職腳本） |

### 4.3 禁咒魔導士

走查：`path-arch-mage`，99 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 魔法師（2） | 公會服務人員（geffen_in 164,124） |
| 二轉 | 巫師（9） | 魔法工會 相關人員（gef_tower 111,37）、陰沈的巫師（gef_tower 102,24）、Arena Assistant（job_wiz 50,165） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階魔法師（4003） | 公會服務人員（geffen_in 164,124） |
| 進階二轉 | 超魔導師（4010） | High Wizard（valkyrie 44,47） |
| 三轉 | 咒術士（4061） | #distorted_space_1（morocc 95,132）、助理（spl_in02 77,107）、#distorted_space_2（splendide 141,284）、助理（spl_in02 78,110）、助理（spl_in02 84,103）、公會會長（spl_in02 80,108）、儒（spl_in02 60,231）、Yoop（job3_war01 22,22）、Ebein（job3_war01 29,25）、Button Girl（job3_war01 1,2） |
| 四轉 | 禁咒魔導士（4255） | `@job 4255`（沒有轉職腳本） |

### 4.4 元素支配者

走查：`path-elemental-master`，78 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 魔法師（2） | 公會服務人員（geffen_in 164,124） |
| 二轉 | 賢者（16） | 學院 院長（yuno_in02 38,61）、學院 相關人員（yuno_in03 154,35）、術課考試　教授（yuno_in03 169,180）、筆試 考試 教授（yuno_in03 105,177）、Test Helper（job_sage 50,165）、歷史課 教授（yuno_in03 62,176） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階魔法師（4003） | 公會服務人員（geffen_in 164,124） |
| 進階二轉 | 智者（4017） | Scholar（valkyrie 53,47） |
| 三轉 | 妖術師（4074） | 梅利托（gef_tower 102,34）、卡拉卡斯（gef_tower 113,161）、元素精靈探測棒（thor_v01 64,252）、元素精靈探測棒（ice_dun01 274,274）、元素精靈探測棒（mjo_dun03 200,141）、元素精靈探測棒（gon_dun02 195,190） |
| 四轉 | 元素支配者（4261） | `@job 4261`（沒有轉職腳本） |

### 4.5 風鷹狩獵者

走查：`path-windhawk`，88 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 弓箭手（3） | 工會服務人員（payon_in02 64,71） |
| 二轉 | 獵人（11） | 獵人 公會員（hu_in01 386,373）、獵人公會 考試報名人員（hu_in01 382,382）、獵人（payon_in03 131,7）、獵人（payon_in02 21,31）、Guide（job_hunte 178,32） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階弓箭手（4004） | 工會服務人員（payon_in02 64,71） |
| 進階二轉 | 神射手（4012） | Sniper（valkyrie 44,55） |
| 三轉 | 遊俠（4062） | 術課考官提耶德魯（tur_dun01 91,169）、Ranger Master（job3_rang01 90,43）、生存教官瑞斯可（tur_dun01 156,36）、Test Waiting Room（job3_rang01 30,44） |
| 四轉 | 風鷹狩獵者（4257） | `@job 4257`（沒有轉職腳本） |

### 4.6 天籟頌者

走查：`path-troubadour`，101 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 弓箭手（3） | 工會服務人員（payon_in02 64,71） |
| 二轉 | 吟遊詩人（19） | Wandering Bard（comodo 226,123） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階弓箭手（4004） | 工會服務人員（payon_in02 64,71） |
| 進階二轉 | 搞笑藝人（4020） | Minstrel（valkyrie 53,54） |
| 三轉 | 宮廷樂師（4075） | 親切的阿姨（prontera 141,97）、戴眼鏡的人（prontera 140,331）、女人（prontera 146,218）、卡利安（hu_in01 267,5）、走音大叔（hu_in01 361,103）、店長金喀嚓（yuno 143,170）、阿姨（ra_in01 358,130）、獨木舟達人（comodo 192,119）、阿姨（comodo 159,316）、卡利安（prt_in 94,172）、=提醒=（ve_fild07 131,132）、吟遊詩人（alberta 196,133）、卡利安（airplane 222,67）、#min_receipt（tha_scene01 140,200）、Little girl（lighthalzen 155,119）、#jmRachelHotel（ra_in01 361,129）、#jmTransfer news（moc_fild16 206,232）、#jmAldebaran Clock Tower（aldebaran 140,130）、#jmprt1（prontera 155,40）、#prtjm4（prontera 155,48） |
| 四轉 | 天籟頌者（4263） | `@job 4263`（沒有轉職腳本） |

### 4.7 樂之舞靈

走查：`path-trouvere`，82 步，女性角色。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 弓箭手（3） | 工會服務人員（payon_in02 64,71） |
| 二轉 | 舞孃（20） | 耶伊樂（job_duncer 43,93）、保羅瓦朱（job_duncer 95,93） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階弓箭手（4004） | 工會服務人員（payon_in02 64,71） |
| 進階二轉 | 冷豔舞姬（4021） | Gypsy（valkyrie 53,56） |
| 三轉 | 浪姬舞者（4076） | 公演工作人員（xmas 132,143）、無奈的宮廷樂師（comodo 140,86）、發呆的女人（hu_in01 305,251）、金舞孃（hu_fild05 342,130）、浪姬舞者志願生小伊（xmas 162,209）、浪姬舞者志願生咪咪（xmas 163,209）、#fildshout04（hu_fild05 323,175）、#wandergogo（xmas 148,131）、金舞孃（xmas 147,135） |
| 四轉 | 樂之舞靈（4264） | `@job 4264`（沒有轉職腳本） |

### 4.8 樞機主教

走查：`path-cardinal`，96 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 服事（4） | 聖堂　神父（prt_church 184,41） |
| 二轉 | 祭司（8） | 神官（prt_church 16,41）、Peter S. Alberto（job_prist 24,187）、Peter S. Alberto#2（job_prist 23,187）、奉獻的修女（prt_church 27,24） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階服事（4005） | 聖堂　神父（prt_church 184,41） |
| 進階二轉 | 神官（4009） | High Priest（valkyrie 44,42） |
| 三轉 | 大主教（4063） | 迪耶神父（umbala 139,227）、汶巴拉小朋友（umbala 137,227）、祈禱的修女（hu_in01 205,204）、Valkyrie（job3_arch01 29,34）、祈禱的神父（prt_church 103,88）、#arch_pilgrimage（yggdrasil01 220,47）、#wherearch01（odin_tem02 30,181）、#wherearch02（odin_tem02 30,335）、#find_val（odin_tem02 282,263）、巴基利幻影（odin_tem02 281,275）、#arch_1_01（job3_arch02 112,73）、#arch_1_10（job3_arch02 255,268）、#arch_1_boss（job3_arch02 203,286）、Valkyrie（job3_arch02 113,327）、#arch_2_01（job3_arch02 132,323）、#arch_2_02（job3_arch02 167,313）、#arch_2_boss（job3_arch02 206,113）、Valkyrie（job3_arch02 244,46）、#arch_3_02（job3_arch02 307,200）、#arch_3_03（job3_arch02 296,216）、#arch_3_01（job3_arch02 284,159）、#arch_end_eff（job3_arch02 290,221）、#arch_end（job3_arch02 279,234）、Valkyrie of the heavens（job3_arch02 273,235） |
| 四轉 | 樞機主教（4256） | `@job 4256`（沒有轉職腳本） |

### 4.9 聖裁者

走查：`path-inquisitor`，79 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 服事（4） | 聖堂　神父（prt_church 184,41） |
| 二轉 | 武道家（15） | 修道僧（prt_monk 59,247）、長老（monk_in 99,58）、道武俠（prt_monk 251,255）、富海（prt_monk 57,179）、守門將（prt_monk 199,169）、助教（monk_test 329,61）、Hyunmoo（job_monk 225,180）、助教（prt_monk 225,180）、道文（monk_test 319,139）、考試 監督（monk_test 82,85） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階服事（4005） | 聖堂　神父（prt_church 184,41） |
| 進階二轉 | 武術宗師（4016） | Champion（valkyrie 53,42） |
| 三轉 | 修羅（4077） | 酒店女服務員（ve_in 244,126）、格鬥家（ve_in 98,159）、博迪（yuno_fild07 254,176）、Bruno（sword_1-1 222,169）、Master（sword_1-1 223,167）、金克雷（ve_in 237,125）、斯拉吉沃（ve_in 241,128）、#Suraryokan（ve_in 97,149） |
| 四轉 | 聖裁者（4262） | `@job 4262`（沒有轉職腳本） |

### 4.10 機甲神匠

走查：`path-meister`，83 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 商人（5） | 商人公會會員（alberta_in 53,43） |
| 二轉 | 鐵匠（10） | 工會會員（ein_in01 18,28）、工會相關人員（ein_in01 201,27）、巴伊斯里特（geffen 46,164）、修咖巴殷（morocc 27,112）、哥倫卡史特（lighthalzen 209,80）、鐵痞子（payon 214,79）、逼爾馬爾柯（hugel 168,183）、鐵匠工會員（ein_in01 24,41） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階商人（4006） | 商人公會會員（alberta_in 53,43） |
| 進階二轉 | 神工匠（4011） | MasterSmith（valkyrie 44,50） |
| 三轉 | 機械工匠（4064） | 蔡宜辛（yuno 129,156）、學者（jupe_cave 37,55）、鬼火（jupe_core2 149,273）、鬼火（jupe_core2 53,75）、鬼火（jupe_core2 242,62）、#Foothold2（jupe_core2 272,149）、#Foothold（jupe_core2 29,150）、#Door（jupe_core2 288,142）、#Acquiring Knowledge（jupe_core2 149,34） |
| 四轉 | 機甲神匠（4253） | `@job 4253`（沒有轉職腳本） |

### 4.11 生命締造者

走查：`path-biolo`，131 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 商人（5） | 商人公會會員（alberta_in 53,43） |
| 二轉 | 鍊金術師（18） | 鍊金術師 組合員（alde_alche 27,185）、怪癖的 鍊金術師（alde_alche 175,107）、研究者（alde_alche 13,15）、實驗專家（alde_alche 79,19）、首席研究員（alde_alche 145,19）、精通 鍊金術師（alde_alche 101,184） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階商人（4006） | 商人公會會員（alberta_in 53,43） |
| 進階二轉 | 創造者（4019） | Biochemist（valkyrie 53,50） |
| 三轉 | 基因學者（4078） | 德布梨絲（job3_gen01 25,58）、黛米凱柏林（job3_gen01 91,48）、Delivery Box（job3_gen01 83,72）、Testing Table（job3_gen01 7,50）、警告（job3_gen01 18,39）、鍊金術師公會人員（alde_alche 35,186）、Bigibigi Grass（job3_gen01 36,55）、Plant Guide（job3_gen01 12,56）、Muka Tree（job3_gen01 36,45）、Bogi Vine（job3_gen01 42,55）、Aolatura（job3_gen01 30,58）、Congra（job3_gen01 30,63）、Sticky Grass（job3_gen01 32,38）、Scattered Stuff（job3_gen01 84,45）、Scattered Stuff（job3_gen01 77,41）、Scattered Stuff（job3_gen01 78,57）、Scattered Stuff（job3_gen01 89,59）、Scattered Stuff（job3_gen01 90,51）、Scattered Stuff（job3_gen01 83,27）、Scattered Stuff（job3_gen01 74,45）、The gaze of Devries（job3_gen01 24,32） |
| 四轉 | 生命締造者（4259） | 阿爾迪納（verus04 157,165）、垃圾堆（verus04 28,115）、沒有門牌的門（verus04 53,263）、克雷爾（job4_bio 31,30）、滿是灰塵的書（job4_bio 22,33）、滿是灰塵的書（job4_bio 16,36）、滿是灰塵的書（job4_bio 27,23）、乾淨的書桌（job4_bio 27,37） |

### 4.12 十字影武

走查：`path-shadow-cross`，151 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 盜賊（6） | 公會服務人員（moc_prydb1 39,129）、公會服務人員（moc_prydb1 42,133） |
| 二轉 | 刺客（12） | 工會員（in_moc_16 19,33）、工會相關人員（in_moc_16 25,90）、轉職考試 服務人員（in_moc_16 21,165）、丹驖（in_moc_16 89,98）、工會長（in_moc_16 149,80） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階盜賊（4007） | 公會服務人員（moc_prydb1 39,129） |
| 進階二轉 | 十字刺客（4013） | Assassin Cross（valkyrie 44,58） |
| 三轉 | 十字斬首者（4065） | 妲吾拉（job3_guil01 82,95）、梅雪（job3_guil01 16,20）、服務生（ve_in 228,108）、年輕商人（ve_in 246,303）、守望相助隊員（veins 291,215）、攤販（veins 187,143）、村子老人（veins 235,126）、少女（veins 223,180）、俄斯特 拉發（ra_in01 175,196）、Girl（ve_fild02 330,384）、貝爾卡塞（job3_guil01 148,53）、#gate_to_guil05（job3_guil01 80,77）、#gate_to_guil07（job3_guil01 51,55）、#gate_to_guil09（job3_guil01 51,44）、Guild Member（que_job01 75,96）、#ghostestilla_3rdgc（veins 337,284）、艾絲緹妲（job3_guil01 79,15）、#3rdgc_battleroom01（veins 206,56）、A man with black clothes（job3_guil02 51,43）、Dandelion（job3_guil02 49,43）、基爾克 撒拉（rachel 115,77） |
| 四轉 | 十字影武（4254） | `@job 4254`（沒有轉職腳本） |

### 4.13 深淵追跡者

走查：`path-abyss-chaser`，144 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 盜賊（6） | 公會服務人員（moc_prydb1 39,129）、公會服務人員（moc_prydb1 42,133） |
| 二轉 | 流氓（17） | Thug（moc_ruins 86,103）、流氓 工會員（in_rogue 363,122）、司馬斯拉托（in_rogue 376,23）、Warp（cmd_fild09 106,195）、阿拉甘 Jr.（in_rogue 244,39） |
| 轉生 | 進階初學者（4001） | 梅泰伍司 詩夫（yuno_in02 88,164）、Book of Ymir（yuno_in02 93,207）、Heart of Ymir（yuno_in05 49,43）、Valkyrie（valkyrie 48,86） |
| 進階一轉 | 進階盜賊（4007） | 公會服務人員（moc_prydb1 39,129） |
| 進階二轉 | 神行太保（4018） | Stalker（valkyrie 53,58） |
| 三轉 | 魅影追蹤者（4079） | 紅色火焰（ice_dun02 206,223）、紅色火焰（niflheim 230,276）、店長（s_atelier 25,75）、維森特（s_atelier 73,65）、杜姆克（s_atelier 70,66）、店長（s_atelier 168,65）、店長（s_atelier 167,129）、店員邁克斯（s_atelier 29,119）、店員媞堤卡（s_atelier 136,70）、店員理美GX（s_atelier 124,128）、店員比托（s_atelier 26,68）、????（job3_sha01 22,78）、????（job3_sha01 25,28）、????（job3_sha01 73,80）、????（job3_sha01 71,27）、後街少女（morocc 156,70）、男性公會會員（in_rogue 376,100）、女性公會會員（in_rogue 379,99）、可怕的大叔（in_rogue 379,101）、店長（s_atelier 65,123）、藍色火焰（tur_dun03 38,209） |
| 四轉 | 深淵追跡者（4260） | `@job 4260`（沒有轉職腳本） |

### 4.14 終極初學者

走查：`path-hyper-novice`，27 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 超級初學者（23） | 特智雷洛（aldeba_in 223,167） |
| 二轉 | 擴充型超級初學者（4190） | 亞瑟雷（aldeba_in 216,169）、史努比（beach_dun2 119,92）、史酷比（airplane 33,47） |
| 四轉 | 終極初學者（4307） | `@job 4307`（沒有轉職腳本） |

### 4.15 天帝

走查：`path-sky-emperor`，34 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 跆拳少年少女（4046） | 鳳凰（payon_in01 62,10） |
| 二轉 | 拳聖（4047） | 武賢（payon 215,102）、流浪武道家（comodo 172,230）、Daru（job_star 29,33）、Beeryu（job_star 95,33）、Cheehee（job_star 161,33） |
| 三轉 | 拳皇（4239） | `@job 4239`（沒有轉職腳本） |
| 四轉 | 天帝（4302） | `@job 4302`（沒有轉職腳本） |

### 4.16 契靈士

走查：`path-soul-ascetic`，29 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 跆拳少年少女（4046） | 鳳凰（payon_in01 62,10） |
| 二轉 | 悟靈士（4049） | 小孩（morocc_in 174,30）、Maia（job_soul 35,30）、Monk Spirit（job_soul 30,35） |
| 三轉 | 獵靈士（4240） | `@job 4240`（沒有轉職腳本） |
| 四轉 | 契靈士（4303） | `@job 4303`（沒有轉職腳本） |

### 4.17 流浪忍者

走查：`path-shinkiro`，51 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 忍者（25） | 庫烏佳-加伊（que_ng 30,65）、[奇怪的男子]（einbroch 184,194） |
| 二轉 | 日影忍者（4211） | Start（que_ng 28,156）、Wall with a Drawing（que_ng 21,76）、Old Man（job_ko 25,115）、Kuuga Gai（job_ko 81,124）、Sight（job_ko 57,16）、Sight（job_ko 46,41）、Red Leopard Joe（job_ko 127,125）、Crafting Tools（job_ko 131,124）、Refinement Tools（job_ko 121,121）、Leader Gion（job_ko 148,46） |
| 四轉 | 流浪忍者（4304） | `@job 4304`（沒有轉職腳本） |

### 4.18 疾風忍者

走查：`path-shiranui`，51 步，女性角色。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 忍者（25） | 庫烏佳-加伊（que_ng 30,65）、[奇怪的男子]（einbroch 184,194） |
| 二轉 | 月影忍者（4212） | Start（que_ng 28,156）、Wall with a Drawing（que_ng 21,76）、Old Man（job_ko 25,115）、Kuuga Gai（job_ko 81,124）、Sight（job_ko 57,16）、Sight（job_ko 46,41）、Red Leopard Joe（job_ko 127,125）、Crafting Tools（job_ko 131,124）、Refinement Tools（job_ko 121,121）、Leader Gion（job_ko 148,46） |
| 四轉 | 疾風忍者（4305） | `@job 4305`（沒有轉職腳本） |

### 4.19 夜行使

走查：`path-night-watch`，33 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 新手 | 初學者（0） | 傷患（iz_int 56,32）、#ship_out（iz_int 56,15）、船長（int_land 78,103）、魯米（int_land 73,100）、船員（int_land 58,69）、#intro_to_izlude（int_land 49,57）、#to_ac01（izlude 125,257）、Academy Receptionist（iz_ac01 100,39） |
| 一轉 | 神槍手（24） | 米勒大師（que_ng 152,167）、Wise Bull Horn（payon 184,65） |
| 二轉 | 叛亂者（4215） | 可疑的男子（moc_fild12 261,318）、酒店門衛（einbroch 54,97）、Kulbertinov（job_gun 86,29）、Elwin Conick（job_gun 19,24）、Elwin Conick（job_gun 117,46）、Elwin Conick（job_gun 198,39）、Ivan Sidorenko（job_gun 120,138）、Ivan Sidorenko（job_gun 220,132） |
| 四轉 | 夜行使（4306） | `@job 4306`（沒有轉職腳本） |

### 4.20 魂靈師

走查：`path-spirit-handler`，18 步。

| 階段 | 職業（代號） | 依序要找的 NPC |
| --- | --- | --- |
| 一轉 | 召喚師（4218） | 創角就是這個職業（走查用 `@job` 代替創角） |
| 四轉 | 魂靈師（4308） | 委託佈告欄（payon 165,116）、木工廠職員（payon 252,297）、木匠張木柴（pay_fild08 157,129）、壞掉的工具（pay_fild08 155,128）、凌亂的蹤跡（pay_fild08 153,116）、凌亂的蹤跡（pay_fild08 137,88）、凌亂的蹤跡（pay_fild08 165,68）、凌亂的蹤跡（pay_fild08 214,89）、凌亂的蹤跡（pay_fild09 31,87）、一堆食物（payon 233,159）、可疑的晃動（pay_fild09 108,346） |

<!-- job-paths:end -->

## 5. 整理出來的經驗

### 寫流程

- **把現成的任務接起來，不要重寫。** `use` 直接引用別的走查，再用 `from`、`to`、`skip`、`patch` 取要的部分。任務改了只要改一個地方。
- **每一段結尾都檢查職業。** `expect` 比對職業代號、等級和地圖。少了它，前面轉職失敗，後面還會繼續走，最後看到的錯誤離原因很遠。
- **單獨能過，接起來不一定能過。** 遊俠的試煉要空背包，單獨走時是空的；接在轉生後面時，身上有女武神送的武器和防具，就進不去。
- **先看 rAthena 腳本的條件再寫步驟。** 重點看 `Weight`、`SkillPoint`、`JobLevel`、`Zeny` 和任務變數。

### GM 指令的陷阱

- `@itemreset` 不會刪穿在身上的裝備。要先 `!unequip`，再清一次。
- `@delitem` 在身上沒有該物品時也算成功，不能用來檢查東西有沒有拿到，要用 `have`。
- `@allskill` 會把技能點用完。公會要求技能點是 0，所以升完等級都要再做一次。
- `@hide` 是切換，下兩次等於沒下。
- `@job` 轉成目前的職業會失敗。
- `@save` 會改掉存檔點。不要在真的在玩的角色上拿它來存進度。

### 走查工具

- 同一格有兩個 NPC 時，要用名稱分辨，只看座標會點錯人。
- 轉職會脫掉新職業不能穿的裝備。工具要跟著伺服器的通知更新，不然會去脫一件已經脫掉的裝備，然後一直等不到回應。
- 腳本裡的 `rand` 會影響結果。走查時用固定的輪替，並在每條路線開始前歸零，重跑才會一樣。
- `@warp` 之後馬上又換地圖，第二次容易漏掉。改成 `touch` 加 `expectWarp`。

### 這次修到的伺服器問題

- 弓箭手系轉生後會被傳到裴揚一格不能站人的座標，原本傳送失敗。現在跟 rAthena 一樣接受。
- 卸下按鈕原本放不掉獵鷹和坐騎，女武神會一直拒絕轉生。已修正。

## 6. 結果

2026-12-19 在本機的 `ro_server`（Debug 版、獨立測試資料庫）跑，20 條路線全部走完，每一段的職業檢查都通過。

| 輪次 | 結果 |
| --- | --- |
| 全部一起跑 | 18 條通過。風鷹狩獵者、樞機主教沒過，兩條都是流程寫錯：神射手少一個獵人才有的選項；樞機主教停在試煉開頭，沒有接完轉職 |
| 修正後只重跑這兩條 | 都通過（88 步、96 步） |

這一輪只在 `ro_server` 上跑，沒有拿去跟 rAthena 實機比對。

### 用 client 走一遍（2026-12-19）

同樣的 20 條路線再用真的 `ro_client` 走一遍，一邊走一邊截圖，給 [111](../../1-guide/11-job-change/111-job-change-basics.md) 那組文件用。20 條最後都走到四轉。走查程式是 `tools/mcp/scenarios/job_paths_case.py`：

```
python tools/mcp/scenarios/job_paths_case.py --client <client 資料夾> --work <work> --shards 6
python tools/docs/build_job_guide.py --work <work>
```

第一次有 7 條沒走完，原因如下：

| 路線 | 原因 | 處理 |
| --- | --- | --- |
| 十字影武 | client 的錯。NPC 先傳送、再送「關閉」按鈕時，client 已經收掉視窗，沒有回應，伺服器一直等，之後點別的 NPC 都沒反應 | client 收到沒有視窗的關閉按鈕時直接回應，測試在 `npc_markup_test.cpp` |
| 樞機主教 | 伺服器的錯。透過 MCP 執行 `@shownpc` 會被權限擋下 | `Npc.SetView` 開放給 MCP 的 Control 以上，測試在 `PermissionTests.cs` |
| 帝國聖衛軍 | 走查程式沒等轉職前的 7 秒讀條 | 檢查最多等 15 秒 |
| 契靈士 | 旁邊的隱形觸發區先說話，走查程式當成目標 NPC 的回答 | 先關掉別人的對話再點目標 |
| 風鷹狩獵者、疾風忍者、夜行使 | 召喚出來的波利跑到打不到的地方 | 換一隻再打，最多四次 |

第一次的截圖字太小，看不清楚，2026-12-20 改用 2 倍介面（`--ui-scale 2`）和不透明視窗重錄。走查程式現在預設就是 2 倍，螢幕要放得下 2560×1600 的視窗。這次有 2 條沒走完，修好後重錄：

| 路線 | 原因 | 處理 |
| --- | --- | --- |
| 帝國聖衛軍 | client 的錯。NPC 讀條中走路或被打，伺服器會取消讀條並等 client 回覆 `CZ_PROGRESS`，client 只收掉讀條、沒有回，之後所有 NPC 都說你在忙 | 取消時也回覆，測試在 `coverage_extras_test.cpp` |
| 樞機主教 | 走查程式把最後一段女武神的對話當成別人的，關掉後人已經被送走 | 關掉對話後目標 NPC 不見了，就當作這一步已經談完 |

[回開發索引](../README.md)
