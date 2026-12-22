# RoServer.Host

執行檔 `ro_server` 的入口。處理命令列參數，把 `Bootstrap`、網路、資料庫、GM 模組組起來啟動。

## 內容

- `Program.cs` — 命令列與啟動流程：讀設定 → `--script-check`、`--script-disasm` 不連資料庫就結束 → 連資料庫並套用遷移 → `--migrate`、`--add-account`、`--add-accounts`、`--add-char` 做完就結束 → 調高執行緒池下限 → `GameData.Load` → 交給 `HostLifetime.RunAsync` 建模組、建 `GameServer`、啟動。
- `RoServer.Host.csproj` — `AssemblyName` 是 `ro_server`。只有在 `EnableMcp` 不是 `false` 時才引用 `RoServer.Modules.Mcp`。
- `ro_server.ico` — 執行檔圖示。

## 怎麼修改

- 新的命令列參數加在 `Program.cs`，檔頭的用法註解和 109 文件一起更新。
- `Program.cs` 不直接指名 MCP 模組；模組由 `ModuleLoader` 依設定找出來。新模組不需要改這裡。
- `-p:EnableMcp=false` 建出不含 MCP、也不需要 ASP.NET Core 的版本：

```bash
dotnet build ro_server/src/RoServer.Host -p:EnableMcp=false
dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict
```

- 測試：`dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~ServerLifecycleTests|FullyQualifiedName~ServerStopTests|FullyQualifiedName~HostLifetimeTests"`（需要 Docker）。

## 相關文件

- [109 server 命令列參考](../../../docs/1-guide/109-server-command-line-reference.md)：§2 參數與結束碼
- [102 ro_server 使用說明](../../../docs/1-guide/102-ro-server-quickstart.md)
- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§3 啟動與關閉
