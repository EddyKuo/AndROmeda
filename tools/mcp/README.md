# tools/mcp

讓 MCP 主機（例如 Claude Code）控制正在執行的 `ro_client`，以及用同一套連線做的實機情境腳本。

## 內容

- `ro_client_mcp.py`：MCP stdio 轉接程式。`ro_client` 用 `--control FILE` 啟動時，會把連接埠和這次執行專用的權杖寫進檔案；這支腳本讀檔、連上 client，提供 `state`、`input`、`wait_event`、`camera`、`screenshot` 五個工具。參數在送進遊戲前逐欄檢查。`--mode observe` 不提供 `input`，`camera` 只能用 `get`。client 重開後會自動重新連線。
- `scenarios/`：啟動真的 client、送操作、截圖並檢查結果的腳本，見 [scenarios/README.md](scenarios/README.md)。它們也用這支腳本裡的 `ControlClient`。

## 從哪裡開始看

設定 MCP 主機的方式看 [107](../../docs/1-guide/107-mcp.md)，client 端的控制協定看 [214](../../docs/2-dev/21-client/214-mcp-control.md)。

## 怎麼修改

- 當成 MCP server 啟動：`python tools/mcp/ro_client_mcp.py --control <暫存資料夾>/ro_control.json [--mode observe|input]`。沒給 `--control` 時讀環境變數 `RO_CONTROL_FILE`。
- 新增或改工具時，client 端（`ro_client` 的控制介面）和這裡的參數檢查要一起改，並更新 214。
- 改完跑離線檢查 `python tools/mcp/scenarios/adapter_check.py`（需要 `--client`、`--cwd`、`--out`），它檢查工具清單和 `observe` 模式。

## 相關文件

- [107 用 MCP 操作 client 與 server](../../docs/1-guide/107-mcp.md)
- [214 控制介面與 MCP](../../docs/2-dev/21-client/214-mcp-control.md)
- [257 §8](../../docs/2-dev/25-programs/257-data-generators-design.md)
