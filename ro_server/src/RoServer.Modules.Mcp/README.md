# RoServer.Modules.Mcp

server MCP：用 MCP over HTTP 查詢和控制執行中的伺服器（看玩家、地圖迴圈耗時、封包紀錄、下 GM 指令、測試資料庫快照等）。只聽 `127.0.0.1`，啟動時產生 observe、control、admin 三個等級的 token，連同連接埠寫進資訊檔，呼叫時用 `Authorization: Bearer <token>`。這是唯一用到 ASP.NET Core 的專案，以 L1 模組的方式載入。

## 內容

- `McpModule.cs` — `[assembly: RoServerModule("mcp", ...)]`，由 `Bootstrap` 的 `ModuleLoader` 在設定開啟 MCP（或加 `--mcp`）時建立。
- `McpServerHost.cs` — HTTP 端點、token 與權限等級。
- `McpToolSet.cs` — SDK 看到的工具清單：每個方法加 `[McpServerTool(Name = "...")]` 和 `[Description]`，轉呼叫 `McpTools`。
- `McpTools.cs` — 工具的實際邏輯，不經過 HTTP，測試可以直接呼叫。
- `McpEventLog.cs` — `wait_event` 用的 Game API 事件紀錄。
- `LogRing.cs` — `log_tail` 用的最近幾行主控台輸出。
- `RoServer.Modules.Mcp.csproj` — 專案檔：引用 `ModelContextProtocol.AspNetCore` 與 ASP.NET Core。

### 工具清單

| 用途 | 工具 |
| --- | --- |
| 查伺服器狀態 | `server_info`、`map_loop`（地圖迴圈耗時）、`gc_heap`、`log_tail` |
| 查玩家、地圖與單位 | `list_sessions`、`get_player`、`get_map`、`get_monsters`、`get_actor`、`player_skills`（也能改技能等級） |
| 事件與封包 | `event_cursor`、`wait_event`、`packet_stream`、`trace_mark`、`trace_export`、`inject_packet` |
| 操作遊戲 | `gm_command`、`warp`、`give_item`、`spawn_monster`、`clear_monsters`、`heal`、`set_level`、`kick` |
| 外掛 | `plugin_list`、`plugin_load`、`plugin_reload`、`plugin_unload` |
| 測試資料庫與變數 | `db_snapshot`、`db_restore`、`db_diff`、`vars_snapshot`、`vars_restore` |
| 測試用的狀況設定 | `fault_inject`、`fault_clear`、`clock`（調 NPC 時鐘）、`rand_next`（指定亂數）、`quest_progress`、`item_option` |

## 從哪裡開始看

`McpModule.cs` → `McpToolSet.cs`（工具清單）→ `McpTools.cs` 裡對應的方法。

## 怎麼修改

1. 缺少的遊戲操作先加到 `RoServer.GameApi`，在 `Permissions.cs` 決定哪個 `McpLevel` 可以用。
2. 在 `McpTools.cs` 寫邏輯，回傳 `ToolResult`。一般工具透過 `Ctx(level, subject)` 呼叫 Game API，讓權限表把關；只有資料庫測試工具和底層診斷工具自己檢查 `McpLevel.Admin`。
3. 在 `McpToolSet.cs` 加對應方法，工具名稱用 snake_case，唯讀的標 `ReadOnly = true`、會清掉資料的標 `Destructive = true`，用 `J(...)` 包成 JSON。
4. 工具需要新的物件時，在 `McpModule.cs` 建立 `McpTools` 的地方傳進去。
5. 測試：

```bash
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~McpTests|FullyQualifiedName~McpTraceTests"
python3 ro_server/tools/gate/g4_mcp.py
```

整合測試需要 Docker；`g4_mcp.py` 會另外啟動一台 `ro_server`，需要本機 PostgreSQL。

不要讓 `Bootstrap` 或其他模組引用本專案；用 `-p:EnableMcp=false` 建置時本專案整個不編。

## 相關文件

- [107 用 MCP 操作 client 與 server](../../../docs/1-guide/107-mcp.md)
- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：D. Server MCP API（工具清單與安全限制）
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§8 新增一個 MCP 工具
