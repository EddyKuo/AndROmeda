# docs/2-dev/21-client

`ro_client` 的開發文件涵蓋 211～216，包括程式位置、封包表、MCP 控制介面，以及負載與記憶體。Client 外掛平台、Game API 與自動遊玩（Agent）獨立放在 [26-agent](../26-agent/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 211 | [Client 開發指南](211-client-development.md) | 從這裡開始：程式位置、建置、測試、常見修改 |
| 212 | [程式碼目錄結構](212-source-layout.md) | 每個資料夾放什麼 |
| 213 | [封包表與產生的編解碼](213-packet-table.md) | `protocol/packets.yaml` 怎麼寫、怎麼產生程式 |
| 214 | [客戶端控制介面與 MCP](214-mcp-control.md) | client MCP 的工具、欄位、事件和限制 |
| 216 | [Client 的負載與記憶體](216-load-and-memory.md) | 什麼時候畫、快取的上限、怎麼量、換地圖的停頓 |

## 從哪裡開始看

第一次改 client 先讀 211，再用 212 找要改的資料夾。要加封包看 213，兩邊都要改的功能先看 [201](../201-client-server-co-development.md)。要開發 Client Game API、外掛宿主或自動遊玩外掛看 [26 Agent 與 Client 外掛](../26-agent/README.md)。

## 怎麼修改

新文件用 21 開頭的下一個編號，標題以編號開頭，並加進 [2 開發](../README.md) 的 21 表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [26 Agent 與 Client 外掛](../26-agent/README.md)：Client Game API（[261](../26-agent/261-client-game-api.md)）、獨立程序外掛平台（[262](../26-agent/262-client-plugin-platform.md)）、自動遊玩外掛（[263](../26-agent/263-client-agent.md)）、職業策略（[264](../26-agent/264-agent-job-profiles.md)）、YAML 設定檔規格（[265](../26-agent/265-agent-control-files.md)）、IPC 協定契約（[266](../26-agent/266-plugin-ipc-protocol.md)）與 Python 實作選型（[267](../26-agent/267-python-agent-implementation.md)）
- [253 ro_client 設計](../25-programs/253-ro-client-design.md)
- [107 用 MCP 操作 client 與 server](../../1-guide/107-mcp.md)
- [3 功能說明](../../3-features/README.md)：每個 client 功能的做法
