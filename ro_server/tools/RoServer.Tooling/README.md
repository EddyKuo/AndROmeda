# ro_server/tools/RoServer.Tooling

`ro_proxy`、`ro_diff`、`ro_bot` 共用的函式庫。只引用 `RoServer.Protocol`，沒有第三方套件。

## 內容

- `PacketFramer.cs` — 把 TCP 的位元組切成一個個封包：看前兩個位元組的編號查長度表，不夠就等。輸出三種 `Frame`：`Packet`（完整的一個）、`Raw`（char server 開頭那 4 個位元組的帳號編號）、`Unknown`（查不到的編號，後面整段交出去）。緩衝區是環狀的，從 64 KiB 長到最多 1 MiB。
- `CliArgs.cs` — 讀 `--名稱 值` 形式的參數，也負責從目前資料夾往上找封包長度表等檔案。
- `McpJsonRpcClient.cs` — 讀伺服器寫出的 MCP 資訊檔，用對應等級的 token 呼叫 server MCP 的工具。
- `RoServer.Tooling.csproj` — 專案檔。

## 怎麼修改

- 遇到不認得的編號時，proxy 要繼續轉送（`PassRest`），機器人和劇本玩家要停下來報錯（`Throw`）。改 `PacketFramer` 時兩種模式都要顧到。
- 測試在 `tests/RoServer.Proxy.Tests/ToolingTests.cs`：

```powershell
dotnet test ro_server/tests/RoServer.Proxy.Tests --filter "FullyQualifiedName~ToolingTests"
```

## 相關文件

- [259 伺服器測試工具設計 §4.1](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
