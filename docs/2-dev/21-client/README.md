# docs/2-dev/21-client

`ro_client` 的開發文件，編號 211～215：程式位置、目錄結構、封包表，以及給 MCP 用的控制介面。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 211 | [Client 開發指南](211-client-development.md) | 從這裡開始：程式位置、建置、測試、常見修改 |
| 212 | [程式碼目錄結構](212-source-layout.md) | 每個資料夾放什麼 |
| 213 | [封包表與產生的編解碼](213-packet-table.md) | `protocol/packets.yaml` 怎麼寫、怎麼產生程式 |
| 214 | [客戶端控制介面與 MCP](214-mcp-control.md) | client MCP 的工具、欄位、事件和限制 |

## 從哪裡開始看

第一次改 client 先讀 211，再用 212 找要改的資料夾。要加封包看 213，兩邊都要改的功能先看 [201](../201-client-server-co-development.md)。

## 怎麼修改

新文件用 21 開頭的下一個編號，標題以編號開頭，並加進 [2 開發](../README.md) 的 21 表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [253 ro_client 設計](../25-programs/253-ro-client-design.md)
- [107 用 MCP 操作 client 與 server](../../1-guide/107-mcp.md)
- [3 功能說明](../../3-features/README.md)：每個 client 功能的做法
