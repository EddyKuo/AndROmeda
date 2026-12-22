# docs/2-dev/22-server

自研 C# 伺服器 `ro_server` 的開發文件，編號 221～227：架構、API、腳本、擴充步驟和自訂封包。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 221 | [Server 開發指南](221-server-development.md) | 從這裡開始：架構概要、規則、測試、查問題的工具 |
| 222 | [ro_server 系統架構](222-architecture.md) | 專案分層、啟動流程、地圖執行緒、資料庫 |
| 223 | [ro_server API 設計](223-api-design.md) | Game API、封包層、server MCP、GM 指令 |
| 224 | [Script 設計](224-script-design.md) | rAthena 腳本怎麼編譯和執行 |
| 225 | [ro_server 擴充操作手冊](225-how-to-extend.md) | 加封包、腳本指令、GM 指令、技能、資料庫遷移的步驟 |
| 226 | [ro_server 自己的封包](226-custom-packets.md) | rAthena 沒有、只有 ro_server 會送的封包 |

## 從哪裡開始看

先讀 221，再看 222 的架構。要新增功能時照 225 的步驟做。

## 怎麼修改

新文件用 22 開頭的下一個編號，標題以編號開頭，並加進 [2 開發](../README.md) 的 22 表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [102 ro_server 使用說明](../../1-guide/102-ro-server-quickstart.md)
- [109 C# 程式的命令列參數](../../1-guide/109-server-command-line-reference.md)
- [258 ro_server 設計](../25-programs/258-ro-server-design.md)
- [259 伺服器測試工具設計](../25-programs/259-server-test-tools-design.md)
