# docs/2-dev/23-story

劇情、任務和 NPC 內容的開發文件，編號 231～239：怎麼寫 NPC、怎麼查任務流程、轉職路線和範例。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 231 | [新增劇情流程](231-adding-story-quests.md) | 從這裡開始：參考網站、寫 NPC、任務視窗、測試，附範例 |
| 232 | [C# NPC 操作參考](232-content-npc-howto.md) | `Talk` 的所有操作、變數、事件、熱重載 |
| 233 | [全端操作與內容製作指南](233-content-pipeline.md) | 新任務、物品、魔物、技能、特效和圖檔打包 |
| 234 | [從 NPC 腳本反推任務流程](234-deriving-quest-flow.md) | 找不到攻略時，從 rAthena 腳本看出流程 |
| 235 | [NPC 任務走查測試](235-npc-quest-walkthrough-tests.md) | 自動走完任務，量腳本涵蓋率 |
| 236 | [twRO 任務攻略的線上來源](236-quest-sources.md) | 每個網站有什麼、哪類任務先看哪裡 |
| 237 | [twRO 版本與任務年表](237-quest-history.md) | EP1.0 到 CH1 的日期、主線順序和對應腳本 |
| 238 | [每個職業從初心者到四轉](238-job-paths.md) | 20 條轉職路線、條件、怎麼自動測試 |

- `examples/`：231 用的完整範例「失蹤的信差」，見 [examples/README.md](examples/README.md)。

![範例劇情：在普隆德拉接任務](../../images/story_accept.jpg)

## 從哪裡開始看

先讀 231，照著 `examples/courier-story/` 跑一次。寫 NPC 時查 232，要加物品、魔物或圖檔時看 233。

## 怎麼修改

238 標記之間的各職業表由 `python tools/docs/build_job_paths.py` 產生，不要手改；加 `--check` 檢查是否過期。其他文件是手寫的。23 已經有 9 份，新文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [2 開發](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [11 轉職流程](../../1-guide/11-job-change/README.md)：給玩家看的轉職圖文指南
- [341 怪物、NPC 名稱與對話](../../3-features/34-text/341-twro-text.md)
