# ro_client/src/control

測試用的控制介面。加 `--control FILE` 才會開：在 `127.0.0.1` 的隨機埠監聽，把埠號和這次的 token 寫進檔案，之後一行一個 JSON。`tools/mcp/ro_client_mcp.py` 經由它讓 MCP 操作 client。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `control_server.hpp`、`control_server.cpp` | socket 執行緒：驗 token、收請求、檢查模式（`observe` 只能看，`input` 可以操作），經有界佇列交給主執行緒 |
| `control_events.hpp`、`control_events.cpp` | 有上限的事件紀錄，`wait_event` 從指定的流水號往後等 |
| `control_json.hpp`、`control_json.cpp` | 小型 JSON 值、解析與輸出 |
| `mouse_plan.hpp` | 把控制介面的滑鼠動作（點擊、按下、放開、相對移動、按住的修飾鍵）拆成步驟 |

主執行緒那一側在 `../app/client_control.cpp`，技能事件在 `../net/online_control.cpp`。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 新增工具或欄位時，同步更新 `tools/mcp/` 的轉接程式和 214。
- 相關 CTest：`ro_control_test`（JSON、事件等待、token、模式與上限）、`ro_mouse_plan_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(control|mouse_plan)_test$"
```

## 相關文件

- [214 客戶端控制介面與 MCP](../../../docs/2-dev/21-client/214-mcp-control.md)
- 215 C++ 客戶端 MCP 除錯實作清單（未公開）
- [107 用 MCP 操作 client 與 server](../../../docs/1-guide/107-mcp.md)
