# tools/mcp/scenarios

實機情境腳本。每支啟動真的 `ro_client`，透過控制介面送出操作、截圖，再檢查狀態，用來驗證某個功能或拍文件用的圖。多數需要伺服器（本機 rAthena 或 `ro_server`），少數可以離線。

## 內容

- `*_case.py`：一個功能一支，例如 `gps_case.py`（GPS 自動走路）、`scrollbar_case.py`（捲軸拖曳）、`skill_case.py`（單一技能從按鍵到特效）、`job_paths_case.py`（走完轉職路線並拍下每個 NPC）。
- `readme_shots_case.py`：重拍 `docs/images/` 的 README 圖片，會建一個暫用的 `ro_server` 資料庫和角色。
- `manual_shots_case.py`：使用手冊的截圖。
- `adapter_check.py`：離線檢查 `ro_client_mcp.py`。
- `test_backend.py`：測試資料的備份與還原，支援 rAthena 的 MariaDB 和 `ro_server` 的 PostgreSQL（環境變數 `RO_TEST_BACKEND`），不能單獨執行。
- `m43_social_case.py`：由 `m43_flows_case.py` 載入，不能單獨執行。

每支腳本的用途、預設帳號和額外參數列在 [257 §8.2](../../../docs/2-dev/25-programs/257-data-generators-design.md) 的表格。

## 怎麼使用與修改

- 共同參數：`--client`（`ro_client` 執行檔）、`--cwd`（有 `assets/` 的資料夾，通常是 repo 根目錄）、`--out`（截圖和報告）、`--user`、`--password`、`--char-name`、`--char-id`。沒有預設值的要自己給。
- 只用專門的測試帳號（例如 `skilltest1`），不要拿平常玩的角色。會改角色資料的腳本在開始前存一份，結束後還原。
- 多數腳本寫死了測試帳號、角色和地點，資料庫沒有這些角色時要先建立，或用參數指定。
- 新增一支情境時，沿用 `ro_client_mcp.py` 的 `ControlClient` 和 `test_backend.py` 的備份還原，完成後在 257 §8.2 的表格加一列。
- `test_backend.py` 的自我測試：`python tools/testing/test_test_backend.py --offline`。

## 相關文件

- [107 用 MCP 操作 client 與 server](../../../docs/1-guide/107-mcp.md)
- [214 控制介面與 MCP](../../../docs/2-dev/21-client/214-mcp-control.md)
