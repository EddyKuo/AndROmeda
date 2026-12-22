# docs/4-status/42-coverage

涵蓋率盤點，編號 421～427：client 和 server 各做到哪裡、還缺什麼、和 rAthena 哪裡不同。數字以各文件寫的日期和 commit 為準。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 421 | [client 涵蓋盤點](421-client-coverage.md) | 和 roBrowserLegacy 比對介面元件與封包處理 |
| 422 | [遊戲內容涵蓋度](422-mechanics-coverage.md) | 技能、物品、成長、狀態圖示，以 rAthena 資料庫為母體 |
| 423 | [ro_server 技能範圍](423-server-skills-coverage.md) | 各職業做了哪些技能 |
| 424 | [ro_server 技能單元涵蓋表](424-server-skill-units-coverage.md) | 地面技能單元，程式產生 |
| 425 | [ro_server 物品加成涵蓋表](425-server-item-bonus-coverage.md) | 每種 bonus 有沒有作用，程式產生 |
| 426 | [ro_server 和 rAthena 的差異](426-rathena-diff.md) | 刻意不同的地方與還沒做的 |

## 從哪裡開始看

看 client 缺什麼，從 421、422 開始；看 server，從 423 和 426 開始。

## 怎麼修改

- 424 由 `ro_server/tools/gate/unit_coverage.py` 產生，425 由 `ro_server/tools/gate/bonus_coverage.py` 產生，不要手改，改了程式就重跑。
- 422 的數字由 `tools/datagen/audit_mechanics.py` 產生，重跑指令寫在 422 開頭。
- 其他文件是手寫的，更新時一併改文件開頭的日期和 commit。
- 新文件用 42 開頭的下一個編號，並加進 [4 現況與測試](../README.md) 的表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [3 功能說明](../../3-features/README.md)
- [257 §3.8](../../2-dev/25-programs/257-data-generators-design.md)：檢查用腳本
