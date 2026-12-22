# RoServer.Bootstrap/Abstractions

`GameServer` 對外要求的介面。網路、資料庫、GM、MCP 模組實作這些介面，`Bootstrap` 本身只認識介面，所以模組可以換成測試用的假物件或整個拿掉。命名空間是 `RoServer.Bootstrap`（沒有 `.Abstractions`）。

## 內容

- `IRoServerModule.cs` — L1 模組介面（`Id`、`StartAsync`）和組件標記 `RoServerModuleAttribute`。
- `IServerNetwork.cs` — login、char、map 三個連接埠，由 `RoServer.Modules.Network` 實作。
- `IPersistence.cs` — 一台伺服器的儲存，由 `RoServer.Modules.Persistence` 的 `PostgresPersistence` 實作。
- `Stores.cs` — 網路層用到的儲存介面：`IAccountStore`、`ICharStore`、`IPlayerStore`、`IPlayerSnapshot`、`IAutotradeStore`、`IScriptVarStore`，以及 `AccountRow` 等資料型別。
- `Tools.cs` — MCP 和聊天用到的 GM 指令、資料庫測試工具、封包注入：`IGmCommands`、`IGmCommandRunner`、`IGmCommandDispatcher`、`IPluginAdmin`、`IDbTestTools`、`IDbFaults`、`IPacketInjector`。

## 怎麼修改

- 介面裡只放模組之間需要的東西，不放實作。改了簽章，實作它的模組和 `ro_server/tests/` 裡的假物件都要一起改。
- 測試：`dotnet test ro_server/tests/RoServer.Architecture.Tests`，再跑用到該介面的整合測試（`ro_server/tests/RoServer.Integration.Tests`，需要 Docker）。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§2.2 相依方向
