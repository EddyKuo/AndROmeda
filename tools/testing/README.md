# tools/testing

client 的技能實測、特效掃描、重構前後比對，以及規則檢查和 Python 工具的自我測試。

## 內容

### 技能與特效實測

| 腳本 | 用途 | 輸出 |
| --- | --- | --- |
| `skill_sweep_list.py` | 由外觀表和 rAthena 技能資料庫列出每個職業的技能、目標種類和前置需求，共用技能只測一次 | `skill_list.tsv` |
| `skill_sweep.py` | 啟動 client 逐一施放並分類結果，中途停掉會接著跑。子命令 `run`、`report`、`case-report` | `raw.tsv`、`results.tsv` 或 `cases.tsv`、截圖 |
| `skill_sweep_parallel.py` | 用多個帳號同時測，再合併成一份結果 | 同上 |
| `skill_ledger.py` | 合併歷次結果，`--retest` 只印出沒測過或修過之後要重測的技能 | 總帳 TSV、Markdown |
| `skill_cases_compare.py` | 列出在 rAthena 通過、在 `ro_server` 沒通過的案例 | 比較 TSV |
| `effect_scan.py` | 離線播放每個特效，依畫面變化分成畫得出、沒畫出、缺檔、未支援 | 每個特效一列的 TSV |
| `effect_paths_scan.py` | 找出特效用到但 GRF 裡沒有的檔案 | 缺檔 TSV |

### ro-agent 實測紀錄

| 腳本 | 用途 | 輸出 |
| --- | --- | --- |
| `agent_stays.py` | 讀 ro-agent 的錄影檔，把每一次待在同一張地圖的時間整理成一列：殺了什麼、掉多少 HP、死幾次、當時的等級、素質和裝備。`tools/datagen/fit_agent_grounds.py` 用它校正收入和危險的估算 | 每段一列的 JSONL（`--out`） |
| `agent_stalls.py` | 讀 ro-agent 的紀錄（`state/replays/*.jsonl`），列出角色站著 5 秒以上什麼都沒做的段落，依原因加總。電腦整台停住的時間不算，合理的等待另外列 | 每個原因一列的表，`--out` 另存每段一列的 JSONL |
| `agent_trips.py` | 讀 ro-agent 的紀錄，算多久回城一次、為什麼回城、出城和回城時背包裝了什麼，以及每小時打幾隻、賺多少、花多少 | 每個角色一列，加上全部的中位數；`--each` 每趟一列，`--out` 存成 JSON Lines |
| `agent_errands.py` | 不用開遊戲，檢查 ro-agent 挑了一件任務、換上那件任務的設定之後，還會不會挑同一件。不會的話，角色會在城裡一直換設定（[283 §9.19](../../docs/2-dev/28-agent-testing/283-agent-lessons-town-and-host.md)）。要用 ro-agent 的 Python 執行，全部職業約兩分鐘 | 檢查了幾件、哪幾件換了設定就不挑了 |

### 比對與規則檢查

| 腳本 | 用途 | CTest 名稱 |
| --- | --- | --- |
| `refactor_baseline.py` | `record` 保存固定情境的截圖和紀錄，`compare` 比較兩次結果，確認整理程式沒有改變行為 | － |
| `check_packet_lengths.py` | `table`：長度表格式，和 `packets.yaml` 一致。`robrowser`：和 roBrowserLegacy 的差異都已登記 | `ro_packet_lengths`、`ro_packet_lengths_vs_robrowser` |
| `check_render_no_send.py` | `ro_client/src/render/` 的繪製程式不能送封包 | `ro_render_no_send` |
| `check_render_textures.py` | 用 `add_texture` 放進繪圖器的圖，同一個檔案要先問 `has_texture`，因為換地圖就會換一個繪圖器（[329 §7](../../docs/3-features/32-skills/329-damage-numbers.md)） | `ro_render_textures` |
| `client_text_scan.py` | `ro_client/src` 裡玩家看得到的字串沒有英文。放行清單和理由在 `client_text_ok.tsv`，說明見 [344](../../docs/3-features/34-text/344-client-text.md) | `ro_client_text` |

### 自我測試

| 腳本 | 測什麼 | CTest 名稱 |
| --- | --- | --- |
| `test_datagen_parsers.py` | `tools/datagen` 的解析函式：非 ASCII 的 Lua 鍵、排序、JavaScript 註解與字串 | `ro_datagen_parsers_selftest` |
| `test_build_mob_drops.py` | `build_mob_drops.py`：掉落、MVP 獎勵、地圖專屬掉落、等級差、出怪數量與重生時間 | `ro_build_mob_drops_selftest` |
| `test_build_agent_gear_goals.py` | `build_agent_gear_goals.py` 找得出裝備目標檔裡寫錯的地方 | 沒有登記 |
| `test_build_map_npcs.py` | `build_map_npcs.py`：腳本載入順序、傳點、複製與隱藏的 NPC、首領 | `ro_build_map_npcs_selftest` |
| `test_install_server.py` | `tools/package/install_server.py`：免費服飾商店會一起裝，只給測試用的 NPC 不會；使用者自己加的檔案重裝後還在 | `ro_install_server_selftest` |
| `test_own_names.py` | twRO 沒有中文時才用我們取的名稱，以及目錄裡的同名技能、狀態 | `ro_own_names_selftest` |
| `test_item_texts.py` | `item_script.py`、`item_texts.py`：從伺服器腳本產生的物品說明 | `ro_item_texts_selftest` |
| `test_build_hd_pack.py` | `build_hd_pack.py`：鏤空暗邊、快取鍵、縮成兩倍 | `ro_build_hd_pack_selftest` |
| `test_refactor_baseline.py` | `refactor_baseline.py compare` 抓得到缺少、當掉、逾時的情境 | `ro_refactor_baseline_selftest` |
| `test_agent_stalls.py` | `agent_stalls.py`：什麼算站著不動，沒有資料的時間和有用的休息不算 | `ro_agent_stalls_selftest` |
| `test_agent_trips.py` | `agent_trips.py`：怎樣算回城一趟，收入和花費怎麼加總 | `ro_agent_trips_selftest` |
| `test_agent_stays.py` | `agent_stays.py`：在一張圖打怪從哪裡算到哪裡，掉多少 HP；`fit_agent_grounds.py --take` 留下什麼 | `ro_agent_stays_selftest` |
| `test_client_text_scan.py` | `client_text_scan.py`：什麼算玩家看得到，放行清單怎麼用 | `ro_client_text_selftest` |
| `test_build_tables.py` | `build_tables.py`：在假的 `dist/` 裡重做資料表 | `ro_build_tables_selftest` |
| `test_test_backend.py` | 情境腳本用的資料備份與還原 `test_backend.py` | 沒有登記 |

## 從哪裡開始看

[257 §9](../../docs/2-dev/25-programs/257-data-generators-design.md) 有流程圖和每支腳本的參數。技能測試從 `skill_sweep_list.py` 和 `skill_sweep.py` 開頭的說明看起。

## 怎麼修改

- 規則檢查和自我測試由 `tools/CMakeLists.txt` 與 `ro_core` 登記到 `ctest`，改完跑：

  ```sh
  ctest --test-dir build -C Release -R "selftest|packet_lengths|render_no_send" --output-on-failure
  ```

  `test_test_backend.py` 沒有登記，手動跑 `python tools/testing/test_test_backend.py --offline`；不加 `--offline` 會連本機資料庫。
- 要重測技能時，先用 `skill_ledger.py --retest` 找出沒測過或修過之後要重測的技能，再用 `skill_sweep.py run --skills` 只測那些。
- 實測只能用測試帳號。`skill_sweep.py` 預設讀 `build/skill_list.tsv`，結果寫到 `assets/skill-test/skill-sweep`，這些都不進 Git。
- 新增一支自我測試時，在 `tools/CMakeLists.txt` 用 `add_test` 登記，需要選用套件的測試可以像 `test_build_hd_pack.py` 一樣，缺套件時回傳 77，並在 CMake 設 `SKIP_RETURN_CODE 77`。

## 相關文件

- [257 §9](../../docs/2-dev/25-programs/257-data-generators-design.md)
- [213 封包表](../../docs/2-dev/21-client/213-packet-table.md)
- [322 技能特效](../../docs/3-features/32-skills/322-skill-fx.md)
