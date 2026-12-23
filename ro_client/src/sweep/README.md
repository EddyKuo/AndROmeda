# ro_client/src/sweep

自動測試模式：逐一播放特效或逐一施放技能，並留下截圖和結果表。只能用在自己架的伺服器和測試帳號。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `effect_sweep.*` | `--effect-sweep LIST`：離線逐一播放清單上的特效，比對播放前後的像素，寫出 `sweep.tsv` 和截圖 |
| `skill_sweep.*` | `--skill-sweep PLAN.tsv`：連線後用 GM 指令換職業、補道具、生怪，逐一施放技能，寫出 `raw.tsv`、截圖和事件紀錄 |
| `skill_sweep_plan.*` | 讀計畫 TSV（由 `tools/testing/skill_sweep_list.py` 產生）、續跑檔，寫結果列 |
| `skill_sweep_combo.*` | 連技和陷阱類技能施放前要先做的步驟 |
| `combo_window.hpp` | 主角何時可以接下一個連技，依 `ZC_COMBODELAY` 計時 |

`ClientApp` 那一側在 `../app/client_skill_sweep.cpp`。結果由 `tools/testing/skill_sweep.py`、`tools/testing/effect_scan.py` 分析。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 改計畫或結果欄位時，同步改 `tools/testing/` 的腳本。
- 相關 CTest：`ro_effect_sweep_test`、`ro_skill_sweep_test`（計畫 TSV、續跑檔、連技步驟）。

```powershell
ctest --test-dir build -C Release -R "^ro_(effect|skill)_sweep_test$"
```

## 相關文件

- [253 ro_client 設計 §4.14](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [322 技能特效畫不出來的根因與全表掃描](../../../docs/3-features/32-skills/322-skill-fx.md)
- [108 命令列參考](../../../docs/1-guide/108-command-line-reference.md)
