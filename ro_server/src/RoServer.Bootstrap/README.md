# RoServer.Bootstrap

組裝根。讀設定、建 `GameServer`、找出並啟動模組，把 `Core`、`Scripting`、`Content`、`Npcs` 接在一起。網路、資料庫、GM、MCP 只透過這裡定義的介面接進來，本專案不開連接埠、不碰資料庫。

## 內容

- `Abstractions/` — 模組、網路、儲存、GM 指令要實作的介面。
- `Login/` — 密碼雜湊 `PasswordHasher`。
- `ServerConfig.cs` — `conf/ro_server.json` 的設定，以及找出 `ro_server/` 根目錄的規則。
- `GameServer.cs` — `CreateAsync` 依序建世界、接資料庫、建 GM 指令與三個服務、載入 NPC 和內容；`RunAsync` 開連接埠並跑背景工作。
- `ModuleLoader.cs` — 依設定找出 `[assembly: RoServerModule(id, type)]` 標記的 L1 模組並建立。
- `CommandLine.cs` — `ro_server` 的參數和 `--help` 的文字。不認得的參數會結束程式，不會開伺服器。
- `HostLifetime.cs` — 模組和伺服器的建立、啟動、釋放順序，任何一步失敗都會把已建立的部分收掉。
- `RequiredTasks.cs` — 一起管理長時間執行的工作，其中一個失敗其他都停。
- `ContentSetup.cs`、`ContentSetup.Plugins.cs` — 把 C# 內容和外掛宿主接到遊戲世界。
- `M5Setup.cs` — 成就、商城、銀行、氏族、婚姻等系統的接線。
- `ItemScriptBridge.cs`、`CharVariablesBridge.cs`、`VariableStoreBridge.cs` — 讓 `Core` 透過自己的介面用到腳本層（物品腳本、角色變數、Game API 的變數群組）。
- `RoServer.Bootstrap.csproj` — 專案檔：引用 `RoServer.Core`、`RoServer.GameApi`、`RoServer.Protocol`、`RoServer.Scripting`、`RoServer.Content`、`RoServer.Npcs`，不引用任何模組。

## 從哪裡開始看

先看 `GameServer.CreateAsync` 和 `InitAsync` 的步驟順序，再看 `RunAsync`。入口程式怎麼呼叫它們在 `../RoServer.Host/Program.cs`。

## 怎麼修改

- 不可引用 `RoServer.Modules.*`、資料庫驅動或 ASP.NET Core，也不可出現 socket 或封包處理；`RoServer.Architecture.Tests` 的 `ModuleRules` 會檢查。同一組測試也限制本專案總行數不超過 1,500 行，新程式若是某個系統的內容，放到那個系統的專案。
- `Core` 需要腳本層的能力時，在 `Core` 定義介面，在這裡寫橋接類別實作它。
- 新增設定鍵：加在 `ServerConfig`，並在 109 文件的設定檔章節補上說明。
- 新增 L1 模組：在模組專案加上 `[assembly: RoServerModule("id", typeof(...))]`，型別實作 `IRoServerModule`，不需要改這裡。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Architecture.Tests
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~ServerConfigTests|FullyQualifiedName~ModuleLoaderTests|FullyQualifiedName~HostLifetimeTests|FullyQualifiedName~RequiredTasksTests|FullyQualifiedName~ServerStartTests"
```

整合測試需要 Docker（Testcontainers 會開 PostgreSQL）。

## 相關文件

- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§3 啟動與關閉
- [109 server 命令列參考](../../../docs/1-guide/109-server-command-line-reference.md)：§3 設定檔
- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.9 模組可以拿掉
