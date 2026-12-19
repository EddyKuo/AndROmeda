# 4 現況與測試

做到哪裡、還缺什麼、怎麼測。數字以各文件寫的日期和 commit 為準。

## 41 進度

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 411 | [ro_server 現況](41-progress/411-ro-server-status.md) | 建置、測試數量、已知差異、§6 待辦 |
| 412 | [ro_client 系統總表](41-progress/412-client-systems.md) | client 已完成的系統 |

## 42 涵蓋率

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 421 | [client 涵蓋盤點](42-coverage/421-client-coverage.md) | 和 roBrowserLegacy 比對介面與封包 |
| 422 | [遊戲內容涵蓋度](42-coverage/422-mechanics-coverage.md) | 技能、物品、成長、狀態圖示 |
| 423 | [ro_server 技能範圍](42-coverage/423-server-skills-coverage.md) | 各職業做了哪些技能 |
| 424 | [ro_server 技能單元](42-coverage/424-server-skill-units-coverage.md) | 程式產生，地面技能單元 |
| 425 | [ro_server 物品加成](42-coverage/425-server-item-bonus-coverage.md) | 程式產生，每種 bonus 有沒有作用 |
| 426 | [和 rAthena 的差異](42-coverage/426-rathena-diff.md) | 刻意不同的地方與還沒做的 |
| 427 | [腳本反組譯比對](42-coverage/427-script-disassembly.md) | 和 rAthena 編譯結果逐條比對 |

## 43 測試

怎麼跑 `ro_server` 的測試、怎麼挑 collection，見 [43 測試說明](43-testing/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 431 | － | 每個技能測過沒、結果、要不要重測 |
| 432 | － | 測試清單和工具用法 |
| 433 | － | 程式產生的分類報表 |
| 434 | － | 武器、彈藥、坐騎、隊友等條件 |
| 435 | － | 逐案例判定 |
| 436 | － | 同一批案例在兩邊的結果 |
| 437 | － | 79 個職業的技能 |
| 438 | － | 用 client 連上去測的紀錄 |
| 439 | － | 一個指令跑完所有檢查 |

[回文件總索引](../README.md)
