# 伊甸園的課程、教學、雜項和換裝備的任務

一個檔案是一條任務。`tools/datagen/build_agent_eden_quests.py` 讀這裡，檢查後產生 `presets/eden_quests.json`。打怪類的看板任務不在這裡，在 [exp_quests](../exp_quests/README.md)。

由 `behavior/job_quest/chains.py` 決定做哪一個，`behavior/job_quest/run.py` 去做。玩家的設定見 [265 §5.22](../../docs/2-dev/26-agent/265-agent-control-files.md#522-eden_quests做伊甸園的任務)，任務內容和行號見 [56](../../docs/5-research/56-eden-quests/README.md)。

## 檔名決定種類

| 開頭 | 種類 | 什麼時候做 |
| --- | --- | --- |
| `gear` | 裝備課程 | 每階段一次，身上的裝備沒有比較好才做 |
| `tutorial` | 教學 | 一次 |
| `aigu` | 打開 121–130 級任務的對話 | 一次 |
| `tickets`、`search`、`delivery` | 每日的雜項 | 一天一次，跟著 `boards` 設定 |
| `gear2_errand` | 防具附魔的跑腿 | `enchant: true` 才做 |
| `token` | 給的東西能換裝備的任務，不限伊甸園的 | [裝備清單](../gear_goals/README.md)要換的還不夠時才做，`eden_quests` 沒開也一樣 |

## 欄位

步驟（`steps`）的寫法和 [job_quests](../job_quests/README.md) 一樣。另外有：

| 欄位 | 內容 |
| --- | --- |
| `levels` | Base 幾級到幾級能開始。已經開始的，升過頭還是會做完 |
| `join` | 沒有伊甸園標誌時先加入 |
| `door` | 要找的人在成員房間裡，先過大廳 47,39 的門。漏寫的話，人會在門外來回走 |
| `reward`、`weapons` | 給的裝備，拿來和身上的比；`weapons` 是可以挑一把的 |
| `finished` | 怎麼知道做過了：NPC 說的話、身上有的東西，或任務視窗裡留著的任務 |
| `again` | 可以重做，這是交完後的冷卻任務 |
| `jobs`、`jobs_only` | 哪些職業能做：`jobs` 連之後的職業也算，`jobs_only` 只算寫出來的。幾個步驟都寫時，要全部符合。職業名稱寫錯，或沒有職業全部符合，產生器會報錯 |
| `after` | 要先做完哪一條任務，寫它的 `name` |
| `needs` | 身上要有這些東西才做，例如 20 張好運彩券 |
| `exp` | `[Base, Job]` |
| `repeat`、`source`、`gives`、`fail`、`note` | 只給人看，不進產生的檔案 |

產生器會核對欄位名稱、NPC 座標、任務編號、物品、選項的中英文和裝備。有一項不對就不寫檔。

```bash
python tools/datagen/build_agent_eden_quests.py --rathena <rathena> --tables <dist>/data/tables           # 重建
python tools/datagen/build_agent_eden_quests.py --rathena <rathena> --tables <dist>/data/tables --check   # 只檢查
```

## 有哪些任務

| 檔案 | 任務 |
| --- | --- |
| `aigu.yaml` | 旋律傑克的交易 |
| `delivery_blanket.yaml` | 運送毛毯 |
| `delivery_honey.yaml` | 運送蜂蜜 |
| `delivery_insecticide.yaml` | 運送殺蟲劑 |
| `gear2_100_ashvacuum.yaml` | 高階訓練 異界 |
| `gear2_60_comodo.yaml` | 高階訓練 克魔島 |
| `gear2_70_glastheim.yaml` | 高階訓練 克雷斯特漢姆古城 |
| `gear2_80_einbroch.yaml` | 高階訓練 艾音布羅克 |
| `gear2_90_icedungeon.yaml` | 高階訓練 拉赫冰穴 |
| `gear2_errand.yaml` | 米賀爾的跑腿（防具附魔） |
| `gear_1a_desert.yaml` | 伊甸園訓練一 征服沙漠 |
| `gear_1b_culvert.yaml` | 伊甸園訓練一 征服地下水道 |
| `gear_2a_ghost_cave.yaml` | 伊甸園訓練二 征服殭屍洞 |
| `gear_2b_ant_hell.yaml` | 伊甸園訓練二 征服螞蟻地獄 |
| `gear_3a_orc_village.yaml` | 伊甸園訓練三 征服獸人村 |
| `gear_3b_orc_dungeon.yaml` | 伊甸園訓練三 征服獸人迷宮 |
| `gear_3c_ocean_city.yaml` | 伊甸園訓練三 征服海底都市 |
| `search.yaml` | 伊甸園搜索 |
| `tickets.yaml` | 好運彩券換經驗 |
| `token_1_banquet.yaml` | 王宮宴會 |
| `token_2_sauce.yaml` | 宴會的醬料 |
| `token_3_griffon.yaml` | 宴會的烤獅鷲 |
| `token_4_dishes.yaml` | 宴會的碗盤 |
| `tutorial_goal.yaml` | 五位達人的考試 |
| `tutorial_instructor.yaml` | 附魔教學 |
