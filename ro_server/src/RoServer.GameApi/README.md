# RoServer.GameApi

腳本指令、C# 內容、GM 指令、server MCP 和外掛共用的遊戲操作介面。只有介面、不可變的資料型別、事件和權限表，沒有實作（實作在 `RoServer.Core/Api/`），也不引用任何自己的專案。所有呼叫者經過同一組介面和權限檢查，伺服器內部實作改變時這些呼叫者不用跟著改。

## 內容

- 核心：`ApiCore.cs`（`ApiVersion`、`Caller`、`CallerKind`、`McpLevel`、`CallContext`、`ResultCode`、`ApiResult`）、`Values.cs`（`PlayerInfo`、`MapPosition`、`ItemInfo` 等不可變值）、`Permissions.cs`（`"Group.Operation"` 權限表）、`Transport.cs`（呼叫傳輸和 JSON 往返驗證）、`Constants.cs`（呼叫時要傳的 rAthena 編號）。
- 總入口：`Operations.cs`（`IGameApi` 和對話、玩家、移動、背包、管理、魔物、世界、狀態、NPC、廣播等群組）。
- 各系統群組：`Units*.cs`、`Skills*.cs`、`Social.cs`、`Guilds.cs`、`Castles.cs`、`Market.cs`、`ItemUi*.cs`、`QuestsStorage.cs`、`Instances.cs`、`Companions.cs`、`Pets.cs`、`PvpBattle.cs`、`M5Systems.cs`、`Variables.cs`、`MonsterTemplate.cs`。
- 事件與擴充：`Events.cs`（`IGameEvents` 和事件 record）、`Content.cs`（C# 內容的註冊介面 `IContentModule`、`IContentRegistry`）、`Plugins.cs`（L2 外掛 `IRoPlugin`、`IPluginContext`）。

## 從哪裡開始看

`ApiCore.cs` → `Permissions.cs` → `Operations.cs` 的 `IGameApi`。

## 怎麼修改

1. 在對應群組的介面加方法。參數和回傳值只能是純值或 record，回傳 `ApiResult` 或 `ApiResult<T>`；規則上的失敗用 `ResultCode` 表示，不丟例外。不能露出 `Core` 的型別。
2. 升 `ApiCore.cs` 的 `ApiVersion.Minor`（改變語意或移除操作升 `Major`）。
3. 在 `Permissions.cs` 的 `Rules` 登記 `"Group.Operation"`。沒列出的操作只有 `CallerKind.System` 能用。權限名稱照宣告方法的介面命名。
4. 在 `RoServer.Core/Api/` 對應的服務實作。
5. 更新公開介面快照 `ro_server/tests/RoServer.GameApi.Tests/api-surface.txt` 並跑測試：

```bash
RO_UPDATE_API_SNAPSHOT=1 dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SnapshotTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests
dotnet test ro_server/tests/RoServer.Architecture.Tests
```

`PermissionSyncTests` 會檢查權限表和實作裡用的名稱是否一致；`ContractTests`、`SerializationTests` 檢查型別能否經過 JSON；`RoServer.Architecture.Tests` 的 `TypeLeaks` 檢查有沒有露出內部型別。

## 相關文件

- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：A. RoServer.GameApi
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§3 新增一個 GameApi 方法、§4A 寫一個 L2 外掛
- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.6 中間放一層 Game API
