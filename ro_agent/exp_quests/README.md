# 可以重複做的經驗任務

每個檔是一家任務，接和交的對話都一樣。`tools/datagen/build_agent_exp_quests.py` 會讀這裡，產生 `presets/exp_quests.json`，形狀和轉職任務相同，所以由同一套程式去做（`behavior/job_quest/`）。要不要接由 `behavior/job_quest/offers.py` 決定。

| 檔案 | 任務 |
| --- | --- |
| `society.yaml` | 朱諾怪物學會，Base 70–95，21 張地圖各一個 |
| `illusion.yaml` | 幻影調查團，Base 100 起 |
| `eden_b11.yaml` 到 `eden_b91.yaml`，七個 | 伊甸園看板，Base 11–99，檔名是最低等級 |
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
| `one_at_a_time` | `true` 是這塊看板一次只能接一個 |
| `hand_in` | 交任務的人或選項和接的時候不同，就寫在這裡 |
| `hand_in_level` | `any` 是交的時候不看等級，`same` 是要和接的時候同一個範圍 |
| `needs_room` | 接或交之前背包要空幾格、負重要空多少：`{slots: 1, weight: 100}` |
| `each` | 一個任務一筆 |

`each` 裡面：

| 欄位 | 內容 |
| --- | --- |
| `map` | 打怪的地圖。免費傳送師去不了的會先跳過，產生時會列出來 |
| `at` 或 `npc` | 發任務的 NPC 座標；不在同一張圖就用 `npc: [地圖, x, y]` |
| `level`、`until` | Base 幾級到幾級能接。沒寫 `until` 就是往上 25 級 |
| `quest` | 任務編號；第一次和之後不同時寫清單 |
| `again` | 交完後的冷卻任務，時間沒到不能再接 |
| `exp` | `[Base, Job]` |
| `items` | 要收的東西：`item`、`count`，和從哪裡掉的 `from`（怪物、地圖、掉率） |
| `gives` | 除了經驗還給什麼 |
| `exp_late`、`job_exp_by_level` | 只是記下來給人看：等級離開範圍才交，或等級不同時，經驗是多少 |

產生器會檢查 NPC 座標、等級、經驗、數量、冷卻、選項的中英文，並從出沒點算出要打哪些怪、每隻多少經驗。有一項不對就不寫檔。

```bash
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables           # 重建
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables --check   # 只檢查
```
