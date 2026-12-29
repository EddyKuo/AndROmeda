# 345 twRO 沒有中文的物品、怪物、技能與狀態

> 2026-12-29。使用者的要求：「我要在ui上面看到中文, 還有沒翻譯的中文全都要完成」。這份記錄 twRO 自己也沒有中文的名稱怎麼補，對應 [287 §2 的 J 項](../../2-dev/28-agent-testing/287-full-career-scripts.md)。NPC、對話見 [341](341-twro-text.md)、[342](342-twro-text-all.md)，client 程式裡的字見 344（`344-client-text.md`）。

2026-12-06 的決定是 twRO 缺的就跳過。這次改成全部都要有中文名：有官方名稱就用官方的，沒有才自己取，並且分開存，讓官方名稱以後能直接蓋過去。

## 1. 前後的數字

以伺服器有的東西計算，也就是 `agent_catalog.tsv` 的每一個編號：

| 種類 | 全部 | 原本沒有中文 | 現在沒有中文 | 我們自己取的 |
| --- | ---: | ---: | ---: | ---: |
| 物品 | 29,356 | 10,801 | 9 | 10,792 |
| 怪物 | 2,675 | 833 | 13 | 827 |
| 技能 | 1,635 | 499 | 2 | 168 |
| 狀態 | 1,532 列 | 1,040 | 1 | 731 |

技能和狀態有一部分不用自己取：twRO 的技能表本來就有 331 招的中文，只是 `agent_catalog.tsv` 以前沒有去讀；狀態則改成先用 twRO 寫在圖示上的標題。

還是英文的 25 個都是型號、縮寫或等級，翻了反而認不出來：

- 物品：`RAG203`（13190、13195）、`MH-P89-OS`（18179）、`AC-B44-OS`（18180）、`HR-S55-OS`（28253）、`1UP`（102801），以及 700055、700056、810013 三把 `-AD` 版。
- 怪物：`RSX-0806`、`RSX-0805`、`GC109`、`DR815`、`T W O`、`EL1-A17T`、`E-EA1L`、`E-EA2S`、`E-13EN0`，加上 `Lv 10`、`Lv 50`、`Lv 100`、`Lv 150` 四個練習用的靶子。
- 技能：`P.F.I`（5401）、`S.B.R.44`（8012）。狀態：`P.F.I`（1344）。

## 2. 先找官方名稱

找過的 twRO 檔案，都是 `assets/twro/` 裡的本機檔案（2026-12-29 讀取）：

| 檔案 | 結果 |
| --- | --- |
| `System/iteminfo_new.lub`、舊的 `iteminfo.lub` | 20,799 和 14,410 筆，缺的那 10,801 件裡只有型號 |
| `idnum2itemdisplaynametable.txt`、`num2itemdisplaynametable.txt` | 多找到幾件，例如 7628「愚人鑰匙」、14420「幸運紅利箱09」 |
| `itemdbnametbl`、`lapineddukddakbox`、`itemreformsystem`、`selectpackageitem` | 只有代號和材料，沒有新名稱 |
| `navi_mob_tw` | 缺名稱的 833 種怪物裡，有 12 種查得到 |
| 技能說明表 | 499 招裡有 331 招 |
| `stateiconinfo.lub` | 標題常常只有 `%s`，真正的名稱寫在說明的第一行 |

國際服和其他地區的中文譯名沒有拿來用。那些名稱不是 twRO 的，混進來會分不出哪個才是官方名稱。

## 3. 名稱怎麼取

同一類物品套同一個格式，字詞照 twRO 現有的 18,000 多件來對。先找英文名稱相同的官方物品，再找拆開之後每個部分都有官方譯法的，最後才自己翻。

### 3.1 格式

| 英文 | 中文 | 例子 |
| --- | --- | --- |
| Costume X | (服飾)X | (服飾)匹阿漫特捲髮 |
| X Card、Sealed X Card | X卡片、封印X卡片 | 封印幽暗夢魘卡片(日版) |
| X Egg | X寵物蛋 | 杜莫伊寵物蛋 |
| X Box、N X Box | X箱子、XN個箱子 | 敏捷料理30個箱子 |
| 代號結尾是 `_7day` 的箱子 | X箱子(7日) | 期限，不是 7 個箱子 |
| X Box 後面的數字是等級或第幾版 | X箱(n)、X箱子n | 練功寶盒(130)、急救箱(5)、轉蛋卷軸箱子14 |
| X Enchant Stone Box、X Thump Box、Booster Pack | X強化石箱子、X轉換箱、蹦級禮包 | (服飾)強化石箱子40 |
| X Scroll | X卷軸、召喚書或轉蛋 | 依內容決定 |
| X Shadow Armor、Shield、Shoes、Earring、Pendant、Weapon | 影子X鎧甲、神盾、戰靴、耳環、墜子、手套 | 影子赤雷砲墜子 |
| X Shadow Cube | 影子X裝備箱 | 影子忍術裝備箱 |
| X Stone (Upper／Middle／Lower／Garment／Dual) | X石(頭上／頭中／頭下／披肩／雙重) | 大主教石II(頭上) |
| Record of X | X的紀錄 | 劍士的紀錄 |
| `[Not For Sale]`、`[Event]`、`E` 開頭、`NFS` | X[活動專用] | 死神之劍[活動專用] |
| `F` 開頭、`[Scroll]`、`[Katsua]` | X[轉蛋專用] | 死神之劍[轉蛋專用] |
| `[Gift]`、(Limited) | X[贈品]、(限量)X | 技能重置棒[贈品]、(限量)原地復活之證 |
| 代號有地區字尾 | X(日版)、X(韓版)、X(泰版)等 | 畢尤卡片(日版) |

`[活動專用]`、`[轉蛋專用]` 是 twRO 自己的寫法。兩件東西照格式取完還是同名時，後面加 `(2)`、`(3)`，共 863 件。

### 3.2 詞彙表

| 英文 | 中文 |
| --- | --- |
| Illusion、Temporal、Time Gap、Dimension | 幻影、超時空（或時光）、時間裂縫、次元 |
| Glacier、Fides、Printed、Engraved | 冰晶、信念、雕刻、銘刻 |
| Automatic、Boosted、Infinite | 全自動、蹦級（或增幅）、無限 |
| Frontier | 邊境（我們取的，twRO 沒有這個系列） |
| Varmundt、Hollgrehenn、Soul Reaper | 霸肋門德、忽克連、獵靈士 |
| Edward Zonda、Elysee Zonda | 艾德華准它、愛麗絲准它 |
| Glast Heim、Niflheim、Issgard、Geffenia、Lighthalzen | 克雷斯特漢姆、尼芙菲姆、伊斯加爾特、葛帔尼亞、里希塔樂鎮 |
| Malangdo、Faceworm、Heart Hunter、Manuk、Splendide | 綿綿島、驚駭森靈、邪心獵人、魔怒克、史波浪壯麗 |
| Oridecon、Elunium、Bradium | 神之金屬、鋁、鈽鐳 |
| Freyja、Morpheus、Loki、Odin、Valkyrie | 菲依雅、摩菲斯、洛奇、奧丁、巴基力 |
| Battle Manual、Bubble Gum、Neuralizer | 經驗值倍增書、掉寶率倍增糖、技能重置棒 |
| Token of Siegfried、Life Insurance | 原地復活之證、免掉啪證書 |
| Thanatos | 達納托斯；`-AD` 系列的武器 twRO 寫「塔諾斯」，照它的 |
| Str、Agi、Vit、Int、Dex、Luk | 力量、敏捷、體力、智力、靈巧、幸運 |
| MATK、DEF、MDEF | 魔法攻擊力、物理防禦、魔法防禦 |

職業名稱用 twRO 的四轉、三轉名稱，例如盧恩龍爵、十字影武。twRO 有約 266 件附魔的名稱只有縮寫，像「STR+2。」，這次也改成「力量+2」。說明裡的縮寫沒有動，因為 twRO 的說明本來就用 ATK、MATK、MHP（ATK 出現 3,841 次），玩家看得懂。

### 3.3 技能和狀態同名

twRO 把好幾招取成同一個名字，例如玩家和魔物都有「暴風雪」。在遊戲畫面上這沒有問題，但 ro-agent 用名稱找技能，一個名稱對到兩個編號就會拒絕。所以只有 `agent_catalog.tsv` 加註記，玩家的那一招維持原名：

| 誰的 | 寫法 |
| --- | --- |
| 魔物 | 暴風雪(魔物) |
| 傭兵 | 二連矢(傭兵) |
| 同一招的第二段等 | 聖光(連動) |
| 狀態同名 | 出血(2) |

狀態以前叫做「會造成它的技能」，所以 124 號出血在 ro-agent 裡叫強酸攻擊。現在第一個名稱是圖示的標題，技能名仍然查得到。

## 4. 存在哪裡，誰會讀

```mermaid
flowchart LR
    T["tools/twro_text/tables/<br/>own_items、own_mobs、own_skills、<br/>own_statuses、own_item_texts.tsv"] --> O["own_names.py"]
    O --> A["appearance_db.json"]
    O --> W["twro_text.tsv"]
    O --> U["ui_partials.tsv"]
    A --> W
    A --> U
    W --> U
    R["rathena db/re"] --> X["item_script.py、item_texts.py"] --> U
    A --> C["agent_catalog.tsv"]
    W --> C
    U --> C
    A & W & U --> CL["ro_client"]
    C --> AG["ro-agent、外掛"]
```

- `own_*.tsv` 每列是「種類、編號、英文、中文」，不是官方名稱，檔頭有寫。
- `own_names.better()` 決定用哪個名稱：twRO 的名稱有中文字就用它的，沒有才用我們的。twRO 更新後重建資料表，官方名稱會自動取代。
- `iteminfo_new.lub` 裡沒有的 10,427 件物品也加進了 `appearance_db.json` 和 `ui_partials.tsv`。它們沒有圖示和掉落圖，因為遊戲檔裡就是沒有。
- client 不用改，欄位和以前一樣。`ui_partials.tsv` 的圖檔欄是空的，代表 twRO 沒有這件物品。要挑「twRO 有的物品」時得看這一欄，`gen_skill_cases.py` 已經照這樣改。

## 5. 物品說明

原本 29,356 件裡，18,191 件的說明是中文，584 件只有 twRO 的縮寫（「ATK+20%、HIT+50。」這種），10,581 件完全沒有說明。584 件裡真的是英文句子的只有 313527，它寫成「All state+5。」，已改成「全能力值+5。」。

沒有說明的那些，改由 `tools/twro_text/item_texts.py` 從伺服器的物品腳本產生。它不是一句一句翻譯腳本，而是用不同的精煉值、階級、等級、素質和技能等級把腳本各跑一次，再把差異寫成 twRO 的句子：

```text
P.ATK+5、帝國十字斬傷害+5%。
精煉每+3，帝國十字斬傷害再+5%。
精煉每+2，ATK+1%、ATK+25。
精煉+9時，P.ATK再+7、近距離物理傷害+15%。
[D階級] P.ATK再+7、近距離物理傷害+10%。
[A階級] 精煉每+2，P.ATK再+3。
系列 : 單手矛 攻擊 : 260
```

- 箱子會列出內容物，最多 12 種，超過就寫「等 N 種」。
- 腳本裡有看不懂的部分時，最後多一行「另有其他效果。」，不會假裝已經寫完。
- 用不同條件跑出來的結果，合在一起要等於全部條件同時成立的結果，否則也算沒寫完。
- 手寫的說明放在 `own_item_texts.tsv`，優先於產生的。twRO 的中文說明裡只有一行是英文時用 `itemline` 列，只換那一行（目前只有 19814）。

| 說明 | 全部：原本 | 全部：現在 | 玩家拿得到的：原本 | 玩家拿得到的：現在 |
| --- | ---: | ---: | ---: | ---: |
| 中文 | 18,191 | 28,627 | 10,390 | 10,824 |
| 只有能力值縮寫 | 584 | 729 | 267 | 271 |
| 沒有 | 10,581 | 0 | 438 | 0 |
| 合計 | 29,356 | 29,356 | 11,095 | 11,095 |

「玩家拿得到的」是從掉落、商店、商城、箱子、製作、改造、附魔和 NPC 腳本反查出來的 11,095 件，原本缺說明的多半是改造（278 件）和合成（66 件）的裝備。

- 還有 302 件沒寫完整，會看到「另有其他效果。」。其中玩家拿得到的只有 23919 卡恰的秘密鑰匙和 540114 元素精靈。原因多半是腳本呼叫了別的函式、看寵物或看手上的武器種類。
- 353 件附魔在伺服器上根本沒有腳本，說明寫「目前伺服器沒有設定效果。」，例如 312428 記憶結晶(變動詠唱)。這是 rAthena 的缺漏，補了腳本之後重建資料表就會更新。

### 任務的標題和說明

任務視窗的字來自 twRO 的 `OngoingQuestInfoList_True.lub`。`tools/datagen/own_quests.tsv` 有 129 個任務用我們寫的字蓋過去，`build_quest_db.py` 建表時讀取：

| 原因 | 例子 |
| --- | --- |
| 伺服器的腳本會給、twRO 清單沒有的任務，視窗只寫「任務 60211」 | 朱諾魔物學會的討伐、魔物終結塔、托爾火山的基地，共 88 個 |
| 編號在 twRO 是別的任務 | 莫斯科的 18060～18079、18119～18121。18060 那段原本顯示十字影武的轉職說明 |
| twRO 的文字掉了字，剩「? ??? ??」 | 3209、7417、8058 等 16 個 |
| 標題是英文 | 1460～1464、2300、5060 等 |

內容照腳本裡 NPC 說的話和 rAthena 的 `quest_db.yml`（要打什麼、打幾隻、隔多久）寫，不是官方文字。twRO 之後補上這些任務時，這裡的列不會自動讓位，要手動刪掉。

成就名稱有兩個、附魔材料有一個是英文，寫在 `build_world_info.py` 的 `ACHIEVEMENT_TITLES` 和 `build_shop_enchant_db.py` 的 `SOURCES`。

## 6. 檢查

```sh
python tools/twro_text/twro_text_check.py --strict --official <資料表資料夾> tools/twro_text/tables/own_*.tsv
```

會擋下留在名稱裡的英文單字、簡體字、Big5 沒有的字、重複的編號、兩件東西同名，以及和官方名稱撞名。資料表裡的名稱和我們的不同時也會列出來，可能是 twRO 已經有官方名稱，或是我們改了名稱還沒重建。`(服飾)`、`EP17`、`MVP`、`LOVA` 這類縮寫在放行清單裡。

自動測試是 `tools/testing/test_own_names.py` 和 `tools/testing/test_item_texts.py`（ctest 的 `ro_own_names_selftest`、`ro_item_texts_selftest`）。

## 7. 試過、踩過的

- 只看英文取名會取錯專有名詞。第一輪把 Faceworm 寫成人面蟲、Malangdo 寫成貓怪島、Bijou 寫成碧裘絲，後來拿怪物的英文名稱逐一對照 twRO 的譯名，改了 46 件。名稱裡有怪物或人名時要先查。
- 從代號推測意思不可靠：`_7day` 是期限，`Box2` 是第二個版本，`S_` 開頭是影子裝備，不是 S 級。
- Box 後面的數字不一定是數量。第一版把 `Level Up Box (130)` 寫成「升級130個箱子」，其實是給 130 級用的，twRO 同系列叫「練功寶盒(120)」。後來拿腳本真正給的數量和 twRO 的同系列名稱各比一次，改了 148 件。
- 名稱裡的正負號和 `%` 很容易掉，「靈巧-3」變成「靈巧3」意思就反了。
- 只在目錄裡把同名技能分開，不要動 client 的名稱。第一版沒有分，57 個技能名和 10 個狀態名在 ro-agent 裡失效，包括暴風雪和天使之賜福。

## 8. 還沒做的

- `own_*.tsv` 的 12,518 個名稱是我們自己的譯法。twRO 之後如果實裝，名稱可能不同。
- `item_texts.py` 產生的說明只對照過腳本，沒有逐件連線測試。
- 缺圖示的物品要另外找圖。
