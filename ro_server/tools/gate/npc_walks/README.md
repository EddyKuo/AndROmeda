# ro_server/tools/gate/npc_walks

任務走查檔。自動走訪（`ro_diff crawl`）一次只看一個 NPC，走不到需要好幾個 NPC 依序完成的任務、轉職，或要特定答案、特定順序的對話；這些就寫成走查，由 `ro_diff walk`（`tools/RoServer.Diff/Walk.cs`）照順序一步步做，用來量 NPC 腳本的涵蓋率。

## 內容

每份檔案放一組主題的走查：

- `novice_main.json` — 新角色從船艙、新手島到依斯魯德學院，以及新手主線用到的舊任務。
- `first_jobs.json`、`second_jobs.json`、`third_jobs.json` — 一轉、二轉、三轉的轉職任務。
- `expanded_jobs.json` — 擴充職業的轉職（超級初心者、跆拳、槍手、忍者等）。
- `job_paths.json` — 每個職業從新角色一路到四轉，用 `use` 串起其他檔案的走查。
- `eden.json` — 伊甸園（`moc_para01`）的任務。
- `town_quests.json`、`town_enchants.json`、`town_gaps.json`、`town_state.json` — 六個城鎮裡自動走訪走不到的分支：要特定道具、特定裝備或亂數結果、特定角色狀態的 NPC。

## 格式

JSON，可以寫 `//` 和 `/* */` 註解。最外層是 `{"walks": [walk, ...]}`；每個 walk 有 `name`、`sources`（依據的腳本位置）、`start`（開始時跑的 GM 指令）和 `steps`。每一步指定要點的 NPC 和位置、選單答案、要先下的 GM 指令，也可以用 `expect` 檢查結束時的職業、等級、地圖，用 `have` 檢查背包裡該有的道具。完整欄位寫在 `Walk.cs` 開頭的註解和 [235](../../../../docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md)。

每個 walk 都從還原後的資料庫和同一個走訪角色開始。答案、變數、任務編號和道具都要從 rAthena 的腳本讀出來，在 `sources` 寫出檔名和行號。

## 怎麼執行

```powershell
python ro_server/tools/gate/npc_coverage.py --config Release --shards 1 --no-crawl --walks ro_server/tools/gate/npc_walks/first_jobs.json
```

`--walks` 可以用逗號列好幾個檔，或給一個資料夾。不加 `--walks` 時用內建的走查。

## 怎麼修改

- 新任務加一個 walk 到主題相同的檔案；沒有合適的檔就開新檔。
- 寫完先單獨跑那個檔，確認每個 walk 都走完（`done` 等於 `steps`）。
- `use` 會在執行前被 `npc_coverage.py` 換成被引用 walk 的步驟，改了被引用的 walk，`job_paths.json` 也會跟著變。

## 相關文件

- [235 NPC 任務走查測試](../../../../docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md)：怎麼寫走查、每個欄位的意思
- [109 §9.3](../../../../docs/1-guide/109-server-command-line-reference.md)：`npc_coverage.py` 的選項
