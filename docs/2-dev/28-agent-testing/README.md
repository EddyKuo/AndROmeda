# 28 外掛與 Agent 的測試

外掛平台和 RO Agent 的實測紀錄。設計文件在 [26](../26-agent/README.md)，那邊已滿九份，所以另開這一類。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 281 | [RO Agent 踩雷與測試紀錄](281-agent-lessons.md) | 從這裡開始：速查「正要做什麼先看哪節」，測試環境、操作 client、佈置場景、建置與合併 |
| 282 | [走路、戰鬥與技能](282-agent-lessons-combat.md) | GPS、瞬移、攻擊、技能沒有回應、狀態、坐騎與機甲、隊伍、王、方案 |
| 283 | [權限、回城、介面與協定](283-agent-lessons-town-and-host.md) | 權限、控制權、票據、花錢、NPC、介面、封包、打包、設定 |
| 284 | [實測結果](284-agent-live-results.md) | 各職業、方案、回城、隊伍、設定的實測數字，以及還沒實測的項目 |
| 285 | [RO Agent 1.0.0 完成總結](285-agent-1-0-summary.md) | 做了什麼、測試結果、還沒做到的，只看重點先看這份 |
| 286 | [RO Agent 1.0.0 改動清單](286-agent-1-0-changes.md) | client、server、agent 各加了什麼、改了什麼、程式在哪裡 |
| results | [二十條路：從 1 級初心者轉到四轉](results/all-twenty.md) | **先看這份**。二十種職業各一隻，只寫最後一個職業，自己一路轉到四轉：各段分鐘、GM 給過什麼、要先準備什麼、還沒證明的 |
| results | [組隊實測](results/party.md) | 五個 ro-agent 一起練：一轉到四轉隊伍的經驗、倒下次數、和單人比 |
| results | [經驗任務實測](results/expquests.md) | 自己接、打、交怪物學會、幻影調查、伊甸園任務，和一般練功比快多少，抓到的問題 |
| results | [打寶方案實測](results/farm-plans.md) | 1 倍掉寶下三種打法各等級一小時賺多少、哪些地圖太早去會虧錢、地圖怎麼選、材料要打多久 |
| results | [四轉實測](results/fourthlive.md) | 14 個四轉各跑一次：轉職、點素質、學技能、走到練功地圖打怪；騎龍轉職；Base 240 試兩張地圖 |
| results | [各職業的打法實測](results/fights.md) | 二轉到四轉各流派放了哪些招、武器對不對、改之前和改之後的傷害，獅鷲獸和魔導機甲，商店買得到的武器 |
| results | [自己做箭實測](results/arrows.md) | 獵人自己收集材料學會製作箭矢、在城裡和野外做箭，一小時的箭錢開和不開差多少 |
| results | [撿到的食物實測](results/food.md) | 先吃撿到的肉和蜂蜜，少喝幾瓶藥水；兩隻騎士開和不開的比較、法師吃蜂蜜補 SP |
| results | [練功路線實測](results/grounds.md) | 單人路線各地圖的傷害、找怪時間、進場方式、存轉生的錢 |
| results | [咒術士、妖術師、大主教三轉實測](results/third-mage-priest.md) | 三個三轉任務從哪裡跑到哪裡、咒術士試煉怎麼過、兩樣材料要打多久 |
| results | [練功路線第二輪實測](results/grounds2.md) | 每個職業存轉生費的速度、魔法流派、沒走過的地圖、樞機主教 |
| results | [從初心者一路自己練](results/careers-range.md) | 法師、服事、弓箭手從 1 級開始自己練到哪裡、各段花多久、存轉生費的速度；另有七隻由 GM 給等級和錢，每次轉職自己完成，都到四轉 |
| results | [劍士、盜賊、商人：從初心者轉到四轉](results/careers-melee.md) | 六隻各轉到四轉時出過什麼錯、改了什麼、GM 給過什麼；另外三隻全靠打怪升級走到哪裡、存轉生費的速度 |
| results | [擴充職業：從初心者轉到四轉](results/careers-extended.md) | 槍手、忍者、跆拳、超級初學者、貓族各轉到四轉花多久、GM 給過什麼、錢花到哪裡去 |
| results | [從初心者到二轉：壓到 20 分鐘](results/early-game.md) | 六條線改前改後的分鐘、死亡、回城、停頓；免費翅膀、長路用飛的、鐵匠怎麼賺錢、688 份錄影裡站著不動的地方 |
| results | [二轉任務實測](results/second-jobs.md) | 13 種二轉：從初心者走過來要多久、哪幾隻用過幫忙、還沒證明的 |
| results | [轉生與進階二轉實測](results/rebirth.md) | 13 種進階二轉的秒數、租坐騎和獵鷹、從初心者到四轉接到哪裡 |
| results | [三轉任務實測](results/third-jobs.md) | 10 種三轉：從哪一職、過了沒、用過什麼幫忙、要準備什麼、試煉怎麼過 |
| results | [連續掛機好幾小時](results/stay.md) | 斷線、伺服器重開、遊戲當掉後怎麼回來；每一種停止原因在練功時怎麼處理；記憶體和錄製檔長多快 |
| results | [自動使用：什麼時候用什麼](results/auto-use.md) | `auto_use` 的實機結果：缺道具換下一樣、補狀態、解狀態、補血技能先放，和還沒測的 |
| results | [站著不動的時間](results/jams.md) | 從錄影找出沒有原因卻站著的地方，修好前後的比例 |
| results | [法師系：存錢和被貼身](results/mages.md) | 火系、冰雷巫師和法師改前改後的擊殺、藥水、收支、死亡；哪些法術會被打斷；各屬性去哪裡存錢；沒做好的地方 |

操作步驟放在 ro-agent skill（未公開），玩家的使用說明放在 [ro_agent/README](../../../ro_agent/README.md)。

[回開發索引](../README.md)
