# tools/testing

client 的技能實測、特效掃描、重構前後比對，以及規則檢查和 Python 工具的自我測試。

## 內容

- 技能實測：`skill_sweep_list.py`（列出每個職業的技能和前置需求）、`skill_sweep.py`（啟動 client 逐一施放，子命令 `run`、`report`、`case-report`）、`skill_sweep_parallel.py`（多個帳號同時測再合併）、`skill_ledger.py`（合併歷次結果，只列出需要重測的技能）、`skill_cases_compare.py`（列出在 rAthena 通過、在 `ro_server` 沒通過的案例）。
- 特效：`effect_scan.py`（離線播放每個特效，依畫面變化分類）、`effect_paths_scan.py`（找出特效用到但 GRF 裡沒有的檔案）。
- 重構前後比對：`refactor_baseline.py`，`record` 保存固定情境的截圖和紀錄，`compare` 比較兩次結果。
- 規則檢查：`check_packet_lengths.py`（封包長度表格式、和 `packets.yaml` 一致、和 roBrowserLegacy 的差異都已登記）、`check_render_no_send.py`（繪製程式不能送封包）。
- 自我測試：`test_datagen_parsers.py`、`test_build_map_npcs.py`、`test_build_hd_pack.py`、`test_refactor_baseline.py`、`test_test_backend.py`。

## 從哪裡開始看

[257 §9](../../docs/2-dev/25-programs/257-data-generators-design.md) 有流程圖和每支腳本的參數。技能測試的做法和結果在 432 技能自動實測（未公開）。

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
