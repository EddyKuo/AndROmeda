# 28 外掛與 Agent 的測試

外掛平台和 RO Agent 的實測紀錄。設計文件在 [26](../26-agent/README.md)，那邊已滿九份，所以另開這一類。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 281 | [RO Agent 踩雷與測試紀錄](281-agent-lessons.md) | 從這裡開始：速查「正要做什麼先看哪節」，測試環境、操作 client、讀錄影做統計、佈置場景、建置與合併、很多 agent 同時改程式 |
| 282 | [走路、戰鬥與技能](282-agent-lessons-combat.md) | GPS、瞬移、攻擊、技能順序和沒有回應、狀態、坐騎與機甲、隊伍、王、方案、選練功地圖、轉職任務 |
| 283 | [權限、回城、介面與協定](283-agent-lessons-town-and-host.md) | 權限、控制權、票據、花錢和存錢、裝備、NPC、介面、封包和伺服器的錯、打包、設定 |
| 284 | [實測結果](284-agent-live-results.md) | 各職業、方案、回城、隊伍、設定的實測數字，以及還沒實測的項目 |
| 285 | [RO Agent 1.0.0 完成總結](285-agent-1-0-summary.md) | 做了什麼、測試結果、還沒做到的，只看重點先看這份 |
| 286 | [RO Agent 1.0.0 改動清單](286-agent-1-0-changes.md) | client、server、agent 各加了什麼、改了什麼、程式在哪裡 |
| 287 | [全職業腳本：從初心者到四轉](287-full-career-scripts.md) | 2026-12-29 這一輪的目標、完成標準、分工、介面和結果。二十種職業都從 1 級走到四轉 |
| 288 | [twRO 任務：分工、檔案格式、完成標準](288-twro-quests-round.md) | 2026-12-29 開始的這一輪：伊甸園以外的任務誰做哪些、`story_quests` 的格式、怎樣算完成 |
| 289 | [寫和測劇情任務的經驗](289-story-quest-lessons.md) | 十組同時寫任務時踩到的坑：一段何時算做完、NPC 找不到或不回話、副本、測試怎麼才算數、多組怎麼合併、一個人做不到的任務 |
| results | [二十條路：從 1 級初心者轉到四轉](results/all-twenty.md) | **先看這份**。二十種職業各一隻，只寫最後一個職業，自己一路轉到四轉：各段分鐘、GM 給過什麼、要先準備什麼、還沒證明的 |
| results | [二十種職業的腳本，用打包好的程式再驗一次](results/careers-final.md) | 照開始選單從 1 級練到第一次轉職、`單地圖練功` 和 `單地圖打寶` 補測、新的路線邊界剛到等級時會不會死，抓到的四個問題 |
| results | [組隊實測](results/party.md) | 五個 ro-agent 一起練：一轉到四轉隊伍的經驗、倒下次數、和單人比 |
| results | [經驗任務實測](results/expquests.md) | 自己接、打、交怪物學會、幻影調查、伊甸園任務，和一般練功比快多少，抓到的問題 |
| results | [伊甸園任務實測](results/eden.md) | 自己上課拿裝備、做教學、接看板和每日任務：做完哪些、花多久、抓到的問題、還沒測的 |
| results | [劇情任務實測：EP14.3 夢羅克](results/quests-story.md) | 火焰盆地五段劇情和它打開的每日任務：每段幾分鐘、開跑前給了什麼、抓到的問題、還沒測的 |
| results | [異界、艾爾迪卡斯特、綿綿島和德瓦他的任務](results/quests-epth.md) | 13 段劇情、3 個每日任務在測試伺服器上各花幾分鐘、開始前先給了什麼；艾爾迪卡斯特的公告任務試過哪幾個；修好的九個問題；沒寫的支線和原因 |
| results | [洛克理奇、馬來港、埃克拉珠、穆拉的任務](results/quests-epfo.md) | 四個城的劇情、每日任務和討伐任務在測試伺服器上各花幾分鐘、開始前先給了什麼；抓到的問題；做不到的和沒寫的 |
| results | [EP15.1、EP15.2 的劇情與每日任務](results/quests-epfi.md) | 14 份劇情、6 筆打怪任務、查爾斯頓副本 |
| results | [EP16.1 七王、EP16.2 星火同盟](results/quests-epsi.md) | 兩章主線、支線、每日任務和四個副本，一般能力值打不完的地方也有寫 |
| results | [EP17.1、EP17.2](results/quests-epse.md) | 兩章主線、大宅的打怪任務和五個副本，開始前要有哪些變數 |
| results | [EP18、時間庭園、200 級地城](results/quests-epei.md) | EP18 主線八段、支線、每日任務和四個副本，欺瞞的別墅為什麼一個人做不到 |
| results | [聖域淨化：EP18 的每日副本](results/quests-more-purify.md) | 前半一個人走完一次：要什麼、給什麼、花多久；後半的安全碼為什麼讀不到、要改哪些地方 |
| results | [達納托斯塔](results/quests-more-thana.md) | 「布魯德的委託」一個人從頭做完：要武器等級 4 的武器、Base 幾開始、各步花多久；為什麼不寫 7 樓以上和 MVP |
| results | [里希塔樂的提供武器和總統](results/quests-more-lhz.md) | 四份任務檔各拿多少經驗、花幾分鐘、開始前先給了什麼；飛空艇、密碼鎖、看時間才放人的門；沒有實測的部分 |
| results | [幻影地圖的任務](results/quests-illus.md) | 五個調查、25 筆每日任務、七章劇情 |
| results | [城鎮的老任務](results/quests-towns.md) | 巴西、莫斯科比亞、里希塔樂鎮、拉赫、夢羅克、艾因布羅克、修發吉的 12 份劇情，和做不了的任務 |
| results | [一個人打得完的副本](results/quests-inst.md) | `story_quests/instance_*.yaml` 的實測結果 |
| results | [打寶方案實測](results/farm-plans.md) | 1 倍掉寶下三種打法各等級一小時賺多少、哪些地圖太早去會虧錢、地圖怎麼選、材料要打多久 |
| results | [裝備清單實測](results/gear-goals.md) | 照清單去別的城買、去打、請 NPC 做、自己打造各一次：花多久、付了多少、抓到的問題 |
| results | [忍者兩條線和槍手](results/career-expa.md) | 流浪忍者、疾風忍者、夜行使從 1 級初學者自己練到四轉：分鐘、死亡、收支、路線和技能為什麼這樣改、1 倍率要多久 |
| results | [單地圖練功、打寶實測](results/one-map.md) | `單地圖練功`、`單地圖打寶` 和指定地圖各跑 13 分鐘：去哪裡、什麼時候換、回城一趟多久。1000 倍經驗，不能當收入 |
| results | [四轉實測](results/fourthlive.md) | 14 個四轉各跑一次：轉職、點素質、學技能、走到練功地圖打怪；騎龍轉職；Base 240 試兩張地圖 |
| results | [各職業的打法實測](results/fights.md) | 二轉到四轉各流派放了哪些招、武器對不對、改之前和改之後的傷害，獅鷲獸和魔導機甲，商店買得到的武器 |
| results | [自己做箭實測](results/arrows.md) | 獵人自己收集材料學會製作箭矢、在城裡和野外做箭，一小時的箭錢開和不開差多少 |
| results | [鍊金術師自己做藥水實測](results/brewing.md) | 存藥草、去兩個城買瓶子和說明書、三種藥水做 191 次成功 132 次、全部賣掉；抓到的三個錯 |
| results | [採藥草實測](results/herbs.md) | 40 級鍊金術師在遇難船 2樓打草：10 分鐘 32 棵、用幾個翅膀、撿到幾個，湊齊後存倉停下；龍之城王陵和莫斯科森林最深處的比較；抓到的五個問題和伺服器少的傳點 |
| results | [撿到的食物實測](results/food.md) | 先吃撿到的肉和蜂蜜，少喝幾瓶藥水；兩隻騎士開和不開的比較、法師吃蜂蜜補 SP |
| results | [練功路線實測](results/grounds.md) | 單人路線各地圖的傷害、找怪時間、進場方式、存轉生的錢 |
| results | [咒術士、妖術師、大主教三轉實測](results/third-mage-priest.md) | 三個三轉任務從哪裡跑到哪裡、咒術士試煉怎麼過、兩樣材料要打多久 |
| results | [練功路線第二輪實測](results/grounds2.md) | 每個職業存轉生費的速度、魔法流派、沒走過的地圖、樞機主教 |
| results | [從初心者一路自己練](results/careers-range.md) | 法師、服事、弓箭手從 1 級開始自己練到哪裡、各段花多久、存轉生費的速度；另有七隻由 GM 給等級和錢，每次轉職自己完成，都到四轉 |
| results | [劍士、盜賊、商人：從初心者轉到四轉](results/careers-melee.md) | 六隻各轉到四轉時出過什麼錯、改了什麼、GM 給過什麼；另外三隻全靠打怪升級走到哪裡、存轉生費的速度 |
| results | [盧恩龍爵、帝國聖衛軍：從 1 級自己練到四轉](results/career-sword.md) | 兩隻每個職業的分鐘、倒下、錢、裝備和精煉；配點、招式、路線為什麼改；1 倍倍率要多久（推論） |
| results | [擴充職業：從初心者轉到四轉](results/careers-extended.md) | 槍手、忍者、跆拳、超級初學者、貓族各轉到四轉花多久、GM 給過什麼、錢花到哪裡去 |
| results | [從初心者到二轉：壓到 20 分鐘](results/early-game.md) | 六條線改前改後的分鐘、死亡、回城、停頓；免費翅膀、長路用飛的、鐵匠怎麼賺錢、688 份錄影裡站著不動的地方 |
| results | [二轉任務實測](results/second-jobs.md) | 13 種二轉：從初心者走過來要多久、哪幾隻用過幫忙、還沒證明的 |
| results | [轉生與進階二轉實測](results/rebirth.md) | 13 種進階二轉的秒數、租坐騎和獵鷹、從初心者到四轉接到哪裡 |
| results | [三轉任務實測](results/third-jobs.md) | 10 種三轉：從哪一職、過了沒、用過什麼幫忙、要準備什麼、試煉怎麼過 |
| results | [轉職材料實測](results/materials.md) | 每個轉職的材料、錢和要打倒的怪都不靠 GM：二轉 18 種、三轉 13 種、擴充職業的下一階 6 種的分鐘數、Zeny、死亡，還有修好的問題 |
| results | [連續掛機好幾小時](results/stay.md) | 斷線、伺服器重開、遊戲當掉後怎麼回來；每一種停止原因在練功時怎麼處理；記憶體和錄製檔長多快 |
| results | [自動使用：什麼時候用什麼](results/auto-use.md) | `auto_use` 的實機結果：缺道具換下一樣、補狀態、解狀態、補血技能先放，和還沒測的 |
| results | [站著不動的時間](results/jams.md) | 從錄影找出沒有原因卻站著的地方，修好前後的比例 |
| results | [法師系：存錢和被貼身](results/mages.md) | 火系、冰雷巫師和法師改前改後的擊殺、藥水、收支、死亡；哪些法術會被打斷；各屬性去哪裡存錢；沒做好的地方 |
| results | [ro-agent 自己精煉和插卡](results/refine.md) | 一隻騎士自己插卡、買金屬、換鋁、精煉到安全值；祝福衝 +8；衝 +7 爆掉後自己買新的；抓到的五個問題和還沒測的 |
| results | [ro-agent 自己換貴族裝備](results/noblesse.md) | 兩隻滿 100 級的人自己去王宮做任務、換裝、插卡、精煉到 +4；和伊甸園四階輪流對照；抓到的問題和還沒測的 |
| results | [畫面全中文：怎麼查、查到什麼](results/chinese-ui.md) | 三層檢查各看什麼；假資料看不出來、開著遊戲才發現的八個問題；實機存下的 177 頁；還會看到英文的地方 |
| results | [精煉、插卡、以物易物實測](results/hands.md) | 透過外掛介面精煉、插卡、換礦石；付錢途中斷線、沒送到、程式被關掉各一次；倉庫開著時換地圖 |

操作步驟放在 ro-agent skill（未公開），玩家的使用說明放在 [ro_agent/README](../../../ro_agent/README.md)。

[回開發索引](../README.md)
