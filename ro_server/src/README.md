# ro_server/src

`ro_server` 的 12 個程式專案。login、char、map 三個服務在同一個執行檔 `ro_server` 裡，遊戲規則、腳本引擎、資料庫和管理介面各自是獨立的專案，彼此只能照固定方向引用。

## 內容

- `RoServer.Protocol/` — 封包編解碼和長度表，最底層，不引用其他專案。
- `RoServer.GameApi/` — 腳本、C# 內容、GM 指令、MCP、外掛共用的操作介面。只有介面和資料型別。
- `RoServer.Core/` — 遊戲規則：地圖、單位、戰鬥、技能、狀態、物品、社交、資料讀取，以及 `GameApi` 的實作。
- `RoServer.Scripting/` — rAthena 腳本的解析、編譯、直譯器、指令轉接，C# 內容和外掛的載入。
- `RoServer.Content/` — 用 C# 寫的 NPC 和劇情，只引用 `GameApi`。
- `RoServer.Npcs/` — 啟動時載入 NPC 檔、放置 NPC、副本 NPC 的複製。
- `RoServer.Bootstrap/` — 組裝：設定、`GameServer`、模組載入，以及各模組要實作的介面。不開連接埠、不碰資料庫。
- `RoServer.Modules.Network/` — 三個連接埠、切封包、身分交接、map 封包路由。
- `RoServer.Modules.Persistence/` — PostgreSQL 存取和資料庫遷移。
- `RoServer.Modules.Gm/` — GM 指令和聊天裡 `@`、`#` 的處理。
- `RoServer.Modules.Mcp/` — server MCP（HTTP），唯一用到 ASP.NET Core 的專案。
- `RoServer.Host/` — 執行檔入口，命令列處理和組裝。

## 從哪裡開始看

1. `RoServer.Host/Program.cs`：命令列參數和啟動順序。
2. `RoServer.Bootstrap/GameServer.cs`：伺服器怎麼把各部分接起來。
3. `RoServer.Core/World/GameWorld.cs`、`MapActor.cs`、`MapInstance.cs`：一張地圖一個佇列的執行緒模型。
4. 再依要改的功能進到對應專案，各資料夾都有自己的 README。

## 怎麼修改

- 引用方向是白名單，由 `RoServer.Architecture.Tests` 檢查 `.csproj` 和建置後的組件。重點：`Protocol`、`GameApi` 不引用任何自己的專案；`Scripting`、`Content` 只能引用 `GameApi`；`Core` 不引用腳本、網路、資料庫；`Modules.*` 之間互不引用；`Bootstrap` 不引用 `Modules.*`。
- 共用建置設定在 `ro_server/Directory.Build.props`（`net10.0`、`Nullable`、警告當錯誤），套件版本集中在 `ro_server/Directory.Packages.props`，個別 `.csproj` 不寫版本號。
- 要新增本資料夾沒有的專案，先看 PRD §4.4 的目錄規定。
- 建置和測試：

```bash
dotnet build ro_server/RoServer.slnx
dotnet test ro_server/tests/RoServer.Architecture.Tests
pwsh ro_server/tools/gate/gate.ps1 -Quick
```

## 相關文件

- [258 ro_server 設計](../../docs/2-dev/25-programs/258-ro-server-design.md)
- [222 系統架構](../../docs/2-dev/22-server/222-architecture.md)：§2 專案清單與引用規則
- [225 擴充手冊](../../docs/2-dev/22-server/225-how-to-extend.md)
- 227 C# server PRD（未公開）：§4.4 目錄結構
- [109 server 命令列參考](../../docs/1-guide/109-server-command-line-reference.md)
