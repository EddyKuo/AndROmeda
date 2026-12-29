# 505 RO 仙境傳說 3（Ragnarok 3）的遊戲機制

- 整理日期：2026-12-28。文中所有網頁都在這一天讀取。
- 這個專案做過的相關內容：照宣傳片做的三選一爬塔，見 [539 無限之塔試煉](53-server/539-tower-trial.md)。
- 用途：只供研究，沒有要照著做任何東西。
- 遊戲狀態：**還沒有在任何地區上市**。以下玩法都來自封測版、試玩和官方說明，上市時可能不同。

## 重點

1. **賽季制。** 每季約 3 到 4 個月，換新地圖、副本和流派。只有「賽季成長」歸零，「累積成長」、卡片和頭飾外觀會留著。
2. **等級上限跟著開服天數開放。** 台版封測第 1 天 39 級、第 4 天 50 級、第 36 天 90 級。早玩和晚玩的等級差不會一直拉大。
3. **職業到三轉。** 目前沒有四轉計畫，封測有 7 個三轉。技能和天賦免費重置，整套流派可以存起來切換。
4. **自動戰鬥是內建功能。** 官方說效率是手動的 70% 到 80%。每天有 60 分鐘加倍，過了幾乎不掉卡片和裝備。困難副本要自己打。
5. **戰鬥公式變簡單。** 武器對體型的修正拿掉，魔法會爆擊，不顯示戰力值。
6. **精煉失敗不降級。** 這是 2027-01 那次測試才改的，之前會降。
7. **兩種錢。** 怪物掉的只能自己花，能在玩家之間流通的來自每日活動、拍賣等。
8. **經典 MVP 移到 5 人副本。** 野外的王按傷害、參與、首刀、尾刀分四份獎勵。
9. **攻城戰約 100 人。** 每個人操作的攻城器械能力相同，看站位不看裝備。

## 0. 怎麼看這份筆記

每項後面標來源代號，代號可以點，網址列在第 10 節。來源分四種：

| 標記 | 意思 |
| --- | --- |
| 官方 | 官網、官方帳號、新聞稿、財報，或開發者在訪談中說的話（多半經媒體轉述） |
| 媒體試玩 | 媒體作者自己玩過後寫的 |
| 玩家整理 | 玩家攻略、影片、論壇、玩家 wiki |
| 推論 | 本文從上面資料推出來的，沒有來源直接這樣說 |

讀取方式的限制和核對範圍：

- 多數網頁是用會先做摘要的工具讀的，沒有逐字核對原文。要引用某個數字之前，請再打開原頁看一次。
- 下面這些另外回原頁核對過，和本文一致：上市時間（[O2]）；下一輪測試日期、精煉不降級、攻城器械能力相同、快捷欄 24 格、單服 1 萬人（[O4]）；免費重置、過半玩家三轉（[O8]）；季長和換季保留什麼（[I4a]）；自動戰鬥 70% 到 80%、體型修正拿掉（[I1]）；沒有四轉計畫（[I7]）；沒有戰力值、魔法爆擊、公式簡化、卡片不升級（[I6b]）。
- 巴哈姆特（GNN、哈啦板）、MassivelyOP、Game8、GDC 議程頁都擋自動讀取（403）。這些頁面只看到搜尋摘要，文中有用到時會寫明。

## 1. 先確認是哪一款

本文說的是 Gravity 的正式編號續作。各地名稱：라그나로크3（韓）、RO 仙境傳說 3（台港澳）、仙境传说3（中國）、ラグナロクオンライン3（日）、Ragnarok 3 或 Ragnarok Online 3（英）。它們是同一款遊戲（官方，[O13]、[O1]、[I3b]、[I4b]）。

搜尋時實際混進來的其他遊戲：

| 遊戲 | 為什麼會混淆 |
| --- | --- |
| Ragnarok: The New World（RO 仙境傳說：世界之旅） | 2026-01 已在台港澳上市（[O14]）。同一位 YouTuber 兩款都做攻略，安全精煉的級數也一樣。「家園系統」是這一款的 |
| Ragnarok Origin（愛如初見）與 Origin Classic | 同一家開發商 JoyMaker，系統也像 |
| Ragnarok Online Project 1.5（暫名） | G-STAR 2025 和 RO3 一起受訪，訪談內容常被混在一起 |
| Ragnarok Abyss | 同場受訪。「非鎖定戰鬥」、「所有伺服器一起玩的跨服」說的是這一款，見第 9 節 |
| Ragnarok Online: Together（ROT，暫名） | 2026-11 和 RO3 同場公布。離線升級、5 對 5 PvP 是這一款的（[I4a]） |
| RO 仙境傳說：米德加茲戰記（Midgard Senki） | 也叫「先鋒測試」，無職業制 |
| Ragnarok Zero: Global、Ragnarok Online PLUS+、Ragnarok M: Classic／Eternal Love 2、仙境傳說：重生 | 2026 年同時在測試或上市。《重生》也有一次「重逢測試」 |
| Ragnarok Online 2、Ragnarok X: Next Generation、Ragnarok Landverse | 名稱相近，機制無關 |

## 2. 現況

| 項目 | 內容 | 標記與來源 |
| --- | --- | --- |
| 開發 | Gravity 與中國的 JoyMaker（歡樂互娛）共同開發，實際製作是 JoyMaker。製作人稱 Yu。執行長的名字，2025 年報導寫 Steven Shi，2026 年報導寫 Dahei，是不是同一人查不到 | 官方 [O13]、[I2b]、[I4a] |
| 發行 | 台港澳與亞洲是 Gravity Game Vision；中國是 bilibili 獨家代理；日本是 GungHo | 官方 [O4]、[O12]、[I4b] |
| 平台 | PC、iOS、Android，PC 為主。PC 與手機互通 | 官方 [O2]、[O9]、[O12] |
| 引擎 | 官方沒有說，**查不到**。玩家 wiki 提到有一篇韓國報導寫 Unity，但該站自己也標成未證實 | 玩家整理 [P9] |
| 伺服器技術 | 用騰訊雲的彈性架構，GDC 2026 有一場演講，目標是百萬人同時在線（演講頁擋讀取，只看到搜尋摘要和二手整理） | 官方（未讀原頁）[P12] |
| 商業模式 | 日本媒體列為免費遊玩、道具收費。正式的收費內容還沒公布 | 官方 [I4b]、[I5]；未定 [M5] |

### 上市時間

- 最新說法（2026-11-13 第三季財報）：中國和亞洲（韓國、台灣、香港、澳門、越南以外的東南亞）**2027 年上半年**；日本、歐洲、美洲準備中，沒有時間（官方，[O2]，另見 [N1]）。
- 這個時間延過好幾次。2025-02 說 2026 年全球上市（[N2]）；2026-02 說中國 2026 年第四季、全球 2027 年（[O3]）。
- 執行長 2026-11 解釋延後的原因：公開測試要把基本內容和第 1 到第 3 季一起備齊，第 2、3 季還在做（官方，[I4a]、[I4b]）。

### 測試紀錄

| 時間 | 名稱 | 地區 | 性質 | 來源 |
| --- | --- | --- | --- | --- |
| 2024-11 | G-STAR 2024 首次試玩 | 韓國 | 展場 | [M1] |
| 2025-08-09 至 10 | 非公開試玩會，約 40 人 | 韓國 | 現場 | [O15]、[O16] |
| 2025-08-12 起 | 先鋒測試（Pioneer Test） | 韓、泰、印尼、台 | 免費、刪檔 | [O15]、[P9b] |
| 2025-10-25 | GvG 攻城測試（限量） | 查不到完整名單 | 限量 | [I8] |
| 2025-11-13 至 16 | G-STAR 2025，開放 10 人副本試玩 | 韓國 | 展場 | [M2] |
| 2026-06-25 至 07-02 | 啟燃測試 | 台港澳 | 免費、刪檔、PC 為主 | [O11]、[O8] |
| 2026-07 底至 08 初 | ChinaJoy 2026，開放 5 人副本 | 中國 | 展場 | [M3]、[M4] |
| 2026-08-27 至 09-03 | 重逢測試 | 中國 | 不收費、刪檔、只有 PC | [P6]、[M7] |
| 2026-11-07 | Ragnarok Festa 2026，公開第 2、3 季 | 曼谷 | 展場 | [I4a]、[I4b] |
| 2026-12-19 至 20 | 焦點團體測試，共 20 人 | 東京 | 現場 | [I4b]、[N3] |
| 2026-12-20 | 線下試玩會 | 上海 | 現場 | [O6c]、[M6] |

已經排定的下一輪：

- **品鑑測試（英文叫 Evolution Test）：2027-01-08 至 02-07，共 31 天。** 限量付費刪檔，PC 為主，手機看需求開放。單一伺服器最多 1 萬人同時在線。報名已在 12-25 截止，1-05 公布資格（官方，[O4]、[O5]）。地區方面，新聞稿沒寫，一家英文媒體寫只限亞洲（[N4]）。
- **原點測試（中國）：2027-01-15 至 02-14。** 計費、刪檔、限量，Android、iOS、PC 互通（官方，[O10]、[O6b]）。
- 「付費測試」指的是測試中開放儲值，不是付錢買資格。日本媒體寫的是測試含有收費項目、結束後刪角色（[I4b]），中國公告用的詞是「計費」（[O10]）。這一句是推論。價格**查不到**。

預約人數：2026-11-08 公布破 200 萬（官方，[O7]）。12 月中有英文媒體寫已破 300 萬（[N4]）。

G-STAR 2026 有沒有展出 RO3：**查不到**。

## 3. 角色成長

### 職業

- 起點是初心者，再選六個一轉：劍士、魔法師、服事、弓箭手、盜賊、商人（官方，[O6a]、[O6b]）。
- 路線是一轉、二轉、進階二轉、三轉。進階二轉對應經典的轉生二轉，不需要重練（職業路線是玩家整理，[P3]、[P9c]；「不需要重練」是推論）。
- 測試中可玩的三轉有七個：盧恩騎士、皇家禁衛隊、咒術士、大主教、遊俠、十字斬首者、機械工匠。劍士有兩條路線，其餘各一條（媒體試玩 [M8]；玩家整理 [P3]）。
- 武僧、流氓、賢者、鍊金術士、詩人、舞孃等路線：**查不到**開放計畫。
- 製作團隊目前沒有再往上加轉職的計畫，之後的變化放在賽季流派和賽季天賦（媒體轉述團隊的回答，[I7]）。
- 每次轉職會打開新的天賦樹。以刺客為例，二轉要在爆擊和毒之間選（玩家整理，[P1a]）。

### 轉職等級（封測版）

| 階段 | 條件 | 來源 |
| --- | --- | --- |
| 一轉 | Base 10、Job 10，加任務 | 玩家整理 [P1a] |
| 二轉 | Base 30、Job 40，加任務 | 玩家整理 [P1a] |
| 三轉 | Base 50 | 玩家整理 [P1b]。官方條件查不到 |

啟燃測試有超過一半的玩家完成三轉（官方，[O8]）。也就是說三轉是起步條件，不是長期目標（推論）。

### 等級上限跟著開服天數走

- Base 與 Job 等級都在，角色照樣用打怪和任務升級。
- 伺服器每天開放一段等級，全服同步。台港澳封測的進度是：第 1 天 39、第 2 天 45、第 3 天 49、第 4 天 50、第 8 天 60、第 15 天 70、第 22 天 80、第 36 天 90，每天早上 5 點開放下一段（玩家整理，[P1a]、[P1b]）。正式版會不會照用，官方沒說。
- 中國首測上限是 Base 60（玩家整理，[P6]）。
- 先鋒測試的內容以 Base 99 為門檻，並提供直升 99 的任務（玩家轉貼官方公告，[P10]）。正式版最高等級：官方**查不到**。

### 屬性點、技能與流派

- 六項屬性沿用 STR、AGI、VIT、INT、DEX、LUK，升級給點數，可以自己配，也可以按一鍵推薦（玩家整理 [P2]；媒體試玩 [M9]）。
- 技能和天賦可以免費重置（官方，[O8]），屬性點也能隨時洗（媒體試玩，[M9]）。
- 詠唱受詠唱速度影響，超過 400 就變成瞬發，多出來的詠唱速度會轉成魔攻（玩家整理，[P2]，單一來源）。
- 魔法也會爆擊（官方，[I6b]、[I6c]）。
- 先前只能帶 6 個主動技能，另外有一個按 R 一次放完所有增益的佇列（玩家整理，[P2]）。玩家嫌少，下一輪測試的快捷欄改成 24 格（官方，[O4]）。
- 「流派手冊」把技能、屬性、裝備、卡片、寵物存成一組，可以一鍵切換，也能用代碼分享給別人（官方，[O8]；玩家整理 [P2]）。

### 靈魂殘響（Remnant Echo）

- 50 級開放。從 10 人副本等內容取得，作用像一套額外裝備：湊齊同色符號後，技能的效果甚至外觀會改變（玩家整理，[P2]、[P4b]）。
- 每強化 5 級給一條隨機詞條，不喜歡可以分解，拿回一部分材料（玩家整理，[P2]、[P5]）。
- 製作人在 2025-08 的問答拒絕做「單獨重洗一條詞條」，理由是那會讓交易變得不重要（官方，[I6a]、[I6b]）。

### 賽季

- 每季約 3 到 4 個月（官方，[I1]、[I4a]、[I4b]）。2025-11 的說法是 2 到 3 個月（[I2a]、[I2b]），以較新的為準。
- 第 1 季主題是音樂，第 2 季是鏡中世界，第 3 季是冬天的玩具城。每季換新地圖、副本、王、故事和職業流派（官方，[I4a]、[O14]）。
- 成長分兩種：「賽季成長」每季歸零，「累積成長」保留。官方說每季開始前會講清楚哪些會留（官方，[I4a]）。
- 已知會保留的：角色等級（官方 [N5]；媒體轉述 [I7]。2025-08 的問答整理寫「大家從同一點開始」，見第 9 節）、卡片、頭飾外觀（官方，[I4a]、[I4b]）。裝備在 2025-11 說會保留（[I2b]），2026-11 的報導沒有再提，**現在不確定**。
- 換季時伺服器會重新分組。被分在一起的伺服器共用打怪地圖、搶 MVP、打 GvG（官方，[I2a]、[I2c]，2025-11 的說法）。
- 製作人提過以後可能讓玩家投票，重開過去的賽季（官方，[I1]）。
- 新增的「爆魂技」是每職業一個的賽季大招，打怪累積能量後放，每季更換（官方，[O6c]）。

## 4. 戰鬥

- **操作**：可以點地移動、點怪攻擊、數字鍵放技能（媒體試玩，[M3]），也可以用 WASD（媒體試玩，[M2]）。PC 有不同的介面模式，日本媒體列出「經典」和「現代」兩種，另一篇報導寫三種（官方，[I5]、[O9]）。視窗可以拖拉縮放。
- **瞄準**：點選目標與範圍技並存，王的攻擊會先在地上顯示範圍，要走位（媒體試玩，[M2]、[M3]）。有玩家說移動時不能施法，而且移動和技能共用冷卻（玩家整理，[P7]，單一來源）。
- **自動戰鬥**：有。官方說法是效率約為手動的 70% 到 80%（官方，[I1]）。可以設定打哪些怪、避開哪些怪、被打要不要還手、幾點回城、自動買飛行道具、復活後繼續打（媒體試玩 [M10]、[M11]；玩家整理 [P5]）。
- **每天的加倍時間**：60 分鐘。台版封測可以存到 180 分鐘，過了之後幾乎拿不到卡片和裝備（玩家整理，[P1a]、[P4a]、[P5]）。
- **離線掛機**：RO3 本身有沒有，**查不到**可靠說法。「離線升級」是另一款 ROT 的功能（[I4a]）。
- **高難度內容不能自動**：副本要手動躲機制（官方 [O4]；玩家整理 [P4a]）。
- **體型、種族、屬性**：官方說這三套計算對新玩家太複雜，所以簡化，並**拿掉武器對體型的修正**（官方，[I1]、[I6b]）。它們沒有完全消失：後期卡片有「對中型怪增傷」的效果，紫色鎧甲卡可以把鎧甲變成水屬性（玩家整理，[P2]）。相剋倍率表**查不到**。
- **傷害公式**：把經典一長串相乘的倍率合併簡化（官方，[I6b]）。
- **隊伍分工**：坦、補、輸出分得很清楚。沒有補師的隊伍打新的爬塔會失敗（媒體試玩，[M6]）。
- **沒有戰力值**：角色不顯示總戰力，也沒有戰力排行。裝備分數只給新手參考（官方，[I6a]、[I6b]）。
- **死亡懲罰**：掉不掉經驗或物品，**查不到**。只知道 10 人副本有全隊共用的復活次數，用完就失敗（媒體試玩，[M2]），掛機可以設定復活後繼續。

## 5. 裝備與物品

### 裝備

- 主要靠打造：副本掉圖紙，再加材料做。分階對應等級，20 級 T2、30 級 T3、40 級 T4、50 級 T5、70 級 T6、90 級 T7（玩家整理，[P1a]、[P5]）。
- 品質用顏色分，做出來有隨機詞條和 0 到 2 條特技（玩家整理，[P2]）。
- 有鑑定。沒鑑定的裝備可以直接賣，由買家賭詞條（官方，[I6b]；媒體試玩 [M9]）。
- 官方刻意把不同顏色裝備的差距做小（官方，[I6a]，2025 年說法）。

### 精煉

- 最高 +18（玩家整理，[P4a]）。+3、+6、+9、+12、+15 是安全點（玩家整理，[P1c]）。全身平均精煉到 3 的倍數有額外加成（玩家整理，[P2]）。
- 啟燃測試的成本，全部來自同一支影片（玩家整理，[P1c]）：

| 階段 | 成功率 | 每次花費 |
| --- | --- | --- |
| +6 到 +7 | 45%（這個數字可能是指合成濃縮材料，原文寫得不清楚） | 濃縮神之金屬 |
| +7 到 +8 | 35%，失敗會降級 | 約 80 顆神之金屬 |
| +8 到 +9 | 25% | 約 110 顆神之金屬、88 萬鑄幣 |

- 玩家抱怨很大。下一輪測試改成**失敗不降級**，保護石一起取消（官方，[O4]、[O6c]）。一家英文媒體寫每次失敗會提高下次成功率（[N6]，單一來源）。
- 玩家 wiki 說精煉值綁在裝備格子上，換裝備不會不見（玩家整理，[P9d]，單一來源）。

### 卡片

- 每個部位都能插卡。武器和飾品偏輸出，其他部位偏生存或功能，例如鞋子加移動速度（玩家整理，[P2]）。
- 分藍、紫、金（橙）、紅，紅卡機率極低（玩家整理，[P4a]）。MVP 卡帶主動技能（官方影片，經媒體轉述，[N6]）。
- **保底**：為了對付打錢工作室，部分中階卡在打滿一定數量的怪之後固定給（媒體試玩，[M11]）。
- 卡片升級功能在 2025 年測試後拿掉了（官方，[I6a]、[I6b]）。

### 時裝與其他

- 時裝沒有能力加成（媒體試玩，[M9]），用水晶購買。
- 附魔：沒有看到獨立的附魔系統，相近的是隨機詞條、特技和靈魂殘響。**查不到**官方說明。
- 負重：**查不到**。
- 倉庫：有巴哈玩家說啟燃測試沒有倉庫（玩家整理，只看到搜尋摘要）。

### 綁定還是可以交易

- 大方向是裝備、卡片、材料都不綁定（媒體整理，[M12]），官方也用自由交易當賣點（官方，[O12]）。
- 測試版有例外：開服第一天的 T3 裝備不能交易，第二天起 T4 要做出較好的品質才能賣（玩家整理，[P2]）。

## 6. 經濟

### 貨幣

各版本叫法不同，機制是一致的：**一種能在玩家之間流通，一種只能自己花**。

| 貨幣 | 來源 | 用途 |
| --- | --- | --- |
| 銀色 Z 幣（真理銀幣） | 每日活躍、副本拍賣、公會押鏢 | 交易所通用 |
| 銅色鑄幣 | 打怪掉落 | 只能自己消耗，例如精煉，不能轉給別人 |
| 水晶 | 商城；封測時免費發 | 買時裝、寵物蛋、精煉材料，也能換鑄幣（100 水晶換 100 萬鑄幣） |

來源：玩家整理 [P1c]、[P5]；媒體試玩 [M10]。

這一點和經典差很多：打怪掉的錢不進市場，掛機帳號就沒辦法直接印錢（後半句是推論）。

### 交易管道

- **交易所**：匿名上架。部分常見物品有限價區間，中國首測的說法是藍、綠卡和部分材料限價，紫卡以上和副本裝備不限（媒體試玩 [M10]、[M11]；玩家整理，巴哈搜尋摘要）。
- **最稀有的物品**：官方 2025-11 說會開放玩家直接交易，但要先審核（官方，[I2b]、[I2c]）。中國首測後仍有玩家追問能不能點對點交易，官方沒有正面回答（玩家整理，[P8]）。
- **擺攤**：任何職業都能擺。台版封測全地圖可擺，最多 10 件，掛機時照賣（玩家整理，[P1a]）；中國首測只能賣材料（媒體試玩，[M9]）。
- **拍賣分紅**：副本掉落由隊伍競標，得標金分給隊員（副本拍賣見 [M10]、[I6a]；公會拍賣與分紅見 [P11]）。

### 收費

- 已經看到的商品：時裝、寵物蛋、精煉材料、鑄幣（玩家整理，[P1c]）。中國首測每週另有限購 20 次的流通貨幣直售（媒體試玩，[M10]）。測試版商城沒有賣卡片（玩家整理，[P8]）。
- 寵物是最大的爭議：抽蛋，60 抽保底 S 級（玩家整理，[P1a]）。
- 官方 2025 年承諾付費玩家不會壓倒戰場（[I6a]）。到 2026 年，有媒體轉述企劃在直播說，目標是把差距控制在一個大戶打十個人以內（[M5]）。
- 月卡、通行證：官方**查不到**。玩家 wiki 說測試版程式裡有兩種 30 天月卡和 60 級通行證（玩家整理，[P9e]，來源是反解測試端的非官方專案，不可當成上市內容）。

## 7. 世界與內容

### 地圖、分流、伺服器

- 地圖沿用經典地名並重新繪製，例如普隆德拉南門、夢羅克南部、妙勒尼、發樂斯燈塔島、金字塔、沉默之船（媒體整理，[M12]）。有日夜和天氣（官方，[O15]）。
- 野外怪在固定位置重生。玩家建議改成隨機，官方只說考慮（官方，[I6a]）。
- 分流：2025 年問答提到會試新的伺服器做法，沒有細節（官方，[I6b]）。目前只知道單服上限 1 萬人（[O4]）。

### 內容一覽

| 內容 | 人數 | 說明 | 來源 |
| --- | --- | --- | --- |
| MVP 副本（異域幻影） | 5 | 黃金蟲、蜂后、俄塞里斯、獸人英雄、巴風特等改成有機制的王 | 官方 [I5]、[O11]；媒體試玩 [M3] |
| 神之境界 | 10 | 音樂主題的王。分普通、困難、限時挑戰，前兩種有獎勵 | 官方 [I2b]、[I2c] |
| 公會團本 | 40 或 100 | 中國首測體驗到 40 人，官方以 100 人為主打，稱大型團本才是最終內容 | 媒體試玩 [M9]；官方 [I2b]、[I4a] |
| 無盡之塔 | 5 | 下一輪新增。每次碰神像可三選一強化，打法隨機 | 官方 [O6c]；媒體試玩 [M6] |
| 精靈之塔 | 1 | 帶寵物爬 100 層 | 官方 [O6d] |
| 裂隙危機 | 組隊 | 10:00 到 22:00，每 2 小時在各地圖隨機出現 | 玩家整理 [P5] |
| 野外 MVP | 開放 | 定時重生，見下一段 | 玩家整理 [P5] |

### MVP 與王的規則

- 經典 MVP 主要改放進 5 人副本當最後的王。製作人的理由是只讓它們站在野外太可惜（官方，[I5]）。
- 野外仍有定時重生的 MVP，獎勵分四份：**傷害排名、參與（打到一下就有）、首刀（每天限 3 次）、尾刀**（玩家整理，[P5]）。重生間隔官方**查不到**。
- 巴哈玩家擔心把打 MVP 排進每日任務，會變成王一出來就死（玩家整理，只看到搜尋摘要）。

### 每日與每週限制

- 每天有委託、公會商隊、生活技能、精靈之塔，累積活躍度換寶箱（玩家整理，[P1a]）。
- 生活技能用「活力」，上限 5,000（玩家整理，[P1a]）。
- 副本每週有領獎次數限制，實際次數**查不到**（玩家整理，[P4a]）。玩家 wiki 說限制的是領獎，不是進場，所以練好的人還能帶人（[P9f]，單一來源）。
- 野外掉落另有疲勞值，玩家很不滿；製作人說是為了擋外掛和工作室（玩家整理，[P12b]，可信度低，見第 9 節）。
- 啟燃測試後最多人反映的是每日任務和定時活動太擠，官方說測試期短才這樣排，正式版會調整（官方，[O8]）。

### 公會戰與 PvP

- **公會聯賽**：中國首測每週二晚上，主戰場每邊上限的寫法是 40 人，副戰場不限；在副戰場打贏，可以給主戰場指揮官更多技能次數（玩家整理，[P5]）。先鋒測試是每週二、四、六 20:00 到 20:30（[P10]）。
- **攻城戰**：約 100 人。有雲梯、砲台、機甲、可破壞的據點和高低差（官方 [O12]、[O7]；媒體整理 [M12]）。**所有人操作的攻城器械能力都一樣**，勝負看站位（官方，[O4]）。
- **界域沙盤（Dominion Grounds，下一輪首次開放）**：36 張地圖、三大戰區、最多 27 個公會，兩週一輪（官方，[O7]；地圖數另見 [O4]、[N7]）。
  - 流程是採集與押鏢，接著競標領地資格、打據點、打領都，最後在「戮罪之地」搶王冠（官方 [O7]；玩家整理 [P5b]、[P5c]）。
  - 可以劫別家的鏢。最後一區預設開啟 PvP，非同公會都是敵人（[P5c]）。
  - 最後一區要門票，門票在野外掉落，**可以自由買賣**，小公會能靠賣票賺錢（[P5b]、[P5c]）。
  - 有疲勞值，限制每人能待多久（[P5b]、[P5c]）。
- **定時 PvP（中國首測時間表）**：15 對 15 在週一、三、六 17:00 到 18:30；大逃殺「卡普拉・生存者之戰」在週二、四、日同一時段；40 對 40 在週日 16:00 到 17:00（玩家轉載，[P11]）。
- **伺服器對伺服器**：官方說的是「換季重新分組，同組伺服器一起競爭」（[I2a]、[I2c]）。1,000 人規模的領土戰在 2025-11 說開發中（[I3a]、[I3b]），後來有沒有做，**查不到**。

### 生活、寵物、社交

- **生活技能**：首測只有採礦、園藝、廚師，且三選二；下一輪增為六種（加上釣魚、煉藥、鍛造），不再限制數量（官方，[O6c]）。
- **寵物**：放在主戰位給一個主動技能，支援位給被動，助戰位只給能力（官方，[O6d]）。出戰的能力全額加到角色身上；助戰位加成有 30% 和 50% 兩種說法（玩家整理，[P1c]、[P2]）。免費重生，材料全退（官方，[O6d]）。取得方式是孵蛋，不是像經典那樣捕捉。
- **房屋**：**查不到**。**結婚**：**查不到**官方說明；玩家 wiki 說測試版沒有（[P9d]）。
- **語音**：遊戲內有公會指揮語音（官方，[O6b]），另有語音酒館，還帶即時翻譯（媒體試玩，[M8]）。
- **跨平台**：PC 與手機互通，同一帳號同時只能登入一台（官方，[O6b]）。中國服和其他地區能不能互通：**查不到**。

## 8. 和經典 RO（Renewal）的差別

經典那一欄以 rAthena 的 Renewal 設定為準（`upstream/rathena`，commit `1c3305835`）。這是模擬器的預設值，和各地官方伺服器可能有出入。RO3 那一欄的來源見前面各節。

| 項目 | 經典 RO（Renewal） | RO3（測試版） |
| --- | --- | --- |
| 等級 | 上限依職業階段 99／200／275（`db/re/job_exp.yml`），玩家各練各的 | 全服按開服天數逐步開放 |
| 最高職業 | 有四轉 | 到三轉為止，沒有四轉計畫 |
| 體型 | 武器種類對大、中、小型怪有修正（`db/re/size_fix.yml`） | 拿掉武器的體型修正，卡片仍有體型增傷 |
| 屬性 | 有 4 個等級的相剋表（`db/re/attr_fix.yml`） | 有屬性，但計算簡化，倍率查不到 |
| 重置點數 | 免費重置的 NPC 只服務指定的一轉角色（`npc/re/other/resetskill.txt`） | 測試版免費、隨時可洗，可以存多套 |
| 死亡 | 扣當前等級 1% 的 Base 與 Job 經驗（`conf/battle/exp.conf`） | 查不到 |
| 精煉失敗 | 會爆。例如 1 級武器用一般材料衝 +9，成功率 40%，失敗必爆；用 HD 材料則降 1 級（`db/re/refine.yml`） | 原本降級，下一輪改成不降級 |
| 卡片 | 插在裝備洞上，最多 4 洞（`src/common/mmo.hpp`） | 每個部位都能插，部分卡片打滿數量就給 |
| 擺攤 | 商人技能，要有手推車，最多 12 件（`db/re/skill_db.yml`、`src/map/map.hpp`） | 任何職業都能擺，另有匿名交易所和限價 |
| 錢 | 只有一種 zeny，能交易 | 分成能流通的和只能自己花的 |
| 自動打怪 | 遊戲本身沒有設計成常態玩法（推論） | 內建，還有每天 60 分鐘加倍 |
| MVP | 野外單隻，重生時間固定加上隨機，例如巴風特 2 小時加最多 10 分鐘（`npc/re/mobs/dungeons/prt_maze.txt`） | 主要在 5 人副本；野外的按傷害、參與、首刀、尾刀分獎 |
| 隊伍 | 最多 12 人，等級差 15 內可均分經驗（`src/common/mmo.hpp`、`conf/inter_athena.conf`） | 固定 5 人和 10 人 |
| 攻城戰 | 每週固定時段，打破華麗金屬（`npc/guild/agit_controller.txt`） | 約 100 人，用統一能力的器械，外加兩週一輪的沙盤 |
| 寵物 | 用道具捕捉（`db/re/pet_db.yml`） | 抽蛋，一次帶多隻，等於多了幾個裝備格 |
| 改版方式 | 一次次改版累積 | 每 3 到 4 個月一季，一部分成長歸零，伺服器重新分組 |

想法上差最多的幾點（推論，根據上面資料整理，不是建議）：

1. **練功的上限由伺服器時間決定。** 玩越久不會領先越多，差距改由詞條、寵物和卡片拉開。
2. **打怪掉的錢不能轉手。** 市場上的錢來自每日活動、拍賣和商城。
3. **王的獎勵拆成四份。** 搶不到最後一刀的人也有東西拿。
4. **卡片有保底，同時限價。** 一般卡片變成大家都會有，價值集中在最上面的紅卡和王卡。
5. **換流派幾乎不用成本。** 配點不再是一次定終身，改成收集多套搭配。
6. **大型戰場把個人能力的影響壓低。** 攻城器械人人一樣，門票可以賣，小公會有自己的收入。
7. **賽季只歸零一部分。** 用來讓離開的人回得來，也讓市場重新有需求。

## 9. 還不知道的事，和說法不一致的地方

### 查不到

- 引擎、死亡懲罰、屬性相剋倍率、負重、房屋。
- 正式的收費項目和價格、月卡、通行證。
- 正式版最高等級、副本每週實際次數、野外 MVP 的重生時間。
- 每季歸零的完整清單。官方說每季開始前才公布。
- 有沒有離線掛機、中國服與其他地區能不能一起玩、韓國的確切日期。
- 2026-12-19 至 20 東京測試的參加心得。

### 說法不一致

| 事項 | 說法 A | 說法 B | 目前採用 |
| --- | --- | --- | --- |
| 每季長度 | 2 到 3 個月（2025-11，[I2b]） | 3 到 4 個月（2026-01、2026-11，[I1]、[I4a]） | B，較新 |
| 換季後的等級 | 所有人從同一點開始（2025-08 問答的意譯，[I6b]） | 保留玩家等級（2026-09，[I7]） | B，較新 |
| 換季後的能力 | 只有賽季成長歸零（官方，[I4a]） | 大部分屬性失效（媒體，2026-02，[M8]） | A，但要等實測 |
| 中國上市 | 2026 年第四季（[O3]） | 2027 年上半年（[O2]） | B，較新 |
| 台版第 4 天的等級 | 50（[P1b]） | 巴哈一篇攻略標題寫 59（只看到搜尋摘要） | 未定 |
| 啟燃測試天數 | 7 天 | 8 天。同一篇官方稿兩種都寫（[O8]） | 6-25 至 7-02 |
| 擺攤能賣什麼 | 最多 10 件，沒提限制（台版，[P1a]） | 只能賣材料（中國版，[M9]） | 兩版可能不同 |

另外，[I3b] 同一篇報導也介紹 Ragnarok Abyss。文中的非鎖定戰鬥和全服一起玩的跨服，是在 Abyss 的段落，不要算到 RO3 頭上。

### 要小心的來源

- **[P12]／[P12b] RO3 攻略站（ro3.gamewayz.com）**：不建議引用。它說 RO3 沒有三轉、有翻滾、死亡沒有懲罰，前兩項和官方及試玩內容相反。它的屬性每點收益、儲值價格、地圖等級都寫「玩家投稿」，沒有測試方法。本文只用到它轉述 GDC 演講和製作人談疲勞值的部分。
- **[P9] 系列 ragnarok.wiki**：引註清楚，但不少細節來自一個反解測試端的非官方模擬器專案。那代表測試版檔案裡有什麼，不代表上市會有。
- **LagoFast、PP 助手、233 樂園的職業推薦、hngameguide**：推廣或自動產生的味道很重，內容空泛。只有 [P11] 的活動時間表因為很具體而採用，它標示為轉載。
- **[M5]**：作者自己說是個人猜想。只採用其中轉述企劃直播的那一句。
- **[P1a]、[P1b]、[P1c]**：同一位 YouTuber 的三篇，數字詳細但沒有第二個來源，而且是 2026-06 的版本。
- **[I6a]、[I6b]、[I6c]**：都是 2025-08 問答的二手整理，三份互相對得上，但已經超過一年。
- 中國的 17173 投稿和自媒體文章語氣普遍偏推薦，正面評價要打折。

## 10. 來源（全部於 2026-12-28 讀取）

### 官方與新聞稿

- [O1] 官網 <https://ro3global.com/>
- [O2] Gravity 2026 年第三季財報 <https://finviz.com/news/422463/gravity-reports-third-quarter-of-2026-result-and-business-updates>
- [O3] Gravity 2025 年第四季財報（2026-02-13） <https://finviz.com/news/310182/gravity-reports-preliminary-unaudited-4q-2025-results-and-business-updates>
- [O4] 品鑑測試新聞稿（2026-12-11） <https://news.pchome.com.tw/living/meganews/20261211/index-79699614040330335009.html>
- [O5] 同一份新聞稿，MyCard 版 <https://app.mycard520.com.tw/news-%E7%B6%93%E5%85%B8%E4%B9%8B%E4%B8%8A%E5%86%8D%E9%80%B2%E5%8C%96%E3%80%8Aro%E4%BB%99%E5%A2%83%E5%82%B3%E8%AA%AA-3%E3%80%8B%E8%90%AC%E4%BA%BA%E5%93%81%E9%91%91%E6%B8%AC%E8%A9%A6%E6%8B%9B%E5%8B%9F/>
- [O6a] TapTap 官方帳號：遊俠流派 <https://www.taptap.cn/moment/885230035873566153>
- [O6b] TapTap 官方帳號：新手介紹（同頁附原點測試資訊） <https://www.taptap.cn/moment/883557992937555831>
- [O6c] TapTap 官方帳號：12-20 試玩會回顧 <https://www.taptap.cn/moment/884779575526034757>
- [O6d] TapTap 官方帳號：寵物介紹 <https://www.taptap.cn/moment/885589637299439273>
- [O7] 界域沙盤與預約破 200 萬（2026-11-08） <https://news.17173.com/content/11082026/165510238.shtml>
- [O8] 啟燃測試落幕稿（2026-07-13） <https://n.yam.com/Article/20260713299461>
- [O9] 製作人公開信（2026-05-27） <https://n.yam.com/Article/20260527927273>
- [O10] 原點測試招募（2026-12-20） <https://news.17173.com/content/12202026/135727409.shtml>
- [O11] 啟燃測試招募（2026-06） <https://www.18183.com/gonglue/202606/8949322.html>
- [O12] 中國代理公布（2026-07-21） <https://www.gamersky.com/news/202607/2175085.shtml>
- [O13] 取得中國版號（2025-10-24） <https://www.gamemeca.com/en/view.php?gid=1767557>
- [O14] Ragnarok Festa 2026 公布 8 款遊戲 <https://www.gamemeca.com/en/view.php?gid=1784228>
- [O16] 非公開試玩結束稿（2025-08） <https://www.gamemeca.com/en/view.php?gid=1764625>
- [O15] 非公開試玩與先鋒測試（2025-08-06） <https://www.invenglobal.com/articles/19544/gravity-readies-closed-preview-and-global-pioneer-test-for-multi-platform-mmorpg-ragnarok-online-3>

### 開發者訪談與問答

- [I1] GNN 製作人專訪，PChome 轉載（2026-01-29） <https://news.m.pchome.com.tw/game/gamer/20260129/index-76964660191804203104.html>；17173 轉載 <https://news.17173.com/content/01292026/150044654.shtml>
- [I2a] Daum，G-STAR 2025 訪談 <https://v.daum.net/v/20251114141223653>
- [I2b] Ruliweb，G-STAR 2025 <https://m.ruliweb.com/news/read/217941>
- [I2c] GameAbout，G-STAR 2025 <https://www.gameabout.com/news/curationView.html?idxno=95484>
- [I3a] 4Gamer，G-STAR 2025 訪談 <https://www.4gamer.net/games/854/G085427/20251114027/>
- [I3b] Byline Network，G-STAR 2025 <https://byline.network/2025/11/13-571/>
- [I4a] 4Gamer，Festa 2026 賽季說明 <https://www.4gamer.net/s/G098371.261110012>
- [I4b] Famitsu，Festa 2026 <https://www.famitsu.com/article/202611/94137>
- [I5] 4Gamer，開發日誌 Vol.1（2026-05-27） <https://www.4gamer.net/s/G098371.260527003>
- [I6a] 製作人問答整理（2025-10） <https://pinoytechsaga.blogspot.com/2025/10/ragnarok-online-ro-3-faqs.html>
- [I6b] 同場問答，日文玩家站 <https://ro3.tnker.com/news/ama-summary>
- [I6c] 收費爭議與回應（2025-08-30） <https://www.gamer.org/ragnarok-online-3-p2w-monetization-debate-developers-respond-to-concerns/>
- [I7] 首測期間製作團隊的回答（2026-09-04） <https://c.m.163.com/news/a/L614TCOG0511CVBI.html>
- [I8] 製作人面對面與 10-25 攻城測試（2025-10-03） <https://news.pchome.com.tw/game/gamer/20251003/index-75946260790082203104.html>

### 媒體試玩與媒體整理

- [M1] GAME Watch，G-STAR 2024 <https://game.watch.impress.co.jp/docs/preview/1640121.html>
- [M2] 4Gamer，G-STAR 2025 10 人副本 <https://www.4gamer.net/games/854/G085427/20251116005/>
- [M3] AUTOMATON，ChinaJoy 2026 <https://automaton-media.com/articles/reportjp/20260802-457866/>
- [M4] 4Gamer，ChinaJoy 2026 老玩家感想 <https://www.4gamer.net/games/983/G098371/20260806015/>
- [M5] 17173 評論（2026-11-06） <https://news.17173.com/content/11062026/110818856.shtml>
- [M6] 17173，12-20 上海試玩 <https://news.17173.com/content/12242026/101354603.shtml>
- [M7] 騰訊新聞，重逢測試 <https://news.qq.com/rain/a/20260908A0D5LE00>
- [M8] 17173 內測評測（2026-02-24） <https://news.17173.com/content/02242026/144813629.shtml>
- [M9] 17173 重逢測試評測（2026-09-02） <https://news.17173.com/content/09022026/092331271.shtml>
- [M10] 17173 首日體驗（2026-08-28） <https://news.17173.com/content/08282026/133036103.shtml>
- [M11] 網易，首測觀察 <https://c.m.163.com/news/a/L62FNTFL05268BP2.html>
- [M12] 17173（2026-07-22） <https://news.17173.com/content/07222026/090925949.shtml>
- [N1] MMOHuts，上市時間 <https://mmohuts.com/news/ragnarok-online-3-targets-first-half-of-2027-launch-in-china-and-asia>
- [N2] Game*Spark（2025-02-19） <https://www.gamespark.jp/article/2025/02/19/149624.html>
- [N3] 東京測試招募 <https://gaming-st.com/pc-games/ragnarok-online-3-focus-group-test-2026-12/>
- [N4] Zero1Gaming，Evolution Test <https://zero1gaming.io/news/ragnarok-online-3-evolution-test-registration-january-8>
- [N5] Inquirer，賽季制 <https://technology.inquirer.net/?p=146988>
- [N6] Enduins，12-21 預告影片 <https://www.enduins.com/news/ragnarok-online-3-previews-new-systems-ahead-of-january-8-evolution-test>
- [N7] Daily Tribune，Dominion Grounds <https://tribune.net.ph/2026/11/13/ragnarok-online-3-unveils-massive-guild-battles-january-2027-test>

### 玩家整理

- [P1a] 4Gamers 台灣，阿翊，開服第 1 天 <https://www.4gamers.com.tw/saged/detail/0qv645qd0rp691>
- [P1b] 同上，第 3 天 <https://www.4gamers.com.tw/saged/detail/kex9jeq3mo6dnn>
- [P1c] 同上，封測 5 天心得 <https://www.4gamers.com.tw/saged/detail/8n909oqr0r797n>
- [P2] 17173，養成系統詳解（2026-09-03） <https://news.17173.com/content/09032026/101248444.shtml>
- [P3] TapTap，大法師 <https://www.taptap.cn/moment/873514639634205657>；遊俠 <https://www.taptap.cn/moment/872806593513655691?group_id=1309844>
- [P4a] kultur.jp，中國首測評價整理 <https://kultur.jp/ro3-cnbeta-tester-thoughts/>
- [P4b] RO3 年生，Remnant Echo 考察 <https://ro3.tnker.com/news/what-remnant-echoes>
- [P5] 17173，首測全玩法（2026-09-06） <https://news.17173.com/content/09062026/060040930.shtml>
- [P5b] 17173，界域沙盤解析（2026-11-10） <https://news.17173.com/content/11102026/095225028.shtml>
- [P5c] 17173，界域沙盤（2026-11-11） <https://news.17173.com/content/11112026/145030730.shtml>
- [P6] TapTap，重逢測試規格 <https://www.taptap.cn/moment/842128111922318219>
- [P7] TapTap，首測感受 <https://www.taptap.cn/moment/842093930416704067>
- [P8] 什麼值得買，首測回顧 <https://post.smzdm.com/p/agg5n8n7/>
- [P9] ragnarok.wiki 總覽 <https://www.ragnarok.wiki/w/ragnarok-online-3/ragnarok-online-3/>
- [P9b] 同站，測試日期 <https://www.ragnarok.wiki/w/ragnarok-online-3/release-dates-and-tests/>
- [P9c] 同站，職業與技能 <https://www.ragnarok.wiki/w/ragnarok-online-3/jobs-and-skills/>
- [P9d] 同站，與 RO 比較 <https://www.ragnarok.wiki/w/ragnarok-online-3/ragnarok-online-3-vs-ragnarok-online/>
- [P9e] 同站，經濟與收費 <https://www.ragnarok.wiki/w/ragnarok-online-3/economy-and-monetisation/>
- [P9f] 同站，地圖與 MVP <https://www.ragnarok.wiki/w/ragnarok-online-3/world-dungeons-and-mvps/>
- [P10] RO3 Codex，轉貼先鋒測試公告（2025-08-08） <https://ro3codex.blogspot.com/>
- [P11] 233 樂園，重逢測試時間表（標示為轉載） <https://www.233leyuan.com/post-detail/2092834636128518144>
- [P12] RO3 攻略站，轉述 GDC 演講 <https://ro3.gamewayz.com/news/gdc-cloud-202603.html>
- [P12b] 同站，製作人直播 <https://ro3.gamewayz.com/news/producer-livestream-feedback.html>

[O1]: <https://ro3global.com/>
[O2]: <https://finviz.com/news/422463/gravity-reports-third-quarter-of-2026-result-and-business-updates>
[O3]: <https://finviz.com/news/310182/gravity-reports-preliminary-unaudited-4q-2025-results-and-business-updates>
[O4]: <https://news.pchome.com.tw/living/meganews/20261211/index-79699614040330335009.html>
[O5]: <https://app.mycard520.com.tw/news-%E7%B6%93%E5%85%B8%E4%B9%8B%E4%B8%8A%E5%86%8D%E9%80%B2%E5%8C%96%E3%80%8Aro%E4%BB%99%E5%A2%83%E5%82%B3%E8%AA%AA-3%E3%80%8B%E8%90%AC%E4%BA%BA%E5%93%81%E9%91%91%E6%B8%AC%E8%A9%A6%E6%8B%9B%E5%8B%9F/>
[O6a]: <https://www.taptap.cn/moment/885230035873566153>
[O6b]: <https://www.taptap.cn/moment/883557992937555831>
[O6c]: <https://www.taptap.cn/moment/884779575526034757>
[O6d]: <https://www.taptap.cn/moment/885589637299439273>
[O7]: <https://news.17173.com/content/11082026/165510238.shtml>
[O8]: <https://n.yam.com/Article/20260713299461>
[O9]: <https://n.yam.com/Article/20260527927273>
[O10]: <https://news.17173.com/content/12202026/135727409.shtml>
[O11]: <https://www.18183.com/gonglue/202606/8949322.html>
[O12]: <https://www.gamersky.com/news/202607/2175085.shtml>
[O13]: <https://www.gamemeca.com/en/view.php?gid=1767557>
[O14]: <https://www.gamemeca.com/en/view.php?gid=1784228>
[O15]: <https://www.invenglobal.com/articles/19544/gravity-readies-closed-preview-and-global-pioneer-test-for-multi-platform-mmorpg-ragnarok-online-3>
[I1]: <https://news.m.pchome.com.tw/game/gamer/20260129/index-76964660191804203104.html>
[I2a]: <https://v.daum.net/v/20251114141223653>
[I2b]: <https://m.ruliweb.com/news/read/217941>
[I2c]: <https://www.gameabout.com/news/curationView.html?idxno=95484>
[I3a]: <https://www.4gamer.net/games/854/G085427/20251114027/>
[I3b]: <https://byline.network/2025/11/13-571/>
[I4a]: <https://www.4gamer.net/s/G098371.261110012>
[I4b]: <https://www.famitsu.com/article/202611/94137>
[I5]: <https://www.4gamer.net/s/G098371.260527003>
[I6a]: <https://pinoytechsaga.blogspot.com/2025/10/ragnarok-online-ro-3-faqs.html>
[I6b]: <https://ro3.tnker.com/news/ama-summary>
[I6c]: <https://www.gamer.org/ragnarok-online-3-p2w-monetization-debate-developers-respond-to-concerns/>
[I7]: <https://c.m.163.com/news/a/L614TCOG0511CVBI.html>
[I8]: <https://news.pchome.com.tw/game/gamer/20251003/index-75946260790082203104.html>
[M1]: <https://game.watch.impress.co.jp/docs/preview/1640121.html>
[M2]: <https://www.4gamer.net/games/854/G085427/20251116005/>
[M3]: <https://automaton-media.com/articles/reportjp/20260802-457866/>
[M4]: <https://www.4gamer.net/games/983/G098371/20260806015/>
[M5]: <https://news.17173.com/content/11062026/110818856.shtml>
[M6]: <https://news.17173.com/content/12242026/101354603.shtml>
[M7]: <https://news.qq.com/rain/a/20260908A0D5LE00>
[M8]: <https://news.17173.com/content/02242026/144813629.shtml>
[M9]: <https://news.17173.com/content/09022026/092331271.shtml>
[M10]: <https://news.17173.com/content/08282026/133036103.shtml>
[M11]: <https://c.m.163.com/news/a/L62FNTFL05268BP2.html>
[M12]: <https://news.17173.com/content/07222026/090925949.shtml>
[N1]: <https://mmohuts.com/news/ragnarok-online-3-targets-first-half-of-2027-launch-in-china-and-asia>
[N2]: <https://www.gamespark.jp/article/2025/02/19/149624.html>
[N3]: <https://gaming-st.com/pc-games/ragnarok-online-3-focus-group-test-2026-12/>
[N4]: <https://zero1gaming.io/news/ragnarok-online-3-evolution-test-registration-january-8>
[N5]: <https://technology.inquirer.net/?p=146988>
[N6]: <https://www.enduins.com/news/ragnarok-online-3-previews-new-systems-ahead-of-january-8-evolution-test>
[N7]: <https://tribune.net.ph/2026/11/13/ragnarok-online-3-unveils-massive-guild-battles-january-2027-test>
[P1a]: <https://www.4gamers.com.tw/saged/detail/0qv645qd0rp691>
[P1b]: <https://www.4gamers.com.tw/saged/detail/kex9jeq3mo6dnn>
[P1c]: <https://www.4gamers.com.tw/saged/detail/8n909oqr0r797n>
[P2]: <https://news.17173.com/content/09032026/101248444.shtml>
[P3]: <https://www.taptap.cn/moment/873514639634205657>
[P4a]: <https://kultur.jp/ro3-cnbeta-tester-thoughts/>
[P4b]: <https://ro3.tnker.com/news/what-remnant-echoes>
[P5]: <https://news.17173.com/content/09062026/060040930.shtml>
[P5b]: <https://news.17173.com/content/11102026/095225028.shtml>
[P5c]: <https://news.17173.com/content/11112026/145030730.shtml>
[P6]: <https://www.taptap.cn/moment/842128111922318219>
[P7]: <https://www.taptap.cn/moment/842093930416704067>
[P8]: <https://post.smzdm.com/p/agg5n8n7/>
[P9]: <https://www.ragnarok.wiki/w/ragnarok-online-3/ragnarok-online-3/>
[P9b]: <https://www.ragnarok.wiki/w/ragnarok-online-3/release-dates-and-tests/>
[P9c]: <https://www.ragnarok.wiki/w/ragnarok-online-3/jobs-and-skills/>
[P9d]: <https://www.ragnarok.wiki/w/ragnarok-online-3/ragnarok-online-3-vs-ragnarok-online/>
[P9e]: <https://www.ragnarok.wiki/w/ragnarok-online-3/economy-and-monetisation/>
[P9f]: <https://www.ragnarok.wiki/w/ragnarok-online-3/world-dungeons-and-mvps/>
[P10]: <https://ro3codex.blogspot.com/>
[P11]: <https://www.233leyuan.com/post-detail/2092834636128518144>
[P12]: <https://ro3.gamewayz.com/news/gdc-cloud-202603.html>
[P12b]: <https://ro3.gamewayz.com/news/producer-livestream-feedback.html>
[O16]: <https://www.gamemeca.com/en/view.php?gid=1764625>

[回 5 研究](README.md)
