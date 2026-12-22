# docs/2-dev/25-programs

每支執行檔的設計文件，編號 251～259：需求、架構、流程、錯誤處理、測試，以及從零做出來的步驟。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 251 | [全部執行檔：總覽與從零建置](251-programs-overview-and-build.md) | 從這裡開始：全部執行檔的一覽表和建出全部的指令 |
| 252 | [ro_core 設計](252-ro-core-design.md) | 讀檔、封包、連線的共用函式庫 |
| 253 | [ro_client 設計](253-ro-client-design.md) | 遊戲 client |
| 254 | [ro_studio 設計](254-ro-studio-design.md) | 資源檢視器與紙娃娃 |
| 255 | [ro_city 設計](255-ro-city-design.md) | `ro_city_viewer`、`ro_city_export`：3D 地圖的匯出、繪製和打包 |
| 256 | [命令列工具設計](256-command-line-tools-design.md) | GRF、LUB、外觀稽核、連線測試、地圖普查等小工具 |
| 257 | [資料產生器與輔助腳本設計](257-data-generators-design.md) | `tools/` 底下的 Python 腳本 |
| 258 | [ro_server 設計](258-ro-server-design.md) | C# 遊戲伺服器 |
| 259 | [伺服器測試工具設計](259-server-test-tools-design.md) | `ro_proxy`、`ro_diff`、`ro_bot` 與閘門 |

## 從哪裡開始看

先看 251 的一覽表，找到要看的程式再讀對應的文件。每支程式的完整參數不在這裡，C++ 程式在 [108](../../1-guide/108-command-line-reference.md)，C# 程式在 [109](../../1-guide/109-server-command-line-reference.md)。

## 怎麼修改

改了程式的架構、參數或建置方式，同步更新對應的設計文件；改了參數也要更新 108 或 109。新增一支執行檔時，在 251 的一覽表加一列，並寫一份新的設計文件。25 已經有 9 份，新的設計文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），再加進 [2 開發](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [202 從研究到執行檔](../202-from-research-to-programs.md)
- [103 工具使用說明](../../1-guide/103-tools-usage.md)
