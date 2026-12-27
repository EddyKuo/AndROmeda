# 可以重複做的經驗任務

每個檔是一家任務，接和交的對話都一樣。`tools/datagen/build_agent_exp_quests.py` 會讀這裡，產生 `presets/exp_quests.json`，形狀和轉職任務相同，所以由同一套程式去做（`behavior/job_quest/`）。要不要接由 `behavior/job_quest/offers.py` 決定。

| 檔案 | 任務 |
| --- | --- |
| `society.yaml` | 朱諾怪物學會，Base 70–95，21 張地圖各一個 |
| `illusion.yaml` | 幻影調查團，Base 100 起 |
| `eden.yaml`、`eden_100.yaml`、`eden_111.yaml` | 伊甸園每日任務：拉吉（Base 131–140）、Gelkah（100–110）、Mingmin（111–120） |

## 欄位

| 欄位 | 內容 |
| --- | --- |
| `family`、`name` | 代號；`name` 會寫在任務名稱前面 |
| `script` | rAthena 腳本，可以寫清單 |
| `way_min` | 專程去接、回來一趟大約幾分鐘，用來算划不划算；單筆不同就寫在那一筆裡 |
| `count` | 要打幾隻；單筆不同就寫在那一筆裡 |
| `answers` | 接任務時選哪一項，中文和英文都要寫，順序不拘。`ask`、`ask_en` 是「問這句話時才這樣答」 |
| `before` | 接之前要先做的步驟，寫法和 [job_quests](../job_quests/README.md) 一樣，例如入團、加入伊甸園 |
| `door` | 寫在 `before` 的步驟裡：這一步是走進房間的門，交任務之前也要做 |
| `join` | 另一個檔的檔名：先做那個檔的 `before`，再做自己的。伊甸園三個檔共用加入的步驟 |
| `npc`、`town` | 全家共用的發任務 NPC，和他附近的城 |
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

產生器會檢查 NPC 座標、等級、經驗、數量、冷卻、選項的中英文，並從出沒點算出要打哪些怪、每隻多少經驗。有一項不對就不寫檔。

```bash
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables           # 重建
python tools/datagen/build_agent_exp_quests.py --rathena <rathena> --tables <dist>/data/tables --check   # 只檢查
```
