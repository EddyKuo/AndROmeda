# ro_server/tests/RoServer.Proxy.Tests

測試工具的測試：`ro_proxy`（`tools/RoServer.Proxy`）和三支工具共用的 `RoServer.Tooling`。

## 內容

- `ProxyTests.cs` — 用 `../golden/` 的記錄檢查位址改寫、記錄格式和每個封包的長度。
- `ToolingTests.cs` — `PacketFramer` 的環狀緩衝區、上限和不認得編號時的處理，MCP 用戶端切事件串流，命令列解析。
- `RoServer.Proxy.Tests.csproj` — 專案檔，引用 `src/RoServer.Protocol` 和 `tools/RoServer.Proxy`。

## 怎麼修改

改了 `tools/RoServer.Proxy` 或 `tools/RoServer.Tooling` 就在這裡加測試。

```powershell
dotnet test ro_server/tests/RoServer.Proxy.Tests
```

## 相關文件

- [259 伺服器測試工具設計 §4.1、§4.2、§10](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
